using RtsDemo.Core;
using static RtsDemo.AI.DoctrinePlanning;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public sealed class AtlasFactionDoctrine : IFactionDoctrine
    {
        public Faction Faction => Faction.Atlas;

        internal sealed class Budget : SeatBudget
        {
            internal int Engineers { get; private set; }
            internal Budget(DoctrineContext context) : base(context) { }
            protected override bool Producer(UnitIdentity id) => id.IsUniversalFactory;
            internal override bool HasMiningIncome => c.Observation.Economy.ActiveExtractors > 0;
            internal override bool CanBuildShield => false;
            internal override float2 Generation => new(c.Observation.Economy.MassGeneration,
                c.Observation.Economy.EnergyGeneration);
            internal override float2 Available => new float2(c.Observation.Economy.MassStored,
                c.Observation.Economy.EnergyStored) - Committed;

            protected override void Count(UnitDefinitionBlob def, bool pending)
            {
                base.Count(def, pending);
                if (AtlasBuilding.IsEngineer(def.Identity.UnitId)) Engineers++;
            }

            // 基础工程按进度付款。额外扩厂才要求现有库存扣除本席承诺后仍够支付。
            internal override bool CanFund(in WorkQuote quote) => CanSubmit(quote) &&
                (!quote.Product.Identity.IsUniversalFactory || Producers == 0 ||
                    math.all(Available >= Remaining(quote.Order, quote.Product)));

            // 一座 T1 发电厂的能量作为低库存线，避免正常的短时净支出反复触发抢修。
            internal bool NeedsPower
            {
                get
                {
                    var e = c.Observation.Economy;
                    float demand = math.max(e.EnergyDemand, e.PendingRecoveryEnergyDemand);
                    return e.EnergyStored < 120 && (e.EnergyStalled || demand > e.EnergyGeneration ||
                        Paused.y > 0 && PowerPending);
                }
            }

            internal override void ResumeWork(StrategicPlan plan)
            {
                var e = c.Observation.Economy;
                bool conserve = NeedsPower && Engineers > 0;
                if (conserve || PausedUpkeep > 0) SetConsumers(conserve);

                // 模拟要求本步所有参与扣费的订单共同请求复工。包括本轮新建工程，已付清的交付不动。
                var orders = c.Manager.GetBuffer<WorkOrder>(c.Match);
                c.Orders.Refresh(orders);
                foreach (int index in c.Orders.Active)
                {
                    var job = orders[index];
                    if (job.SeatIndex != c.Seat.SeatIndex || job.Status > WorkStatus.Paused ||
                        job.Progress >= 1 || !c.Catalog.Value.TryGetById(job.UnitId, out var product)) continue;
                    bool suspend = conserve && job.Kind == WorkKind.Production &&
                        !AtlasBuilding.IsEngineer(job.UnitId);
                    if (suspend || job.Status == WorkStatus.Paused)
                        SetPaused(ref orders.ElementAt(index), suspend, Remaining(job, product));
                    if (!suspend && (e.MassStalled || e.EnergyStalled))
                        orders.ElementAt(index).ResumeRequested = true;
                }
            }

            internal override void Prepare()
            {
                base.Prepare();
                // 暂时没有生产者指派的有效订单仍占用补员名额。
                var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
                foreach (int index in c.Orders.Active)
                {
                    var job = orders[index];
                    if (job.SeatIndex == c.Seat.SeatIndex && job.Status <= WorkStatus.Paused &&
                        job.Kind == WorkKind.Production && AtlasBuilding.IsEngineer(job.UnitId) &&
                        countedOrders.Add(job.Id)) Engineers++;
                }
                foreach (var actor in builders)
                {
                    if (!actor.Definition.Identity.IsUniversalFactory) continue;
                    var line = c.Factory(actor);
                    if (line.Retooling) ReserveLine(actor, line.PendingRetool);
                }
                foreach (var queued in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match))
                {
                    var actor = builders.Find(u => u.Id == queued.FactorySimId);
                    if (actor.Id != 0) ReserveLine(actor, queued);
                }
            }

            void ReserveLine(FriendlyUnit actor, FactoryRetoolCommand command)
            {
                if (work.ContainsKey(actor.Id) || !c.Catalog.Value.TryGetById(command.TargetUnitId, out var product) ||
                    !countedOrders.Add(command.NewOrderId)) return;
                Reserve(Quote(actor, product));
                c.ReserveSite(product, command.ExitPosition, command.NewOrderId);
            }
        }

        public void Apply(in StrategicPlan plan, DoctrineContext c)
        {
            if (c.Large)
            {
                ApplyScaleScenario(plan, c);
                return;
            }

            var budget = (Budget)c.Budget;
            bool shortage = budget.NeedsPower;
            var busy = AtlasMobility.Run(c);
            var candidate = AssignBuilders(c, budget, shortage);

            // 首矿投产前先保住一名施工者。核心无法接单时再由母厂补员。
            int target = budget.HasMiningIncome && !shortage ? 2 : 1;
            foreach (var core in c.Allies)
            {
                if (budget.Engineers >= target) break;
                if (core.Seat != c.Seat.SeatIndex || core.IsSite || !core.Definition.Identity.IsCommandCore ||
                    busy.Contains(core.Id) || Active(c, core, out _) || !CoreAvailable(c, core)) continue;
                TrainEngineer(c, core);
                busy.Add(core.Id);
            }
            // 核心无法补员时先留出产线。其余母厂按敌情、科技、常规轮转的顺序各选一次。
            foreach (var line in c.Allies)
            {
                if (budget.Engineers >= target) break;
                if (line.Seat == c.Seat.SeatIndex && !line.IsSite && line.Definition.Identity.IsUniversalFactory &&
                    busy.Add(line.Id)) AtlasRotation.TryProduce(c, line, true);
            }
            if (!shortage && budget.Engineers >= target) AtlasResponse.Run(c, busy);
            AtlasTechnology.Run(c, busy, candidate);
            // 巨像本轮没有开工时，立即让工程兵继续扩张。
            if (candidate.Id != 0 && !busy.Contains(candidate.Id))
                Expand(c, budget, candidate, CanExpandProduction(c, budget));
            if (!shortage && budget.Engineers >= target)
                foreach (var line in c.Allies)
                    if (!busy.Contains(line.Id)) AtlasRotation.TryProduce(c, line, false);
            AtlasFrontCombat.Run(c);
        }

        static bool CanExpandProduction(DoctrineContext c, Budget budget)
        {
            var economy = c.Observation.Economy;
            bool surplus = economy.ActiveExtractors >= 1 &&
                economy.ActiveExtractors > budget.Producers + c.AtlasProfile.ExtraFactoryMineLead &&
                economy.MassGeneration > economy.MassDemand && economy.EnergyGeneration > economy.EnergyDemand;
            // 从第三座母厂起，按本席偏好预留 T1 轻型坦克产线所需的净收入。
            if (surplus && budget.Producers >= 2 && c.Catalog.Value.TryGetById(111, out var tank) &&
                c.Catalog.Value.TryGetById(108, out var factory))
            {
                float rate = factory.Economy.BuildPower / tank.Combat.BuildTime * c.AtlasProfile.ExtraFactorySurplusScale;
                surplus = economy.MassGeneration - economy.MassDemand >= rate * tank.Combat.MassCost &&
                    economy.EnergyGeneration - economy.PendingRecoveryEnergyDemand >= rate * tank.Combat.EnergyCost;
            }
            return surplus;
        }

        static FriendlyUnit AssignBuilders(DoctrineContext c, Budget budget, bool shortage)
        {
            bool surplus = CanExpandProduction(c, budget);
            FriendlyUnit candidate = default;
            bool assignedDefense = false;
            AtlasGreedyMine.BeginDecision(c);
            foreach (var worker in c.Allies)
            {
                if (worker.Seat != c.Seat.SeatIndex || worker.IsSite ||
                    !AtlasBuilding.IsEngineer(worker.Definition.Identity.UnitId) ||
                    Active(c, worker, out _) || c.Manager.HasComponent<FactoryEgress>(worker.Entity)) continue;
                if (!budget.PowerPending && (shortage || !budget.Generator && budget.HasMiningIncome))
                    Construct(c, worker, 109);
                else if (!shortage && budget.Generator && budget.HasMiningIncome && !budget.ProducerPending &&
                    budget.Producers == 0)
                    Construct(c, worker, 108);
                else if (!assignedDefense && !shortage && budget.HasMiningIncome && budget.Generator &&
                    budget.Producers > 0 && AtlasResponse.TryDefend(c, worker))
                    assignedDefense = true;
                else if (candidate.Id == 0 && AtlasTechnology.CanConsiderColossus(c, worker))
                    candidate = worker;
                else Expand(c, budget, worker, !shortage && surplus);
            }
            return candidate;
        }

        static void Expand(DoctrineContext c, Budget budget, FriendlyUnit worker, bool surplus)
        {
            if (!AtlasGreedyMine.TryBuild(c, worker) && surplus &&
                budget.Generator && !budget.ProducerPending && budget.Producers > 0 &&
                c.Catalog.Value.TryGetById(108, out var factoryDef) &&
                budget.CanFund(worker, factoryDef, WorkKind.Construction))
                Construct(c, worker, 108);
        }

        static void Construct(DoctrineContext c, FriendlyUnit worker, ushort id)
        {
            if (!c.Catalog.Value.TryGetById(id, out var def)) return;
            if (!Site(c, worker, def, out var position))
            {
                if (ApproachConstructionSite(c, worker, def))
                {
                    if (def.Identity.IsUniversalFactory) c.Budget.ProducerPending = true;
                    else c.Budget.PowerPending = true;
                }
                return;
            }
            c.Commands.Move(worker, c.Cell(worker.Pose.Position), AiObjectiveKind.Defend, worker.Pose.Position);
            var module = def.Identity.IsUniversalFactory
                ? AtlasFactoryPolicy.SelectInitialModule(c, id, position, c.Budget.Producers) : FactoryModuleKind.Land;
            c.Commands.Work(worker, WorkKind.Construction, def, position, initialModule: module);
        }

        static void TrainEngineer(DoctrineContext c, FriendlyUnit core)
        {
            if (c.Catalog.Value.TryGetById(106, out var worker) &&
                (c.Large || AtlasFactoryPolicy.CanLaunch(c, core, worker)) && Site(c, core, worker, out var exit))
                c.Commands.Work(core, WorkKind.Production, worker, exit);
        }

        static bool CoreAvailable(DoctrineContext c, FriendlyUnit core)
        {
            var building = c.Manager.GetComponentData<AtlasBuilding>(core.Entity);
            if (!building.IsDeployed || building.CoreForm != AtlasCoreForm.Ordinary) return false;
            foreach (var pending in c.Manager.GetBuffer<AtlasRelocationCommand>(c.Match, true))
                if (pending.SeatIndex == core.Seat && pending.BuildingId == core.Id) return false;
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
            foreach (int index in c.Orders.Active)
            {
                var job = orders[index];
                if (job.SeatIndex == core.Seat && job.ProducerId == core.Id && job.IsAtlasLineWork &&
                    job.Status <= WorkStatus.Paused && job.HasInvestment) return false;
            }
            return true;
        }

        static void ApplyScaleScenario(StrategicPlan plan, DoctrineContext c)
        {
            ManagePower(plan, c, 109);
            bool restoringPower = Pending(c, 109) && c.Allies.Exists(u => u.Seat == c.Seat.SeatIndex &&
                c.Manager.HasComponent<EnergyConsumer>(u.Entity) &&
                c.Manager.GetComponentData<EnergyConsumer>(u.Entity).Paused);
            int factorySlot = 0;
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.IsSite) continue;
                var id = unit.Definition.Identity;
                if (id.IsUniversalFactory)
                {
                    if (!restoringPower) ProduceForScaleScenario(plan, c, unit, factorySlot);
                    factorySlot++;
                }
                else if (id.IsCommandCore)
                {
                    if (!Active(c, unit, out _) && c.Planned(106) < 6) TrainEngineer(c, unit);
                }
                else if (AtlasBuilding.IsEngineer(id.UnitId)) BuildForScaleScenario(plan, c, unit);
                else if (!id.IsStructure) c.Maneuver(unit, plan);
            }
        }

        static void BuildForScaleScenario(StrategicPlan p, DoctrineContext c, FriendlyUnit u)
        {
            if (Active(c, u, out _)) return;
            var econ = c.Observation.Economy;
            ushort id = 0;
            var deposit = c.Expansion(u, 107);

            int factories=c.Planned(108);
            int generators=c.Planned(109);
            if(generators==0 || (p.Recovery || econ.EnergyGeneration<math.max(36, econ.EnergyDemand+24)) &&
                !Pending(c,109)) id=109;
            else if(!p.Recovery && factories==0 && c.Planned(107)>0) id=108;
            else if(deposit.HasValue && c.Planned(107)<6) id=107;
            else if(!p.Recovery && factories<c.Macro.FactoriesPerSeat) id=108;
            else if(!Pending(c,109) && generators<2+factories) id=109;
            if(id!=0 && c.Catalog.Value.TryGetById(id,out var def))
            {
                float2 pos;
                if(id==107)
                {
                    pos=c.Center(deposit.Value);
                    if(math.distance(pos,u.Pose.Position)>u.Definition.Economy.WorkRange)
                    {
                        var stance=ReachableGoal(c,u,deposit.Value+new int2(1,0));
                        c.Commands.Move(u,stance,AiObjectiveKind.Contest);
                        return;
                    }
                }
                else if(!Site(c,u,def,out pos,preferShallows: def.Identity.IsUniversalFactory))
                {
                    ApproachConstructionSite(c,u,def);
                    return;
                }
                if(!c.CanPlace(def,pos))
                {
                    if(id==107 && math.distance(pos,u.Pose.Position)<def.ChassisRadius+u.Definition.ChassisRadius &&
                        Site(c,u,u.Definition,out var stance))
                        c.Commands.Move(u,c.Cell(stance),AiObjectiveKind.Contest);
                    return;
                }
                c.Commands.Move(u,c.Cell(u.Pose.Position),AiObjectiveKind.Defend);
                float draw = def.Combat.EnergyCost * u.Definition.Economy.BuildPower / def.Combat.BuildTime *
                    c.Macro.BuildPowerMultiplier;
                bool defer = id == 109 && p.Recovery && econ.PendingRecoveryEnergyDemand + draw > econ.EnergyGeneration;
                c.Commands.Work(u, WorkKind.Construction, def, pos, status: defer ? WorkStatus.Paused : WorkStatus.Active);
                return;
            }
            foreach(var ally in c.Allies)
                if(ally.Seat==u.Seat && ally.Id != u.Id && !ally.IsSite && ally.Health<ally.Definition.Combat.MaxHealth &&
                    math.distance(ally.Pose.Position,u.Pose.Position)<=u.Definition.Economy.WorkRange)
                { c.Commands.Work(u,WorkKind.Repair,ally.Definition,ally.Pose.Position,ally.Id); return; }
            if(c.Wrecks.Count>0)
            {
                var wreck=c.Wrecks[0];
                c.Commands.Reclaim(u,wreck.id,wreck.cell);
                c.Commands.Move(u,ReachableGoal(c,u,wreck.cell),AiObjectiveKind.Contest);
            }
            else if(econ.ActiveExtractors == 0)
                c.Commands.Move(u,ReachableGoal(c,u,c.Observation.Search),AiObjectiveKind.Scout);
        }

        // Walk to a legal work stance when all sites within the builder's current reach are full.
        static bool ApproachConstructionSite(DoctrineContext c,FriendlyUnit builder,UnitDefinitionBlob product)
        {
            var origin=c.Cell(builder.Pose.Position);
            for(int ring=1;ring<=LargeMatchSettings.ConstructionSearchRadius;ring++)
            for(int y=-ring;y<=ring;y++)
            for(int x=-ring;x<=ring;x++)
            {
                if(math.max(math.abs(x),math.abs(y))!=ring) continue;
                var site=origin+new int2(x,y);
                if(c.Observation.Deposits.Contains(site) || !c.Free(product,c.Center(site))) continue;
                for(int d=0;d<4;d++)
                {
                    var stance=site+new int2(d==0?1:d==1?-1:0,d==2?1:d==3?-1:0);
                    if(!c.Free(builder.Definition,c.Center(stance),ignoreActor:builder.Id) ||
                        math.any(ReachableGoal(c,builder,stance)!=stance)) continue;
                    c.Commands.Move(builder,stance,AiObjectiveKind.Contest,c.Center(stance));
                    return true;
                }
            }
            return false;
        }

        // 规模验证有自己的产量上限和编组。普通观战一律走正式母厂策略。
        static void ProduceForScaleScenario(StrategicPlan p, DoctrineContext c, FriendlyUnit u, int factorySlot)
        {
            if (p.Recovery || c.MobileCount >= c.ProductionLimit) return;
            var state = c.Factory(u);
            var targetTier = c.Endgame || factorySlot == 7 ? TechTier.T3 :
                factorySlot == 4 ? TechTier.T2 : TechTier.T1;
            bool active=Active(c,u,out var order);
            if(active && order.Kind==WorkKind.FactoryUpgrade) return;
            if(active && order.Progress>=1 && c.Catalog.Value.TryGetById(order.UnitId,out var blocked))
            {
                if (order.Kind == WorkKind.Production && AlternateExit(c,u,order,blocked,out var alternate))
                    c.Commands.Retool(u,blocked,alternate,relocated:true);
                return;
            }
            if (targetTier > state.BaseTier)
            {
                if (!active) c.Commands.Retool(u, default, u.Pose.Position, state.BaseTier + 1);
                return;
            }
            int minimumUtility = int.MinValue;
            if (active)
            {
                if(factorySlot!=0 || order.Kind!=WorkKind.Production || order.Status!=WorkStatus.Active ||
                    order.Progress>=.25f || c.Observation.Contacts.Count==0 ||
                    state.LastHotSwapTick!=0 && c.Tick-state.LastHotSwapTick<15*MatchState.TickRate ||
                    !c.Catalog.Value.TryGetById(order.UnitId,out var current)) return;
                minimumUtility=Utility(p,current)+8;
            }
            int best=int.MinValue;
            UnitDefinitionBlob product=default;
            float2 exit=default;
            for(int i=0;i<c.Catalog.Value.Count;i++)
            {
                var def=c.Catalog.Value.GetByIndex(i);
                var id=def.Identity;
                if(id.Faction!=Faction.Atlas || id.IsCommandCore || id.IsStructure ||
                    def.Weapon.Mode == WeaponMode.None || id.Tier > state.BaseTier) continue;
                var e = c.Observation.Economy;
                if (def.Combat.MassCost > e.MassStored + 10 * e.MassGeneration ||
                    def.Combat.EnergyCost > e.EnergyStored + 10 * e.EnergyGeneration) continue;
                int utility = Utility(p, def);
                if (utility <= best || utility < minimumUtility || !Site(c, u, def, out var pos)) continue;
                best = utility;
                product = def;
                exit = pos;
            }
            if (product.Identity.UnitId == 0) return;
            var module=UniversalFactoryMath.ModuleForDomain(product.Identity.Domain);
            if(active && (module==state.ActiveModule || order.Progress>.8f)) return;
            c.Commands.Retool(u,product,exit);
        }
    }
}

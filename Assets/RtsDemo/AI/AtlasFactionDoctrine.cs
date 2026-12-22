using System.Collections.Generic;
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
            internal bool UnfundedMine;
            // No attempt, all local sites blocked, or at least one legal site.
            internal bool? FactorySiteAvailable;
            internal bool NeedsFactoryRebuild => c.AtlasOpening.IsSupported() &&
                c.Observation.Influence.HadFactory && Producers == 0 && !ProducerPending;
            internal Budget(DoctrineContext context) : base(context) { }
            // 第一轮决策早于首次结算。核心按本席实际形态计一次，其余收入只取已经结算的金额。
            float2 generation;
            internal override float2 Generation => generation;
            internal override float2 Available => Balance();
            internal override bool WaitingForPower => PausedUpkeep > 0 ||
                Paused.y > 0 && Balance(includePaused: true).y < -.00003f;
            internal override bool HasMiningIncome => c.Observation.Economy.ActiveExtractors > 0;
            internal override bool CanBuildShield => false;
            protected override bool Producer(UnitIdentity id) => id.IsUniversalFactory;
            protected override TechTier Tier(FriendlyUnit actor) => c.Factory(actor).BaseTier;

            protected override bool Eligible(FriendlyUnit actor, UnitDefinitionBlob product)
            {
                if (actor.Definition.Identity.IsCommandCore)
                    return c.Manager.GetComponentData<AtlasBuilding>(actor.Entity).CoreForm == AtlasCoreForm.Ordinary &&
                        AtlasBuilding.IsEngineer(product.Identity.UnitId) &&
                        product.Identity.Tier <= actor.Definition.Identity.Tier;
                if (!Producer(actor.Definition.Identity)) return true;
                var factory = c.Factory(actor);
                return product.Identity.Tier <= factory.BaseTier && (AtlasBuilding.IsEngineer(product.Identity.UnitId) ||
                    factory.ActiveModule == FactoryModuleKind.None ||
                    UniversalFactoryMath.ModuleMatchesDomain(factory.ActiveModule, product.Identity.Domain));
            }

            protected override float Power(WorkOrder job, bool restart, WorkOrder proposal)
            {
                if (job.Kind is WorkKind.Construction or WorkKind.Repair)
                    return DirectPower(job, restart, proposal, job.Kind == WorkKind.Repair
                        ? c.Allies.Find(a => a.Id == job.TargetId).Pose.Position : job.Position, mobileOnly:true);
                var line = builders.Find(u => u.Id == job.ProducerId);
                if (line.Id == 0 || line.IsSite || !line.Definition.Identity.IsStructure) return 0;
                var building = c.Manager.GetComponentData<AtlasBuilding>(line.Entity);
                if (!building.IsDeployed || job.Id != 0 && line.Definition.Identity.IsUniversalFactory &&
                    c.Factory(line).Retooling) return 0;
                float power = line.Definition.Economy.BuildPower;
                float total = power + math.min(power, DirectPower(job, restart, proposal, line.Pose.Position, mobileOnly:true));
                var id = line.Definition.Identity;
                if (!id.IsCommandCore && !id.IsUniversalFactory || job.Kind == WorkKind.CoreSpecialization ||
                    building.CoreForm != AtlasCoreForm.Ordinary) return total;
                float size = c.Map.Value.CellSize;
                var box = BuildingGrid.At(id.UnitId, line.Pose.Position, size);
                float edges = 0;
                foreach (var ally in c.Allies)
                {
                    var neighbor = ally.Definition.Identity;
                    if (ally.Seat != line.Seat || ally.IsSite || ally.Definition.Economy.EnergyGeneration <= 0) continue;
                    edges += box.SharedEdges(BuildingGrid.At(neighbor.UnitId, ally.Pose.Position, size)) *
                        EconomySystem.AtlasEdgeWeight(neighbor.Tier, id.Tier);
                }
                return total * EconomySystem.AtlasAdjacencyMultiplier(edges, box.Side * 4);
            }

            protected override bool Replace(FriendlyUnit actor, WorkOrder prior, UnitDefinitionBlob product, ref WorkOrder quote)
            {
                if (!Producer(actor.Definition.Identity) || prior.Kind != WorkKind.Production ||
                    prior.Status != WorkStatus.Active || quote.Kind != WorkKind.Production) return false;
                var retained = UniversalFactoryMath.QuoteRetool(prior, product, c.Observation.Economy.UsesEnergy);
                quote.Progress = retained.Progress;
                quote.InvestedMass = retained.RetainedMass;
                quote.InvestedEnergy = retained.RetainedEnergy;
                quote.CompletedWork = retained.RetainedWork;
                return true;
            }

            readonly List<(float start, float end, float2 rate)> payments = new();

            float RetoolDelay(FriendlyUnit actor, WorkOrder job, UnitDefinitionBlob product)
            {
                if (!actor.Definition.Identity.IsUniversalFactory || job.Kind != WorkKind.Production || job.Id != 0)
                    return 0;
                var line = c.Factory(actor);
                if (line.Retooling) return line.RetoolTicksRemaining / (float)MatchState.TickRate;
                return AtlasBuilding.IsEngineer(product.Identity.UnitId) ||
                    UniversalFactoryMath.ModuleMatchesDomain(line.ActiveModule, product.Identity.Domain)
                    ? 0 : UniversalFactoryMath.RetoolSeconds;
            }

            // 各项工作同时扣费，某项完成后总支出才会下降。逐一核对这些时点，
            // 可以算出整段工期的最低库存，同一秒的收入只算一次。
            float2 Balance(WorkOrder proposal = default, bool alone = false, bool includePaused = false)
            {
                var economy = c.Observation.Economy;
                var stock = new float2(economy.MassStored, economy.EnergyStored);
                var supply = Generation - new float2(0, Upkeep);
                bool found = proposal.ProducerId == 0;
                payments.Clear();
                foreach (var actor in builders)
                {
                    if (!Assigned(actor, proposal, out var job) || job.ProducerId != actor.Id ||
                        actor.Id != proposal.ProducerId && (alone || !includePaused && job.Status != WorkStatus.Active) ||
                        !c.Catalog.Value.TryGetById(job.UnitId, out var product)) continue;
                    if (actor.Id == proposal.ProducerId) found = true;
                    if (job.Progress >= 1) continue;
                    float power = Power(job, true, proposal);
                    var cost = QuoteCosts(job, product, out float workTime, out float fraction);
                    if (power <= 0 || workTime <= 0)
                    {
                        if (actor.Id == proposal.ProducerId) return new float2(float.NegativeInfinity);
                        continue;
                    }
                    if (actor.Definition.Identity.IsCommandCore && job.IsBuildingChange && !job.HasInvestment &&
                        c.Manager.GetComponentData<AtlasBuilding>(actor.Entity).CoreForm == AtlasCoreForm.Ordinary)
                        supply -= AtlasBuilding.CoreGeneration(actor.Definition.Identity.Tier);
                    float delay = RetoolDelay(actor, job, product);
                    payments.Add((delay, delay + workTime * fraction / power, cost * (power / workTime)));
                }
                if (!found) return new float2(float.NegativeInfinity);
                var minimum = stock;
                // 改装阶段只收取其他订单的费用。按每笔支出的起止时刻分段，溢出的收入不能留到下一段。
                var capacity = new float2(economy.MassStorageCap, economy.EnergyStorageCap);
                float elapsed = 0;
                while (true)
                {
                    float next = float.PositiveInfinity;
                    float2 rate = supply;
                    foreach (var payment in payments)
                    {
                        if (payment.start > elapsed) next = math.min(next, payment.start);
                        else if (payment.end > elapsed)
                        {
                            rate -= payment.rate;
                            next = math.min(next, payment.end);
                        }
                    }
                    if (!math.isfinite(next)) return minimum;
                    stock = math.min(capacity, stock + rate * (next - elapsed));
                    minimum = math.min(minimum, stock);
                    elapsed = next;
                }
            }

            internal override void ManagePower(StrategicPlan plan, ushort generatorId)
            {
                var economy = c.Observation.Economy;
                bool stalled = economy.EnergyStalled || economy.MassStalled;
                if (economy.EnergyStalled || plan.Recovery && ActiveDemand.y > Generation.y)
                {
                    SetConsumers(true);
                    // 制造器停机后，上一轮账本中的合成物质不能用来安排复工。
                    generation.x -= economy.FabricationRate;
                }
                else if (!PowerPending) SetConsumers(false);

                bool shedLoad = (stalled || plan.Recovery) && math.any(Available < -.00003f);
                if (shedLoad || math.any(Paused > 0)) ResumeAffordableWork(shedLoad);

                var influence = c.Observation.Influence;
                bool waiting = false;
                if (!PowerPending && (plan.Recovery || !Generator) && c.Catalog.Value.TryGetById(generatorId, out var plant))
                {
                    var worker = builders.Find(b => AtlasBuilding.IsEngineer(b.Definition.Identity.UnitId) &&
                        !work.ContainsKey(b.Id) && !c.Manager.HasComponent<FactoryEgress>(b.Entity));
                    waiting = worker.Id != 0 && Balance(Quote(worker, plant, WorkKind.Construction).Order).y < -.00003f;
                    if (waiting && !influence.AwaitingGeneratorEnergy)
                        c.Commands.Emit(AiEventKind.GeneratorAwaitingEnergy, def:plant);
                }
                influence.AwaitingGeneratorEnergy = waiting;
            }

            void ResumeAffordableWork(bool shedLoad)
            {
                // 抢救时只保留一项能做完的工作。平时保留所有在做的工作，再尝试恢复一笔能共同负担的订单。
                // 两种情况下都优先发电，其次恢复采矿，最后考虑其他工作。
                uint selected = 0;
                int priority = int.MaxValue;
                foreach (var job in work.Values)
                {
                    if (!shedLoad && job.Status != WorkStatus.Paused) continue;
                    if (job.Id == 0 || job.ExitBlocked || job.Progress >= 1 ||
                        !c.Catalog.Value.TryGetById(job.UnitId, out var product)) continue;
                    int rank = job.Kind != WorkKind.Construction ? 2 :
                        product.Economy.EnergyGeneration > 0 ? 0 : product.Economy.ExtractionRate > 0 ? 1 : 2;
                    if (rank > priority || rank == priority && job.Id >= selected ||
                        math.any(Balance(job, alone: shedLoad) < -.00003f)) continue;
                    priority = rank;
                    selected = job.Id;
                }
                var orders = c.Manager.GetBuffer<WorkOrder>(c.Match);
                foreach (int index in c.Orders.Active)
                {
                    var job = orders[index];
                    if (!shedLoad && job.Id != selected) continue;
                    if (job.SeatIndex != c.Seat.SeatIndex || job.Status > WorkStatus.Paused || job.Progress >= 1 ||
                        !work.TryGetValue(job.ProducerId, out var assigned) || assigned.Id != job.Id ||
                        !c.Catalog.Value.TryGetById(job.UnitId, out var product) || Power(job, true, default) <= 0) continue;
                    SetPaused(ref orders.ElementAt(index), job.Id != selected, Remaining(job, product));
                }
            }

            internal override void ResumeWork(StrategicPlan plan)
            {
                // 供给不足触发的停摆需要整组请求复工，包含本轮才交给工程兵的新订单。
                var economy = c.Observation.Economy;
                if (!(economy.MassStalled || economy.EnergyStalled) || math.any(Available < -.00003f)) return;
                var orders = c.Manager.GetBuffer<WorkOrder>(c.Match);
                c.Orders.Refresh(orders);
                foreach (int index in c.Orders.Active)
                {
                    var job = orders[index];
                    if (job.SeatIndex == c.Seat.SeatIndex && job.Status == WorkStatus.Active &&
                        work.TryGetValue(job.ProducerId, out var assigned) && job.Id == assigned.Id)
                        orders.ElementAt(index).ResumeRequested = true;
                }
            }

            bool CanStart(in WorkQuote quote)
            {
                if (!CanSubmit(quote)) return false;
                var order = quote.Order;
                var actor = builders.Find(b => b.Id == order.ProducerId);
                if (actor.Id == 0 || c.Manager.HasComponent<FactoryEgress>(actor.Entity)) return false;
                var id = actor.Definition.Identity;
                if (order.Kind is WorkKind.Construction or WorkKind.Repair)
                    return AtlasBuilding.IsEngineer(id.UnitId) && (order.Kind == WorkKind.Repair ||
                        AtlasBuilding.CanConstruct(order.UnitId) && quote.Product.Identity.Tier <= id.Tier &&
                        order.UpgradeTier <= id.Tier);
                if (!id.IsStructure) return false;
                var building = c.Manager.GetComponentData<AtlasBuilding>(actor.Entity);
                if (!building.IsDeployed) return false;
                if (id.IsCommandCore)
                    return building.CoreForm == AtlasCoreForm.Ordinary && (order.Kind == WorkKind.CoreSpecialization ||
                        order.Kind == WorkKind.Production && Eligible(actor, quote.Product));
                if (!id.IsUniversalFactory || c.Factory(actor).Retooling) return false;
                var tier = Tier(actor);
                return order.Kind == WorkKind.FactoryUpgrade ? order.UpgradeTier == tier + 1 && tier < TechTier.T3 :
                    order.Kind == WorkKind.Production && !quote.Product.Identity.IsStructure &&
                    quote.Product.Identity.Tier <= tier && AtlasFactoryPolicy.CanLaunch(c, actor, quote.Product);
            }

            internal override bool CanFund(in WorkQuote quote) =>
                CanStart(quote) && math.all(Balance(quote.Order) >= -.00003f) &&
                (quote.Order.Kind is not (WorkKind.Repair or WorkKind.FactoryUpgrade or WorkKind.CoreSpecialization) ||
                    ProtectIncome(quote));

            internal AtlasFactoryRisk FactoryRisk(in WorkQuote quote) =>
                !CanStart(quote) || math.any(Balance(quote.Order) < -.00003f) ? AtlasFactoryRisk.Budget :
                ProtectIncome(quote) ? AtlasFactoryRisk.None : AtlasFactoryRisk.MineReserve;

            internal float FactorySeconds(in WorkQuote quote)
            {
                var order = quote.Order;
                float rate = Power(order, true, order);
                QuoteCosts(order, quote.Product, out float time, out float remaining);
                var actor = builders.Find(b => b.Id == order.ProducerId);
                return rate > 0 ? RetoolDelay(actor, order, quote.Product) + time * remaining / rate :
                    float.PositiveInfinity;
            }

            internal bool UpgradingFactory()
            {
                foreach (var job in work.Values)
                    if (job.Kind == WorkKind.FactoryUpgrade) return true;
                return false;
            }

            // 常规生产、供电与矿区建设先占预算。专精会永久损失自产和补充工程兵的能力。
            internal void ConsiderFortress()
            {
                if (!Worker || !HasMiningIncome || Producers == 0 || NeedsRecovery ||
                    c.Observation.Contacts.Count == 0 || !c.Catalog.Value.TryGetById(106, out var engineer)) return;
                foreach (var job in work.Values)
                    if (job.Kind == WorkKind.CoreSpecialization) return;
                if (!builders.Exists(line => line.Definition.Identity.IsUniversalFactory &&
                    (!work.TryGetValue(line.Id, out var active) || active.Kind == WorkKind.Production &&
                        active.Status == WorkStatus.Active && !active.ExitBlocked) &&
                    c.Manager.GetComponentData<AtlasBuilding>(line.Entity).IsDeployed &&
                    !c.Factory(line).Retooling && AtlasFactoryPolicy.CanLaunch(c, line, engineer))) return;

                foreach (var core in builders)
                {
                    var id = core.Definition.Identity;
                    if (!id.IsCommandCore || work.ContainsKey(core.Id) || core.Health >= core.Definition.Combat.MaxHealth ||
                        !CoreAvailable(c, core)) continue;
                    // 只在基地受损且附近目视确认有对地或对海火力时，才牺牲经营能力换驻防。
                    if (!c.Observation.Contacts.Exists(contact => (contact.Echo.Mask & IntelMask.Optical) != 0 &&
                        math.distance(contact.Echo.Position, core.Pose.Position) <= core.Definition.Combat.OpticalRange &&
                        (contact.Optical.Definition(c).Weapon.TargetDomains &
                            (CombatDomainMask)(1 << (int)id.Domain)) != 0)) continue;
                    const AtlasCoreForm form = AtlasCoreForm.Fortress;
                    float externalPower = Generation.y - AtlasBuilding.CoreGeneration(id.Tier).y;
                    if (externalPower < RecoveryDemand.y + AtlasBuilding.CoreUpkeep(form, id.Tier) ||
                        !CanFund(Quote(core, core.Definition, WorkKind.CoreSpecialization, specialization: form))) continue;
                    c.Commands.Work(core, WorkKind.CoreSpecialization, core.Definition, core.Pose.Position,
                        specialization: form);
                    return;
                }
            }

            // 工程兵赴矿和现场开工都会占用预算。已有安排时，不再为同一座提取器另留一笔钱。
            internal bool ProtectIncome(in WorkQuote quote)
            {
                if (HasMiningIncome || IncomePending || quote.Product.Identity.UnitId == 107) return true;
                float2 required = default;
                if (c.Catalog.Value.TryGetById(107, out var mine))
                    required += new float2(mine.Combat.MassCost, mine.Combat.EnergyCost);
                if (!Worker && !(quote.Order.Kind == WorkKind.Production && AtlasBuilding.IsEngineer(quote.Product.Identity.UnitId)) &&
                    c.Catalog.Value.TryGetById(106, out var engineer))
                    required += new float2(engineer.Combat.MassCost, engineer.Combat.EnergyCost);
                return math.all(required <= Balance(quote.Order) + .00003f);
            }

            internal override void Prepare()
            {
                base.Prepare();
                var economy = c.Observation.Economy;
                generation = new float2(economy.MassGeneration - economy.CoreMassGeneration,
                    economy.EnergyGeneration - economy.CoreEnergyGeneration);
                foreach (var actor in builders)
                {
                    if (actor.Definition.Identity.IsUniversalFactory)
                    {
                        var state = c.Factory(actor);
                        var pending = state.PendingRetool;
                        if (state.Retooling && c.Catalog.Value.TryGetById(pending.TargetUnitId, out var product))
                        {
                            // 改装期间仿真尚未生成新工单。只预留折算后的余款，避免被其他产线重复使用。
                            Reserve(Quote(actor, product));
                            c.ReserveSite(product, pending.ExitPosition, pending.NewOrderId);
                        }
                    }
                    if (!actor.Definition.Identity.IsCommandCore) continue;
                    var core = c.Manager.GetComponentData<AtlasBuilding>(actor.Entity);
                    if (!core.IsDeployed || core.CoreForm != AtlasCoreForm.Ordinary ||
                        work.TryGetValue(actor.Id, out var job) && job.IsBuildingChange && job.HasInvestment) continue;
                    generation += AtlasBuilding.CoreGeneration(actor.Definition.Identity.Tier);
                }
                // A factory can be built and destroyed between two observations.
                // Its owner's completed construction order survives both events.
                if (c.AtlasOpening.IsSupported() && !c.Observation.Influence.HadFactory)
                    c.Observation.Influence.HadFactory = Producers > 0 || CompletedFactory();
                foreach (var queued in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match))
                {
                    var factory = c.Allies.Find(u => u.Seat == c.Seat.SeatIndex && u.Id == queued.FactorySimId);
                    if (factory.Id == 0) continue;
                    if (queued.UpgradeBaseTier != 0)
                    {
                        if (!work.ContainsKey(factory.Id))
                            Reserve(Quote(factory, factory.Definition, WorkKind.FactoryUpgrade, upgrade: queued.UpgradeBaseTier));
                        continue;
                    }
                    if (!c.Catalog.Value.TryGetById(queued.TargetUnitId, out var product)) continue;
                    Reserve(Quote(factory, product));
                    c.ReserveSite(product, queued.ExitPosition, queued.NewOrderId);
                }
            }

            bool CompletedFactory()
            {
                foreach (var order in c.Manager.GetBuffer<WorkOrder>(c.Match, true))
                    if (order.SeatIndex == c.Seat.SeatIndex && order.Kind == WorkKind.Construction &&
                        order.UnitId == 108 && order.Status == WorkStatus.Complete) return true;
                return false;
            }

            internal void ReportFactoryWait(bool restoringPower)
            {
                var influence = c.Observation.Influence;
                AiEventKind? wait = null;
                if (NeedsFactoryRebuild)
                {
                    // A legal site without a pending order means the budget did not
                    // cover the rebuild. Report once, after all builders had a turn.
                    wait = restoringPower || !Generator ? AiEventKind.FactoryRebuildAwaitingPower :
                        FactorySiteAvailable switch
                        {
                            true => AiEventKind.FactoryRebuildAwaitingFunds,
                            false => AiEventKind.FactoryRebuildAwaitingSite,
                            null => AiEventKind.FactoryRebuildAwaitingBuilder
                        };
                }
                if (wait.HasValue && wait != influence.FactoryRebuildWait && c.Catalog.Value.TryGetById(108, out var factory))
                    c.Commands.Emit(wait.Value, def:factory);
                influence.FactoryRebuildWait = wait;
            }
        }

        public void Apply(in StrategicPlan plan, DoctrineContext c)
        {
            ManagePower(plan,c,109);
            bool restoringPower=Pending(c,109) && c.Allies.Exists(u=>u.Seat==c.Seat.SeatIndex &&
                c.Manager.HasComponent<EnergyConsumer>(u.Entity) &&
                c.Manager.GetComponentData<EnergyConsumer>(u.Entity).Paused);
            int factorySlot=0;
            AtlasFactoryPolicy policy = null;
            foreach (var unit in c.Budget?.ExecutionOrder(plan) ?? c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.IsSite) continue;
                var id = unit.Definition.Identity;
                if (id.IsUniversalFactory)
                {
                    if (!c.Large) (policy ??= new AtlasFactoryPolicy(plan, c)).Decide(unit, restoringPower);
                    else if (!restoringPower) ProduceForScaleScenario(plan, c, unit, factorySlot);
                    factorySlot++;
                }
                else if (id.IsCommandCore) ReplaceWorker(c, unit);
                else if (AtlasBuilding.IsEngineer(id.UnitId)) { if(c.Large || !restoringPower) Build(plan,c,unit); }
                else if (c.Large && !id.IsStructure) c.Maneuver(unit,plan);
            }
            if (!c.Large)
            {
                var observation = c.Observation;
                var budget = (Budget)c.Budget;
                bool waiting = !budget.IncomePending && budget.UnfundedMine;
                if (waiting && !observation.Influence.AwaitingMineFunds && c.Catalog.Value.TryGetById(107, out var mine))
                    c.Commands.Emit(AiEventKind.MineAwaitingFunds, def:mine);
                observation.Influence.AwaitingMineFunds = waiting;
                budget.ReportFactoryWait(plan.Recovery || restoringPower);
                if (!plan.Recovery && !restoringPower) budget.ConsiderFortress();
                // 实验级巨像由工程兵在厂外施工，守卫任务只认本席确实存在的施工计划。
                AtlasDispatch.Run(c, plan, c.Pending(AtlasColossusRoute.Product));
            }
        }

        // When income is established, a change of route applies to a
        // discretionary expansion as well. Only the site of our own failed
        // push is used. No enemy position is extrapolated from that report.
        static bool SafeToExpand(DoctrineContext c, float2 site)
        {
            var memory = c.Observation.Influence.Tactics;
            if (memory.Assault.Paused is not { } wave || c.Observation.Economy.ActiveExtractors == 0 || c.Planned(107) < 2)
                return true;
            int2 cell = c.Cell(site);
            if ((!wave.Mine.HasValue || math.any(wave.Mine.Value != cell)) &&
                math.distancesq((float2)cell, memory.Assault.Contact) > 25) return true;
            if (memory.DeferredMineWave != wave.Number)
            {
                memory.DeferredMineWave = wave.Number;
                c.Commands.Emit(AiEventKind.MineExpansionDeferred, pos: site,
                    task: new AtlasTacticalOption { HasMine = true, Mine = cell, Wave = wave.Number });
            }
            return false;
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

        // 开矿、施工、维修和回收全部交给现场工程兵。
        static void ReplaceWorker(DoctrineContext c, FriendlyUnit core)
        {
            if (Active(c, core, out _) || (c.Large ? c.Planned(106) >= 6 : c.Budget.Worker)) return;
            if (!c.Large && !CoreAvailable(c, core)) return;
            if (c.Catalog.Value.TryGetById(106, out var worker) &&
                (c.Large || AtlasFactoryPolicy.CanLaunch(c, core, worker)) && Site(c, core, worker, out var exit))
                c.Commands.Work(core, WorkKind.Production, worker, exit);
        }

        static void Build(StrategicPlan p,DoctrineContext c,FriendlyUnit u)
        {
            if(Active(c,u,out _) || !c.Large && c.Manager.HasComponent<FactoryEgress>(u.Entity)) return;
            var econ=c.Observation.Economy;
            ushort id=0;
            var deposit=p.Deposit;
            if(c.Large)
            {
                deposit=c.Expansion(u,107);
                int factories=c.Planned(108);
                int generators=c.Planned(109);
                if(generators==0 || (p.Recovery || econ.EnergyGeneration<math.max(36, econ.EnergyDemand+24)) &&
                    !Pending(c,109)) id=109;
                else if(!p.Recovery && factories==0 && c.Planned(107)>0) id=108;
                else if(deposit.HasValue && c.Planned(107)<6) id=107;
                else if(!p.Recovery && factories<c.Macro.FactoriesPerSeat) id=108;
                else if(!Pending(c,109) && generators<2+factories) id=109;
            }
            else
            {
                bool collect = DepositPlanning.Select(c, u, 107, true, out var target, out var approach,
                    c.AtlasOpening.IsSupported() ? SafeToExpand : null);
                if (p.EstablishIncome && !collect && !c.Budget.IncomePending &&
                    !p.Recovery && c.Wrecks.Count == 0)
                {
                    DepositPlanning.Travel(c, u, 107, default, null);
                    c.Commands.Move(u, c.Routes.ScoutNearHome(c, u), AiObjectiveKind.Scout);
                    return;
                }
                bool explore = false;
                var need = p.Recovery ? BuildNeed.None : c.Budget.FactorySupply(collect, out explore);
                if (need == BuildNeed.None) need = p.NextBuild(u, false, collect, collect);
                if ((explore || p.Expand && c.Planned(107) == 1) &&
                    !c.Budget.IncomePending && c.Wrecks.Count == 0 &&
                    need is BuildNeed.None or BuildNeed.Income && (!collect || approach.HasValue))
                {
                    // A scout may have found a distant deposit while the approaches to home
                    // are still unexplored. Search the closer gap before committing to the trip.
                    var near = c.Routes.ScoutNearHome(c, u);
                    var home = c.Center(c.Observation.Home);
                    if (math.any(near != c.Cell(u.Pose.Position)) && (!collect ||
                        math.distance(home, c.Center(near)) + u.Definition.Combat.OpticalRange <
                        math.distance(home, c.Center(target))))
                    {
                        DepositPlanning.Travel(c, u, 107, default, null);
                        c.Commands.Move(u, near, AiObjectiveKind.Scout);
                        return;
                    }
                }
                // A reachable site may be worth waiting for, but only funded travel
                // commits the site and its cost. Reclaim is still useful while waiting.
                if (need == BuildNeed.Income &&
                    c.Catalog.Value.TryGetById(107, out var mine) && !c.Budget.CanFund(u, mine, WorkKind.Construction))
                {
                    ((Budget)c.Budget).UnfundedMine = true;
                    if (c.Wrecks.Count == 0)
                    {
                        DepositPlanning.Travel(c, u, 107, default, null);
                        c.Commands.Move(u, c.Cell(u.Pose.Position), AiObjectiveKind.Defend);
                        return;
                    }
                    need = BuildNeed.None;
                }
                if (DepositPlanning.Travel(c, u, 107, target, need == BuildNeed.Income ? approach : null)) return;
                deposit = target;
                id = need switch
                {
                    BuildNeed.Power => 109, BuildNeed.Production => 108, BuildNeed.Income => 107, _ => (ushort)0
                };
            }
            if(id!=0 && c.Catalog.Value.TryGetById(id,out var def))
            {
                // 没有开工预算时，无须遍历所有建筑格。重建母厂仍需分辨场地和资金两种阻碍。
                if (!c.Large && id != 107 && !(id == 108 && ((Budget)c.Budget).NeedsFactoryRebuild) &&
                    !c.Budget.CanFund(u, def, WorkKind.Construction)) return;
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
                    if (c.AtlasOpening.IsSupported() && def.Identity.IsUniversalFactory)
                        ((Budget)c.Budget).FactorySiteAvailable ??= false;
                    if(def.Identity.IsStructure) ApproachConstructionSite(c,u,def);
                    return;
                }
                if(!c.CanPlace(def,pos))
                {
                    if(id==107 && math.distance(pos,u.Pose.Position)<def.ChassisRadius+u.Definition.ChassisRadius &&
                        Site(c,u,u.Definition,out var stance))
                        c.Commands.Move(u,c.Cell(stance),AiObjectiveKind.Contest);
                    return;
                }
                if (id == 107 && c.AtlasOpening.IsSupported())
                    c.Commands.Emit(AiEventKind.BuilderArrived, u.Id, def:def, pos:pos);
                if (c.AtlasOpening.IsSupported() && def.Identity.IsUniversalFactory)
                    ((Budget)c.Budget).FactorySiteAvailable = true;
                bool emergencyPower = false;
                if (c.AtlasOpening.IsSupported() && id != 107 &&
                    !((Budget)c.Budget).ProtectIncome(c.Budget.Quote(u, def,
                        def.Identity.IsStructure ? WorkKind.Construction : WorkKind.Production)))
                {
                    emergencyPower = id == 109 && !c.Budget.Generator && !c.Budget.PowerPending && !c.Budget.IncomePending;
                    if (!emergencyPower)
                    {
                        c.Commands.Emit(AiEventKind.MineBudgetDeferred, u.Id, def:def);
                        return;
                    }
                }
                c.Commands.Move(u,c.Cell(u.Pose.Position),AiObjectiveKind.Defend,c.Large ? null : u.Pose.Position);
                float draw=def.Combat.EnergyCost*u.Definition.Economy.BuildPower/def.Combat.BuildTime;
                if(c.Large) draw*=c.Macro.BuildPowerMultiplier;
                bool defer=c.Large && id==109 && p.Recovery && econ.PendingRecoveryEnergyDemand+draw>econ.EnergyGeneration;
                c.Commands.Work(u,def.Identity.IsStructure?WorkKind.Construction:WorkKind.Production,def,pos,
                    status:defer?WorkStatus.Paused:WorkStatus.Active,
                    beforeOrder:emergencyPower ? AiEventKind.EmergencyPowerThenRetryMine : null,
                    initialModule: !c.Large && def.Identity.IsUniversalFactory
                        ? AtlasFactoryPolicy.InitialModule(c, p, def, pos) : FactoryModuleKind.Land);
                return;
            }
            foreach(var ally in c.Allies)
                if(ally.Seat==u.Seat && ally.Id != u.Id && !ally.IsSite && ally.Health<ally.Definition.Combat.MaxHealth &&
                    (c.Large || ally.Definition.Identity.IsStructure || ally.Definition.Identity.Domain != CombatDomain.Air) &&
                    math.distance(ally.Pose.Position,u.Pose.Position)<=u.Definition.Economy.WorkRange)
                { c.Commands.Work(u,WorkKind.Repair,ally.Definition,ally.Pose.Position,ally.Id); return; }
            if(c.Wrecks.Count>0)
            {
                var wreck=c.Wrecks[0];
                c.Commands.Reclaim(u,wreck.id,wreck.cell);
                c.Commands.Move(u,ReachableGoal(c,u,wreck.cell),AiObjectiveKind.Contest);
            }
            else if (!c.Large)
            {
                if (econ.ActiveExtractors == 0 && !c.Budget.IncomePending)
                    c.Commands.Move(u, c.Routes.Explore(c, u, c.Observation.Search), AiObjectiveKind.Scout);
            }
            else if(econ.ActiveExtractors == 0)
                c.Commands.Move(u,ReachableGoal(c,u,c.Observation.Search),AiObjectiveKind.Scout);
        }

        // Walk to a legal work stance when all sites within the builder's current reach are full.
        static void ApproachConstructionSite(DoctrineContext c,FriendlyUnit builder,UnitDefinitionBlob product)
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
                    return;
                }
            }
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

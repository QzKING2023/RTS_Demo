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
            internal int Engineers { get; private set; }
            internal int AdvancedEngineers { get; private set; }
            internal TechTier FactoryTier { get; private set; }
            internal bool FactoryUpgrading, BuildingColossus;
            internal TechTier EngineerTier { get; private set; }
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
                if (!AtlasBuilding.IsEngineer(def.Identity.UnitId)) return;
                Engineers++;
                if (def.Identity.UnitId == 169) AdvancedEngineers++;
                if (def.Identity.Tier > EngineerTier) EngineerTier = def.Identity.Tier;
            }

            internal override bool CanFund(in WorkQuote quote)
            {
                if (quote.Order.Kind == WorkKind.FactoryUpgrade) return CanSubmit(quote);
                if (!CanSubmit(quote)) return false;
                // 额外母厂的库存偏好只约束原规则。绑定后由选择者决定是否承担开工风险。
                if (c.EconomyDecision != null || !quote.Product.Identity.IsUniversalFactory || Producers == 0) return true;
                var e = c.Observation.Economy;
                return !e.MassStalled && !e.EnergyStalled &&
                    (e.MassStored >= 60f || e.MassGeneration > e.MassDemand) &&
                    (e.EnergyStored >= 180f || e.EnergyGeneration > e.EnergyDemand);
            }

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
                if (c.EconomyDecision != null)
                {
                    c.EconomyDecision.ManageDemand(c, this);
                    return;
                }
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
                    bool saveMass = e.MassStalled && (FactoryUpgrading || BuildingColossus) &&
                        product.Identity.Tier < TechTier.T3 && IsCombat(product);
                    bool suspend = (conserve || saveMass) && job.Kind == WorkKind.Production &&
                        !AtlasBuilding.IsEngineer(job.UnitId);
                    if (suspend || job.Status == WorkStatus.Paused)
                        SetPaused(ref orders.ElementAt(index), suspend, Remaining(job, product));
                    if (!suspend && (e.MassStalled || e.EnergyStalled))
                        orders.ElementAt(index).ResumeRequested = true;
                }
                if (e.MassStalled || e.EnergyStalled) ResumeTacticalMissiles();
            }

            void ResumeTacticalMissiles()
            {
                if (!c.AtlasOpening.IsSupported() || c.Production != null || c.Schedule != null ||
                    c.Colossus != null || c.BaseDecision != null || !c.Manager.HasComponent<AtlasProfilePolicy>(c.Match))
                    return;

                var mode = c.Manager.GetComponentData<AtlasProfilePolicy>(c.Match).GetMode(c.Seat.SeatIndex);
                var style = c.AtlasProfile.Archetype;
                if (mode != AtlasProfileMode.Seeded && mode != style) return;
                if (style is not (AtlasProfileMode.Standard or AtlasProfileMode.Aggro or
                    AtlasProfileMode.Defense or AtlasProfileMode.Tech))
                    return;

                // 随机抽到标准原型也只补传战术导弹。核弹仅在显式标准模式下参与。
                foreach (var silo in c.Allies)
                {
                    if (silo.Seat != c.Seat.SeatIndex || silo.IsSite) continue;
                    var id = silo.Definition.Identity.UnitId;
                    if (id != AtlasStrategicRules.TacticalMissileSiloId &&
                        (id != AtlasStrategicRules.StrategicNuclearSiloId || mode != AtlasProfileMode.Standard)) continue;
                    if (!c.Manager.GetComponentData<AtlasBuilding>(silo.Entity).IsDeployed ||
                        !c.Manager.HasComponent<AtlasMissileSiloState>(silo.Entity) ||
                        !c.Manager.HasComponent<EnergyConsumer>(silo.Entity))
                        continue;
                    var state = c.Manager.GetComponentData<AtlasMissileSiloState>(silo.Entity);
                    var power = c.Manager.GetComponentData<EnergyConsumer>(silo.Entity);
                    if (!state.ProducingMissile || state.Paused || state.LoadedMissiles != 0 || power.Paused || power.Suspended ||
                        c.Manager.HasComponent<LatticeConnection>(silo.Entity) &&
                        c.Manager.GetComponentData<LatticeConnection>(silo.Entity).Disconnected) continue;
                    c.Commands.RequestStrategic(silo, AtlasStrategicCommandKind.ProduceMissile, resumeRequested: true);
                }
            }

            internal void ChangeOrder(ref WorkOrder order, bool pause, UnitDefinitionBlob product) =>
                SetPaused(ref order, pause, Remaining(order, product));

            internal override void Prepare()
            {
                base.Prepare();
                var mobile = c.Colossus == null ? null : AtlasColossusCommand.Units(c);
                // 暂时没有生产者指派的有效订单仍占用补员名额。
                var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
                foreach (int index in c.Orders.Active)
                {
                    var job = orders[index];
                    if (job.SeatIndex != c.Seat.SeatIndex || job.Status > WorkStatus.Paused) continue;
                    if (mobile != null && job.Kind == WorkKind.Production &&
                        mobile.TryGetValue(job.ProducerId, out var producer))
                        IncludeColossusOrder(producer, job);
                    FactoryUpgrading |= job.Kind == WorkKind.FactoryUpgrade && job.Status == WorkStatus.Active;
                    BuildingColossus |= job.Kind == WorkKind.Construction && job.UnitId == 122 && job.Status == WorkStatus.Active;
                    if (job.Kind == WorkKind.Production && AtlasBuilding.IsEngineer(job.UnitId) &&
                        countedOrders.Add(job.Id) && c.Catalog.Value.TryGetById(job.UnitId, out var engineer))
                        Count(engineer, true);
                }
                foreach (var actor in builders)
                {
                    if (!actor.Definition.Identity.IsUniversalFactory) continue;
                    var line = c.Factory(actor);
                    if (AtlasFactoryPolicy.Deployed(c, actor) && line.BaseTier > FactoryTier)
                        FactoryTier = line.BaseTier;
                    if (line.Retooling) ReserveLine(actor, line.PendingRetool);
                }
                foreach (var queued in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match))
                {
                    if (mobile != null && mobile.TryGetValue(queued.FactorySimId, out var colossus))
                    {
                        ReserveColossusSwitch(colossus, queued);
                        continue;
                    }
                    var actor = builders.Find(u => u.Id == queued.FactorySimId);
                    if (actor.Id != 0) ReserveLine(actor, queued);
                }
            }

            void ReserveLine(FriendlyUnit actor, FactoryRetoolCommand command)
            {
                FactoryUpgrading |= command.UpgradeBaseTier != 0;
                if (c.Schedule != null && command.UpgradeBaseTier != 0)
                {
                    var upgrade = Quote(actor, actor.Definition, WorkKind.FactoryUpgrade, upgrade: command.UpgradeBaseTier);
                    if (CanSubmit(upgrade) && countedOrders.Add(command.NewOrderId)) Reserve(upgrade);
                    return;
                }
                if (!c.Catalog.Value.TryGetById(command.TargetUnitId, out var product)) return;
                if (AtlasBuilding.IsEngineer(command.TargetUnitId) && product.Identity.Tier > EngineerTier)
                    EngineerTier = product.Identity.Tier;
                var quote = Quote(actor, product);
                if (c.Schedule != null && work.TryGetValue(actor.Id, out var prior) &&
                    prior.Kind == WorkKind.Production && prior.Id == c.Factory(actor).ActiveOrderId && prior.Progress < 1)
                    quote = QuoteSwitch(actor, product, prior);
                if (!CanSubmit(quote) || !countedOrders.Add(command.NewOrderId)) return;
                Reserve(quote);
                c.ReserveSite(product, command.ExitPosition, command.NewOrderId);
            }

            internal WorkQuote QuoteSwitch(FriendlyUnit actor, UnitDefinitionBlob target, WorkOrder prior)
            {
                var order = Quote(actor, target).Order;
                order.Progress = UniversalFactoryMath.QuoteRetool(prior, target, c.Observation.Economy.UsesEnergy).Progress;
                return new WorkQuote(order, target, true);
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
            bool controlsLines = c.Schedule?.Decide != null;
            if (controlsLines)
            {
                var memory = c.Observation.Influence;
                memory.PendingFactoryUpgrade = memory.PendingFactoryUpgradeSince = memory.FactorySurplusSince = 0;
                memory.PendingFactoryUpgradeTier = default;
            }
            bool shortage = budget.NeedsPower;
            var busy = AtlasMobility.Run(c);
            if (c.Colossus != null)
                foreach (var actor in c.Allies)
                    if (actor.Seat == c.Seat.SeatIndex && c.DirectColossus(actor.Definition.Identity.UnitId))
                        busy.Add(actor.Id);
            // 缺电时规则仍能应急。额外响应不开放产线决策，也不能改由普通轮转代选。
            if (!c.ProductionDue && controlsLines)
                foreach (var factory in c.Allies)
                    if (AtlasFactoryPolicy.Deployed(c, factory)) busy.Add(factory.Id);
            FriendlyUnit candidate = default;
            if (c.EconomyDecision != null) c.EconomyDecision.AssignBuilders(c);
            else candidate = AssignBuilders(c, budget, shortage);
            int target = !budget.HasMiningIncome || shortage ? 1 :
                budget.FactoryTier == TechTier.T3 || budget.BuildingColossus
                    ? math.clamp(2 + budget.Producers, 3, 5) : math.clamp(1 + budget.Producers, 2, 4);
            if (c.EconomyDecision != null)
            {
                // 先预留工程，再交给同席排产。没有候选或选择保持时也不让补员、应急和升级规则代选。
                c.Schedule?.Run(c, busy);
                if (c.Production != null && c.Schedule?.Choose == null)
                    RotateFactories(c, budget, busy, shortage, target);
                AtlasElasticTeacher.Run(c, busy, false);
                AtlasFrontCombat.Run(c);
                return;
            }

            // 首矿投产前先保住一名施工者。核心无法接单时再由母厂补员。
            bool scheduled = controlsLines && c.ProductionDue && c.Schedule.Run(c, busy);
            bool automatic = c.Schedule?.Choose == null;
            if (automatic) TrainEngineers(c, budget, busy, shortage, target);
            else if (controlsLines && c.ProductionDue && !scheduled) TrainAtCores(c, budget, busy, 1);

            // 规则仍可安排核心和其他建筑，不能覆盖策略的保留、等待或拒绝。
            var ruleBusy = busy;
            if (controlsLines)
            {
                ruleBusy = new HashSet<uint>(busy);
                foreach (var factory in c.Allies)
                    if (AtlasFactoryPolicy.Deployed(c, factory)) ruleBusy.Add(factory.Id);
            }
            // 只在应急规则选择专精时排除核心，保留其他产线响应和后续科技决策。
            var reservedCores = c.BaseDecision?.ReserveCores(c, ruleBusy);
            AtlasResponse.Run(c, ruleBusy, !shortage && budget.Engineers >= target);
            if (reservedCores != null) ruleBusy.ExceptWith(reservedCores);
            AtlasTechnology.Run(c, ruleBusy, candidate);
            AtlasElasticTeacher.Run(c, ruleBusy, !shortage && budget.Engineers >= target);
            if (automatic) RotateFactories(c, budget, busy, shortage, target);
            else if (!controlsLines && c.ProductionDue && !c.Schedule.Run(c, busy)) TrainAtCores(c, budget, busy, 1);
            AtlasFrontCombat.Run(c);
        }

        static void TrainEngineers(DoctrineContext c, Budget budget, HashSet<uint> busy, bool shortage, int target)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.TrainEngineers);
            var e = c.Observation.Economy;
            if (!shortage && budget.HasMiningIncome && budget.FactoryTier == TechTier.T3 &&
                !e.MassStalled && !e.EnergyStalled)
                foreach (var factory in c.Allies)
                {
                    if (budget.AdvancedEngineers >= 3 || budget.Engineers >= 5) break;
                    if (AtlasFactoryPolicy.Deployed(c, factory) && !busy.Contains(factory.Id) &&
                        c.Factory(factory).BaseTier == TechTier.T3 && AtlasRotation.TryProduce(c, factory, true, 169))
                        busy.Add(factory.Id);
                }
            TrainAtCores(c, budget, busy, target);
            // 核心无法补员时先留出产线。其余母厂按敌情、科技、常规轮转的顺序各选一次。
            foreach (var line in c.Allies)
            {
                if (budget.Engineers >= target) break;
                if (line.Seat == c.Seat.SeatIndex && !line.IsSite && line.Definition.Identity.IsUniversalFactory &&
                    !busy.Contains(line.Id) && line.Id != c.Observation.Influence.PendingFactoryUpgrade &&
                    (c.Factory(line).BaseTier != TechTier.T3 ||
                        budget.AdvancedEngineers < 3 && !e.MassStalled && !e.EnergyStalled) &&
                    AtlasRotation.TryProduce(c, line, true)) busy.Add(line.Id);
            }
            if (!shortage && budget.EngineerTier < TechTier.T2 && budget.Engineers < 4 &&
                budget.FactoryTier == TechTier.T2)
                foreach (var factory in c.Allies)
                {
                    if (!AtlasFactoryPolicy.Deployed(c, factory) || busy.Contains(factory.Id) ||
                        factory.Id == c.Observation.Influence.PendingFactoryUpgrade ||
                        c.Factory(factory).BaseTier != TechTier.T2 || !AtlasRotation.TryProduce(c, factory, false, 168)) continue;
                    busy.Add(factory.Id);
                    break;
                }
        }

        static void TrainAtCores(DoctrineContext c, Budget budget, HashSet<uint> busy, int target)
        {
            foreach (var core in c.Allies)
            {
                if (budget.Engineers >= target) break;
                if (core.Seat != c.Seat.SeatIndex || core.IsSite || !core.Definition.Identity.IsCommandCore ||
                    busy.Contains(core.Id) || Active(c, core, out _) || !CoreAvailable(c, core)) continue;
                TrainEngineer(c, core);
                busy.Add(core.Id);
            }
        }

        static void RotateFactories(DoctrineContext c, Budget budget, HashSet<uint> busy, bool shortage, int target)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.RotateFactories);
            if (c.ProductionDue && c.Production is { } binding)
            {
                if (busy.Contains(binding.FactoryId))
                {
                    var reason = AtlasProductionStatus.UpstreamBusy;
                    foreach (var command in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true))
                        if (command.FactorySimId == binding.FactoryId)
                            reason = command.UpgradeBaseTier != 0 ? AtlasProductionStatus.UpgradePending
                                : AtlasProductionStatus.CommandPending;
                    binding.Record(c.Tick, reason);
                }
                else if (shortage || budget.Engineers < target)
                    binding.Record(c.Tick, shortage ? AtlasProductionStatus.PowerShortage
                        : AtlasProductionStatus.EngineerShortage);
            }
            if (!shortage && budget.Engineers >= target)
                foreach (var line in c.Allies)
                    if (!busy.Contains(line.Id) && (c.EconomyDecision == null || line.Id == c.Production.FactoryId))
                        AtlasRotation.TryProduce(c, line, false);
        }

        static bool CanExpandProduction(DoctrineContext c, Budget budget)
        {
            var e = c.Observation.Economy;
            if (AtlasTechnology.ShouldThrottleProduction(c) || budget.Producers >= 5 || e.MassStalled || e.EnergyStalled ||
                e.ActiveExtractors < math.max(2, budget.Producers + 1 + c.AtlasProfile.ExtraFactoryMineLead) ||
                e.EnergyGeneration < e.EnergyDemand * .85f) return false;
            float capacity = 0;
            foreach (var actor in c.Allies)
            {
                if (actor.Seat != c.Seat.SeatIndex || actor.Definition.Identity.UnitId != 108) continue;
                if (actor.IsSite) capacity += 12f;
                else if (AtlasFactoryPolicy.Deployed(c, actor))
                    capacity += c.Factory(actor).BaseTier switch { TechTier.T3 => 36f, TechTier.T2 => 20f, _ => 12f };
            }
            return e.MassGeneration >= capacity * (.75f * c.AtlasProfile.ExtraFactorySurplusScale) ||
                e.MassStorageCap > 0 && e.MassStored >= math.min(200f, e.MassStorageCap * .65f) &&
                e.MassGeneration > e.MassDemand;
        }

        static bool WantsPower(DoctrineContext c, Budget budget)
        {
            var e = c.Observation.Economy;
            if (budget.PowerPending || !budget.HasMiningIncome || budget.Producers == 0 || e.MassStalled) return false;
            var tier = budget.FactoryTier;
            float desired = e.MassGeneration * 4.2f + budget.Upkeep;
            if (e.ActiveExtractors >= 2) desired = math.max(desired, e.EnergyDemand + 24f);
            if (tier == TechTier.T1 && (e.ActiveExtractors >= 3 || budget.Producers >= 2))
                desired = math.max(desired, 84f);
            if (tier == TechTier.T2 && e.MassGeneration >= 24f) desired = math.max(desired, 156f);
            return e.EnergyGeneration < desired;
        }

        static ushort SelectGeneratorId(DoctrineContext c, FriendlyUnit worker, bool emergency)
        {
            if (emergency) return 109;
            var e = c.Observation.Economy;
            var tier = worker.Definition.Identity.Tier;
            if (tier >= TechTier.T3 && e.MassGeneration >= 28f && e.EnergyGeneration >= 120f) return 171;
            if (tier >= TechTier.T2 && e.MassGeneration >= 12f && e.EnergyGeneration >= 36f) return 170;
            return 109;
        }

        static FriendlyUnit AssignBuilders(DoctrineContext c, Budget budget, bool shortage)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.AssignBuilders);
            var stats = decision.counter;
            var pendingWalkers = new Dictionary<uint, int>();
            bool surplus = CanExpandProduction(c, budget);
            FriendlyUnit candidate = default;
            bool assignedDefense = false;
            AtlasGreedyMine.BeginDecision(c);
            // 巨像工地优先让 T3 工程兵加入，避免先到的低阶工程兵占满协助名额。
            for (int pass = 0; pass < (budget.BuildingColossus ? 2 : 1); pass++)
            foreach (var worker in c.Allies)
            {
                stats?.Candidate();
                if (budget.BuildingColossus && (worker.Definition.Identity.UnitId == 169) != (pass == 0))
                {
                    stats?.Reject(DecisionReject.WrongPass);
                    continue;
                }
                if (worker.Seat != c.Seat.SeatIndex) { stats?.Reject(DecisionReject.WrongSeat); continue; }
                if (worker.IsSite) { stats?.Reject(DecisionReject.Site); continue; }
                if (!AtlasBuilding.IsEngineer(worker.Definition.Identity.UnitId)) { stats?.Reject(DecisionReject.NotEngineer); continue; }
                if (Active(c, worker, out _)) { stats?.Reject(DecisionReject.Active); continue; }
                if (c.Manager.HasComponent<FactoryEgress>(worker.Entity)) { stats?.Reject(DecisionReject.Egress); continue; }
                if (AtlasEngineering.ContinueReclaim(c, worker, shortage)) { stats?.Reject(DecisionReject.Reclaim); continue; }
                if (!budget.PowerPending && (shortage || !budget.Generator && budget.HasMiningIncome))
                    Construct(c, worker, SelectGeneratorId(c, worker, true));
                else if (!shortage && budget.Generator && budget.HasMiningIncome && !budget.ProducerPending &&
                    budget.Producers == 0)
                    Construct(c, worker, 108);
                else if (candidate.Id == 0 && AtlasTechnology.CanConsiderColossus(c, worker))
                    candidate = worker;
                else if (!assignedDefense && !shortage && budget.HasMiningIncome && budget.Generator &&
                    budget.Producers > 0 && AtlasResponse.TryDefend(c, worker))
                    assignedDefense = true;
                else Expand(c, budget, worker, !shortage && surplus, pendingWalkers);
            }
            return candidate;
        }

        static void Expand(DoctrineContext c, Budget budget, FriendlyUnit worker, bool surplus, Dictionary<uint, int> pendingWalkers)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.Expand);
            if (!budget.NeedsPower && WantsPower(c, budget) &&
                Construct(c, worker, SelectGeneratorId(c, worker, false))) return;
            if (AtlasEngineering.TryAssist(c, worker, pendingWalkers)) return;
            if (budget.HasMiningIncome && budget.Producers > 0 &&
                AtlasEngineering.TryReclaim(c, worker, nearbyOnly: true)) return;
            if (surplus && budget.Generator && !budget.ProducerPending && budget.Producers > 0 &&
                TryBuildExtraFactory(c, budget, worker)) return;
            if (!AtlasGreedyMine.TryBuild(c, worker))
                AtlasEngineering.TryReclaim(c, worker, nearbyOnly: false);
        }

        static bool TryBuildExtraFactory(DoctrineContext c, Budget budget, FriendlyUnit worker)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.ExtraFactory);
            if (!c.Catalog.Value.TryGetById(108, out var factory) ||
                !budget.CanFund(worker, factory, WorkKind.Construction)) return false;
            if (!AtlasFactoryPolicy.WantsNavalModule(c, budget.Producers) ||
                !AtlasFactoryPolicy.TryFindCoastalFactorySite(c, worker, factory, out var site, out var stance))
                return Construct(c, worker, 108);

            if (DepositPlanning.CanWork(c, worker, factory, site, worker.Pose.Position))
            {
                c.Commands.Move(worker, c.Cell(worker.Pose.Position), AiObjectiveKind.Defend, worker.Pose.Position);
                c.Commands.Work(worker, WorkKind.Construction, factory, site, initialModule: FactoryModuleKind.Naval);
            }
            else
            {
                c.Commands.Move(worker, ReachableGoal(c, worker, stance), AiObjectiveKind.Contest, c.Center(stance));
                budget.ProducerPending = true;
            }
            return true;
        }

        static bool Construct(DoctrineContext c, FriendlyUnit worker, ushort id)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.Construct);
            if (!c.Catalog.Value.TryGetById(id, out var def)) return false;
            if (!Site(c, worker, def, out var position))
            {
                if (!ApproachConstructionSite(c, worker, def)) return false;
                if (def.Identity.IsUniversalFactory) c.Budget.ProducerPending = true;
                else c.Budget.PowerPending = true;
                return true;
            }
            c.Commands.Move(worker, c.Cell(worker.Pose.Position), AiObjectiveKind.Defend, worker.Pose.Position);
            var module = def.Identity.IsUniversalFactory
                ? AtlasFactoryPolicy.SelectInitialModule(c, id, position, c.Budget.Producers) : FactoryModuleKind.Land;
            if (module == FactoryModuleKind.None) return false;
            c.Commands.Work(worker, WorkKind.Construction, def, position, initialModule: module);
            return c.Assignment(worker).OrderId != 0;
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
            using var decision = DecisionProbe.Measure(DecisionModule.ApproachConstruction);
            var stats = decision.counter;
            var origin=c.Cell(builder.Pose.Position);
            for(int ring=1;ring<=LargeMatchSettings.ConstructionSearchRadius;ring++)
            for(int y=-ring;y<=ring;y++)
            for(int x=-ring;x<=ring;x++)
            {
                if(math.max(math.abs(x),math.abs(y))!=ring) continue;
                var site=origin+new int2(x,y);
                stats?.Candidate();
                if (c.Observation.Deposits.Contains(site)) { stats?.Reject(DecisionReject.Deposit); continue; }
                if (!c.Free(product,c.Center(site))) { stats?.Reject(DecisionReject.Blocked); continue; }
                if (c.Map.Value.HeightField.IsCreated)
                {
                    var point = c.Center(site);
                    ushort id = product.Identity.UnitId;
                    if (!TrafficScore(c, id, BuildingGrid.At(id, point, c.Map.Value.CellSize), out _, out _))
                    {
                        stats?.Reject(DecisionReject.Traffic);
                        continue;
                    }
                    if (product.Identity.IsUniversalFactory && !AtlasFactoryPolicy.HasLandExit(c, id, point) &&
                        !AtlasFactoryPolicy.HasAlternativeExit(c, id, point) ||
                        !PreservesExits(c, product, point)) { stats?.Reject(DecisionReject.Exit); continue; }
                }
                for(int d=0;d<4;d++)
                {
                    var stance=site+new int2(d==0?1:d==1?-1:0,d==2?1:d==3?-1:0);
                    if(c.Map.Value.HeightField.IsCreated && (math.all(stance == origin) ||
                        !DepositPlanning.CanWork(c, builder, product, c.Center(site), c.Center(stance))) ||
                        !c.Free(builder.Definition,c.Center(stance),ignoreActor:builder.Id) ||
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

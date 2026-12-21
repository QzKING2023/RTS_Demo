using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal abstract partial class SeatBudget
    {
        protected readonly List<FriendlyUnit> builders = new();
        internal bool CapacityPending { get; private protected set; }
        protected virtual bool RestoringCapacity => false;
        bool NoMine => !HasMiningIncome;
        internal bool NeedsRecovery => c.Observation.Economy.UsesEnergy &&
            (c.Observation.Economy.EnergyStalled || c.Observation.Economy.MassStalled || WaitingForPower ||
             Available.x < 0 || NoMine && IncomePending || RestoringCapacity);

        internal float2 ActiveDemand => Demand(false);
        internal float2 RecoveryDemand => Demand(true);

        protected bool Assigned(FriendlyUnit actor, WorkOrder proposal, out WorkOrder job)
        {
            if (actor.Id != proposal.ProducerId) return work.TryGetValue(actor.Id, out job);
            job = proposal;
            return true;
        }

        float2 Demand(bool restart, WorkOrder proposal = default)
        {
            float2 total = new(0, Upkeep + (restart ? PausedUpkeep : 0));
            HashSet<uint> counted = new();
            foreach (var actor in builders)
            {
                if (!Assigned(actor, proposal, out var job) || !restart && job.Status == WorkStatus.Paused ||
                    job.Id != 0 && !counted.Add(job.Id)) continue;
                total += Rate(job, restart, proposal);
            }
            return total;
        }

        protected float DirectPower(WorkOrder job, bool restart, WorkOrder proposal, float2 target, bool mobileOnly = false)
        {
            float direct = 0;
            foreach (var actor in builders)
            {
                var profile = actor.Definition.Economy;
                if (!Assigned(actor, proposal, out var other) || !restart && other.Status != WorkStatus.Active ||
                    other.Id != job.Id || job.Id == 0 && actor.Id != job.ProducerId ||
                    mobileOnly && actor.Definition.Identity.IsStructure ||
                    math.distancesq(actor.Pose.Position, target) > profile.WorkRange * profile.WorkRange) continue;
                direct += profile.BuildPower;
            }
            return direct;
        }

        protected virtual float Power(WorkOrder job, bool restart, WorkOrder proposal) =>
            DirectPower(job, restart, proposal, job.Kind == WorkKind.Repair ?
                c.Allies.Find(a => a.Id == job.TargetId).Pose.Position : job.Position);

        float2 Rate(WorkOrder job, bool restart, WorkOrder proposal = default)
        {
            if (!c.Catalog.Value.TryGetById(job.UnitId, out var product)) return default;
            float power = Power(job, restart, proposal);
            var cost = QuoteCosts(job, product, out float time, out float remaining);
            if (time <= 0) return default;
            return cost * math.min(remaining * MatchState.TickRate, power / time);
        }

        internal bool WaitingForPower => PausedUpkeep > 0 ||
            Paused.y > 0 && (c.Observation.Economy.EnergyStallTicks > 0 || Paused.y > c.Observation.Economy.EnergyStored);

        // A legal replacement for the last extractor may use the remaining stock
        // first. The displaced work stays committed and keeps its paid progress.
        bool CanRestoreIncome(WorkKind kind, UnitDefinitionBlob product) =>
            kind == WorkKind.Construction && product.Economy.ExtractionRate > 0 &&
            NoMine && !IncomePending && !PowerPending &&
            product.Combat.MassCost > Available.x && product.Combat.MassCost <= FundingLimit.x &&
            product.Combat.EnergyCost <= FundingLimit.y;

        // Reserve the last battery charge for a real replacement order. Once it
        // finishes, its own output can fund the remaining work on the paused line.
        bool CanRestorePower(WorkKind kind, UnitDefinitionBlob product) =>
            c.AtlasOpening.IsSupported() && kind == WorkKind.Construction &&
            product.Economy.EnergyGeneration > 0 && Generation.y == 0 && !PowerPending &&
            product.Combat.MassCost <= Available.x && product.Combat.EnergyCost > Available.y &&
            product.Combat.EnergyCost <= c.Observation.Economy.EnergyStored;

        // A second crew competes for the last battery charge just like a factory.
        // Only protect a reachable plant. Mining can still supply missing mass.
        uint protectedGenerator;
        bool ProtectPendingGenerator(ushort generatorId)
        {
            var economy = c.Observation.Economy;
            if (Generation.y > 0 || !PowerPending || economy.EnergyStalled ||
                Upkeep == 0 && Available.x >= 0 && Available.y > .01f ||
                !c.Catalog.Value.TryGetById(generatorId, out var plant)) return false;
            float least = float.PositiveInfinity;
            foreach (var order in work.Values)
            {
                if (order.Kind != WorkKind.Construction || order.UnitId != generatorId || order.Id == 0 ||
                    order.Progress >= 1 || Rate(order, true).y <= 0) continue;
                var due = Remaining(order, plant);
                if (due.y > economy.EnergyStored + .00003f || Generation.x == 0 && due.x > economy.MassStored + .00003f ||
                    due.y > least || due.y == least && order.Id >= protectedGenerator) continue;
                protectedGenerator = order.Id;
                least = due.y;
            }
            if (protectedGenerator == 0) return false;
            SetConsumers(true);
            ChangeWork(true);
            return true;
        }

        bool WaitingForGeneratorEnergy(ushort generatorId, out UnitDefinitionBlob plant)
        {
            plant = default;
            var economy = c.Observation.Economy;
            if (Generator || !c.Catalog.Value.TryGetById(generatorId, out plant) ||
                economy.EnergyStored >= plant.Combat.EnergyCost || !economy.EnergyStalled && ActiveDemand.y > 0)
                return false;
            float needed = plant.Combat.EnergyCost;
            foreach (var order in work.Values)
                if (order.Kind == WorkKind.Construction && order.UnitId == generatorId)
                    needed = math.min(needed, Remaining(order, plant).y);
            return economy.EnergyStored < needed;
        }

        // Check after the doctrine has renewed (or dropped) a travelling builder's
        // reservation. An invalid site must not keep a line paused indefinitely.
        internal void ResumeWork(StrategicPlan plan)
        {
            if (protectedGenerator != 0 ||
                c.AtlasOpening.IsSupported() && Generation.y == 0 && PowerPending && Available.y < 0) return;
            var economy = c.Observation.Economy;
            if (c.AtlasOpening.IsSupported() && (economy.MassStalled || Paused.x > 0 && !economy.EnergyStalled))
            {
                // 供给已经足够时，让仍在等待系统自动复工的订单一起继续。
                if (economy.MassStalled && math.all(ActiveDemand <= Generation) && ActiveDemand.x > 0) return;
                // 前一次选中的项目还在运转，不因库存略有回升就把其他产线全部唤醒。
                if (!economy.MassStalled && ActiveDemand.x > 0) return;
                ResumeAffordableWork();
                return;
            }
            if (!plan.Recovery && math.any(Paused > 0) && !(NoMine && IncomePending && Available.x < 0))
                ChangeWork(false);
        }

        void ResumeAffordableWork()
        {
            var economy = c.Observation.Economy;
            var stored = new float2(economy.MassStored, economy.EnergyStored);
            var supply = Generation - new float2(0, Upkeep);
            uint selected = 0;
            int priority = int.MaxValue;
            foreach (var order in work.Values)
            {
                if (order.Id == 0 || order.ExitBlocked || order.Progress >= 1 ||
                    !c.Catalog.Value.TryGetById(order.UnitId, out var product)) continue;
                int rank = order.Kind == WorkKind.Construction &&
                    (product.Economy.ExtractionRate > 0 || product.Economy.EnergyGeneration > 0) ? 0 : 1;
                if (rank > priority || rank == priority && order.Id >= selected) continue;
                var rate = Rate(order, true);
                if (rate.x <= 0) continue;
                var remaining = Remaining(order, product);
                // 按现场协助和邻接后的实际速度算完工时间，只动用能补足整个剩余工期缺口的库存。
                float seconds = remaining.x / rate.x;
                if (math.any(remaining - supply * seconds > stored + .00003f)) continue;
                priority = rank;
                selected = order.Id;
            }

            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match);
            c.Orders.Refresh(orders);
            foreach (int index in c.Orders.Active)
            {
                var order = orders[index];
                if (order.SeatIndex != c.Seat.SeatIndex || order.Status > WorkStatus.Paused ||
                    !builders.Exists(b => work.TryGetValue(b.Id, out var job) && job.Id == order.Id) ||
                    !c.Catalog.Value.TryGetById(order.UnitId, out var product) || Rate(order, true).x <= 0) continue;
                SetPaused(ref orders.ElementAt(index), order.Id != selected, Remaining(order, product));
            }
        }

        internal void ManagePower(StrategicPlan plan, ushort generatorId)
        {
            var economy = c.Observation.Economy;
            float supply = Generation.y;
            if (c.AtlasOpening.IsSupported())
            {
                // 已有工单在等待库存时，发电厂也要参与同一次选择，不能在下次决策中成批复工。
                if (!economy.EnergyStalled && (economy.MassStalled || Paused.x > 0))
                {
                    if (economy.MassStalled && math.any(ActiveDemand > Generation)) ChangeWork(true);
                    return;
                }
                // A queued generator produces nothing. With no source to recharge it,
                // hiding the last load would clear the stall and slow down the next review.
                bool stranded = WaitingForGeneratorEnergy(generatorId, out var plant);
                var influence = c.Observation.Influence;
                if (stranded && !influence.AwaitingGeneratorEnergy)
                    c.Commands.Emit(AiEventKind.GeneratorAwaitingEnergy, def:plant);
                influence.AwaitingGeneratorEnergy = stranded;
                if (stranded) return;
                if (ProtectPendingGenerator(generatorId)) return;
            }
            if (economy.EnergyStalled && ActiveDemand.y > supply)
            {
                SetConsumers(true);
                // Keep the simulation's pending load intact unless shedding work
                // actually frees the seat to build more generation.
                if (ActiveDemand.y <= supply || !PowerPending &&
                    (supply <= 0 || !c.Catalog.Value.TryGetById(generatorId, out var generator) ||
                     Available.x < generator.Combat.MassCost)) return;
                ChangeWork(true);
                return;
            }
            if (PowerPending)
                ChangeWork(false, generatorId);
            if (plan.Recovery) return;
            SetConsumers(false);
        }

        void SetConsumers(bool pause)
        {
            if (pause ? Upkeep == 0 : PausedUpkeep == 0) return;
            foreach (var unit in c.Allies)
            {
                float draw = unit.Definition.Economy.EnergyUpkeep;
                if (unit.Seat != c.Seat.SeatIndex || draw <= 0 || !c.Manager.HasComponent<EnergyConsumer>(unit.Entity) ||
                    !Online(unit)) continue;
                var consumer = c.Manager.GetComponentData<EnergyConsumer>(unit.Entity);
                if (consumer.Paused == pause || !pause && ActiveDemand.y + draw > Generation.y) continue;
                consumer.Paused = pause;
                c.Manager.SetComponentData(unit.Entity, consumer);
                c.PowerChanges[unit.Entity] = consumer;
                Upkeep += pause ? -draw : draw;
                PausedUpkeep += pause ? draw : -draw;
                c.Commands.Emit(pause ? AiEventKind.DemandPaused : AiEventKind.DemandResumed, unit.Id);
            }
        }

        void ChangeWork(bool pause, ushort generatorId = 0)
        {
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match);
            c.Orders.Refresh(orders);
            foreach (int index in c.Orders.Active)
            {
                var order = orders[index];
                bool protecting = order.Id != 0 && order.Id == protectedGenerator;
                bool suspend = pause && !protecting;
                if (order.SeatIndex != c.Seat.SeatIndex || order.Status != (suspend ? WorkStatus.Active : WorkStatus.Paused) ||
                    !builders.Exists(b => work.TryGetValue(b.Id, out var assigned) && assigned.Id == order.Id) ||
                    !c.Catalog.Value.TryGetById(order.UnitId, out var product)) continue;
                float2 remaining = Remaining(order, product);
                if (pause && (remaining.y == 0 || Rate(order, true).y == 0)) continue;
                if (!pause && product.Economy.EnergyGeneration > 0)
                {
                    if (order.UnitId != generatorId) continue;
                    float draw = Rate(order, true).y;
                    float surplus = Generation.y - ActiveDemand.y;
                    // The generator must finish before the battery can hit zero.
                    if (draw <= 0 || surplus < draw && (c.Observation.Economy.EnergyStalled ||
                        c.Observation.Economy.EnergyStored <= remaining.y * (1 - surplus / draw) + .01f)) continue;
                }
                else if (generatorId != 0) continue;
                SetPaused(ref orders.ElementAt(index), suspend, remaining);
            }
        }

        void SetPaused(ref WorkOrder order, bool suspend, float2 remaining)
        {
            order.ResumeRequested = !suspend && c.AtlasOpening.IsSupported();
            if ((order.Status == WorkStatus.Paused) == suspend) return;
            order.Status = suspend ? WorkStatus.Paused : WorkStatus.Active;
            foreach (var actor in builders)
                if (work.TryGetValue(actor.Id, out var prior) && prior.Id == order.Id) work[actor.Id] = order;
            Paused += suspend ? remaining : -remaining;
            c.Commands.Emit(suspend ? AiEventKind.DemandPaused : AiEventKind.DemandResumed, order: order.Id);
        }
    }
}

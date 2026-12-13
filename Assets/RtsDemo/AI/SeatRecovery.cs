using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class SeatBudget
    {
        readonly List<(FriendlyUnit actor, LatticeConnection connection)> builders = new();
        internal int DisconnectedGates { get; private set; }
        internal bool RelayPending { get; private set; }
        internal bool NeedsRecovery => c.Observation.Economy.UsesEnergy &&
            (c.Observation.Economy.EnergyStalled || WaitingForPower || Available.x < 0 ||
             Generation.x == 0 && IncomePending || DisconnectedGates > 0 && (Producers == 0 || RelayPending));

        // Per second at full Mass supply. Forecast the whole subnet again on restart:
        // a Prime Core assigned to construction stops lending its power to War-Gates.
        internal float2 ActiveDemand => Demand(false);
        internal float2 RecoveryDemand => Demand(true);

        bool Assigned(FriendlyUnit actor, WorkOrder proposal, out WorkOrder job)
        {
            if (actor.Id != proposal.ProducerId) return work.TryGetValue(actor.Id, out job);
            job = proposal;
            return true;
        }

        float2 Demand(bool restart, WorkOrder proposal = default)
        {
            float2 total = new(0, Upkeep + (restart ? PausedUpkeep : 0));
            HashSet<uint> counted = new();
            foreach (var (actor, _) in builders)
            {
                if (!Assigned(actor, proposal, out var job) || !restart && job.Status == WorkStatus.Paused ||
                    job.Id != 0 && !counted.Add(job.Id)) continue;
                total += Rate(job, restart, proposal);
            }
            return total;
        }

        float2 Rate(WorkOrder job, bool restart, WorkOrder proposal = default)
        {
            if (!c.Catalog.Value.TryGetById(job.UnitId, out var product)) return default;
            var target = job.Position;
            var network = default(LatticeConnection);
            bool gate = c.Seat.Faction == Faction.Lattice &&
                job.Kind is WorkKind.GateUpgrade or WorkKind.Production;
            if (gate)
            {
                var producer = builders.Find(b => b.actor.Id == job.ProducerId);
                network = producer.connection;
                if (network.SubnetId == 0) return default;
                target = producer.actor.Pose.Position;
            }
            else if (job.Kind == WorkKind.Repair)
                target = c.Allies.Find(a => a.Id == job.TargetId).Pose.Position;

            float shared = 0, direct = 0;
            int gates = 0;
            foreach (var (actor, connection) in builders)
            {
                var profile = actor.Definition.Economy;
                bool assigned = Assigned(actor, proposal, out var other) && (restart || other.Status == WorkStatus.Active);
                if (gate && connection.SubnetId == network.SubnetId && c.Assignment(actor).WreckId == 0)
                {
                    if (!assigned || other.Kind is not (WorkKind.Construction or WorkKind.Repair))
                        shared += profile.BuildPower;
                    if (assigned && actor.Definition.Identity.NodeKind == LatticeNodeKind.WarGate &&
                        other.Kind is WorkKind.Production or WorkKind.GateUpgrade) gates++;
                }
                if (!assigned || other.Id != job.Id || job.Id == 0 && actor.Id != job.ProducerId ||
                    gate && actor.Definition.Identity.IsStructure ||
                    math.distancesq(actor.Pose.Position, target) > profile.WorkRange * profile.WorkRange) continue;
                direct += profile.BuildPower;
            }
            float power = gate ? LatticeNetwork.GatePower(shared, math.max(1, gates), direct, network.Hops) : direct;
            if (!WorkCosts.ForUpgrade(job.Kind, job.UpgradeTier, out var mass, out var energy, out var time))
            {
                mass = product.Combat.MassCost;
                energy = product.Combat.EnergyCost;
                time = product.Combat.BuildTime;
            }
            return math.min(Remaining(job, product) * MatchState.TickRate, new float2(mass, energy) * (power / time));
        }

        internal bool WaitingForPower => PausedUpkeep > 0 ||
            Paused.y > 0 && (c.Observation.Economy.EnergyStallTicks > 0 || Paused.y > c.Observation.Economy.EnergyStored);

        // A legal replacement for the last extractor may use the remaining stock
        // first. The displaced work stays committed and keeps its paid progress.
        bool CanRestoreIncome(WorkKind kind, UnitDefinitionBlob product) =>
            kind == WorkKind.Construction && product.Economy.ExtractionRate > 0 &&
            Generation.x == 0 && !IncomePending && !PowerPending &&
            product.Combat.MassCost > Available.x && product.Combat.MassCost <= FundingLimit.x &&
            product.Combat.EnergyCost <= FundingLimit.y;

        // Check after the doctrine has renewed (or dropped) a travelling builder's
        // reservation. An invalid site must not keep a line paused indefinitely.
        internal void ResumeWork(StrategicPlan plan)
        {
            if (!plan.Recovery && math.any(Paused > 0) && !(Generation.x == 0 && IncomePending && Available.x < 0))
                ChangeWork(false);
        }

        internal void ManagePower(StrategicPlan plan, ushort generatorId)
        {
            var economy = c.Observation.Economy;
            float supply = Generation.y;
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
                    unit.Definition.Identity.NodeKind != LatticeNodeKind.None &&
                    c.Manager.GetComponentData<LatticeConnection>(unit.Entity).Disconnected) continue;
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
                if (order.SeatIndex != c.Seat.SeatIndex || order.Status != (pause ? WorkStatus.Active : WorkStatus.Paused) ||
                    !builders.Exists(b => work.TryGetValue(b.actor.Id, out var assigned) && assigned.Id == order.Id) ||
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
                order.Status = pause ? WorkStatus.Paused : WorkStatus.Active;
                orders[index] = order;
                foreach (var (actor, _) in builders)
                    if (work.TryGetValue(actor.Id, out var prior) && prior.Id == order.Id) work[actor.Id] = order;
                Paused += pause ? remaining : -remaining;
                c.Commands.Emit(pause ? AiEventKind.DemandPaused : AiEventKind.DemandResumed, order: order.Id);
            }
        }
    }
}

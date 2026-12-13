using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // One seat, one decision. Only the simulation actually pays for an order.
    internal sealed partial class SeatBudget
    {
        readonly DoctrineContext c;
        readonly Dictionary<uint, WorkOrder> work = new();
        readonly HashSet<uint> submitted = new();
        readonly HashSet<uint> repairs = new();
        readonly Dictionary<uint, float> mothers = new();
        // One unassisted T1 production cycle at Build Power 2. This income is shared
        // across the entire seat, never credited separately to each producer.
        const float FundingSeconds = 3;
        internal float2 Generation { get; private set; }
        internal float Upkeep { get; private set; }
        internal float PausedUpkeep { get; private set; }
        internal float2 Available => FundingLimit - Committed;
        float2 FundingLimit => c.Observation.Economy.UsesEnergy ?
            new float2(c.Observation.Economy.MassStored, c.Observation.Economy.EnergyStored) +
            FundingSeconds * (Generation - new float2(0, Upkeep + PausedUpkeep)) : float2.zero;
        internal float2 Committed { get; private set; }
        internal float2 Paused { get; private set; }
        internal float2 Active => Committed - Paused;
        internal int Producers { get; private set; }
        internal bool Worker, IncomePending, ProducerPending, PowerPending, Shield, Generator;
        internal readonly int[] PendingRoles = new int[7];

        internal float SpareMass(uint motherId) => mothers[motherId];

        internal float MotherIncome(uint motherId)
        {
            float rate = 0;
            foreach (var unit in c.Allies)
                if (unit.Seat == c.Seat.SeatIndex && unit.Definition.Identity.IsSiphonCyst &&
                    c.Manager.GetComponentData<SiphonCystState>(unit.Entity).ParentMotherId == motherId)
                    rate += Extraction(unit);
            return rate;
        }

        internal bool ReserveFission(uint motherId, UnitDefinitionBlob product, int2 cell, float split)
        {
            if (!mothers.TryGetValue(motherId, out float spare)) return false;
            float cost = product.Identity.IsCommandCore ? split : product.Combat.MassCost;
            if (cost < MotherMassRules.T1Mass || spare < cost) return false;
            mothers[motherId] = spare - cost;
            Count(product, true);
            if (product.Identity.IsCommandCore) product.ChassisRadius = MotherMassRules.Radius(split);
            c.ReserveSite(product, c.Center(cell));
            return true;
        }

        static bool Producer(UnitIdentity id) => id.IsUniversalFactory || id.IsMotherMass ||
            id.NodeKind == LatticeNodeKind.WarGate;

        void Count(UnitDefinitionBlob def, bool pending)
        {
            var profile = def.Economy;
            var id = def.Identity;
            if (profile.ReclaimRate > 0) Worker = true;
            if (profile.ShieldHealth > 0) Shield = true;
            if (profile.EnergyGeneration > 0)
            {
                if (pending) PowerPending = true;
                else Generator = true;
            }
            if (Producer(id))
            {
                if (pending) ProducerPending = true;
                else Producers++;
            }
            if (!pending) return;
            if (id.NodeKind == LatticeNodeKind.Relay) RelayPending = true;
            if (profile.ExtractionRate > 0) IncomePending = true;
            if (IsCombat(def)) PendingRoles[(int)id.Role]++;
        }

        internal static bool IsCombat(UnitDefinitionBlob def) => !def.Identity.IsCommandCore && !def.Identity.IsStructure &&
            (def.Weapon.Mode != WeaponMode.None || def.Identity.Role == TacticalRole.ReconSensor);

        internal SeatBudget(DoctrineContext context)
        {
            c = context;
            var counted = new HashSet<uint>();
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex) continue;
                if (unit.Definition.Identity.IsMotherMass)
                {
                    var mother = c.Manager.GetComponentData<MotherMassState>(unit.Entity);
                    mothers.Add(unit.Id, mother.CurrentMass - MotherMassRules.Floor(mother.CurrentTier));
                }
                var connection = unit.Definition.Identity.NodeKind == LatticeNodeKind.None ? default :
                    c.Manager.GetComponentData<LatticeConnection>(unit.Entity);
                if (connection.Disconnected && unit.Definition.Identity.NodeKind == LatticeNodeKind.WarGate)
                    DisconnectedGates++;
                if (!connection.Disconnected)
                {
                    Count(unit.Definition, false);
                    var profile = unit.Definition.Economy;
                    if (profile.BuildPower > 0) builders.Add((unit, connection));
                    Generation += new float2(Extraction(unit), profile.EnergyGeneration);
                    if (profile.EnergyUpkeep > 0 && c.Manager.HasComponent<EnergyConsumer>(unit.Entity))
                    {
                        if (c.Manager.GetComponentData<EnergyConsumer>(unit.Entity).Paused) PausedUpkeep += profile.EnergyUpkeep;
                        else Upkeep += profile.EnergyUpkeep;
                    }
                }
            }
            ReleaseInvalidWork();
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.Definition.Economy.BuildPower <= 0 ||
                    !DoctrinePlanning.Active(c, unit, out var order) || order.SeatIndex != unit.Seat ||
                    !c.Catalog.Value.TryGetById(order.UnitId, out var product)) continue;
                work[unit.Id] = order;
                if (!counted.Add(order.Id)) continue;
                if (order.Kind == WorkKind.Repair) repairs.Add(order.TargetId);
                if (order.Kind == WorkKind.Construction || order.Kind == WorkKind.Production &&
                    (!IsCombat(product) || RoleNeeds.CanDeliver(c, unit, order, product))) Count(product, true);
                var remaining = Remaining(order, product);
                Committed += remaining;
                if (order.Status == WorkStatus.Paused) Paused += remaining;
            }
            if (c.Seat.Faction == Faction.Atlas)
                foreach (var queued in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match))
                {
                    var factory = c.Allies.Find(u => u.Seat == c.Seat.SeatIndex && u.Id == queued.FactorySimId);
                    if (factory.Id == 0) continue;
                    if (queued.UpgradeBaseTier != 0)
                    {
                        if (!work.ContainsKey(factory.Id))
                            Reserve(factory, factory.Definition, WorkKind.FactoryUpgrade, upgrade: queued.UpgradeBaseTier);
                        continue;
                    }
                    if (!c.Catalog.Value.TryGetById(queued.TargetUnitId, out var product)) continue;
                    Reserve(factory, product, WorkKind.Production);
                    c.ReserveSite(product, queued.ExitPosition, queued.NewOrderId);
                }
            if (mothers.Count > 0)
                foreach (var queued in c.Manager.GetBuffer<AmalgamFissionCommand>(c.Match))
                    if (c.Catalog.Value.TryGetById(queued.UnitId, out var product))
                        ReserveFission(queued.MotherSimId, product, queued.SpawnCell, queued.SplitMass);
        }

        void ReleaseInvalidWork()
        {
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match);
            c.Orders.Refresh(orders);
            foreach (int index in c.Orders.Active)
            {
                var order = orders[index];
                if (order.SeatIndex != c.Seat.SeatIndex || order.Status > WorkStatus.Paused) continue;
                if (order.Kind == WorkKind.Repair)
                {
                    var target = c.Allies.Find(u => u.Seat == order.SeatIndex && u.Id == order.TargetId);
                    if (target.Id != 0 && builders.Exists(b => c.Assignment(b.actor).OrderId == order.Id &&
                        math.distance(b.actor.Pose.Position, target.Pose.Position) <= b.actor.Definition.Economy.WorkRange))
                        continue;
                }
                else if (!DepositPlanning.Occupied(c, order)) continue;
                orders.ElementAt(index).Status = WorkStatus.Canceled;
            }
        }

        internal void ReleaseMine(WorkOrder order, UnitDefinitionBlob product)
        {
            var remaining = Remaining(order, product);
            Committed -= remaining;
            if (order.Status == WorkStatus.Paused) Paused -= remaining;
            IncomePending = false;
            foreach (var unit in c.Allies)
                if (work.TryGetValue(unit.Id, out var job))
                {
                    if (job.Id == order.Id) work.Remove(unit.Id);
                    else if (job.Kind == WorkKind.Construction &&
                        c.Catalog.Value.TryGetById(job.UnitId, out var other) && other.Economy.ExtractionRate > 0)
                        IncomePending = true;
                }
        }

        float Extraction(FriendlyUnit unit)
        {
            float rate = unit.Definition.Economy.ExtractionRate;
            if (rate <= 0) return 0;
            var cell = c.Cell(unit.Pose.Position);
            if (unit.Definition.Identity.IsSiphonCyst)
            {
                var cyst = c.Manager.GetComponentData<SiphonCystState>(unit.Entity);
                if (math.any(cyst.DepositCell != cell) ||
                    !c.Allies.Exists(u => u.Seat == unit.Seat && u.Id == cyst.ParentMotherId)) return 0;
            }
            for (int i = 0; i < c.Map.Value.MassDeposits.Length; i++)
                if (math.all(c.Map.Value.MassDeposits[i] == cell)) return rate;
            return 0;
        }

        float2 Remaining(WorkOrder order, UnitDefinitionBlob product)
        {
            float remaining = 1 - order.Progress;
            if (WorkCosts.ForUpgrade(order.Kind, order.UpgradeTier, out var mass, out var energy, out _))
                return remaining * new float2(mass, energy);
            if (order.Kind == WorkKind.Repair)
            {
                var target = c.Allies.Find(u => u.Seat == c.Seat.SeatIndex && u.Id == order.TargetId);
                remaining = target.Id == 0 ? 0 : math.saturate(1 - target.Health / product.Combat.MaxHealth);
            }
            return new float2(product.Combat.MassCost, product.Combat.EnergyCost) * remaining;
        }

        WorkOrder Quote(FriendlyUnit actor, UnitDefinitionBlob product, WorkKind kind, uint target, TechTier upgrade)
        {
            var quote = new WorkOrder { Kind = kind, UnitId = product.Identity.UnitId, ProducerId = actor.Id, Position = actor.Pose.Position,
                TargetId = target, UpgradeTier = upgrade };
            if (kind == WorkKind.Production && work.TryGetValue(actor.Id, out var prior))
            {
                if (prior.InvestedMass == 0 && prior.InvestedEnergy == 0 && prior.Progress > 0 &&
                    c.Catalog.Value.TryGetById(prior.UnitId, out var previous))
                {
                    prior.InvestedMass = prior.Progress * previous.Combat.MassCost;
                    prior.InvestedEnergy = prior.Progress * previous.Combat.EnergyCost;
                }
                quote.Progress = UniversalFactoryMath.ComputeRetool(prior.InvestedMass, prior.InvestedEnergy,
                    product.Combat.MassCost, product.Combat.EnergyCost).Progress;
            }
            return quote;
        }

        internal bool CanFund(FriendlyUnit actor, UnitDefinitionBlob product, WorkKind kind = WorkKind.Production,
            uint target = 0, TechTier upgrade = 0)
        {
            if (submitted.Contains(actor.Id) || kind == WorkKind.Repair && repairs.Contains(target)) return false;
            float2 required = Committed + Remaining(Quote(actor, product, kind, target, upgrade), product);
            if (work.TryGetValue(actor.Id, out var prior))
            {
                if (kind != WorkKind.Production || prior.Kind != WorkKind.Production ||
                    prior.Status != WorkStatus.Active || !actor.Definition.Identity.IsUniversalFactory ||
                    !c.Catalog.Value.TryGetById(prior.UnitId, out var previous)) return false;
                required -= Remaining(prior, previous);
            }
            // The independently accumulated stock and progress can differ by a few
            // millionths. Stay within settlement's 1e-6 completion threshold.
            return math.all(required <= FundingLimit + .00003f) || CanRestoreIncome(kind, product);
        }

        internal void Reserve(FriendlyUnit actor, UnitDefinitionBlob product, WorkKind kind, uint target = 0,
            WorkStatus status = WorkStatus.Active, TechTier upgrade = 0)
        {
            if (CanRestoreIncome(kind, product)) ChangeWork(true);
            if (work.TryGetValue(actor.Id, out var prior) && c.Catalog.Value.TryGetById(prior.UnitId, out var previous))
            {
                Committed -= Remaining(prior, previous);
                if (prior.Kind == WorkKind.Production && IsCombat(previous) &&
                    (prior.Id == 0 || RoleNeeds.CanDeliver(c, actor, prior, previous)))
                    PendingRoles[(int)previous.Identity.Role]--;
            }
            var order = Quote(actor, product, kind, target, upgrade);
            order.Status = status;
            if (kind == WorkKind.Repair) repairs.Add(target);
            work[actor.Id] = order;
            if (kind == WorkKind.Production || kind == WorkKind.Construction) Count(product, true);
            var remaining = Remaining(order, product);
            Committed += remaining;
            if (status == WorkStatus.Paused) Paused += remaining;
            submitted.Add(actor.Id);
        }
    }
}

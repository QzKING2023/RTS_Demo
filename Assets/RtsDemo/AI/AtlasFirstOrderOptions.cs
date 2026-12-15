using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasFirstOrderOptions
    {
        internal static FirstOrderChoice EqualAuthority(FirstOrderInput input)
        {
            if (input.Candidates.Count == 0) return FirstOrderChoice.None;
            if (input.Candidates.Count == 1) return input.Candidates[0].Choice;
            if (!input.Candidates[1].Funded) return FirstOrderChoice.Produce111;
            float range = 4 * input.CellSize;
            foreach (var contact in input.Contacts)
            {
                if (!contact.Identified || !contact.Combat) continue;
                foreach (var core in input.CorePositions)
                    if (math.distancesq(core, contact.Position) <= range * range)
                        return FirstOrderChoice.Produce111;
            }
            return FirstOrderChoice.UpgradeT2;
        }

        // Capture the facts used by StrategicCommander before the doctrine sheds load.
        internal static FirstOrderRecovery Recovery(StrategicPlan plan, DoctrineContext c)
        {
            var economy = c.Observation.Economy;
            return new FirstOrderRecovery
            {
                Reasons = plan.Recovery ? FirstOrderRecoveryReason.PowerDeficit : FirstOrderRecoveryReason.None,
                HadIncome = economy.TotalMassGenerated > 0, Generation = c.Budget.Generation,
                EnergyStored = economy.EnergyStored, EnergyStalled = economy.EnergyStalled,
                WaitingForPower = c.Budget.WaitingForPower, ActiveDemand = c.Budget.ActiveDemand.y,
                RecoveryDemand = c.Budget.RecoveryDemand.y
            };
        }

        internal static FirstOrderInput Observe(StrategicPlan plan, DoctrineContext c, FriendlyUnit actor,
            FirstOrderRecovery recovery, out FirstOrderLine occupancy)
        {
            var observation = c.Observation;
            var economy = observation.Economy;
            var budget = c.Budget;
            var factory = c.Factory(actor);
            var input = new FirstOrderInput
            {
                Stock = new float2(economy.MassStored, economy.EnergyStored), Recovery = recovery,
                Generation = budget.Generation, Upkeep = budget.Upkeep, PausedUpkeep = budget.PausedUpkeep,
                Committed = budget.Committed, Paused = budget.Paused, Available = budget.Available,
                Home = observation.Home, CellSize = observation.CellSize,
                Tier = factory.BaseTier, Module = factory.ActiveModule, Factories = budget.Producers,
                Position = actor.Pose.Position, Health = actor.Health,
                Fielded = (int[])observation.RoleCounts.Clone(), Pending = (int[])budget.PendingRoles.Clone(),
                RoleWeights = (int[])plan.RoleWeights.Clone(), Missing = new int[plan.RoleWeights.Length],
                Contacts = new FirstOrderContact[observation.Contacts.Count]
            };
            foreach (var ally in c.Allies)
                if (ally.Seat == actor.Seat && ally.Definition.Identity.IsCommandCore)
                    input.CorePositions.Add(ally.Pose.Position);
            for (int i = 0; i < input.Missing.Length; i++) input.Missing[i] = plan.UrgentNeed((TacticalRole)i);
            for (int i = 0; i < input.Contacts.Length; i++)
            {
                var contact = observation.Contacts[i];
                var echo = contact.Echo;
                if ((echo.Mask & IntelMask.Optical) == 0)
                {
                    input.Contacts[i] = new FirstOrderContact
                        { Mask = echo.Mask, Position = echo.Position, Velocity = echo.Velocity };
                    continue;
                }
                input.Contacts[i] = new FirstOrderContact
                {
                    Mask = echo.Mask, Position = echo.Position, Velocity = echo.Velocity,
                    Identified = true, Combat = SeatBudget.IsCombat(c.Catalog.Value.GetByIndex(contact.CatalogIndex)),
                    Structure = contact.Structure, Core = contact.Core, Shield = contact.Shield,
                    Role = contact.Role, Domain = contact.Domain, Tier = contact.Tier, Health = contact.Health
                };
            }

            occupancy = InspectLine(c, actor, factory);
            var restriction = Restriction(occupancy, factory, recovery.Reasons != FirstOrderRecoveryReason.None);
            var line = new FirstOrderCandidate { Choice = FirstOrderChoice.Produce111, Exclusion = restriction };
            if (!c.Catalog.Value.TryGetById(111, out var product))
                line.Exclusion = FirstOrderExclusion.MissingProduct;
            else
            {
                line.Cost = new float2(product.Combat.MassCost, product.Combat.EnergyCost);
                if (restriction == FirstOrderExclusion.None && !DoctrinePlanning.Site(c, actor, product, out line.Position))
                    line.Exclusion = DoctrinePlanning.Site(c, actor, product, out _, terrainOnly: true)
                        ? FirstOrderExclusion.TemporarilyBlocked : FirstOrderExclusion.Terrain;
            }
            Add(input, line);
            WorkCosts.ForUpgrade(WorkKind.FactoryUpgrade, TechTier.T2, out float mass, out float energy, out _);
            Add(input, new FirstOrderCandidate
            {
                Choice = FirstOrderChoice.UpgradeT2, Exclusion = restriction, Cost = new float2(mass, energy),
                Position = actor.Pose.Position
            });
            return input;
        }

        static FirstOrderLine InspectLine(DoctrineContext c, FriendlyUnit actor, UniversalFactoryState factory)
        {
            var line = new FirstOrderLine
                { FactoryOrderId = factory.ActiveOrderId, AssignmentId = c.Assignment(actor).OrderId };
            // The simulation checks the factory reference first, even without a live assignment.
            // The ordinary AI's index deliberately contains only assigned orders.
            foreach (var order in c.Manager.GetBuffer<WorkOrder>(c.Match, true))
            {
                if (order.SeatIndex != actor.Seat || order.Id == 0) continue;
                if (order.Id == line.AssignmentId && order.Status == WorkStatus.Complete)
                    line.CompletedAssignment = true;
                if (order.Status > WorkStatus.Paused || order.Id != line.FactoryOrderId &&
                    (order.Id != line.AssignmentId || line.OccupyingOrderId != 0)) continue;
                line.OccupyingOrderId = order.Id;
                line.Kind = order.Kind;
                line.Status = order.Status;
                line.Progress = order.Progress;
                line.ExitBlocked = order.ExitBlocked;
            }
            foreach (var command in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true))
                if (command.FactorySimId == actor.Id)
                {
                    line.Queued = true;
                    line.QueuedOrderId = command.NewOrderId;
                    break;
                }
            return line;
        }

        static FirstOrderExclusion Restriction(FirstOrderLine line, UniversalFactoryState factory, bool recovery)
        {
            if (line.OccupyingOrderId != 0) return FirstOrderExclusion.Busy;
            if (line.Queued) return FirstOrderExclusion.Queued;
            if (factory.BaseTier != TechTier.T1) return FirstOrderExclusion.Tier;
            if (factory.ActiveModule == FactoryModuleKind.None) return FirstOrderExclusion.NoModule;
            if (factory.ActiveModule != FactoryModuleKind.Land) return FirstOrderExclusion.OtherModule;
            return recovery ? FirstOrderExclusion.Recovery : FirstOrderExclusion.None;
        }

        static void Add(FirstOrderInput input, FirstOrderCandidate option)
        {
            option.Funded = math.all(input.Available >= option.Cost);
            if (option.Exclusion == FirstOrderExclusion.None) input.Candidates.Add(option);
            else input.Excluded.Add(option);
        }
    }
}

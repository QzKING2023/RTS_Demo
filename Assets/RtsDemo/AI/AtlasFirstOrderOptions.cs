using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasFirstOrderOptions
    {
        internal static FirstOrderInput Observe(StrategicPlan plan, DoctrineContext c, FriendlyUnit actor,
            bool restoringPower)
        {
            var observation = c.Observation;
            var economy = observation.Economy;
            var budget = c.Budget;
            var factory = c.Factory(actor);
            var input = new FirstOrderInput
            {
                Stock = new float2(economy.MassStored, economy.EnergyStored),
                Generation = budget.Generation, Upkeep = budget.Upkeep, PausedUpkeep = budget.PausedUpkeep,
                Committed = budget.Committed, Paused = budget.Paused, Available = budget.Available,
                Home = observation.Home, CellSize = observation.CellSize,
                Tier = factory.BaseTier, Module = factory.ActiveModule, Factories = budget.Producers,
                Position = actor.Pose.Position, Health = actor.Health,
                Fielded = (int[])observation.RoleCounts.Clone(), Pending = (int[])budget.PendingRoles.Clone(),
                RoleWeights = (int[])plan.RoleWeights.Clone(), Missing = new int[plan.RoleWeights.Length],
                Contacts = new FirstOrderContact[observation.Contacts.Count]
            };
            for (int i = 0; i < input.Missing.Length; i++) input.Missing[i] = plan.UrgentNeed((TacticalRole)i);
            for (int i = 0; i < input.Contacts.Length; i++)
            {
                var contact = observation.Contacts[i];
                var echo = contact.Echo;
                input.Contacts[i] = new FirstOrderContact
                {
                    Mask = echo.Mask, Position = echo.Position, Velocity = echo.Velocity,
                    Combat = (echo.Mask & IntelMask.Optical) != 0 &&
                        SeatBudget.IsCombat(c.Catalog.Value.GetByIndex(contact.CatalogIndex)),
                    Structure = contact.Structure, Core = contact.Core, Shield = contact.Shield,
                    Role = contact.Role, Domain = contact.Domain, Tier = contact.Tier, Health = contact.Health
                };
            }

            var restriction = Restriction(c, actor, factory, plan.Recovery || restoringPower);
            var line = new FirstOrderCandidate { Choice = FirstOrderChoice.Produce111, Exclusion = restriction };
            if (!c.Catalog.Value.TryGetById(111, out var product))
                line.Exclusion = FirstOrderExclusion.MissingProduct;
            else
            {
                line.Cost = new float2(product.Combat.MassCost, product.Combat.EnergyCost);
                if (restriction == FirstOrderExclusion.None && !DoctrinePlanning.Site(c, actor, product, out line.Position))
                    line.Exclusion = FirstOrderExclusion.NoExit;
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

        static FirstOrderExclusion Restriction(DoctrineContext c, FriendlyUnit actor, UniversalFactoryState factory,
            bool recovery)
        {
            if (c.Active(factory.ActiveOrderId, out _) || DoctrinePlanning.Active(c, actor, out _))
                return FirstOrderExclusion.Busy;
            foreach (var command in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match))
                if (command.FactorySimId == actor.Id) return FirstOrderExclusion.Queued;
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

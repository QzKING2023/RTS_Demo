using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasLineDecisionTests
    {
        const ushort Tank = 111, Aircraft = 105, AdvancedTank = 102;
        const uint Factory = 2, Original = 1;

        static CombatTestWorld Start(bool producing = true, bool secondFactory = false, bool airThreat = false,
            bool fastUpgrade = false)
        {
            var seat = secondFactory ? CombatTestWorld.Funded(0, 4, 6, 175, 108, 108, 109) :
                airThreat ? CombatTestWorld.Funded(0, 4, 6, 175, 108, 109, 106) :
                CombatTestWorld.Funded(0, 4, 6, 175, 108, 109);
            seat.StartingMass = seat.MassStorageCap = 2000;
            seat.StartingEnergy = seat.EnergyStorageCap = 6000;
            var enemy = airThreat ? CombatTestWorld.Funded(4, 38, 6, 175, 128) :
                CombatTestWorld.Funded(4, 38, 6, 175, 108);
            var world = new CombatTestWorld(new[] { seat, enemy },
                width: 44, height: 16, configure: unit =>
                {
                    if (unit.UnitId == 175)
                    {
                        unit.Economy.MassStorage = 2000;
                        unit.Economy.EnergyStorage = 6000;
                    }
                    if (fastUpgrade && unit.UnitId == 108) unit.Economy.BuildPower = 80;
                });
            world.Place(world.Units[1], 30, 14);
            if (secondFactory) world.Place(world.Units[2], 30, 38);
            world.EnableAi(17, 0);
            world.Manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            if (producing)
                world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = Factory, NewOrderId = Original, TargetUnitId = Tank,
                    TargetModule = FactoryModuleKind.Land, ExitPosition = new float2(42, 14)
                });
            world.StepEconomy(15);
            if (airThreat)
                world.Manager.SetComponentData(world.Units[5], new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(70, 22) }
                });
            return world;
        }

        static void Stock(CombatTestWorld world, float mass, float energy)
        {
            ref var economy = ref world.Economy.ElementAt(0);
            economy.MassStored = mass;
            economy.EnergyStored = energy;
        }

        static AtlasLineResult Decide(CombatTestWorld world, AtlasLineAction action, ushort product = 0)
        {
            world.Ai.SetLineDecision(0, line => (action, product));
            world.Ai.Update();
            var results = world.Ai.LastLineDecisions(0);
            Assert.That(results.Count, Is.EqualTo(1));
            var result = results[0];
            Assert.That(result.Input.FactoryId, Is.EqualTo(Factory));
            Assert.That(result.Input.Seat, Is.Zero);
            Assert.That(result.Action, Is.EqualTo(action));
            return result;
        }

        static void CheckOriginal(CombatTestWorld world, WorkOrder prior)
        {
            var line = world.Manager.GetComponentData<UniversalFactoryState>(world.Units[1]);
            Assert.That(line.ActiveOrderId, Is.EqualTo(Original));
            Assert.That(line.ActiveModule, Is.EqualTo(FactoryModuleKind.Land));
            Assert.That(line.Retooling, Is.False);
            var current = world.Orders[0];
            Assert.That(current.Id, Is.EqualTo(Original));
            Assert.That(current.UnitId, Is.EqualTo(Tank));
            Assert.That(current.Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(prior.InvestedMass, Is.Positive);
            Assert.That(prior.InvestedEnergy, Is.Positive);
            Assert.That(current.InvestedMass, Is.GreaterThanOrEqualTo(prior.InvestedMass));
            Assert.That(current.InvestedEnergy, Is.GreaterThanOrEqualTo(prior.InvestedEnergy));
        }

        static FactoryRetoolReceipt Receipt(CombatTestWorld world)
        {
            var receipts = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match);
            Assert.That(receipts.Length, Is.EqualTo(1));
            return receipts[0];
        }

        [Test]
        public void RejectKeepsInvestment()
        {
            using var world = Start();
            var prior = world.Orders[0];
            var result = Decide(world, AtlasLineAction.Switch, 131);
            Assert.That(result.Status, Is.EqualTo(AtlasProductionStatus.Rejected));
            Assert.That(result.OrderId, Is.Zero);
            Assert.That(result.Reserved, Is.EqualTo(float2.zero));
            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            Assert.That(commands.Length, Is.Zero);
            CheckOriginal(world, prior);

            // 单独核对经济层对已有投入、只换挂件却没有指定新产品的请求如何处理。
            commands.Add(new FactoryRetoolCommand { FactorySimId = Factory, TargetModule = FactoryModuleKind.Air });
            world.StepEconomy();
            Assert.That(Receipt(world).Rejection, Is.EqualTo(FactoryRetoolRejection.LineOccupied));
            CheckOriginal(world, prior);
        }

        [Test]
        public void KeepPreservesOrder()
        {
            using var world = Start();
            var prior = world.Orders[0];
            var result = Decide(world, AtlasLineAction.Keep);
            Assert.That(result.Input.Current, Is.EqualTo(prior));
            Assert.That(result.Input.UpgradeTo, Is.EqualTo(default(TechTier)));
            Assert.That(result.Status, Is.EqualTo(AtlasProductionStatus.Waiting));
            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
            world.StepEconomy();
            CheckOriginal(world, prior);
        }

        [Test]
        public void SwitchChangesProduct()
        {
            using var world = Start();
            var result = Decide(world, AtlasLineAction.Switch, Aircraft);
            Assert.That(result.Input.Products.Candidates, Does.Contain(Aircraft));
            Assert.That(result.Status, Is.EqualTo(AtlasProductionStatus.Submitted));
            Assert.That(result.OrderId, Is.Positive);
            Assert.That(result.OrderId, Is.Not.EqualTo(Original));
            world.StepEconomy();
            var accepted = Receipt(world);
            Assert.That(accepted.Command.NewOrderId, Is.EqualTo(result.OrderId));
            Assert.That(accepted.Command.TargetModule, Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(accepted.Rejection, Is.EqualTo(FactoryRetoolRejection.None));
            Assert.That(accepted.Order.Id, Is.Zero);
            world.StepEconomy(UniversalFactoryMath.RetoolSeconds * MatchState.TickRate - 1);
            var created = Receipt(world);
            Assert.That(created.Command, Is.EqualTo(accepted.Command));
            Assert.That(created.Order.Id, Is.EqualTo(result.OrderId));
            Assert.That(created.Order.UnitId, Is.EqualTo(Aircraft));
            Assert.That(world.Catalog.TryGetById(Aircraft, out var target), Is.True);
            var expected = UniversalFactoryMath.QuoteRetool(result.Input.Current, target, true);
            Assert.That(created.Order.InvestedMass, Is.EqualTo(expected.RetainedMass));
            Assert.That(created.Order.InvestedEnergy, Is.EqualTo(expected.RetainedEnergy));
            Assert.That(world.Manager.GetComponentData<UniversalFactoryState>(world.Units[1]).ActiveModule,
                Is.EqualTo(FactoryModuleKind.Air));
        }

        [Test]
        public void UpgradeChangesEligibility()
        {
            using var world = Start(false, fastUpgrade: true);
            world.Ai.SetProductionSchedule(0, (lines, available) => (Factory, Tank));
            var result = Decide(world, AtlasLineAction.Upgrade);
            Assert.That(result.Input.Products.Tier, Is.EqualTo(TechTier.T1));
            CollectionAssert.DoesNotContain(result.Input.Products.Candidates, AdvancedTank);
            Assert.That(result.Input.UpgradeTo, Is.EqualTo(TechTier.T2));
            Assert.That(result.Status, Is.EqualTo(AtlasProductionStatus.Submitted));
            Assert.That(world.Ai.LastProductionSchedule(0), Is.Empty);
            world.StepEconomy();
            var accepted = Receipt(world);
            Assert.That(accepted.Rejection, Is.EqualTo(FactoryRetoolRejection.None));
            Assert.That(accepted.Order.Kind, Is.EqualTo(WorkKind.FactoryUpgrade));
            Assert.That(accepted.Order.Id, Is.EqualTo(result.OrderId));
            Assert.That(accepted.Order.UpgradeTier, Is.EqualTo(TechTier.T2));
            world.StepEconomy(MatchState.TickRate - 1);
            var after = Decide(world, AtlasLineAction.Keep);
            Assert.That(after.Input.Products.Tier, Is.EqualTo(TechTier.T2));
            Assert.That(after.Input.Products.Candidates, Does.Contain(AdvancedTank));
            Assert.That(world.Ai.LastProductionSchedule(0)[0].Candidates, Does.Contain(AdvancedTank));
        }

        [Test]
        public void SwitchReleasesOnlyPriorBalanceAndCreditsRetainedWork()
        {
            using var world = Start(secondFactory: true);
            var prior = world.Orders[0];
            Assert.That(world.Catalog.TryGetById(Aircraft, out var target), Is.True);
            Assert.That(world.Catalog.TryGetById(Tank, out var tank), Is.True);
            var retained = UniversalFactoryMath.QuoteRetool(prior, target, true);
            Assert.That(retained.Progress, Is.Positive);
            var cost = new float2(target.Combat.MassCost, target.Combat.EnergyCost);
            var oldBalance = new float2(tank.Combat.MassCost, tank.Combat.EnergyCost) * (1 - prior.Progress);
            Stock(world, cost.x, cost.y);
            world.Ai.SetLineDecision(0, line => line.FactoryId == Factory ? (AtlasLineAction.Switch, Aircraft) : default);
            world.Ai.SetProductionSchedule(0, (lines, available) =>
            {
                Assert.That(lines.Count, Is.EqualTo(1));
                Assert.That(lines[0].FactoryId, Is.EqualTo(3));
                Assert.That(math.distance(available, cost * retained.Progress), Is.LessThan(.0001f));
                return (3u, Tank);
            });
            world.Ai.Update();
            var result = world.Ai.LastLineDecisions(0)[0];
            Assert.That(result.Status, Is.EqualTo(AtlasProductionStatus.Submitted));
            Assert.That(math.distance(result.Reserved, cost * (1 - retained.Progress) - oldBalance), Is.LessThan(.0001f));
            Assert.That(world.Ai.LastProductionSchedule(0)[0].Status, Is.EqualTo(AtlasProductionStatus.Submitted));
            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.EqualTo(2));
        }

        [Test]
        public void UnfundedSwitchLeavesOriginalIntact()
        {
            using var world = Start();
            var prior = world.Orders[0];
            Stock(world, 0, 400);
            var result = Decide(world, AtlasLineAction.Switch, Aircraft);
            Assert.That(result.Input.Products.Candidates, Does.Contain(Aircraft));
            Assert.That(result.Status, Is.EqualTo(AtlasProductionStatus.Rejected));
            Assert.That(result.Reserved, Is.EqualTo(float2.zero));
            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
            CheckOriginal(world, prior);
        }

        [Test]
        public void UpgradeNeedsOnlyFirstPayment()
        {
            using var world = Start(false);
            Stock(world, 10, 30);
            world.Economy.ElementAt(0).MassDemand = world.Economy[0].MassGeneration;
            var result = Decide(world, AtlasLineAction.Upgrade);
            Assert.That(result.Status, Is.EqualTo(AtlasProductionStatus.Submitted));
            world.StepEconomy();
            Assert.That(Receipt(world).Order.Id, Is.EqualTo(result.OrderId));
            var order = world.Orders.AsNativeArray().ToArray().Single(o => o.Id == result.OrderId);
            Assert.That(order.InvestedMass, Is.Positive);
            Assert.That(order.InvestedEnergy, Is.Positive);
        }

        sealed class PendingUpgrade : IFactionDoctrine
        {
            readonly AtlasFactionDoctrine doctrine = new();
            public Faction Faction => Faction.Atlas;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                var memory = context.Observation.Influence;
                memory.PendingFactoryUpgrade = Factory;
                memory.PendingFactoryUpgradeTier = TechTier.T1;
                memory.PendingFactoryUpgradeSince = context.Tick;
                doctrine.Apply(plan, context);
                Assert.That(memory.PendingFactoryUpgrade, Is.Zero);
            }
        }

        [Test]
        public void StaleUpgradeYieldsButQueuedCommandStays()
        {
            using var world = Start(false, secondFactory: true);
            world.Ai.Registry.Register(new PendingUpgrade());
            var queued = new FactoryRetoolCommand
            {
                FactorySimId = 3, NewOrderId = 81, TargetUnitId = Tank,
                TargetModule = FactoryModuleKind.Land, ExitPosition = new float2(42, 38)
            };
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(queued);
            world.Ai.SetProductionSchedule(0, (lines, available) => default);
            var result = Decide(world, AtlasLineAction.Keep);
            Assert.That(result.Input.UpgradeTo, Is.EqualTo(TechTier.T2));
            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            Assert.That(commands.Length, Is.EqualTo(1));
            Assert.That(commands[0], Is.EqualTo(queued));
            world.StepEconomy();
            Assert.That(Receipt(world).Order.Id, Is.EqualTo(queued.NewOrderId));
        }

        [Test]
        public void KeepOverridesAirResponseUntilUnbound()
        {
            using var world = Start(airThreat: true);
            var prior = world.Orders[0];
            Decide(world, AtlasLineAction.Keep);
            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
            CheckOriginal(world, prior);
            world.Ai.SetLineDecision(0, null);
            world.StepEconomy(15);
            world.Ai.Update();
            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            Assert.That(commands.Length, Is.EqualTo(1));
            Assert.That(commands[0].TargetModule, Is.EqualTo(FactoryModuleKind.Air));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void BindingOrderAndIndependentRemoval(bool lineFirst)
        {
            using var world = Start(false);
            AtlasLineDecision keep = line => default;
            if (lineFirst) world.Ai.SetLineDecision(0, keep);
            world.Ai.SetProductionSchedule(0, (lines, available) => default);
            if (!lineFirst) world.Ai.SetLineDecision(0, keep);
            world.Ai.Update();
            Assert.That(world.Ai.LastLineDecisions(0).Count, Is.EqualTo(1));
            Assert.That(world.Ai.LastProductionSchedule(0).Count, Is.EqualTo(1));
            world.StepEconomy();
            world.Ai.Update();
            Assert.That(world.Ai.LastLineDecisions(0), Is.Empty);
            Assert.That(world.Ai.LastProductionSchedule(0), Is.Empty);
            if (lineFirst) world.Ai.SetProductionSchedule(0, null);
            else world.Ai.SetLineDecision(0, null);
            world.StepEconomy(14);
            world.Ai.Update();
            Assert.That(world.Ai.LastLineDecisions(0).Count, Is.EqualTo(lineFirst ? 1 : 0));
            Assert.That(world.Ai.LastProductionSchedule(0).Count, Is.EqualTo(lineFirst ? 0 : 1));
            if (lineFirst)
            {
                Assert.That(world.Orders[0].UnitId, Is.EqualTo(106));
                Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.EqualTo(1));
            }
            else Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
        }
    }
}

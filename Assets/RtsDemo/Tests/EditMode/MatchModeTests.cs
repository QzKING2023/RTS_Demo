using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class MatchModeTests
    {
        [TestCase("Normal4v4", "Ordinary", 0)]
        [TestCase("Scale4v4", "Scale4v4", 0)]
        [TestCase("Growth", "Growth", 3200)]
        [TestCase("Static", "Static", 16)]
        public void SpectatorAndBatchCopyTheSameOpening(string scenario, string name, int units)
        {
            var args = new[] { "-benchmark4v4", "-scenario", scenario, "-report", "report.json", "-screenshotDir", "images" };
            if (units != 0) args = args.Concat(new[] { "-spawnUnits", units.ToString() }).ToArray();
            var options = BenchmarkArguments.Parse(args);
            Assert.That(options.Errors, Is.Empty);
            var config = options.LaunchConfig();
            var request = new BatchMatchRequest(config, 1);
            var copy = config.Clone();
            config.Scenario = null;
            Assert.That(copy.ScenarioName, Is.EqualTo(name));
            Assert.That(request.ConfigFor(0).ScenarioName, Is.EqualTo(name));
            using var game = new SpectatorEntryFixture(copy);
            using var roster = game.Manager.CreateEntityQuery(typeof(UnitIdentity));
            // Static adds ten mobiles to the six mobile and two stationary cores.
            Assert.That(roster.CalculateEntityCount(), Is.EqualTo(scenario == "Static" ? 18 : 8));
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            using var batch = BatchMatchRunner.Start(request, path);
            TickDigest expected = null;
            batch.TickCompleted += (manager, match) => expected = TickDigest.Capture(manager, match);
            game.Step();
            batch.Advance(1);
            Assert.That(batch.Error, Is.Null);
            Assert.That(expected, Is.Not.Null);
            Assert.That(TickDigest.FirstDifference(new[] { expected },
                new[] { TickDigest.Capture(game.Manager, game.Match) }), Is.Null);
        }

        [Test]
        public void OrdinaryScoutLeavesWithAnIdleAllyRegardlessOfHiddenEnemyProduction()
        {
            var baseline = Trace(0);
            var reinforced = Trace(24);
            CollectionAssert.AreEqual(baseline, reinforced);

            static (float2 position, int2 goal)[] Trace(int reinforcements)
            {
                var config = MatchLaunchConfig.CreateDefault(4);
                var map = config.BuildMap();
                using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
                var setup = config.BuildMatchSetup(map, catalog);
                ref var own = ref setup.Seats[0];
                own.Loadout = new[] { own.Loadout[0], new StartingUnit { UnitId = 121, Count = 1 } };
                ref var enemy = ref setup.Seats[7];
                if (reinforcements > 0)
                    enemy.Loadout = new[] { enemy.Loadout[0], new StartingUnit { UnitId = 111, Count = reinforcements } };
                using var world = new CombatTestWorld(map, setup);
                world.EnableAi(42, 0); // Everyone else, including our three allies, has no production orders.
                var from = world.Pose(0).Position;
                var trace = new (float2, int2)[120];
                for (int i = 0; i < trace.Length; i++)
                {
                    world.StepAiFull();
                    trace[i] = (world.Pose(1).Position, world.Manager.GetComponentData<LandOrder>(world.Units[1]).GoalCell);
                    for (int j = world.Units.Length - reinforcements; j < world.Units.Length; j++)
                        Assert.That(world.Manager.GetComponentData<TeamIntel>(world.Units[j]).Team0.Mask, Is.EqualTo(IntelMask.None));
                }
                Assert.That(math.distance(from, world.Pose(1).Position), Is.GreaterThan(4 * map.CellSize));
                return trace;
            }
        }

        [TestCase(1, false)] [TestCase(2, false)] [TestCase(3, false)] [TestCase(4, false)]
        [TestCase(4, true)]
        public void OnlyExplicitScaleOpeningBoostsExtractionGenerationAndWork(int size, bool accelerated)
        {
            var options = BenchmarkArguments.Parse("-benchmark4v4", "-scenario", accelerated ? "Scale4v4" : "Normal4v4",
                "-report", "report.json", "-screenshotDir", "images");
            Assert.That(options.Errors, Is.Empty);
            var config = size == 4 ? options.LaunchConfig() : MatchLaunchConfig.CreateDefault(size);
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            var map = config.BuildMap();
            var setup = config.BuildMatchSetup(map, catalog);
            Assert.That(setup.Seats[0].StartingMass, Is.EqualTo(accelerated ? 840 : 210));
            Assert.That(setup.Seats[0].StartingEnergy, Is.EqualTo(accelerated ? 2880 : 720));

            // Same Atlas equipment, available stock and six Ticks of work at every team size.
            setup.Seats[0].StartingMass = 210;
            setup.Seats[0].StartingEnergy = 720;
            setup.Seats[0].Loadout = new[]
            {
                setup.Seats[0].Loadout[0], new StartingUnit { UnitId = 107, Count = 1 },
                new StartingUnit { UnitId = 109, Count = 1 }
            };
            using var world = new CombatTestWorld(map, setup);
            var deposit = map.MassDeposits.ToArray().First(cell => map[cell].Tier == ElevationTier.Plains);
            float2 site = ((float2)deposit + .5f) * map.CellSize;
            world.Place(world.Units[1], site.x, site.y);
            StreamingEconomyTests.AddOrder(world, 1, WorkKind.Construction, 109, world.Pose(0).Position + new float2(4, 0));
            StreamingEconomyTests.Assign(world, 0, 1);
            world.StepEconomy(6);
            Assert.That(world.Economy[0].TotalMassGenerated, Is.EqualTo(accelerated ? 11.2 : .8).Within(.0001));
            Assert.That(world.Economy[0].TotalEnergyGenerated, Is.EqualTo(accelerated ? 33.6 : 2.4).Within(.0001));
            Assert.That(world.Orders[0].Progress, Is.EqualTo(accelerated ? 1f / 3 : 1f / 15).Within(.0001));
        }

        [TestCase(1)] [TestCase(2)] [TestCase(3)] [TestCase(4)]
        public void OrdinarySeatsStartWithOneCoreAndTheSameFactionResources(int size)
        {
            var config = MatchLaunchConfig.CreateDefault(size);
            foreach (Faction faction in new[] { Faction.Atlas, Faction.Lattice, Faction.Amalgam })
            {
                foreach (byte seat in config.GetAiControlledSeatIndices()) config.SetSeatFaction(seat, faction);
                using var game = new SpectatorEntryFixture(config);
                using var units = game.Manager.CreateEntityQuery(typeof(UnitIdentity));
                Assert.That(units.CalculateEntityCount(), Is.EqualTo(2 * size));
                foreach (var seat in game.Manager.GetBuffer<SeatState>(game.Match, true))
                    Assert.That(seat.LiveCores, Is.EqualTo(1));
                foreach (var seat in game.Manager.GetBuffer<SeatEconomy>(game.Match, true))
                {
                    if (faction == Faction.Amalgam)
                    {
                        Assert.That(seat.MotherMassStored, Is.EqualTo(560));
                        Assert.That(seat.UsesEnergy, Is.False);
                        Assert.That(seat.EnergyStored, Is.Zero);
                    }
                    else
                    {
                        Assert.That(seat.MassStored, Is.EqualTo(210), faction.ToString());
                        Assert.That(seat.EnergyStored, Is.EqualTo(720), faction.ToString());
                    }
                }
            }
        }
    }
}

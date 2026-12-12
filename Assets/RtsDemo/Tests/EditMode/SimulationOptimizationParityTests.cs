using System.Collections.Generic;
using System.IO;
using System.Linq;
using RtsDemo.Presentation;
using Unity.Jobs.LowLevel.Unsafe;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class SimulationOptimizationParityTests
    {
        [Test]
        public void LayeredCrossingDetectsChangedCentersAndGapsInTheReplay()
        {
            List<TickDigest> Play(bool reverse, bool change)
            {
                using var game = LayeredOccupancyTests.Crossing(reverse);
                var trace = new List<TickDigest> { TickDigest.Capture(game.Manager, game.Match) };
                for (int tick = 1; tick <= 3; tick++)
                {
                    game.Step();
                    if (tick == 1)
                    {
                        Assert.That(game.Pose(1).Position, Is.EqualTo(new float2(26, 14)));
                        Assert.That(game.Pose(2).Position, Is.EqualTo(game.Pose(1).Position));
                        Assert.That(game.Pose(2).Elevation, Is.GreaterThan(game.Pose(1).Elevation));
                        Assert.That(game.Pose(3).Position, Is.EqualTo(new float2(26, 22)));
                        Assert.That(game.Pose(4).Position, Is.EqualTo(game.Pose(3).Position));
                        Assert.That(game.Pose(4).Elevation, Is.LessThan(game.Pose(3).Elevation));
                        TestContext.WriteLine($"Tick 1 air {game.Pose(1).Center}/{game.Pose(2).Center}, " +
                            $"divers {game.Pose(3).Center}/{game.Pose(4).Center}");
                    }
                    if (tick == 2 && change)
                    {
                        var pose = game.Pose(2);
                        pose.Elevation += .125f;
                        game.Manager.SetComponentData(game.Units[2], pose);
                    }
                    trace.Add(TickDigest.Capture(game.Manager, game.Match));
                }
                return trace;
            }

            var reference = Play(false, false);
            var replay = Play(true, false);
            Assert.That(TickDigest.FirstDifference(reference, replay), Is.Null);
            StringAssert.StartsWith("Tick 2 Movement", TickDigest.FirstDifference(reference, Play(true, true)));
            replay.RemoveAt(2);
            StringAssert.StartsWith("Tick 2 missing", TickDigest.FirstDifference(reference, replay));
            StringAssert.StartsWith("Tick 2 unexpected", TickDigest.FirstDifference(replay, reference));
        }

        [Test]
        public void DeepDetourReplaysThroughTheBypassToTheOrderedGoal()
        {
            List<TickDigest> Play()
            {
                using var game = DiveRouteTests.Pair(true, HeightBand.Deep, .5f, .25f, false);
                game.Place(game.Units[1], 6, 2);
                game.Place(game.Units[2], 6, 6);
                DiveRouteTests.Order(game, 2);
                var trace = new List<TickDigest>();
                bool crossed = false;
                for (int tick = 1; tick <= 72; tick++)
                {
                    game.Step();
                    trace.Add(TickDigest.Capture(game.Manager, game.Match));
                    var position = game.Pose(2).Position;
                    if (position.x >= 16 && position.x < 20)
                    {
                        Assert.That((int)(position.y / 4), Is.EqualTo(4));
                        if (!crossed) TestContext.WriteLine($"Tick {tick} bypass {game.Pose(2).Center}");
                        crossed = true;
                    }
                    if (math.all(position == new float2(30, 6))) break;
                }
                Assert.That(crossed);
                Assert.That(game.Pose(2).Position, Is.EqualTo(new float2(30, 6)));
                TestContext.WriteLine($"Tick {game.State.Tick} arrived");
                return trace;
            }
            Assert.That(TickDigest.FirstDifference(Play(), Play()), Is.Null);
        }

        [TestCase(HeightBandMask.HighAir)]
        [TestCase(HeightBandMask.None)]
        public void HeightEligibilityReplaysAtTheHorizontalBoundary(HeightBandMask excluded)
        {
            List<TickDigest> Play()
            {
                using var game = HeightEligibilityTests.Pair(105, 121, 16, false, excluded);
                var trace = new List<TickDigest>();
                for (int tick = 1; tick <= 45; tick++)
                {
                    game.Step();
                    trace.Add(TickDigest.Capture(game.Manager, game.Match));
                    if (tick != 1) continue;
                    var id = game.Manager.GetComponentData<WeaponState>(game.Units[1]).TargetId;
                    TestContext.WriteLine($"Tick 1 excluded {excluded}, selected SimId {id}");
                    Assert.That(id, Is.EqualTo(excluded == 0 ? 4u : 0u));
                }
                return trace;
            }
            Assert.That(TickDigest.FirstDifference(Play(), Play()), Is.Null);
        }

        [Test]
        public void SpaceInputsMatterEvenBeforeTheFirstEncounter()
        {
            var seats = new[] { CombatTestWorld.Seat(0,1,1), CombatTestWorld.Seat(4,14,6) };
            TickDigest[] Start(bool clearance = false, bool hill = false, bool flight = false)
            {
                var profile = FlightProfile.Default;
                if (flight) profile.HighY += 1;
                using var game = new CombatTestWorld(seats, flight: profile,
                    terrain: (x, z) => new MapCell(hill && x == 8 ? ElevationTier.Plateau : ElevationTier.Plains),
                    configure: def =>
                    {
                        if (clearance && def.UnitId == 105) def.Space.ClearanceAbove += .125f;
                    });
                return new[] { TickDigest.Capture(game.Manager, game.Match) };
            }
            var baseline = Start();
            StringAssert.StartsWith("Tick 0 Space", TickDigest.FirstDifference(baseline, Start(clearance: true)));
            StringAssert.StartsWith("Tick 0 Space", TickDigest.FirstDifference(baseline, Start(hill: true)));
            StringAssert.StartsWith("Tick 0 Space", TickDigest.FirstDifference(baseline, Start(flight: true)));
        }

        [Test]
        public void ControlledOrderDivergenceReportsFirstTickAndCategory()
        {
            var seats = new[] { CombatTestWorld.Seat(0,1,1), CombatTestWorld.Seat(4,14,6) };
            using var a = new CombatTestWorld(seats);
            using var b = new CombatTestWorld(seats, reverseAllocation:true);
            var reference = new List<TickDigest>();
            var replay = new List<TickDigest>();
            for (int i=1; i<=5; i++)
            {
                a.Step();
                b.Step();
                if (i == 3)
                    b.Manager.SetComponentData(b.Units[1], new LandOrder { HasGoal=true, GoalCell=new int2(4,3) });
                reference.Add(TickDigest.Capture(a.Manager,a.Match));
                replay.Add(TickDigest.Capture(b.Manager,b.Match));
            }
            var difference = TickDigest.FirstDifference(reference,replay);
            StringAssert.Contains("Tick 3",difference);
            StringAssert.Contains("Movement",difference);
        }

        [Test]
        public void DigestDistinguishesSimulationChangesFromPresentation()
        {
            var seats = new[] { CombatTestWorld.Seat(0,1,1), CombatTestWorld.Seat(4,14,6,301) };
            using var game = new CombatTestWorld(seats);
            game.Step();
            var manager = game.Manager;
            var match = game.Match;
            TickDigest[] Capture() => new[] { TickDigest.Capture(manager,match) };
            var before = Capture();
            manager.AddComponentData(game.Units[0],new UnitVisualState { VisualScale = 2 });
            Assert.That(TickDigest.FirstDifference(before,Capture()),Is.Null);
            void Check(string category, System.Action change)
            {
                var previous = Capture();
                change();
                StringAssert.Contains(category, TickDigest.FirstDifference(previous,Capture()));
            }
            Check("Units", () => game.Kill(1));
            Check("Intel", () => manager.SetComponentData(game.Units[0],
                new TeamIntel { Team1 = new IntelEcho { Position = new float2(137,22) } }));
            Check("Economy", () => game.Economy.ElementAt(0).MassStored += 1);
            Check("Orders", () => game.Orders.Add(new WorkOrder { Id = 42 }));
            Check("Faction", () => manager.SetComponentData(game.Units[2],new MotherMassState { CurrentMass = 17 }));
            Check("Combat", () => manager.GetBuffer<Projectile>(match).Add(new Projectile { ShotId = 17 }));
            Check("Seats", () => manager.GetBuffer<SeatState>(match).ElementAt(0).LiveCores--);
            Check("Match", () => manager.SetComponentData(match,
                new MatchState { Tick = game.State.Tick, Finished = true, WinningTeam = 1 }));
        }

        [Test, Timeout(360000)]
        public void SpectatorAndBatchReplayThroughAssassinationAcrossSpeedsAndWorkerCounts()
        {
            var config = MatchLaunchConfig.CreateDefault(1,MapPreset.TwinStraits,42);
            var expected = new List<TickDigest>();
            var path = Path.Combine(Path.GetTempPath(),System.Guid.NewGuid()+".json");
            int workers = JobsUtility.JobWorkerCount;
            try
            {
                using var batch = BatchMatchRunner.Start(new BatchMatchRequest(config,1),path);
                batch.TickCompleted += (manager,match) => expected.Add(TickDigest.Capture(manager,match));
                batch.Advance(36000);
                Assert.That(batch.Status,Is.EqualTo(BatchRunStatus.Completed),batch.Error?.ToString());
                var record = batch.Ledger.Records.Single();
                Assert.That(expected.Count,Is.EqualTo(record.DurationTicks));
                foreach (int speed in new[] { 1, 2, 4 })
                {
                    JobsUtility.JobWorkerCount = speed == 2 ? 0 : workers;
                    var replay = new List<TickDigest>();
                    using var game = new SpectatorEntryFixture(config);
                    game.Replay(speed,replay);
                    Assert.That(TickDigest.FirstDifference(expected,replay),Is.Null,
                        $"Speed {speed}x, workers {JobsUtility.JobWorkerCount}");
                    TestContext.WriteLine($"Speed {speed}x, workers {JobsUtility.JobWorkerCount}, " +
                        $"ticks {replay.Count}, winner {game.State.WinningTeam}");
                    game.AssertAssassination();
                    Assert.That(game.State.WinningTeam,Is.EqualTo(record.WinningTeam));
                    Assert.That(game.State.Tick,Is.EqualTo(record.DurationTicks));
                }
            }
            finally
            {
                JobsUtility.JobWorkerCount = workers;
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Test]
        public void MixedArmiesReplayTickForTickAcrossAllocationOrders()
        {
            var seats = new[] { CombatTestWorld.Seat(0, 3, 4, 101, troops:16),
                CombatTestWorld.Seat(1, 3, 12, 301, troops:16), CombatTestWorld.Seat(4, 20, 4, 201, troops:16),
                CombatTestWorld.Seat(5, 20, 12, 101, troops:16) };
            for (int i = 0; i < seats.Length; i++)
            {
                seats[i].StartingMass = seats[i].MassStorageCap = 210;
                seats[i].StartingEnergy = seats[i].EnergyStorageCap = seats[i].Faction == Faction.Amalgam ? 0 : 720;
            }
            var deposits = seats.Select(s => s.Anchor + new int2(0,1)).ToArray();
            using var a = new CombatTestWorld(seats,24,18,deposits:deposits);
            using var b = new CombatTestWorld(seats,24,18,deposits:deposits,reverseAllocation:true);
            a.EnableAi(42,0,1,4,5);
            b.EnableAi(42,0,1,4,5);
            using var left = new ClashMetricsSampler(a.Manager,a.Match);
            using var right = new ClashMetricsSampler(b.Manager,b.Match);
            while (!a.State.Finished && a.State.Tick < 36000)
            {
                a.StepAiFull();
                b.StepAiFull();
                var first = TickDigest.Capture(a.Manager,a.Match);
                var second = TickDigest.Capture(b.Manager,b.Match);
                Assert.That(TickDigest.FirstDifference(new[] { first },new[] { second }), Is.Null);
                Assert.That(b.State,Is.EqualTo(a.State));
                Assert.That(right.Sample(),Is.EqualTo(left.Sample()));
            }
            Assert.That(a.State.Finished,Is.True);
            CollectionAssert.AreEqual(a.Events,b.Events);
            CollectionAssert.AreEqual(a.Manager.GetBuffer<SeatState>(a.Match).AsNativeArray().ToArray(),
                b.Manager.GetBuffer<SeatState>(b.Match).AsNativeArray().ToArray());
        }

        [Test]
        public void SameTickImpactCountsAtPeakAndDeadTroopCountsOnlyAsWreckage()
        {
            var seats = new[] { CombatTestWorld.Seat(0,1,1), CombatTestWorld.Seat(4,3,1,201,troops:0) };
            using var w = new CombatTestWorld(seats,configure:d =>
            {
                d.Combat.MoveSpeed=0;
                d.Weapon.Mode=d.UnitId==101?WeaponMode.Direct:WeaponMode.None;
                d.Weapon.Speed=600;
                d.Weapon.Gravity=0;
                d.Weapon.TurnRate=300;
            });
            w.Kill(1);
            var before=w.Manager.GetComponentData<Health>(w.Units[2]).Current;
            // One unrelated projectile remains airborne throughout this tick.
            var pose=w.Pose(0);
            w.Manager.GetBuffer<Projectile>(w.Match).Add(new Projectile { Team=0, LaunchTick=1,
                Lifetime=1, Origin=new float3(pose.Position.x,pose.Elevation+10,pose.Position.y) });
            using var sampler=new ClashMetricsSampler(w.Manager,w.Match);
            w.Step();
            var tick=sampler.Sample();
            Assert.That(w.Manager.GetComponentData<Health>(w.Units[2]).Current,Is.LessThan(before));
            Assert.That(tick.ShotsFired,Is.EqualTo(1));
            Assert.That(tick.InFlightProjectiles,Is.EqualTo(1));
            Assert.That(tick.PeakInFlightProjectiles,Is.EqualTo(2));
            Assert.That(tick.LiveMobileUnits,Is.EqualTo(1));
            Assert.That(tick.MobileUnitsBySeat[0],Is.EqualTo(1));
            Assert.That(tick.MobileUnitsBySeat[4],Is.Zero);
            Assert.That(tick.LiveStructures,Is.EqualTo(1));
            Assert.That(tick.WreckageCount,Is.EqualTo(1));
            w.Step();
            tick=sampler.Sample();
            Assert.That(tick.TickPeakInFlightProjectiles,Is.EqualTo(1));
            Assert.That(tick.PeakInFlightProjectiles,Is.EqualTo(2));
        }
    }
}

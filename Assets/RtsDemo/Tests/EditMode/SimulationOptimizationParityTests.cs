using System.Collections.Generic;
using System.IO;
using System.Linq;
using RtsDemo.Presentation;
using Unity.Jobs.LowLevel.Unsafe;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class SimulationOptimizationParityTests
    {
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

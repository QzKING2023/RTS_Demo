using System.Linq;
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

using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class BallisticsAndWreckageTests
    {
        [TestCase(WeaponMode.Direct,false)] [TestCase(WeaponMode.Indirect,true)]
        public void CliffControlsAcquisitionAndDamage(WeaponMode mode,bool clears)
        {
            var seats = new[]{CombatTestWorld.Seat(0,1,1,troops:0),CombatTestWorld.Seat(4,4,1,201,troops:0)};
            using var f = new CombatTestWorld(seats,7,3,(x,z) =>
                new MapCell(x == 2 ? ElevationTier.Plateau : ElevationTier.Plains),a =>
                {
                    a.Combat.MoveSpeed = 0;
                    a.Weapon.Mode = a.UnitId == 101 ? mode : WeaponMode.None;
                });
            var heading = f.Pose(0).HeadingRadians;
            f.Step(12);
            Assert.That(f.Manager.GetComponentData<WeaponState>(f.Units[0]).TargetId != 0,Is.EqualTo(clears));
            if (clears)
            {
                Assert.That(f.Manager.GetComponentData<UnitTurretYaw>(f.Units[0]).WorldYawRadians,Is.GreaterThan(1));
                Assert.That(f.Pose(0).HeadingRadians,Is.EqualTo(heading));
            }
            f.Step(90);
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[1]).Current < 2240,Is.EqualTo(clears));
        }

        [TestCase(false)] [TestCase(true)]
        public void LethalHitConvertsUnitOrStructureAtItsOriginalPose(bool structure)
        {
            var seats = new[]{CombatTestWorld.Seat(0,1,1,troops:0),CombatTestWorld.Seat(4,5,1)};
            using var f = new CombatTestWorld(seats,configure:a =>
            {
                a.Combat.MoveSpeed = 0;
                a.Weapon.Mode = WeaponMode.None;
                if (a.UnitId == 102) a.Chassis.IsStructure = structure;
            });
            var pose = f.Pose(2);
            f.Manager.GetBuffer<Projectile>(f.Match).Add(new Projectile
            {
                ShotId = 1, LaunchTick = 1, Team = 0, Lifetime = 1, Damage = 9999,
                Origin = new float3(pose.Position.x,pose.Elevation+.5f,pose.Position.y)
            });
            f.Step(2);
            Assert.That(f.Pose(2),Is.EqualTo(pose));
            Assert.That(f.Manager.HasComponent<Health>(f.Units[2]),Is.False);
            Assert.That(f.Manager.GetComponentData<Wreckage>(f.Units[2]).MassValue,Is.EqualTo(70));
            Assert.That(f.State.Finished,Is.False);
        }

        [TestCase(true)] [TestCase(false)]
        public void FastProjectileResolvesFirstContactAndSplash(bool cliff)
        {
            var seats = new[]{CombatTestWorld.Seat(0,1,1,troops:0),CombatTestWorld.Seat(4,4,1,201,troops:2)};
            using var f = new CombatTestWorld(seats,8,4,(x,z) =>
                new MapCell(cliff && x == 2 ? ElevationTier.Plateau : ElevationTier.Plains),
                a => { a.Combat.MoveSpeed = 0; a.Weapon.Mode = WeaponMode.None; });
            // Place one troop inside the splash radius, and one outside.
            var near = f.Pose(2);
            near.Position = f.Pose(1).Position + new float2(0,2.5f);
            f.Manager.SetComponentData(f.Units[2],near);
            var far = f.Pose(3);
            far.Position = near.Position + new float2(0,4);
            f.Manager.SetComponentData(f.Units[3],far);
            var p = f.Pose(0);
            f.Manager.GetBuffer<Projectile>(f.Match).Add(new Projectile
            {
                Origin = new float3(p.Position.x,p.Elevation+.7f,p.Position.y), Velocity = new float3(600,0,0),
                Team = 0, ShotId = 1, LaunchTick = 1, Lifetime = 1, Damage = 150, SplashRadius = 4
            });
            f.Step();
            Assert.That(f.Manager.GetBuffer<Projectile>(f.Match).Length,Is.Zero);
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[1]).Current,Is.EqualTo(cliff ? 2240 : 2090));
            Assert.That(f.Manager.HasComponent<Wreckage>(f.Units[2]),Is.EqualTo(!cliff));
            if (!cliff)
            {
                Assert.That(f.Pose(2),Is.EqualTo(near));
                Assert.That(f.Manager.GetComponentData<Wreckage>(f.Units[2]).MassValue,Is.EqualTo(17.5f));
            }
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[3]).Current,Is.EqualTo(140));
        }

        [TestCase(0f,0f,3f,true)] [TestCase(9f,0f,3f,true)]
        [TestCase(9f,0f,100f,false)] [TestCase(9f,100f,0f,false)] [TestCase(0f,0f,0f,false)]
        public void SolverHandlesVerticalStraightAndUnreachableShots(float gravity,float x,float y,bool reachable)
        {
            var delta = new float3(x,y,0);
            var weapon = new WeaponProfile { Speed = 10, Gravity = gravity, Mode = WeaponMode.Direct };
            Assert.That(Ballistics.Solve(delta,weapon,out var v,out float t),Is.EqualTo(reachable));
            if (reachable) Assert.That(math.distance(delta,Ballistics.Position(default,v,gravity,t)),Is.LessThan(.0001f));
        }
    }
}

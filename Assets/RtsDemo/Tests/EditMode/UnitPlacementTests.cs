using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class UnitPlacementTests
    {
        [Test]
        public void SpawnCommitsBodyCenterIndependentOfFootprint()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 2, 3, troops: 0),
                CombatTestWorld.Seat(4, 12, 3, troops: 0)
            }, configure: unit =>
            {
                if (unit.UnitId != 101) return;
                unit.Space.BodyHeight = 1.5f;
                unit.Chassis.ChassisRadius = .4f;
            });
            Assert.That(world.Pose(0).Elevation, Is.EqualTo(4.75f));
        }

        [Test]
        public void CommittedCenterFollowsTheRampOnEveryTick()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 1, 0, troops: 0),
                CombatTestWorld.Seat(4, 7, 0, 201, troops: 0)
            }, 8, 1, (x, z) => x == 3 ? new MapCell(ElevationTier.Plains, RampDirection.PositiveX) :
                new MapCell(x < 3 ? ElevationTier.Plains : ElevationTier.Plateau), unit =>
            {
                unit.Weapon.Mode = WeaponMode.None;
                if (unit.UnitId != 101) return;
                unit.Space.BodyHeight = 1.5f;
                unit.Chassis.ChassisRadius = .4f;
                unit.Combat.MoveSpeed = 30;
            });
            world.Manager.SetComponentData(world.Units[0], new LandOrder { HasGoal = true, GoalCell = new int2(5, 0) });
            for (int tick = 1; tick <= 12; tick++)
            {
                world.Step();
                var pose = world.Pose(0);
                float ground = 4 + .5f * math.clamp(tick - 6, 0, 4);
                Assert.That(pose.Center, Is.EqualTo(new float3(6 + tick, ground + .75f, 2)), $"Tick {tick}");
            }
        }
    }
}

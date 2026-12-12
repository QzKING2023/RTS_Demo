using System;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.SpaceLab;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class DiveRouteTests
    {
        static CombatTestWorld Channel(bool open, Action<UnitDefinitionAsset> configure, params ushort[] roster)
        {
            var map = DiveChannel.Create(open);
            return new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, DiveChannel.Start.x, DiveChannel.Start.y, roster),
                CombatTestWorld.Seat(4, 8, 1, troops: 0)
            }, map.Size.x, map.Size.y, (x, z) => map[new int2(x, z)], unit =>
            {
                unit.Weapon.Mode = WeaponMode.None;
                unit.Combat.MoveSpeed = 0;
                if (unit.Domain != CombatDomain.Submerged) return;
                unit.Combat.MoveSpeed = 30;
                unit.Chassis.ChassisRadius = .5f;
                unit.Space = new UnitSpace
                {
                    Band = HeightBand.Shallow, BodyHeight = .5f,
                    ClearanceAbove = .125f, ClearanceBelow = .25f
                };
                configure(unit);
            });
        }

        internal static CombatTestWorld Pair(bool open, HeightBand band, float height, float below, bool restrictedFirst)
        {
            ushort[] roster = restrictedFirst ? new ushort[] { 101, 120, 104 } : new ushort[] { 101, 104, 120 };
            return Channel(open, unit =>
            {
                if (unit.UnitId != 120) return;
                unit.Space.Band = band;
                unit.Space.BodyHeight = height;
                unit.Space.ClearanceBelow = below;
            }, roster);
        }

        internal static void Order(CombatTestWorld world, int index) =>
            world.Manager.SetComponentData(world.Units[index], new LandOrder
            {
                HasGoal = true, GoalCell = DiveChannel.Goal,
                HasDestination = true, Destination = new float2(30, 6)
            });

        static void DirectAtlas(CombatTestWorld world)
        {
            world.EnableAi(42, 0);
            world.Ai.Registry.Register(new StrategicIntelTests.PlanOverride(Faction.Atlas, new AtlasFactionDoctrine(),
                plan => plan.ObjectiveCell = DiveChannel.Goal));
            world.Ai.Update();
        }

        [TestCase(false, HeightBand.Deep, .5f, .25f, 2)]
        [TestCase(true, HeightBand.Deep, .5f, .25f, 2)]
        [TestCase(false, HeightBand.Shallow, .51f, .25f, 3)]
        [TestCase(true, HeightBand.Shallow, .51f, .25f, 3)]
        [TestCase(false, HeightBand.Shallow, .5f, .26f, 3)]
        [TestCase(true, HeightBand.Shallow, .5f, .26f, 3)]
        public void ClosedChannelAssignsTheReachableGoalForEachRequestInEitherOrder(
            bool restrictedFirst, HeightBand band, float height, float below, int fallbackX)
        {
            using var world = Pair(false, band, height, below, restrictedFirst);
            int restricted = restrictedFirst ? 1 : 2;
            int shallow = 3 - restricted;
            world.Place(world.Units[restricted], 6, 6);
            world.Place(world.Units[shallow], 6, 14);
            DirectAtlas(world);
            for (int decision = 0; decision < 4; decision++)
            {
                var goal = world.Manager.GetComponentData<LandOrder>(world.Units[restricted]);
                Assert.That(goal.HasGoal);
                Assert.That(goal.GoalCell, Is.EqualTo(new int2(fallbackX, 1)));
                Assert.That(world.Manager.GetComponentData<LandOrder>(world.Units[shallow]).GoalCell,
                    Is.EqualTo(DiveChannel.Goal));
                world.Step(15);
                world.Ai.Update();
            }
            Assert.That((int2)(world.Pose(restricted).Position / 4), Is.EqualTo(new int2(fallbackX, 1)));
            Assert.That((int2)(world.Pose(shallow).Position / 4), Is.EqualTo(DiveChannel.Goal));
        }

        [TestCase(false, HeightBand.Deep, .5f, .25f)]
        [TestCase(true, HeightBand.Deep, .5f, .25f)]
        [TestCase(false, HeightBand.Shallow, .51f, .25f)]
        [TestCase(true, HeightBand.Shallow, .51f, .25f)]
        [TestCase(false, HeightBand.Shallow, .5f, .26f)]
        [TestCase(true, HeightBand.Shallow, .5f, .26f)]
        public void SuccessiveOrdersToOneGoalKeepTheCorrectCrossingInEitherOrder(
            bool restrictedFirst, HeightBand band, float height, float below)
        {
            using var world = Pair(true, band, height, below, false);
            foreach (int actor in restrictedFirst ? new[] { 2, 1 } : new[] { 1, 2 })
            {
                world.Place(world.Units[3 - actor], 6, 2);
                world.Place(world.Units[actor], 6, 6);
                Order(world, actor);
                int row = -1;
                for (int i = 0; i < 72; i++)
                {
                    world.Step();
                    var position = world.Pose(actor).Position;
                    if (position.x >= 16 && position.x < 20) row = (int)(position.y / 4);
                    if (math.all(position == new float2(30, 6))) break;
                }
                Assert.That(row, Is.EqualTo(actor == 1 ? 1 : 4));
                Assert.That(world.Pose(actor).Position, Is.EqualTo(new float2(30, 6)));
                world.Manager.SetComponentData(world.Units[actor], new LandOrder());
            }
        }

        [Test]
        public void StalledAtlasDiverUsesTheOpenDeepPassageForItsFirstDetourLeg()
        {
            using var world = Channel(true, unit => unit.Space.Band = HeightBand.Deep, 101, 104, 120);
            world.Place(world.Units[1], 10, 6);
            world.Place(world.Units[2], 10, 2);
            DirectAtlas(world);
            var actor = world.Units[1];
            Assert.That(world.Manager.GetComponentData<LandOrder>(actor).GoalCell, Is.EqualTo(DiveChannel.Goal));
            // Reproduce one stationary decision interval with an ally immediately behind the diver.
            var state = world.State;
            state.Tick = 15;
            world.Manager.SetComponentData(world.Match, state);
            world.Ai.Update();
            Assert.That(world.Manager.GetComponentData<LandOrder>(actor).GoalCell, Is.EqualTo(new int2(2, 4)));
            world.Manager.SetComponentData(world.Units[2], new LandOrder());
            world.Step(15);
            Assert.That(world.Pose(1).Position, Is.EqualTo(new float2(10, 18)));
            world.Ai.Update();
            world.Step(48);
            Assert.That((int2)(world.Pose(1).Position / 4), Is.EqualTo(DiveChannel.Goal));
        }

        [TestCase(HeightBand.Deep, true, 4)]
        [TestCase(HeightBand.Shallow, true, 1)]
        [TestCase(HeightBand.Deep, false, -1)]
        [TestCase(HeightBand.Shallow, false, 1)]
        public void ActualCrossingAndFirstArrivalDependOnDepthAndOpenPassage(HeightBand band, bool open, int crossing)
        {
            using var world = Channel(open, unit => unit.Space.Band = band, 101, 104);
            Order(world, 1);
            int row = -1;
            uint arrival = 0;
            for (int i = 0; i < 72; i++)
            {
                world.Step();
                var pose = world.Pose(1);
                Assert.That(pose.Elevation, Is.EqualTo(band == HeightBand.Deep ? 1.25f : 2.5f));
                if (pose.Position.x >= 16 && pose.Position.x < 20) row = (int)(pose.Position.y / 4);
                if (math.all(pose.Position == new float2(30, 6))) { arrival = world.State.Tick; break; }
            }
            TestContext.WriteLine($"Crossing row {row}, arrival Tick {arrival}, final position {world.Pose(1).Position}");
            Assert.That(row, Is.EqualTo(crossing));
            if (crossing == -1)
            {
                Assert.That(arrival, Is.Zero);
                Assert.That(world.Pose(1).Position, Is.EqualTo(new float2(6)));
            }
            else if (crossing == 1) Assert.That(arrival, Is.EqualTo(24));
            else Assert.That(arrival, Is.GreaterThan(24));
        }
    }
}

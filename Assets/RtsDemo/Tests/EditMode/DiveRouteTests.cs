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

        [Test]
        public void DiverCanLeaveAnOffCenterExitWhoseCellCenterIsTooShallow()
        {
            var map = DiveChannel.Create(true);
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, 108),
                CombatTestWorld.Seat(4, 8, 1, troops: 0)
            }, 9, 5, (x, z) => map[new int2(x, z)], unit =>
            {
                StreamingEconomyTests.Quiet(unit);
                if (unit.UnitId != 120) return;
                unit.Combat.MoveSpeed = 30;
                unit.Combat.BuildTime = .01f;
                unit.Combat.MassCost = unit.Combat.EnergyCost = 1;
            });
            var exit = new float2(12.1f, 6);
            world.Manager.SetComponentData(world.Units[1], new UniversalFactoryState { BaseTier = TechTier.T3 });
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = 1, ExitPosition = exit,
                TargetUnitId = 120
            });
            world.StepEconomy(15); // First Atlas decision after production.
            var actor = world.Find(4);
            Assert.That(world.Manager.GetComponentData<UnitPose>(actor).Position, Is.EqualTo(exit));
            Assert.That(world.Catalog.TryGetById(120, out var def));
            Assert.That(UnitPlacement.At(ref world.Map, def, exit).Allowed);
            Assert.That(UnitPlacement.At(ref world.Map, def, new float2(14, 6)).Allowed, Is.False);
            Assert.That(UnitPlacement.Sweep(ref world.Map, def, exit, new float2(10, 6)).Allowed);
            DirectAtlas(world);
            var order = world.Manager.GetComponentData<LandOrder>(actor);
            var report = MapReachability.Check(ref world.Map, def, exit, DiveChannel.Goal);
            world.Step(72);
            var arrival = world.Manager.GetComponentData<UnitPose>(actor).Position;
            Assert.That((report.Reachable, order.GoalCell, (int2)(arrival / 4)),
                Is.EqualTo((true, DiveChannel.Goal, DiveChannel.Goal)), report.Describe("DiveChannel", 0, "exit"));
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

        [TestCase(HeightBand.Shallow, .25f, true)]
        [TestCase(HeightBand.Shallow, .75f, false)]
        [TestCase(HeightBand.Deep, .25f, false)]
        public void StalledAtlasDiverUsesTheOpenDeepPassageForItsFirstDetourLeg(HeightBand band, float below, bool open)
        {
            using var world = Channel(true, unit =>
            {
                unit.Space.Band = unit.UnitId == 120 ? band : HeightBand.Deep;
                if (unit.UnitId == 120) unit.Space.ClearanceBelow = below;
            }, 101, 104, 104, 120);
            world.Place(world.Units[3], 18, 18);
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
            Assert.That(world.Manager.GetComponentData<LandOrder>(actor).GoalCell, Is.EqualTo(new int2(2, open ? 4 : 1)));
            if (!open) return;
            world.Manager.SetComponentData(world.Units[3], new LandOrder());
            world.Manager.SetComponentData(world.Units[2], new LandOrder());
            world.Step(15);
            Assert.That(world.Pose(1).Position, Is.EqualTo(new float2(10, 18)));
            world.Ai.Update();
            world.Manager.SetComponentData(world.Units[3], new LandOrder());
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

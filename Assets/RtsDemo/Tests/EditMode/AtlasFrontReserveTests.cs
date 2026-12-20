using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFrontReserveTests
    {
        static CombatTestWorld Battle(int tanks = 18)
        {
            var force = new ushort[] { 101, 113 }.Concat(Enumerable.Repeat((ushort)111, tanks)).ToArray();
            var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 12, force),
                CombatTestWorld.Funded(1, 4, 3, 101),
                CombatTestWorld.Funded(2, 4, 21, 101),
                CombatTestWorld.Funded(3, 10, 21, 101),
                CombatTestWorld.Funded(4, 23, 12, 101),
                CombatTestWorld.Funded(5, 37, 3, 101),
                CombatTestWorld.Funded(6, 37, 12, 101),
                CombatTestWorld.Funded(7, 37, 21, 101)
            }, 42, 26);
            g.EnableAi(42, 0);
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(g.Manager, g.Match);

            // 侦察车在前方保持目视，两辆坦克已靠近集结地，后方各排之间留出通路。
            void Place(int index, int x, int y) =>
                g.Place(g.Units[index], (x + .5f) * g.Map.CellSize, (y + .5f) * g.Map.CellSize);
            Place(1, 19, 12);
            Place(2, 11, 12);
            Place(3, 11, 11);
            for (int i = 0; i < tanks - 2; i++) Place(i + 4, 6 + i % 2, 5 + i / 2 * 2);
            // 其他席位的核心原地等待，对面的核心暂不开火，以免侦察车在接应前阵亡。
            for (int i = force.Length; i < g.Units.Length; i++)
                Guard(g, i, g.Pose(i).Position);
            g.Manager.SetComponentData(g.Units[force.Length + 3], new WeaponState { NextFireTick = uint.MaxValue });
            g.Ai.Update();
            return g;
        }

        static void Guard(CombatTestWorld g, int index, float2 position)
        {
            g.Place(g.Units[index], position.x, position.y);
            g.Manager.SetComponentData(g.Units[index], new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(position / g.Map.CellSize),
                HasDestination = true, Destination = position
            });
        }

        static T[] Rows<T>(CombatTestWorld g) where T : unmanaged, IBufferElementData =>
            g.Manager.GetBuffer<T>(g.Match, true).AsNativeArray().ToArray();

        static AtlasTacticalDecision[] Decide(CombatTestWorld g)
        {
            g.Step(15);
            g.Ai.Update();
            return Rows<AtlasTacticalDecision>(g);
        }

        static AtlasTacticalDecision[] Departure(CombatTestWorld g, bool reinforcement = false)
        {
            for (int turn = 0; turn < 6; turn++)
            {
                var orders = Decide(g);
                if (orders.Any(x => x.Task == AtlasTacticalTask.Advance &&
                    (!reinforcement || x.Reason == AtlasTacticalReason.ReinforceFront))) return orders;
            }
            Assert.Fail(reinforcement ? "后方仍有余力，但没有派出接应成员。" : "未能观察到原前锋出发。");
            return null;
        }

        [Test]
        public void WaitingTanksJoinTheMovingFrontAndLeaveGuardsBehind()
        {
            using var g = Battle();
            var launch = Departure(g);
            var front = launch.Where(x => x.Task == AtlasTacticalTask.Advance).ToArray();
            var rear = launch.Where(x => x.Task == AtlasTacticalTask.Hold).Select(x => x.Actor).ToArray();
            Assert.That(front.Length, Is.GreaterThanOrEqualTo(2));
            Assert.That(front.Any(x => x.Reason == AtlasTacticalReason.ReinforceFront), Is.False);

            var orders = Departure(g, true);
            var attached = orders.Where(x => x.Reason == AtlasTacticalReason.ReinforceFront).ToArray();
            Assert.That(attached.Length, Is.InRange(2, rear.Length - 4));
            var options = Rows<AtlasTacticalOption>(g);
            var lead = orders.Where(x => front.Any(f => f.Actor == x.Actor)).ToArray();
            Assert.That(lead.Length, Is.EqualTo(front.Length));
            Assert.That(lead.All(x => x.Task == AtlasTacticalTask.Advance), Is.True);
            foreach (var order in attached)
            {
                Assert.That(rear, Does.Contain(order.Actor));
                Assert.That(order.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
                Assert.That(options, Does.Contain(order.Choice));
                Assert.That(order.Written && order.Command.HasGoal, Is.True);
                Assert.That(lead.Any(x => math.all(order.Command.GoalCell ==
                    (int2)math.floor(x.Position / g.Map.CellSize))), Is.False);
            }
            for (int turn = 0; turn < 6; turn++, orders = Decide(g))
            {
                Assert.That(orders.Select(x => x.Actor), Is.Unique);
                var advance = orders.Where(x => x.Task == AtlasTacticalTask.Advance).ToArray();
                var reinforcements = advance.Where(x => x.Reason == AtlasTacticalReason.ReinforceFront).ToArray();
                Assert.That(orders.Count(x => x.Task == AtlasTacticalTask.Hold), Is.GreaterThanOrEqualTo(4));
                Assert.That(advance.All(x => x.Choice.Wave == front[0].Choice.Wave), Is.True);
                Assert.That(reinforcements.Select(x => x.Actor), Is.EquivalentTo(attached.Select(x => x.Actor)));
                if (reinforcements.Count(x =>
                {
                    var start = attached.Single(a => a.Actor == x.Actor);
                    var target = start.Choice.Observation.Position;
                    return math.distance(start.Position, target) - math.distance(x.Position, target) >= g.Map.CellSize;
                }) >= 2) return;
            }
            Assert.Fail("未观察到后方至少两辆待命坦克加入同一轮推进并向目标实际前进一格。");
        }

        [Test]
        public void RadarAloneReleasesReinforcementsWhileTheOriginalFrontRegroups()
        {
            using var g = Battle();
            var orders = Departure(g, true);
            var advancing = orders.Where(x => x.Task == AtlasTacticalTask.Advance).ToArray();
            // 目标退到侦察车的光学视野之外，仍在雷达范围内。
            Guard(g, g.Units.Length - 4, g.Pose(1).Position + new float2(23, 0));
            var recalled = Decide(g);
            Assert.That(Rows<AtlasTacticalObservation>(g).Any(x => !x.History && x.Mask == IntelMask.Radar), Is.True);
            Assert.That(recalled.Any(x => x.Task == AtlasTacticalTask.Advance), Is.False);
            foreach (var order in advancing)
            {
                var next = recalled.Single(x => x.Actor == order.Actor);
                if (order.Reason == AtlasTacticalReason.ReinforceFront)
                {
                    Assert.That(next.Task, Is.EqualTo(AtlasTacticalTask.Hold));
                    Assert.That(next.Choice.Wave, Is.Zero);
                    Assert.That(next.Choice.Observation.Mask, Is.EqualTo(IntelMask.None));
                }
                else
                {
                    Assert.That(next.Task, Is.EqualTo(AtlasTacticalTask.Regroup));
                    Assert.That(next.Reason, Is.EqualTo(AtlasTacticalReason.LostContact));
                }
            }
        }

        [Test]
        public void AFrontWithOnlyItsHomeGuardLeftGetsNoReinforcements()
        {
            using var g = Battle(6);
            var launch = Departure(g);
            var guards = launch.Where(x => x.Task == AtlasTacticalTask.Hold).Select(x => x.Actor).ToArray();
            Assert.That(guards.Length, Is.EqualTo(4));
            for (int turn = 0; turn < 4; turn++)
            {
                var orders = Decide(g);
                Assert.That(orders.Any(x => x.Task == AtlasTacticalTask.Advance), Is.True);
                Assert.That(orders.Any(x => x.Reason == AtlasTacticalReason.ReinforceFront), Is.False);
                Assert.That(orders.Where(x => x.Task == AtlasTacticalTask.Hold).Select(x => x.Actor),
                    Is.EquivalentTo(guards));
            }
        }
    }
}

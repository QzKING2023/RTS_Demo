using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSurvivorSearchTests
    {
        const int Channel = 32;
        const int Ally = 5, FirstMother = 6, SecondMother = 7, Enemy = 8, Survivor = 10;

        static CombatTestWorld Battle()
        {
            // 第一席有侦察车，第二席从未拥有侦察车。水道另一边的敌方阵地无法从陆地抵达。
            var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 4, 101, 113),
                CombatTestWorld.Funded(1, 3, 12, 101, 111),
                CombatTestWorld.Funded(2, 3, 20, 101),
                CombatTestWorld.Funded(3, 3, 28, 101),
                CombatTestWorld.Seat(4, 43, 4, 301, cores: 2, troops: 0),
                CombatTestWorld.Funded(5, 43, 12, 101),
                CombatTestWorld.Funded(6, 43, 20, 101),
                CombatTestWorld.Funded(7, 43, 28, 101)
            }, 48, 32, (x, _) => new MapCell(x == Channel ? ElevationTier.Seabed : ElevationTier.Plains));
            g.EnableAi(42, 0, 1, 2, 3);
            // 保留目视和武器射程判定，避免刚进入视野的目标在下一轮决策前被击毁。
            foreach (var unit in g.Units)
                g.Manager.SetComponentData(unit, new WeaponState { NextFireTick = uint.MaxValue });
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(g.Manager, g.Match);
            g.Place(g.Units[1], 34, 18);
            g.Place(g.Units[3], 34, 50);
            return g;
        }

        static T[] Rows<T>(CombatTestWorld g) where T : unmanaged, IBufferElementData =>
            g.Manager.GetBuffer<T>(g.Match, true).AsNativeArray().ToArray();

        static AtlasTacticalDecision[] Decide(CombatTestWorld g)
        {
            g.Step(15);
            g.Ai.Update();
            return Rows<AtlasTacticalDecision>(g);
        }

        [Test]
        public void BothAlliesSwitchToSeparateSearchAreasAfterTheFirstEnemySeatFalls()
        {
            using var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 22, 101, 113),
                CombatTestWorld.Funded(1, 3, 5, 101, 113),
                CombatTestWorld.Funded(4, 42, 22, 101),
                CombatTestWorld.Funded(5, 42, 5, 101)
            }, 48, 28);
            g.EnableAi(42, 0, 1);
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(g.Manager, g.Match);
            var opening = Decide(g);
            Assert.That(opening.Select(row => row.Seat), Is.EquivalentTo(new byte[] { 0, 1 }));
            Assert.That(opening.All(row => row.Reason == AtlasTacticalReason.Search), Is.True);

            g.Kill(4);
            var orders = Decide(g);
            Assert.That(g.State.Finished, Is.False);
            Assert.That(orders.Select(row => row.Seat), Is.EquivalentTo(new byte[] { 0, 1 }));
            Assert.That(orders.All(row => row.Reason == AtlasTacticalReason.SearchSurvivors &&
                row.Command.HasGoal && !row.Command.FocusVisibleCore), Is.True);
            Assert.That(orders.Select(row => row.Command.GoalCell.y / (g.Map.Size.y / 2)), Is.Unique);
        }

        [Test]
        public void OnlyAnOpposingEliminationStartsSearchAndSettlementEndsIt()
        {
            using var g = Battle();
            g.Kill(FirstMother);
            Assert.That(Decide(g).Any(row => row.Reason == AtlasTacticalReason.Search), Is.True);
            var opponent = Rows<SeatState>(g).Single(s => s.SeatIndex == 4);
            Assert.That((opponent.LiveCores, opponent.EliminationTick), Is.EqualTo((1, 0u)));
            Assert.That(Rows<AtlasTacticalOption>(g).Any(o => o.Reason == AtlasTacticalReason.SearchSurvivors), Is.False);

            g.Kill(Ally);
            Decide(g);
            Assert.That(Rows<SeatState>(g).Single(s => s.SeatIndex == 3).EliminationTick, Is.Positive);
            Assert.That(Rows<AtlasTacticalOption>(g).Any(o => o.Reason == AtlasTacticalReason.SearchSurvivors), Is.False);

            g.Kill(SecondMother);
            Assert.That(Decide(g).Any(row => row.Reason == AtlasTacticalReason.SearchSurvivors), Is.True);
            Assert.That(g.State.Finished, Is.False);
            for (int i = Enemy; i <= Survivor; i++) g.Kill(i);
            g.Step();
            Assert.That(g.State.Finished, Is.True);
            g.Ai.Update();
            Assert.That(Rows<AtlasTacticalOption>(g), Is.Empty);
            Assert.That(Rows<AtlasTacticalDecision>(g), Is.Empty);
        }

        [Test]
        public void HiddenSurvivorCannotChangeChoicesOrOrdersUntilSightOrHomeDefence()
        {
            using var original = Battle();
            using var shifted = Battle();
            shifted.Place(shifted.Units[Survivor], 150, 58);
            foreach (var g in new[] { original, shifted })
            {
                g.Kill(Enemy);
                Assert.That(Decide(g).Any(row => row.Reason == AtlasTacticalReason.SearchSurvivors), Is.True);
                Assert.That(Rows<AtlasTacticalObservation>(g), Is.Empty);
            }
            CollectionAssert.AreEqual(Rows<AtlasTacticalOption>(original), Rows<AtlasTacticalOption>(shifted));
            CollectionAssert.AreEqual(Rows<AtlasTacticalDecision>(original), Rows<AtlasTacticalDecision>(shifted));

            // 同一座核心进入侦察车视野或威胁第二席基地，搜索分别让位给目视查探和回防。
            var scout = original.Pose(1).Position;
            original.Place(original.Units[Survivor], scout.x + 12, scout.y);
            var contact = Decide(original).Single(row => row.Seat == 0);
            Assert.That(contact.Reason, Is.EqualTo(AtlasTacticalReason.OpticalContact));
            Assert.That(contact.Choice.Observation.Mask & IntelMask.Optical, Is.EqualTo(IntelMask.Optical));
            var home = shifted.Pose(2).Position;
            shifted.Place(shifted.Units[Survivor], home.x + 8, home.y);
            var guard = Decide(shifted).Single(row => row.Seat == 1);
            Assert.That(guard.Reason, Is.EqualTo(AtlasTacticalReason.HomeThreat));
            Assert.That(guard.Task, Is.EqualTo(AtlasTacticalTask.Defend));
        }

        [Test]
        public void ScoutAndReserveMoveToSeparateReachableAreasAndContinueAfterSight()
        {
            using var g = Battle();
            // 对调出发位置，检查分工并非恰好由两车原来的位置决定。
            g.Place(g.Units[1], 34, 50);
            g.Place(g.Units[3], 34, 18);
            g.Kill(Enemy);
            var first = Decide(g);
            Assert.That(first.Select(row => row.Seat), Is.EquivalentTo(new byte[] { 0, 1 }));
            Assert.That(first.Single(row => row.Seat == 0).Goal.y, Is.LessThan(first.Single(row => row.Seat == 1).Goal.y));
            foreach (var row in first)
            {
                Assert.That(row.Reason, Is.EqualTo(AtlasTacticalReason.SearchSurvivors));
                Assert.That(row.Choice.Observation.Mask, Is.EqualTo(IntelMask.None));
                Assert.That(row.Goal.x, Is.LessThan(Channel));
                Assert.That(row.Written && row.Command.HasGoal, Is.True);
                Assert.That(row.Command.GoalCell, Is.EqualTo(row.Goal));
                Assert.That(row.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(g.Find(row.Actor))));
            }
            g.Step(15);
            foreach (var row in first)
            {
                var goal = ((float2)row.Goal + .5f) * g.Map.CellSize;
                var actor = g.Find(row.Actor);
                var now = g.Manager.GetComponentData<UnitPose>(actor).Position;
                Assert.That(math.distance(now, goal), Is.LessThan(math.distance(row.Position, goal)));
                // 分别模拟队友先到和本车到达，下一轮应离开已经看清的地方。
                g.Place(row.Seat == 0 ? g.Units[4] : actor, goal.x, goal.y);
            }
            g.Ai.Update();
            var next = Rows<AtlasTacticalDecision>(g);
            foreach (var old in first)
            {
                var order = next.Single(row => row.Actor == old.Actor);
                Assert.That(order.Reason, Is.EqualTo(AtlasTacticalReason.SearchSurvivors));
                Assert.That(order.Written, Is.True);
                Assert.That(order.Command.GoalCell, Is.Not.EqualTo(old.Goal));
            }

            // 固定两车的位置，让第二席连续两次未能离开原地。第三次选点不能又回到第一处。
            var reserve = next.Single(row => row.Seat == 1);
            var goals = new int2[3];
            goals[0] = reserve.Goal;
            for (int i = 1; i < goals.Length; i++)
            {
                for (int ticks = 0; ticks < 3 * MatchState.TickRate; ticks += 15)
                {
                    g.Manager.SetComponentData(g.Units[1], default(LandOrder));
                    g.Manager.SetComponentData(g.Units[3], default(LandOrder));
                    reserve = Decide(g).Single(row => row.Seat == 1);
                }
                Assert.That(reserve.Reason, Is.EqualTo(AtlasTacticalReason.SearchSurvivors));
                goals[i] = reserve.Goal;
            }
            Assert.That(goals, Is.Unique);
        }
    }
}

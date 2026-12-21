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
        public void WithoutAScoutTwoTanksSearchTheirSectorAndLeaveFourInReserve()
        {
            const int water = 12;
            using var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 22, 101, 111, 111, 111, 111, 111, 111),
                CombatTestWorld.Funded(1, 3, 5, 101),
                CombatTestWorld.Funded(4, 42, 22, 101),
                CombatTestWorld.Funded(5, 42, 5, 101)
            }, 48, 28, (x, y) => new MapCell(x == water || math.max(x, y) == 2
                ? ElevationTier.Seabed : ElevationTier.Plains));
            g.EnableAi(42, 0, 1);
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(g.Manager, g.Match);
            // 第一辆车在已经看完的小岛上。隔岸的车离目标更近，只有同岸的两辆车能结伴前往。
            g.Place(g.Units[1], 6, 6);
            for (int i = 2; i <= 5; i++) g.Place(g.Units[i], 42 + (i - 2) * 12, 90);
            g.Place(g.Units[6], 22, 90);
            var opening = Decide(g);
            Assert.That(opening.Count(row => row.Task == AtlasTacticalTask.Hold), Is.EqualTo(6));
            g.Kill(8);
            var orders = Decide(g);
            var party = orders.Where(row => row.Reason == AtlasTacticalReason.SearchSurvivors).ToArray();
            Assert.That(party, Has.Length.EqualTo(2));
            CollectionAssert.AreEquivalent(new[] { g.Units[2], g.Units[6] }, party.Select(row => g.Find(row.Actor)));
            Assert.That(orders.Count(row => row.Task == AtlasTacticalTask.Hold), Is.EqualTo(4));
            var goal = party[0].Goal;
            Assert.That(goal.x, Is.LessThan(water));
            Assert.That(goal.y, Is.LessThan(g.Map.Size.y / 2));
            foreach (var row in party)
            {
                Assert.That(row.Task, Is.EqualTo(AtlasTacticalTask.Patrol));
                Assert.That(row.Written && row.Command.HasGoal && !row.Command.FocusVisibleCore, Is.True);
                Assert.That(row.Command.GoalCell, Is.EqualTo(goal));
                Assert.That(g.Manager.GetComponentData<LandOrder>(g.Find(row.Actor)), Is.EqualTo(row.Command));
            }
            g.Step(15);
            var destination = ((float2)goal + .5f) * g.Map.CellSize;
            foreach (var row in party)
            {
                var now = g.Manager.GetComponentData<UnitPose>(g.Find(row.Actor)).Position;
                Assert.That(math.distance(now, destination), Is.LessThan(math.distance(row.Position, destination)));
            }
        }

        [Test]
        public void DistantAlliedContactKeepsTheSearchPartyAndTheOnlyMineGuardOnDuty()
        {
            var mine = new int2(6, 22);
            using var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 22, 101, 107, 111, 111, 111, 111, 111, 111, 111),
                CombatTestWorld.Funded(1, 3, 5, 101, 113),
                CombatTestWorld.Funded(4, 42, 22, 101),
                CombatTestWorld.Funded(5, 42, 5, 101, 111)
            }, 48, 28, deposits: new[] { mine });
            g.EnableAi(42, 0, 1);
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(g.Manager, g.Match);
            foreach (var unit in g.Units)
                g.Manager.SetComponentData(unit, new WeaponState { NextFireTick = uint.MaxValue });
            g.Place(g.Units[1], 26, 90);
            for (int i = 2; i <= 8; i++) g.Place(g.Units[i], 30 + (i - 2) * 12, 90);
            g.Place(g.Units[10], 122, 10);
            g.Kill(11);
            g.StepEconomy(15);
            g.Ai.Update();
            Assert.That(g.Economy[0].MassGeneration, Is.Positive);
            var first = Rows<AtlasTacticalDecision>(g).Where(row => row.Seat == 0).ToArray();
            var guard = first.Single(row => row.Reason == AtlasTacticalReason.WatchMine);
            Assert.That(guard.Choice.Mine, Is.EqualTo(mine));
            var party = first.Where(row => row.Reason == AtlasTacticalReason.SearchSurvivors).ToArray();
            Assert.That(party, Has.Length.EqualTo(2));

            // 队友在另一侧发现一辆坦克。本席的查探地点还没看清，也没有本土威胁。
            g.Place(g.Units[13], 130, 10);
            var next = Decide(g).Where(row => row.Seat == 0).ToArray();
            var sight = Rows<AtlasTacticalObservation>(g).Single(row => row.Seat == 0 && !row.History);
            Assert.That(sight.Mask.HasFlag(IntelMask.Optical), Is.True);
            Assert.That(sight.UnitId, Is.EqualTo(111));
            Assert.That(next.Single(row => row.Actor == guard.Actor).Reason, Is.EqualTo(AtlasTacticalReason.WatchMine));
            foreach (var prior in party)
            {
                var order = next.Single(row => row.Actor == prior.Actor);
                Assert.That(order.Reason, Is.EqualTo(AtlasTacticalReason.SearchSurvivors));
                Assert.That(order.Command, Is.EqualTo(prior.Command));
                Assert.That(order.Written, Is.False);
            }

            // 同一辆敌车改为逼近本席核心，避开矿区，单独检查回防。
            g.Place(g.Units[13], 6, 90);
            var home = Decide(g).Where(row => row.Seat == 0).ToArray();
            Assert.That(home.Any(row => row.Task == AtlasTacticalTask.Defend &&
                row.Reason == AtlasTacticalReason.HomeThreat), Is.True);
            Assert.That(home.Any(row => row.Task == AtlasTacticalTask.Patrol), Is.False);
        }

        [Test]
        public void GroundPatrolFollowsTheScoutDespiteDistantSightAndAHiddenCoreMove()
        {
            static CombatTestWorld Column()
            {
                var column = new ushort[] { 101, 113 }.Concat(Enumerable.Repeat((ushort)111, 12)).ToArray();
                var g = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 3, 28, column),
                    CombatTestWorld.Funded(1, 3, 20, 101, 106),
                    CombatTestWorld.Funded(2, 3, 12, 101),
                    CombatTestWorld.Funded(3, 3, 4, 101),
                    CombatTestWorld.Funded(4, 42, 28, 101),
                    CombatTestWorld.Funded(5, 42, 20, 101),
                    CombatTestWorld.Funded(6, 42, 12, 101),
                    CombatTestWorld.Funded(7, 42, 4, 101, 111)
                }, 48, 32, (x, _) => new MapCell(x == Channel ? ElevationTier.Seabed : ElevationTier.Plains));
                g.EnableAi(42, 0, 1, 2, 3);
                g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
                AtlasTacticalTrace.Attach(g.Manager, g.Match);
                foreach (var unit in g.Units)
                    g.Manager.SetComponentData(unit, new WeaponState { NextFireTick = uint.MaxValue });
                // 第一席的侦察车还在家门口，第二席的工程兵在远处发现敌车。
                g.Place(g.Units[1], 26, 114);
                g.Place(g.Units[15], 102, 10);
                g.Place(g.Units[^1], 110, 10);
                g.Kill(18);
                return g;
            }

            using var original = Column();
            using var shifted = Column();
            shifted.Place(shifted.Units[^2], 154, 58);
            foreach (var g in new[] { original, shifted })
            {
                var orders = Decide(g).Where(row => row.Seat == 0).ToArray();
                var sight = Rows<AtlasTacticalObservation>(g).Single(row => row.Seat == 0);
                Assert.That(sight.Mask.HasFlag(IntelMask.Optical) && sight.UnitId == 111, Is.True);
                var scout = orders.Single(row => row.Task == AtlasTacticalTask.Scout);
                Assert.That(scout.Reason, Is.EqualTo(AtlasTacticalReason.SearchSurvivors));
                Assert.That(scout.Command.GoalCell.y, Is.LessThan(g.Map.Size.y / 4));
                var patrol = orders.Where(row => row.Task == AtlasTacticalTask.Patrol).ToArray();
                Assert.That(patrol.Length, Is.GreaterThanOrEqualTo(2));
                foreach (var row in patrol)
                {
                    Assert.That(row.Reason, Is.EqualTo(AtlasTacticalReason.SearchSurvivors));
                    Assert.That(row.Command.HasGoal && !row.Command.FocusVisibleCore, Is.True);
                    Assert.That(row.Command.GoalCell, Is.EqualTo(scout.Command.GoalCell));
                    Assert.That(row.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(g.Find(row.Actor))));
                }
            }
            CollectionAssert.AreEqual(Rows<AtlasTacticalOption>(original), Rows<AtlasTacticalOption>(shifted));
            CollectionAssert.AreEqual(Rows<AtlasTacticalDecision>(original), Rows<AtlasTacticalDecision>(shifted));

            // 守军已经迎敌时，留在家门口的侦察车也不再向远处出发。
            original.Place(original.Units[^1], 18, 108);
            var home = Decide(original).Where(row => row.Seat == 0).ToArray();
            Assert.That(home.Any(row => row.Reason == AtlasTacticalReason.HomeThreat), Is.True);
            Assert.That(home.Any(row => row.Reason == AtlasTacticalReason.SearchSurvivors), Is.False);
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

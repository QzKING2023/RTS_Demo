using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSearchDutyTests
    {
        static readonly int2 Mine = new(32, 12);

        static CombatTestWorld Survey(int tanks, bool knownMine = false, bool alliedRequest = false)
        {
            var roster = new ushort[] { 101, 113 }.Concat(Enumerable.Repeat((ushort)111, tanks)).ToArray();
            var seat = CombatTestWorld.Funded(0, 3, 12, roster);
            seat.StartingMass = 0;
            var game = new CombatTestWorld(new[]
            {
                seat, CombatTestWorld.Funded(1, 3, 30, 101, 113),
                CombatTestWorld.Funded(4, 74, 30, 101, 109, 102), CombatTestWorld.Funded(5, 74, 4, 101)
            }, 80, 36, deposits: new[] { Mine });
            if (alliedRequest) game.EnableAi(42, 0, 1);
            else game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            if (knownMine) Observe(game, Mine);
            game.StepAiFull();
            return game;
        }

        static void Observe(CombatTestWorld game, int2 cell)
        {
            var scout = game.Units[^5];
            var position = ((float2)cell + .5f) * game.Map.CellSize;
            game.Place(scout, position.x, position.y);
            game.Manager.SetComponentData(scout, new LandOrder
                { HasGoal = true, GoalCell = cell, HasDestination = true, Destination = position });
        }

        static AtlasTacticalDecision[] Orders(CombatTestWorld game) =>
            game.Manager.GetBuffer<AtlasTacticalDecision>(game.Match, true).AsNativeArray().ToArray();

        static bool Searching(AtlasTacticalDecision d) =>
            d.Task == AtlasTacticalTask.Patrol && d.Reason == AtlasTacticalReason.Search;

        static bool Watching(AtlasTacticalDecision d) => d.Task == AtlasTacticalTask.Patrol &&
            d.Reason == AtlasTacticalReason.WatchMine && d.Choice.HasMine && math.all(d.Choice.Mine == Mine);

        static bool Idle(AtlasTacticalDecision d) =>
            d.Task == AtlasTacticalTask.Hold && d.Reason == AtlasTacticalReason.NoContact;

        [TestCase(108, false)]
        [TestCase(108, true)]
        [TestCase(8, false)]
        public void ANewMineCanUseIdleReplacementsWhileTheOriginalSearchStillNeedsItsPair(int tanks, bool explored)
        {
            using var game = Survey(tanks);
            var first = Orders(game);
            var patrol = first.Where(Searching).ToArray();
            var spare = first.Where(Idle).ToArray();
            Assert.That(patrol, Has.Length.EqualTo(4));
            Assert.That(first.Any(Watching), Is.False);
            Assert.That(spare, Has.Length.EqualTo(tanks - 4));
            while (game.State.Tick < 14) game.StepAiFull();
            // 前两辆查探车率先发现矿点，两辆待命车只落后一个地格。两对车都能到达矿旁。
            for (int i = 0; i < 2; i++)
            {
                game.Place(game.Find(patrol[i].Actor), 122, 50 + 4 * i);
                game.Place(game.Find(spare[i].Actor), 118, 50 + 4 * i);
            }
            if (explored) Observe(game, patrol[0].Goal);
            game.StepAiFull();
            game.StepAiFull();
            var current = Orders(game);
            var posted = current.Where(Watching).ToArray();
            var searching = current.Where(Searching).ToArray();
            var left = current.Count(Idle);
            Assert.That(posted, Has.Length.EqualTo(2));
            Assert.That(posted[0].Goal, Is.Not.EqualTo(posted[1].Goal));
            Assert.That(left, Is.GreaterThanOrEqualTo(4));
            Assert.That(searching.All(d => math.all(d.Goal == patrol[0].Goal)), Is.EqualTo(!explored));
            TestContext.WriteLine($"第 {game.State.Tick} 刻仍有 {left} 人待命，原查探成员为 " +
                $"{string.Join("、", patrol.Select(d => d.Actor))}，改派后查探成员为 " +
                $"{string.Join("、", searching.Select(d => d.Actor))}，巡矿成员为 " +
                $"{string.Join("、", posted.Select(d => d.Actor))}。");
            if (tanks == 8)
            {
                Assert.That(searching, Has.Length.EqualTo(2));
                return;
            }
            Assert.That(left, Is.GreaterThanOrEqualTo(100));
            if (explored)
            {
                Assert.That(posted.Select(d => d.Actor), Is.EquivalentTo(patrol.Take(2).Select(d => d.Actor)));
                return;
            }
            Assert.That(searching.Select(d => d.Actor), Is.EquivalentTo(patrol.Select(d => d.Actor)));
            Assert.That(posted.Select(d => d.Actor), Is.EquivalentTo(spare.Take(2).Select(d => d.Actor)));
            while (game.State.Tick < 61) game.StepAiFull();
            foreach (var member in patrol.Take(2))
            {
                var moved = Orders(game).Single(d => d.Actor == member.Actor);
                Assert.That(Searching(moved), Is.True);
                Assert.That(moved.Position.x - 122, Is.GreaterThan(game.Map.CellSize));
            }
        }

        [Test]
        public void ReturningMineWatchDoesNotDisplaceAnOngoingSearch()
        {
            using var game = Survey(108, true);
            var old = Orders(game);
            var patrol = old.Where(Searching).ToArray();
            var posted = old.Where(Watching).ToArray();
            Assert.That(posted, Has.Length.EqualTo(2));
            Assert.That(patrol, Has.Length.EqualTo(4));
            while (game.State.Tick < 14) game.StepAiFull();
            for (int i = 0; i < 2; i++) game.Place(game.Find(posted[i].Actor), 122, 50 + 4 * i);
            // 矿旁出现匿名回波，取消例行巡矿。原查探队的目标仍未探明。
            game.Place(game.Units[^3], 149, 50);
            game.StepAiFull();
            game.StepAiFull();
            var current = Orders(game);
            Assert.That(current.Any(Watching), Is.False);
            Assert.That(current.Count(Idle), Is.GreaterThanOrEqualTo(100));
            var searching = current.Where(Searching).ToArray();
            Assert.That(searching.All(d => math.all(d.Goal == patrol[0].Goal)), Is.True);
            Assert.That(searching.Select(d => d.Actor), Is.EquivalentTo(patrol.Select(d => d.Actor)));
        }

        [Test]
        public void ASearchingMemberCanStillDefendHomeOrAnswerAnAlly([Values] bool alliedRequest)
        {
            using var game = Survey(8, alliedRequest: alliedRequest);
            var member = Orders(game).First(d => d.Seat == 0 && Searching(d));
            while (game.State.Tick < 14) game.StepAiFull();
            if (alliedRequest)
            {
                game.Place(game.Find(member.Actor), 14, 106);
                game.Place(game.Units[^2], 22, 122);
            }
            else
            {
                game.Place(game.Find(member.Actor), 26, 50);
                game.Place(game.Units[^2], 30, 50);
            }
            game.StepAiFull();
            game.StepAiFull();
            var recalled = Orders(game).Single(d => d.Actor == member.Actor);
            if (alliedRequest)
            {
                Assert.That(recalled.Task, Is.EqualTo(AtlasTacticalTask.Support));
                Assert.That(game.Manager.GetBuffer<AtlasSupportEvent>(game.Match, true).AsNativeArray().ToArray()
                    .Any(e => e.Requester == 1 && e.Actor == member.Actor && e.Phase == AtlasSupportPhase.Accepted &&
                        e.RequestId == recalled.Choice.Wave), Is.True);
                return;
            }
            Assert.That(recalled.Task, Is.EqualTo(AtlasTacticalTask.Defend));
            Assert.That(recalled.Reason, Is.EqualTo(AtlasTacticalReason.HomeThreat));
        }
    }
}

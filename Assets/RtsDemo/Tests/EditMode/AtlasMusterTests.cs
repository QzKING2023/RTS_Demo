using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasMusterTests
    {
        static T[] Trace<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        // 侦察车从母厂附近出发，曾经抵达远方，随后在另一方向保持目视。
        // 只布置侦察和遭遇地点，集结阵地、出发成员和实际行进由普通仿真决定。
        static CombatTestWorld Column(int tanks = 16, bool twoFronts = false, int2? mine = null)
        {
            var deposit = mine ?? new int2(2, 12);
            var roster = new ushort[] { 101, 107, 108, 113 }.Concat(Enumerable.Repeat((ushort)111, tanks)).ToArray();
            var seat = CombatTestWorld.Funded(0, 3, 12, roster);
            seat.StartingMass = 0;
            var game = new CombatTestWorld(new[]
            {
                seat, twoFronts ? CombatTestWorld.Funded(1, 3, 30, 101, 113) : CombatTestWorld.Funded(1, 3, 30, 101),
                twoFronts ? CombatTestWorld.Funded(4, 74, 30, 101, 109, 102) : CombatTestWorld.Funded(4, 74, 30, 101),
                CombatTestWorld.Funded(5, 74, 4, 101, 109)
            }, 80, 36, deposits: new[] { deposit });
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            var site = ((float2)deposit + .5f) * game.Map.CellSize;
            game.Place(game.Units[1], site.x, site.y);
            game.Place(game.Units[2], 14, 58);
            game.Place(game.Units[3], 18, 58);
            // 目标在侦察车的目视范围内，留在它的射程外，须由出击成员接战。
            game.Place(game.Units[^1], 146, 119);
            for (int tick = 0; tick < 31; tick++) game.StepAiFull();
            game.Place(game.Units[3], 226, 50);
            for (int tick = 0; tick < 15; tick++) game.StepAiFull();
            game.Place(game.Units[3], 146, 102);
            return game;
        }

        public enum FrontlineSight { Continuous, FirstSight, Interrupted, OneInRange }

        static AtlasTacticalDecision[] InterceptColumn(CombatTestWorld game)
        {
            uint review = game.State.Tick + 30 * MatchState.TickRate;
            int lost = 0;
            AtlasTacticalDecision[] marching = null;
            while (game.State.Tick + 1 < review)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length == 0) continue;
                marching = orders.Where(o => o.Task == AtlasTacticalTask.Assemble).ToArray();
                if (lost == 6 || game.State.Tick < 241 + lost * 60) continue;
                var member = marching.OrderByDescending(o => o.Position.x).First();
                Assert.That(member.Position.x, Is.LessThan(200));
                game.Manager.SetComponentData(game.Find(member.Actor), new Health());
                lost++;
            }
            Assert.That(lost, Is.EqualTo(6));
            Assert.That(marching, Has.Length.GreaterThanOrEqualTo(2));
            Assert.That(marching.All(o => o.Goal.x * game.Map.CellSize > 200), Is.True);
            return marching;
        }

        [Test]
        public void AnIntactPairKeepsItsOriginalObjective([Values] FrontlineSight sight) =>
            CheckFacilityChoice(sight, false);

        [Test]
        public void AnAssembledPairEngagesASustainedFacilityInReachBeforeChangingFronts(
            [Values] FrontlineSight sight) => CheckFacilityChoice(sight, true);

        static void CheckFacilityChoice(FrontlineSight sight, bool intercepted)
        {
            using var game = Column(twoFronts: true);
            if (intercepted)
            {
                // 较长的行军途中，两名尚未介入这次观察的成员先原地待命。
                foreach (var unit in new[] { game.Units[^6], game.Units[^3] })
                {
                    var here = game.Manager.GetComponentData<UnitPose>(unit).Position;
                    game.Manager.SetComponentData(unit, new LandOrder
                    {
                        HasGoal = true, GoalCell = (int2)math.floor(here / game.Map.CellSize),
                        HasDestination = true, Destination = here
                    });
                }
                // 幸存者靠拢时还没到原定阵地。核对本轮是否撤销旧集结并改选阵地。
                var marching = InterceptColumn(game);
                for (int i = 0; i < marching.Length; i++)
                    game.Place(game.Find(marching[i].Actor), 190, 102 - i * 4);
                game.StepAiFull();
            }
            else while (game.State.Tick < 61) game.StepAiFull();
            uint start = game.State.Tick;
            float cell = game.Map.CellSize;
            var posts = Trace<AtlasTacticalDecision>(game).Where(d => d.Task == AtlasTacticalTask.Assemble).ToArray();
            var first = posts.First();
            if (intercepted)
            {
                Assert.That(first.Goal.x * cell, Is.LessThan(200));
                // 转移尚在赶路的成员，只有队友能观察新阵地的发电厂。
                for (int i = 0; i < posts.Length; i++) game.Place(game.Find(posts[i].Actor), 82, 42 + 4 * i);
            }
            var second = posts.First(d => d.Goal.x == first.Goal.x && math.abs(d.Goal.y - first.Goal.y) == 1);
            var pair = new[] { first, second };
            float2 Center(int2 post) => ((float2)post + .5f) * cell;
            var local = Center(first.Goal) + new float2(sight == FrontlineSight.OneInRange ? 16 : 8, 0);
            var distant = game.Pose(game.Units.Length - 1).Position;
            var observer = game.Units[^6];
            var generator = game.Units[^4];
            game.Place(generator, local.x, local.y);
            void Observe(float2 point)
            {
                game.Place(observer, point.x, point.y);
                game.Manager.SetComponentData(observer, new LandOrder
                {
                    HasGoal = true, GoalCell = (int2)math.floor(point / cell), HasDestination = true, Destination = point
                });
            }
            // 队友只负责观察前线的发电厂，另一处仍由本席侦察车监视。两车尚在赶路。
            if (sight != FrontlineSight.FirstSight) Observe(local + new float2(17, 0));
            while (game.State.Tick < start + 15) game.StepAiFull();
            Assert.That(Trace<AtlasTacticalObservation>(game).Any(o => o.UnitId == 109 &&
                math.all(o.Position == local)), Is.EqualTo(sight != FrontlineSight.FirstSight),
                $"侦察车在 {game.Manager.GetComponentData<UnitPose>(observer).Position}，" +
                $"发电厂在 {local}，观测为 {game.Manager.GetComponentData<TeamIntel>(generator).Team0.Mask}。");
            Assert.That(Trace<AtlasTacticalDecision>(game).Any(d => d.Task == AtlasTacticalTask.Advance), Is.False);
            if (sight == FrontlineSight.Interrupted)
            {
                Observe(new float2(18, 122));
                game.StepAiFull();
                game.StepAiFull();
                Assert.That(game.Manager.GetComponentData<TeamIntel>(generator).Team0.Mask, Is.EqualTo(IntelMask.None));
            }
            Observe(local + new float2(17, 0));
            while (game.State.Tick < start + 28) game.StepAiFull();
            foreach (var member in pair)
            {
                var point = Center(member.Goal);
                game.Place(game.Find(member.Actor), point.x, point.y);
            }
            game.StepAiFull();
            game.StepAiFull();
            var orders = Trace<AtlasTacticalDecision>(game).Where(d => d.Task == AtlasTacticalTask.Advance).ToArray();
            Assert.That(orders.Select(d => d.Actor), Is.EquivalentTo(pair.Select(d => d.Actor)));
            bool engage = intercepted && sight == FrontlineSight.Continuous;
            foreach (var member in orders)
            {
                var options = Trace<AtlasTacticalOption>(game).Where(o => o.Actor == member.Actor && o.Eligible &&
                    o.Task == AtlasTacticalTask.Advance).ToArray();
                Assert.That(options.Select(o => o.Observation.Position), Is.EquivalentTo(new[] { distant, local }));
                TestContext.WriteLine($"第 {member.Tick} 刻，成员 {member.Actor} 在 {member.Position}，" +
                    $"眼前的发电厂在 {local}，选择 {member.Choice.Observation.Position}，实际命令为 {member.Command.GoalCell}。");
                Assert.That(member.Choice.Observation.Position, Is.EqualTo(engage ? local : distant));
                if (engage) Assert.That(member.Command.GoalCell, Is.EqualTo((int2)math.floor(member.Position / cell)));
            }
            if (!engage) return;

            // 发电厂消失后附近仍有另一名敌人，远方目标也还在，不能沿用本次出击。
            game.Manager.SetComponentData(generator, new Health());
            game.Place(game.Units[^3], local.x, local.y + cell);
            while (game.State.Tick < start + 45) game.StepAiFull();
            Assert.That(Trace<AtlasTacticalObservation>(game).Any(o => o.UnitId == 102), Is.True);
            var returned = Trace<AtlasTacticalDecision>(game).Where(d => d.Choice.Wave == orders[0].Choice.Wave &&
                d.Task == AtlasTacticalTask.Regroup && d.Reason == AtlasTacticalReason.LostContact);
            Assert.That(returned.Select(d => d.Actor), Is.EquivalentTo(pair.Select(d => d.Actor)));
        }

        [Test]
        public void AnIntactColumnCanStillMakeTheLongJourneyToItsPosts()
        {
            using var game = Column();
            float cell = game.Map.CellSize;
            var last = new Dictionary<uint, AtlasTacticalDecision>();
            uint first = 0;
            while (game.State.Tick < 2200)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                var team = orders.Where(d => d.Task == AtlasTacticalTask.Advance).ToArray();
                foreach (var member in orders.Where(d => d.Task == AtlasTacticalTask.Assemble))
                {
                    if (first == 0) first = member.Tick;
                    Assert.That(member.Goal.x * cell, Is.GreaterThan(200));
                }
                if (team.Length == 0)
                {
                    foreach (var order in orders) last[order.Actor] = order;
                    continue;
                }
                Assert.That(team.Length, Is.GreaterThanOrEqualTo(2));
                Assert.That(game.State.Tick - first, Is.GreaterThan(30 * MatchState.TickRate));
                foreach (var member in team)
                {
                    Assert.That(last[member.Actor].Task, Is.EqualTo(AtlasTacticalTask.Assemble));
                    Assert.That((int2)math.floor(member.Position / cell), Is.EqualTo(last[member.Actor].Goal));
                }
                TestContext.WriteLine($"第 {first} 刻开始长途集结，第 {game.State.Tick} 刻有 {team.Length} 人到位后出击。");
                return;
            }
            Assert.Fail("没有途中损失，仍未能在原定位置集结并出击。");
        }

        [Test]
        public void AfterInterceptionsSparePairsJoinTheExistingSearchUnlessTheCoreIsAtRisk([Values] bool approaching)
        {
            using var game = Column(44);
            uint review = game.State.Tick + 30 * MatchState.TickRate;
            int lost = 0;
            var moved = new HashSet<uint>();
            var joined = new Dictionary<uint, float2>();
            var previous = new Dictionary<uint, AtlasTacticalDecision>();
            while (game.State.Tick < 1500)
            {
                if (approaching && game.State.Tick + 1 == review)
                {
                    // 敌人还在本地守军的接战范围外，但五秒内已经可以威胁指挥核心。
                    var position = game.Pose(0).Position + new float2(20, 0);
                    var enemy = game.Units[^3];
                    game.Place(enemy, position.x, position.y);
                    game.Manager.SetComponentData(enemy, new TeamIntel
                    {
                        Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = position }
                    });
                }
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length == 0) continue;
                var patrol = orders.Where(o => o.Task == AtlasTacticalTask.Patrol &&
                    o.Reason == AtlasTacticalReason.Search).ToArray();
                if (approaching && game.State.Tick == review)
                {
                    Assert.That(lost, Is.EqualTo(6));
                    Assert.That(Trace<AtlasSupportEvent>(game).Any(e => e.Kind == AtlasSupportKind.Core &&
                        e.Phase == AtlasSupportPhase.Requested), Is.True);
                    Assert.That(orders.Any(o => o.Task == AtlasTacticalTask.Defend), Is.False);
                    Assert.That(patrol.Length, Is.LessThanOrEqualTo(4), "本席刚为核心求援，不能抽调后备远行。");
                    return;
                }
                if (lost < 6 && game.State.Tick >= 241 + lost * 60)
                {
                    var member = orders.Where(o => o.Task == AtlasTacticalTask.Assemble)
                        .OrderByDescending(o => o.Position.x).First();
                    game.Manager.SetComponentData(game.Find(member.Actor), new Health());
                    lost++;
                }
                if (patrol.Length > 4)
                {
                    Assert.That(lost, Is.EqualTo(6));
                    Assert.That(patrol.Length % 2, Is.Zero);
                    Assert.That(orders.Count(o => o.Task == AtlasTacticalTask.Hold), Is.GreaterThanOrEqualTo(4));
                    Assert.That(patrol.All(o => o.Choice.Observation.Mask == IntelMask.None && !o.Choice.HasMine), Is.True);
                    if (joined.Count == 0)
                    {
                        var old = previous.Values.Where(o => o.Task == AtlasTacticalTask.Patrol &&
                            o.Reason == AtlasTacticalReason.Search).ToArray();
                        Assert.That(old, Has.Length.EqualTo(4));
                        Assert.That(patrol.All(o => math.all(o.Goal == old[0].Goal)), Is.True);
                        foreach (var member in patrol)
                            if (previous.TryGetValue(member.Actor, out var prior) && prior.Task == AtlasTacticalTask.Hold)
                                joined[member.Actor] = member.Position;
                        TestContext.WriteLine($"第 {game.State.Tick} 刻，原有四人查探，另有 {joined.Count} 名后备成员前往 {old[0].Goal}。");
                    }
                    foreach (var member in patrol)
                        if (joined.TryGetValue(member.Actor, out var start) &&
                            math.distance(member.Position, start) >= game.Map.CellSize)
                            moved.Add(member.Actor);
                    if (moved.Count >= 2) return;
                }
                foreach (var order in orders) previous[order.Actor] = order;
            }
            Assert.Fail($"途中损失 {lost} 名成员，后备中只有 {moved.Count} 人实际前出接应。");
        }

        static readonly int2 DistantMine = new(30, 4);

        static bool Searching(AtlasTacticalDecision d) =>
            d.Task == AtlasTacticalTask.Patrol && d.Reason == AtlasTacticalReason.Search;

        static AtlasTacticalDecision[] ReinforcedSearch(CombatTestWorld game)
        {
            InterceptColumn(game);
            game.StepAiFull();
            var before = Trace<AtlasTacticalDecision>(game);
            Assert.That(before.Count(Searching), Is.EqualTo(16));
            for (int i = 0; i < 13; i++) game.StepAiFull();
            return before;
        }

        static AtlasTacticalDecision[] ThreatenMine(CombatTestWorld game, uint guard = 0)
        {
            var site = game.Pose(1).Position;
            if (guard != 0) game.Place(game.Find(guard), site.x + 4, site.y + 4);
            game.Place(game.Units[^3], site.x + 8, site.y);
            game.StepAiFull();
            game.StepAiFull();
            var current = Trace<AtlasTacticalDecision>(game);
            Assert.That(Trace<AtlasSupportEvent>(game).Any(e => e.Kind == AtlasSupportKind.Mine &&
                e.Phase == AtlasSupportPhase.Requested && math.all(e.Site == site)), Is.True);
            Assert.That(current.Count(o => o.Task == AtlasTacticalTask.Hold), Is.GreaterThanOrEqualTo(4));
            if (guard == 0) return current;
            var defender = current.Single(o => o.Actor == guard);
            Assert.That(defender.Task, Is.EqualTo(AtlasTacticalTask.Defend));
            Assert.That(defender.Reason, Is.EqualTo(AtlasTacticalReason.MineThreat));
            Assert.That(defender.Choice.Mine, Is.EqualTo((int2)math.floor(site / game.Map.CellSize)));
            TestContext.WriteLine($"第 {game.State.Tick} 刻，成员 {guard} 守矿，{current.Count(Searching)} 名成员继续查探，" +
                $"{current.Count(o => o.Task == AtlasTacticalTask.Hold)} 名成员待命。");
            return current;
        }

        [Test]
        public void AGuardAtADistantMineLeavesAnOngoingSearchIntact()
        {
            using var game = Column(56, mine: DistantMine);
            var before = ReinforcedSearch(game);
            var guard = before.First(o => o.Reason == AtlasTacticalReason.WatchMine);
            var current = ThreatenMine(game, guard.Actor);
            Assert.That(current.Where(Searching).Select(o => o.Actor),
                Is.EquivalentTo(before.Where(Searching).Select(o => o.Actor)));
            var original = before.First(Searching).Goal;
            Assert.That(current.Where(Searching).All(o => math.all(o.Goal == original) && o.Command.HasGoal), Is.True);
            var positions = current.Where(Searching).ToDictionary(o => o.Actor, o => o.Position);
            for (int i = 0; i < 45; i++) game.StepAiFull();
            var moved = Trace<AtlasTacticalDecision>(game).Count(o => Searching(o) &&
                positions.TryGetValue(o.Actor, out var start) && math.distance(o.Position, start) >= game.Map.CellSize);
            TestContext.WriteLine($"第 {game.State.Tick} 刻，原队伍有 {moved} 名成员仍在查探，且已移动至少一格。");
            Assert.That(moved, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void ASearchingMemberCanDefendTheMineWithoutDrawingANewPairFromReserves()
        {
            using var game = Column(56, mine: DistantMine);
            var before = ReinforcedSearch(game);
            var search = before.Where(Searching).Select(o => o.Actor).ToArray();
            var current = ThreatenMine(game, search[0]);
            var remaining = current.Where(Searching).Select(o => o.Actor).ToArray();
            Assert.That(remaining, Has.Length.EqualTo(14));
            Assert.That(remaining, Is.SubsetOf(search));
        }

        [Test]
        public void TheSearchStillShrinksWhenTheCoreIsUnderAttackOrReservesRunLow([Values] bool coreAttack)
        {
            using var game = Column(56, mine: DistantMine);
            var before = ReinforcedSearch(game);
            var guard = before.First(o => o.Reason == AtlasTacticalReason.WatchMine);
            if (coreAttack)
            {
                var home = game.Pose(0).Position;
                game.Place(game.Units[^2], home.x + 8, home.y);
            }
            else
                foreach (var member in before.Where(o => o.Task == AtlasTacticalTask.Hold).Skip(4))
                    game.Manager.SetComponentData(game.Find(member.Actor), new Health());
            var current = ThreatenMine(game, guard.Actor);
            if (coreAttack)
            {
                Assert.That(current.Any(o => o.Task == AtlasTacticalTask.Defend &&
                    o.Reason == AtlasTacticalReason.HomeThreat), Is.True);
                Assert.That(current.Count(Searching), Is.EqualTo(4));
            }
            else
            {
                Assert.That(current.Count(Searching), Is.EqualTo(14));
            }
        }

        [Test]
        public void AnAttackOnAMineBesideTheBaseStillCallsBackTheExtraPairs()
        {
            using var game = Column(56, mine: new int2(7, 12));
            ReinforcedSearch(game);
            // 附近有多名合格守军，由本席按原有次序选人。
            var current = ThreatenMine(game);
            Assert.That(Trace<AtlasSupportEvent>(game).Any(e => e.Kind == AtlasSupportKind.Core), Is.False);
            Assert.That(current.Any(o => o.Task == AtlasTacticalTask.Defend &&
                o.Reason == AtlasTacticalReason.MineThreat && math.all(o.Choice.Mine == new int2(7, 12))), Is.True);
            Assert.That(current.Count(Searching), Is.EqualTo(4));
        }

        [Test]
        public void AnUnguardedDistantMineStillCallsBackTheExtraPairs()
        {
            using var game = Column(56, mine: DistantMine);
            var before = ReinforcedSearch(game);
            var site = game.Pose(1).Position;
            // 现场只有采矿机能看见来敌。即使还有后备，也没有人来得及拦截。
            foreach (var member in before.Where(o => math.distance(o.Position, site) < 36))
                game.Place(game.Find(member.Actor), member.Position.x, member.Position.y + 44);
            var current = ThreatenMine(game);
            Assert.That(current.Any(o => o.Reason == AtlasTacticalReason.MineThreat), Is.False);
            Assert.That(Trace<AtlasTacticalOption>(game).Any(o => o.Task == AtlasTacticalTask.Defend &&
                o.Reason == AtlasTacticalReason.TooLate), Is.True);
            Assert.That(current.Count(Searching), Is.EqualTo(4));
        }

        [Test]
        public void ASecondArrivalOnTheReviewTurnSavesTheOriginalRally()
        {
            using var game = Column();
            var pair = InterceptColumn(game).OrderBy(d => d.Actor).Take(2).ToArray();
            Assert.That(pair, Has.Length.EqualTo(2));
            // 只改变这两辆车最后一刻的位置。此时两人已经抵达自己的原定地格。
            foreach (var member in pair)
            {
                float2 point = ((float2)member.Goal + .5f) * game.Map.CellSize;
                Assert.That(point.x, Is.GreaterThan(200));
                game.Place(game.Find(member.Actor), point.x, point.y);
            }
            game.StepAiFull();
            var departures = Trace<AtlasTacticalDecision>(game).Where(d => d.Task == AtlasTacticalTask.Advance);
            Assert.That(departures.Select(d => d.Actor), Is.EquivalentTo(pair.Select(d => d.Actor)));
        }

        [Test]
        public void RepeatedLossesOnTheWayToAnOldPostLeadToANewRallyAndAConfirmedAttack()
        {
            using var game = Column();
            float cell = game.Map.CellSize;
            var last = new Dictionary<uint, AtlasTacticalDecision>();
            var attack = new Dictionary<uint, float2>();
            var rounds = new HashSet<uint>();
            int lost = 0;
            uint abandoned = 0, departed = 0;
            while (game.State.Tick < 1750)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                var assembling = orders.Where(d => d.Task == AtlasTacticalTask.Assemble).ToArray();
                if (assembling.Length >= 2 && abandoned == 0)
                {
                    bool forward = assembling.All(d => d.Goal.x * cell > 200);
                    if (lost == 0) Assert.That(forward, Is.True, $"初次集结位置为 {assembling[0].Goal}。");
                    if (!forward)
                    {
                        Assert.That(lost, Is.GreaterThanOrEqualTo(2));
                        abandoned = game.State.Tick;
                        TestContext.WriteLine($"第 {abandoned} 刻共损失 {lost} 名集结成员，改到 {assembling[0].Goal} 附近集合。");
                    }
                    else if (lost < 6 && game.State.Tick >= 241 + lost * 60)
                    {
                        var member = assembling.OrderByDescending(d => d.Position.x).First();
                        Assert.That(member.Position.x, Is.LessThan(200));
                        game.Manager.SetComponentData(game.Find(member.Actor), new Health());
                        lost++;
                    }
                }
                var team = orders.Where(d => d.Task == AtlasTacticalTask.Advance).ToArray();
                if (team.Length > 0 && departed == 0)
                {
                    Assert.That(abandoned, Is.Positive);
                    Assert.That(team.Length, Is.GreaterThanOrEqualTo(2));
                    departed = game.State.Tick;
                    foreach (var member in team)
                    {
                        Assert.That(last[member.Actor].Task, Is.EqualTo(AtlasTacticalTask.Assemble));
                        Assert.That((int2)math.floor(member.Position / cell), Is.EqualTo(last[member.Actor].Goal));
                        Assert.That(member.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
                        Assert.That(member.Choice.Observation.History, Is.False);
                        Assert.That(member.Command.HasGoal, Is.True);
                        attack.Add(member.Actor, member.Position);
                    }
                }
                foreach (var order in orders) last[order.Actor] = order;
                foreach (var shot in Trace<ProjectileEvidence>(game))
                {
                    if (shot.Kind == ProjectileEvent.Launch && attack.TryGetValue(shot.Source, out var start) &&
                        last[shot.Source].Task == AtlasTacticalTask.Advance &&
                        math.distance(start, shot.Origin) > cell) rounds.Add(shot.Shot);
                    if (shot.Kind != ProjectileEvent.Hit || !rounds.Contains(shot.Shot) || shot.Damage <= 0) continue;
                    TestContext.WriteLine($"第 {departed} 刻有 {attack.Count} 人到位后出发，第 {game.State.Tick} 刻命中。");
                    return;
                }
            }
            Assert.Fail($"途中损失 {lost} 名成员，改换阵地于第 {abandoned} 刻，出击于第 {departed} 刻，未见命中。");
        }
    }
}

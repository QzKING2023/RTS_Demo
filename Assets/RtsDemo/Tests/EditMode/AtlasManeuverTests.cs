using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasManeuverTests
    {
        static CombatTestWorld Fjord(bool entrenched = true, bool exposed = false, bool? sideGuard = null,
            bool aircraft = false, params ushort[] reserve)
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            ushort lead = exposed ? (ushort)111 : (ushort)118;
            var enemies = entrenched ? new ushort[] { 101, lead, 118, 118, 118, 118, 113 }
                : new ushort[] { 101, 111, 111, 111, 111, 111, 113 };
            if (sideGuard.HasValue) enemies = enemies.Concat(new ushort[] { 111, 111 }).ToArray();
            if (aircraft) enemies = enemies.Append((ushort)105).ToArray();
            enemies = enemies.Concat(reserve).ToArray();
            var game = new CombatTestWorld(config.BuildMap(), new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 13, 27, 101, 111, 111, 113),
                    CombatTestWorld.Funded(4, 70, 32, enemies)
                }
            });
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            // 只布置初始站位。守军按原型武器规则开火，我方后续全部交给普通 AI。
            game.Place(game.Units[3], entrenched ? 86 : 78, exposed ? 212 : 218);
            Guard(game, 4, 282, 130);
            for (int i = 5; i <= 9; i++)
                if (entrenched) Guard(game, i, 106, 212 + (i - 7) * 2);
                else Guard(game, i, 98, 218 + (i - 7) * 4);
            Guard(game, 10, entrenched ? 110 : 102, entrenched ? 212 : 218);
            if (sideGuard.HasValue)
            {
                Guard(game, 11, sideGuard.Value ? 250 : 306, sideGuard.Value ? 32 : 174);
                Guard(game, 12, sideGuard.Value ? 250 : 306, sideGuard.Value ? 36 : 178);
            }
            if (aircraft) Guard(game, 11, 282, 78);
            return game;
        }

        static void Guard(CombatTestWorld game, int index, float x, float z)
        {
            var point = new float2(x, z);
            game.Place(game.Units[index], x, z);
            game.Manager.SetComponentData(game.Units[index], new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(point / game.Map.CellSize),
                HasDestination = true, Destination = point
            });
        }

        static T[] Trace<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        [TestCase(false)]
        [TestCase(true)]
        public void AVisibleWeakeningOrAPushPastTheGuardPreventsPrematureWithdrawal(bool exposed)
        {
            using var game = Fjord(entrenched: exposed, exposed: exposed);
            using var export = new AtlasEncounterExport(exposed ? "107-weakened" : "107-progress");
            export.Sample(game.Manager, game.Match);
            var team = new Dictionary<uint, AtlasTacticalDecision>();
            var losses = new HashSet<int>();
            var earliest = new Dictionary<float2, float>();
            bool weakened = false;
            uint continued = 0, suspended = 0;
            while (game.State.Tick < 4400 && !game.State.Finished)
            {
                game.StepAiFull();
                export.Sample(game.Manager, game.Match);
                foreach (var observed in Trace<AtlasTacticalObservation>(game))
                {
                    if (observed.History || !observed.Mask.HasFlag(IntelMask.Optical)) continue;
                    if (!earliest.TryGetValue(observed.Position, out float hp))
                        earliest.Add(observed.Position, observed.Health);
                    else if (!weakened && observed.Health <= hp / 2 && observed.Health > 0)
                    {
                        weakened = true;
                        TestContext.WriteLine($"第 {observed.ObservedTick} 刻，目视位置 {observed.Position} 的守军" +
                            $"生命值从 {hp} 降到 {observed.Health}。");
                    }
                }
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    team[d.Actor] = d;
                    if (d.Task == AtlasTacticalTask.Advance && losses.Count >= 2 && !losses.Contains(d.Choice.Wave))
                        continued = d.Tick;
                    if (d.Reason is AtlasTacticalReason.Repelled or AtlasTacticalReason.Stalled)
                        suspended = d.Tick;
                }
                foreach (var death in Trace<BattlefieldLoss>(game))
                    if (team.TryGetValue(death.SimId, out var order) && order.Task == AtlasTacticalTask.Advance)
                    {
                        TestContext.WriteLine($"第 {game.State.Tick} 刻，第 {order.Choice.Wave} 轮的" +
                            $"成员 {death.SimId} 在 {death.Position} 阵亡。");
                        losses.Add(order.Choice.Wave);
                    }
                if (continued > 0 || suspended > 0) break;
            }
            TestContext.WriteLine($"实际损失分属 {losses.Count} 轮，再次出击时刻 {continued}，暂停时刻 {suspended}。");
            Assert.That(losses.Count, Is.EqualTo(2));
            if (exposed) Assert.That(weakened, Is.True);
            Assert.That(suspended, Is.Zero);
            Assert.That(continued, Is.Positive);
        }

        [Test]
        public void HiddenGarrisonChangesNothingUntilTheScoutFindsTheRouteTooDangerous()
        {
            using var clear = Fjord(sideGuard: false);
            using var guarded = Fjord(sideGuard: true);
            using var openLog = new AtlasEncounterExport("107-clear");
            using var guardLog = new AtlasEncounterExport("107-blocked");
            openLog.Sample(clear.Manager, clear.Match);
            guardLog.Sample(guarded.Manager, guarded.Match);
            uint scouting = 0, detected = 0, rejected = 0, crossed = 0, others = 0;
            int checks = 0;
            while (guarded.State.Tick < 6900 && !clear.State.Finished && !guarded.State.Finished)
            {
                clear.StepAiFull();
                guarded.StepAiFull();
                openLog.Sample(clear.Manager, clear.Match);
                guardLog.Sample(guarded.Manager, guarded.Match);
                uint tick = guarded.State.Tick;
                var orders = Trace<AtlasTacticalDecision>(guarded);
                var clearOrders = Trace<AtlasTacticalDecision>(clear);
                if (orders.Length == 0 && clearOrders.Length == 0) continue;
                var observations = Trace<AtlasTacticalObservation>(guarded);
                if (detected == 0 && observations.Any(o => !o.History && o.Position.x == 250 && o.Position.y < 40))
                {
                    detected = tick;
                    TestContext.WriteLine($"第 {tick} 刻，侦察车第一次探测到东南通道附近的信号。");
                }
                if (detected == 0)
                {
                    CollectionAssert.AreEqual(Trace<AtlasTacticalObservation>(clear), observations, $"第 {tick} 刻的本队观测");
                    CollectionAssert.AreEqual(Trace<AtlasTacticalOption>(clear), Trace<AtlasTacticalOption>(guarded),
                        $"第 {tick} 刻的全部候选、资格和次序");
                    CollectionAssert.AreEqual(clearOrders, orders, $"第 {tick} 刻的选项和实际指令");
                    checks++;
                }
                foreach (var d in orders)
                {
                    if (d.Task == AtlasTacticalTask.ScoutRoute && scouting == 0) scouting = tick;
                    if (d.Reason == AtlasTacticalReason.RouteRisk && rejected == 0)
                    {
                        var routes = Trace<AtlasTacticalOption>(guarded).Where(a =>
                            a.Actor == d.Actor && a.Task == AtlasTacticalTask.ScoutRoute).ToArray();
                        Assert.That(routes.Any(a => a.Eligible), Is.False);
                        Assert.That(routes.Any(a => a.Reason == AtlasTacticalReason.RouteBlocked), Is.True);
                        Assert.That(routes.Any(a => a.Reason == AtlasTacticalReason.RouteRisk), Is.True);
                        rejected = tick;
                        TestContext.WriteLine($"第 {tick} 刻，侦察车发现侧路风险过高，另一端被阻挡，改为 {d.Task}。");
                    }
                    if (d.Task == AtlasTacticalTask.Flank) crossed++;
                }
                if (clearOrders.Any(d => d.Task == AtlasTacticalTask.Flank)) others++;
                if (rejected > 0 && tick > rejected + 450 && others > 0) break;
            }
            TestContext.WriteLine($"首次出发 {scouting}，发现风险 {detected}，放弃路线 {rejected}，" +
                $"探测前共核对 {checks} 次决策，有守军的一侧发出 {crossed} 条反攻命令，另一局有 {others} 次反攻派遣。");
            Assert.That(scouting, Is.Positive);
            Assert.That(detected, Is.GreaterThan(scouting));
            Assert.That(rejected, Is.GreaterThanOrEqualTo(detected));
            Assert.That(crossed, Is.Zero);
            Assert.That(others, Is.Positive);
            var assessments = guarded.Events.Where(e => e.EventKind == AiEventKind.RouteAssessment).ToArray();
            var initial = assessments.Where(e => e.Tick == scouting).ToArray();
            Assert.That(initial.Select(e => e.Route), Is.EquivalentTo(new[] { 1, 2 }));
            Assert.That(initial.Select(e => e.Reason), Is.EquivalentTo(new[]
                { AtlasTacticalReason.RouteBlocked, AtlasTacticalReason.RouteUnconfirmed }));
            Assert.That(assessments.All(e => e.ValidFields.HasFlag(AiEventFields.PrivatePlan) &&
                e.ValidFields.HasFlag(AiEventFields.Location) && !e.ValidFields.HasFlag(AiEventFields.Actor)), Is.True);
            var risk = assessments.Single(e => e.Tick == rejected && e.Reason == AtlasTacticalReason.RouteRisk);
            Assert.That(risk.Route, Is.EqualTo(initial.Single(e => e.Reason == AtlasTacticalReason.RouteUnconfirmed).Route));
            var hold = guarded.Events.Single(e => e.Tick == rejected && e.EventKind == AiEventKind.TacticalAssignment &&
                e.Task == AtlasTacticalTask.Hold && e.Reason == AtlasTacticalReason.RouteRisk);
            Assert.That(hold.Route, Is.EqualTo(risk.Route));
            Assert.That(assessments.Count(e => e.Reason == AtlasTacticalReason.RouteRisk), Is.EqualTo(1));
            Assert.That(clear.Events.Count(e => e.EventKind == AiEventKind.RouteAssessment && e.Route == risk.Route &&
                e.Reason == AtlasTacticalReason.RouteConfirmed), Is.EqualTo(1));
            Assert.That(new DoctrineEventEntry(risk).Category, Is.EqualTo(DoctrineEventFilterCategory.Objectives));
            Assert.That(SpectatorFormatters.FormatDoctrineSummary(risk),
                Does.Contain("Route assessment").And.Contain($"Route {risk.Route}").And.Contain("Route too risky"));
        }

        [Test]
        public void AFlankingColumnListsBothReachableVisibleTargetsBeforeSelectingOne()
        {
            using var game = Fjord(reserve: new ushort[] { 109 });
            game.Place(game.Units[11], 306, 174);
            uint deployed = 0;
            while (game.State.Tick < 8000 && !game.State.Finished)
            {
                game.StepAiFull();
                var decisions = Trace<AtlasTacticalDecision>(game);
                if (decisions.Length == 0) continue;
                if (deployed == 0)
                {
                    if (!decisions.Any(d => d.Task == AtlasTacticalTask.ScoutRoute && d.Choice.Observation.UnitId == 101)) continue;
                    // 侦察车已能目视第一座目标，再在一旁布置另一座可攻击建筑。
                    game.Place(game.Units[11], 286, 130);
                    deployed = game.State.Tick;
                    continue;
                }
                var attacks = decisions.Where(o => o.Task == AtlasTacticalTask.Flank &&
                    o.Choice.Observation.Mask.HasFlag(IntelMask.Optical)).ToArray();
                if (attacks.Length == 0) continue;
                var expected = Trace<AtlasTacticalObservation>(game).Where(o => !o.History &&
                    o.Mask.HasFlag(IntelMask.Optical) && o.UnitId is 101 or 109).ToArray();
                Assert.That(expected.Length, Is.EqualTo(2));
                var options = Trace<AtlasTacticalOption>(game);
                foreach (var order in attacks)
                {
                    var candidates = options.Where(o => o.Actor == order.Actor && o.Task == AtlasTacticalTask.Flank &&
                        o.Wave == order.Choice.Wave && o.Route == order.Choice.Route && o.Eligible).ToArray();
                    Assert.That(candidates.Select(o => o.Observation), Is.EqualTo(expected));
                    Assert.That(order.Choice, Is.EqualTo(candidates[0]));
                    Assert.That(order.Command.HasGoal, Is.True);
                }
                TestContext.WriteLine($"第 {deployed} 刻布置第二个目标，第 {game.State.Tick} 刻收到反攻命令，候选为 " +
                    string.Join("、", expected.Select(o => o.Position)) + "。");
                return;
            }
            Assert.Fail($"第二个目标在第 {deployed} 刻布置，未发现同时可以进攻的两个目标。");
        }

        [Test]
        public void AConfirmedRouteCannotPassThroughANewlySeenBuildingEvenAtItsDestination(
            [Values] bool atDestination)
        {
            using var game = Fjord(reserve: new ushort[] { 109 });
            var building = game.Units[11];
            game.Place(building, 306, 174);
            uint started = 0;
            int2 check = default, obstacle = default;
            var squad = new HashSet<uint>();
            while (game.State.Tick < 7000 && !game.State.Finished)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length == 0) continue;
                var scout = orders.Single(o => o.Actor == 4);
                if (started == 0)
                {
                    if (scout.Task != AtlasTacticalTask.ScoutRoute) continue;
                    if (scout.Reason != AtlasTacticalReason.RouteConfirmed)
                    {
                        check = scout.Goal;
                        continue;
                    }
                    foreach (var order in orders.Where(o => o.Task == AtlasTacticalTask.Flank)) squad.Add(order.Actor);
                    Assert.That(squad.Count, Is.GreaterThanOrEqualTo(2));
                    started = game.State.Tick;
                    // 一组在侦察车附近封路，另一组只在远处的预定终点设置同一建筑。
                    // 看不见时继续原先的部署，实际目视后才复查。
                    obstacle = atDestination ? scout.Goal : check;
                    var p = ((float2)obstacle + .5f) * game.Map.CellSize;
                    // 保留唯一一个回波，避免第二个信号先触发风险过高。
                    if (atDestination) Guard(game, 4, 306, 174);
                    game.Place(building, p.x, p.y);
                    continue;
                }
                var seen = Trace<AtlasTacticalObservation>(game).Any(t => t.UnitId == 109 && !t.History &&
                    t.Mask.HasFlag(IntelMask.Optical) && math.all((int2)math.floor(t.Position / game.Map.CellSize) == obstacle));
                if (!seen)
                {
                    Assert.That(scout.Reason, Is.EqualTo(AtlasTacticalReason.RouteConfirmed));
                    Assert.That(orders.Any(o => o.Task == AtlasTacticalTask.Flank), Is.True);
                    continue;
                }
                TestContext.WriteLine($"第 {started} 刻已确认通路，第 {game.State.Tick} 刻目视到新建筑占用 {obstacle}。");
                Assert.That(scout.Reason, Is.EqualTo(AtlasTacticalReason.RouteUnconfirmed).Or.EqualTo(AtlasTacticalReason.RouteBlocked));
                Assert.That(orders.Any(o => o.Task == AtlasTacticalTask.Flank), Is.False);
                Assert.That(orders.Where(o => o.Task == AtlasTacticalTask.Regroup &&
                    o.Reason == AtlasTacticalReason.RouteBlocked).Select(o => o.Actor), Is.EquivalentTo(squad));
                if (atDestination) Assert.That(game.State.Tick, Is.GreaterThan(started + 15));
                return;
            }
            Assert.Fail("侦察车未在原通路上查见新建筑。");
        }

        [Test]
        public void APatrolLostDuringTheCrossingCallsItsOwnColumnBack()
        {
            using var game = Fjord(sideGuard: false);
            var members = new HashSet<uint>();
            var regrouping = new HashSet<uint>();
            uint march = 0, lost = 0;
            int wave = 0;
            while (game.State.Tick < 6800 && !game.State.Finished)
            {
                game.StepAiFull();
                uint tick = game.State.Tick;
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    if (d.Task == AtlasTacticalTask.Flank)
                    {
                        if (march == 0) march = tick;
                        wave = d.Choice.Wave;
                        members.Add(d.Actor);
                    }
                    if (lost == 0 || !members.Contains(d.Actor)) continue;
                    TestContext.WriteLine($"第 {tick} 刻，成员 {d.Actor} 改为 {d.Task}，原因 {d.Reason}。");
                    if (d.Task == AtlasTacticalTask.Regroup && d.Choice.Wave == wave &&
                        d.Reason == AtlasTacticalReason.InsufficientSupport) regrouping.Add(d.Actor);
                }
                if (march > 0 && tick == march + 150)
                {
                    // 只调入对手的伏兵。由原型武器自行转向、开火和结算。
                    float2 p = game.Pose(3).Position;
                    Guard(game, 11, p.x + 3, p.y + 2);
                    Guard(game, 12, p.x - 3, p.y + 2);
                }
                if (Trace<BattlefieldLoss>(game).Any(e => e.SimId == 4)) lost = tick;
                if (lost > 0 && tick >= lost + 15) break;
            }
            TestContext.WriteLine($"主力第 {march} 刻出发，侦察车第 {lost} 刻阵亡，" +
                $"出发 {members.Count} 人，共 {regrouping.Count} 人接到原轮撤回命令。");
            Assert.That(march, Is.Positive);
            Assert.That(lost, Is.GreaterThan(march + 150));
            Assert.That(members.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(regrouping, Is.EquivalentTo(members));
        }

        [Test]
        public void RepeatedSamplesAndOneBriefReappearanceDoNotMakeTwoLosses()
        {
            using var game = Fjord();
            var first = new HashSet<uint>();
            uint lost = 0, attack = 0, returned = 0;
            int samples = 0;
            while (game.State.Tick < 3900 && !game.State.Finished)
            {
                game.StepAiFull();
                uint tick = game.State.Tick;
                foreach (var order in Trace<AtlasTacticalDecision>(game))
                {
                    Assert.That(order.Task, Is.Not.EqualTo(AtlasTacticalTask.ScoutRoute));
                    Assert.That(order.Reason, Is.Not.EqualTo(AtlasTacticalReason.Repelled));
                    if (order.Task == AtlasTacticalTask.Advance)
                    {
                        if (lost == 0)
                        {
                            first.Add(order.Actor);
                            samples++;
                        }
                        else if (order.Choice.Wave == 2 && attack == 0) attack = tick;
                    }
                    if (order.Task == AtlasTacticalTask.Regroup && order.Reason == AtlasTacticalReason.LostContact &&
                        order.Choice.Wave == 2 && returned == 0) returned = tick;
                }
                if (Trace<BattlefieldLoss>(game).Any(l => first.Contains(l.SimId))) lost = tick;
                if (attack == tick)
                {
                    // 第二次刚动身，敌方已经撤出视野。这一轮没有损失。
                    for (int i = 5; i <= 10; i++) Guard(game, i, 274 + (i - 5) * 4, 170);
                }
                if (returned != 0 && tick >= returned + 90) break;
            }
            TestContext.WriteLine($"第一轮共有 {samples} 条推进记录，只在第 {lost} 刻损失一名成员。" +
                $"第二轮第 {attack} 刻出发，第 {returned} 刻因失联撤回。");
            Assert.That(samples, Is.GreaterThan(2));
            Assert.That(lost, Is.Positive);
            Assert.That(attack, Is.GreaterThan(lost));
            Assert.That(returned, Is.EqualTo(attack + 15));
        }

        [Test]
        public void TheColumnIgnoresAnAircraftThatNeitherSideCanEngageOnThisRoute()
        {
            using var game = Fjord(aircraft: true);
            uint sight = 0;
            AtlasTacticalDecision attack = default;
            while (game.State.Tick < 9500 && !game.State.Finished)
            {
                game.StepAiFull();
                if (sight == 0 && Trace<AtlasTacticalObservation>(game).Any(o =>
                    !o.History && o.Mask.HasFlag(IntelMask.Optical) && o.UnitId == 105)) sight = game.State.Tick;
                attack = Trace<AtlasTacticalDecision>(game).FirstOrDefault(d => d.Task == AtlasTacticalTask.Flank &&
                    d.Choice.Observation.Mask.HasFlag(IntelMask.Optical));
                if (attack.Tick != 0) break;
            }
            TestContext.WriteLine($"第 {sight} 刻目视到战斗机。第 {attack.Tick} 刻，成员 {attack.Actor} " +
                $"收到对地任务，实际选择的目视目标位于 {attack.Choice.Observation.Position}。");
            Assert.That(sight, Is.Positive);
            Assert.That(attack.Tick, Is.GreaterThan(sight));
            Assert.That(attack.Choice.Observation.UnitId, Is.EqualTo(101), "主力地面武器只能攻击已确认的兼容目标");
        }

        static CombatTestWorld BlockedRamp()
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            var game = new CombatTestWorld(config.BuildMap(), new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 13, 27, 101, 111, 111, 113, 109, 109, 109, 109, 109, 109, 109, 109),
                    CombatTestWorld.Funded(4, 70, 32, 101, 116)
                }
            });
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            // 原图高地的坡道口已被我方建筑占用。侦察车在高地保持目视，
            // 两辆坦克按正常命令向坡道行驶，不能靠扣血或消灭成员促成撤回。
            game.Place(game.Units[3], 149.8f, 198);
            for (int row = 0; row < 4; row++)
            {
                game.Place(game.Units[4 + row], 143.25f, 193 + 2 * row);
                game.Place(game.Units[8 + row], 192.75f, 193 + 2 * row);
            }
            Guard(game, 12, 282, 130);
            Guard(game, 13, 170, 198);
            return game;
        }

        [Test]
        public void AColumnBlockedAtDepartureRegroupsAfterSustainedOrdersWithoutCoveringOneCell()
        {
            using var game = BlockedRamp();
            BlockAtDeparture(game);
        }

        static int2[] BlockAtDeparture(CombatTestWorld game)
        {
            uint started = 0;
            int wave = 0, observations = 0;
            var initial = new Dictionary<uint, float2>();
            while (game.State.Tick < 3800 && !game.State.Finished)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length == 0) continue;
                var pair = orders.Where(o => o.Actor is 2 or 3).ToArray();
                if (started == 0)
                {
                    if (!pair.Any(o => o.Task == AtlasTacticalTask.Advance)) continue;
                    started = game.State.Tick;
                    wave = pair[0].Choice.Wave;
                    Assert.That(pair.All(o => o.Written && o.Command.HasGoal && o.Task == AtlasTacticalTask.Advance), Is.True);
                    // 原图故障对照。首个推进命令生效后，把同一批八座发电厂移到出发处。
                    // 每辆车四周各有一道实体障碍，不改车辆命令、视野、武器或地形。
                    int blocker = 4;
                    foreach (var order in pair)
                    {
                        initial.Add(order.Actor, order.Position);
                        foreach (var offset in new[] { new float2(1, 0), new float2(-1, 0), new float2(0, 1), new float2(0, -1) })
                        {
                            var point = order.Position + offset * 1.45f;
                            game.Place(game.Units[blocker++], point.x, point.y);
                        }
                    }
                }
                Assert.That(pair, Has.Length.EqualTo(2));
                Assert.That(pair.All(o => o.Choice.Wave == wave &&
                    math.distance(o.Position, initial[o.Actor]) < game.Map.CellSize), Is.True);
                if (pair.All(o => o.Task == AtlasTacticalTask.Regroup && o.Reason == AtlasTacticalReason.Stalled))
                {
                    TestContext.WriteLine($"第 {started} 刻出发，连续 {observations} 次看到两名成员受阻，第 {game.State.Tick} 刻重整。");
                    Assert.That(observations, Is.GreaterThanOrEqualTo(30));
                    Assert.That(game.State.Tick - started, Is.InRange(450u, 495u));
                    return initial.Values.Select(p => (int2)math.floor(p / game.Map.CellSize)).ToArray();
                }
                Assert.That(pair.All(o => o.Task == AtlasTacticalTask.Advance && o.Command.HasGoal &&
                    o.Choice.Observation.Mask.HasFlag(IntelMask.Optical)), Is.True, $"第 {game.State.Tick} 刻");
                observations++;
                if (game.State.Tick - started > 495) break;
            }
            Assert.Fail($"第 {started} 刻开始推进，两名成员持续受阻 {observations} 次，仍未重整。");
            return null;
        }

        [Test]
        public void TheSameScoutRechecksBothBlockedExitsAndDepartsAfterBuildingsMoveAway()
        {
            using var game = BlockedRamp();
            var posts = BlockAtDeparture(game);
            // 调整原有八座发电厂的位置，堵住两处出发站位的四邻通道。
            int next = 4;
            foreach (var post in posts)
            foreach (var direction in new[] { new int2(1, 0), new int2(0, 1), new int2(-1, 0), new int2(0, -1) })
            {
                var p = ((float2)(post + direction) + .5f) * game.Map.CellSize;
                game.Place(game.Units[next++], p.x, p.y);
            }
            for (int turn = 0; turn < 3; turn++)
            {
                for (int i = 0; i < 15; i++) game.StepAiFull();
                var choices = Trace<AtlasTacticalOption>(game).Where(o => o.Task == AtlasTacticalTask.ScoutRoute).ToArray();
                Assert.That(choices.Select(o => o.Route), Is.EquivalentTo(new[] { 1, 2 }));
                Assert.That(choices.All(o => !o.Eligible && o.Reason == AtlasTacticalReason.RouteBlocked), Is.True);
                Assert.That(Trace<AtlasTacticalDecision>(game).Single(o => o.Actor == 4).Task, Is.EqualTo(AtlasTacticalTask.Hold));
            }
            for (int row = 0; row < 4; row++)
            {
                game.Place(game.Units[4 + row], 143.25f, 193 + 2 * row);
                game.Place(game.Units[8 + row], 192.75f, 193 + 2 * row);
            }
            for (int i = 0; i < 15; i++) game.StepAiFull();
            var orders = Trace<AtlasTacticalDecision>(game);
            var scout = orders.Single(o => o.Actor == 4);
            Assert.That(scout.Task, Is.EqualTo(AtlasTacticalTask.ScoutRoute));
            Assert.That(scout.Reason, Is.EqualTo(AtlasTacticalReason.RouteUnconfirmed));
            Assert.That(scout.Written && scout.Command.HasGoal && scout.Choice.Eligible, Is.True);
            Assert.That(orders.Any(o => o.Task == AtlasTacticalTask.Flank), Is.False);
            Assert.That(Trace<AtlasTacticalOption>(game).Count(o => o.Task == AtlasTacticalTask.ScoutRoute), Is.EqualTo(2));
            TestContext.WriteLine($"第 {game.State.Tick} 刻重新派同一辆侦察车检查路线 {scout.Choice.Route}，目标 {scout.Goal}。");
        }

        [Test]
        public void SustainedPressureWithoutAdvanceBreaksOffEvenBeforeTheFirstCasualty()
        {
            using var game = BlockedRamp();
            using var export = new AtlasEncounterExport("107-stalled");
            export.Sample(game.Manager, game.Match);
            uint started = 0, recalled = 0, lastApproach = 0;
            float closest = float.PositiveInfinity;
            var returns = new HashSet<uint>();
            int losses = 0;
            while (game.State.Tick < 3800 && !game.State.Finished)
            {
                game.StepAiFull();
                export.Sample(game.Manager, game.Match);
                foreach (var death in Trace<BattlefieldLoss>(game))
                {
                    if (death.SimId is 2 or 3) losses++;
                    TestContext.WriteLine($"第 {game.State.Tick} 刻，成员 {death.SimId} 在 {death.Position} 阵亡。");
                }
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    if (d.Actor is not (2 or 3 or 4)) continue;
                    if (d.Tick % 300 == 1 || d.Reason == AtlasTacticalReason.Stalled)
                        TestContext.WriteLine($"第 {d.Tick} 刻，成员 {d.Actor} 在 {d.Position}，" +
                            $"任务 {d.Task}，原因 {d.Reason}，目标 {d.Goal}，实际指令 {d.Command.GoalCell}。");
                    if (d.Task == AtlasTacticalTask.Advance)
                    {
                        Assert.That(d.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
                        if (started == 0) started = d.Tick;
                        float distance = math.distance(d.Position, new float2(170, 198));
                        if (closest - distance >= game.Map.CellSize)
                        {
                            closest = distance;
                            lastApproach = d.Tick;
                        }
                    }
                    if (d.Task == AtlasTacticalTask.Regroup && d.Reason == AtlasTacticalReason.Stalled)
                    {
                        recalled = d.Tick;
                        returns.Add(d.Actor);
                    }
                }
                if (recalled != 0) break;
            }
            TestContext.WriteLine($"第 {started} 刻出发，最后一次接近一格在第 {lastApproach} 刻，" +
                $"最近距离约 {closest}，实际损失 {losses}，第 {recalled} 刻开始撤回。");
            Assert.That(started, Is.Positive);
            Assert.That(lastApproach, Is.GreaterThan(started));
            Assert.That(losses, Is.Zero);
            Assert.That(recalled, Is.GreaterThan(lastApproach + 10 * MatchState.TickRate));
            Assert.That(returns, Is.EquivalentTo(new uint[] { 2, 3 }));
        }

        [Test]
        public void AnOngoingFlankDoesNotKeepSendingEngineersIntoTheFailedPush()
        {
            using var game = Fjord();
            var ledger = new AtlasSettlementObserver();
            ledger.Attach(game.Manager, game.Match);
            using var workers = game.Manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity),
                typeof(UnitPose), typeof(UnitSeatTeam), typeof(Health));
            uint paused = 0;
            var exposed = new HashSet<uint>();
            var mine = new int2(24, 55);
            var site = ((float2)mine + .5f) * game.Map.CellSize;
            var before = new HashSet<uint>();
            while (!game.State.Finished && game.State.Tick < 7200)
            {
                game.StepAiFull();
                ledger.Observe(game.Manager, game.Match);
                var tick = game.State.Tick;
                if (tick % 15 != 1) continue;
                var decisions = Trace<AtlasTacticalDecision>(game);
                if (paused == 0 && decisions.Any(d => d.Task == AtlasTacticalTask.ScoutRoute))
                {
                    paused = tick;
                    Assert.That(ledger.Seats[0].Mines.Count(m => m.IncomeTick != 0), Is.GreaterThanOrEqualTo(2));
                }
                using var roster = workers.ToEntityArray(Unity.Collections.Allocator.Temp);
                foreach (var u in roster)
                {
                    var manager = game.Manager;
                    if (manager.GetComponentData<UnitSeatTeam>(u).SeatIndex != 0 ||
                        manager.GetComponentData<UnitIdentity>(u).UnitId != 106 ||
                        manager.GetComponentData<Health>(u).Current <= 0) continue;
                    uint id = manager.GetComponentData<SimId>(u).Value;
                    if (paused == 0) before.Add(id);
                    else if (!before.Contains(id) && math.distance(manager.GetComponentData<UnitPose>(u).Position, site) <
                        6 * game.Map.CellSize && exposed.Add(id))
                        TestContext.WriteLine($"替补工程兵 {id} 在第 {tick} 刻再次进入刚刚受挫的矿区。");
                }
            }
            Assert.That(paused, Is.Positive);
            var safe = ledger.Seats[0].Mines.Where(m => m.AcceptedTick > paused && m.IncomeTick != 0 &&
                math.distance(m.Site, site) > 6 * game.Map.CellSize).ToArray();
            TestContext.WriteLine($"主力在第 {paused} 刻开始重新侦察，另外 {safe.Length} 处矿点新接单并投产。");
            Assert.That(safe, Is.Not.Empty);
            Assert.That(exposed, Is.Empty);
            var reports = game.Events.Where(e => e.SeatIndex == 0 &&
                e.EventKind == AiEventKind.MineExpansionDeferred && e.HasMine && math.all(e.Mine == mine)).ToArray();
            Assert.That(reports, Has.Length.EqualTo(1));
            Assert.That(reports[0].Tick, Is.InRange(paused, paused + MatchState.TickRate));
            Assert.That(reports[0].ValidFields.HasFlag(AiEventFields.PrivatePlan), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DeferringAnExposedMineStillAllowsEmergencyRebuilding(bool loseFactory)
        {
            using var game = Fjord();
            var manager = game.Manager;
            var ledger = new AtlasSettlementObserver();
            ledger.Attach(manager, game.Match);
            var seat = ledger.Seats[0];
            void Step()
            {
                game.StepAiFull();
                ledger.Observe(manager, game.Match);
            }
            while (!game.State.Finished && game.State.Tick < 7200 &&
                !game.Events.Any(e => e.SeatIndex == 0 && e.EventKind == AiEventKind.MineExpansionDeferred)) Step();
            var pause = game.Events.Single(e => e.SeatIndex == 0 && e.EventKind == AiEventKind.MineExpansionDeferred);
            Assert.That(pause.Tick, Is.EqualTo(game.State.Tick));
            Assert.That(seat.SecondIncomeTick, Is.Positive);

            // 只模拟战损。保留原先的侦察、库存、生产订单和建设者位置。
            int product = loseFactory ? 108 : 107;
            using var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(Health), typeof(UnitSeatTeam));
            using (var units = query.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                var lost = units.ToArray().Where(u => manager.GetComponentData<UnitSeatTeam>(u).SeatIndex == 0 &&
                    manager.GetComponentData<UnitIdentity>(u).UnitId == product &&
                    manager.GetComponentData<Health>(u).Current > 0).ToArray();
                if (loseFactory) Assert.That(lost, Has.Length.EqualTo(1));
                else Assert.That(lost.Length, Is.GreaterThanOrEqualTo(2));
                foreach (var unit in lost) manager.SetComponentData(unit, new Health());
            }
            Step();
            var loss = game.State.Tick;
            for (int i = 0; i < 30; i++) Step();
            if (!loseFactory)
            {
                // 战损时库存不足，先核对回收指令，实际开工必须等资金和施工者就绪。
                Assert.That(game.Events.Any(e => e.SeatIndex == 0 && e.Tick >= loss &&
                    e.EventKind == AiEventKind.MineIncomeInterrupted), Is.True);
                Assert.That(game.Events.Any(e => e.SeatIndex == 0 && e.Tick >= loss &&
                    e.EventKind == AiEventKind.MineAwaitingFunds), Is.True);
                Assert.That(game.Events.Any(e => e.SeatIndex == 0 && e.Tick >= loss &&
                    e.EventKind == AiEventKind.ReclaimAssigned), Is.True);
                while (!game.State.Finished && game.State.Tick < 7200 && !game.Events.Any(e =>
                    e.SeatIndex == 0 && e.EventKind == AiEventKind.ConstructionOrdered &&
                    e.UnitId == product && e.Tick >= loss)) Step();
                Assert.That(seat.Ticks.Any(t => t.Tick >= loss && t.Reclaimed > 0), Is.True);
                TestContext.WriteLine($"第 {game.State.Tick} 刻物质库存 {seat.End.MassStored}，能量库存 {seat.End.EnergyStored}。");
            }
            var build = game.Events.First(e => e.SeatIndex == 0 && e.EventKind == AiEventKind.ConstructionOrdered &&
                e.UnitId == product && e.Tick >= loss);
            if (loseFactory) Assert.That(build.Tick, Is.InRange(loss, loss + 30));
            WorkOrder Order() => Trace<WorkOrder>(game).Single(o => o.Id == build.OrderId);
            while (!game.State.Finished && game.State.Tick < build.Tick + 450 && Order().Status != WorkStatus.Complete)
                Step();
            Assert.That(Order().Status, Is.EqualTo(WorkStatus.Complete));
            Step();
            if (!loseFactory)
            {
                var mine = seat.Mines.Single(m => m.OrderId == build.OrderId);
                Assert.That(mine.IncomeTick, Is.EqualTo(game.State.Tick));
                Assert.That(game.Events.Any(e => e.SeatIndex == 0 && e.EventKind == AiEventKind.MineIncomeRestored &&
                    e.Tick == mine.IncomeTick), Is.True);
            }
            string name = loseFactory ? "通用母厂" : "采矿机";
            TestContext.WriteLine($"第 {pause.Tick} 刻暂缓开矿，第 {loss} 刻失去{name}，第 {build.Tick} 刻重建，" +
                $"第 {game.State.Tick - 1} 刻完工。");
        }

        [Test]
        public void ACoastalRallyUsesARealDepartureWhenTheSearchCentreIsBehindTheDefence()
        {
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42);
            using var game = new CombatTestWorld(config.BuildMap(), new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 30, 13, 101, 111, 111, 113),
                    CombatTestWorld.Funded(4, 3, 12, 101, 111, 118, 118, 118, 118)
                }
            });
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            game.Place(game.Units[3], 26.4f, 33.6f);
            Guard(game, 4, 14, 50);
            Guard(game, 5, 22, 50);
            for (int i = 6; i < 10; i++) Guard(game, i, 18 + 2 * (i - 6), 56);
            int wave = 0;
            uint probing = 0;
            float2 start = default;
            var returned = new HashSet<int>();
            while (game.State.Tick < 11000 && !game.State.Finished)
            {
                game.StepAiFull();
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    if (d.Task == AtlasTacticalTask.Advance && d.Choice.Wave > wave)
                    {
                        wave = d.Choice.Wave;
                        TestContext.WriteLine($"第 {d.Tick} 刻，第 {wave} 轮从 {d.Position} 出发到 {d.Goal}。");
                    }
                    if (d.Task == AtlasTacticalTask.Regroup && returned.Add(d.Choice.Wave))
                        TestContext.WriteLine($"第 {d.Tick} 刻，成员 {d.Actor} 在 {d.Position} 因 {d.Reason} 撤回。");
                    if (d.Actor != 4 || d.Task != AtlasTacticalTask.ScoutRoute &&
                        d.Reason is not (AtlasTacticalReason.RouteBlocked or AtlasTacticalReason.RouteRisk)) continue;
                    if (probing == 0)
                    {
                        probing = game.State.Tick;
                        start = d.Position;
                        var options = Trace<AtlasTacticalOption>(game).Where(x => x.Task == AtlasTacticalTask.ScoutRoute).ToArray();
                        TestContext.WriteLine($"第 {d.Tick} 刻，侦察车考察 " + string.Join("、", options.Select(x =>
                            $"{x.Goal}（{x.Reason}）")) + "。");
                        Assert.That(options.Length, Is.EqualTo(2));
                        Assert.That(options.Any(x => x.Eligible), Is.True, "海岸附近还有可重新探查的通路。");
                        Assert.That(d.Task, Is.EqualTo(AtlasTacticalTask.ScoutRoute));
                        Assert.That(d.Written, Is.True);
                        Assert.That(d.Choice.Eligible, Is.True);
                    }
                    if (d.Task == AtlasTacticalTask.ScoutRoute && math.distance(d.Position, start) >= 4 * game.Map.CellSize)
                    {
                        TestContext.WriteLine($"第 {probing} 刻从 {start} 重新出发，第 {d.Tick} 刻到达 {d.Position}。");
                        Assert.That(wave, Is.GreaterThanOrEqualTo(2));
                        return;
                    }
                }
            }
            Assert.Fail($"两轮受挫后侦察车未出动，最后一轮 {wave}，开始探路 {probing}。");
        }

        [Test]
        public void SecondLossAtTheSamePassLeadsToAReconnoitredCrossingAndDamageFromTheOtherBank()
        {
            using var game = Fjord();
            using var export = new AtlasEncounterExport("107-flank");
            var ledger = new AtlasSettlementObserver();
            ledger.Attach(game.Manager, game.Match);
            var orders = new Dictionary<uint, AtlasTacticalDecision>();
            var tracked = new Dictionary<uint, Entity>();
            var positions = new Dictionary<uint, float2>();
            var posts = new Dictionary<uint, int2>();
            var ready = new HashSet<int2>();
            var west = new Dictionary<uint, int>();
            var east = new Dictionary<uint, uint>();
            var fallen = new Dictionary<int, uint>();
            var launches = new Dictionary<uint, ProjectileEvidence>();
            ProjectileEvidence hit = default;
            uint stopped = 0, patrol = 0, checkedAt = 0, departed = 0, scouted = 0;
            int route = 0;
            int2 lastCheck = default;
            bool compared = false, retreated = false;
            export.Sample(game.Manager, game.Match);
            while (game.State.Tick < 12500 && !game.State.Finished)
            {
                game.StepAiFull();
                ledger.Observe(game.Manager, game.Match);
                export.Sample(game.Manager, game.Match);
                uint tick = game.State.Tick;
                if (stopped == 0)
                    foreach (var a in Trace<AtlasTacticalOption>(game))
                        if (a.Task == AtlasTacticalTask.ScoutRoute)
                            TestContext.WriteLine($"第 {tick} 刻，方案 {a.Route}，{a.Goal}，判断 {a.Reason}，行军约 {a.TravelSeconds} 秒。");
                foreach (var order in Trace<AtlasTacticalDecision>(game))
                {
                    if (order.Seat != 0) continue;
                    if ((order.Task != AtlasTacticalTask.Hold || order.Actor == 4) &&
                        (!orders.TryGetValue(order.Actor, out var last) || last.Task != order.Task ||
                        last.Reason != order.Reason || order.Tick % 450 == 1))
                        TestContext.WriteLine($"第 {tick} 刻，成员 {order.Actor} 位于 {order.Position}，" +
                            $"任务 {order.Task}，原因 {order.Reason}，计划到 {order.Goal}，命令到 {order.Command.GoalCell}，" +
                            $"第 {order.Choice.Wave} 轮，路线 {order.Choice.Route}。");
                    orders[order.Actor] = order;
                    if (order.Reason == AtlasTacticalReason.Repelled && stopped == 0) stopped = tick;
                    if (order.Task == AtlasTacticalTask.Regroup && order.Reason == AtlasTacticalReason.Repelled)
                        retreated = true;
                    if (order.Task == AtlasTacticalTask.ScoutRoute)
                    {
                        if (patrol == 0) patrol = tick;
                        if (!compared && order.Choice.Route != 0)
                        {
                            var routes = Trace<AtlasTacticalOption>(game).Where(a => a.Actor == order.Actor &&
                                a.Task == AtlasTacticalTask.ScoutRoute && a.Route != 0).ToArray();
                            compared = routes.Select(a => a.Route).Distinct().Count() >= 2 &&
                                routes.Any(a => a.Eligible && a.TravelSeconds > 0);
                            if (compared)
                                foreach (var option in routes)
                                    TestContext.WriteLine($"第 {tick} 刻，路线 {option.Route}，检查 {option.Goal}，" +
                                        $"预计 {option.TravelSeconds} 秒，判断 {option.Reason}。");
                        }
                        if (order.Reason == AtlasTacticalReason.RouteConfirmed && checkedAt == 0)
                        {
                            Assert.That(lastCheck, Is.Not.EqualTo(default(int2)));
                            Assert.That(math.distance(order.Position, ((float2)lastCheck + .5f) * game.Map.CellSize),
                                Is.LessThanOrEqualTo(2 * game.Map.CellSize), "侦察车必须亲自到达之前派遣的路段");
                            checkedAt = tick;
                            route = order.Choice.Route;
                        }
                        lastCheck = order.Goal;
                    }
                    if (order.Task == AtlasTacticalTask.Assemble && order.Choice.Route != 0)
                        posts[order.Actor] = order.Goal;
                    if (stopped != 0 && departed == 0)
                        Assert.That(order.Task, Is.Not.EqualTo(AtlasTacticalTask.Advance), "侧路尚未探明，不能继续沿原路增兵");
                    if (order.Task == AtlasTacticalTask.Flank && departed == 0)
                    {
                        departed = tick;
                        Assert.That(checkedAt, Is.Positive);
                        Assert.That(order.Choice.Route, Is.EqualTo(route));
                        Assert.That(order.Command.HasGoal, Is.True);
                    }
                    if (order.Task == AtlasTacticalTask.Flank && tick == departed)
                    {
                        Assert.That(posts.TryGetValue(order.Actor, out var post), Is.True);
                        Assert.That((int2)math.floor(order.Position / game.Map.CellSize), Is.EqualTo(post));
                        Assert.That(ready.Add(post), Is.True);
                    }
                    if (order.Task is AtlasTacticalTask.Advance or AtlasTacticalTask.ScoutRoute or AtlasTacticalTask.Flank)
                    {
                        if (!tracked.ContainsKey(order.Actor))
                        {
                            tracked[order.Actor] = game.Find(order.Actor);
                            positions[order.Actor] = order.Position;
                        }
                    }
                }
                // 只在测试里用原图的水道断面。记录从西岸到东岸的实际穿越，排除折返。
                foreach (var entry in tracked)
                {
                    uint id = entry.Key;
                    if (!game.Manager.HasComponent<UnitPose>(entry.Value)) continue;
                    var pos = game.Manager.GetComponentData<UnitPose>(entry.Value).Position;
                    var prior = positions[id];
                    positions[id] = pos;
                    if (math.csum(prior) > 288 || math.csum(pos) <= 288) continue;
                    var d = orders[id];
                    TestContext.WriteLine($"第 {tick} 刻，成员 {id} 从 {prior} 走到 {pos}，穿过分界线，任务 {d.Task}。");
                    if (d.Task == AtlasTacticalTask.Advance && pos.x < 90) west[id] = d.Choice.Wave;
                    if (pos.x < 244) continue;
                    var role = game.Manager.GetComponentData<UnitIdentity>(entry.Value).Role;
                    if (d.Task == AtlasTacticalTask.ScoutRoute && role == TacticalRole.ReconSensor) scouted = tick;
                    if (d.Task == AtlasTacticalTask.Flank && role != TacticalRole.ReconSensor &&
                        d.Choice.Route == route) east[id] = tick;
                }
                foreach (var death in Trace<BattlefieldLoss>(game))
                {
                    TestContext.WriteLine($"第 {tick} 刻，成员 {death.SimId} 在 {death.Position} 阵亡。");
                    if (orders.TryGetValue(death.SimId, out var attack) && attack.Task == AtlasTacticalTask.Advance &&
                        west.TryGetValue(death.SimId, out var wave) && wave == attack.Choice.Wave)
                        fallen[wave] = tick;
                }
                foreach (var shot in Trace<ProjectileEvidence>(game))
                {
                    if (shot.Seat != 0 || !east.TryGetValue(shot.Source, out var crossed) || crossed >= tick) continue;
                    if (shot.Kind == ProjectileEvent.Launch && orders[shot.Source].Task == AtlasTacticalTask.Flank)
                        launches[shot.Shot] = shot;
                    if (shot.Kind == ProjectileEvent.Hit && shot.Damage > 0 && launches.ContainsKey(shot.Shot))
                        hit = shot;
                }
                if (hit.Damage > 0 && east.Count >= 2) break;
            }
            TestContext.WriteLine($"观察至第 {game.State.Tick} 刻，暂停于第 {stopped} 刻，侦察车第 {scouted} 刻通过东南通道，" +
                $"确认于第 {checkedAt} 刻，反攻从第 {departed} 刻开始，共 {east.Count} 名主力通过，实际扣血 {hit.Damage}。");
            Assert.That(fallen.Count, Is.GreaterThanOrEqualTo(2), "先核实有两轮出击实际通过西北通道并损失成员");
            Assert.That(stopped, Is.GreaterThan(fallen.Values.OrderBy(x => x).Skip(1).First()));
            Assert.That(patrol, Is.GreaterThanOrEqualTo(stopped));
            Assert.That(retreated, Is.True);
            Assert.That(compared, Is.True);
            Assert.That(ready.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(scouted, Is.GreaterThan(patrol));
            Assert.That(checkedAt, Is.GreaterThan(scouted));
            Assert.That(departed, Is.GreaterThanOrEqualTo(checkedAt));
            Assert.That(east.Count, Is.GreaterThanOrEqualTo(2));
            Assert.That(east.Values.Min(), Is.GreaterThan(scouted));
            Assert.That(hit.Damage, Is.Positive);
            var launch = launches[hit.Shot];
            TestContext.WriteLine($"第 {launch.Tick} 刻，成员 {launch.Source} 在 {launch.Origin} 发射炮弹 {launch.Shot}，" +
                $"第 {hit.Tick} 刻在 {hit.Position} 命中守军 {hit.Target}，实际扣血 {hit.Damage}。");
            Assert.That(launch.Tick, Is.GreaterThan(east[hit.Source]));
            var replacement = ledger.Seats[0].CombatDeliveries.FirstOrDefault(x => x.AcceptedTick > fallen.Values.Min() &&
                x.Payments.Any(p => p.Mass > 0 && p.Energy > 0) && east.ContainsKey(x.UnitSimId));
            Assert.That(replacement, Is.Not.Null, "至少一名实际通过的成员来自战损后的有偿交付");
            TestContext.WriteLine($"通用母厂 {replacement.Order.ProducerId} 第 {replacement.AcceptedTick} 刻接单，" +
                $"支付 {replacement.Order.InvestedMass} 物质、{replacement.Order.InvestedEnergy} 能量，" +
                $"第 {replacement.DeliveryTick} 刻交付成员 {replacement.UnitSimId}，" +
                $"第 {east[replacement.UnitSimId]} 刻经东南通道抵达对岸。");
        }
    }
}

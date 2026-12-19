using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasMineDefenseTests
    {
        static CombatTestWorld Fjord(ushort[] mobile, ushort raider = 111, ushort front = 0)
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            var home = new ushort[] { 101, 106, 107, 108 }.Concat(mobile).ToArray();
            var game = new CombatTestWorld(config.BuildMap(), new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 13, 27, home),
                CombatTestWorld.Funded(4, 70, 32, front != 0 ? new ushort[] { 101, raider, front } : new ushort[] { 101, raider })
            }});
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            game.Place(game.Units[2], 74, 110);
            for (int i = home.Length; i < game.Units.Length; i++)
                StationEnemy(game, i, game.Pose(i).Position);
            return game;
        }

        static void StationEnemy(CombatTestWorld game, int index, float2 position)
        {
            var unit = game.Units[index];
            game.Place(unit, position.x, position.y);
            game.Manager.SetComponentData(unit, new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(position / game.Map.CellSize),
                HasDestination = true, Destination = position
            });
        }

        static T[] Rows<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        [TestCase(false)]
        [TestCase(true)]
        public void ReserveCoversOnlyWorkingMineWhenThePatrolIsLost(bool lost)
        {
            using var game = Fjord(new ushort[] { 111, 113 });
            game.Manager.AddBuffer<DepositSettlement>(game.Match);
            game.Place(game.Units[3], 54, 86);
            game.Place(game.Units[4], 54, 122);
            game.Place(game.Units[5], 54, 146);
            for (int i = 0; i < 14; i++) game.StepAiFull();
            Assert.That(Rows<DepositSettlement>(game).Single(x => x.SimId == 3).Mass, Is.Positive);
            if (lost) game.Kill(5);
            game.StepAiFull();
            game.StepAiFull();
            var order = Rows<AtlasTacticalDecision>(game).Single(x => x.Actor == 5);
            var mine = new int2(18, 27);
            TestContext.WriteLine($"侦察车阵亡 {lost}，第 {game.State.Tick} 刻坦克在 {order.Position} 收到" +
                $"{order.Task}，原因 {order.Reason}，计划 {order.Goal}，实际行军到 {order.Command.GoalCell}。");
            Assert.That(order.Task, Is.EqualTo(AtlasTacticalTask.Hold));
            Assert.That(order.Reason == AtlasTacticalReason.WatchMine, Is.EqualTo(lost));
            if (!lost) return;
            Assert.That(order.Choice.HasMine, Is.True);
            Assert.That(order.Choice.Mine, Is.EqualTo(mine));
            Assert.That(order.Goal, Is.Not.EqualTo(mine));
            Assert.That(math.distance((float2)order.Goal, mine), Is.LessThan(3));
            Assert.That(order.Command.HasGoal, Is.True);
            float start = math.distance(order.Position, game.Pose(2).Position);
            for (int i = 0; i < 60; i++) game.StepAiFull();
            Assert.That(math.distance(game.Pose(4).Position, game.Pose(2).Position), Is.LessThan(start));
        }

        [Test]
        public void GuardInRangeCoversWorkingMineWithoutPullingTheOtherVehicles()
        {
            using var game = Fjord(new ushort[] { 111, 112, 116 });
            game.Manager.AddBuffer<DepositSettlement>(game.Match);
            game.Place(game.Units[3], 54, 86); // 母厂出口避开本例的待命位置。
            game.Place(game.Units[4], 78, 102);
            game.Place(game.Units[5], 62, 110);
            game.Place(game.Units[6], 74, 114);
            for (int i = 0; i < 14; i++) game.StepAiFull();
            Assert.That(Rows<DepositSettlement>(game).Single(x => x.SimId == 3).Mass, Is.Positive);
            StationEnemy(game, 8, new float2(82, 110));
            game.StepAiFull();
            game.StepAiFull();
            var threat = Rows<AtlasTacticalObservation>(game).Single();
            Assert.That(threat.Mask.HasFlag(IntelMask.Optical), Is.True);
            var decisions = Rows<AtlasTacticalDecision>(game);
            var options = Rows<AtlasTacticalOption>(game).Where(x => x.Task == AtlasTacticalTask.Defend).ToArray();
            TestContext.WriteLine($"第 {game.State.Tick} 刻，矿区目视 {threat.Position}，" +
                string.Join("，", decisions.Select(x => $"成员 {x.Actor} {x.Task} {x.Goal}")) + "。" +
                string.Join("，", options.Select(x => $"候选 {x.Actor} {x.Reason}")));
            Assert.That(decisions.Select(x => x.Actor), Is.EquivalentTo(new uint[] { 5, 6, 7 }));
            Assert.That(decisions.Count(x => x.Task == AtlasTacticalTask.Defend), Is.EqualTo(1));
            var guard = decisions.Single(x => x.Task == AtlasTacticalTask.Defend);
            Assert.That(decisions.Single(d => d.Actor == 6).Command.GoalCell, Is.Not.EqualTo(new int2(20, 27)));
            Assert.That(guard.Actor, Is.EqualTo(5u));
            Assert.That(guard.Reason, Is.EqualTo(AtlasTacticalReason.MineThreat));
            Assert.That(guard.Choice.HasMine, Is.True);
            Assert.That(guard.Choice.Mine, Is.EqualTo(new int2(18, 27)));
            Assert.That(guard.Choice.Observation, Is.EqualTo(threat));
            Assert.That(guard.Choice.TravelSeconds, Is.Zero);
            Assert.That(options.Single(x => x.Actor == 6 && !x.Eligible).Reason, Is.EqualTo(AtlasTacticalReason.Covered));
            Assert.That(options.Single(x => x.Actor == 7 && !x.Eligible).Reason, Is.EqualTo(AtlasTacticalReason.Incompatible));
        }

        [TestCase(7.5f, true)]
        [TestCase(9.5f, false)]
        public void OutgoingScoutReturnsOnSightOfRaiderAndSavesTheSameWorkingMine(float enemyDistance, bool hitAfterArrival)
        {
            using var game = Fjord(new ushort[] { 113, 116 }, 113);
            const uint scout = 5, extractor = 3, raider = 8;
            var site = new float2(46, 34);
            game.Place(game.Units[2], site.x, site.y);
            game.Place(game.Units[4], site.x, site.y + 4);
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            var seat = observer.Seats[0];
            using var export = new AtlasEncounterExport(hitAfterArrival ? "105-recall" : "105-early-interception");
            export.Sample(game.Manager, game.Match);
            uint raid = 0, arrived = 0, lost = 0, released = 0;
            float departure = 0;
            AtlasTacticalDecision outward = default, recall = default;
            var launches = new Dictionary<uint, float>();
            float damage = 0, total = 0, suffered = 0;
            while (!game.State.Finished && game.State.Tick < 750)
            {
                // 等侦察车实际外出，再把来袭者放在采矿机朝向侦察车一侧的目视范围内。
                if (raid == 0 && game.State.Tick % 15 == 14 && math.distance(site, game.Pose(4).Position) >= 26)
                {
                    raid = game.State.Tick + 1;
                    departure = math.distance(site, game.Pose(4).Position);
                    var position = site + math.normalize(game.Pose(4).Position - site) * enemyDistance;
                    StationEnemy(game, 7, position);
                    TestContext.WriteLine($"第 {raid} 刻，侦察车位于 {game.Pose(4).Position}，距矿 {departure:F2}。" +
                        $"在 {position} 布置敌方侦察车，己方上一道命令为 {outward.Task} {outward.Command.GoalCell}。");
                }
                game.StepAiFull();
                observer.Observe(game.Manager, game.Match);
                export.Sample(game.Manager, game.Match);
                uint tick = game.State.Tick;
                foreach (var order in Rows<AtlasTacticalDecision>(game))
                {
                    if (order.Actor != scout) continue;
                    if (raid == 0) outward = order;
                    else if (order.Reason == AtlasTacticalReason.MineThreat && recall.Tick == 0)
                    {
                        recall = order;
                        var seen = order.Choice.Observation;
                        TestContext.WriteLine($"第 {seen.ObservedTick} 刻 {seen.Mask} 发现 {seen.Position}。" +
                            $"第 {tick} 刻侦察车接令返回 {order.Command.GoalCell}，预计 {order.Choice.TravelSeconds:F2} 秒可拦截。");
                    }
                    if (lost > 0 && order.Task != AtlasTacticalTask.Defend && released == 0)
                    {
                        released = tick;
                        TestContext.WriteLine($"第 {tick} 刻，侦察车重新执行 {order.Task}，前往 {order.Command.GoalCell}。");
                    }
                }
                if (raid == 0) continue;
                if (arrived == 0 && game.Manager.HasComponent<Health>(game.Units[4]) &&
                    math.distance(site, game.Pose(4).Position) <= 12)
                {
                    arrived = tick;
                    TestContext.WriteLine($"第 {tick} 刻，侦察车已返回 {game.Pose(4).Position}。");
                }
                foreach (var shot in Rows<ProjectileEvidence>(game))
                {
                    if (shot.Kind == ProjectileEvent.Launch && shot.Source == scout && shot.Target == raider &&
                        recall.Tick > 0 && shot.Tick > recall.Tick) launches.Add(shot.Shot, math.distance(shot.Origin, site));
                    if (shot.Kind != ProjectileEvent.Hit) continue;
                    if (shot.Source == scout && shot.Target == raider && launches.TryGetValue(shot.Shot, out float distance))
                    {
                        total += shot.Damage;
                        if (distance <= 12) damage += shot.Damage;
                        TestContext.WriteLine($"第 {tick} 刻，侦察车在距矿 {distance:F2} 处发射的第 {shot.Shot} 号炮弹命中敌军，造成 {shot.Damage} 点伤害。");
                    }
                    if (shot.Source == raider && shot.Target == extractor) suffered += shot.Damage;
                }
                if (Rows<BattlefieldLoss>(game).Any(x => x.SimId == raider)) lost = tick;
                if (released > 0 && tick > released + 120 && seat.CombatDeliveries.Any(x => x.DeliveryTick > released)) break;
            }

            var mine = seat.Mines.Single(m => m.SimId == extractor);
            var after = mine.Income.Where(x => x.Tick > released && x.Tick > raid).ToArray();
            TestContext.WriteLine($"采矿机从第 {mine.IncomeTick} 刻开始产出，受伤 {suffered}。" +
                $"侦察车折返后发射 {launches.Count} 发，造成 {total} 点伤害，其中到场后 {damage} 点，敌军于第 {lost} 刻损失。" +
                $"后续收入 {after.Sum(x => x.Mass):F2}，母厂交付 {seat.CombatDeliveries.Count} 名作战成员。");
            Assert.That(raid, Is.Positive, "没有实际外出");
            Assert.That(mine.IncomeTick, Is.InRange(1u, outward.Tick));
            Assert.That(outward.Task, Is.EqualTo(AtlasTacticalTask.Scout));
            Assert.That(outward.Command.HasGoal, Is.True);
            Assert.That(departure, Is.GreaterThanOrEqualTo(26));
            Assert.That(recall.Tick, Is.InRange(raid + 1, raid + 15));
            Assert.That(recall.Choice.Mine, Is.EqualTo(mine.Cell));
            Assert.That(recall.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
            Assert.That(recall.Choice.Observation.ObservedTick, Is.EqualTo(recall.Tick - 1));
            Assert.That(recall.Previous, Is.EqualTo(outward.Command));
            Assert.That(recall.Written, Is.True);
            Assert.That(recall.Command.GoalCell, Is.Not.EqualTo(recall.Previous.GoalCell));
            Assert.That(arrived, Is.GreaterThan(recall.Tick));
            Assert.That(suffered, Is.Positive);
            Assert.That(total, Is.EqualTo(recall.Choice.Observation.Health));
            if (hitAfterArrival)
            {
                Assert.That(damage, Is.Positive);
                Assert.That(lost, Is.GreaterThan(arrived));
            }
            else
            {
                // 同一个场景中，把敌人放到更外侧，保留尚未进入半径 12 就击毁来袭者的对照记录。
                Assert.That(lost, Is.InRange(recall.Tick + 1, arrived - 1));
                Assert.That(damage, Is.Zero);
            }
            Assert.That(released, Is.InRange(lost + 1, lost + 60));
            Assert.That(mine.Income.Last().Tick, Is.EqualTo(game.State.Tick));
            Assert.That(after.Sum(x => x.Mass), Is.Positive);
            Assert.That(seat.CombatDeliveries.Any(x => x.DeliveryTick > released), Is.True);
        }

        [TestCase(true, false)]
        [TestCase(false, false)]
        [TestCase(false, true)]
        public void ReserveOrAttackingGroupSendsOneVehicleAndLeavesOthersOnTheFront(bool nearFront, bool tooLate)
        {
            using var game = Fjord(new ushort[] { 111, 111, 111, 113 }, 113, front: nearFront ? (ushort)118 : (ushort)111);
            var site = new float2(46, 130);
            game.Place(game.Units[2], site.x, site.y);
            game.Place(game.Units[3], 54, 86);
            // 三辆轻型坦克在己方基地前沿并排待命，交给 AI 选择集结地和出发时机。
            game.Place(game.Units[4], 54, 122);
            game.Place(game.Units[5], 58, 122);
            game.Place(game.Units[6], 62, 122);
            game.Place(game.Units[7], 54, 126);
            StationEnemy(game, 10, new float2(54, nearFront ? 166 : 182));
            const uint extractor = 3, raider = 10;
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            var seat = observer.Seats[0];
            using var export = new AtlasEncounterExport(nearFront ? "105-tank" : tooLate ? "105-too-late" : "105-reserve");
            export.Sample(game.Manager, game.Match);
            var departed = new Dictionary<uint, AtlasTacticalDecision>();
            var latest = new Dictionary<uint, AtlasTacticalDecision>();
            var fired = new Dictionary<uint, ProjectileEvidence>();
            AtlasTacticalDecision recall = default, resumed = default;
            uint raid = 0, arrived = 0, lost = 0, released = 0;
            float damage = 0, total = 0, suffered = 0;
            bool advance = false;
            uint destroyed = 0;
            while (!game.State.Finished && game.State.Tick < 1800)
            {
                if (raid == 0 && game.State.Tick % 15 == 14 && departed.Keys.Count(x => x is 5 or 6 or 7) == 3 &&
                    departed.Where(x => x.Key is 5 or 6 or 7).All(x =>
                        math.distance(game.Pose((int)x.Key - 1).Position, x.Value.Position) > 4 &&
                        math.distance(game.Pose((int)x.Key - 1).Position, site) > (nearFront ? 12.5f : 26f)))
                {
                    raid = game.State.Tick + 1;
                    var position = nearFront || tooLate ? new float2(46, 128) : new float2(54, 127);
                    StationEnemy(game, 9, position);
                    TestContext.WriteLine($"第 {raid} 刻，在 {position} 布置敌方侦察车。");
                }
                game.StepAiFull();
                observer.Observe(game.Manager, game.Match);
                export.Sample(game.Manager, game.Match);
                uint tick = game.State.Tick;
                var tasks = Rows<AtlasTacticalDecision>(game);
                if (tooLate && raid != 0 && tick == raid + 1)
                {
                    var guards = Rows<AtlasTacticalOption>(game).Where(x => x.Task == AtlasTacticalTask.Defend &&
                        math.all(x.Mine == new int2(11, 32))).ToArray();
                    Assert.That(guards, Is.Not.Empty);
                    Assert.That(guards.All(x => !x.Eligible && x.Reason == AtlasTacticalReason.TooLate), Is.True);
                    TestContext.WriteLine($"第 {tick} 刻，最快的成员 {guards[0].Actor} 预计 {guards[0].TravelSeconds:F2} 秒进入射程。");
                }
                foreach (var order in tasks)
                {
                    bool changed = !latest.TryGetValue(order.Actor, out var old) || order.Task != old.Task;
                    if (changed && (order.Actor <= 8 || order.Task is AtlasTacticalTask.Defend or AtlasTacticalTask.Advance))
                        TestContext.WriteLine($"第 {tick} 刻，成员 {order.Actor} 位于 {order.Position}，" +
                            $"执行 {order.Task}，原因 {order.Reason}，指令 {order.Command.GoalCell}。");
                    if (raid == 0)
                    {
                        if (order.Task == AtlasTacticalTask.Advance && order.Choice.Wave > 0)
                            departed.TryAdd(order.Actor, order);
                    }
                    else if (order.Reason == AtlasTacticalReason.MineThreat && recall.Tick == 0)
                    {
                        recall = order;
                        var seen = order.Choice.Observation;
                        TestContext.WriteLine($"第 {seen.ObservedTick} 刻，{seen.Mask} 发现 {seen.Position}。" +
                            $"成员 {order.Actor} 从 {old.Task} 改为 {order.Task}，预计 {order.Choice.TravelSeconds:F2} 秒抵达射程。");
                        if (nearFront)
                        {
                            Assert.That(old.Task, Is.EqualTo(AtlasTacticalTask.Advance));
                            Assert.That(old.Choice.Wave, Is.Positive);
                        }
                        int wave = departed[5].Choice.Wave;
                        advance = tasks.Count(x => x.Task == AtlasTacticalTask.Advance && x.Choice.Wave == wave) >=
                            (nearFront ? 2 : 3);
                        Assert.That(tasks.Count(x => x.Task == AtlasTacticalTask.Defend), Is.EqualTo(1));
                        Assert.That(order.Previous, Is.EqualTo(old.Command));
                    }
                    if (order.Actor == recall.Actor && lost > 0 && resumed.Tick == 0 &&
                        (!nearFront && order.Task != AtlasTacticalTask.Defend ||
                            order.Task is AtlasTacticalTask.Assemble or AtlasTacticalTask.Advance)) resumed = order;
                    latest[order.Actor] = order;
                }
                if (raid == 0) continue;
                if (recall.Actor is >= 5 and <= 7 && arrived == 0 && math.distance(site, game.Pose((int)recall.Actor - 1).Position) <= 12)
                {
                    arrived = tick;
                    TestContext.WriteLine($"第 {tick} 刻，成员 {recall.Actor} 已返回 {game.Pose((int)recall.Actor - 1).Position}。");
                }
                foreach (var shot in Rows<ProjectileEvidence>(game))
                {
                    if (shot.Kind == ProjectileEvent.Launch && shot.Source == recall.Actor && shot.Target == raider)
                        fired.Add(shot.Shot, shot);
                    if (shot.Kind != ProjectileEvent.Hit) continue;
                    if (shot.Source == raider && shot.Target == extractor) suffered += shot.Damage;
                    if (shot.Target != raider) continue;
                    TestContext.WriteLine($"第 {tick} 刻，成员 {shot.Source} 的炮弹 {shot.Shot} 从 {shot.Origin} 发射，" +
                        $"命中入侵者，造成 {shot.Damage} 点伤害。");
                    if (!fired.TryGetValue(shot.Shot, out var launch)) continue;
                    total += shot.Damage;
                    if (arrived != 0 && launch.Tick >= arrived) damage += shot.Damage;
                }
                if (Rows<BattlefieldLoss>(game).Any(x => x.SimId == raider)) lost = tick;
                if (Rows<BattlefieldLoss>(game).Any(x => x.SimId == extractor)) destroyed = tick;
                if (tooLate && destroyed != 0 && tick > destroyed + 30) break;
                if (Rows<AtlasTacticalOption>(game).Any(x => x.Actor == recall.Actor &&
                    x.Reason == AtlasTacticalReason.Released && !x.Eligible)) released = tick;
                if (lost > 0 && resumed.Tick > 0 && tick > resumed.Tick + 90 &&
                    seat.CombatDeliveries.Any(x => x.DeliveryTick > resumed.Tick)) break;
            }
            var mine = seat.Mines.Single(m => m.SimId == extractor);
            if (tooLate)
            {
                TestContext.WriteLine($"采矿机受伤 {suffered}，第 {destroyed} 刻被毁，当时收入中断。");
                Assert.That(raid, Is.Positive);
                Assert.That(recall.Tick, Is.Zero);
                Assert.That(suffered, Is.Positive);
                Assert.That(destroyed, Is.GreaterThan(raid));
                Assert.That(mine.Income.Last().Tick, Is.EqualTo(destroyed));
                return;
            }
            var laterIncome = mine.Income.Where(x => x.Tick > released).Sum(x => x.Mass);
            var deliveries = seat.CombatDeliveries.Where(x => x.DeliveryTick > released).Select(x => x.DeliveryTick);
            TestContext.WriteLine($"采矿从第 {mine.IncomeTick} 刻开始，采矿机受伤 {suffered}，成员 {recall.Actor} 造成 {total} 点伤害。" +
                $"第 {lost} 刻来袭者阵亡，第 {released} 刻解除防守。后续收入 {laterIncome:F2}，母厂交付时间为 {string.Join("、", deliveries)}。");
            if (nearFront) TestContext.WriteLine($"回防坦克到场后发射的炮弹造成 {damage} 点伤害。");
            Assert.That(raid, Is.Positive);
            if (!nearFront)
            {
                Assert.That(departed.ContainsKey(recall.Actor), Is.False);
                Assert.That(fired.Count, Is.Positive);
                Assert.That(total, Is.Positive);
                Assert.That(advance, Is.True);
                Assert.That(released, Is.InRange(lost + 1, lost + 60));
                Assert.That(suffered, Is.Positive);
                Assert.That(lost, Is.GreaterThan(recall.Tick));
                Assert.That(resumed.Tick, Is.GreaterThan(lost));
                Assert.That(mine.Income.Last().Tick, Is.EqualTo(game.State.Tick));
                return;
            }
            Assert.That(recall.Actor, Is.InRange(5u, 7u));
            Assert.That(laterIncome, Is.Positive);
            var start = departed[recall.Actor];
            Assert.That(mine.IncomeTick, Is.InRange(1u, start.Tick));
            Assert.That(math.distance(start.Position, recall.Position), Is.GreaterThan(4));
            Assert.That(math.distance(recall.Position, site), Is.GreaterThan(math.distance(start.Position, site)));
            Assert.That(recall.Choice.Mine, Is.EqualTo(mine.Cell));
            Assert.That(recall.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
            Assert.That(recall.Written && advance, Is.True);
            Assert.That(arrived, Is.GreaterThan(recall.Tick));
            Assert.That(damage, Is.Positive);
            Assert.That(suffered, Is.Positive);
            Assert.That(lost, Is.GreaterThan(arrived));
            Assert.That(released, Is.InRange(lost + 1, lost + 60));
            Assert.That(resumed.Tick, Is.GreaterThanOrEqualTo(released));
            Assert.That(mine.Income.Last().Tick, Is.EqualTo(game.State.Tick));
            Assert.That(seat.CombatDeliveries.Any(x => x.DeliveryTick > resumed.Tick), Is.True);
        }

        [Test]
        public void UnseenShotsSendHelpToTheInjuredExtractorWithoutRevealingAShooter()
        {
            using var west = HurtFrom(32);
            using var east = HurtFrom(60);
            var site = new int2(11, 8);
            var hp = west.Manager.GetComponentData<Health>(west.Units[2]).Current;
            TestContext.WriteLine($"第 {west.State.Tick} 刻，采矿机生命值为 {hp}。两次对照中，射手分别在矿区两侧。");
            Assert.That(hp, Is.InRange(1, 139));
            Assert.That(east.Manager.GetComponentData<Health>(east.Units[2]).Current, Is.EqualTo(hp));
            Assert.That(Rows<AtlasTacticalObservation>(west), Is.Empty);
            Assert.That(Rows<AtlasTacticalObservation>(east), Is.Empty);
            CollectionAssert.AreEqual(Rows<AtlasTacticalOption>(west), Rows<AtlasTacticalOption>(east));
            CollectionAssert.AreEqual(Rows<AtlasTacticalDecision>(west), Rows<AtlasTacticalDecision>(east));
            var decision = Rows<AtlasTacticalDecision>(west).Single(x => x.Actor == 5);
            TestContext.WriteLine($"侦察车执行 {decision.Task}，原因 {decision.Reason}，指令 {decision.Command.GoalCell}。");
            Assert.That(decision.Reason, Is.EqualTo(AtlasTacticalReason.MineThreat));
            Assert.That(decision.Choice.Mine, Is.EqualTo(site));
            Assert.That(decision.Choice.Observation.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(decision.Choice.Observation.UnitId, Is.Zero);
            Assert.That(math.distance((float2)decision.Goal, site), Is.LessThanOrEqualTo(2.5f));

            static CombatTestWorld HurtFrom(float x)
            {
                var game = Fjord(new ushort[] { 113 }, 113);
                game.Place(game.Units[2], 46, 34);
                game.Place(game.Units[4], 46, 60);
                for (int i = 0; i < 14; i++) game.StepAiFull();
                StationEnemy(game, 6, new float2(x, 34));
                while (game.State.Tick < 46) game.StepAiFull();
                return game;
            }
        }

        public enum KnownDanger { None, Engineer, AntiAir, Signal, East, North }

        [TestCase(KnownDanger.None, 0)]
        [TestCase(KnownDanger.Engineer, 0)]
        [TestCase(KnownDanger.AntiAir, 0)]
        [TestCase(KnownDanger.Signal, 0)]
        [TestCase(KnownDanger.East, 5)]
        [TestCase(KnownDanger.North, 6)]
        public void OnlyRecognizedAttacksChooseAnInterceptorOnTheThreatenedSide(KnownDanger danger, int actor)
        {
            ushort opponent = danger switch
            {
                KnownDanger.Engineer => 106, KnownDanger.AntiAir => 116, _ => 111
            };
            using var game = Fjord(new ushort[] { 111, 111 }, opponent);
            game.Place(game.Units[4], 98, 110);
            game.Place(game.Units[5], 74, 134);
            for (int i = 0; i < 14; i++) game.StepAiFull();
            if (danger != KnownDanger.None)
            {
                var position = danger switch
                {
                    KnownDanger.Signal => new float2(74, 123),
                    KnownDanger.North => new float2(74, 118),
                    _ => new float2(82, 110)
                };
                StationEnemy(game, 7, position);
            }
            game.StepAiFull();
            game.StepAiFull();
            var seen = Rows<AtlasTacticalObservation>(game).SingleOrDefault();
            var candidates = Rows<AtlasTacticalOption>(game).Where(x => x.Task == AtlasTacticalTask.Defend).ToArray();
            var guards = Rows<AtlasTacticalDecision>(game).Where(x => x.Task == AtlasTacticalTask.Defend).ToArray();
            TestContext.WriteLine($"第 {game.State.Tick} 刻，{seen.Mask} {seen.Position}。" +
                string.Join("，", candidates.Select(x => $"成员 {x.Actor} {x.Reason}，预计 {x.TravelSeconds:F2} 秒")));
            if (danger == KnownDanger.Signal) Assert.That(seen.Mask, Is.EqualTo(IntelMask.Radar));
            else if (danger == KnownDanger.None) Assert.That(seen.Mask, Is.EqualTo(IntelMask.None));
            else Assert.That(seen.Mask.HasFlag(IntelMask.Optical), Is.True);
            if (actor == 0)
            {
                Assert.That(guards, Is.Empty);
                Assert.That(candidates.Any(x => x.Reason == AtlasTacticalReason.NoThreat && !x.Eligible), Is.True);
            }
            else
            {
                Assert.That(guards.Single().Actor, Is.EqualTo(actor));
                Assert.That(guards[0].Choice.Observation, Is.EqualTo(seen));
                Assert.That(candidates.Single(x => x.Actor != actor).Reason, Is.EqualTo(AtlasTacticalReason.TooLate));
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OneGunnerCoveringTwoMinesNeverCallsTwoDifferentGuards(bool operating)
        {
            using var game = Fjord(new ushort[] { 107, 111, 111 }, 115);
            game.Manager.AddBuffer<DepositSettlement>(game.Match);
            game.Place(game.Units[4], operating ? 46 : 42, 130);
            game.Place(game.Units[5], 54, 132);
            game.Place(game.Units[6], 62, 126);
            for (int i = 0; i < 14; i++) game.StepAiFull();
            var income = Rows<DepositSettlement>(game).Where(x => x.SeatIndex == 0 && x.Mass > 0).ToArray();
            Assert.That(income.Length, Is.EqualTo(operating ? 2 : 1));
            StationEnemy(game, 8, new float2(55.5f, 127.5f));
            game.StepAiFull();
            game.StepAiFull();
            var guards = Rows<AtlasTacticalDecision>(game).Where(x => x.Task == AtlasTacticalTask.Defend).ToArray();
            TestContext.WriteLine($"第 {game.State.Tick} 刻，在采矿点 {income.Length} 处。" +
                string.Join("，", guards.Select(x => $"成员 {x.Actor} 守卫 {x.Choice.Mine}")));
            Assert.That(guards.Length, Is.EqualTo(1));
            Assert.That(guards[0].Choice.Mine, Is.EqualTo(operating ? new int2(11, 32) : new int2(18, 27)));
            Assert.That(guards[0].Reason, Is.EqualTo(AtlasTacticalReason.MineThreat));
        }

        [Test]
        public void AScoutAloneCannotCoverATankRaidAndReceivesOnlyOneReinforcement()
        {
            using var game = Fjord(new ushort[] { 113, 112, 111 }, 111);
            game.Place(game.Units[3], 54, 86); // 母厂出口避开本例的待命位置。
            game.Place(game.Units[4], 78, 102);
            game.Place(game.Units[5], 62, 110);
            game.Place(game.Units[6], 82, 130);
            for (int i = 0; i < 14; i++) game.StepAiFull();
            StationEnemy(game, 8, new float2(82, 110));
            game.StepAiFull();
            game.StepAiFull();
            var guards = Rows<AtlasTacticalDecision>(game).Where(x => x.Reason == AtlasTacticalReason.MineThreat).ToArray();
            TestContext.WriteLine(string.Join("，", Rows<AtlasTacticalOption>(game)
                .Where(x => x.Task == AtlasTacticalTask.Defend)
                .Select(x => $"成员 {x.Actor} {x.Reason}，预计 {x.TravelSeconds:F2} 秒")));
            CollectionAssert.AreEqual(new uint[] { 5, 6 }, guards.Select(x => x.Actor));
            Assert.That(guards[0].Choice.TravelSeconds, Is.Zero);
            Assert.That(guards[1].Choice.TravelSeconds, Is.Positive);
            Assert.That(guards[0].Goal, Is.Not.EqualTo(guards[1].Goal));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MovingTowardTheExtractorGivesWarningBeforeTheFirstShot(bool approaching)
        {
            using var game = Fjord(new ushort[] { 111 });
            game.Place(game.Units[1], 98, 110);
            game.Place(game.Units[4], 86, 126);
            for (int i = 0; i < 14; i++) game.StepAiFull();
            game.Place(game.Units[6], 94, 110);
            game.Manager.SetComponentData(game.Units[6], new LandOrder
            {
                HasGoal = true, GoalCell = new int2(approaching ? 18 : 25, 27)
            });
            game.StepAiFull();
            game.StepAiFull();
            var seen = Rows<AtlasTacticalObservation>(game).Single();
            var decision = Rows<AtlasTacticalDecision>(game).Single();
            Assert.That(seen.Mask.HasFlag(IntelMask.Optical), Is.True);
            Assert.That(math.distance(seen.Position, game.Pose(2).Position), Is.GreaterThan(16));
            TestContext.WriteLine($"第 {seen.ObservedTick} 刻，来敌位于 {seen.Position}，速度 {seen.Velocity}。" +
                $"第 {decision.Tick} 刻，坦克执行 {decision.Task}，预计 {decision.Choice.TravelSeconds:F2} 秒抵达射程。");
            TestContext.WriteLine(string.Join("，", Rows<AtlasTacticalOption>(game)
                .Where(x => x.Task == AtlasTacticalTask.Defend)
                .Select(x => $"成员 {x.Actor} {x.Reason}，预计 {x.TravelSeconds:F2} 秒，前往 {x.Goal}")));
            Assert.That(seen.Velocity.x < 0, Is.EqualTo(approaching));
            Assert.That(decision.Reason == AtlasTacticalReason.MineThreat, Is.EqualTo(approaching));
        }

        [TestCase(114, AtlasTacticalReason.Unreachable)]
        [TestCase(111, AtlasTacticalReason.TooLate)]
        [TestCase(116, AtlasTacticalReason.Incompatible)]
        public void NoResponseWhenTheOnlyMemberCannotInterceptAnInlandRaid(int unit, AtlasTacticalReason why)
        {
            using var game = Fjord(new ushort[] { (ushort)unit });
            game.Place(game.Units[2], 46, 34);
            for (int i = 0; i < 14; i++) game.StepAiFull();
            StationEnemy(game, 6, new float2(54, 34));
            game.StepAiFull();
            game.StepAiFull();
            var choice = Rows<AtlasTacticalOption>(game).Single(x => x.Task == AtlasTacticalTask.Defend);
            var actual = Rows<AtlasTacticalDecision>(game).Single();
            TestContext.WriteLine($"第 {choice.Tick} 刻，成员 {choice.Actor} 位于 {actual.Position}，" +
                $"防守排除原因 {choice.Reason}，预计 {choice.TravelSeconds:F2} 秒，最终执行 {actual.Task}。");
            Assert.That(choice.Reason, Is.EqualTo(why));
            Assert.That(choice.Eligible, Is.False);
            Assert.That(choice.Mine, Is.EqualTo(new int2(11, 8)));
            Assert.That(actual.Task, Is.EqualTo(AtlasTacticalTask.Hold));
        }

        [Test]
        public void LosingSightReleasesTheGuardWithoutTrackingEitherHiddenDestination()
        {
            using var west = LoseContact(200);
            using var east = LoseContact(250);
            uint released = 0;
            while (west.State.Tick < 61)
            {
                west.StepAiFull();
                east.StepAiFull();
                CollectionAssert.AreEqual(Rows<AtlasTacticalObservation>(west), Rows<AtlasTacticalObservation>(east));
                CollectionAssert.AreEqual(Rows<AtlasTacticalOption>(west), Rows<AtlasTacticalOption>(east));
                CollectionAssert.AreEqual(Rows<AtlasTacticalDecision>(west), Rows<AtlasTacticalDecision>(east));
                var orders = Rows<AtlasTacticalDecision>(west);
                if (orders.Length == 0) continue;
                Assert.That(Rows<AtlasTacticalObservation>(west).All(x => x.History), Is.True);
                Assert.That(orders.Single().Task, Is.EqualTo(AtlasTacticalTask.Hold));
                if (Rows<AtlasTacticalOption>(west).Any(x => x.Reason == AtlasTacticalReason.Released &&
                    x.Actor == 5 && !x.Eligible && math.all(x.Mine == new int2(18, 27)))) released = west.State.Tick;
            }
            TestContext.WriteLine($"敌军在两处不同位置脱离目视后，均在第 {released} 刻解除守矿，至第 61 刻情报、候选和命令相同。");
            Assert.That(released, Is.EqualTo(31u));

            static CombatTestWorld LoseContact(float x)
            {
                var game = Fjord(new ushort[] { 111 });
                game.Place(game.Units[4], 78, 102);
                for (int i = 0; i < 14; i++) game.StepAiFull();
                StationEnemy(game, 6, new float2(82, 110));
                game.StepAiFull();
                game.StepAiFull();
                Assert.That(Rows<AtlasTacticalDecision>(game).Single().Reason, Is.EqualTo(AtlasTacticalReason.MineThreat));
                StationEnemy(game, 6, new float2(x, 200));
                return game;
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ClearingTheFactoryExitCanPutAReinforcementOutsideTheDeadline(bool scout)
        {
            using var game = Fjord(scout ? new ushort[] { 113, 112, 111 } : new ushort[] { 111, 112, 116 });
            game.Place(game.Units[4], 78, 102);
            game.Place(game.Units[5], 62, 110);
            game.Place(game.Units[6], scout ? 82 : 74, scout ? 130 : 114);
            game.StepAiFull();
            var first = Rows<AtlasTacticalDecision>(game).Single(x => x.Actor == 6);
            Assert.That(first.Task, Is.EqualTo(AtlasTacticalTask.Hold));
            Assert.That(first.Command.GoalCell, Is.Not.EqualTo(new int2(15, 27)));
            while (game.State.Tick < 14) game.StepAiFull();
            StationEnemy(game, 8, new float2(82, 110));
            game.StepAiFull();
            game.StepAiFull();
            var choices = Rows<AtlasTacticalOption>(game).Where(x => x.Task == AtlasTacticalTask.Defend).ToArray();
            var delayed = choices.Single(x => x.Actor == 6);
            TestContext.WriteLine($"原母厂出口旁，第 1 刻成员 6 从 {first.Position} 让至 {first.Command.GoalCell}。" +
                $"第 16 刻位于 {game.Pose(5).Position}，预计 {delayed.TravelSeconds:F2} 秒才进入射程。" +
                string.Join("，", choices.Select(x => $"成员 {x.Actor} {x.Reason}")));
            Assert.That(delayed.Reason, Is.EqualTo(AtlasTacticalReason.TooLate));
            Assert.That(delayed.Eligible, Is.False);
            Assert.That(choices.Single(x => x.Actor == 7).Reason,
                Is.EqualTo(scout ? AtlasTacticalReason.TooLate : AtlasTacticalReason.Incompatible));
            Assert.That(Rows<AtlasTacticalDecision>(game).Single(x => x.Task == AtlasTacticalTask.Defend).Actor, Is.EqualTo(5u));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OriginalFactoryExitDelaysTheInitialTanksAndLeavesOneToDefend(bool nearFront)
        {
            using var game = Fjord(new ushort[] { 111, 111, 111, 113 }, 113, front: nearFront ? (ushort)118 : (ushort)111);
            game.Place(game.Units[2], 46, 130);
            game.Place(game.Units[7], 54, 126);
            StationEnemy(game, 10, new float2(54, nearFront ? 166 : 182));
            using var export = new AtlasEncounterExport(nearFront ? "105-exit-near" : "105-exit-far");
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            export.Sample(game.Manager, game.Match);
            AtlasTacticalDecision[] wave = null;
            uint raid = 0, killed = 0, guard = 0;
            while (!game.State.Finished && game.State.Tick < 1000)
            {
                if (raid == 0 && wave != null && game.State.Tick % 15 == 14 && game.State.Tick - wave[0].Tick > 40)
                {
                    raid = game.State.Tick + 1;
                    StationEnemy(game, 9, new float2(46, 128));
                }
                game.StepAiFull();
                observer.Observe(game.Manager, game.Match);
                export.Sample(game.Manager, game.Match);
                var tasks = Rows<AtlasTacticalDecision>(game);
                var advancing = tasks.Where(x => x.Task == AtlasTacticalTask.Advance).ToArray();
                if (wave == null && advancing.Length > 0)
                {
                    wave = advancing;
                    TestContext.WriteLine($"第 {wave[0].Tick} 刻，首轮出发成员为 {string.Join("、", wave.Select(x => x.Actor))}。");
                    Assert.That(wave.Length, Is.EqualTo(2));
                    Assert.That(wave.Count(x => x.Actor is 5 or 6 or 7), Is.EqualTo(1));
                }
                if (raid != 0 && game.State.Tick == raid + 1)
                {
                    var recall = tasks.Single(x => x.Reason == AtlasTacticalReason.MineThreat);
                    guard = recall.Actor;
                    TestContext.WriteLine($"第 {recall.Tick} 刻，成员 {guard} 留守，另有 {advancing.Length} 名成员继续前进。");
                    Assert.That(guard, Is.InRange(5u, 7u));
                    Assert.That(advancing.Select(x => x.Actor), Is.EquivalentTo(wave.Select(x => x.Actor)));
                    Assert.That(advancing.All(x => math.distance(x.Position, wave.Single(w => w.Actor == x.Actor).Position) > 4), Is.True);
                }
                if (Rows<BattlefieldLoss>(game).Any(x => x.SimId == 10)) killed = game.State.Tick;
                if (killed > 0 && game.State.Tick > killed + 30) break;
            }
            TestContext.WriteLine($"第 {raid} 刻来敌，第 {killed} 刻来敌被击毁。");
            Assert.That(raid, Is.Positive);
            Assert.That(guard, Is.Positive);
            Assert.That(killed, Is.GreaterThan(raid));
            Assert.That(observer.Seats[0].Mines.Single(x => x.SimId == 3).Income.Last().Tick, Is.EqualTo(game.State.Tick));
        }
    }
}

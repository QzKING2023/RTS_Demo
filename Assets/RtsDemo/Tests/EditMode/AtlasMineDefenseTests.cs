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
        static CombatTestWorld Fjord(ushort[] mobile, ushort raider = 111)
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            var home = new ushort[] { 101, 106, 107, 108 }.Concat(mobile).ToArray();
            var game = new CombatTestWorld(config.BuildMap(), new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 13, 27, home),
                CombatTestWorld.Funded(4, 70, 32, 101, raider)
            }});
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            game.Place(game.Units[2], 74, 110);
            for (int i = game.Units.Length - 2; i < game.Units.Length; i++)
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

        [Test]
        public void GuardInRangeCoversWorkingMineWithoutPullingTheOtherVehicles()
        {
            using var game = Fjord(new ushort[] { 111, 112, 116 });
            game.Manager.AddBuffer<DepositSettlement>(game.Match);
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
                // The opponent only enters after the scout has actually moved out.
                // Place it on the near side, inside the extractor's optical range.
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
    }
}

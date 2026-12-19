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
    public class AtlasManeuverTests
    {
        static CombatTestWorld Fjord(bool entrenched = true, bool exposed = false)
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            var game = new CombatTestWorld(config.BuildMap(), new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 13, 27, 101, 111, 111, 113),
                    CombatTestWorld.Funded(4, 70, 32, entrenched
                        ? new ushort[] { 101, exposed ? (ushort)111 : (ushort)118, 118, 118, 118, 118, 113 }
                        : new ushort[] { 101, 111, 111, 111, 111, 111, 113 })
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
            var team = new Dictionary<uint, AtlasTacticalDecision>();
            var losses = new HashSet<int>();
            var earliest = new Dictionary<float2, float>();
            bool weakened = false;
            uint continued = 0, suspended = 0;
            while (game.State.Tick < 4400 && !game.State.Finished)
            {
                game.StepAiFull();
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
        public void SustainedPressureWithoutAdvanceBreaksOffEvenBeforeTheFirstCasualty()
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            using var game = new CombatTestWorld(config.BuildMap(), new MatchSetup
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
            uint started = 0, recalled = 0, lastApproach = 0;
            float closest = float.PositiveInfinity;
            var returns = new HashSet<uint>();
            int losses = 0;
            while (game.State.Tick < 3800 && !game.State.Finished)
            {
                game.StepAiFull();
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
        public void SecondLossAtTheSamePassLeadsToAReconnoitredCrossingAndDamageFromTheOtherBank()
        {
            using var game = Fjord();
            using var export = new AtlasEncounterExport("107-flank");
            var ledger = new AtlasSettlementObserver();
            ledger.Attach(game.Manager, game.Match);
            var orders = new Dictionary<uint, AtlasTacticalDecision>();
            var tracked = new Dictionary<uint, Entity>();
            var positions = new Dictionary<uint, float2>();
            var west = new Dictionary<uint, int>();
            var east = new Dictionary<uint, uint>();
            var fallen = new Dictionary<int, uint>();
            var launches = new Dictionary<uint, ProjectileEvidence>();
            ProjectileEvidence hit = default;
            uint stopped = 0, patrol = 0, checkedAt = 0, departed = 0, scouted = 0;
            int route = 0;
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
                            checkedAt = tick;
                            route = order.Choice.Route;
                        }
                    }
                    if (stopped != 0 && departed == 0)
                        Assert.That(order.Task, Is.Not.EqualTo(AtlasTacticalTask.Advance), "侧路尚未探明，不能继续沿原路增兵");
                    if (order.Task == AtlasTacticalTask.Flank && departed == 0)
                    {
                        departed = tick;
                        Assert.That(checkedAt, Is.Positive);
                        Assert.That(order.Choice.Route, Is.EqualTo(route));
                        Assert.That(order.Command.HasGoal, Is.True);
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
            Assert.That(retreated && compared, Is.True);
            Assert.That(scouted, Is.GreaterThan(patrol));
            Assert.That(checkedAt, Is.GreaterThan(patrol));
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

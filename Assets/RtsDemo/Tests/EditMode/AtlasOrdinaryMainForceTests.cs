using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasOrdinaryMainForceTests
    {
        [Test]
        public void BothFjordSeatsScoutAssembleAdvanceAndDealDamage([Values(42u, 20261218u)] uint seed)
        {
            var config = AtlasOpeningFixture.Config(1, seed, AtlasOpeningVersion.Encounters);
            using var game = new SpectatorEntryFixture(config);
            var manager = game.Manager;
            var match = game.Match;
            AtlasEncounterExport.Attach(manager, match);
            var ledger = new AtlasSettlementObserver();
            ledger.Attach(manager, match);
            using var activity = new AtlasFactoryActivity(manager, match);
            var roles = new Dictionary<uint, TacticalRole>();
            var orders = new List<AtlasTacticalDecision>();
            var contacts = new List<AtlasTacticalObservation>();
            var shots = new List<ProjectileEvidence>();
            var losses = new List<(uint tick, BattlefieldLoss loss)>();
            while (game.State.Tick < 14400 && !game.State.Finished)
            {
                game.Step();
                ledger.Observe(manager, match);
                activity.Observe();
                foreach (var row in manager.GetBuffer<ProductionDelivery>(match, true))
                    roles[row.SimId] = manager.GetComponentData<UnitIdentity>(row.Unit).Role;
                foreach (var d in manager.GetBuffer<AtlasTacticalDecision>(match, true)) orders.Add(d);
                foreach (var c in manager.GetBuffer<AtlasTacticalObservation>(match, true)) contacts.Add(c);
                foreach (var s in manager.GetBuffer<ProjectileEvidence>(match, true)) shots.Add(s);
                foreach (var l in manager.GetBuffer<BattlefieldLoss>(match, true)) losses.Add((game.State.Tick, l));
            }

            using var maps = manager.CreateEntityQuery(typeof(RtsDemo.Map.MapBlueprintSingleton));
            float cell = maps.GetSingleton<RtsDemo.Map.MapBlueprintSingleton>().Blueprint.Value.CellSize;
            foreach (byte seat in config.GetAiControlledSeatIndices())
            {
                var decisions = orders.Where(d => d.Seat == seat).ToArray();
                var timeline = ledger.Seats[seat];
                var scout = decisions.FirstOrDefault(d => d.Task == AtlasTacticalTask.Scout &&
                    roles[d.Actor] == TacticalRole.ReconSensor);
                var scouting = decisions.FirstOrDefault(d => d.Actor == scout.Actor &&
                    math.distance(d.Position, scout.Position) >= 8 * cell);
                var contact = contacts.FirstOrDefault(c => c.Seat == seat && !c.History);
                var visual = contacts.FirstOrDefault(c => c.Seat == seat && !c.History && c.Mask.HasFlag(IntelMask.Optical));
                TestContext.WriteLine($"天狼星峡湾，种子 {seed}，席位 {seat}，观察至第 {game.State.Tick} 刻。" +
                    $"侦察成员 {scout.Actor} 在第 {scout.Tick} 刻出发，第 {scouting.Tick} 刻到达 {scouting.Position}，" +
                    $"首次探测在第 {contact.ObservedTick} 刻，首次目视在第 {visual.ObservedTick} 刻。" +
                    $"共交付 {timeline.CombatDeliveries.Count} 名作战单位，损失 {losses.Count(x => x.loss.Seat == seat)} 名单位。");
                activity.Write(config, -1, seat);
                foreach (var group in decisions.GroupBy(d => d.Task))
                    TestContext.WriteLine($"{group.Key} 从第 {group.First().Tick} 刻到第 {group.Last().Tick} 刻，" +
                        $"涉及 {group.Select(x => x.Actor).Distinct().Count()} 名成员。");
                foreach (var d in decisions.Where(d => d.Tick % 900 == 1).GroupBy(d => d.Tick))
                    TestContext.WriteLine($"第 {d.Key} 刻，" + string.Join("，", d.Take(5).Select(x =>
                        $"{x.Actor} {x.Task} {x.Reason} 从 {x.Position} 去 {x.Goal} 实际命令 {x.Command.GoalCell}")));
            }

            foreach (byte seat in config.GetAiControlledSeatIndices())
            {
                var decisions = orders.Where(d => d.Seat == seat).ToArray();
                var scout = decisions.First(d => d.Task == AtlasTacticalTask.Scout &&
                    roles[d.Actor] == TacticalRole.ReconSensor);
                Assert.That(decisions.Any(d => d.Actor == scout.Actor && math.distance(d.Position, scout.Position) >= 8 * cell), Is.True);
                var first = decisions.FirstOrDefault(d => d.Task == AtlasTacticalTask.Advance);
                Assert.That(first.Tick, Is.Positive, $"席位 {seat} 缺少成队出击");
                var together = decisions.Where(d => d.Task == AtlasTacticalTask.Advance &&
                    d.Tick == first.Tick && d.Choice.Wave == first.Choice.Wave).ToArray();
                Assert.That(first.Choice.Wave, Is.Positive);
                Assert.That(together.Select(x => x.Actor).Distinct().Count(), Is.GreaterThanOrEqualTo(2));
                var posts = new HashSet<int2>();
                foreach (var d in together)
                {
                    var prior = decisions.Last(x => x.Actor == d.Actor && x.Tick < d.Tick);
                    Assert.That(roles[d.Actor], Is.Not.EqualTo(TacticalRole.ReconSensor));
                    Assert.That(prior.Task, Is.EqualTo(AtlasTacticalTask.Assemble));
                    Assert.That((int2)math.floor(d.Position / cell), Is.EqualTo(prior.Goal));
                    Assert.That(posts.Add(prior.Goal), Is.True);
                    TestContext.WriteLine($"第 {first.Tick} 刻，席位 {seat} 的成员 {d.Actor} 已抵达 {prior.Goal}，" +
                        $"实际位置为 {d.Position}，随后第 {first.Choice.Wave} 轮前进，计划到 {d.Goal}，命令到 {d.Command.GoalCell}。");
                }
                var advances = decisions.Where(d => d.Task == AtlasTacticalTask.Advance)
                    .GroupBy(d => d.Actor).ToDictionary(g => g.Key, g => g.First());
                var launches = shots.Where(s => s.Seat == seat && s.Kind == ProjectileEvent.Launch &&
                    advances.TryGetValue(s.Source, out var start) && start.Tick < s.Tick &&
                    math.distance(start.Position, s.Origin) > cell).ToDictionary(s => s.Shot);
                var hit = shots.FirstOrDefault(s => s.Kind == ProjectileEvent.Hit && s.Damage > 0 &&
                    launches.ContainsKey(s.Shot));
                Assert.That(hit.Damage, Is.Positive, $"席位 {seat} 未见推进成员命中");
                TestContext.WriteLine($"成员 {hit.Source} 在第 {launches[hit.Shot].Tick} 刻发射炮弹 {hit.Shot}，" +
                    $"第 {hit.Tick} 刻在 {hit.Position} 命中 {hit.Target}，实际扣血 {hit.Damage}。");
                Assert.That(ledger.Seats[seat].CombatDeliveries.Count, Is.GreaterThan(2));
                Assert.That(activity.LongestUnexplained(seat), Is.LessThan(450u));
                foreach (var member in decisions.GroupBy(d => d.Actor))
                {
                    uint waiting = 0;
                    foreach (var d in member)
                    {
                        if (d.Task != AtlasTacticalTask.Regroup || math.distance(d.Position,
                            ((float2)d.Goal + .5f) * cell) > cell * 1.5f) waiting = 0;
                        else if (waiting == 0) waiting = d.Tick;
                        else Assert.That(d.Tick - waiting, Is.LessThan(450u),
                            $"席位 {seat} 的成员 {d.Actor} 从第 {waiting} 刻起已在重整位置附近，却一直无法结束重整。");
                    }
                }
            }
        }
    }
}

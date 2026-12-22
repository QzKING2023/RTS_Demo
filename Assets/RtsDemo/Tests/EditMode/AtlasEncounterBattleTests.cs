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
using static System.FormattableString;

namespace RtsDemo.Tests
{
    public class AtlasEncounterBattleTests
    {
        const int Limit = 480 * MatchState.TickRate;

        [Test, Timeout(1800000)]
        public void BothArmiesFightAndResupplyOnTheOriginalFjord([Values(42u, 20261218u)] uint seed)
        {
            var config = AtlasOpeningFixture.Config(1, seed, AtlasOpeningVersion.Encounters);
            var live = new AtlasSettlementObserver();
            var expected = new List<TickDigest>();
            var battle = new Battle();
            MatchState end;
            using (var game = new SpectatorEntryFixture(config))
            {
                var manager = game.Manager;
                var match = game.Match;
                live.Attach(manager, match);
                AtlasEncounterExport.Attach(manager, match);
                using var export = new AtlasEncounterExport($"fjord-{seed}");
                using var activity = new AtlasFactoryActivity(manager, match);
                export.Sample(manager, match);
                while (game.State.Tick < Limit && !game.State.Finished)
                {
                    game.Step();
                    live.Observe(manager, match);
                    if (game.State.Tick == 180 * MatchState.TickRate)
                        foreach (byte index in config.GetAiControlledSeatIndices())
                            new AtlasReinforcementEvidence(live, index, beforeDamage: false).CheckSettlement();
                    activity.Observe();
                    battle.Observe(manager, match);
                    export.Sample(manager, match);
                    expected.Add(TickDigest.CaptureBattle(manager, match));
                }
                end = game.State;
                using var maps = manager.CreateEntityQuery(typeof(RtsDemo.Map.MapBlueprintSingleton));
                var blueprint = maps.GetSingleton<RtsDemo.Map.MapBlueprintSingleton>().Blueprint;
                ref var map = ref blueprint.Value;
                float cell = map.CellSize;
                var centers = new float2[map.MassDeposits.Length];
                for (int i = 0; i < centers.Length; i++)
                    centers[i] = ((float2)map.MassDeposits[i] + .5f) * cell;
                foreach (var seat in config.GetAiControlledSeatIndices())
                    battle.Check(seed, seat, end, live.Seats[seat], activity.LongestUnexplained(seat), centers, cell);
                Assert.That(battle.MineHit, Is.True, "需要有一方在公开矿区附近造成伤害");
            }

            var replay = new AtlasSettlementObserver();
            var actual = AtlasOpeningFixture.ObserveFixedBatch(config, Limit, replay, end.Finished,
                AtlasEncounterExport.Attach, TickDigest.CaptureBattle);
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            CollectionAssert.AreEqual(live.RejectedCommands, replay.RejectedCommands);
            foreach (var seat in config.GetAiControlledSeatIndices())
            {
                AtlasReinforcementParityTests.CheckEvidence(live.Seats[seat], replay.Seats[seat]);
                AtlasStorageAudit.Check(live.Seats[seat]);
                new AtlasReinforcementEvidence(live, seat, beforeDamage: false).CheckPayments();
            }
            TestContext.WriteLine($"fjordReplay,{seed},{end.Tick},{end.Finished},{end.WinningTeam},{actual.Count}");
        }

        sealed class Battle
        {
            readonly List<AtlasTacticalDecision> orders = new();
            readonly List<AtlasTacticalObservation> contacts = new();
            readonly List<ProjectileEvidence> shots = new();
            readonly List<(uint Tick, BattlefieldLoss Loss)> losses = new();
            readonly HashSet<uint> assigned = new();
            readonly Dictionary<uint, AtlasTacticalDecision> duty = new();
            readonly HashSet<uint> attacks = new();
            internal bool MineHit { get; private set; }

            public void Observe(EntityManager manager, Entity match)
            {
                var state = manager.GetComponentData<MatchState>(match);
                assigned.Clear();
                foreach (var d in manager.GetBuffer<AtlasTacticalDecision>(match, true))
                {
                    if (d.Tick != state.Tick || !assigned.Add(d.Actor) || !d.Choice.Eligible || !d.Command.HasGoal ||
                        d.Written == d.Previous.Equals(d.Command))
                        Assert.Fail($"Invalid dispatch at {state.Tick} for actor {d.Actor}.");
                    orders.Add(d);
                    duty[d.Actor] = d;
                }
                foreach (var a in manager.GetBuffer<AtlasTacticalObservation>(match, true))
                {
                    if (a.ObservedTick >= state.Tick || a.Tick != state.Tick || a.Mask == IntelMask.None ||
                        (a.History || (a.Mask & IntelMask.Optical) == 0) && (a.Health != 0 || a.UnitId != 0 || a.Elevation != 0) ||
                        a.History && math.any(a.Velocity != 0))
                        Assert.Fail($"Invalid observation at {state.Tick} for seat {a.Seat}.");
                    contacts.Add(a);
                }
                foreach (var e in manager.GetBuffer<ProjectileEvidence>(match, true))
                {
                    if (e.Kind == ProjectileEvent.Launch && e.Contact == IntelMask.None)
                        Assert.Fail($"Unobserved shot {e.Shot} at {state.Tick}.");
                    if (e.Kind == ProjectileEvent.Launch && duty.TryGetValue(e.Source, out var task) &&
                        task.Task == AtlasTacticalTask.Advance && task.Seat == e.Seat)
                        attacks.Add(e.Shot);
                    shots.Add(e);
                }
                foreach (var loss in manager.GetBuffer<BattlefieldLoss>(match, true)) losses.Add((state.Tick, loss));
            }


            public void Check(uint seed, byte seat, MatchState end, AtlasSeatTimeline economy,
                uint idle, float2[] deposits, float cell)
            {
                var team = orders.Where(d => d.Seat == seat).ToArray();
                var firstScout = team.FirstOrDefault(d => d.Task == AtlasTacticalTask.Scout && d.Written);
                var firstContact = contacts.FirstOrDefault(a => a.Seat == seat && !a.History);
                int departed = team.Where(d => d.Task == AtlasTacticalTask.Advance && d.Written)
                    .Select(d => d.Actor).Distinct().Count();
                var firstLoss = losses.FirstOrDefault(l => l.Loss.Seat == seat && team.Any(d => d.Actor == l.Loss.SimId));
                var replacement = economy.CombatDeliveries.FirstOrDefault(o => o.AcceptedTick > firstLoss.Tick &&
                    o.Payments.Any(p => p.Mass > 0) && team.Any(d => d.Actor == o.UnitSimId && d.Tick > o.DeliveryTick));
                var launches = shots.Where(e => e.Seat == seat && e.Kind == ProjectileEvent.Launch).ToDictionary(e => e.Shot);
                var hits = shots.Where(e => e.Seat == seat && e.Kind == ProjectileEvent.Hit && e.Damage > 0).ToArray();
                // 以开火时的任务判定归属，弹丸飞行期间单位可能已经改为搜索或回防。
                var assault = hits.FirstOrDefault(h => attacks.Contains(h.Shot));
                launches.TryGetValue(assault.Shot, out var fired);
                var mine = hits.FirstOrDefault(h => deposits.Any(m => math.distance(m, h.Position) <= 5 * cell));
                MineHit |= mine.Tick > 0;
                string label = $"seed={seed} seat={seat}";
                TestContext.WriteLine("fjordHeader,seed,seat,end,finished,scout,contact,departures,hit,shot,attacker,mineHit,mineShot," +
                    "launches,hits,damage,mobileLoss,lostActor,replacementOrder,ordered,delivered,product,deliveries,idle,hitLaunch");
                TestContext.WriteLine(Invariant(
                    $"fjord,{seed},{seat},{end.Tick},{end.Finished},{firstScout.Tick},{firstContact.ObservedTick},{departed},{assault.Tick},{assault.Shot},{assault.Source},{mine.Tick},{mine.Shot},{launches.Count},{hits.Length},{hits.Sum(h => (double)h.Damage):R},{firstLoss.Tick},{firstLoss.Loss.SimId},{replacement?.Order.Id},{replacement?.AcceptedTick},{replacement?.DeliveryTick},{replacement?.UnitSimId},{economy.CombatDeliveries.Count},{idle},{fired.Tick}"));
                foreach (var g in team.GroupBy(d => (d.Task, d.Reason)))
                    TestContext.WriteLine($"{label} {g.Key.Task} {g.Key.Reason} first={g.First().Tick} orders={g.Count(d => d.Written)} actors={g.Select(d => d.Actor).Distinct().Count()}");
                Assert.That(firstScout.Tick, Is.Positive, label + " scout");
                Assert.That(team.Any(d => d.Actor == firstScout.Actor && d.Tick > firstScout.Tick &&
                    math.distance(d.Position, firstScout.Position) >= 16), Is.True, label + " outward scouting");
                Assert.That(firstContact.Tick, Is.Positive, label + " contact");
                Assert.That(departed, Is.Positive, label + " attack order");
                Assert.That(assault.Tick, Is.Positive, label + " hit by an attacker on the same sortie");
                Assert.That(firstLoss.Tick, Is.Positive, label + " actual mobile loss");
                Assert.That(replacement, Is.Not.Null, label + " funded and deployed after loss");
                Assert.That(idle, Is.LessThan(450u), label + " unexplained factory idle");
            }
        }
    }
}

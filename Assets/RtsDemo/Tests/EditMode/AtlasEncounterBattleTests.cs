using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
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
                var discoveries = manager.GetBuffer<AiDoctrineEvent>(match, true).AsNativeArray().ToArray()
                    .Where(e => e.EventKind == AiEventKind.DepositDiscovered).ToArray();
                using var maps = manager.CreateEntityQuery(typeof(RtsDemo.Map.MapBlueprintSingleton));
                float cell = maps.GetSingleton<RtsDemo.Map.MapBlueprintSingleton>().Blueprint.Value.CellSize;
                foreach (var seat in config.GetAiControlledSeatIndices())
                    battle.Check(seed, seat, end, live.Seats[seat], activity.LongestUnexplained(seat), discoveries, cell);
                Assert.That(battle.MineHit, Is.True, "需要有一方在本队已发现的矿区附近造成伤害");
                Assert.That(battle.Regrouped, Is.True, "需要有一方根据前线变化实际下令重整");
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
            readonly Dictionary<uint, UnitIdentity> roster = new();
            readonly HashSet<uint> assigned = new();
            readonly Dictionary<uint, AtlasTacticalDecision> duty = new();
            readonly Dictionary<uint, int> attackingWave = new();
            internal bool MineHit { get; private set; }
            internal bool Regrouped { get; private set; }
            uint nextId;

            public void Observe(EntityManager manager, Entity match)
            {
                var state = manager.GetComponentData<MatchState>(match);
                if (state.NextSimId != nextId)
                {
                    using var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(SimId));
                    using var units = query.ToEntityArray(Allocator.Temp);
                    foreach (var unit in units)
                        roster[manager.GetComponentData<SimId>(unit).Value] = manager.GetComponentData<UnitIdentity>(unit);
                    nextId = state.NextSimId;
                }
                assigned.Clear();
                foreach (var d in manager.GetBuffer<AtlasTacticalDecision>(match, true))
                {
                    if (d.Tick != state.Tick || !assigned.Add(d.Actor) || !d.Choice.Eligible || !d.Command.HasGoal ||
                        d.Written == d.Previous.Equals(d.Command))
                        Assert.Fail($"Invalid dispatch at {state.Tick} for actor {d.Actor}.");
                    orders.Add(d);
                    duty[d.Actor] = d;
                    if (d.Task == AtlasTacticalTask.Regroup && d.Written) Regrouped = true;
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
                        task.Task == AtlasTacticalTask.Advance)
                        attackingWave.Add(e.Shot, task.Choice.Wave);
                    shots.Add(e);
                }
                foreach (var loss in manager.GetBuffer<BattlefieldLoss>(match, true)) losses.Add((state.Tick, loss));
            }

            bool Scout(uint id) => roster[id].Role == TacticalRole.ReconSensor;

            public void Check(uint seed, byte seat, MatchState end, AtlasSeatTimeline economy,
                uint idle, AiDoctrineEvent[] deposits, float cell)
            {
                var team = orders.Where(d => d.Seat == seat).ToArray();
                var firstScout = team.FirstOrDefault(d => d.Task == AtlasTacticalTask.Scout && d.Written && Scout(d.Actor));
                var firstContact = contacts.FirstOrDefault(a => a.Seat == seat && !a.History);
                var main = team.Where(d => !Scout(d.Actor)).ToArray();
                var advance = Departures(main, cell);
                int departed = advance.Keys.Select(k => k.actor).Distinct().Count();
                var firstLoss = losses.FirstOrDefault(l => l.Loss.Seat == seat && team.Any(d => d.Actor == l.Loss.SimId));
                var replacement = economy.CombatDeliveries.FirstOrDefault(o => o.AcceptedTick > firstLoss.Tick &&
                    o.Payments.Any(p => p.Mass > 0) && team.Any(d => d.Actor == o.UnitSimId && d.Tick > o.DeliveryTick));
                var launches = shots.Where(e => e.Seat == seat && e.Kind == ProjectileEvent.Launch).ToDictionary(e => e.Shot);
                var hits = shots.Where(e => e.Seat == seat && e.Kind == ProjectileEvent.Hit && e.Damage > 0).ToArray();
                // A former attacker can be guarding a mine when it fires.
                // Credit a wave only for its own members' shots on that mission.
                var assault = hits.FirstOrDefault(h => attackingWave.TryGetValue(h.Shot, out int wave) &&
                    advance.TryGetValue((h.Source, wave), out var start) && launches[h.Shot].Tick > start.Tick &&
                    math.distance(h.Origin, start.Position) >= 2 * cell);
                attackingWave.TryGetValue(assault.Shot, out int assaultWave);
                launches.TryGetValue(assault.Shot, out var fired);
                var mine = hits.FirstOrDefault(h => deposits.Any(m => m.SeatIndex == seat && m.Tick <= launches[h.Shot].Tick &&
                    math.distance(m.Position, h.Position) <= 5 * cell));
                MineHit |= mine.Tick > 0;
                var recall = main.FirstOrDefault(d => d.Task == AtlasTacticalTask.Defend && d.Reason == AtlasTacticalReason.MineThreat);
                var retreat = main.FirstOrDefault(d => d.Task == AtlasTacticalTask.Regroup);
                var probe = team.FirstOrDefault(d => d.Task == AtlasTacticalTask.ScoutRoute);
                var flank = main.FirstOrDefault(d => d.Task == AtlasTacticalTask.Flank);
                string label = $"seed={seed} seat={seat}";
                TestContext.WriteLine("fjordHeader,seed,seat,end,finished,scout,contact,departures,hit,shot,attacker,mineHit,mineShot," +
                    "mineDefense,regroup,routeScout,flank,launches,hits,damage,mobileLoss,lostActor,replacementOrder,ordered,delivered,product,deliveries,idle,hitWave,hitLaunch");
                TestContext.WriteLine(Invariant(
                    $"fjord,{seed},{seat},{end.Tick},{end.Finished},{firstScout.Tick},{firstContact.ObservedTick},{departed},{assault.Tick},{assault.Shot},{assault.Source},{mine.Tick},{mine.Shot},{recall.Tick},{retreat.Tick},{probe.Tick},{flank.Tick},{launches.Count},{hits.Length},{hits.Sum(h => (double)h.Damage):R},{firstLoss.Tick},{firstLoss.Loss.SimId},{replacement?.Order.Id},{replacement?.AcceptedTick},{replacement?.DeliveryTick},{replacement?.UnitSimId},{economy.CombatDeliveries.Count},{idle},{assaultWave},{fired.Tick}"));
                foreach (var g in team.GroupBy(d => (d.Task, d.Reason)))
                    TestContext.WriteLine($"{label} {g.Key.Task} {g.Key.Reason} first={g.First().Tick} orders={g.Count(d => d.Written)} actors={g.Select(d => d.Actor).Distinct().Count()}");
                Assert.That(firstScout.Tick, Is.Positive, label + " scout");
                Assert.That(team.Any(d => d.Actor == firstScout.Actor && d.Tick > firstScout.Tick &&
                    math.distance(d.Position, firstScout.Position) >= 16), Is.True, label + " outward scouting");
                Assert.That(firstContact.Tick, Is.Positive, label + " contact");
                Assert.That(departed, Is.GreaterThanOrEqualTo(2), label + " departure from rally");
                Assert.That(assault.Tick, Is.Positive, label + " hit by an attacker on the same sortie");
                Assert.That(firstLoss.Tick, Is.Positive, label + " actual mobile loss");
                Assert.That(replacement, Is.Not.Null, label + " funded and deployed after loss");
                Assert.That(idle, Is.LessThan(450u), label + " unexplained factory idle");
            }

            // Two different members must leave two occupied rally positions together.
            // Measure from the last assembly orders, not an AI readiness flag.
            static Dictionary<(uint actor, int wave), AtlasTacticalDecision> Departures(
                IEnumerable<AtlasTacticalDecision> team, float cell)
            {
                var prior = new Dictionary<uint, AtlasTacticalDecision>();
                var result = new Dictionary<(uint, int), AtlasTacticalDecision>();
                foreach (var tick in team.GroupBy(d => d.Tick))
                {
                    var leaving = new List<AtlasTacticalDecision>();
                    foreach (var d in tick)
                    {
                        if (d.Task != AtlasTacticalTask.Advance || !prior.TryGetValue(d.Actor, out var post) ||
                            post.Task != AtlasTacticalTask.Assemble || d.Tick - post.Tick > 60) continue;
                        if (math.all((int2)math.floor(d.Position / cell) == post.Goal)) leaving.Add(d);
                    }
                    foreach (var d in leaving)
                        if (leaving.Any(p => d.Actor != p.Actor && d.Choice.Wave == p.Choice.Wave &&
                            !prior[d.Actor].Goal.Equals(prior[p.Actor].Goal) &&
                            math.distance(d.Position, p.Position) is >= 1 and <= 20))
                            result.TryAdd((d.Actor, d.Choice.Wave), d);
                    foreach (var d in tick) prior[d.Actor] = d;
                }
                return result;
            }
        }
    }
}

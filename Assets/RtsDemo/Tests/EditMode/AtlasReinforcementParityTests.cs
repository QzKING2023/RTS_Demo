using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;

namespace RtsDemo.Tests
{
    public class AtlasReinforcementParityTests
    {
        [Test, Timeout(1200000)]
        public void OrdinaryBattleMatchesFixedBatchUntilLimitOrVictory(
            [Values(1, 2, 3, 4)] int size, [Values(42u, 20261218u)] uint seed,
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            const int limit = 180 * MatchState.TickRate;
            var config = AtlasOpeningFixture.Config(size, seed, opening);
            var live = new AtlasSettlementObserver();
            var expected = new List<TickDigest>();
            MatchState end;
            using (var game = new SpectatorEntryFixture(config))
            {
                live.Attach(game.Manager, game.Match);
                using var activity = new AtlasFactoryActivity(game.Manager, game.Match);
                while (game.State.Tick < limit && !game.State.Finished)
                {
                    game.Step();
                    live.Observe(game.Manager, game.Match);
                    activity.Observe();
                    expected.Add(TickDigest.Capture(game.Manager, game.Match));
                }
                end = game.State;
                foreach (byte index in config.GetAiControlledSeatIndices())
                {
                    var evidence = new AtlasReinforcementEvidence(live, index, beforeDamage: false);
                    evidence.Write(config, -1, end);
                    activity.Write(config, -1, index);
                    evidence.CheckSettlement();
                    if (opening == AtlasOpeningVersion.Encounters)
                    {
                        string seat = $"{config.MapPreset} seed={seed} seat={index}";
                        Assert.That(live.Seats[index].FirstIncomeTick, Is.InRange(1u, 1800u), seat);
                        Assert.That(evidence.Second, Is.Not.Null, seat);
                        Assert.That(evidence.Proof.Minimum, Is.GreaterThan(.1), seat);
                        Assert.That(activity.LongestUnexplained(index), Is.LessThan(450u), seat);
                    }
                }
            }

            var replay = new AtlasSettlementObserver();
            var actual = AtlasOpeningFixture.ObserveFixedBatch(config, limit, replay, end.Finished);

            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            CollectionAssert.AreEqual(live.RejectedCommands, replay.RejectedCommands);
            foreach (byte index in config.GetAiControlledSeatIndices())
                CheckEvidence(live.Seats[index], replay.Seats[index]);
        }

        internal static void CheckDecisions(AtlasSeatTimeline live, AtlasSeatTimeline replay)
        {
            Assert.That(replay.Decisions.Count, Is.EqualTo(live.Decisions.Count));
            for (int i = 0; i < live.Decisions.Count; i++)
            {
                var a = live.Decisions[i];
                var b = replay.Decisions[i];
                string label = $"Seat {a.Decision.Seat} tick {a.Decision.Tick} factory {a.Decision.Factory}";
                Assert.That(b.Decision, Is.EqualTo(a.Decision), label);
                CollectionAssert.AreEqual(a.Candidates, b.Candidates, label);
                CollectionAssert.AreEqual(a.Excluded, b.Excluded, label);
                Assert.That(b.Receipt, Is.EqualTo(a.Receipt), label);
                Assert.That(b.Outcome?.Order.Id, Is.EqualTo(a.Outcome?.Order.Id), label);
            }
        }

        // The simulation digest deliberately omits the opt-in settlement buffers.
        internal static void CheckEvidence(AtlasSeatTimeline live, AtlasSeatTimeline replay)
        {
            var seat = $"Seat {live.End.SeatIndex}";
            CheckDecisions(live, replay);
            Assert.That(live.Decisions.Count(d => d.Outcome != null), Is.EqualTo(live.Orders.Count), seat);
            Assert.That((replay.FirstHit, replay.FirstDamage, replay.FirstLoss, replay.FirstShieldHit, replay.EliminationTick),
                Is.EqualTo((live.FirstHit, live.FirstDamage, live.FirstLoss, live.FirstShieldHit, live.EliminationTick)), seat);
            Assert.That(replay.Ticks, Is.EqualTo(live.Ticks), seat);
            Assert.That(replay.SecondIncomeTick, Is.EqualTo(live.SecondIncomeTick), seat);
            Assert.That(replay.Mines.Count, Is.EqualTo(live.Mines.Count), seat);
            for (int i = 0; i < live.Mines.Count; i++)
            {
                var a = live.Mines[i];
                var b = replay.Mines[i];
                Assert.That((b.Cell, b.OrderId, b.SimId, b.AcceptedTick, b.CompleteTick, b.IncomeTick),
                    Is.EqualTo((a.Cell, a.OrderId, a.SimId, a.AcceptedTick, a.CompleteTick, a.IncomeTick)), seat);
                Assert.That(b.Income, Is.EqualTo(a.Income), seat);
            }
            Assert.That(replay.Orders.Count, Is.EqualTo(live.Orders.Count), seat);
            for (int i = 0; i < live.Orders.Count; i++)
            {
                var a = live.Orders[i];
                var b = replay.Orders[i];
                Assert.That((b.Order, b.AcceptedTick, b.PaidTick, b.DeliveryTick, b.UnitSimId, b.TransferredMass, b.TransferredEnergy),
                    Is.EqualTo((a.Order, a.AcceptedTick, a.PaidTick, a.DeliveryTick, a.UnitSimId, a.TransferredMass, a.TransferredEnergy)), seat);
                Assert.That(b.Payments, Is.EqualTo(a.Payments), seat);
            }
            CollectionAssert.AreEqual(live.CombatDeliveries.Select(o => o.Order.Id),
                replay.CombatDeliveries.Select(o => o.Order.Id), seat);
        }
    }
}

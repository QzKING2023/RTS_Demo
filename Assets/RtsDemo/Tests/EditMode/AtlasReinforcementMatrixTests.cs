using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;

namespace RtsDemo.Tests
{
    public class AtlasReinforcementMatrixTests
    {
        [Test]
        public void OrdinaryEntriesDefaultToEncountersAndRespectExplicitOlderOpenings()
        {
            var config = MatchLaunchConfig.CreateDefault(1);
            foreach (var version in new[] { AtlasOpeningVersion.Encounters, AtlasOpeningVersion.Reinforcements,
                         AtlasOpeningVersion.Spectator })
            {
                if (version != AtlasOpeningVersion.Encounters) config.AtlasOpening = version;
                using var game = new SpectatorEntryFixture(config);
                Assert.That(game.Manager.GetComponentData<AtlasOpeningPolicy>(game.Match).Version, Is.EqualTo(version));
                var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed);
                Assert.That(request.ConfigFor(0).AtlasOpening, Is.EqualTo(version));
            }
        }

        [Test]
        public void EachSeatFundsCombatDeliveriesBeforeDamage(
            [Range(1, 4)] int size, [Values(42u, 20261218u)] uint seed, [Values(0, 1)] int team,
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            var config = AtlasOpeningFixture.Config(size, seed, opening);
            using var game = new SpectatorEntryFixture(config);
            AtlasOpeningFixture.Isolate(game.Manager, game.Match, config, team);
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            using var activity = new AtlasFactoryActivity(game.Manager, game.Match);
            while (game.State.Tick < 5400 && !game.State.Finished)
            {
                game.Step();
                observer.Observe(game.Manager, game.Match);
                activity.Observe();
            }

            var seats = config.GetAiControlledSeatIndices().Where(i => config.Seats[i].TeamIndex == team).ToArray();
            var observations = seats.Select(i => (seat: i, row: observer.Seats[i],
                evidence: new AtlasReinforcementEvidence(observer, i, beforeDamage: true))).ToArray();
            foreach (var sample in observations)
            {
                sample.evidence.Write(config, team, game.State);
                activity.Write(config, team, sample.seat);
            }
            Assert.That(observations.Length, Is.EqualTo(size));
            // Sight is shared. Even an unharmed ally must stop counting at the
            // first interruption anywhere on the team, including a core blast.
            var firstEnemyHit = config.GetAiControlledSeatIndices().Except(seats)
                .Select(i => observer.Seats[i].FirstDamage).Where(t => t > 0)
                .DefaultIfEmpty(game.State.Tick + 1).Min();
            var firstTeamLoss = observations.Select(o => o.row.FirstLoss).Where(t => t > 0)
                .DefaultIfEmpty(game.State.Tick + 1).Min();
            foreach (var (seat, row, evidence) in observations)
            {
                string label = $"{config.MapPreset} seed={seed} seat={seat} through={evidence.Through}";
                Assert.That(evidence.Through, Is.LessThan(firstTeamLoss), label);
                Assert.That(evidence.Through, Is.LessThan(firstEnemyHit), label);
                evidence.CheckSettlement();
                Assert.That(activity.LongestUnexplained(seat), Is.LessThan(450u), label);
                Assert.That(activity.Restarts(seat), Is.Positive, label);
                Assert.That(row.FirstIncomeTick, Is.InRange(1u, 1800u), label);
                Assert.That(row.SecondIncomeTick, Is.InRange(row.FirstIncomeTick + 1, evidence.Through), label);
                Assert.That(row.SecondMine.Cell, Is.Not.EqualTo(row.FirstMine.Cell), label);
                Assert.That(row.SecondMine.OrderId, Is.Not.EqualTo(row.FirstMine.OrderId), label);
                Assert.That(row.FirstMine.Income.Any(i => i.Tick == row.SecondIncomeTick), Is.True, label);
                Assert.That(row.SecondMine.Income.Any(i => i.Tick == row.SecondIncomeTick), Is.True, label);
                Assert.That(evidence.First, Is.Not.Null, label);
                Assert.That(evidence.Second, Is.Not.Null, label);
                Assert.That(evidence.First.AcceptedTick, Is.GreaterThan(row.SecondIncomeTick), label);
                Assert.That(evidence.Second.AcceptedTick, Is.GreaterThan(evidence.First.DeliveryTick), label);
                Assert.That(evidence.Second.DeliveryTick, Is.LessThanOrEqualTo(evidence.Through), label);
                Assert.That(evidence.Second.Order.Id, Is.Not.EqualTo(evidence.First.Order.Id), label);
                Assert.That(evidence.Second.UnitSimId, Is.Not.EqualTo(evidence.First.UnitSimId), label);
                var proof = evidence.Proof;
                Assert.That(proof.Minimum, Is.GreaterThan(.1), label);
                Assert.That(proof.Start, Is.GreaterThan(row.SecondIncomeTick), label);
                Assert.That(proof.End, Is.InRange(proof.Start, evidence.Through), label);
                Assert.That(proof.Delivered, Is.InRange(proof.End, evidence.Through), label);
            }
        }
    }
}

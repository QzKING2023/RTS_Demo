using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class FirstOrderEvidenceTests
    {
        [TestCase(false), TestCase(true)]
        public void ExperimentRejectsTeamMatchesBeforeInstallingEvidenceBuffers(bool scale)
        {
            var config = scale ? MatchLaunchConfig.CreateScale4v4() : MatchLaunchConfig.CreateDefault(2);
            using var game = new SpectatorEntryFixture(config);
            Assert.Throws<InvalidOperationException>(() => AtlasFirstOrders.Attach(
                game.Manager, game.Match, "unsupported", FirstOrderPolicy.UpgradeT2, 451, 0, 9));
            Assert.That(game.Manager.HasBuffer<FactoryRetoolReceipt>(game.Match), Is.False);
            Assert.That(game.Manager.HasBuffer<ProductionDelivery>(game.Match), Is.False);
            Assert.That(game.Manager.HasBuffer<BattlefieldLoss>(game.Match), Is.False);
            game.Step();
            Assert.That(game.State.Tick, Is.EqualTo(1));
        }

        static FirstOrderEvidence Capture(FirstOrderPolicy policy, uint tick = 451, uint through = 481)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            using var game = new SpectatorEntryFixture(MatchLaunchConfig.CreateDefault(1), catalog);
            var run = AtlasFirstOrders.Attach(game.Manager, game.Match, "diagnostic", policy, tick, 0, 9);
            var evidence = new FirstOrderEvidence(run);
            evidence.Observe(game.Manager, game.Match);
            while (game.State.Tick < through)
            {
                game.Step();
                evidence.Observe(game.Manager, game.Match);
            }
            return evidence;
        }

        [Test]
        public void EveryAcceptedOrderAtTheTargetFactorySurvivesThePaidRebooking()
        {
            var produce = Capture(FirstOrderPolicy.Produce111, through: 2626);
            var upgrade = Capture(FirstOrderPolicy.UpgradeT2, through: 2626);
            FirstOrderPair Evaluate() => FirstOrderPair.Compare(
                produce.Trace, produce.Report, upgrade.Trace, upgrade.Report);

            var orders = produce.Report.Orders;
            var paid = orders.Single(o => o.Order.Id == 48);
            var replacement = orders.Single(o => o.Order.Id == 50);
            Assert.That((paid.PaidTick, paid.LastEvent), Is.EqualTo((2625u, OrderEventKind.Canceled)));
            Assert.That((replacement.AcceptedTick, replacement.DeliveryTick), Is.EqualTo((2626u, 2626u)));
            Assert.That((replacement.TransferredMass, replacement.TransferredEnergy), Is.EqualTo((35f, 120f)));
            Assert.That(replacement.Payments, Is.Empty);
            Assert.That(produce.Report.FirstArrivalOrderId, Is.EqualTo(28));
            Assert.That(Evaluate().Preference, Is.EqualTo(FirstOrderPreference.None));

            foreach (uint id in new uint[] { 48, 28, 50 })
            {
                int index = orders.FindIndex(o => o.Order.Id == id);
                var missing = orders[index];
                orders.RemoveAt(index);
                Assert.That(Evaluate().Issue, Is.EqualTo(FirstOrderPairIssue.MissingOutcome), $"Lost order {id}");
                orders.Insert(index, missing);
            }
            replacement.TransferredMass--;
            Assert.That(Evaluate().Issue, Is.EqualTo(FirstOrderPairIssue.MissingOutcome));
        }

        [Test]
        public void DefenseAreaAndTransferCreditsAreDatedBeforeLaterDeliveryDifferences()
        {
            var left = Capture(FirstOrderPolicy.Produce111, through: 541);
            var right = Capture(FirstOrderPolicy.Produce111, through: 541);
            var order = right.Report.Orders.Single();
            order.UnitSimId = 999;

            (uint, string, string, string) Difference()
            {
                var diff = left.FirstDifference(right);
                return (diff.Tick, diff.Item, diff.Left, diff.Right);
            }

            order.TransferredEnergy = 120;
            var energy = Difference();
            order.TransferredEnergy = 0;
            order.TransferredMass = 35;
            var mass = Difference();
            right.Report.Area.Min.x--;
            Assert.That(new[] { energy, mass, Difference() }, Is.EqualTo(new[]
            {
                (451u, "Report.Orders[0].TransferredEnergy", "0", "120"),
                (451u, "Report.Orders[0].TransferredMass", "0", "35"),
                (0u, "Report.Area.Min.x", "60", "59")
            }));
            Assert.That(left.BeforeChoice(right)?.Item, Is.EqualTo("Report.Area.Min.x"));
        }

        [Test]
        public void AChangedUnitAndAMissingPaymentPrecedeTheWrongWindowAndFinalReport()
        {
            var left = Capture(FirstOrderPolicy.Produce111, through: 2260);
            var right = Capture(FirstOrderPolicy.Produce111, through: 2260);
            right.Report.At60.FriendlyLoss = 0;
            Assert.That(left.FirstDifference(right).Tick, Is.EqualTo(2250));
            var order = right.Report.Orders[0];
            order.UnitSimId = 999;
            var birth = left.FirstDifference(right);
            Assert.That((birth.Tick, birth.Item, birth.Left, birth.Right),
                Is.EqualTo((540u, "Report.Orders[0].UnitSimId", "15", "999")));
            order.Payments.RemoveAt(0);
            var payment = left.FirstDifference(right);
            Assert.That((payment.Tick, payment.Item), Is.EqualTo((451u, "Report.Orders[0].Payments[0].Tick")));
        }

        [Test]
        public void SavedCommandsKeepIntegerTickAuthorityAndDetectAChangedDigest()
        {
            var evidence = Capture(FirstOrderPolicy.Produce111);
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "Produce111");
            try
            {
                var record = FirstOrderRecord.Save(evidence, path);
                var command = record.Trace.Commands.Single(c => c.Event.Sequence == 9);
                Assert.That(command.Event.Tick, Is.EqualTo(271));
                Assert.That(record.Report.FirstOrderId, Is.EqualTo(13));
                Assert.That(record.Opportunities.FirstPairIndex, Is.EqualTo(12));
                Assert.That(File.ReadLines(path + ".csv").Count(), Is.EqualTo(483));
                File.AppendAllText(path + ".csv", "482,");
                Assert.Throws<InvalidDataException>(() => FirstOrderRecord.Load(path, record.Sha256));
            }
            finally
            {
                File.Delete(path + ".csv");
                File.Delete(path + ".json");
                if (Directory.Exists(directory)) Directory.Delete(directory);
            }
        }

        [Test]
        [TestCase(452u, FirstOrderPairIssue.MissingTarget)]
        [TestCase(466u, FirstOrderPairIssue.Inputs)]
        [TestCase(451u, FirstOrderPairIssue.MissingOutcome)]
        public void MissingBusyOrTruncatedBranchesCannotBeLabeled(uint tick, FirstOrderPairIssue issue)
        {
            var partial = Capture(FirstOrderPolicy.UpgradeT2, tick);
            Assert.That(partial.Check(FirstOrderPolicy.UpgradeT2), Is.EqualTo(issue));
            if (issue == FirstOrderPairIssue.Inputs)
            {
                var turn = partial.Trace.Decisions[partial.Trace.TargetIndex];
                Assert.That(turn.NoCommandReason, Is.EqualTo(FirstOrderNoCommand.CandidateUnavailable));
                Assert.That(turn.Line.Occupied, Is.True);
            }
            Assert.That(partial.Trace.Decisions.FindAll(d => d.Tick > tick && d.Actual != FirstOrderPolicy.C0),
                Is.Empty);
        }

        [Test]
        public void IndependentRunsReportTheEarliestStrategyDifferenceEvenWhenEveryDigestMatches()
        {
            var left = Capture(FirstOrderPolicy.EqualAuthority);
            var right = Capture(FirstOrderPolicy.EqualAuthority);
            Assert.That(left.FirstDifference(right), Is.Null);

            var target = right.Trace.Decisions[right.Trace.TargetIndex];
            target.Input.Committed.x = 999;
            var command = right.Trace.Commands[0];
            command.TargetId = 999;
            right.Trace.Commands[0] = command;
            Assert.That(left.SimulationDifference(right), Is.Null);
            var difference = left.FirstDifference(right);
            Assert.That((difference.Tick, difference.Item, difference.Right),
                Is.EqualTo((1u, "Commands[0].TargetId", "999")));
            right.Trace.Commands[0] = left.Trace.Commands[0];
            Assert.That(left.FirstDifference(right).Tick, Is.EqualTo(451));
            Assert.That(left.BeforeChoice(right).Item, Is.EqualTo("Target.Input.Committed.x"));
        }

        [Test]
        public void ComparingForcedBranchesStopsBeforeTheirFirstDifferentOrderButIncludesEarlierObservations()
        {
            var produce = Capture(FirstOrderPolicy.Produce111);
            var upgrade = Capture(FirstOrderPolicy.UpgradeT2);
            Assert.That(produce.BeforeChoice(upgrade), Is.Null);
            var difference = produce.SimulationDifference(upgrade);
            Assert.That(difference.Tick, Is.EqualTo(451));
            Assert.That(difference.Left, Is.Not.EqualTo(difference.Right));
            StringAssert.StartsWith("Simulation.", difference.Item);

            var first = upgrade.Trace.Decisions[0];
            first.Input.Factories = 99;
            difference = produce.BeforeChoice(upgrade);
            Assert.That(difference.Tick, Is.EqualTo(first.Tick).And.LessThan(451));
            Assert.That(difference.Item, Is.EqualTo("Decisions[0].Input.Factories"));
            Assert.That((difference.Left, difference.Right), Is.EqualTo(("1", "99")));
        }
    }
}

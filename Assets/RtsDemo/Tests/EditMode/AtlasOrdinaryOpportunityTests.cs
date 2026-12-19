using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasOrdinaryOpportunityTests
    {
        static List<TickDigest> Play(SpectatorEntryFixture game)
        {
            var ticks = new List<TickDigest> { TickDigest.Capture(game.Manager, game.Match) };
            while (!game.State.Finished && game.State.Tick < 36000)
            {
                game.Step();
                ticks.Add(TickDigest.Capture(game.Manager, game.Match));
            }
            game.AssertAssassination();
            return ticks;
        }

        [Test, Timeout(360000)]
        public void ObservingBothAtlasSeatsReproducesTheC0DiagnosticAtEveryTick()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42);
            config.AtlasOpening = AtlasOpeningVersion.LegacyC0;
            List<TickDigest> expected;
            using (var baseline = new SpectatorEntryFixture(config, catalog)) expected = Play(baseline);
            using var game = new SpectatorEntryFixture(config, catalog);
            var run = AtlasFirstOrders.Attach(game.Manager, game.Match, "Twin Straits diagnostic");
            var actual = Play(game);
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            TestContext.WriteLine($"matching={actual.Count} tick={game.State.Tick} winner={game.State.WinningTeam}");
            var trace = run.Trace;
            var report = FirstOrderOpportunities.Summarize(trace);
            TestContext.WriteLine(JsonUtility.ToJson(report));
            var accepted = trace.Decisions.Where(d => d.Input.Candidates.Count == 2 &&
                d.Status == FirstOrderStatus.Accepted).ToArray();
            var orders = game.Manager.GetBuffer<WorkOrder>(game.Match, true).AsNativeArray().ToArray();
            var results = accepted.Select(d => orders.Single(o => o.SeatIndex == d.Seat &&
                o.ProducerId == d.FactoryId && o.Id == d.Order.Id)).ToArray();
            foreach (var group in results.GroupBy(o => (o.SeatIndex, o.UnitId, o.Status)))
                TestContext.WriteLine($"{group.Key} count={group.Count()}");
            Assert.That((report.Total.Visits, report.Total.Idle, report.Total.Pairs, report.Total.PairPeriods),
                Is.EqualTo((2128, 1563, 1448, 112)));
            var first = trace.Decisions[report.FirstPairIndex];
            Assert.That((first.Seat, first.Tick, first.FactoryId), Is.EqualTo(((byte)0, 451u, 9u)));
            Assert.That(first.Choice, Is.EqualTo(FirstOrderChoice.Produce111));
            Assert.That(first.EqualAuthorityChoice, Is.EqualTo(FirstOrderChoice.Produce111));
            Assert.That(results.Length, Is.EqualTo(111));
            Assert.That(results.Count(o => o.Status == WorkStatus.Complete), Is.EqualTo(108));
            Assert.That(report.Total.Dispositions.Where(d => d.Status == FirstOrderStatus.NoCommand)
                .Sum(d => d.InPairs), Is.EqualTo(1337));
            Assert.That(report.Total.Dispositions.Where(d => d.Status == FirstOrderStatus.Accepted && d.UnitId == 111)
                .Sum(d => d.InPairs), Is.EqualTo(31));
            var alpha = report.Seats.Single(s => s.Seat == 0);
            var bravo = report.Seats.Single(s => s.Seat == 4);
            Assert.That((alpha.Visits, alpha.Busy, alpha.NoModule, alpha.Recovery, alpha.Pairs, alpha.PairPeriods),
                Is.EqualTo((979, 255, 108, 3, 613, 50)));
            Assert.That((bravo.Visits, bravo.Busy, bravo.NoModule, bravo.Recovery, bravo.Pairs, bravo.PairPeriods),
                Is.EqualTo((1149, 310, 1, 3, 835, 62)));
            Assert.That(report.Total.FundedUpgrade, Is.Zero);
            Assert.That((alpha.Funded111, bravo.Funded111), Is.EqualTo((49, 62)));
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class AtlasDuelTests
    {
        const int Limit = 120 * 60 * MatchState.TickRate;

        [Test, Timeout(1800000)]
        public void BothEntriesAgreeThroughElimination([Values(17u, 73u, 42u, 20261218u)] uint seed)
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(seed);
            var catalog = Catalog;
            Assert.That(catalog, Is.Not.Null);
            var expected = new List<TickDigest>();
            var live = new AtlasSettlementObserver();
            MatchState end;
            using (var game = new SpectatorEntryFixture(config, catalog))
            {
                var manager = game.Manager;
                var match = game.Match;
                live.Attach(manager, match);
                AtlasEncounterExport.Attach(manager, match);
                using var activity = new AtlasFactoryActivity(manager, match);
                using var export = new AtlasEncounterExport($"duel-{seed}", duel: true);
                var battle = new AtlasDuelEvidence(export, config, Limit);
                battle.Sample(manager, match);
                expected.Add(TickDigest.CaptureBattle(manager, match));
                while (!game.State.Finished && game.State.Tick < Limit)
                {
                    game.Step();
                    live.Observe(manager, match);
                    activity.Observe();
                    battle.Sample(manager, match);
                    expected.Add(TickDigest.CaptureBattle(manager, match));
                }
                end = game.State;
                TestContext.WriteLine($"duel,{seed},{config.MapPreset},{config.AtlasOpening},{MatchLaunchConfig.AtlasDuelRevision},{end.Tick},{end.Finished},{end.WinningTeam}");
                foreach (var index in config.GetAiControlledSeatIndices())
                {
                    var seat = live.Seats[index];
                    activity.Write(config, -1, index);
                    battle.Write(config, end, seat, activity.LongestUnexplained(index));
                }
                if (end.Finished)
                {
                    game.AssertAssassination();
                    battle.CheckElimination(end, live);
                    foreach (var row in manager.GetBuffer<SeatLedger>(match, true))
                    {
                        var mined = live.Seats[row.SeatIndex].End.TotalMassGenerated;
                        export.Row("playerLedger", "seat,built,killed,lost,damage,mined,shots",
                            $"{row.SeatIndex},{row.UnitsBuilt},{row.Killed},{row.Lost},{row.TotalDamageDealt:R},{mined:R},{end.NextShotId}");
                    }
                    // 把原始文件摘要留在同一场测试的 XML 里，未选中的候选也能发现缺行或改动。
                    if (export.Enabled)
                        foreach (var table in new[] { "units", "shots", "losses", "cores", "coreHits", "orders", "options" })
                            TestContext.WriteLine($"duelFile,{seed},{table},{export.Digest(table)}");
                    foreach (var index in config.GetAiControlledSeatIndices())
                    {
                        var seat = live.Seats[index];
                        string label = $"seed={seed} seat={index}";
                        Assert.That(seat.FirstIncomeTick, Is.InRange(1u, 1800u), label);
                        Assert.That(seat.CombatDeliveries, Is.Not.Empty, label);
                        Assert.That(seat.FirstDamage, Is.Positive, label);
                        Assert.That(seat.FirstLoss, Is.Positive, label);
                        Assert.That(activity.LongestUnexplained(index), Is.LessThan(450u), label);
                    }
                }
            }
            var replay = new AtlasSettlementObserver();
            var actual = AtlasOpeningFixture.ObserveFixedBatch(config, Limit, replay, end.Finished,
                AtlasEncounterExport.Attach, TickDigest.CaptureBattle, catalog, includeOpening: true);
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            Assert.That(actual.Count, Is.EqualTo(end.Tick + 1));
            TestContext.WriteLine($"duelReplay,{seed},0,{end.Tick},{actual.Count}");
            Assert.That(end.Finished, Is.True, $"种子 {seed} 到第 {end.Tick} 刻仍未决。");
            CollectionAssert.AreEqual(live.RejectedCommands, replay.RejectedCommands);
            foreach (var index in config.GetAiControlledSeatIndices())
                AtlasReinforcementParityTests.CheckEvidence(live.Seats[index], replay.Seats[index]);
        }

        static UnitCatalogAsset Catalog =>
            AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");

        [Test]
        public void PlayerRecordReadsTheOriginalOpeningAndBothIncomesWithoutChangingAnyTick()
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(17);
            using var game = new SpectatorEntryFixture(config, Catalog);
            using var baseline = new SpectatorEntryFixture(config, Catalog);
            var record = new DuelMatchRecord(game.Manager, game.Match, config);
            Assert.That(record.Coordinates, Is.EqualTo(821674728u));
            Assert.That(record.Seats[0].X, Is.EqualTo(54));
            Assert.That(record.Seats[1].X, Is.EqualTo(282));
            var expected = new List<TickDigest>();
            var actual = new List<TickDigest>();
            for (int tick = 0; tick <= 600; tick++)
            {
                if (tick > 0)
                {
                    baseline.Step();
                    game.Step();
                }
                record.Observe();
                expected.Add(TickDigest.Capture(baseline.Manager, baseline.Match));
                actual.Add(TickDigest.Capture(game.Manager, game.Match));
            }
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            Assert.That(record.Seats[0].FirstIncome, Is.EqualTo(526));
            Assert.That(record.Seats[1].FirstIncome, Is.EqualTo(436));
            Assert.That(record.Finished, Is.False);
            Assert.That(record.Winner, Is.EqualTo(-1));
            game.Step();
            game.Step();
            Assert.Throws<System.InvalidOperationException>(() => record.Observe(), "不能跳过中间一刻。");
        }

        [Test]
        public void OpeningTickIsCountedAndAnUnfinishedBatchIsStillRunning()
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(42);
            using var game = new SpectatorEntryFixture(config, Catalog);
            new AtlasSettlementObserver().Attach(game.Manager, game.Match);
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            var expected = new List<TickDigest> { TickDigest.CaptureBattle(game.Manager, game.Match) };
            game.Step();
            expected.Add(TickDigest.CaptureBattle(game.Manager, game.Match));
            var actual = AtlasOpeningFixture.ObserveFixedBatch(config, 1, new AtlasSettlementObserver(),
                false, AtlasEncounterExport.Attach, TickDigest.CaptureBattle, Catalog, includeOpening: true);
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
        }

        [Test]
        public void OrdinaryDuelUsesTheOriginalFjordDeployment()
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(73);
            Assert.That(config.Validate(out var error), Is.True, error);
            Assert.That(config.Seed, Is.EqualTo(73u));
            Assert.That(config.MapPreset, Is.EqualTo(MapPreset.CanisFjord));
            Assert.That(config.AtlasOpening, Is.EqualTo(AtlasOpeningVersion.Encounters));
            Assert.That(MatchLaunchConfig.AtlasDuelRevision, Is.Not.Empty);
            Assert.That(config.Scenario, Is.Null);
            Assert.That(config.TestMapOverride, Is.Null);
            CollectionAssert.AreEqual(new byte[] { 0, 4 }, config.GetAiControlledSeatIndices());

            using var catalog = UnitCatalogBlob.Create(Catalog, Allocator.Persistent);
            var setup = config.BuildMatchSetup(config.BuildMap(), catalog);
            MapPresetSpec.TryGetCompetitiveDefinition(MapPreset.CanisFjord, out var map);
            foreach (var seat in setup.Seats)
            {
                Assert.That(seat.TeamIndex, Is.EqualTo(seat.SeatIndex / 4));
                Assert.That(seat.Faction, Is.EqualTo(Faction.Atlas));
                Assert.That(seat.Anchor, Is.EqualTo(map.SeatAnchors[0].ForTeam(seat.TeamIndex)));
                Assert.That(seat.StartingMass, Is.EqualTo(210));
                Assert.That(seat.StartingEnergy, Is.EqualTo(720));
                Assert.That(seat.Loadout, Has.Length.EqualTo(1));
                Assert.That(seat.Loadout[0].UnitId, Is.EqualTo(101));
                Assert.That(seat.Loadout[0].Count, Is.EqualTo(1));
            }
        }
    }
}

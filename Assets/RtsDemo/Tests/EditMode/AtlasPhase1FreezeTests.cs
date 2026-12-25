using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasPhase1FreezeTests
    {
        const string CatalogPath = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";

        static UnitCatalogAsset LoadCatalog()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(CatalogPath);
            Assert.That(catalog, Is.Not.Null, $"Missing catalog asset at {CatalogPath}.");
            return catalog;
        }

        static MatchLaunchConfig CreateAtlasMatch(int seatsPerTeam, MapPreset expectedMap, uint seed)
        {
            var config = MatchLaunchConfig.CreateAtlasMatch(seatsPerTeam, seed);
            Assert.That(config.MapPreset, Is.EqualTo(expectedMap));
            Assert.That(config.SeatsPerTeam, Is.EqualTo(seatsPerTeam));
            Assert.That(config.Validate(out var error), Is.True, error);
            return config;
        }

        static List<TickDigest> TraceOrdinary(MatchLaunchConfig config, UnitCatalogAsset catalog, int ticks)
        {
            using var game = new SpectatorEntryFixture(config, catalog);
            var history = new TickDigest.BattleHistory();
            var trace = new List<TickDigest>(ticks + 1)
            {
                TickDigest.Capture(game.Manager, game.Match, history)
            };
            for (int i = 0; i < ticks && !game.State.Finished; i++)
            {
                game.Step();
                trace.Add(TickDigest.Capture(game.Manager, game.Match, history));
            }
            return trace;
        }

        static void AssertDualEntryIdentical(MatchLaunchConfig config, UnitCatalogAsset catalog, int ticks)
        {
            var expected = TraceOrdinary(config, catalog, ticks);
            Assert.That(expected.Count, Is.EqualTo(ticks + 1));

            var actual = new List<TickDigest>(ticks + 1);
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "match.json");
                var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed,
                    maxTicks: (uint)ticks);
                var history = new TickDigest.BattleHistory();
                using var runner = BatchMatchRunner.Start(request, path, catalog);
                runner.MatchStarted += (manager, match) => actual.Add(TickDigest.Capture(manager, match, history));
                runner.TickCompleted += (manager, match) => actual.Add(TickDigest.Capture(manager, match, history));
                while (runner.Status == BatchRunStatus.Running) runner.Advance(256);

                Assert.That(runner.Status, Is.EqualTo(BatchRunStatus.Completed), runner.Error?.ToString());
                Assert.That(runner.Completed, Is.EqualTo(1));
                Assert.That(actual.Count, Is.EqualTo(expected.Count));
                Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);

                var persisted = BatchMatchLedger.Load(path).Records[0];
                var expectedRelease = config.MapPreset switch
                {
                    MapPreset.CanisFjord => AtlasFormalRelease.ContinuousFjord,
                    MapPreset.IsisCaldera => AtlasFormalRelease.ContinuousIsis,
                    MapPreset.SetonsIsthmus => AtlasFormalRelease.ContinuousSetons,
                    _ => AtlasFormalRelease.Current
                };
                Assert.AreEqual(expectedRelease.RulesetVersion, persisted.RulesetVersion);
                Assert.AreEqual(expectedRelease.BaselineTeacherVersion, persisted.BaselineTeacherVersion);
                Assert.AreEqual(expectedRelease.MapVersion ?? "", persisted.MapVersion ?? "");
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }

        [Test]
        public void FormalReleaseVersionsAreFrozenAndMatchAtlasRoster()
        {
            Assert.That(AtlasFormalRelease.RulesetVersion, Is.EqualTo("atlas-phase1-rules-v1.0"));
            Assert.That(AtlasFormalRelease.BaselineTeacherVersion, Is.EqualTo("atlas-phase1-baseline-teacher-v1.0"));
            Assert.That(AtlasFormalRelease.FrozenDate, Is.EqualTo("2026-12-23"));
            Assert.That(AtlasFormalRelease.AtlasRosterUnitCount, Is.EqualTo(71));

            var stamp = AtlasFormalRelease.Current;
            Assert.IsTrue(string.IsNullOrEmpty(stamp.MapVersion));
            var roundTripped = JsonUtility.FromJson<AtlasReleaseStamp>(JsonUtility.ToJson(stamp));
            Assert.That(roundTripped.RulesetVersion, Is.EqualTo(AtlasFormalRelease.RulesetVersion));
            Assert.That(roundTripped.BaselineTeacherVersion, Is.EqualTo(AtlasFormalRelease.BaselineTeacherVersion));
            Assert.That(roundTripped.FrozenDate, Is.EqualTo(AtlasFormalRelease.FrozenDate));
            Assert.That(roundTripped.AtlasRosterUnitCount, Is.EqualTo(AtlasFormalRelease.AtlasRosterUnitCount));

            var catalog = LoadCatalog();
            int atlasCount = catalog.Definitions.Count(definition => definition.Faction == Faction.Atlas);
            Assert.That(atlasCount, Is.EqualTo(71));

            var legacy = MapPresetSpec.ReleaseFor(MapPreset.CanisFjord, false);
            Assert.IsTrue(string.IsNullOrEmpty(legacy.MapVersion));
            Assert.AreEqual(stamp.RulesetVersion, legacy.RulesetVersion);
            Assert.AreEqual(stamp.BaselineTeacherVersion, legacy.BaselineTeacherVersion);
            Assert.AreEqual(stamp.FrozenDate, legacy.FrozenDate);

            var batchRecord = new BatchMatchRecord();
            Assert.That(batchRecord.RulesetVersion, Is.EqualTo(AtlasFormalRelease.RulesetVersion));
            Assert.That(batchRecord.BaselineTeacherVersion, Is.EqualTo(AtlasFormalRelease.BaselineTeacherVersion));
        }

        [Test]
        public void FjordDuelUsesContinuousVersionsAndRejectsLegacyRestart()
        {
            var config = CreateAtlasMatch(1, MapPreset.CanisFjord, 17);
            using var game = new SpectatorEntryFixture(config, LoadCatalog());
            var record = new DuelMatchRecord(game.Manager, game.Match, config);
            Assert.AreEqual("canis-fjord-phase2-v1.0", record.MapVersion);
            Assert.AreEqual(AtlasFormalRelease.ContinuousRulesetVersion, record.RulesetVersion);
            Assert.AreEqual(AtlasFormalRelease.ContinuousTeacherVersion, record.BaselineTeacherVersion);
            Assert.IsTrue(string.IsNullOrEmpty(AtlasFormalRelease.ContinuousFjord.FrozenDate));
            var legacy = new DuelMatchRecord(game.Manager, game.Match, config) { MapVersion = null };
            Assert.Throws<InvalidOperationException>(() => record.CheckOpening(legacy));
        }

        [Test]
        public void SetonsDuelUsesContinuousVersionsAndRejectsLegacyRestart()
        {
            var config = CreateAtlasMatch(4, MapPreset.SetonsIsthmus, 17);
            using var game = new SpectatorEntryFixture(config, LoadCatalog());
            var record = new DuelMatchRecord(game.Manager, game.Match, config);
            Assert.AreEqual("setons-isthmus-phase2-v1.0", record.MapVersion);
            Assert.AreEqual(AtlasFormalRelease.ContinuousRulesetVersion, record.RulesetVersion);
            Assert.AreEqual(AtlasFormalRelease.ContinuousTeacherVersion, record.BaselineTeacherVersion);
            Assert.IsTrue(string.IsNullOrEmpty(AtlasFormalRelease.ContinuousSetons.FrozenDate));
            var legacy = new DuelMatchRecord(game.Manager, game.Match, config) { MapVersion = null };
            Assert.Throws<InvalidOperationException>(() => record.CheckOpening(legacy));
        }

        [Test]
        public void ArchivedSetonsDoesNotAcquireContinuousVersionsOnLoad()
        {
            var legacy = MapPresetSpec.ReleaseFor(MapPreset.SetonsIsthmus, false);
            Assert.IsTrue(string.IsNullOrEmpty(legacy.MapVersion));
            Assert.AreEqual(AtlasFormalRelease.RulesetVersion, legacy.RulesetVersion);
            Assert.AreEqual(AtlasFormalRelease.BaselineTeacherVersion, legacy.BaselineTeacherVersion);
            Assert.AreEqual(AtlasFormalRelease.FrozenDate, legacy.FrozenDate);
            CheckArchive(MapPreset.SetonsIsthmus);
        }

        [Test]
        public void SetonsBatchPersistsThreeContinuousVersions() =>
            CheckBatch(4, MapPreset.SetonsIsthmus, AtlasFormalRelease.SetonsIsthmusVersion);

        [Test]
        public void SetonsDualEntryMatchesOpeningAndPersistsContinuousVersions() =>
            AssertDualEntryIdentical(CreateAtlasMatch(4, MapPreset.SetonsIsthmus, 73), LoadCatalog(), 1);

        [Test]
        public void IsisDuelUsesContinuousVersionsAndRejectsLegacyRestart()
        {
            var config = CreateAtlasMatch(2, MapPreset.IsisCaldera, 17);
            using var game = new SpectatorEntryFixture(config, LoadCatalog());
            var record = new DuelMatchRecord(game.Manager, game.Match, config);
            Assert.AreEqual("isis-caldera-phase2-v1.0", record.MapVersion);
            Assert.AreEqual(AtlasFormalRelease.ContinuousRulesetVersion, record.RulesetVersion);
            Assert.AreEqual(AtlasFormalRelease.ContinuousTeacherVersion, record.BaselineTeacherVersion);
            Assert.IsTrue(string.IsNullOrEmpty(AtlasFormalRelease.ContinuousIsis.FrozenDate));
            var legacy = new DuelMatchRecord(game.Manager, game.Match, config) { MapVersion = null };
            Assert.Throws<InvalidOperationException>(() => record.CheckOpening(legacy));
        }

        [Test]
        public void ArchivedIsisDoesNotAcquireContinuousVersionsOnLoad()
        {
            var legacy = MapPresetSpec.ReleaseFor(MapPreset.IsisCaldera, false);
            Assert.IsTrue(string.IsNullOrEmpty(legacy.MapVersion));
            Assert.AreEqual(AtlasFormalRelease.RulesetVersion, legacy.RulesetVersion);
            Assert.AreEqual(AtlasFormalRelease.BaselineTeacherVersion, legacy.BaselineTeacherVersion);
            CheckArchive(MapPreset.IsisCaldera);
        }

        [Test]
        public void IsisBatchPersistsThreeContinuousVersions() =>
            CheckBatch(2, MapPreset.IsisCaldera, "isis-caldera-phase2-v1.0");

        [Test]
        public void ArchivedCanalDoesNotAcquireContinuousVersionsOnLoad() => CheckArchive(MapPreset.CrossfireCanal);

        [Test]
        public void ArchivedFjordDoesNotAcquireContinuousVersionsOnLoad() => CheckArchive(MapPreset.CanisFjord);

        static void CheckArchive(MapPreset preset)
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllText(path, "{\"Version\":2,\"Records\":[{\"Scenario\":\"Legacy\",\"MapPreset\":" +
                    (int)preset + ",\"RulesetVersion\":\"atlas-phase1-rules-v1.0\"," +
                    "\"BaselineTeacherVersion\":\"atlas-phase1-baseline-teacher-v1.0\"}]}");
                var record = BatchMatchLedger.Load(path).Records.Single();
                Assert.IsTrue(string.IsNullOrEmpty(record.MapVersion));
                Assert.AreEqual(AtlasFormalRelease.RulesetVersion, record.RulesetVersion);
                Assert.AreEqual(AtlasFormalRelease.BaselineTeacherVersion, record.BaselineTeacherVersion);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void CanalBatchPersistsThreeContinuousVersions() =>
            CheckBatch(3, MapPreset.CrossfireCanal, AtlasFormalRelease.CrossfireCanalVersion);

        [Test]
        public void FjordBatchPersistsThreeContinuousVersions() =>
            CheckBatch(1, MapPreset.CanisFjord, AtlasFormalRelease.CanisFjordVersion);

        static void CheckBatch(int seats, MapPreset preset, string version)
        {
            var config = CreateAtlasMatch(seats, preset, 73);
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            try
            {
                var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed,
                    maxTicks: 1);
                using var runner = BatchMatchRunner.Start(request, path, LoadCatalog());
                runner.Advance(1);
                Assert.AreEqual(BatchRunStatus.Completed, runner.Status, runner.Error?.ToString());
                var record = BatchMatchLedger.Load(path).Records.Single();
                Assert.AreEqual(AtlasFormalRelease.ContinuousRulesetVersion, record.RulesetVersion);
                Assert.AreEqual(version, record.MapVersion);
                Assert.AreEqual(AtlasFormalRelease.ContinuousTeacherVersion, record.BaselineTeacherVersion);
            }
            finally { File.Delete(path); }
        }

        [Test]
        public void Sirius1v1Determinism1800TicksZeroDrift()
        {
            const int ticks = 1800;
            var catalog = LoadCatalog();
            var config = CreateAtlasMatch(1, MapPreset.CanisFjord, 17);

            var expected = TraceOrdinary(config, catalog, ticks);
            var actual = TraceOrdinary(config, catalog, ticks);

            Assert.That(expected.Count, Is.EqualTo(ticks + 1));
            Assert.That(actual.Count, Is.EqualTo(ticks + 1));
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
        }

        [Test]
        public void Isis2v2Determinism1800TicksZeroDrift()
        {
            const int ticks = 1800;
            var catalog = LoadCatalog();
            var config = CreateAtlasMatch(2, MapPreset.IsisCaldera, 17);

            var expected = TraceOrdinary(config, catalog, ticks);
            var actual = TraceOrdinary(config, catalog, ticks);

            Assert.That(expected.Count, Is.EqualTo(ticks + 1));
            Assert.That(actual.Count, Is.EqualTo(ticks + 1));
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
        }

        [Test]
        public void Sirius1v1AndIsis2v2DualEntryTickByTickIdentical()
        {
            const int ticks = 600;
            var catalog = LoadCatalog();

            AssertDualEntryIdentical(CreateAtlasMatch(1, MapPreset.CanisFjord, 17), catalog, ticks);
            AssertDualEntryIdentical(CreateAtlasMatch(2, MapPreset.IsisCaldera, 17), catalog, ticks);
        }
    }
}

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Editor;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests
{
    public class BatchMatchRunnerTests
    {
        private const int TickLimit = 36000;
        private string directory;
        private string LedgerPath => Path.Combine(directory, "ledger.json");

        [SetUp]
        public void SetUp() => directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).FullName;

        [TearDown]
        public void TearDown() => Directory.Delete(directory, true);

        [Test]
        public void ResourceTelemetryFollowsEachDisposedWorld()
        {
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42);
            using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 2,
                BatchSeedStrategy.Fixed, BatchMapStrategy.CyclePresets), LedgerPath);
            AdvanceOne(runner);
            AdvanceOne(runner);
            foreach (var record in BatchMatchLedger.Load(LedgerPath).Records)
            {
                Assert.That(record.Resources.Flow.Clears, Is.Positive);
                Assert.That(record.Resources.TicksPerSecond, Is.Positive);
                Assert.That(record.Resources.AfterRelease.ManagedHeapBytes, Is.Positive);
                Assert.That(record.Resources.Peak.ManagedHeapBytes, Is.GreaterThanOrEqualTo(record.Resources.End.ManagedHeapBytes));
            }
            var json = File.ReadAllText(LedgerPath);
            Assert.That(json.Split("\"AfterRelease\"").Length, Is.EqualTo(3));
            Assert.That(json, Does.Contain("\"TicksPerSecond\""));
        }

        [Timeout(360000)]
        [TestCase(1, MapPreset.TwinStraits, BatchSeedStrategy.Incrementing, BatchMapStrategy.CyclePresets, AtlasOpeningVersion.Reinforcements)]
        [TestCase(2, MapPreset.SplitBasin, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed, AtlasOpeningVersion.Reinforcements)]
        [TestCase(3, MapPreset.HighCliffs, BatchSeedStrategy.Incrementing, BatchMapStrategy.Fixed, AtlasOpeningVersion.Reinforcements)]
        [TestCase(4, MapPreset.TwinStraits, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed, AtlasOpeningVersion.Reinforcements)]
        [TestCase(1, MapPreset.TwinStraits, BatchSeedStrategy.Incrementing, BatchMapStrategy.CyclePresets, AtlasOpeningVersion.Encounters)]
        [TestCase(2, MapPreset.SplitBasin, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed, AtlasOpeningVersion.Encounters)]
        [TestCase(3, MapPreset.HighCliffs, BatchSeedStrategy.Incrementing, BatchMapStrategy.Fixed, AtlasOpeningVersion.Encounters)]
        [TestCase(4, MapPreset.TwinStraits, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed, AtlasOpeningVersion.Encounters)]
        public void BatchPersistsEachAssassinationResult(int size, MapPreset map, BatchSeedStrategy seeds,
            BatchMapStrategy maps, AtlasOpeningVersion opening)
        {
            var config = MatchLaunchConfig.CreateDefault(size, map, 42);
            if (opening == AtlasOpeningVersion.Reinforcements) config.AtlasOpening = opening;
            Assert.That(config.AtlasOpening, Is.EqualTo(opening));
            config.SetSeatFaction(4, Faction.Lattice);
            config.SetSeatTeam(0, 1);
            config.SetSeatTeam(4, 0);
            using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 2, seeds, maps), LedgerPath);
            for (int ordinal = 0; ordinal < 2; ordinal++)
            {
                AdvanceOne(runner);
                var records = BatchMatchLedger.Load(LedgerPath).Records;
                Assert.That(runner.Completed, Is.EqualTo(ordinal + 1));
                Assert.That(records.Count, Is.EqualTo(runner.Completed));
                CollectionAssert.AreEqual(Enumerable.Range(0, ordinal + 1), records.Select(row => row.Ordinal));

                var expected = config.Clone();
                if (ordinal == 1 && seeds == BatchSeedStrategy.Incrementing) expected.Seed = 43;
                if (ordinal == 1 && maps == BatchMapStrategy.CyclePresets) expected.MapPreset = MapPreset.SplitBasin;
                var record = records[ordinal];
                Assert.That(record.Scenario, Is.EqualTo("Ordinary"));
                Assert.That(record.AtlasOpening, Is.EqualTo(opening));
                Assert.That(record.SeatsPerTeam, Is.EqualTo(size));
                Assert.That(record.LaunchSeed, Is.EqualTo(expected.Seed));
                Assert.That(record.MapPreset, Is.EqualTo(expected.MapPreset));
                var preset = MapPresetSpec.For(expected.MapPreset);
                Assert.That(record.MapId, Is.EqualTo(preset.DisplayName));
                Assert.That(record.EffectiveMapSeed, Is.EqualTo(expected.Seed ^ preset.SeedSalt));
                if (ordinal == 1 && seeds == BatchSeedStrategy.Fixed && maps == BatchMapStrategy.Fixed)
                {
                    Assert.That(record.WinningTeam, Is.EqualTo(records[0].WinningTeam));
                    Assert.That(record.DurationTicks, Is.EqualTo(records[0].DurationTicks));
                    Assert.That(record.DurationSeconds, Is.EqualTo(records[0].DurationSeconds));
                    CollectionAssert.AreEqual(records[0].Seats, record.Seats);
                }
                else AssertAgainstSingleMatch(expected, record);
            }
            Assert.That(runner.Status, Is.EqualTo(BatchRunStatus.Completed));
        }

        [Test]
        public void ScaleArchiveCannotBeMistakenForOrdinaryResultsInEitherCsv()
        {
            File.WriteAllText(LedgerPath, @"{""Version"":2,""Records"":[
                {""Scenario"":""Scale4v4"",""SeatsPerTeam"":4,""Seats"":[{""Won"":true},{""TeamIndex"":1}]}]}");
            BatchMatchLedger.Load(LedgerPath).ExportCsv(directory);
            foreach (var file in new[] { "matches.csv", "summary.csv" })
            {
                var rows = File.ReadAllLines(Path.Combine(directory, file));
                Assert.That(rows[0], Does.EndWith(",AtlasOpening,Scenario"));
                Assert.That(rows.Skip(1), Is.All.EndsWith(",LegacyC0,Scale4v4"));
                Assert.That(rows.Skip(1), Is.All.EndsWith(",Scale4v4"));
            }
        }

        [Test]
        public void LedgerReloadAndCsvPreserveBothAggregations()
        {
            File.WriteAllText(LedgerPath, @"{""Version"":1,""Records"":[
                {""SeatsPerTeam"":2,""MapId"":""A, B"",""WinningTeam"":0,""DurationSeconds"":2.5,""Seats"":[
                    {""Won"":true,""SpawnAnchorX"":2,""SpawnAnchorZ"":3},
                    {""Won"":true,""SpawnSlot"":1},
                    {""Faction"":1,""TeamIndex"":1,""SpawnSide"":1},
                    {""Faction"":2,""TeamIndex"":1,""SpawnSide"":1,""SpawnSlot"":1}]},
                {""SeatsPerTeam"":2,""WinningTeam"":0,""DurationSeconds"":5.5,""Seats"":[
                    {""Faction"":1,""Won"":true,""SpawnAnchorX"":2,""SpawnAnchorZ"":3},
                    {""Faction"":2,""Won"":true,""SpawnSlot"":1},
                    {""TeamIndex"":1,""SpawnSide"":1,""SpawnAnchorX"":8},
                    {""TeamIndex"":1,""SpawnSide"":1,""SpawnSlot"":1}]}]}");
            var ledger = BatchMatchLedger.Load(LedgerPath);
            var summary = ledger.Summarize();
            var atlas = summary.Factions[Faction.Atlas];
            Assert.That(atlas.Games, Is.EqualTo(4));
            Assert.That(atlas.Wins, Is.EqualTo(2));
            Assert.That(atlas.WinRate, Is.EqualTo(0.5));
            Assert.That(atlas.AverageDurationSeconds, Is.EqualTo(4));
            var matchup = summary.Matchups[("Atlas+Atlas", "Lattice+Amalgam")];
            Assert.That(matchup.MatchCount, Is.EqualTo(2));
            Assert.That(matchup.SideAWins, Is.EqualTo(1));
            Assert.That(matchup.SideBWins, Is.EqualTo(1));
            Assert.That(matchup.SideAWinRate, Is.EqualTo(0.5));
            Assert.That(matchup.SideBWinRate, Is.EqualTo(0.5));
            Assert.That(matchup.AverageDurationSeconds, Is.EqualTo(4));
            var position = summary.SpawnPositions[(MapPreset.TwinStraits, 2, 0, 0)];
            Assert.That(position.Anchor, Is.EqualTo((2, 3)));
            Assert.That(position.Games, Is.EqualTo(2));
            Assert.That(position.Wins, Is.EqualTo(2));
            Assert.That(position.WinRate, Is.EqualTo(1));
            Assert.That(position.AverageDurationSeconds, Is.EqualTo(4));
            Assert.That(summary.SpawnPositions[(MapPreset.TwinStraits, 2, 1, 0)].Anchor, Is.Null);

            var previous = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                ledger.ExportCsv(directory);
            }
            finally { CultureInfo.CurrentCulture = previous; }
            var rows = File.ReadAllLines(Path.Combine(directory, "matches.csv"));
            Assert.That(rows.Length, Is.EqualTo(9));
            Assert.That(rows.Skip(1), Is.All.EndsWith(",Legacy"));
            Assert.That(rows[1], Does.Contain("\"A, B\""));
            Assert.That(rows[1], Does.Contain(",2.5,"));
            Assert.That(rows[1], Does.Contain(",Atlas,0,0,2,3,"));
            var csv = File.ReadAllText(Path.Combine(directory, "summary.csv"));
            Assert.That(csv, Does.Contain("Matchup,,Atlas+Atlas,Lattice+Amalgam,,,,,,,2,1,0.5,1,0.5,4"));
            Assert.That(csv, Does.Contain("Spawn,,,,TwinStraits,2,0,0,2,3,2,2,1,,,4"));
        }

        [Test]
        public void FailedCommitAndDisposalReleaseBatchResources()
        {
            var previous = NativeLeakDetection.Mode;
            NativeLeakDetection.Mode = NativeLeakDetectionMode.EnabledWithStackTrace;
            try
            {
                var config = MatchLaunchConfig.CreateDefault(1);
                config.SetSeatFaction(4, Faction.Lattice);
                int baseline = World.All.Count;
                int catalogs = Resources.FindObjectsOfTypeAll<UnitCatalogAsset>().Length;
                int definitions = Resources.FindObjectsOfTypeAll<UnitDefinitionAsset>().Length;
                using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 3, BatchSeedStrategy.Fixed), LedgerPath);
                AdvanceOne(runner);
                using (File.Open(LedgerPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    AdvanceOne(runner);
                    Assert.That(runner.Status, Is.EqualTo(BatchRunStatus.SaveFailed));
                    Assert.That(runner.Completed, Is.EqualTo(1));
                    Assert.That(BatchMatchLedger.Load(LedgerPath).Records.Count, Is.EqualTo(1));
                }
                Assert.That(World.All.Count, Is.EqualTo(baseline));
                runner.RetrySave();
                CollectionAssert.AreEqual(new[] { 0, 1 }, BatchMatchLedger.Load(LedgerPath).Records.Select(record => record.Ordinal));
                runner.Advance(1);
                Assert.That(World.All.Count, Is.EqualTo(baseline + 1));
                runner.Dispose();
                Assert.That(runner.Status, Is.EqualTo(BatchRunStatus.Canceled));
                Assert.That(World.All.Count, Is.EqualTo(baseline));
                Assert.That(BatchMatchLedger.Load(LedgerPath).Records.Count, Is.EqualTo(2));
                Assert.That(Resources.FindObjectsOfTypeAll<UnitCatalogAsset>().Length, Is.EqualTo(catalogs));
                Assert.That(Resources.FindObjectsOfTypeAll<UnitDefinitionAsset>().Length, Is.EqualTo(definitions));
            }
            finally { NativeLeakDetection.Mode = previous; }
        }

        [Test]
        public void CliScaleOpeningRequiresAnExplicitScenario()
        {
            string seats = string.Join(",", Enumerable.Range(0, 8).Select(i =>
                $"{{\"SeatIndex\":{i},\"TeamIndex\":{i / 4},\"Faction\":{i % 3}}}"));
            string spec = $"{{\"SeatsPerTeam\":4,\"MatchCount\":2,\"Seats\":[{seats}]}}";
            Assert.That(BatchMatchCli.ParseSpec(spec).ConfigFor(0).ScenarioName, Is.EqualTo("Ordinary"));
            string scale = spec.Insert(1, "\"Scenario\":\"Scale4v4\",");
            Assert.That(BatchMatchCli.ParseSpec(scale).ConfigFor(1).ScenarioName, Is.EqualTo("Scale4v4"));
            Assert.Throws<ArgumentException>(() => BatchMatchCli.ParseSpec(scale.Replace("Scale4v4", "unknown")));
        }

        [Test]
        public void CliSpecPreservesExplicitSeats()
        {
            const string json = @"{""SeatsPerTeam"":2,""BaseSeed"":4294967295,""MapPreset"":2,""MapStrategy"":1,""MatchCount"":3,
                ""Seats"":[{""SeatIndex"":0,""TeamIndex"":1,""Faction"":2},{""SeatIndex"":2,""TeamIndex"":0,""Faction"":1},
                    {""SeatIndex"":4,""TeamIndex"":1,""Faction"":0},{""SeatIndex"":7,""TeamIndex"":0,""Faction"":2}]}";
            var request = BatchMatchCli.ParseSpec(json);
            Assert.That(request.MatchCount, Is.EqualTo(3));
            var config = request.ConfigFor(0);
            Assert.That(config.Seed, Is.EqualTo(uint.MaxValue));
            Assert.That(config.MapPreset, Is.EqualTo(MapPreset.HighCliffs));
            CollectionAssert.AreEqual(new byte[] { 0, 2, 4, 7 }, config.GetAiControlledSeatIndices());
            CollectionAssert.AreEqual(new byte[] { 1, 0, 1, 0 }, config.Seats.Where(seat => seat.Enabled).Select(seat => seat.TeamIndex));
            CollectionAssert.AreEqual(new[] { Faction.Amalgam, Faction.Lattice, Faction.Atlas, Faction.Amalgam },
                config.Seats.Where(seat => seat.Enabled).Select(seat => seat.Faction));
            Assert.That(request.ConfigFor(1).MapPreset, Is.EqualTo(MapPreset.TwinStraits));
            Assert.That(request.ConfigFor(1).Seed, Is.Zero);
            Assert.That(request.ConfigFor(2).MapPreset, Is.EqualTo(MapPreset.SplitBasin));
            Assert.Throws<ArgumentException>(() => BatchMatchCli.ParseSpec(json.Replace("\"SeatIndex\":7", "\"SeatIndex\":4")));
            Assert.Throws<ArgumentException>(() => BatchMatchCli.ParseSpec(json.Replace("7,\"TeamIndex\":0", "7,\"TeamIndex\":1")));
            Assert.Throws<ArgumentException>(() => BatchMatchCli.ParseSpec(json.Replace("\"MapPreset\":2", "\"MapPreset\":9")));
            Assert.Throws<ArgumentOutOfRangeException>(() => BatchMatchCli.ParseSpec(json.Replace("\"MatchCount\":3", "\"MatchCount\":0")));
        }

        private static void AdvanceOne(BatchMatchRunner runner)
        {
            int before = runner.Completed;
            for (int ticks = 0; ticks < TickLimit && runner.Completed == before && runner.Status == BatchRunStatus.Running; ticks += 128)
                runner.Advance(128);
            Assert.That(runner.Status, Is.Not.EqualTo(BatchRunStatus.Failed), runner.Error?.ToString());
            Assert.That(runner.Completed > before || runner.Status == BatchRunStatus.SaveFailed, Is.True,
                $"Match {before} exceeded {TickLimit} ticks.");
        }

        private static void AssertAgainstSingleMatch(MatchLaunchConfig config, BatchMatchRecord record)
        {
            var map = config.BuildMap();
            var mapBlob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            BlobAssetReference<UnitCatalogBlob> catalog = default;
            try
            {
                var asset = UnitRosterFactory.CreateDefaultCatalog();
                try { catalog = UnitCatalogBlob.Create(asset, Allocator.Persistent); }
                finally
                {
                    foreach (var definition in asset.Definitions) Object.DestroyImmediate(definition);
                    Object.DestroyImmediate(asset);
                }

                using var world = new World("Single match reference");
                var manager = world.EntityManager;
                manager.AddComponentData(manager.CreateEntity(), new MapBlueprintSingleton { Blueprint = mapBlob });
                manager.AddComponentData(manager.CreateEntity(), new UnitCatalogSingleton { Catalog = catalog });
                var setup = config.BuildMatchSetup(map, catalog);
                var match = MatchSpawner.Start(manager, setup);
                StrategicAi.Attach(manager, match, config.Seed, config.GetAiControlledSeatIndices());
                manager.AddComponentData(match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
                var group = world.GetOrCreateSystemManaged<FixedStepSimulationSystemGroup>();
                group.RateManager = null;
                group.AddSystemToUpdateList(world.CreateSystem(typeof(LandCombatSystem)));
                group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<DoctrineOutcomeSystem>());
                group.AddSystemToUpdateList(world.CreateSystem(typeof(EconomySystem)));
                group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<StrategicAiSystem>());
                group.AddSystemToUpdateList(world.CreateSystem(typeof(LatticeTopologySystem)));
                group.SortSystems();
                var state = manager.GetComponentData<MatchState>(match);
                while (!state.Finished && state.Tick < TickLimit)
                {
                    world.SetTime(new TimeData((state.Tick + 1d) / MatchState.TickRate, 1f / MatchState.TickRate));
                    group.Update();
                    var next = manager.GetComponentData<MatchState>(match);
                    Assert.That(next.Tick, Is.EqualTo(state.Tick + 1));
                    state = next;
                }
                Assert.That(state.Finished, Is.True);
                Assert.That(record.WinningTeam, Is.EqualTo(state.WinningTeam));
                Assert.That(record.DurationTicks, Is.EqualTo(state.Tick));
                Assert.That(record.DurationSeconds, Is.EqualTo(state.MatchElapsedSeconds).Within(1e-9));
                Assert.That(record.Seats.Length, Is.EqualTo(setup.Seats.Length));
                var slots = new int[2];
                foreach (var start in setup.Seats)
                {
                    var row = record.Seats.Single(seat => seat.SeatIndex == start.SeatIndex);
                    var stateRow = manager.GetBuffer<SeatState>(match).AsNativeArray().ToArray().Single(seat => seat.SeatIndex == start.SeatIndex);
                    var eco = manager.GetBuffer<SeatEconomy>(match).AsNativeArray().ToArray().Single(seat => seat.SeatIndex == start.SeatIndex);
                    var ledger = manager.GetBuffer<SeatLedger>(match).AsNativeArray().ToArray().Single(seat => seat.SeatIndex == start.SeatIndex);
                    Assert.That(row.Faction, Is.EqualTo(start.Faction));
                    Assert.That(row.TeamIndex, Is.EqualTo(start.TeamIndex));
                    Assert.That(row.SpawnSide, Is.EqualTo(start.TeamIndex));
                    Assert.That(row.SpawnSlot, Is.EqualTo(slots[start.TeamIndex]++));
                    Assert.That((row.SpawnAnchorX, row.SpawnAnchorZ), Is.EqualTo((start.Anchor.x, start.Anchor.y)));
                    Assert.That(row.Won, Is.EqualTo(row.TeamIndex == state.WinningTeam));
                    Assert.That(row.Eliminated, Is.EqualTo(stateRow.LiveCores == 0));
                    Assert.That(row.EliminationTick, Is.EqualTo(stateRow.EliminationTick));
                    Assert.That(row.LiveCoresRemaining, Is.EqualTo(stateRow.LiveCores));
                    Assert.That(row.UnitsBuilt, Is.EqualTo(ledger.Land.Built + ledger.SeaSurface.Built + ledger.Submerged.Built + ledger.Air.Built));
                    Assert.That(row.UnitsLost, Is.EqualTo(ledger.Lost));
                    Assert.That(row.UnitsKilled, Is.EqualTo(ledger.Killed));
                    Assert.That(row.TotalDamageDealt, Is.EqualTo(ledger.TotalDamageDealt).Within(1e-9));
                    Assert.That(row.MassKilled, Is.EqualTo(ledger.MassKilled).Within(1e-9));
                    Assert.That(row.MassLost, Is.EqualTo(ledger.MassLost).Within(1e-9));
                    Assert.That(row.TotalMassAcquired, Is.EqualTo(eco.TotalMassAcquired).Within(1e-9));
                    Assert.That(row.TotalMassReclaimed, Is.EqualTo(eco.TotalMassReclaimed).Within(1e-9));
                    Assert.That(row.TotalMassLoss, Is.EqualTo(eco.TotalMassRetoolAndOverflowLoss).Within(1e-9));
                    Assert.That(row.TotalEnergyGenerated, Is.EqualTo(eco.TotalEnergyGenerated).Within(1e-9));
                    Assert.That(row.ShieldDamageIntercepted, Is.EqualTo(eco.ShieldDamageIntercepted).Within(1e-9));
                }
            }
            finally
            {
                if (catalog.IsCreated) catalog.Dispose();
                mapBlob.Dispose();
            }
        }
    }
}

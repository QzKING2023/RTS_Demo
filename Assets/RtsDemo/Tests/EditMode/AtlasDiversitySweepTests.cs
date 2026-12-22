using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasDiversitySweepTests
    {
        [Serializable]
        sealed class PairArchive
        {
            public int Version = 2;
            public BatchMatchRecord[] Records = new BatchMatchRecord[2];
        }

        static MatchLaunchConfig Duel(AtlasProfileMode mode)
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(17);
            config.AtlasProfileMode = mode;
            return config;
        }

        static List<TickDigest> Trace(MatchLaunchConfig config, UnitCatalogAsset catalog, int ticks)
        {
            using var game = new SpectatorEntryFixture(config, catalog);
            var trace = new List<TickDigest>(ticks);
            for (int i = 0; i < ticks; i++)
            {
                game.Step();
                trace.Add(TickDigest.Capture(game.Manager, game.Match));
            }
            return trace;
        }

        static void Finish(BatchMatchRunner runner)
        {
            while (runner.Status == BatchRunStatus.Running) runner.Advance(256);
            Assert.That(runner.Status, Is.EqualTo(BatchRunStatus.Completed), runner.Error?.ToString());
            Assert.That(runner.Completed, Is.EqualTo(runner.Target));
        }

        [Test]
        public void MacroFingerprintLeavesSimulationTickDigestIdentical()
        {
            var config = Duel(AtlasProfileMode.Seeded);
            var expected = Trace(config, null, 450);
            var actual = new List<TickDigest>(450);
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "match.json");
                using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 1, maxTicks: 450), path);
                runner.TickCompleted += (manager, match) => actual.Add(TickDigest.Capture(manager, match));
                Finish(runner);
                Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
                var record = BatchMatchLedger.Load(path).Records[0];
                Assert.That(record.DurationTicks, Is.EqualTo(450));
                Assert.That(record.TimedOut, Is.True);
                Assert.That(record.WinningTeam, Is.EqualTo(-1));
                Assert.That(record.Seats.Length, Is.EqualTo(2));
                foreach (var seat in record.Seats)
                {
                    Assert.That(seat.Won, Is.False);
                    Assert.That(seat.Macro.Archetype, Is.Not.Zero);
                    Assert.That(seat.Macro.FirstMineTick, Is.Positive);
                    Assert.That(seat.Macro.FirstThreeMinesHash, Is.Not.Zero);
                    Assert.That(seat.Macro.MassAcquiredAt180s, Is.EqualTo(seat.TotalMassAcquired));
                    Assert.That(seat.Macro.UnitsLostAt360s, Is.EqualTo(seat.UnitsLost));
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void MacroObserverExcludesWreckageAndGuardsMissingWeaponState()
        {
            var config = Duel(AtlasProfileMode.Seeded);
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            try
            {
                using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 1, maxTicks: 15), path);
                runner.TickCompleted += (manager, match) =>
                {
                    if (runner.CurrentTick != 14) return;
                    using var catalogs = manager.CreateEntityQuery(ComponentType.ReadOnly<UnitCatalogSingleton>());
                    var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
                    Assert.That(catalog.Value.TryGetById(123, out var artillery), Is.True);
                    var state = manager.GetComponentData<MatchState>(match);

                    // 只提供观察器需要的组件。缺少 Health 的样本不会进入下一刻的战斗结算。
                    Entity AddArtillery(byte seat)
                    {
                        var entity = manager.CreateEntity(typeof(SimId), typeof(UnitIdentity),
                            typeof(UnitSeatTeam), typeof(UnitPose));
                        manager.SetComponentData(entity, new SimId { Value = ++state.NextSimId });
                        manager.SetComponentData(entity, artillery.Identity);
                        manager.SetComponentData(entity, new UnitSeatTeam
                        {
                            SeatIndex = seat, TeamIndex = config.Seats[seat].TeamIndex
                        });
                        return entity;
                    }

                    AddArtillery(0);
                    manager.AddComponentData(AddArtillery(4), new Wreckage
                    {
                        MassValue = artillery.Combat.MassCost * artillery.WreckageFraction
                    });
                    manager.AddComponentData(AddArtillery(4), new WeaponState { ShotCount = 1 });
                    manager.SetComponentData(match, state);
                };
                Finish(runner);
                var seats = runner.Ledger.Records[0].Seats;
                var unarmed = Array.Find(seats, seat => seat.SeatIndex == 0).Macro;
                var fired = Array.Find(seats, seat => seat.SeatIndex == 4).Macro;
                Assert.That(unarmed.SettleArtilleryBuilt, Is.EqualTo(1));
                Assert.That(unarmed.SettleArtilleryFired, Is.Zero);
                Assert.That(fired.SettleArtilleryBuilt, Is.EqualTo(1));
                Assert.That(fired.SettleArtilleryFired, Is.EqualTo(1));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void ShallowWaterStructureDoesNotCountAsNavalMobile()
        {
            var config = Duel(AtlasProfileMode.Seeded);
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            try
            {
                using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 1, maxTicks: 15), path);
                runner.TickCompleted += (manager, match) =>
                {
                    if (runner.CurrentTick != 14) return;
                    var ledger = manager.GetBuffer<SeatLedger>(match);
                    for (int i = 0; i < ledger.Length; i++)
                    {
                        if (ledger[i].SeatIndex != 0) continue;
                        var row = ledger[i];
                        row.SeaSurface.Built++;
                        ledger[i] = row;
                    }
                };
                Finish(runner);
                var macro = Array.Find(runner.Ledger.Records[0].Seats, seat => seat.SeatIndex == 0).Macro;
                Assert.That(macro.SeaSurfaceBuilt, Is.GreaterThanOrEqualTo(1));
                Assert.That(macro.NavalMobileBuilt, Is.Zero);
                Assert.That(macro.FirstNavalModuleTick, Is.Zero);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test, Timeout(1500000)]
        public void RunDiversitySweep()
        {
            string folder = Environment.GetEnvironmentVariable("RTS_DIVERSITY_OUT");
            if (string.IsNullOrEmpty(folder)) return;
            uint limit = uint.Parse(Environment.GetEnvironmentVariable("RTS_DIVERSITY_LIMIT") ?? "36000");
            int seeded = int.Parse(Environment.GetEnvironmentVariable("RTS_DIVERSITY_SEEDS") ?? "16");
            int baseline = int.Parse(Environment.GetEnvironmentVariable("RTS_DIVERSITY_BASELINE_SEEDS") ?? "8");
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Directory.CreateDirectory(folder);

            void RunGroup(string file, AtlasProfileMode mode, int count)
            {
                var request = new BatchMatchRequest(Duel(mode), count, BatchSeedStrategy.Incrementing, maxTicks: limit);
                using var runner = BatchMatchRunner.Start(request, Path.Combine(folder, file), catalog);
                Finish(runner);
            }

            RunGroup("baseline.json", AtlasProfileMode.Standard, baseline);
            RunGroup("seeded.json", AtlasProfileMode.Seeded, seeded);
            var pair = new PairArchive();
            for (int i = 0; i < 2; i++)
            {
                var config = Duel(AtlasProfileMode.Seeded);
                config.SetSeatProfileMode(0, i == 0 ? AtlasProfileMode.Aggro : AtlasProfileMode.Tech);
                config.SetSeatProfileMode(4, i == 0 ? AtlasProfileMode.Tech : AtlasProfileMode.Aggro);
                var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, maxTicks: limit);
                string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    using var runner = BatchMatchRunner.Start(request, path, catalog);
                    Finish(runner);
                    pair.Records[i] = runner.Ledger.Records[0];
                    pair.Records[i].Ordinal = i;
                }
                finally
                {
                    File.Delete(path);
                }
            }
            File.WriteAllText(Path.Combine(folder, "symmetry.json"), JsonUtility.ToJson(pair));

            const int ticks = 1800;
            var expected = Trace(Duel(AtlasProfileMode.Seeded), catalog, ticks);
            var actual = Trace(Duel(AtlasProfileMode.Seeded), catalog, ticks);
            string difference = TickDigest.FirstDifference(expected, actual);
            string first = "null";
            if (difference != null)
                for (int i = 0; i < ticks; i++)
                    if (TickDigest.FirstDifference(new[] { expected[i] }, new[] { actual[i] }) != null)
                    {
                        first = (i + 1).ToString();
                        break;
                    }
            string passed = difference == null ? "true" : "false";
            File.WriteAllText(Path.Combine(folder, "determinism.json"),
                $"{{\"seed\":17,\"ticks\":{ticks},\"passed\":{passed},\"first_diff_tick\":{first}}}");
            Assert.That(difference, Is.Null);
        }
    }
}

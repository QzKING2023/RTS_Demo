using System;
using System.Diagnostics;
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
    public class CanalValidationBenchmark
    {
        internal const int Warmup = 600, Last = 1200;
        internal static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

        [Test, Timeout(900000)]
        public void CheckConfigurationOrRunSelectedBattle()
        {
            var started = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var config = AtlasAlliedReplayTests.ReplayConfig(3, 73);
            Assert.That(config.MapPreset, Is.EqualTo(MapPreset.CrossfireCanal));
            Assert.That(config.GetAiControlledSeatIndices(), Is.EqualTo(new byte[] { 0, 1, 2, 4, 5, 6 }));
            Assert.That(MatchLaunchConfig.AtlasBaselineVersion, Is.EqualTo(8));
            Assert.That(MatchState.TickRate, Is.EqualTo(30));
            // 常规测试只核对配置。受控部署需要项目的限时入口显式传入全新的目录。
            var root = Environment.GetEnvironmentVariable("RTS_CANAL_VALIDATION");
            if (root == null) return;
            Assert.That(root, Is.Not.Empty);
            Assert.That(Directory.Exists(root), Is.False);
            Directory.CreateDirectory(root);
            try
            {
                var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
                Assert.That(catalog, Is.Not.Null);
                var report = new Report
                {
                    StartUtcMs = started, Unity = Application.unityVersion, Processor = SystemInfo.processorType,
                    Map = config.MapPreset.ToString(), Seed = config.Seed, Version = MatchLaunchConfig.AtlasBaselineVersion,
                    Opening = config.AtlasOpening.ToString(), WarmupTicks = Warmup, LastTick = Last
                };
                Run(root, config, catalog, true, report.Reference);
                Run(root, config, catalog, false, report.Optimized);
                report.EndUtcMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                File.WriteAllText(Path.Combine(root, "report.json"), JsonUtility.ToJson(report, true));
            }
            catch (Exception error)
            {
                File.WriteAllText(Path.Combine(root, "error.txt"), error.ToString());
                throw;
            }
        }

        [Serializable]
        sealed class Report
        {
            public long StartUtcMs, EndUtcMs;
            public string Unity, Processor, Map, Opening;
            public uint Seed;
            public int Version, WarmupTicks, LastTick;
            public Pair Reference = new(), Optimized = new();
        }

        [Serializable]
        sealed class Pair
        {
            public double TotalMs, PlainMs;
            public CanalTiming Ordinary = new(), Batch = new();
        }

        static void Run(string root, MatchLaunchConfig config, UnitCatalogAsset catalog, bool reference, Pair pair)
        {
            var clock = Stopwatch.StartNew();
            var path = Path.Combine(root, reference ? "reference" : "optimized");
            string Folder(string name) => Directory.CreateDirectory(Path.Combine(path, name)).FullName;
            var plain = Folder("plain");
            WithoutObservers(plain, config, catalog, reference);
            pair.PlainMs = clock.Elapsed.TotalMilliseconds;

            var ordinary = Folder("ordinary");
            using (var game = new SpectatorEntryFixture(config, catalog))
            using (var run = new CanalEntry(ordinary, config, reference, pair.Ordinary, plain, batch: false))
            {
                run.Start(game.Manager, game.Match);
                for (int i = 0; i < Last; i++)
                {
                    game.Step();
                    run.Sample(game.Manager, game.Match);
                }
                run.Complete();
            }
            pair.Ordinary.TotalMs = clock.Elapsed.TotalMilliseconds - pair.PlainMs;
            var batchPath = Folder("batch");
            var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed);
            using (var batch = BatchMatchRunner.Start(request, Path.Combine(batchPath, "batch.json"), catalog))
            using (var run = new CanalEntry(batchPath, config, reference, pair.Batch, ordinary, batch: true))
            {
                batch.MatchStarted += run.Start;
                batch.TickCompleted += run.Sample;
                batch.Advance(Last);
                if (batch.Error != null) throw new InvalidDataException("固定批量入口未能完成核对。", batch.Error);
                Assert.That(batch.Status, Is.EqualTo(BatchRunStatus.Running));
                Assert.That(batch.FirstOrders, Is.Null);
                run.Complete();
            }
            pair.TotalMs = clock.Elapsed.TotalMilliseconds;
            pair.Batch.TotalMs = pair.TotalMs - pair.PlainMs - pair.Ordinary.TotalMs;
            File.WriteAllText(Path.Combine(path, "timing.json"), JsonUtility.ToJson(pair, true));
        }

        // 不安装战报观察器，只读原有全量状态和仿真自带的命令，供记录开关对照和分歧定位。
        static void WithoutObservers(string path, MatchLaunchConfig config, UnitCatalogAsset catalog, bool reference)
        {
            using var game = new SpectatorEntryFixture(config, catalog);
            CanalDeployment.Deploy(game.Manager, game.Match);
            using var files = new AlliedReplayFiles(path);
            var states = files.Table("states", TickDigest.CsvHeader);
            var scratch = new TickDigest.BattleHistory(reference);
            for (int i = 0; i <= Warmup; i++)
            {
                if (i > 0) game.Step();
                var state = game.State;
                if (state.Tick != i || state.Finished || state.WinningTeam != -1)
                    throw new InvalidDataException($"记录关闭时，第 {i} 刻未按预期推进。");
                states.WriteLine(TickDigest.Capture(game.Manager, game.Match, scratch).CsvRow());
            }
            var actions = files.Table("actions", AlliedReplay.ActionFields);
            foreach (var item in game.Manager.GetBuffer<AiDoctrineEvent>(game.Match, true))
                if (item.EventKind != AiEventKind.TacticalAssignment)
                    actions.WriteLine(AlliedReplay.ActionRow(item));
        }
    }
}

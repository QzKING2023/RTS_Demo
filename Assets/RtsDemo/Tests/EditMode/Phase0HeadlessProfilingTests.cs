using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class Phase0HeadlessProfilingTests
    {
        const int Window = 9000;
        const uint Seed = 17;

        [Serializable] public struct Decision
        {
            public uint Tick;
            public int Seats;
            public long Bytes, AllocEvents;
            public double Ms;
        }

        [Serializable] public class Metric
        {
            public string Name;
            public int Calls;
            public long Bytes, AllocEvents;
            public double TotalMs;
            public TimingSummary Timing;
            [NonSerialized] public List<double> Samples;
        }

        [Serializable] public class Run
        {
            public bool Observer;
            public string AllocationCounter;
            public double WallSeconds, TicksPerSecond;
            public TimingSummary Ticks;
            public List<Metric> Stages = new();
            public List<Decision> Decisions = new(Window);
        }

        [Serializable] public class Comparison
        {
            public string Map, FirstDifference, UnityVersion, Processor, AllocationCounter;
            public uint LaunchSeed = Seed;
            public int TickCount, DigestsCompared;
            public bool ZeroDrift;
            public Run Enabled, Disabled;
            public double ThroughputGainPercent;
        }

        [Test]
        public void ObserverAndDiagnosticsPreserveTicks()
        {
            var result = Compare(1, 45, Path.GetTempPath());
            Assert.That(result.ZeroDrift, Is.True, result.FirstDifference);
            Assert.That(result.Enabled.Stages.Find(s => s.Name == "Observer").Calls, Is.EqualTo(45));
            Assert.That(result.Disabled.Stages.Find(s => s.Name == "Observer").Calls, Is.Zero);
            Assert.That(result.Disabled.Decisions.Count, Is.GreaterThanOrEqualTo(3));
            Assert.That(StageDiagnostics.Enabled, Is.False);
        }

        [Test]
        public void AtlasScaleUsesFormalSeatsAndFrameStages()
        {
            foreach (int size in new[] { 3, 4 })
            {
                var args = BenchmarkArguments.Parse("-benchmark4v4", "-atlasScale", size.ToString(),
                    "-seed", "17", "-report", "report.json");
                Assert.That(args.Errors, Is.Empty);
                var config = args.LaunchConfig();
                Assert.That(config.SeatsPerTeam, Is.EqualTo(size));
                Assert.That(config.MapPreset, Is.EqualTo(size == 3 ? MapPreset.CrossfireCanal : MapPreset.SetonsIsthmus));
                var report = new BenchmarkReportData();
                report.DescribeScenario(args, config);
                Assert.That(Array.FindAll(config.Seats, s => s.Enabled && s.Faction == Faction.Atlas).Length,
                    Is.EqualTo(2 * size));
                Assert.That(report.SeatFactions.Split(',').Length, Is.EqualTo(2 * size));
                try
                {
                    report.StartStageCapture();
                    report.RecordTick(new ClashTickSample { Tick = 1 }, 1);
                    report.RecordFrame(1, 16, 0);
                }
                finally { report.StopStageCapture(); }
                Assert.That(report.Stages[(int)Stage.Apply].Unit, Is.EqualTo("Tick"));
                Assert.That(report.Stages[(int)Stage.Projectile].Unit, Is.EqualTo("Tick"));
                Assert.That(report.Stages[(int)Stage.AppearanceSync].Unit, Is.EqualTo("Frame"));
            }
        }

        [Test]
        public void RunPhase0HeadlessProfile()
        {
            string output = Environment.GetEnvironmentVariable("RTS_PHASE0_HEADLESS_PROFILE_OUT");
            if (string.IsNullOrEmpty(output)) Assert.Ignore("仅通过双账本专项入口运行。");
            int size = int.Parse(Environment.GetEnvironmentVariable("RTS_PHASE0_HEADLESS_SEATS"));
            Assert.That(size, Is.InRange(1, 2));
            var result = Compare(size, Window, Path.GetDirectoryName(output));
            File.WriteAllText(output, JsonUtility.ToJson(result, true));
            Assert.That(result.ZeroDrift, Is.True, result.FirstDifference);
        }

        [Serializable] sealed class SimulationProfile
        {
            public int SpawnUnits, MinMobile = int.MaxValue, MaxMobile, Samples, PeakProjectiles;
            public uint Seed, FirstTick, LastTick;
            public string Map, SeatFactions, StageAccounting;
            public bool StrategicAI;
            public CanalTeamLoad Alpha = new(), Bravo = new();
            public List<Metric> Stages = new();
        }

        // 两队各两席晶格网络、两席融聚母群。前排子格宽 2 米，放不下阿特拉斯 T3 攻城机甲。
        const string SimulationFactions = "Lattice,Amalgam,Lattice,Amalgam,Lattice,Amalgam,Lattice,Amalgam";

        static BenchmarkArguments SimulationArguments(string output)
        {
            var args = BenchmarkArguments.Parse("-benchmark4v4", "-report", output, "-screenshotDir",
                Path.GetDirectoryName(output), "-scenario", "Combat", "-factions", SimulationFactions,
                "-map", "TwinStraits", "-seed", "42", "-spawnUnits", "3600", "-targetUnits", "3000");
            Assert.That(args.Errors, Is.Empty);
            return args;
        }

        static string PrepareSimulation(SpectatorEntryFixture game)
        {
            var manager = game.Manager;
            Assert.That(manager.HasComponent<StrategicAiSeed>(game.Match), Is.False);
            Assert.That(manager.HasBuffer<AiControlledSeat>(game.Match), Is.False);
            manager.World.GetExistingSystemManaged<StrategicAiSystem>().Enabled = false;
            manager.World.GetExistingSystemManaged<DoctrineOutcomeSystem>().Enabled = false;
            if (!manager.HasBuffer<ProjectileEvidence>(game.Match)) manager.AddBuffer<ProjectileEvidence>(game.Match);
            var factions = new string[8];
            foreach (var seat in manager.GetBuffer<SeatState>(game.Match, true))
                factions[seat.SeatIndex] = seat.Faction.ToString();
            string actual = string.Join(",", factions);
            Assert.That(actual, Is.EqualTo(SimulationFactions));
            return actual;
        }

        [Test]
        public void Phase2SimulationDeploysWithoutStrategicAI()
        {
            var args = SimulationArguments(Path.Combine(Path.GetTempPath(), "report.json"));
            using var game = new SpectatorEntryFixture(args.LaunchConfig());
            PrepareSimulation(game);
            using var sampler = new ClashMetricsSampler(game.Manager, game.Match);
            game.Step();
            var sample = sampler.Sample();
            Assert.That(sample.LiveMobileUnits, Is.EqualTo(3600));
            Assert.That(sample.LiveSeats, Is.EqualTo(8));
            Assert.That(game.Manager.World.GetExistingSystemManaged<StrategicAiSystem>().Enabled, Is.False);
            Assert.That(game.Manager.World.GetExistingSystemManaged<DoctrineOutcomeSystem>().Enabled, Is.False);
        }

        [Test]
        public void RunPhase2SimulationProfile()
        {
            string output = Environment.GetEnvironmentVariable("RTS_PHASE2_SIMULATION_OUT");
            if (string.IsNullOrEmpty(output)) Assert.Ignore("仅通过基础模拟专项入口运行。");
            const int warmup = 300, window = 600;
            var args = SimulationArguments(output);
            using var game = new SpectatorEntryFixture(args.LaunchConfig());
            var manager = game.Manager;
            var result = new SimulationProfile
            {
                Seed = args.Seed, Map = args.Map.ToString(), SeatFactions = PrepareSimulation(game),
                StageAccounting = "陆战总耗时包含其他阶段，战斗结算包含开火前索敌和弹体处理，不能相加。" +
                    "批量索敌仅含移动前和开火前的批量调用，不含单个射手重新选取目标。"
            };
            var ai = manager.World.GetExistingSystemManaged<StrategicAiSystem>();
            var doctrine = manager.World.GetExistingSystemManaged<DoctrineOutcomeSystem>();
            var teams = new CanalTeamLoad[8];
            foreach (var seat in manager.GetBuffer<SeatState>(game.Match, true))
                teams[seat.SeatIndex] = seat.TeamIndex == 0 ? result.Alpha : result.Bravo;
            using var sampler = new ClashMetricsSampler(manager, game.Match);
            var stages = new[] { Stage.LandCombat, Stage.SpatialIndex, Stage.PathAndFlow, Stage.Intelligence,
                Stage.Targeting, Stage.MovementAndConflicts, Stage.CombatResolution, Stage.Projectile };
            foreach (var stage in stages)
                result.Stages.Add(new Metric { Name = stage.ToString(), Samples = new List<double>(window) });
            Assert.That(StageDiagnostics.Enabled, Is.False);
            try
            {
                for (int i = 1; i <= warmup + window; i++)
                {
                    if (i == warmup + 1) StageDiagnostics.Begin();
                    game.Step();
                    var sample = sampler.Sample();
                    if (i == 1) result.SpawnUnits = sample.LiveMobileUnits;
                    result.StrategicAI |= ai.Enabled || doctrine.Enabled ||
                        StageDiagnostics.ConsumeMs(Stage.StrategicAI) > 0 || StageDiagnostics.ConsumeMs(Stage.Doctrine) > 0;
                    if (result.StrategicAI || result.SpawnUnits != args.SpawnUnits ||
                        sample.LiveMobileUnits < args.TargetUnits || sample.LiveSeats != 8)
                    {
                        result.MinMobile = Math.Min(result.MinMobile, sample.LiveMobileUnits);
                        Assert.Fail($"第 {i} 刻配置或负载不符，存活机动单位 {sample.LiveMobileUnits}，席位 {sample.LiveSeats}。");
                    }
                    if (i <= warmup) continue;
                    if (result.Samples++ == 0) result.FirstTick = sample.Tick;
                    result.LastTick = sample.Tick;
                    result.MinMobile = Math.Min(result.MinMobile, sample.LiveMobileUnits);
                    result.MaxMobile = Math.Max(result.MaxMobile, sample.LiveMobileUnits);
                    result.PeakProjectiles = Math.Max(result.PeakProjectiles, sample.TickPeakInFlightProjectiles);
                    for (int j = 0; j < stages.Length; j++)
                        result.Stages[j].Samples.Add(StageDiagnostics.ConsumeMs(stages[j]));
                    foreach (var e in manager.GetBuffer<ProjectileEvidence>(game.Match, true))
                    {
                        if (e.Tick != sample.Tick) Assert.Fail("弹体记录跨刻。");
                        teams[e.Seat].Record(result.Samples, e);
                    }
                    result.Alpha.EndTick(result.Samples);
                    result.Bravo.EndTick(result.Samples);
                    if (result.Samples >= 5 * MatchState.TickRate && !(result.Alpha.Sustained && result.Bravo.Sustained))
                        Assert.Fail($"第 {i} 刻前五秒内双向开火或实际伤害中断。");
                }
            }
            finally
            {
                StageDiagnostics.End();
                foreach (var metric in result.Stages)
                {
                    metric.Timing = TimingSummary.From(metric.Samples);
                    metric.TotalMs = metric.Timing.MeanMs * metric.Timing.Count;
                }
                File.WriteAllText(output, JsonUtility.ToJson(result, true));
            }
        }

        static Comparison Compare(int size, int ticks, string directory)
        {
            var config = MatchLaunchConfig.CreateAtlasMatch(size, Seed);
            var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, maxTicks: (uint)ticks);
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            var result = new Comparison { Map = config.MapPreset.ToString(), TickCount = ticks,
                UnityVersion = Application.unityVersion, Processor = SystemInfo.processorType };

            // 先比对普通入口与关掉观察器、开启诊断的入口。独立计时的两局都不生成摘要。
            var expected = new List<TickDigest>(ticks + 1);
            var actual = new List<TickDigest>(ticks + 1);
            Execute(true, expected, false);
            Execute(false, actual, true);
            result.FirstDifference = TickDigest.FirstDifference(expected, actual);
            result.DigestsCompared = Math.Min(expected.Count, actual.Count);
            result.ZeroDrift = result.FirstDifference == null && result.DigestsCompared == ticks + 1;
            if (!result.ZeroDrift) return result;
            result.Enabled = Execute(true, null, true);
            result.Disabled = Execute(false, null, true);
            result.AllocationCounter = result.Enabled.AllocationCounter;
            result.ThroughputGainPercent = 100 * (result.Disabled.TicksPerSecond / result.Enabled.TicksPerSecond - 1);
            return result;

            Run Execute(bool observer, List<TickDigest> trace, bool profile)
            {
                string path = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".json");
                using var runner = BatchMatchRunner.Start(request, path, catalog);
                runner.DisableObserverForProfile = !observer;
                var run = new Run { Observer = observer };
                var durations = new List<double>(ticks);
                long start = 0;
                if (trace != null)
                {
                    var history = new TickDigest.BattleHistory();
                    void Digest(EntityManager manager, Entity match) => trace.Add(TickDigest.Capture(manager, match, history));
                    runner.MatchStarted += Digest;
                    runner.TickCompleted += Digest;
                }
                else
                {
                    for (Stage stage = 0; stage < Stage.Presentation; stage++)
                        run.Stages.Add(new Metric { Name = stage.ToString(), Samples = new List<double>(ticks) });
                    for (ManagedStage stage = 0; stage < ManagedStage.Count; stage++)
                        run.Stages.Add(new Metric { Name = stage.ToString(), Samples = new List<double>(ticks) });
                    runner.TickStarting += () => start = Stopwatch.GetTimestamp();
                    runner.TickCompleted += (_, _) =>
                    {
                        durations.Add((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
                        int index = 0;
                        for (Stage stage = 0; stage < Stage.Presentation; stage++)
                        {
                            var metric = run.Stages[index++];
                            double ms = StageDiagnostics.ConsumeMs(stage);
                            metric.Samples.Add(ms);
                            metric.TotalMs += ms;
                        }
                        var step = new Decision { Tick = runner.CurrentTick };
                        for (ManagedStage stage = 0; stage < ManagedStage.Count; stage++)
                        {
                            var metric = run.Stages[index++];
                            var sample = HeadlessDiagnostics.Consume(stage);
                            metric.Samples.Add(sample.Ms);
                            metric.TotalMs += sample.Ms;
                            metric.Bytes += sample.Bytes;
                            metric.AllocEvents += sample.AllocEvents;
                            metric.Calls += sample.Calls;
                            if (stage == ManagedStage.AiUpdate)
                            {
                                step.Ms = sample.Ms;
                                step.Bytes = sample.Bytes;
                                step.AllocEvents = sample.AllocEvents;
                            }
                            if (stage == ManagedStage.StrategicObservation) step.Seats = sample.Calls;
                        }
                        if (step.Seats > 0 || (step.Tick - 1) % 15 == 0) run.Decisions.Add(step);
                    };
                }

                Assert.That(StageDiagnostics.Enabled, Is.False);
                try
                {
                    if (profile)
                    {
                        StageDiagnostics.Begin();
                        HeadlessDiagnostics.Begin();
                        run.AllocationCounter = HeadlessDiagnostics.AllocationCounter;
                    }
                    var clock = Stopwatch.StartNew();
                    runner.Advance(ticks);
                    run.WallSeconds = clock.Elapsed.TotalSeconds;
                    Assert.That(runner.Status, Is.EqualTo(BatchRunStatus.Completed), runner.Error?.ToString());
                    Assert.That(runner.Ledger.Records[0].DurationTicks, Is.EqualTo(ticks));
                }
                finally
                {
                    if (profile)
                    {
                        HeadlessDiagnostics.End();
                        StageDiagnostics.End();
                    }
                    if (File.Exists(path)) File.Delete(path);
                }
                run.TicksPerSecond = ticks / run.WallSeconds;
                if (trace == null)
                {
                    Assert.That(durations.Count, Is.EqualTo(ticks));
                    run.Ticks = TimingSummary.From(durations);
                    foreach (var stage in run.Stages) stage.Timing = TimingSummary.From(stage.Samples);
                }
                return run;
            }
        }
    }
}

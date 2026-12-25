using NUnit.Framework;
using RtsDemo.Simulation;
using RtsDemo.Presentation;

namespace RtsDemo.Tests
{
    public class BenchmarkTimingTests
    {
        [TestCase("Ground")]
        [TestCase("Fighter")]
        public void CameraViewsRequireOrdinaryWallClock(string view)
        {
            BenchmarkArguments Options(string key, string value) => BenchmarkArguments.Parse(
                "-benchmark4v4", "-view", view, "-report", "run.json", "-screenshotDir", "imgs", key, value);
            Assert.That(Options("-scenario", "Normal4v4").Errors, Is.Empty);
            Assert.That(Options("-scenario", "Scale4v4").Errors, Is.Not.Empty);
            Assert.That(Options("-atlasScale", "4").Errors, Is.Not.Empty);
            Assert.That(Options("-speed", "1").Errors, Is.Not.Empty);
        }

        [TestCase("Ground", 16.67, "Passed")]
        [TestCase("Fighter", 16.68, "MissedTarget")]
        [TestCase("Sweep", 16.68, "Passed")]
        public void CameraBudgetIsInclusiveAndLeavesSweepUnchanged(string view, double p95, string expected)
        {
            var run = EqualWorkSample(3000, 1, 100, p95);
            run.Scenario = "Normal4v4";
            run.WindowMode = "WallClock";
            run.View = view;
            run.TwoSidedCombatSustained = true;
            run.PeakInFlightProjectiles = 1;
            run.SummarizeTiming(60);
            run.EvaluateWindow();
            Assert.That(run.Status, Is.EqualTo(expected));
            Assert.That(run.Frames.PercentWithinBudget, Is.EqualTo(expected == "Passed" ? 100 : 0));
        }

        [Test]
        public void MemoryCheckUsesOnlyTheOrdinaryAtlasRematchPath()
        {
            var args = BenchmarkArguments.Parse("-benchmark4v4", "-atlasScale", "4", "-memoryCheck",
                "-seed", "42", "-view", "Close", "-report", "report.json");
            Assert.That(args.Errors, Is.Empty);
            Assert.That(args.MemoryCheck, Is.True);
            Assert.That(args.Direct, Is.False);
            Assert.That(args.ScreenshotDir, Is.Null);
            Assert.That(BenchmarkArguments.Parse("-benchmark4v4", "-atlasScale", "3", "-memoryCheck",
                "-report", "report.json").Errors, Is.Not.Empty);
            Assert.That(BenchmarkArguments.Parse("-benchmark4v4", "-atlasScale", "4", "-memoryCheck",
                "-view", "Full", "-report", "report.json").Errors, Is.Not.Empty);
            Assert.That(BenchmarkArguments.Parse("-benchmark4v4", "-atlasScale", "4",
                "-report", "report.json").MemoryCheck, Is.False);
        }

        [Test]
        public void ReportSeparatesLongFrameTimeQualityChangesAndUnavailableGpu()
        {
            var report = new BenchmarkReportData();
            report.SummarizeTiming();
            Assert.That(report.Frames.LongFrameTimePercent, Is.EqualTo(-1));
            report.RecordFrame(1, 100, 0);
            report.RecordFrame(2, 150, 0);
            report.RecordFrame(3, 50, 0);
            report.RecordQuality(1, 2, 1, 1, 1);
            report.RecordQuality(2, 2, 1, 1, 1);
            report.RecordQuality(3, 2, .75f, 1, 1);
            report.SummarizeTiming();
            Assert.That(report.Frames.LongFrameCount, Is.EqualTo(1));
            Assert.That(report.Frames.LongFrameMs, Is.EqualTo(150));
            Assert.That(report.Frames.LongFrameTimePercent, Is.EqualTo(50));
            Assert.That(report.RenderQualityChanges.Count, Is.EqualTo(2));
            Assert.That(report.RenderQualityChanges[1].Reduced, Is.True);
            Assert.That(report.RenderQualityChanges[1].Frame, Is.EqualTo(3));
            Assert.That(report.GpuTimingStatus, Is.EqualTo("Unavailable"));
            report.GpuFrame = new TimingSummary { Count = 1, P95Ms = 9, MeanMs = 9 };
            report.SummarizeTiming();
            Assert.That(report.GpuTimingStatus, Is.EqualTo("Available"));
        }

        [TestCase("1",60)]
        [TestCase("2",30)]
        [TestCase("4",15)]
        public void SpeedSelectsEqualWorkWithoutChangingLegacyDefault(string speed, int seconds)
        {
            var args = BenchmarkArguments.Parse("-benchmark4v4","-report","run.json","-screenshotDir","imgs","-speed",speed);
            Assert.That(args.Errors, Is.Empty);
            Assert.That(args.DurationSeconds, Is.EqualTo(seconds));
            var legacy = BenchmarkArguments.Parse("-benchmark4v4","-report","run.json","-screenshotDir","imgs");
            Assert.That(legacy.DurationSeconds, Is.EqualTo(60));
        }
        [TestCase(1, 3600, 100, 8.34, BenchmarkStatus.MissedTarget)]
        [TestCase(1, 6000, 100, 16.68, BenchmarkStatus.MissedTarget)]
        [TestCase(1, 10000, 90, 33.33, BenchmarkStatus.Passed)]
        [TestCase(4, 10000, 90, 50, BenchmarkStatus.Observed)]
        [TestCase(4, 3600, 97.5, 33.33, BenchmarkStatus.Passed)]
        [TestCase(2, 6000, 97.5, 33.33, BenchmarkStatus.Passed)]
        [TestCase(4, 3600, 97.49, 33.33, BenchmarkStatus.MissedTarget)]
        [TestCase(2, 6000, 100, 33.34, BenchmarkStatus.MissedTarget)]
        public void EqualWorkChecksBothInclusiveThresholds(int speed, int units, double attainment,
            double p95, BenchmarkStatus expected)
        {
            var run = EqualWorkSample(units, speed, attainment, p95);
            run.EvaluateWindow();
            Assert.That(run.Status, Is.EqualTo(expected.ToString()));
            Assert.That(run.TargetAttainmentPercent, Is.EqualTo(attainment).Within(1e-9));
        }

        [Test]
        public void WallClockSyntheticAppliesTailBudget()
        {
            var report = EqualWorkSample(3600, 1, 100, 8.33);
            report.WindowMode = "WallClock";
            report.Frames.P99Ms = 16.68;
            report.EvaluateWindow();
            Assert.That(report.Status, Is.EqualTo("MissedTarget"));
        }

        [TestCase(3600, 4, 90, "MissedTarget")]
        [TestCase(3600, 4, 100, "Passed")]
        [TestCase(3000, 2, 100, "Observed")]
        public void NormalEqualWorkIgnoresLegacyDrift(int units, int speed, double attainment, string expected)
        {
            var report = EqualWorkSample(units, speed, attainment, 10);
            report.Scenario = "Normal4v4";
            report.TwoSidedCombatSustained = true;
            report.PeakInFlightProjectiles = 1;
            report.ClockDriftSeconds = attainment == 100 ? 30 : 0;
            report.EvaluateWindow();
            Assert.That(report.Status, Is.EqualTo(expected));
        }

        [Test]
        public void MissingAllocationCounterIsExplicitAndPreservesMeasurement()
        {
            var report = EqualWorkSample(3600, 4, 100, 10);
            report.DiagnosticsEnabled = true;
            report.BeginResourceWindow();
            report.Resources.ZeroAllocationStatus = "Unavailable";
            report.EvaluateWindow();
            Assert.That(report.Status, Is.EqualTo("Unavailable"));
            Assert.That(report.Valid && !report.Passed && report.ExitCode == 0);
            Assert.That(report.UnavailableMetrics.Exists(reason => reason.Contains("Tick allocation")));
        }

        static BenchmarkReportData EqualWorkSample(int units, int speed, double attainment, double p95)
        {
            var run = new BenchmarkReportData
            {
                TargetSpeed = speed, TargetUnits = units, MinLiveMobileUnits = units,
                Scenario = "Static", WindowMode = "EqualWork", RequestedTicks = 1800,
                WindowStartTick = 301, WindowEndTick = 2101, RequestedSeconds = 60d / speed
            };
            for (uint tick = 302; tick <= 2101; tick++)
                run.RecordTick(new ClashTickSample { Tick = tick, LiveMobileUnits = units }, (int)tick);
            run.RecordFrame(2101, p95, 0);
            run.SummarizeTiming(6000d / speed / attainment);
            return run;
        }
        [Test]
        public void ResourceTelemetrySeparatesFrameAndTickAllocations()
        {
            var run = new BenchmarkReportData();
            run.RecordTick(new ClashTickSample { Tick = 1 }, 1);
            Assert.That(run.Resources, Is.Null);
            run = new BenchmarkReportData { DiagnosticsEnabled = true };
            run.BeginResourceWindow();
            run.RecordTick(new ClashTickSample { Tick = 1, MainThreadBytes = 0 }, 2);
            Assert.That(run.Resources.ZeroAllocationStatus, Is.EqualTo("Passed"));
            run.RecordTick(new ClashTickSample { Tick = 2, MainThreadBytes = 128 }, 2);
            run.RecordFrame(2, 12, 1);
            Assert.That(run.Resources.ZeroAllocationStatus, Is.EqualTo("MissedTarget"));
            Assert.That(run.Resources.MaxTickMainThreadBytes, Is.EqualTo(128));
            Assert.That(run.Resources.FrameSamples.Count, Is.EqualTo(1));
            Assert.That(run.Resources.FlowHitRate, Is.EqualTo(-1));
            Assert.That(run.Resources.Peak.ManagedHeapBytes, Is.Positive);
        }

        [Test]
        public void ResourceTelemetryDetectsActualAllocationInFixedStep()
        {
            using var world = new Unity.Entities.World("Allocation probe");
            var manager = world.EntityManager;
            var begin = world.GetOrCreateSystemManaged<SimulationStepTimingBeginSystem>();
            var end = world.GetOrCreateSystemManaged<SimulationStepTimingEndSystem>();
            manager.CreateEntity(typeof(MatchState), typeof(FlowFieldMetrics));
            using var query = manager.CreateEntityQuery(typeof(SimulationStepTiming));
            begin.Update();
            System.GC.KeepAlive(new byte[256]);
            end.Update();
            var result = query.GetSingleton<SimulationStepTiming>();
            Assert.That(result.LastMainThreadBytes >= 256 || result.LastAllocationEvents > 0, Is.True);
        }

        [Test] public void EqualWorkRejectsSkippedTickEvenIfCountAndEndpointsMatch()
        {
            var run = EqualWorkSample(3600, 4, 100, 10);
            run.TickSamples[2] = run.TickSamples[3];
            run.EvaluateWindow();
            Assert.That(run.Status, Is.EqualTo("InsufficientWindow"));
        }
        [Test] public void DiagnosticReportPreservesModeAcrossSpeedSelection()
        {
            var args = BenchmarkArguments.Parse("-benchmark4v4","-report","run.json","-screenshotDir","imgs",
                "-speed","4","-diagnostics");
            var run = new BenchmarkReportData();
            run.DescribeScenario(args,args.LaunchConfig());
            Assert.That(run.Mode, Is.EqualTo("Diagnostics"));
            Assert.That(run.DiagnosticsEnabled, Is.True);
            Assert.That(run.WindowMode, Is.EqualTo("EqualWork"));
            Assert.That(run.RequestedTicks, Is.EqualTo(1800));
            Assert.That(run.TargetSpeed, Is.EqualTo(4));
        }
        [Test] public void EmptyWindowAndSubsequentMatchWithZeroLoadHaveDistinctCostStates()
        {
            var empty = new BenchmarkReportData();
            empty.SummarizeTiming();
            Assert.That(empty.MobileCostStatus, Is.EqualTo("NoSamples"));
            Assert.That(empty.TicksPerSecond, Is.Zero);

            using var world = new Unity.Entities.World("Tick timing");
            var manager = world.EntityManager;
            var begin = world.GetOrCreateSystemManaged<SimulationStepTimingBeginSystem>();
            var end = world.GetOrCreateSystemManaged<SimulationStepTimingEndSystem>();
            var recorder = world.GetOrCreateSystemManaged<ClashTickRecorderSystem>();
            foreach (uint start in new uint[] { 50, 0 })
            {
                var run = new BenchmarkReportData { WindowStartTick = start };
                var match = manager.CreateEntity(typeof(MatchState));
                manager.AddBuffer<Projectile>(match);
                manager.AddBuffer<LaserLance>(match);
                manager.AddBuffer<SeatState>(match);
                manager.AddBuffer<SeatLedger>(match);
                manager.SetComponentData(match, new MatchState { Tick = start });
                recorder.Bind(match, sample => run.RecordTick(sample, 1));
                recorder.Update();
                for (uint tick = start + 1; tick <= start + 2; tick++)
                {
                    begin.Update();
                    manager.SetComponentData(match, new MatchState { Tick = tick });
                    end.Update();
                    recorder.Update();
                }
                recorder.Unbind();
                SimulationStepTimingUtility.ConsumeFrameMetrics(manager, match, out var hudMs, out _);
                run.RecordFrame(1, 70, hudMs);
                run.SummarizeTiming();
                Assert.That(run.MobileCostStatus, Is.EqualTo("ZeroLoad"));
                Assert.That(run.TickSamples.Count, Is.EqualTo(2));
                Assert.That(run.TickSamples[0].Tick, Is.EqualTo(start + 1));
                Assert.That(run.TickSamples[1].Tick, Is.EqualTo(start + 2));
                Assert.That(run.SimElapsedSeconds, Is.EqualTo(2d / 30));
                Assert.That(hudMs, Is.Positive);
                Assert.That(run.TickSamples[0].DurationMs + run.TickSamples[1].DurationMs,
                    Is.EqualTo(hudMs).Within(1e-8));
                manager.DestroyEntity(match);
            }
        }
        [Test] public void ZeroSingleAndDoubleStepFramesKeepSeparateDistributions()
        {
            var run = new BenchmarkReportData { WindowStartTick = 40, TargetSpeed = 2 };
            run.RecordFrame(7, 20, 0);
            run.RecordTick(new ClashTickSample { Tick = 41, DurationMs = 3, LiveMobileUnits = 1000 }, 8);
            run.RecordFrame(8, 30, 3);
            run.RecordTick(new ClashTickSample { Tick = 42, DurationMs = 1, LiveMobileUnits = 2000 }, 9);
            run.RecordTick(new ClashTickSample { Tick = 43, DurationMs = 8, LiveMobileUnits = 3000 }, 9);
            run.RecordFrame(9, 50, 9);
            run.SummarizeTiming();
            Assert.That(run.FrameSamples[0].TickCount, Is.Zero);
            Assert.That(run.FrameSamples[2].TickCount, Is.EqualTo(2));
            Assert.That(run.TickSamples[2].Frame, Is.EqualTo(9));
            Assert.That(run.TickSamples[2].Tick, Is.EqualTo(43));
            Assert.That(run.Frames.MeanMs, Is.EqualTo(100d/3).Within(.0001));
            Assert.That(run.Frames.P50Ms, Is.EqualTo(30));
            Assert.That(run.Ticks.Count, Is.EqualTo(3));
            Assert.That(run.Ticks.MeanMs, Is.EqualTo(4));
            Assert.That(run.Ticks.P50Ms, Is.EqualTo(3));
            Assert.That(run.Ticks.P95Ms, Is.EqualTo(8));
            Assert.That(run.Ticks.P99Ms, Is.EqualTo(8));
            Assert.That(run.Ticks.MaxMs, Is.EqualTo(8));
            Assert.That(run.P95SimEcsMs, Is.EqualTo(9));
            Assert.That(run.Fps, Is.EqualTo(30).Within(.0001));
            Assert.That(run.TicksPerSecond, Is.EqualTo(30).Within(.0001));
            Assert.That(run.SimulationSpeed, Is.EqualTo(1).Within(.0001));
            Assert.That(run.TargetAttainmentPercent, Is.EqualTo(50).Within(.0001));
            Assert.That(run.MsPerThousandMobileUnits, Is.EqualTo(2));
        }
    }
}

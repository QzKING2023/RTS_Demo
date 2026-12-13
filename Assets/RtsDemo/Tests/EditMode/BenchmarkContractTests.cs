using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class BenchmarkContractTests
    {
        [TestCase(1440)]
        [TestCase(1600)]
        public void CaptureRejectsMissingOrVerticallyStretchedObserverText(int height)
        {
            string path = $"Builds/bench/{height}/closeup.png";
            if (!File.Exists(path)) Assert.Ignore("Requires a completed benchmark run");
            var image = new Texture2D(2, 2);
            try
            {
                Assert.That(image.LoadImage(File.ReadAllBytes(path)), Is.True);
                Assert.That(BenchmarkLayoutAudit.ObserverTextVisible(image), Is.True);
                image.SetPixels(311, height - 44, 10, 18, new Color[180]);
                Assert.That(BenchmarkLayoutAudit.ObserverTextVisible(image), Is.False);
                Assert.That(image.LoadImage(File.ReadAllBytes(path)), Is.True);
                var blank = new Color[70 * 21];
                image.SetPixels(140, height - 74, 70, 21, blank);
                Assert.That(BenchmarkLayoutAudit.ObserverTextVisible(image), Is.False);
                Array.Fill(blank, Color.white);
                image.SetPixels(140, height - 74, 70, 21, blank);
                Assert.That(BenchmarkLayoutAudit.ObserverTextVisible(image), Is.False);
            }
            finally { UnityEngine.Object.DestroyImmediate(image); }
        }

        [TestCase(1600)]
        [TestCase(1440)]
        public void ParsesRequestedWindow(int height)
        {
            var a = BenchmarkArguments.Parse("player.exe", "-benchmark4v4", "-width", "2560", "-height", height.ToString(),
                "-seed", "17", "-duration", "60.5", "-targetUnits", "3000", "-timeoutSeconds", "123",
                "-report", "bench/report.json", "-screenshotDir", "bench/images");
            Assert.That(a.Errors, Is.Empty);
            Assert.That(a.Enabled, Is.True);
            Assert.That(a.Width, Is.EqualTo(2560));
            Assert.That(a.Height, Is.EqualTo(height));
            Assert.That(a.Seed, Is.EqualTo(17));
            Assert.That(a.DurationSeconds, Is.EqualTo(60.5));
            Assert.That(a.TargetUnits, Is.EqualTo(3000));
            Assert.That(a.TimeoutSeconds, Is.EqualTo(123));
            Assert.That(a.ReportPath, Is.EqualTo(Path.GetFullPath("bench/report.json")));
            Assert.That(a.ScreenshotDir, Is.EqualTo(Path.GetFullPath("bench/images")));
        }

        [Test] public void RecordsBuildRevisionWithLegacyOptions()
        {
            var a = BenchmarkArguments.Parse("-benchmark4v4", "-report", "r.json", "-screenshotDir", "shots",
                "-revision", "15e4851");
            Assert.That(a.Errors, Is.Empty);
            Assert.That(a.Seed, Is.EqualTo(42));
            Assert.That(a.DurationSeconds, Is.EqualTo(60));
            Assert.That(a.TargetUnits, Is.EqualTo(3000));
        }
        [Test] public void NormalPlayerIsInactive() =>
            Assert.That(BenchmarkArguments.Parse("player.exe", "-width", "2560").Enabled, Is.False);

        [TestCase("-speed", "3")]
        [TestCase("-height", "")]
        [TestCase("-width", "-1")]
        [TestCase("-seed", "abc")]
        [TestCase("-targetUnits", "0")]
        [TestCase("-duration", "NaN")]
        [TestCase("-timeoutSeconds", "Infinity")]
        [TestCase("-unknown", "1")]
        public void RejectsInvalidOption(string option, string value)
        {
            var tokens = new List<string> { "-benchmark4v4", "-report", "r.json", "-screenshotDir", "shots", option };
            if (value.Length > 0) tokens.Add(value);
            Assert.That(BenchmarkArguments.Parse(tokens.ToArray()).Errors.Any(e => e.Contains(option)), Is.True);
        }

        [Test] public void RequiresBothOutputPaths()
        {
            var errors = BenchmarkArguments.Parse("-benchmark4v4").Errors;
            Assert.That(errors.Any(e => e.Contains("-report")), Is.True);
            Assert.That(errors.Any(e => e.Contains("-screenshotDir")), Is.True);
        }

        [Test] public void InvalidPlayerInvocationExitsWithTwo()
        {
            string exe = Path.GetFullPath("Builds/Windows/RTS_Demo.exe");
            if (!File.Exists(exe)) Assert.Ignore("Requires built Windows player");
            using var process = Process.Start(new ProcessStartInfo(exe, "-benchmark4v4") { UseShellExecute = false });
            try { Assert.That(process.WaitForExit(30000), Is.True); Assert.That(process.ExitCode, Is.EqualTo(2)); }
            finally { if (!process.HasExited) process.Kill(); }
        }

        [Test] public void PercentilesUseNearestRankAndInclusiveBudget()
        {
            var samples = Enumerable.Range(1, 100).Select(i => i == 34 ? 33.3 : (double)i).Reverse().ToList();
            var f = FrameTimingSummary.From(samples);
            Assert.That(f.Count, Is.EqualTo(100));
            Assert.That(f.P50Ms, Is.EqualTo(50));
            Assert.That(f.P95Ms, Is.EqualTo(95));
            Assert.That(f.P99Ms, Is.EqualTo(99));
            Assert.That(f.MaxMs, Is.EqualTo(100));
            Assert.That(f.PercentWithinBudget, Is.EqualTo(34));
        }

        [TestCase("Normal4v4", true, 0)]
        [TestCase("Scale4v4", true, 0)]
        [TestCase("Scale4v4", false, 1)]
        public void CoreOpeningsRequireSustainedTwoSidedCombatAndLiveProjectiles(string scenario, bool sustained, int peak)
        {
            var options = BenchmarkArguments.Parse("-benchmark4v4", "-scenario", scenario,
                "-report", "report.json", "-screenshotDir", "images");
            Assert.That(options.Errors, Is.Empty);
            var report = new BenchmarkReportData
            {
                TargetUnits = 3000, MinLiveMobileUnits = 3000, WallElapsedSeconds = 60, WindowEndTick = 1800,
                TickCount = 1800, TwoSidedCombatSustained = sustained, PeakInFlightProjectiles = peak,
                Frames = new FrameTimingSummary { Count = 100, PercentWithinBudget = 100 }
            };
            report.DescribeScenario(options, options.LaunchConfig());
            report.EvaluateWindow();
            Assert.That(report.Scenario, Is.EqualTo(scenario));
            Assert.That(report.SchemaVersion, Is.EqualTo(2));
            Assert.That(report.LoadSource, Is.EqualTo(scenario == "Normal4v4" ? "OrdinaryOpening" : "ScaleOpening"));
            Assert.That(report.Status, Is.EqualTo("InvalidLoad"));
        }

        [TestCase(3000, 60, 33.3, 0, true)]
        [TestCase(3000, 60, 33.31, 1, true)]
        [TestCase(2999, 60, 33.3, 8, false)]
        [TestCase(3000, 59.99, 33.3, 4, false)]
        public void WindowVerdictSeparatesValidityFromPerformance(int units, double seconds, double p95, int code, bool valid)
        {
            var report = new BenchmarkReportData
            {
                TargetUnits = 3000, MinLiveMobileUnits = units, RequestedSeconds = 60,
                WallElapsedSeconds = seconds, WindowStartTick = 300, WindowEndTick = 2100,
                TickCount = 1800, ClockDriftSeconds = 1.5, TwoSidedCombatSustained = true,
                PeakInFlightProjectiles = 4, Frames = new FrameTimingSummary
                    { Count = 100, PercentWithinBudget = 95, P95Ms = p95 }
            };
            report.EvaluateWindow();
            Assert.That(report.ExitCode, Is.EqualTo(code));
            Assert.That(report.Valid, Is.EqualTo(valid));
            Assert.That(report.Passed, Is.EqualTo(code == 0));
            Assert.That(report.FailureReasons.Count == 0, Is.EqualTo(code == 0));
        }

        [TestCase(BenchmarkStatus.LoadNotReached, 3)]
        [TestCase(BenchmarkStatus.Timeout, 5)]
        public void ReportFilePreservesFailureAndSignalsUnwritableOutput(BenchmarkStatus status, int code)
        {
            var report = new BenchmarkReportData();
            report.Fail(status, "test reason");
            string path = Path.GetTempFileName();
            try
            {
                Assert.That(report.Write(path), Is.EqualTo(code));
                var copy = JsonUtility.FromJson<BenchmarkReportData>(File.ReadAllText(path));
                Assert.That(copy.Status, Is.EqualTo(status.ToString()));
                Assert.That(copy.Valid || copy.Passed, Is.False);
                Assert.That(copy.RunId, Is.EqualTo(report.RunId));
                Assert.That(report.Write(Path.Combine(path, "report.json")), Is.EqualTo(6));
                Assert.That(report.Status, Is.EqualTo("OutputFailed"));
            }
            finally { File.Delete(path); }
        }

        // Independent acceptance oracle for the JSON consumed by the launcher.
        static bool WithinContract(BenchmarkReportData r) =>
            r.MinLiveMobileUnits >= r.TargetUnits && r.Frames.Count > 0 && r.Frames.PercentWithinBudget >= 95 &&
            r.Frames.P95Ms <= 33.3 && Math.Abs(r.ClockDriftSeconds) <= 1.5 && r.PeakInFlightProjectiles > 0 &&
            r.TwoSidedCombatSustained && r.CloseupLayout.Passed && r.FullmapLayout.Passed && r.VictoryBannerAudit.Passed &&
            r.CloseupFraming.Passed && r.FullmapFraming.Passed && r.ActualWidth == r.TargetWidth && r.ActualHeight == r.TargetHeight;

        [TestCase("pass")]
        [TestCase("population")]
        [TestCase("p95")]
        [TestCase("budget")]
        [TestCase("clock")]
        [TestCase("projectiles")]
        [TestCase("layout")]
        public void SerializedMeasurementsSupportIndependentVerdict(string fault)
        {
            var r = new BenchmarkReportData { Seed = 42, TargetUnits = 3000, MinLiveMobileUnits = 3000,
                ActualWidth = 2560, TargetWidth = 2560, ActualHeight = 1600, TargetHeight = 1600,
                ClockDriftSeconds = -1.5, PeakInFlightProjectiles = 1, TwoSidedCombatSustained = true,
                Frames = new FrameTimingSummary { Count = 100, P95Ms = 33.3, PercentWithinBudget = 95 },
                CloseupLayout = new LayoutAuditResult { Passed = true }, FullmapLayout = new LayoutAuditResult { Passed = true },
                VictoryBannerAudit = new LayoutAuditResult { Passed = true }, CloseupFraming = new FramingAuditResult { Passed = true },
                FullmapFraming = new FramingAuditResult { Passed = true }, Passed = fault == "pass" };
            switch (fault)
            {
                case "population": r.MinLiveMobileUnits--; break;
                case "p95": r.Frames.P95Ms += .01; break;
                case "budget": r.Frames.PercentWithinBudget -= .01; break;
                case "clock": r.ClockDriftSeconds -= .01; break;
                case "projectiles": r.PeakInFlightProjectiles = 0; break;
                case "layout": r.FullmapLayout.Passed = false; break;
            }
            if (!r.Passed) r.FailureReasons.Add(fault);
            string json = JsonUtility.ToJson(r);
            var copy = JsonUtility.FromJson<BenchmarkReportData>(json);
            Assert.That(JsonUtility.ToJson(copy), Is.EqualTo(json));
            Assert.That(WithinContract(copy), Is.EqualTo(fault == "pass"));
            Assert.That(copy.Passed, Is.EqualTo(WithinContract(copy)));
        }

        [TestCase(1440)]
        [TestCase(1600)]
        public void PlayerReportCannotPassWithFailingMeasurements(int height)
        {
            string path = $"Builds/bench/{height}/report.json";
            if (!File.Exists(path)) Assert.Ignore("Requires a completed benchmark run");
            var r = JsonUtility.FromJson<BenchmarkReportData>(File.ReadAllText(path));
            Assert.That(r.Passed, Is.EqualTo(r.FailureReasons.Count == 0));
            if (r.Passed) Assert.That(WithinContract(r), Is.True);
        }
    }
}

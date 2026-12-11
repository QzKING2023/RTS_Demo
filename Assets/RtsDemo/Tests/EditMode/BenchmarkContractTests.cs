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

        [Test] public void NormalPlayerIsInactive() =>
            Assert.That(BenchmarkArguments.Parse("player.exe", "-width", "2560").Enabled, Is.False);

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

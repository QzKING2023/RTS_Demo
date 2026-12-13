using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;

namespace RtsDemo.Tests
{
    public class StageDiagnosticsTests
    {
        [Test]
        public void ExplicitSwitchEnablesDiagnostics()
        {
            var options = BenchmarkArguments.Parse("-benchmark4v4","-report","a.json","-screenshotDir","images","-diagnostics");
            Assert.That(options.Errors, Is.Empty);
            Assert.That(options.DiagnosticsEnabled, Is.True);
            Assert.That(BenchmarkArguments.Parse("-benchmark4v4").DiagnosticsEnabled, Is.False);
        }

        [Test]
        public void CaptureOnlyWithinWindowPreservesEveryTick()
        {
            // Exercise parallel jobs in the original 480-Tick window.
            var config = MatchLaunchConfig.CreateScale4v4(MapPreset.TwinStraits, 42);
            var expected = new List<TickDigest>();
            var actual = new List<TickDigest>();
            using (var plain = new SpectatorEntryFixture(config))
                for (int i = 0; i < 480; i++)
                {
                    plain.Step();
                    expected.Add(TickDigest.Capture(plain.Manager, plain.Match));
                }
            using var game = new SpectatorEntryFixture(config);
            var report = new BenchmarkReportData { DiagnosticsEnabled = true };
            try
            {
                for (int i = 0; i < 480; i++)
                {
                    if (i == 10) report.StartStageCapture();
                    if (i == 470) report.StopStageCapture();
                    game.Step();
                    actual.Add(TickDigest.Capture(game.Manager, game.Match));
                    report.RecordTick(new ClashTickSample { Tick = game.State.Tick }, i/2);
                    if (i%2 == 1) report.RecordFrame(i/2, 16, 0);
                }
            }
            finally { if (StageDiagnostics.Enabled) StageDiagnostics.End(); }
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            var combat = report.Stages.Single(s => s.Name == "LandCombat");
            Assert.That(combat.Timing.Count, Is.EqualTo(460));
            Assert.That(combat.Timing.MeanMs, Is.Positive);
            Assert.That(combat.Samples.First().Tick, Is.EqualTo(11));
            Assert.That(combat.Samples.Last().Tick, Is.EqualTo(470));
            Assert.That(combat.Samples.Last().Frame, Is.EqualTo(234));
            Assert.That(report.Stages.Single(s => s.Name == "Presentation").Timing.Count, Is.EqualTo(230));
            Assert.That(report.Stages.Single(s => s.Name == "JobSchedule").Timing.MaxMs, Is.Positive);
            Assert.That(report.Stages.Single(s => s.Name == "JobComplete").Timing.MaxMs, Is.Positive);
            Assert.That(report.UnavailableMetrics.Any(s => s.Contains("GPU")), Is.True);
        }
    }
}

using System;
using RtsDemo.Simulation;
using NUnit.Framework;
using RtsDemo.Presentation;

namespace RtsDemo.Tests
{
    public class SyntheticScenarioTests
    {
        [Test]
        public void GenerationAndMinimumLoadAreIndependent()
        {
            var options = BenchmarkArguments.Parse("-benchmark4v4", "-report", "report.json", "-screenshotDir", "images",
                "-scenario", "Combat", "-spawnUnits", "6000", "-targetUnits", "3600");
            Assert.That(options.Errors, Is.Empty);
            Assert.That(options.TargetUnits, Is.EqualTo(3600));
        }

        [Test]
        public void StaticWindowRequiresLoadButNoProjectiles()
        {
            var report = new BenchmarkReportData
            {
                Scenario = "Static", TargetUnits = 3600, MinLiveMobileUnits = 3600,
                RequestedSeconds = 60, WallElapsedSeconds = 60, TickCount = 1800, WindowEndTick = 1800,
                Frames = new FrameTimingSummary { Count = 3600, PercentWithinBudget = 100 }
            };
            report.EvaluateWindow();
            Assert.That(report.Valid, Is.True);
        }

        [Test]
        public void DeploymentRejectsInsufficientSeabedInsteadOfDroppingUnits()
        {
            var options = BenchmarkArguments.Parse("-benchmark4v4", "-report", "report.json", "-screenshotDir", "images",
                "-scenario", "Static", "-spawnUnits", "10000", "-domains", "0,0,1,0");
            Assert.Throws<DeploymentException>(() => { using var match = new SpectatorEntryFixture(options.LaunchConfig()); });
        }

        [TestCase("Static", 10000)]
        [TestCase("March", 6000)]
        [TestCase("Ramp", 3600)]
        [TestCase("Dense", 3600)]
        [TestCase("Mixed", 10000)]
        [TestCase("Combat", 4800)]
        [TestCase("Combat", 7200)]
        [TestCase("Combat", 11500)]
        [TestCase("Wreckage", 3600)]
        [TestCase("Lattice", 3600)]
        public void DirectDeploymentCarriesRequestedLoadIntoRealTicks(string scenario, int count)
        {
            var options = BenchmarkArguments.Parse("-benchmark4v4", "-report", "report.json", "-screenshotDir", "images",
                "-scenario", scenario, "-spawnUnits", count.ToString());
            Assert.That(options.Errors, Is.Empty);
            using var fixture = new SpectatorEntryFixture(options.LaunchConfig());
            using var sampler = new ClashMetricsSampler(fixture.Manager, fixture.Match);
            fixture.Step();
            var sample = sampler.Sample();
            Assert.That(sample.LiveMobileUnits, Is.EqualTo(count));
            Assert.That(sample.LiveSeats, Is.EqualTo(8));
            var report = new BenchmarkReportData { FirstTickPopulation = sample.LiveMobileUnits };
            report.DescribeScenario(options,options.LaunchConfig());
            report.RecordTick(sample,1);
            report.ValidateScenario(options.Scenario);
            Assert.That(report.FailureReasons, Is.Empty);
            var tick = report.TickSamples[0];
            Assert.That(tick.Land + tick.SeaSurface + tick.Submerged + tick.Air, Is.EqualTo(count));
            if (scenario == "Wreckage") Assert.That(sample.WreckageCount, Is.GreaterThanOrEqualTo(500));
            if (scenario == "Lattice") Assert.That(fixture.Manager.GetBuffer<LatticeLink>(fixture.Match).Length, Is.GreaterThan(100));
            if (scenario != "Combat") return;
            int alpha = 0, bravo = 0, gap = 0;
            for (int i = 1; i < 2100; i++)
            {
                fixture.Step();
                sample = sampler.Sample();
                if (sample.DamageDealtByTeam.x > 0) alpha = i;
                if (sample.DamageDealtByTeam.y > 0) bravo = i;
                gap = Math.Max(gap,i - Math.Min(alpha,bravo));
            }
            TestContext.WriteLine($"Combat {count}, minimum {sample.LiveMobileUnits}, maximum gap {gap} ticks");
            Assert.That(gap, Is.LessThan(150));
            Assert.That(sample.LiveMobileUnits, Is.AtLeast(count == 4800 ? 3600 : count == 7200 ? 6000 : 10000));
        }
    }
}

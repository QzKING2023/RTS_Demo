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

        [TestCase("Static", 10000)]
        [TestCase("March", 6000)]
        [TestCase("Ramp", 3600)]
        [TestCase("Dense", 3600)]
        [TestCase("Mixed", 10000)]
        [TestCase("Combat", 4000)]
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
            if (scenario == "Static") Assert.That(sample.ShotsFired, Is.Zero);
            if (scenario == "Wreckage") Assert.That(sample.WreckageCount, Is.GreaterThanOrEqualTo(500));
            if (scenario == "Lattice") Assert.That(fixture.Manager.GetBuffer<LatticeLink>(fixture.Match).Length, Is.GreaterThan(100));
            if (scenario != "Combat") return;
            var damage = sample.DamageDealtByTeam;
            for (int i = 1; i < 90; i++)
            {
                fixture.Step();
                damage += sampler.Sample().DamageDealtByTeam;
            }
            Assert.That(Math.Min(damage.x, damage.y), Is.Positive);
        }
    }
}

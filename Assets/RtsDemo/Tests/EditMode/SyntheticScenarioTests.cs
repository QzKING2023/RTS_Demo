using System;
using RtsDemo.Simulation;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;
using NUnit.Framework;
using RtsDemo.Presentation;

namespace RtsDemo.Tests
{
    public class SyntheticScenarioTests
    {
        [TestCase("-scenario","255")]
        [TestCase("-view","255")]
        [TestCase("-map","255")]
        [TestCase("-factions","Atlas,Atlas,Atlas,Atlas,Atlas,Atlas,Atlas,Atlas")]
        public void RejectsNonCanonicalNormalRun(string flag,string value)
        {
            Assert.That(BenchmarkArguments.Parse("-benchmark4v4","-report","r","-screenshotDir","s",flag,value).Errors, Is.Not.Empty);
        }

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

        [Test]
        public void SameSeedReproducesClearMixedFormationOnAnotherMap()
        {
            var options = BenchmarkArguments.Parse("-benchmark4v4", "-report", "report.json", "-screenshotDir", "images",
                "-scenario", "Mixed", "-spawnUnits", "240", "-map", "HighCliffs", "-seed", "123");
            using var first = new SpectatorEntryFixture(options.LaunchConfig());
            using var second = new SpectatorEntryFixture(options.LaunchConfig());
            var manager = first.Manager;
            Assert.That(TickDigest.FirstDifference(new[] { TickDigest.Capture(manager,first.Match) },
                new[] { TickDigest.Capture(second.Manager,second.Match) }), Is.Null);
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            using var units = manager.CreateEntityQuery(typeof(UnitPose),typeof(UnitIdentity));
            using var poses = units.ToComponentDataArray<UnitPose>(Allocator.Temp);
            using var identities = units.ToComponentDataArray<UnitIdentity>(Allocator.Temp);
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            ref var catalog = ref catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value;
            for (int i = 0; i < poses.Length; i++)
            {
                var def = catalog.GetByIndex(identities[i].CatalogIndex);
                Assert.That(DomainMovement.CanPlace(ref map,poses[i].Position,def.ChassisRadius,identities[i],out float y));
                Assert.That(poses[i].Elevation, Is.EqualTo(y));
                for (int j = 0; j < i; j++)
                {
                    if (!DomainMovement.SharesMovementPlane(identities[i].Domain,identities[j].Domain)) continue;
                    float radius = def.ChassisRadius + catalog.GetByIndex(identities[j].CatalogIndex).ChassisRadius;
                    if (math.distance(poses[i].Position,poses[j].Position) < radius)
                        Assert.Fail($"Overlapping units {i} and {j}");
                }
            }
        }

        [TestCase(ScenarioKind.March)]
        [TestCase(ScenarioKind.Dense)]
        [TestCase(ScenarioKind.Ramp)]
        public void SingleDisplacementCannotProveWorkload(ScenarioKind kind)
        {
            var report = new BenchmarkReportData { FirstTickPopulation = 3600, SpawnUnits = 3600 };
            report.RecordTick(new ClashTickSample { MovedUnits = 1 }, 1);
            report.ValidateScenario(kind);
            Assert.That(report.Status, Is.EqualTo("InvalidLoad"));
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
            if (scenario is "March" or "Ramp" or "Dense")
            {
                report.TickSamples.Clear();
                for (int i = 2; i <= 360; i++)
                {
                    fixture.Step();
                    sample = sampler.Sample();
                    if (i > 300) report.RecordTick(sample, i);
                    if (i % 60 == 0) TestContext.WriteLine($"{i}: moved {sample.MovedUnits}, crossings {sample.CellCrossings}, ramp {sample.RampUnits}, near {sample.NearGoalUnits}");
                }
            }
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

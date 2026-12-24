using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Profiling;
using Unity.Profiling.LowLevel;

namespace RtsDemo.Tests
{
    public class BenchmarkTankTests
    {
        static BenchmarkArguments Parse(string view = "Mid", string spawn = "1000", string timeout = "90") =>
            BenchmarkArguments.Parse("-benchmark4v4", "-report", "report.json", "-scenario", "Tank1000",
                "-targetUnits", "1000", "-spawnUnits", spawn, "-view", view, "-duration", "30",
                "-timeoutSeconds", timeout);

        [Test]
        public void TankCounterTransitionWaitsOnceWithoutRenderingAnotherFrame()
        {
            int transitions = 0;
            using var steps = Benchmark4v4Controller.BeforeNextTankRender(() => transitions++).GetEnumerator();
            Assert.That(steps.MoveNext(), Is.True);
            Assert.That(steps.Current, Is.Null);
            Assert.That(transitions, Is.Zero);
            Assert.That(steps.MoveNext(), Is.False);
            Assert.That(transitions, Is.EqualTo(1));
        }

        [Test]
        public void CounterWindowAllowsOnlyOneExtraStartupSample()
        {
            foreach (int total in new[] { 0, 2, 5 })
            {
                var evidence = new TankCounterEvidence();
                Assert.That(evidence.CheckWindow(3, total, total), Is.False);
                Assert.That(evidence.Reason, Is.EqualTo("SampleCountMismatch"));
                Assert.That(evidence.TotalSamples, Is.EqualTo(total));
                Assert.That(evidence.NonPositiveSamples, Is.EqualTo(-1));
            }
            Assert.That(new TankCounterEvidence().CheckWindow(0, 0, 0), Is.False);
            Assert.That(new TankCounterEvidence().CheckWindow(3, 3, 3), Is.True);
            Assert.That(new TankCounterEvidence().CheckWindow(3, 4, 4), Is.True);
        }

        [Test]
        public void CounterWindowExcludesStopSampleRegardlessOfValue()
        {
            foreach (long tail in new long[] { 0, 99 })
            foreach (int startup in new[] { 0, 1 })
            {
                long[] samples = startup == 0 ? new long[] { 10, 20, tail } : new long[] { 0, 10, 20, tail };
                var evidence = new TankCounterEvidence();
                var values = new System.Collections.Generic.List<long>();
                evidence.ReadWindow(2, samples.Length - 1, samples.Length, i => samples[i], values.Add);
                Assert.That(values, Is.EqualTo(new long[] { 10, 20 }));
                Assert.That(evidence.WindowStart, Is.EqualTo(startup));
                Assert.That(evidence.WindowFirst, Is.EqualTo(10));
                Assert.That(evidence.WindowLast, Is.EqualTo(20));
                Assert.That(evidence.LastValue, Is.EqualTo(tail));
                Assert.That(evidence.NonPositiveSamples, Is.Zero);
            }
        }

        [Test]
        public void StopSampleCannotReplaceMissingOrNonPositiveFrame()
        {
            Assert.That(new TankCounterEvidence().CheckWindow(3, 2, 3), Is.False);
            Assert.That(new TankCounterEvidence().CheckWindow(3, 3, 5), Is.False);
            Assert.That(new TankCounterEvidence().CheckWindow(3, 3, 2), Is.False);
            var evidence = new TankCounterEvidence();
            long[] samples = { 0, 20, 30 };
            evidence.ReadWindow(2, 2, 3, i => samples[i], _ => { });
            Assert.That(evidence.Reason, Is.EqualTo("NonPositiveSamples"));
            Assert.That(evidence.NonPositiveSamples, Is.EqualTo(1));
        }

        [Test]
        public void TotalBatchCounterRequiresExactNameCounterFlagAndCountUnit()
        {
            const ProfilerMarkerDataUnit count = ProfilerMarkerDataUnit.Count;
            const MarkerFlags flag = MarkerFlags.Counter;
            foreach (string name in new[] { "Batches Count", "Total Batches Count" })
                Assert.That(BenchmarkReportData.IsTotalBatchCounter(name, count, flag), Is.True);
            foreach (string name in new[] { "Draw Calls Count", "Dynamic Batches Count",
                         "Static Batches Count", "Instanced Batches Count" })
                Assert.That(BenchmarkReportData.IsTotalBatchCounter(name, count, flag), Is.False);
            Assert.That(BenchmarkReportData.IsTotalBatchCounter("Batches Count", count, 0), Is.False);
            Assert.That(BenchmarkReportData.IsTotalBatchCounter("Batches Count", ProfilerMarkerDataUnit.Bytes, flag), Is.False);
        }

        [Test]
        public void CounterEvidenceCountsNonPositiveValuesIndependently()
        {
            var submit = new TankCounterEvidence();
            var batches = new TankCounterEvidence();
            submit.CheckWindow(3, 4, 4);
            batches.CheckWindow(3, 3, 3);
            Assert.That(submit.Accept(0), Is.False);
            Assert.That(submit.Accept(-1), Is.False);
            Assert.That(submit.Accept(1), Is.True);
            Assert.That(submit.NonPositiveSamples, Is.EqualTo(2));
            Assert.That(submit.Reason, Is.EqualTo("NonPositiveSamples"));
            Assert.That(batches.NonPositiveSamples, Is.Zero);
            Assert.That(batches.Reason, Is.Null);
        }

        [Test]
        public void MidViewRequiresExactlyOneThousandLightTanks()
        {
            Assert.That(Parse("Close").Errors, Is.Not.Empty);
            Assert.That(Parse(spawn: "1001").Errors, Is.Not.Empty);
            Assert.That(Parse(timeout: "600").Errors, Is.Not.Empty);
            Assert.That(BenchmarkArguments.Parse("-benchmark4v4", "-report", "r", "-screenshotDir", "s",
                "-view", "Mid").Errors, Is.Not.Empty);
            var options = Parse();
            Assert.That(options.Errors, Is.Empty);
            var config = options.LaunchConfig();
            using var fixture = new SpectatorEntryFixture(config);
            using var sampler = new ClashMetricsSampler(fixture.Manager, fixture.Match);
            fixture.Step();
            var sample = sampler.Sample();
            Assert.That(sample.LiveSeats, Is.EqualTo(8));
            Assert.That(sample.LiveMobileUnits, Is.EqualTo(1000));
            using var query = fixture.Manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitPose));
            using var ids = query.ToComponentDataArray<UnitIdentity>(Allocator.Temp);
            int tanks = 0;
            foreach (var id in ids)
            {
                if (id.IsStructure) continue;
                if (id.UnitId != 111) Assert.Fail($"Unexpected mobile unit {id.UnitId}");
                tanks++;
            }
            Assert.That(tanks, Is.EqualTo(1000));
            var report = new BenchmarkReportData { FirstTickPopulation = sample.LiveMobileUnits };
            report.DescribeScenario(options, config);
            report.RecordTick(sample, 1);
            report.ValidateScenario(options.Scenario);
            Assert.That(report.FailureReasons, Is.Empty);
            report.TickSamples.Add(new BenchmarkTickSample { LiveMobileUnits = 999, Land = 999 });
            report.ValidateScenario(options.Scenario);
            Assert.That(report.Status, Is.EqualTo("InvalidLoad"));
        }
    }
}

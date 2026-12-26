using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Simulation;
using static RtsDemo.Tests.AtlasSimPerfTests;
using Series = RtsDemo.Tests.AtlasStandardSeriesTests;

namespace RtsDemo.Tests
{
    public class AtlasDecisionTests
    {
        static readonly string[] Modes = { "full", "probe" };
        static string Env(string key) => Environment.GetEnvironmentVariable("RTS_ATLAS_DECISION_" + key);
        static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        [Serializable]
        internal sealed class Timing
        {
            public uint tick;
            public double wallMs;
            public int units;
        }

        [Serializable]
        internal sealed class Timings
        {
            public string revision;
            public List<Timing> segments = new();
        }

        static Record[] Reference(string phase, string revision)
        {
            string root = Env("REFERENCE");
            Assert.That(Path.IsPathFullyQualified(root), Is.True);
            StringAssert.IsMatch(@"\A[0-9a-f]{40}\z", revision);
            var verified = Read<Verification>(root, "verified");
            string previous = phase == "optimized" ? "baseline" : "optimized";
            Assert.That((verified.phase, verified.revision, verified.ticks), Is.EqualTo((previous, revision, Limit)));
            CollectionAssert.AreEqual(phase == "baseline" ? new[] { "full", "light", "minimal", "probe" } : Modes,
                verified.modes);
            var records = new Record[phase == "finish" ? 1 : Modes.Length];
            for (int i = 0; i < records.Length; i++)
            {
                var row = records[i] = Read<Record>(root, Modes[i]);
                Assert.That((row.phase, row.revision, row.mode, row.ticks),
                    Is.EqualTo((previous, revision, Modes[i], Limit)));
                Assert.That(row.segments.Count, Is.EqualTo(Limit / Interval));
                if (i == 0) continue;
                CheckStart(records[0], row);
                for (int j = 0; j < row.segments.Count; j++) CheckSegment(records[0], row.segments[j], j);
            }
            return records;
        }

        // 受管入口已经扣除启动和退出余量。终局不沿用 CaptureOne 的单局短时限。
        [Test, Timeout(3600000)]
        public void Compare()
        {
            if (Env("CHECK") != "1") Assert.Ignore("仅通过受管决策专项运行。");
            string root = Env("OUT"), phase = Env("PHASE"), revision = Env("REVISION");
            string referenceRevision = Env("REFERENCE_REVISION");
            Assert.That(Path.IsPathFullyQualified(root) && Directory.Exists(root), Is.True);
            Assert.That(Directory.GetFileSystemEntries(root), Is.Empty);
            Assert.That(phase, Is.EqualTo("baseline").Or.EqualTo("optimized").Or.EqualTo("finish"));
            long until = checked(long.Parse(Env("UNTIL")) * 1000);
            CheckHead(revision);
            var references = Reference(phase, referenceRevision);
            bool finish = phase == "finish";
            if (finish) Assert.That(revision, Is.EqualTo(referenceRevision), "终局必须使用已复核的优化版。");
            Record full = null;
            for (int i = 0; i < references.Length; i++)
            {
                Assert.That(Now, Is.LessThan(until));
                Assert.That(StageDiagnostics.Enabled, Is.False);
                var row = new Record { phase = phase, revision = revision, mode = Modes[i],
                    firstInProcess = i == 0, referenceRevision = referenceRevision };
                var frame = new Series.Frame { map = CompetitiveMapId.IsisCaldera2v2.ToString(),
                    seed = 17, position = "original", ticks = finish ? 90000u : Limit, until = until, tested = revision };
                if (finish)
                {
                    frame.token = frame.rules = frame.maps = frame.baseline = revision;
                    frame.segment = 1;
                    frame.seconds = 3600;
                }
                long begin = Stopwatch.GetTimestamp();
                var measure = new Measurement(root, row, full, references[i], begin,
                    finish ? new Timings { revision = revision } : null);
                if (measure.Probe) StageDiagnostics.Begin();
                try
                {
                    if (measure.Probe)
                    {
                        HeadlessDiagnostics.Begin();
                        DecisionProbe.Begin();
                    }
                    Series.RunMatch(root, frame, measure);
                }
                finally
                {
                    if (measure.Probe)
                    {
                        DecisionProbe.End();
                        HeadlessDiagnostics.End();
                        StageDiagnostics.End();
                    }
                }
                if (finish)
                {
                    CheckHead(revision);
                    Assert.That(frame.finished, Is.True, frame.stop);
                    return;
                }
                Assert.That((frame.tick, frame.stop), Is.EqualTo((Limit, "tick_limit")));
                Assert.That(row.segments.Count, Is.EqualTo(Limit / Interval));
                if (measure.Probe)
                    Assert.That(row.segments[(int)(14400 / Interval)].breakdown.Exists(r => r.seat == 5 && r.module == "Apply" && r.calls > 0),
                        Is.True, "乙队第二席在第 14400 至 16200 刻之间缺少决策记录。");
                row.totalMs = Ms(Stopwatch.GetTimestamp() - begin);
                row.ticks = frame.tick;
                Write(root, row.mode, row);
                full ??= row;
            }
            CheckHead(revision);
            Write(root, "verified", new Verification { phase = phase, revision = revision, ticks = Limit, modes = Modes });
        }
    }
}

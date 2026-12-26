using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Entities;
using UnityEngine;
using Series = RtsDemo.Tests.AtlasStandardSeriesTests;

namespace RtsDemo.Tests
{
    public class AtlasSimPerfTests
    {
        internal const uint Limit = 18000, Interval = 1800;
        const int TimeoutMs = 45 * 60 * 1000;
        static readonly string[] Modes = { "full", "light", "minimal", "probe" };
        static string Env(string key) => Environment.GetEnvironmentVariable("RTS_ATLAS_PERF_" + key);
        static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        static long Clock => Stopwatch.GetTimestamp();
        internal static double Ms(long elapsed) => elapsed * 1000d / Stopwatch.Frequency;

        [Serializable]
        internal sealed class Verification
        {
            public string phase, revision;
            public uint ticks;
            public string[] modes;
        }

        [Serializable]
        internal sealed class Record
        {
            public string phase, revision, referenceRevision, mode, map, position, opening, ruleset, mapVersion, teacher;
            public uint seed, ticks;
            public int tickRate;
            public string categories, initialDigest, allocationCounter;
            public bool firstInProcess;
            public double setupMs, initialDigestMs, firstStepMs, stepLoopMs, totalMs;
            public List<Segment> segments = new();
        }

        [Serializable]
        internal sealed class Segment
        {
            public uint tick, firstHit, firstLoss;
            public int units, orders, projectiles, doctrineEvents, launches, hits, beamHits, losses;
            public string digest, combatHash;
            public double wallMs, simulationMs, evidenceMs, digestMs, measurementMs, checkpointMs;
            public long mainThreadBytes;
            public int[] collections;
            public List<Reading> inclusiveModules;
            public List<Snapshot> light;
            public List<DecisionProbe.Row> breakdown;
        }

        [Serializable]
        internal sealed class Reading
        {
            public string module;
            public double ms;
            public int calls;
            public long bytes, allocationEvents;
        }

        [Serializable]
        internal sealed class Snapshot
        {
            public uint tick;
            public int seat, built, lost;
            public double damage;
            public float mass, energy;
        }

        internal static void CheckHead(string revision)
        {
            StringAssert.IsMatch(@"\A[0-9a-f]{40}\z", revision);
            using var git = Process.Start(new ProcessStartInfo("git", "rev-parse --verify HEAD")
            {
                WorkingDirectory = Application.dataPath, UseShellExecute = false,
                CreateNoWindow = true, RedirectStandardOutput = true
            });
            string actual = git.StandardOutput.ReadLine();
            git.WaitForExit();
            Assert.That(git.ExitCode, Is.Zero);
            Assert.That(actual, Is.EqualTo(revision), "受测工作树的 HEAD 与登记版本不符。");
        }

        internal static T Read<T>(string root, string name) =>
            JsonUtility.FromJson<T>(File.ReadAllText(Path.Combine(root, name + ".json")));

        internal static void Write(string root, string name, object value)
        {
            string path = Path.Combine(root, name + ".json");
            File.WriteAllText(path + ".tmp", JsonUtility.ToJson(value));
            if (File.Exists(path)) File.Replace(path + ".tmp", path, null);
            else File.Move(path + ".tmp", path);
        }

        static Record[] LoadBaseline(string root, out string revision)
        {
            Assert.That(Path.IsPathFullyQualified(root), Is.True);
            var verified = Read<Verification>(root, "verified");
            Assert.That(verified.phase, Is.EqualTo("baseline"));
            Assert.That(verified.ticks, Is.EqualTo(Limit));
            CollectionAssert.AreEqual(Modes, verified.modes);
            revision = verified.revision;
            StringAssert.IsMatch(@"\A[0-9a-f]{40}\z", revision);
            var records = new Record[Modes.Length];
            for (int i = 0; i < Modes.Length; i++)
            {
                var row = records[i] = Read<Record>(root, Modes[i]);
                Assert.That((row.phase, row.revision, row.mode, row.ticks),
                    Is.EqualTo(("baseline", revision, Modes[i], Limit)));
                Assert.That(row.segments.Count, Is.EqualTo(Limit / Interval));
                if (i == 0) continue;
                CheckStart(records[0], row);
                for (int j = 0; j < row.segments.Count; j++)
                    CheckSegment(records[0], row.segments[j], j);
            }
            return records;
        }

        internal static void CheckStart(Record expected, Record actual)
        {
            Assert.That((actual.map, actual.seed, actual.position, actual.opening, actual.tickRate),
                Is.EqualTo((expected.map, expected.seed, expected.position, expected.opening, expected.tickRate)));
            Assert.That((actual.ruleset, actual.mapVersion, actual.teacher, actual.categories),
                Is.EqualTo((expected.ruleset, expected.mapVersion, expected.teacher, expected.categories)));
            Assert.That(actual.initialDigest, Is.EqualTo(expected.initialDigest), "第零刻状态不同。");
        }

        internal static void CheckSegment(Record expected, Segment actual, int index)
        {
            var other = expected.segments[index];
            string label = $"对照 {expected.phase}/{expected.mode} 第 {actual.tick} 刻";
            Assert.That(actual.tick, Is.EqualTo((index + 1) * Interval), label);
            Assert.That(actual.tick, Is.EqualTo(other.tick), label);
            if (actual.digest != other.digest)
            {
                var left = other.digest.Split(',');
                var right = actual.digest.Split(',');
                var names = TickDigest.CsvHeader.Split(',');
                for (int i = 0; i < names.Length; i++)
                    Assert.That(right[i], Is.EqualTo(left[i]), $"{label}，{names[i]} 不同。");
                Assert.Fail($"{label}，摘要格式不同。");
            }
            Assert.That(actual.combatHash, Is.EqualTo(other.combatHash), label);
            Assert.That((actual.firstHit, actual.firstLoss), Is.EqualTo((other.firstHit, other.firstLoss)), label);
            Assert.That((actual.units, actual.orders, actual.projectiles, actual.doctrineEvents),
                Is.EqualTo((other.units, other.orders, other.projectiles, other.doctrineEvents)), label);
            Assert.That((actual.launches, actual.hits, actual.beamHits, actual.losses),
                Is.EqualTo((other.launches, other.hits, other.beamHits, other.losses)), label);
        }

        [Test, Timeout(TimeoutMs)]
        public void Compare()
        {
            if (Env("CHECK") != "1") Assert.Ignore("仅通过受管性能专项运行。");
            long start = Now;
            string root = Env("OUT"), phase = Env("PHASE"), revision = Env("REVISION"), reference = Env("REFERENCE");
            Assert.That(Path.IsPathFullyQualified(root) && Directory.Exists(root), Is.True);
            Assert.That(Directory.GetFileSystemEntries(root), Is.Empty);
            Assert.That(phase, Is.EqualTo("baseline").Or.EqualTo("optimized"));
            Assert.That(long.TryParse(Env("UNTIL"), out long seconds), Is.True);
            long until = Math.Min(checked(seconds * 1000), start + TimeoutMs);
            Assert.That(until, Is.GreaterThan(Now));
            CheckHead(revision);
            string referenceRevision = null;
            Record[] baseline = null;
            if (phase == "optimized") baseline = LoadBaseline(reference, out referenceRevision);
            else Assert.That(string.IsNullOrEmpty(reference), Is.True);

            Record full = null;
            for (int i = 0; i < Modes.Length; i++)
            {
                Assert.That(Now, Is.LessThan(until));
                Assert.That(StageDiagnostics.Enabled, Is.False);
                var row = new Record { phase = phase, revision = revision, mode = Modes[i],
                    firstInProcess = i == 0, referenceRevision = referenceRevision };
                var frame = new Series.Frame { map = CompetitiveMapId.IsisCaldera2v2.ToString(),
                    seed = 17, position = "original", ticks = Limit, until = until, tested = revision };
                long begin = Clock;
                var measure = new Measurement(root, row, full, baseline?[i], begin);
                if (measure.Probe) StageDiagnostics.Begin();
                try
                {
                    if (measure.Probe) HeadlessDiagnostics.Begin();
                    Series.RunMatch(root, frame, measure);
                }
                finally
                {
                    if (measure.Probe)
                    {
                        HeadlessDiagnostics.End();
                        StageDiagnostics.End();
                    }
                }
                Assert.That((frame.tick, frame.stop), Is.EqualTo((Limit, "tick_limit")));
                Assert.That(row.segments.Count, Is.EqualTo(Limit / Interval));
                row.totalMs = Ms(Clock - begin);
                row.ticks = frame.tick;
                Write(root, row.mode, row);
                full ??= row;
            }
            CheckHead(revision);
            Assert.That(Now, Is.LessThan(until));
            Write(root, "verified", new Verification { phase = phase, revision = revision, ticks = Limit, modes = Modes });
        }

        internal sealed class Measurement
        {
            readonly string root;
            readonly Record row, full, baseline;
            readonly long begin;
            readonly AtlasDecisionTests.Timings timings;
            internal readonly bool Probe;
            readonly TickDigest.BattleHistory history = new();
            readonly int[] gc = new int[GC.MaxGeneration + 1];
            TickDigest.CombatWindow combat;
            Segment segment;
            long loop, start, allocated, step, evidenceStart, outcomesStart;
            long simulation, evidence, outcomes;
            internal bool Full => row.mode == "full";

            internal Measurement(string root, Record row, Record full, Record baseline, long begin,
                AtlasDecisionTests.Timings timings = null)
            {
                this.root = root;
                this.row = row;
                this.full = full;
                this.baseline = baseline;
                this.begin = begin;
                this.timings = timings;
                Probe = row.mode == "probe";
            }

            internal void Start(Series.Frame frame, EntityManager manager, Entity match)
            {
                row.map = frame.map;
                row.position = frame.position;
                row.seed = frame.seed;
                row.opening = frame.opening;
                row.tickRate = frame.tickRate;
                row.ruleset = frame.ruleset;
                row.mapVersion = frame.mapVersion;
                row.teacher = frame.teacher;
                row.categories = TickDigest.CsvHeader;
                Assert.That(row.categories.Split(',').Length, Is.EqualTo(12));
                if (Probe) row.allocationCounter = HeadlessDiagnostics.AllocationCounter;
                long ready = Clock;
                row.setupMs = Ms(ready - begin);
                row.initialDigest = TickDigest.Capture(manager, match, history).CsvRow();
                row.initialDigestMs = Ms(Clock - ready);
                if (full != null) CheckStart(full, row);
                if (baseline != null) CheckStart(baseline, row);
                loop = Clock;
                ResetSegment();
            }

            void ResetSegment()
            {
                segment = new Segment();
                if (row.mode == "light") segment.light = new List<Snapshot>();
                combat = new TickDigest.CombatWindow();
                simulation = evidence = outcomes = 0;
                allocated = ManagedAllocationCounter.Available ? GC.GetAllocatedBytesForCurrentThread() : -1;
                for (int i = 0; i < gc.Length; i++) gc[i] = GC.CollectionCount(i);
                start = Clock;
            }

            internal void BeginStep() => step = Clock;

            internal void BeginEvidence() => evidenceStart = Clock;

            internal void EndEvidence(bool beforeCombat = false)
            {
                long delta = Clock - evidenceStart;
                evidence += delta;
                // 战斗前的观察嵌在单步里，从仿真耗时扣除。
                if (beforeCombat) step += delta;
            }

            internal void BeginOutcomes()
            {
                if (Probe) outcomesStart = Clock;
            }

            internal void EndStep()
            {
                long end = Clock;
                if (Probe) outcomes += end - outcomesStart;
                simulation += end - step;
                if (row.firstStepMs == 0) row.firstStepMs = Ms(end - step);
            }

            internal void Sample(EntityManager manager, Entity match, EntityQuery units, uint tick)
            {
                if (segment.light != null && tick % MatchState.TickRate == 0)
                {
                    BeginEvidence();
                    var economy = manager.GetBuffer<SeatEconomy>(match, true);
                    foreach (var ledger in manager.GetBuffer<SeatLedger>(match, true))
                    foreach (var account in economy)
                        if (account.SeatIndex == ledger.SeatIndex)
                            segment.light.Add(new Snapshot { tick = tick, seat = ledger.SeatIndex,
                                built = ledger.UnitsBuilt, lost = ledger.Lost, damage = ledger.TotalDamageDealt,
                                mass = account.MassStored, energy = account.EnergyStored });
                    EndEvidence();
                }
                if (timings != null && tick > Limit)
                {
                    if (tick % Interval == 0) SaveTiming(units, tick);
                    return;
                }
                combat.Record(manager, match, tick);
                if (tick % Interval != 0) return;

                segment.tick = tick;
                segment.units = units.CalculateEntityCount();
                segment.orders = manager.GetBuffer<WorkOrder>(match, true).Length;
                segment.projectiles = manager.GetBuffer<Projectile>(match, true).Length;
                segment.doctrineEvents = manager.GetBuffer<AiDoctrineEvent>(match, true).Length;
                segment.launches = combat.Launches;
                segment.hits = combat.Hits;
                segment.beamHits = combat.BeamHits;
                segment.losses = combat.Losses;
                segment.firstHit = combat.FirstHit;
                segment.firstLoss = combat.FirstLoss;
                segment.combatHash = combat.Hash;
                long digestStart = Clock;
                segment.digest = TickDigest.Capture(manager, match, history).CsvRow();
                segment.digestMs = Ms(Clock - digestStart);
                if (Probe)
                {
                    ReadModules();
                    segment.breakdown = DecisionProbe.Consume();
                }
                segment.simulationMs = Ms(simulation);
                segment.evidenceMs = Ms(evidence);
                segment.wallMs = Ms(Clock - start);
                // 测量包含摘要、逐刻事件散列、停表检查和循环开销。段间落盘与比对另计。
                segment.measurementMs = segment.wallMs - segment.simulationMs - segment.evidenceMs;
                segment.mainThreadBytes = allocated < 0 ? -1 : GC.GetAllocatedBytesForCurrentThread() - allocated;
                segment.collections = new int[gc.Length];
                for (int i = 0; i < gc.Length; i++) segment.collections[i] = GC.CollectionCount(i) - gc[i];
                int index = row.segments.Count;
                row.segments.Add(segment);
                long checkpoint = Clock;
                // 保留出现差异的原件。只有完成全部比较，才会写入最终刻数和 verified.json。
                if (timings == null) Write(root, row.mode, row);
                else SaveTiming(units, tick);
                if (full != null) CheckSegment(full, segment, index);
                if (baseline != null) CheckSegment(baseline, segment, index);
                segment.checkpointMs = Ms(Clock - checkpoint);
                row.stepLoopMs = Ms(Clock - loop);
                if (tick < Limit) ResetSegment();
            }

            internal void SaveTiming(EntityQuery units, uint tick)
            {
                if (timings == null) return;
                var rows = timings.segments;
                if (rows.Count != 0 && rows[rows.Count - 1].tick == tick) return;
                rows.Add(new AtlasDecisionTests.Timing
                    { tick = tick, wallMs = Ms(Clock - start), units = units.CalculateEntityCount() });
                Write(root, "timings", timings);
                start = Clock;
            }

            // 模块包含子调用。工作线程记录的是累计执行时间，各项不能相加推算墙钟耗时。
            void ReadModules()
            {
                var values = segment.inclusiveModules = new List<Reading>();
                values.Add(new Reading { module = "DoctrineOutcomeSystem", ms = Ms(outcomes), calls = (int)Interval });
                for (Stage stage = 0; stage < Stage.Presentation; stage++)
                {
                    double elapsed = StageDiagnostics.ConsumeMs(stage);
                    values.Add(new Reading { module = stage.ToString(), ms = elapsed });
                }
                for (ManagedStage stage = 0; stage < ManagedStage.Count; stage++)
                {
                    var sample = HeadlessDiagnostics.Consume(stage);
                    if (sample.Calls == 0) continue;
                    values.Add(new Reading { module = stage.ToString(), ms = sample.Ms, calls = sample.Calls,
                        bytes = sample.Bytes, allocationEvents = sample.AllocEvents });
                }
            }
        }
    }
}

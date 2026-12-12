using System;
using Unity.Profiling.LowLevel.Unsafe;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Jobs.LowLevel.Unsafe;

namespace RtsDemo.Simulation
{
    public enum Stage
    {
        StrategicAI, Doctrine, LatticeTopology, Economy, LandCombat, SpatialIndex, PathAndFlow,
        MovementAndConflicts, Intelligence, CombatResolution, JobSchedule, JobComplete, JobOnMain,
        JobOnWorkers, Presentation, PresentationSchedule, PresentationComplete, Count
    }

    // A single foreground session. Fixed simulation jobs complete before the next tick.
    // One counter per thread avoids atomics. Async presentation jobs never access this storage.
    public static class StageDiagnostics
    {
        struct Key { }
        static readonly SharedStatic<FixedList4096Bytes<long>> counters =
            SharedStatic<FixedList4096Bytes<long>>.GetOrCreate<Key>();
        const int ThreadBase = (int)Stage.Count;
        public static bool Enabled => counters.Data.Length != 0;

        public static void Begin()
        {
            if (Enabled) throw new InvalidOperationException("Stage capture already active");
            counters.Data = default;
            counters.Data.Length = ThreadBase + JobsUtility.ThreadIndexCount;
        }

        public static void End() => counters.Data = default;

        public static double ConsumeMs(Stage stage)
        {
            if (!Enabled) return 0;
            ref var values = ref counters.Data;
            int index = (int)stage;
            long ticks = values[index];
            values[index] = 0;
            if (stage == Stage.JobOnWorkers)
                for (int i = ThreadBase + 1; i < values.Length; i++)
                {
                    ticks += values[i];
                    values[i] = 0;
                }
            var ratio = ProfilerUnsafeUtility.TimestampToNanosecondsConversionRatio;
            return ticks * (1e-6 * ratio.Numerator / ratio.Denominator);
        }

        public readonly struct Scope : IDisposable
        {
            readonly long start;
            readonly int index;

            internal Scope(int index)
            {
                this.index = index;
                start = ProfilerUnsafeUtility.Timestamp;
            }

            public void Dispose()
            {
                if (start != 0) counters.Data[index] += ProfilerUnsafeUtility.Timestamp - start;
            }
        }

        public static Scope Measure(Stage stage) => Enabled ? new Scope((int)stage) : default;

        internal static Scope ExecuteJob()
        {
            if (!Enabled) return default;
            int thread = JobsUtility.ThreadIndex;
            return new Scope(thread == 0 ? (int)Stage.JobOnMain : ThreadBase + thread);
        }

        internal static void RunParallel<T>(T job, int count, int batch) where T : struct, IJobParallelFor
        {
            var schedule = Measure(Stage.JobSchedule);
            var handle = job.Schedule(count, batch);
            schedule.Dispose();
            using var complete = Measure(Stage.JobComplete);
            handle.Complete();
        }
    }
}

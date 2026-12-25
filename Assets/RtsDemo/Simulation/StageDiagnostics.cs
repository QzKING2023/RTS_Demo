using System;
using Unity.Profiling;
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
        JobOnWorkers, Apply, Projectile,
        ApplySeat0, ApplySeat1, ApplySeat2, ApplySeat3, ApplySeat4, ApplySeat5, ApplySeat6, ApplySeat7,
#if UNITY_EDITOR
        Targeting,
#endif
        Presentation, PresentationSchedule, PresentationComplete,
        AppearanceSync, AppearanceSpawnDestroy, AppearanceOpenPassages, ApplyFrame, Count
    }

#if UNITY_EDITOR
    // 仅供无头测试在主线程使用。Burst 作业只接触下方的 SharedStatic。
    public enum ManagedStage
    {
        AiUpdate, StrategicObservation, AtlasMobility, AtlasResponse, AtlasColossusRoute, Observer, Count
    }

    public static class HeadlessDiagnostics
    {
        public struct Sample
        {
            public int Calls;
            public long Bytes, AllocEvents, Elapsed;
            public double Ms => Elapsed * 1000d / System.Diagnostics.Stopwatch.Frequency;
        }

        static Sample[] samples;
        static ProfilerRecorder[] recorders;
        static int[] depth;
        public static string AllocationCounter { get; private set; } = "Unavailable";

        public static void Begin()
        {
            if (samples != null)
                throw new InvalidOperationException("需要独占采集窗口。");
            int count = (int)ManagedStage.Count;
            samples = new Sample[count];
            depth = new int[count];
            if (ManagedAllocationCounter.Available)
            {
                AllocationCounter = "Bytes";
                recorders = null;
                return;
            }
            var probe = new ProfilerRecorder("GC.Alloc", 1,
                ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
            bool eventsOk = false;
            if (probe.Valid)
            {
                probe.Start();
                GC.KeepAlive(new byte[128]);
                probe.Stop();
                eventsOk = probe.Count > 0 && probe.GetSample(0).Count > 0;
                probe.Dispose();
            }
            if (eventsOk)
            {
                AllocationCounter = "Events";
                recorders = new ProfilerRecorder[count];
                for (int i = 0; i < count; i++)
                    recorders[i] = new ProfilerRecorder("GC.Alloc", 1,
                        ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
            }
            else
            {
                AllocationCounter = "Unavailable";
                recorders = null;
            }
        }

        public static void End()
        {
            if (recorders != null)
            {
                for (int i = 0; i < recorders.Length; i++)
                    if (recorders[i].Valid) recorders[i].Dispose();
                recorders = null;
            }
            depth = null;
            samples = null;
        }

        public static Sample Consume(ManagedStage stage)
        {
            var sample = samples[(int)stage];
            samples[(int)stage] = default;
            return sample;
        }

        public static Scope Measure(ManagedStage stage) => samples == null ? default : new Scope(stage);

        public readonly struct Scope : IDisposable
        {
            readonly ManagedStage stage;
            readonly long start, bytes;
            readonly bool outer, trackBytes, trackEvents;

            internal Scope(ManagedStage stage)
            {
                this.stage = stage;
                int index = (int)stage;
                outer = depth[index]++ == 0;
                trackBytes = outer && recorders == null && AllocationCounter == "Bytes";
                trackEvents = outer && recorders != null && recorders[index].Valid;
                bytes = trackBytes ? GC.GetAllocatedBytesForCurrentThread() : 0;
                if (trackEvents)
                {
                    recorders[index].Reset();
                    recorders[index].Start();
                }
                start = System.Diagnostics.Stopwatch.GetTimestamp();
            }

            public void Dispose()
            {
                if (start == 0) return;
                long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - start;
                int index = (int)stage;
                ref var sample = ref samples[index];
                if (trackEvents)
                {
                    recorders[index].Stop();
                    if (recorders[index].Count > 0)
                        sample.AllocEvents += recorders[index].GetSample(0).Count;
                }
                else if (trackBytes)
                    sample.Bytes += GC.GetAllocatedBytesForCurrentThread() - bytes;
                depth[index]--;
                if (outer) sample.Elapsed += elapsed;
                sample.Calls++;
            }
        }
    }
#endif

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

        // One interval, three views. The tick reader must not reset the frame accumulator.
        public readonly struct ApplyScope : IDisposable
        {
            readonly long start;
            readonly byte seat;

            internal ApplyScope(byte seat)
            {
                this.seat = seat;
                start = ProfilerUnsafeUtility.Timestamp;
            }

            public void Dispose()
            {
                if (start == 0) return;
                long elapsed = ProfilerUnsafeUtility.Timestamp - start;
                ref var values = ref counters.Data;
                values[(int)Stage.Apply] += elapsed;
                values[(int)Stage.ApplyFrame] += elapsed;
                if (seat < 8) values[(int)Stage.ApplySeat0 + seat] += elapsed;
            }
        }

        public static ApplyScope MeasureApply(byte seat) => Enabled ? new ApplyScope(seat) : default;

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

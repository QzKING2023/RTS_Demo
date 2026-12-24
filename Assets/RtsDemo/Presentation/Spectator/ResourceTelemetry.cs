using System;
using System.Diagnostics;
using UnityEngine.Profiling;

namespace RtsDemo.Presentation
{
    [Serializable]
    public struct MemoryCheckpoint
    {
        public string Name;
        public uint Tick;
        public int MobileUnits;
        public MemorySample Memory;
        public long WorkingSetBytes, GraphicsDriverEstimateBytes;

        public static MemoryCheckpoint Read(string name, uint tick, int mobile = -1)
        {
            long workingSet = -1;
            try
            {
                using var process = Process.GetCurrentProcess();
                workingSet = process.WorkingSet64;
            }
            catch (System.ComponentModel.Win32Exception) { }
            catch (NotSupportedException) { }
            long graphics = Profiler.GetAllocatedMemoryForGraphicsDriver();
            return new MemoryCheckpoint { Name = name, Tick = tick, MobileUnits = mobile,
                Memory = MemorySample.Read(), WorkingSetBytes = workingSet > 0 ? workingSet : -1,
                GraphicsDriverEstimateBytes = graphics > 0 ? graphics : -1 };
        }
    }

    [Serializable]
    public struct MemorySample
    {
        public long ManagedHeapBytes, UnityAllocatedBytes, UnityReservedBytes;

        public static MemorySample Read()
        {
            long used = Profiler.GetTotalAllocatedMemoryLong();
            long reserved = Profiler.GetTotalReservedMemoryLong();
            return new MemorySample
            {
                ManagedHeapBytes = GC.GetTotalMemory(false),
                UnityAllocatedBytes = used > 0 ? used : -1,
                UnityReservedBytes = reserved > 0 ? reserved : -1
            };
        }

        public void Include(MemorySample sample)
        {
            ManagedHeapBytes = Math.Max(ManagedHeapBytes, sample.ManagedHeapBytes);
            UnityAllocatedBytes = Math.Max(UnityAllocatedBytes, sample.UnityAllocatedBytes);
            UnityReservedBytes = Math.Max(UnityReservedBytes, sample.UnityReservedBytes);
        }

        public const string Scope = "Global managed heap and Unity native allocator snapshots, -1 if profiler counter unavailable. No forced collection or per-world attribution.";
    }

    [Serializable]
    public sealed class BatchResources
    {
        public string Scope = MemorySample.Scope + " Peak sampled at initialization, every 128 ticks and finish. Wall time includes pauses and disposal, excludes ledger writes.";
        public MemorySample BeforeLaunch, Initialized, Peak, End, AfterRelease;
        public double WallSeconds, TicksPerSecond;
        public long LaunchMainThreadBytes;
        public RtsDemo.Simulation.FlowFieldMetrics Flow;
        public double FlowHitRate;
        readonly long start = Stopwatch.GetTimestamp();
        readonly long allocationStart = GC.GetAllocatedBytesForCurrentThread();

        internal BatchResources() => BeforeLaunch = MemorySample.Read();

        internal void Ready()
        {
            LaunchMainThreadBytes = RtsDemo.Simulation.ManagedAllocationCounter.Available
                ? GC.GetAllocatedBytesForCurrentThread() - allocationStart : -1;
            Peak = Initialized = MemorySample.Read();
        }

        internal void Released(uint ticks)
        {
            AfterRelease = MemorySample.Read();
            WallSeconds = (Stopwatch.GetTimestamp() - start) / (double)Stopwatch.Frequency;
            TicksPerSecond = ticks / WallSeconds;
        }
    }
}

using System;
using System.Collections.Generic;
using RtsDemo.Simulation;

namespace RtsDemo.Presentation
{
    public partial class BenchmarkReportData
    {
        public BenchmarkResources Resources;

        public void BeginResourceWindow()
        {
            if (!DiagnosticsEnabled)
            {
                UnavailableMetrics.Add("Allocation, memory and flow fields: diagnostics disabled");
                return;
            }
            Resources ??= new BenchmarkResources();
            Resources.Begin();
            if (!Resources.AllocationCounterAvailable)
                UnavailableMetrics.Add("Main-thread allocation counter failed allocation probe");
            if (Resources.WindowStart.UnityAllocatedBytes < 0 || Resources.WindowStart.UnityReservedBytes < 0)
                UnavailableMetrics.Add("Unity native allocator counters missing (-1)");
        }
    }

    [Serializable]
    public struct FrameMemory
    {
        public int Frame;
        public long MainThreadBytes;
        public MemorySample Memory;
    }

    [Serializable]
    public sealed class BenchmarkResources
    {
        public string Scope = MemorySample.Scope +
            " Frame deltas include simulation, presentation and diagnostics. Tick deltas cover fixed-step main thread only, including instrumentation, excluding workers and report collection. Peaks sampled at frame boundaries. TickAllocationEvents uses GC.Alloc counts if bytes unavailable. -1 indicates absent counter.";
        public string FlowScope = "Hits / queries (-1 without queries), one build per miss. Bytes cover native cost grids only. Window may start with warm cache.";
        public List<FrameMemory> FrameSamples = new(32768);
        public List<long> TickBytes = new(8192);
        public List<long> TickAllocationEvents = new(8192);
        public MemorySample BeforeLaunch, AfterLaunch, WindowStart, Peak;
        public FlowFieldMetrics Flow;
        public double FlowHitRate = -1;
        public long LaunchMainThreadBytes = -1, TickMainThreadBytes, MaxTickMainThreadBytes, FrameMainThreadBytes;
        public string ZeroAllocationStatus = "NoSamples";
        public bool AllocationCounterAvailable;
        long last;

        public BenchmarkResources()
        {
            AllocationCounterAvailable = ManagedAllocationCounter.Available;
            BeforeLaunch = MemorySample.Read();
            last = GC.GetAllocatedBytesForCurrentThread();
        }

        internal void Initialized()
        {
            if (AllocationCounterAvailable) LaunchMainThreadBytes = GC.GetAllocatedBytesForCurrentThread() - last;
            AfterLaunch = MemorySample.Read();
        }

        internal void Begin()
        {
            Peak = WindowStart = MemorySample.Read();
            last = GC.GetAllocatedBytesForCurrentThread();
            if (!AllocationCounterAvailable)
                FrameMainThreadBytes = -1;
        }

        internal void Tick(ClashTickSample sample)
        {
            Flow = sample.Flow;
            FlowHitRate = Flow.HitRate;
            long bytes = sample.MainThreadBytes;
            TickBytes.Add(bytes);
            TickAllocationEvents.Add(bytes < 0 ? sample.AllocationEvents : -1);
            if (bytes < 0)
                TickMainThreadBytes = MaxTickMainThreadBytes = -1;
            else if (TickMainThreadBytes >= 0)
            {
                TickMainThreadBytes += bytes;
                MaxTickMainThreadBytes = Math.Max(MaxTickMainThreadBytes, bytes);
            }
            long measured = bytes < 0 ? sample.AllocationEvents : bytes;
            if (measured > 0) ZeroAllocationStatus = "MissedTarget";
            else if (measured < 0 && ZeroAllocationStatus != "MissedTarget") ZeroAllocationStatus = "Unavailable";
            else if (ZeroAllocationStatus == "NoSamples") ZeroAllocationStatus = "Passed";
        }

        internal void Frame(int frame)
        {
            long now = GC.GetAllocatedBytesForCurrentThread();
            long bytes = AllocationCounterAvailable ? now - last : -1;
            last = now;
            if (AllocationCounterAvailable) FrameMainThreadBytes += bytes;
            var memory = MemorySample.Read();
            Peak.Include(memory);
            FrameSamples.Add(new FrameMemory { Frame = frame, MainThreadBytes = bytes, Memory = memory });
        }
    }
}

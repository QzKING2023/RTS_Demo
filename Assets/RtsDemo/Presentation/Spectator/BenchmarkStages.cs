using System;
using System.Collections.Generic;
using RtsDemo.Simulation;
using UnityEngine;
using Unity.Profiling;

namespace RtsDemo.Presentation
{
    [Serializable] public struct StageSample
    {
        public uint Tick;
        public int Frame;
        public double Ms;
    }

    [Serializable] public class StageSeries
    {
        public string Name, Unit;
        public List<StageSample> Samples;
        public TimingSummary Timing;
    }

    public partial class BenchmarkReportData
    {
        public List<StageSeries> Stages = new();
        public string StageAccounting;
        bool capturingStages;
        public TimingSummary CpuFrame, GpuFrame;
        public string CpuFrameSource;
        ProfilerRecorder mainThread;
        FrameTiming[] timings;
        List<double> gpu, cpu;
        ulong lastTimestamp;

        // 取窗口中收到的延迟样本。丢弃前八帧，按时间戳去重，不与单帧编号强行配对。
        public void CaptureFrameTiming(int frameIndex)
        {
            if (timings == null) return;
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, timings) == 0) return;
            var sample = timings[0];
            if (sample.frameStartTimestamp <= lastTimestamp) return;
            lastTimestamp = sample.frameStartTimestamp;
            if (frameIndex < 8) return;
            if (sample.gpuFrameTime > 0 && !double.IsInfinity(sample.gpuFrameTime)) gpu.Add(sample.gpuFrameTime);
            if (sample.cpuFrameTime > 0 && !double.IsInfinity(sample.cpuFrameTime)) cpu.Add(sample.cpuFrameTime);
        }

        public void StartStageCapture()
        {
            if (!DiagnosticsEnabled) return;
            StageDiagnostics.Begin();
            capturingStages = true;
            StageAccounting = "Inclusive main-thread wall ms. Doctrine includes Apply and outcome, Apply nests in StrategicAI. " +
                "LandCombat includes spatial, path, movement, intelligence and resolution. Schedule and Complete nest in stages. " +
                "Complete includes helping and waiting. JobOnMain and JobOnWorkers sum simulation Execute wall times per thread, " +
                "including inline Run, overlapping each other and main. Presentation sums visual systems, bootstrap and HUD callbacks. " +
                "Unit motion sampling in Presentation overlaps the fixed step. Per-frame Tick=0. " +
                "Zero means no measured work. Do not add nested or concurrent times.";
            for (Stage stage = 0; stage < Stage.Count; stage++)
            {
                bool frame = stage >= Stage.Presentation;
                Stages.Add(new StageSeries { Name = stage.ToString(), Unit = frame ? "Frame" : "Tick",
                    Samples = new List<StageSample>(frame ? 32768 : 8192) });
            }
            UnavailableMetrics.Add("Pure blocked time: Complete can run jobs on the caller");
            UnavailableMetrics.Add("Asynchronous visual worker time: jobs can span presentation frames");
            if (LoadSource == "AtlasOpening")
            {
                StageAccounting += " Projectile covers flight and hit collection. AppearanceSync includes spawn, destroy and passages. " +
                    "CpuFrame and GpuFrame summarize delayed timestamps after an eight-frame guard.";
                mainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 32768);
                if (FrameTimingManager.IsFeatureEnabled())
                {
                    timings = new FrameTiming[1];
                    gpu = new List<double>(8192);
                    cpu = new List<double>(8192);
                }
                else UnavailableMetrics.Add("GPU/CPU FrameTimingManager disabled or unsupported (enableFrameTimingStats)");
            }
            else if (!FrameTimingManager.IsFeatureEnabled())
                UnavailableMetrics.Add("GPU time: Frame Timing Stats disabled or unsupported");
            else
                UnavailableMetrics.Add("GPU time: delayed samples cannot be assigned to measured frame IDs");
        }

        void CaptureStages(uint tick, int frame, Stage first, Stage end)
        {
            if (!capturingStages) return;
            for (var stage = first; stage < end; stage++)
                Stages[(int)stage].Samples.Add(new StageSample
                    { Tick = tick, Frame = frame, Ms = StageDiagnostics.ConsumeMs(stage) });
        }

        public void StopStageCapture()
        {
            if (!capturingStages) return;
            capturingStages = false;
            StageDiagnostics.End();
            if (timings != null)
            {
                if (gpu.Count > 0) GpuFrame = TimingSummary.From(gpu);
                else UnavailableMetrics.Add("GPU: no positive gpuFrameTime with a unique timestamp");
                if (cpu.Count > 0)
                {
                    CpuFrame = TimingSummary.From(cpu);
                    CpuFrameSource = "FrameTimingManager.cpuFrameTime";
                }
                else UnavailableMetrics.Add("CPU: no positive cpuFrameTime with a unique timestamp");
                timings = null;
            }
            if (LoadSource == "AtlasOpening")
            {
                if (mainThread.Valid)
                {
                    mainThread.Stop();
                    if (CpuFrame == null)
                    {
                        var samples = new List<double>(mainThread.Count);
                        // 启动所在帧仅覆盖尾部，舍弃它。该计数器包含主线程等待时间。
                        for (int i = 1; i < mainThread.Count; i++)
                        {
                            long ns = mainThread.GetSample(i).Value;
                            if (ns > 0) samples.Add(ns * 1e-6);
                        }
                        if (samples.Count > 0)
                        {
                            CpuFrame = TimingSummary.From(samples);
                            CpuFrameSource = "ProfilerRecorder Main Thread (including waits)";
                        }
                    }
                    mainThread.Dispose();
                }
                if (CpuFrame == null) UnavailableMetrics.Add("CPU Main Thread recorder returned no samples");
            }
            foreach (var series in Stages)
                series.Timing = TimingSummary.From(series.Samples.ConvertAll(s => s.Ms));
        }
    }
}

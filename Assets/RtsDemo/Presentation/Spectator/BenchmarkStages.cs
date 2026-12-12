using System;
using System.Collections.Generic;
using RtsDemo.Simulation;
using UnityEngine;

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
            if (!FrameTimingManager.IsFeatureEnabled())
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
            foreach (var series in Stages)
                series.Timing = TimingSummary.From(series.Samples.ConvertAll(s => s.Ms));
        }
    }
}

using System;
using System.Collections.Generic;
using RtsDemo.Simulation;

namespace RtsDemo.Presentation
{
    [Serializable] public struct RenderQualitySample
    {
        public int Frame, QualityLevel;
        public float RenderScale, BufferScaleX, BufferScaleY;
        public bool Reduced;
    }

    [Serializable] public struct BenchmarkFrameSample
    {
        public int Frame, TickCount;
        public double DurationMs, HudSimEcsMs;
    }

    [Serializable] public struct BenchmarkTickSample
    {
        public uint Tick;
        public int Frame, LiveMobileUnits, LiveStructures, WreckageCount, TickPeakInFlightProjectiles, InFlightProjectiles;
        public uint ShotsFired;
        public int Land, SeaSurface, Submerged, Air, MovedUnits, CellCrossings, RampUnits, NearGoalUnits, LatticeLinks;
        public double AlphaDamage, BravoDamage;
        public double DurationMs;
    }

    public partial class BenchmarkReportData
    {
        const double CameraBudgetMs = 16.67;
        public List<BenchmarkFrameSample> FrameSamples = new(32768);
        public List<RenderQualitySample> RenderQualityChanges = new();
        public string GpuTimingStatus = "Unavailable";

        // Record the starting configuration and transitions only. A missing URP scale is unknown.
        public void RecordQuality(int frame, int level, float scale, float x, float y)
        {
            bool reduced = false;
            if (RenderQualityChanges.Count > 0)
            {
                var last = RenderQualityChanges[^1];
                if (level == last.QualityLevel && scale == last.RenderScale &&
                    x == last.BufferScaleX && y == last.BufferScaleY) return;
                reduced = level < last.QualityLevel || (scale > 0 && scale < last.RenderScale)
                    || (x > 0 && x < last.BufferScaleX) || (y > 0 && y < last.BufferScaleY);
            }
            RenderQualityChanges.Add(new RenderQualitySample { Frame = frame, QualityLevel = level,
                RenderScale = scale, BufferScaleX = x, BufferScaleY = y, Reduced = reduced });
        }
        public List<BenchmarkTickSample> TickSamples = new(8192);
        public TimingSummary Ticks = new();
        public double Fps, TicksPerSecond, SimulationSpeed, TargetAttainmentPercent, MsPerThousandMobileUnits;
        public string MobileCostStatus = "NoSamples";
        int pendingTicks;

        public void RecordTick(ClashTickSample sample, int frame)
        {
            CaptureStages(sample.Tick, frame, Stage.StrategicAI, Stage.Presentation);
            TickSamples.Add(new BenchmarkTickSample
            {
                Tick = sample.Tick, Frame = frame, DurationMs = sample.DurationMs, LiveMobileUnits = sample.LiveMobileUnits,
                Land = sample.DomainCounts.x, SeaSurface = sample.DomainCounts.y,
                Submerged = sample.DomainCounts.z, Air = sample.DomainCounts.w,
                CellCrossings = sample.CellCrossings, RampUnits = sample.RampUnits, NearGoalUnits = sample.NearGoalUnits,
                MovedUnits = sample.MovedUnits, LatticeLinks = sample.LatticeLinks,
                LiveStructures = sample.LiveStructures, WreckageCount = sample.WreckageCount,
                TickPeakInFlightProjectiles = sample.TickPeakInFlightProjectiles,
                InFlightProjectiles = sample.InFlightProjectiles, ShotsFired = sample.ShotsFired,
                AlphaDamage = sample.DamageDealtByTeam.x, BravoDamage = sample.DamageDealtByTeam.y
            });
            Resources?.Tick(sample);
            pendingTicks++;
            TickCount = TickSamples.Count;
        }

        public void RecordFrame(int frame, double durationMs, double hudSimEcsMs)
        {
            CaptureStages(0, frame, Stage.Presentation, Stage.Count);
            FrameSamples.Add(new BenchmarkFrameSample
            {
                Frame = frame, TickCount = pendingTicks, DurationMs = durationMs, HudSimEcsMs = hudSimEcsMs
            });
            Resources?.Frame(frame);
            pendingTicks = 0;
        }

        // Sort copies only after the measured interval. Raw samples retain their original order.
        public void SummarizeTiming(double? elapsedSeconds = null)
        {
            GpuTimingStatus = GpuFrame != null && GpuFrame.Count > 0 ? "Available" : "Unavailable";
            Frames = FrameTimingSummary.From(FrameSamples.ConvertAll(f => f.DurationMs), StandardCameraView ? CameraBudgetMs : 33.3);
            var hud = TimingSummary.From(FrameSamples.ConvertAll(f => f.HudSimEcsMs));
            AvgSimEcsMs = hud.MeanMs;
            P95SimEcsMs = hud.P95Ms;
            Ticks = TimingSummary.From(TickSamples.ConvertAll(t => t.DurationMs));
            long units = 0;
            foreach (var tick in TickSamples) units += tick.LiveMobileUnits;
            AvgLiveMobileUnits = TickCount > 0 ? units / (double)TickCount : 0;
            MobileCostStatus = TickCount == 0 ? "NoSamples" : units == 0 ? "ZeroLoad" : "Available";
            MsPerThousandMobileUnits = units > 0 ? Ticks.MeanMs * 1000 / AvgLiveMobileUnits : 0;
            WallElapsedSeconds = elapsedSeconds ?? Frames.MeanMs * Frames.Count / 1000;
            SimElapsedSeconds = TickCount / (double)MatchState.TickRate;
            ClockDriftSeconds = SimElapsedSeconds - WallElapsedSeconds * TargetSpeed;
            Fps = WallElapsedSeconds > 0 ? Frames.Count / WallElapsedSeconds : 0;
            TicksPerSecond = WallElapsedSeconds > 0 ? TickCount / WallElapsedSeconds : 0;
            SimulationSpeed = TicksPerSecond / MatchState.TickRate;
            TargetAttainmentPercent = TargetSpeed > 0 ? 100 * SimulationSpeed / TargetSpeed : 0;
        }
    }
}

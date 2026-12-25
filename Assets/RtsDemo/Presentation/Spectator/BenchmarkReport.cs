using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RtsDemo.Presentation
{
    [Serializable] public class TimingSummary
    {
        public int Count;
        public double MeanMs, P50Ms, P95Ms, P99Ms, MaxMs;

        protected void Calculate(List<double> samples)
        {
            Count = samples.Count;
            if (Count == 0) return;
            foreach (double ms in samples) MeanMs += ms;
            MeanMs /= Count;
            var sorted = samples.ToArray();
            Array.Sort(sorted);
            double Rank(double p) => sorted[(int)Math.Ceiling(p * Count) - 1];
            P50Ms = Rank(.5);
            P95Ms = Rank(.95);
            P99Ms = Rank(.99);
            MaxMs = sorted[Count - 1];
        }

        public static TimingSummary From(List<double> samples)
        {
            var result = new TimingSummary();
            result.Calculate(samples);
            return result;
        }
    }

    [Serializable] public class FrameTimingSummary : TimingSummary
    {
        public double PercentWithinBudget;
        public int LongFrameCount;
        public double LongFrameMs, LongFrameTimePercent = -1;

        public new static FrameTimingSummary From(List<double> samples) => From(samples, 33.3);

        public static FrameTimingSummary From(List<double> samples, double budgetMs)
        {
            var result = new FrameTimingSummary();
            result.Calculate(samples);
            int within = 0;
            foreach (double ms in samples)
            {
                if (ms <= budgetMs) within++;
                if (ms <= 100) continue;
                result.LongFrameCount++;
                result.LongFrameMs += ms;
            }
            if (result.MeanMs > 0)
                result.LongFrameTimePercent = 100 * result.LongFrameMs / (result.MeanMs * result.Count);
            if (result.Count > 0) result.PercentWithinBudget = 100d * within / result.Count;
            return result;
        }
    }

    [Serializable] public class LayoutAuditResult { public bool Passed; public List<string> Errors = new(); }
    [Serializable] public class FramingAuditResult { public bool Passed; public float IconHeightPixels, PixelsPerWorldUnit, MinimumViewportMargin; }
    public enum BenchmarkStatus
    {
        Passed = 0, MissedTarget = 1, InvalidArguments = 2, LoadNotReached = 3,
        InsufficientWindow = 4, Timeout = 5, OutputFailed = 6, RuntimeError = 7, InvalidLoad = 8, Observed = 9, Unavailable = 10
    }

    [Serializable] public partial class BenchmarkReportData
    {
        public int SchemaVersion = 2, ExitCode, TickCount;
        public string PerformanceStatus, Status = "Pending", RunId = Guid.NewGuid().ToString("N"), Revision;
        public string BuildGuid, BuildVersion, UnityVersion, OperatingSystem, GraphicsDeviceVersion;
        public string Scenario = "Normal4v4", Map = "TwinStraits", Mode = "Timing", Level;
        public string SelectedDaylight, DaylightOverride;
        public bool DiagnosticsEnabled, PanelEnabled, Valid;
        public string FinalPanelText;
        public double RequestedSeconds, WarmupSeconds = 10, WarmupElapsedSeconds, TimeoutSeconds, TargetSpeed = 1;
        public uint LoadReachedTick;
        public string WindowMode = "WallClock";
        public int RequestedTicks;
        public string VictoryScreenshot;
        public List<string> UnavailableMetrics = new();
        public List<MemoryCheckpoint> MemoryCheckpoints = new();

        internal void FinishMemoryCheck()
        {
            UnavailableMetrics.Add("Dedicated GPU residency unavailable. Driver allocation is an estimate only.");
            if (FailureReasons.Count != 0) return;
            if (MemoryCheckpoints.Count != 5)
                Fail(BenchmarkStatus.LoadNotReached, "Missing close-view combat sample");
            else SetStatus(BenchmarkStatus.Observed);
        }

        public int Write(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
                File.WriteAllText(path, JsonUtility.ToJson(this, true));
            }
            catch (Exception e) { Fail(BenchmarkStatus.OutputFailed, e.ToString()); }
            return ExitCode;
        }

        bool ContinuousTicks()
        {
            if (TickSamples.Count != TickCount) return false;
            uint expected = WindowStartTick;
            foreach (var sample in TickSamples)
                if (sample.Tick != ++expected) return false;
            return true;
        }

        public void EvaluateWindow()
        {
            bool equal = WindowMode == "EqualWork";
            bool fixedOpening = Scenario is "Normal4v4" or "Scale4v4";
            bool incomplete = equal ? TickCount != RequestedTicks || !ContinuousTicks() : WallElapsedSeconds < RequestedSeconds;
            if (incomplete || WallElapsedSeconds <= 0 || Frames == null || Frames.Count == 0 ||
                TickCount <= 0 || WindowEndTick - WindowStartTick != TickCount)
                Fail(BenchmarkStatus.InsufficientWindow, "Incomplete frame or Tick window");
            else if (LoadSource == "AtlasOpening")
            {
                if (!ContinuousTicks()) Fail(BenchmarkStatus.InsufficientWindow, "Skipped simulation ticks");
                else if (FailureReasons.Count == 0) SetStatus(BenchmarkStatus.Observed);
                PerformanceStatus = Status;
            }
            else if (MinLiveMobileUnits < TargetUnits)
                Fail(BenchmarkStatus.InvalidLoad, $"Minimum mobile population {MinLiveMobileUnits} below {TargetUnits}");
            else if ((fixedOpening || Scenario is "Growth" or "Combat") &&
                (!TwoSidedCombatSustained || (fixedOpening && PeakInFlightProjectiles <= 0)))
                Fail(BenchmarkStatus.InvalidLoad, "Lost two-sided combat continuity");
            else
            {
                bool observed = false;
                if (!equal && fixedOpening)
                {
                    if (StandardCameraView)
                    {
                        if (!(Frames.P95Ms <= CameraBudgetMs))
                            Fail(BenchmarkStatus.MissedTarget, "Frame P95 above 16.67 ms");
                    }
                    else if (Frames.PercentWithinBudget < 95 || Frames.P95Ms > 33.3)
                        Fail(BenchmarkStatus.MissedTarget, "Frame budget");
                    if (Math.Abs(ClockDriftSeconds) > 1.5)
                        Fail(BenchmarkStatus.MissedTarget, "Clock drift");
                }
                else
                {
                    if (TargetSpeed <= 1)
                    {
                        double limit = TargetUnits switch
                        {
                            3600 => 8.33, 6000 => 16.67, 10000 => 33.33, _ => double.PositiveInfinity
                        };
                        observed = double.IsPositiveInfinity(limit);
                        if (Frames.P95Ms > limit)
                            Fail(BenchmarkStatus.MissedTarget, $"Frame P95 above {limit} ms");
                        if (TargetUnits == 3600 && Frames.P99Ms > 16.67)
                            Fail(BenchmarkStatus.MissedTarget, "Frame P99 above 16.67 ms");
                    }
                    else if ((TargetUnits, TargetSpeed) is (3600, 4) or (6000, 2))
                    {
                        if (Frames.P95Ms > 33.33)
                            Fail(BenchmarkStatus.MissedTarget, "Frame P95 above 33.33 ms");
                        if (TargetAttainmentPercent < 97.5)
                            Fail(BenchmarkStatus.MissedTarget, "Speed attainment below 97.5%");
                    }
                    else observed = true;
                }
                if (FailureReasons.Count == 0) SetStatus(observed ? BenchmarkStatus.Observed : BenchmarkStatus.Passed);
                PerformanceStatus = Status;
                if (DiagnosticsEnabled && Valid)
                {
                    if (Resources?.ZeroAllocationStatus == "MissedTarget")
                        Fail(BenchmarkStatus.MissedTarget, "Nonzero Tick allocations");
                    else if (Resources?.ZeroAllocationStatus != "Passed")
                    {
                        UnavailableMetrics.Add("Tick allocation unavailable: no usable byte or event counter");
                        if (FailureReasons.Count == 0) SetStatus(BenchmarkStatus.Unavailable);
                    }
                }
            }
        }

        public void Fail(BenchmarkStatus status, string reason)
        {
            FailureReasons.Add(reason);
            if (FailureReasons.Count == 1 || Valid || status == BenchmarkStatus.OutputFailed)
                SetStatus(status);
        }

        void SetStatus(BenchmarkStatus status)
        {
            Status = status.ToString();
            ExitCode = status is BenchmarkStatus.Observed or BenchmarkStatus.Unavailable ? 0 : (int)status;
            Passed = status == BenchmarkStatus.Passed;
            Valid = Passed || status is BenchmarkStatus.MissedTarget or BenchmarkStatus.Observed or BenchmarkStatus.Unavailable;
        }

        public uint Seed, WindowStartTick, WindowEndTick;
        public string GraphicsDeviceName, ProcessorType, CloseupScreenshot, FullmapScreenshot;
        public int SystemMemorySize, TargetWidth, TargetHeight, ActualWidth, ActualHeight, VSync, TargetFrameRate, TargetUnits;
        public double AspectRatio, WallElapsedSeconds, SimElapsedSeconds, ClockDriftSeconds, AvgSimEcsMs, P95SimEcsMs;
        public FrameTimingSummary Frames;
        public int MinLiveMobileUnits, MaxLiveMobileUnits, MaxStructures, MaxWreckage, PeakInFlightProjectiles, LiveSeatsAtEntry, MobileFactionMaskAtEntry;
        public double AvgLiveMobileUnits;
        public bool TwoSidedCombatSustained, Passed;
        public LayoutAuditResult CloseupLayout, FullmapLayout, VictoryBannerAudit;
        public FramingAuditResult CloseupFraming, FullmapFraming;
        public List<string> FailureReasons = new();
    }
}

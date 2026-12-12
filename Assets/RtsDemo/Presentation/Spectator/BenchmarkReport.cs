using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace RtsDemo.Presentation
{
    [Serializable] public class FrameTimingSummary
    {
        public int Count;
        public double P50Ms, P95Ms, P99Ms, MaxMs, PercentWithinBudget;
        public static FrameTimingSummary From(List<double> samples)
        {
            var s = samples.ToArray();
            Array.Sort(s);
            if (s.Length == 0) return new FrameTimingSummary();
            double Rank(double p) => s[(int)Math.Ceiling(p * s.Length) - 1];
            return new FrameTimingSummary { Count = s.Length, P50Ms = Rank(.5), P95Ms = Rank(.95),
                P99Ms = Rank(.99), MaxMs = Rank(1), PercentWithinBudget = 100d * Array.FindAll(s, x => x <= 33.3).Length / s.Length };
        }
    }

    [Serializable] public class LayoutAuditResult { public bool Passed; public List<string> Errors = new(); }
    [Serializable] public class FramingAuditResult { public bool Passed; public float IconHeightPixels, PixelsPerWorldUnit, MinimumViewportMargin; }
    public enum BenchmarkStatus
    {
        Passed = 0, MissedTarget = 1, InvalidArguments = 2, LoadNotReached = 3,
        InsufficientWindow = 4, Timeout = 5, OutputFailed = 6, RuntimeError = 7, InvalidLoad = 8
    }

    [Serializable] public partial class BenchmarkReportData
    {
        public int SchemaVersion = 1, ExitCode, TickCount;
        public string Status = "Pending", RunId = Guid.NewGuid().ToString("N"), Revision;
        public string BuildGuid, BuildVersion, UnityVersion, OperatingSystem, GraphicsDeviceVersion;
        public string Scenario = "Normal4v4", Map = "TwinStraits", Mode = "Timing", Level;
        public bool DiagnosticsEnabled, Valid;
        public double RequestedSeconds, WarmupSeconds = 10, WarmupElapsedSeconds, TimeoutSeconds, TargetSpeed = 1;
        public uint LoadReachedTick;
        public string VictoryScreenshot;
        public List<string> UnavailableMetrics = new();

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

        public void EvaluateWindow()
        {
            if (WallElapsedSeconds < RequestedSeconds || Frames == null || Frames.Count == 0 ||
                TickCount <= 0 || WindowEndTick - WindowStartTick != TickCount)
                Fail(BenchmarkStatus.InsufficientWindow, "Incomplete frame or Tick window");
            else if (MinLiveMobileUnits < TargetUnits || !TwoSidedCombatSustained || PeakInFlightProjectiles <= 0)
                Fail(BenchmarkStatus.InvalidLoad, "Mobile population or combat continuity");
            else
            {
                if (Frames.PercentWithinBudget < 95 || Frames.P95Ms > 33.3)
                    Fail(BenchmarkStatus.MissedTarget, "Frame budget");
                if (Math.Abs(ClockDriftSeconds) > 1.5)
                    Fail(BenchmarkStatus.MissedTarget, "Clock drift");
                if (FailureReasons.Count == 0) SetStatus(BenchmarkStatus.Passed);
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
            ExitCode = (int)status;
            Passed = status == BenchmarkStatus.Passed;
            Valid = Passed || status == BenchmarkStatus.MissedTarget;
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

using System;
using System.Collections.Generic;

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
    [Serializable] public class BenchmarkReportData
    {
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

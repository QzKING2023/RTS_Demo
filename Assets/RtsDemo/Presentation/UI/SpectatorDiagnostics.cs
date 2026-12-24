using System;
using System.Text;
using RtsDemo.Simulation;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Presentation.UI
{
    // Interactive capture owns the recorder. A benchmark instead supplies its existing report.
    internal sealed class SpectatorDiagnostics : IDisposable
    {
        readonly World world;
        readonly Entity match;
        readonly ClashTickRecorderSystem recorder;
        readonly BenchmarkReportData report = new() { DiagnosticsEnabled = true };
        double previous, start;

        public SpectatorDiagnostics(SpectatorBootstrap bootstrap)
        {
            world = bootstrap.ActiveWorld;
            match = bootstrap.ActiveMatch;
            var group = world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            recorder = world.GetOrCreateSystemManaged<ClashTickRecorderSystem>();
            recorder.Bind(match, tick => report.RecordTick(tick, Time.frameCount));
            group.AddSystemToUpdateList(recorder);
            group.SortSystems();
            world.EntityManager.AddComponentData(match, new FlowFieldMetrics());
            report.BeginResourceWindow();
            report.StartStageCapture();
            start = previous = Time.realtimeSinceStartupAsDouble;
        }

        public void Dispose()
        {
            report.StopStageCapture();
            if (!world.IsCreated) return;
            recorder.Unbind();
            world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>().RemoveSystemFromUpdateList(recorder);
            if (world.EntityManager.Exists(match)) world.EntityManager.RemoveComponent<FlowFieldMetrics>(match);
        }

        public string Refresh(SpectatorPlaybackState playback)
        {
            double now = Time.realtimeSinceStartupAsDouble;
            report.RecordFrame(Time.frameCount, (now - previous) * 1000, 0);
            previous = now;
            if (now - start < 1) return null;
            report.TargetSpeed = playback.Speed;
            var text = Format(report, now - start, playback.IsPaused ? "F3   PAUSED" : "F3   LIVE");
            start = now;
            report.FrameSamples.Clear();
            report.TickSamples.Clear();
            report.Resources.FrameSamples.Clear();
            report.Resources.TickBytes.Clear();
            report.Resources.TickAllocationEvents.Clear();
            foreach (var stage in report.Stages) stage.Samples.Clear();
            return text;
        }

        static string Bytes(long bytes) => bytes < 0 ? "N/A" : $"{bytes} B";
        static string MiB(long bytes) => bytes < 0 ? "N/A" : $"{bytes / 1048576.0:F1} MiB";

        internal static string Format(BenchmarkReportData data, double seconds, string mode)
        {
            var r = data.Resources;
            var frame = data.FrameSamples[^1];
            var memory = r.FrameSamples[^1];
            var text = new StringBuilder(800);
            double speed = data.TickSamples.Count / (seconds * MatchState.TickRate);
            text.AppendLine($"{mode}   |   {speed:F2}x / {data.TargetSpeed:G}x   ({seconds:F1} s)");
            text.AppendLine($"Frame #{frame.Frame}    {frame.DurationMs:F3} ms    {frame.TickCount} ticks");
            if (data.TickSamples.Count > 0)
            {
                var t = data.TickSamples[^1];
                text.AppendLine($"Tick  #{t.Tick}    {t.DurationMs:F3} ms    GC {Bytes(r.TickBytes[^1])}");
                text.AppendLine($"Mobile {t.LiveMobileUnits}   Buildings {t.LiveStructures}");
                text.AppendLine($"Wrecks {t.WreckageCount}   In flight {t.InFlightProjectiles}");
                var flow = r.Flow;
                string hit = flow.HitRate < 0 ? "N/A" : $"{100*flow.HitRate:F1}%";
                text.AppendLine($"Flow {flow.Fields}   {MiB(flow.UsedBytes)}   Hit {hit}   Builds {flow.Rebuilds}");
            }
            else text.AppendLine("Tick / load / flow   N/A (no steps)");
            text.AppendLine($"Frame GC {Bytes(memory.MainThreadBytes)}   Heap {MiB(memory.Memory.ManagedHeapBytes)}");
            text.AppendLine($"Unity {MiB(memory.Memory.UnityAllocatedBytes)}   Peak {MiB(r.Peak.UnityAllocatedBytes)}");
            text.AppendLine("LATEST ms    |    Inclusive, overlapping");
            foreach (var stage in data.Stages)
            {
                // Keep the compact panel at one Apply row. The full breakdown stays in the report.
                if (stage.Name == nameof(Stage.ApplyFrame) ||
                    stage.Name.StartsWith("ApplySeat", StringComparison.Ordinal)) continue;
                if (stage.Samples.Count > 0)
                    text.AppendLine($"{stage.Unit,-5} {stage.Name,-21} {stage.Samples[^1].Ms,7:F3}");
            }
            text.Append("Complete = help + wait   |   GPU / wait-only N/A");
            return text.ToString();
        }
    }
}

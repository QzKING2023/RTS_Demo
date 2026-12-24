using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;

namespace RtsDemo.Presentation
{
    [System.Serializable]
    public sealed class TankCounterEvidence
    {
        public string Reason;
        public string OpenException;
        // 无法读取总数或未检查窗口时保留 -1，区别于实测为零。
        public int TotalSamples = -1;
        public int NonPositiveSamples = -1;
        public int BeforeStop = -1, WindowStart = -1;
        public long FirstValue, LastValue, WindowFirst, WindowLast;
        public string Marker, Unit;
        public List<string> BatchDescriptors;

        public bool CheckWindow(int frames, int committed, int total)
        {
            BeforeStop = committed;
            TotalSamples = total;
            // 只允许启动时多一个样本。Stop 可能另行写入下一帧，不能用它补齐正式帧。
            if (frames <= 0 || committed < frames || committed > frames + 1 ||
                total < committed || total > committed + 1)
            {
                Reason = "SampleCountMismatch";
                return false;
            }
            WindowStart = committed - frames;
            NonPositiveSamples = 0;
            return true;
        }

        public void ReadWindow(int frames, int committed, int total, System.Func<int, long> read,
            System.Action<long> append)
        {
            if (total > 0)
            {
                FirstValue = read(0);
                LastValue = read(total - 1);
            }
            if (!CheckWindow(frames, committed, total)) return;
            WindowFirst = read(WindowStart);
            WindowLast = read(committed - 1);
            for (int i = WindowStart; i < committed; i++)
            {
                long value = read(i);
                if (Accept(value)) append(value);
            }
        }

        public bool Accept(long value)
        {
            if (value > 0) return true;
            NonPositiveSamples++;
            Reason = "NonPositiveSamples";
            return false;
        }
    }

    public partial class BenchmarkReportData
    {
        // 只记录 URP 在调用线程上包围 context.Submit 的区间。整帧和渲染线程均不能替代它。
        const string SubmitMarker = "Inl_ScriptableRenderContext.Submit";
        const string BatchCounter = "Batches Count";
        const float MidSize = 22.5f;
        public int TankFrames, MinMidTanks, MidTankUnitId;
        public float TankViewSize, MinTankPixels, MaxTankPixels;
        public List<double> MainThreadSubmitMs;
        public List<long> BatchesPerFrame;
        public TankCounterEvidence MainThreadSubmitMsEvidence, BatchesPerFrameEvidence;
        ProfilerRecorder submit, batches;
        ProfilerRecorderHandle batchHandle;
        Camera tankCamera;
        Matrix4x4 tankViewProjection;

        internal void ConfigureTankView(StrategicZoomController zoom, EntityManager manager)
        {
            var center = ScenarioDeployment.TankCenter;
            zoom.SetView(SpectatorView.Tactical, new Vector2(center.x, center.y));
            tankCamera = zoom.GetComponent<Camera>();
            // 正交机位使前后排的模型占用相同像素，仍由观战投影按实测大小选择细节。
            tankCamera.orthographic = true;
            tankCamera.orthographicSize = MidSize;
            tankCamera.ResetProjectionMatrix();
            tankViewProjection = tankCamera.projectionMatrix * tankCamera.worldToCameraMatrix;
            TankViewSize = tankCamera.orthographicSize;
            using var query = manager.CreateEntityQuery(typeof(StrategicZoomSingleton));
            var state = query.GetSingleton<StrategicZoomSingleton>();
            state.IconWorldScale *= MidSize / state.OrthographicSize;
            state.OrthographicSize = MidSize;
            state.ProjectionSlope = 0;
            manager.SetComponentData(query.GetSingletonEntity(), state);
            MinMidTanks = ScenarioDeployment.TankCount;
            MinTankPixels = float.MaxValue;
        }

        internal bool CheckTankFrame(StrategicZoomController zoom, EntityManager manager)
        {
            if (!tankCamera.isActiveAndEnabled || Camera.main != tankCamera || !tankCamera.orthographic ||
                tankCamera.pixelWidth != TargetWidth || tankCamera.pixelHeight != TargetHeight ||
                zoom.ZoomPercent != StrategicZoomMath.BlendStartZoom ||
                tankCamera.projectionMatrix * tankCamera.worldToCameraMatrix != tankViewProjection)
            {
                Fail(BenchmarkStatus.InvalidLoad, "Tank camera changed");
                return false;
            }
            int count = 0;
            foreach (var pair in zoom.Projections)
            {
                var p = pair.Value;
                var id = manager.GetComponentData<UnitIdentity>(pair.Key);
                if (id.IsStructure) continue;
                if (id.UnitId != ScenarioDeployment.TankId || id.Faction != Faction.Atlas ||
                    p.Detail != UnitDetail.Lod1 || !(p.ModelPixels >= 90 && p.ModelPixels < 210) ||
                    p.HitBounds.xMin < 0 || p.HitBounds.yMin < 0 ||
                    p.HitBounds.xMax > TargetWidth || p.HitBounds.yMax > TargetHeight) continue;
                MidTankUnitId = id.UnitId;
                MinTankPixels = Mathf.Min(MinTankPixels, p.ModelPixels);
                MaxTankPixels = Mathf.Max(MaxTankPixels, p.ModelPixels);
                count++;
            }
            MinMidTanks = Mathf.Min(MinMidTanks, count);
            TankFrames++;
            if (count == ScenarioDeployment.TankCount) return true;
            Fail(BenchmarkStatus.InvalidLoad, $"Only {count} fully framed mid-detail tanks");
            return false;
        }

        public static bool IsTotalBatchCounter(string name, ProfilerMarkerDataUnit unit, MarkerFlags flags) =>
            (name == BatchCounter || name == "Total Batches Count") &&
            unit == ProfilerMarkerDataUnit.Count && (flags & MarkerFlags.Counter) != 0;

        internal void FindTankBatchCounter()
        {
            var evidence = BatchesPerFrameEvidence = new TankCounterEvidence { BatchDescriptors = new List<string>() };
            try
            {
                var handles = new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(handles);
                foreach (var handle in handles)
                {
                    if (!handle.Valid) continue;
                    var d = ProfilerRecorderHandle.GetDescription(handle);
                    string name = d.Name;
                    if (name.IndexOf("Batch", System.StringComparison.OrdinalIgnoreCase) < 0 ||
                        ((d.Flags & MarkerFlags.Counter) == 0 && !name.EndsWith("Batches Count", System.StringComparison.Ordinal))) continue;
                    evidence.BatchDescriptors.Add($"{d.Category.Name}/{name} ({d.UnitType}, {d.Flags})");
                    if (!d.Category.Equals(ProfilerCategory.Render) || !IsTotalBatchCounter(name, d.UnitType, d.Flags))
                        continue;
                    // 若同时提供两个名称，优先明确标明总数的描述符，绝不根据样本值切换。
                    if (batchHandle.Valid && name == BatchCounter) continue;
                    batchHandle = handle;
                    evidence.Marker = name;
                    evidence.Unit = d.UnitType.ToString();
                }
                if (!batchHandle.Valid) evidence.Reason = "NoTotalBatchCounter";
            }
            catch (System.Exception ex) when (ex is System.ArgumentException || ex is System.InvalidOperationException)
            {
                evidence.Reason = "DiscoveryFailed";
                evidence.OpenException = ex.GetType().Name;
            }
        }

        internal void StartTankCounters()
        {
            MainThreadSubmitMsEvidence = new TankCounterEvidence { Marker = SubmitMarker };
            try
            {
                submit = ProfilerRecorder.StartNew(ProfilerCategory.Render, SubmitMarker, 32768,
                    ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
            }
            catch (System.Exception ex) when (ex is System.ArgumentException || ex is System.InvalidOperationException)
            {
                MainThreadSubmitMsEvidence.Reason = "OpenFailed";
                MainThreadSubmitMsEvidence.OpenException = ex.GetType().Name;
            }
            if (BatchesPerFrameEvidence.Reason != null) return;
            try
            {
                batches = new ProfilerRecorder(batchHandle, 32768,
                    ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.StartImmediately);
            }
            catch (System.Exception ex) when (ex is System.ArgumentException || ex is System.InvalidOperationException)
            {
                BatchesPerFrameEvidence.Reason = "OpenFailed";
                BatchesPerFrameEvidence.OpenException = ex.GetType().Name;
            }
        }

        internal void FinishTankCounters()
        {
            MainThreadSubmitMs = new List<double>();
            BatchesPerFrame = new List<long>();
            void Complete(ProfilerRecorder counter, TankCounterEvidence evidence, ProfilerMarkerDataUnit unit,
                System.Action<long> append)
            {
                if (!counter.Valid)
                {
                    evidence.Reason ??= "InvalidRecorder";
                    return;
                }
                int committed = counter.Count;
                counter.Stop();
                evidence.Unit = counter.UnitType.ToString();
                evidence.ReadWindow(TankFrames, committed, counter.Count, i => counter.GetSample(i).Value, append);
                if (counter.UnitType != unit) evidence.Reason = "UnexpectedUnit";
            }
            Complete(submit, MainThreadSubmitMsEvidence, ProfilerMarkerDataUnit.TimeNanoseconds,
                ns => MainThreadSubmitMs.Add(ns * 1e-6));
            Complete(batches, BatchesPerFrameEvidence, ProfilerMarkerDataUnit.Count, BatchesPerFrame.Add);
            if (MainThreadSubmitMs.Count != TankFrames || MainThreadSubmitMsEvidence.Reason != null)
            {
                MainThreadSubmitMs.Clear();
                UnavailableMetrics.Add(SubmitMarker);
            }
            if (BatchesPerFrame.Count != TankFrames || BatchesPerFrameEvidence.Reason != null)
            {
                BatchesPerFrame.Clear();
                UnavailableMetrics.Add(BatchCounter);
            }
            if (FailureReasons.Count == 0 && (MainThreadSubmitMs.Count == 0 || BatchesPerFrame.Count == 0))
            {
                SetStatus(BenchmarkStatus.Unavailable);
                PerformanceStatus = Status;
            }
        }

        internal void DisposeTankCounters()
        {
            if (submit.Valid) submit.Dispose();
            if (batches.Valid) batches.Dispose();
        }
    }
}

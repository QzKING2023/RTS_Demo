using System;
using UnityEngine;

namespace RtsDemo.Presentation
{
    public enum CanalQuality { Performance, Balanced, High, Showcase }

    // 每个观战实例独立持有。只记录获准进入分配器的数量，不保存目标、坐标或弹号。
    public sealed class CanalBudget
    {
        public struct FrameRecord
        {
            public uint Tick;
            public int Frame;
            public CanalQuality Requested, Before, Effective;
            public float FrameMs;
            public int BodiesSkipped, FlashesSkipped, EffectsSkipped, ImpactsSkipped, AreaRejected;
            public int ShortenedTrails, ReducedPatches, ShortenedDeaths, PlumesSkipped;
        }

        public CanalQuality Requested { get; private set; } = CanalQuality.Balanced;
        public CanalQuality Effective { get; private set; } = CanalQuality.Balanced;
        public int Bodies => Effective switch
        {
            CanalQuality.Performance => 128,
            CanalQuality.Balanced => ProjectileVisualSystem.BodyLimit,
            CanalQuality.High => 320,
            _ => MaxBodies
        };
        internal const int MaxBodies = 384;
        public int Flashes => Bodies / 8;
        public int Effects => Bodies * 2;
        public int Impacts => Bodies / 2;
        public FrameRecord LastFrame { get; private set; }
        public event Action<FrameRecord> Recorded;
        internal FrameRecord Current;
        int pressure, lastFrame = -1;
        FrameRecord totals;
        int firstFrame = -1;

        // 逐帧明细可订阅。默认按实际档位汇总到日志，换队前结清，不在热路径逐事件写日志。
        internal void Flush()
        {
            if (firstFrame >= 0)
            {
                Debug.Log($"交火运河观战第 {firstFrame} 至 {LastFrame.Frame} 帧，选择 {LastFrame.Requested}，实际 {LastFrame.Effective}，" +
                    $"省略弹体 {totals.BodiesSkipped}、炮口焰 {totals.FlashesSkipped}、事件 {totals.EffectsSkipped}、命中 {totals.ImpactsSkipped}、烟羽 {totals.PlumesSkipped}，" +
                    $"面积受限 {totals.AreaRejected}，缩短尾迹 {totals.ShortenedTrails}、阵亡效果 {totals.ShortenedDeaths}，缩小地面亮斑 {totals.ReducedPatches}");
            }
            firstFrame = -1;
            totals = LastFrame = default;
        }

        public void Select(CanalQuality quality)
        {
            if ((uint)quality > (uint)CanalQuality.Showcase) throw new ArgumentOutOfRangeException(nameof(quality));
            Flush();
            Requested = Effective = quality;
            pressure = 0;
            Debug.Log($"交火运河观战手动选择 {quality}，第 {Time.frameCount} 帧");
        }

        // 慢帧积累，快帧消退，中间带维持。每降一级重新积累，只有手动选择或新开局才升档。
        internal void Begin(uint tick, int frame, float ms)
        {
            Current = new FrameRecord { Tick = tick, Frame = frame, FrameMs = ms,
                Requested = Requested, Before = Effective };
            if (frame != lastFrame && Effective != CanalQuality.Performance)
            {
                if (ms > 22) pressure++;
                else if (ms < 17) pressure = Math.Max(0, pressure - 2);
                if (pressure >= 12)
                {
                    Flush();
                    Effective--;
                    pressure = 0;
                    Debug.Log($"交火运河观战第 {frame} 帧，第 {tick} 刻，慢帧累计达到 12，{ms:F1} ms，选择 {Requested}，{Current.Before} 降至 {Effective}");
                }
            }
            lastFrame = frame;
            Current.Effective = Effective;
        }

        internal void End()
        {
            if (firstFrame < 0) firstFrame = Current.Frame;
            totals.BodiesSkipped += Current.BodiesSkipped;
            totals.FlashesSkipped += Current.FlashesSkipped;
            totals.EffectsSkipped += Current.EffectsSkipped;
            totals.ImpactsSkipped += Current.ImpactsSkipped;
            totals.AreaRejected += Current.AreaRejected;
            totals.ShortenedTrails += Current.ShortenedTrails;
            totals.ReducedPatches += Current.ReducedPatches;
            totals.ShortenedDeaths += Current.ShortenedDeaths;
            totals.PlumesSkipped += Current.PlumesSkipped;
            LastFrame = Current;
            Recorded?.Invoke(LastFrame);
        }

        // 在两次鉴权之后调用。相同重要性内兼顾距离、投影尺寸和构图中心，兼容正交与混合投影。
        internal readonly struct View
        {
            readonly Matrix4x4 clip;
            readonly Vector3 eye;
            readonly float pixels;

            internal View(Camera camera)
            {
                var projection = camera.projectionMatrix;
                clip = projection * camera.worldToCameraMatrix;
                eye = camera.transform.position;
                pixels = .5f * camera.pixelHeight * Mathf.Abs(projection.m11);
            }

            internal float Score(in CombatEvent item)
            {
                Vector3 p = item.Point;
                var q = clip * new Vector4(p.x, p.y, p.z, 1);
                float w = Mathf.Max(.001f, q.w);
                float focus = 1 - Mathf.Clamp01((q.x * q.x + q.y * q.y) / (w * w));
                float size = item.SmallRound ? .15f : item.Kind == CombatEventKind.Death ? 2 : 1;
                float radius = size * pixels / w;
                return 2 * focus + radius / (radius + 10) + 40 / (40 + Vector3.Distance(eye, p));
            }
        }
    }
}

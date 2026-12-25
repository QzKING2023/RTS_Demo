using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Presentation
{
    public partial class ProjectileVisualSystem
    {
        const float PatchRadius = 1.25f;
        const int TrailSegments = 4;

        // 每次显示只留下本帧获准的弹体。每发最多保存当前段和前三刻的原始段。
        sealed class TrailHistory
        {
            public readonly Dictionary<uint, (int Start, int Count)> Ranges = new(CanalBudget.MaxBodies);
            public readonly CombatEvent[] Segments = new CombatEvent[CanalBudget.MaxBodies * TrailSegments];
            public void Clear() => Ranges.Clear();
        }
        Batch trails, patches;
        internal int TrailCount => trails?.Count ?? 0;
        internal int PatchCount => patches?.Count ?? 0;
        internal Matrix4x4 TrailMatrix(int index) => trails.Matrices[index];
        internal Matrix4x4 PatchMatrix(int index) => patches.Matrices[index];

        void ResetInstances()
        {
            foreach (var batch in batches) batch.Count = 0;
            if (trails != null) trails.Count = patches.Count = 0;
        }

        // 共用顶点色透明材质。贴片由中心向外淡出，曳光从弹头收尖至局部 -Z。
        static Mesh BuildFade(bool ground)
        {
            int sides = ground ? 20 : 6;
            var vertices = new Vector3[sides + 1];
            var colors = new Color32[sides + 1];
            var indices = new int[sides * 3];
            var tint = Palette.GetColor(PaletteToken.KineticTracer);
            vertices[0] = ground ? Vector3.zero : Vector3.back;
            colors[0] = Palette.WithAlpha(tint, ground ? (byte)118 : (byte)0);
            for (int i = 0; i < sides; i++)
            {
                float angle = i * (2 * math.PI / sides);
                float x = math.cos(angle), y = math.sin(angle);
                vertices[i + 1] = ground ? new Vector3(x, 0, y) : new Vector3(x, y, 0);
                colors[i + 1] = Palette.WithAlpha(tint, ground ? (byte)0 : (byte)170);
                indices[3 * i] = 0;
                indices[3 * i + 1] = (i + 1) % sides + 1;
                indices[3 * i + 2] = i + 1;
            }
            return new Mesh { name = ground ? "Muzzle ground glow" : "Short tracer",
                vertices = vertices, colors32 = colors, triangles = indices };
        }

        // 整个包围方形内必须同高。视野还要求同一观察者覆盖整圆，沿途没有遮挡。
        // 发生时与显示时都按最大半径验证，不能因缩放或密度变化扩大已获准范围。
        bool TryGroundPatch(ref MapBlueprintBlob map, float3 muzzle, int team, out float3 center)
        {
            center = muzzle;
            var min = (int2)math.floor((muzzle.xz - PatchRadius - .0001f) / map.CellSize);
            var max = (int2)math.floor((muzzle.xz + PatchRadius) / map.CellSize);
            if (math.any(min < 0) || math.any(max >= map.Size)) return false;
            for (int z = min.y; z <= max.y; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                int index = z * map.Size.x + x;
                float height;
                if (map.HeightField.IsCreated)
                {
                    var cell = map.HeightField.Macros[index];
                    if (!cell.IsFlat) return false;
                    height = cell.MinY;
                }
                else
                {
                    var cell = map.Cells[index];
                    if (cell.Ramp != RampDirection.None) return false;
                    height = map.Elevations[cell.Tier];
                }
                if (x == min.x && z == min.y) center.y = height;
                if (height != center.y) return false;
            }
            if (center.y <= map.WaterY || muzzle.y < center.y || muzzle.y - center.y > 5) return false;
            center.y += .025f;
            return team < 0 || Visible(ref map, center, segmentEnd: center, radius: PatchRadius);
        }

        static Quaternion Facing(float3 axis) => quaternion.LookRotationSafe(axis,
            math.abs(axis.y) > .99f ? new float3(1, 0, 0) : new float3(0, 1, 0));

        void DrawTrail(in CombatEvent item, float3 head, float width, float limit, bool reduced)
        {
            if (math.all(item.Point == item.SegmentEnd)) return;
            Append(item.Point, head);
            if (item.Id == 0) return;

            var next = events.ThisDraw;
            var last = events.LastDraw;
            int start = next.Ranges.Count * TrailSegments;
            if (next.Ranges.ContainsKey(item.Id)) return;
            next.Segments[start] = item;
            int count = 1;
            if (last.Ranges.TryGetValue(item.Id, out var range))
            {
                // 同一刻重复绘制时替换当前段，不能把它当作历史再画一次。
                int first = last.Segments[range.Start].Tick == item.Tick ? 1 : 0;
                for (int i = first; i < range.Count && count < TrailSegments; i++)
                {
                    ref readonly var older = ref last.Segments[range.Start + i];
                    ref readonly var newer = ref next.Segments[start + count - 1];
                    // 相邻步的浮点时间计算可差几个末位。只画各自原段，不补间隙、不跨弯连线。
                    if (older.Tick + 1 != newer.Tick || older.Seat != newer.Seat ||
                        math.distancesq(older.SegmentEnd, newer.Point) > 1e-8f || !CanDisplay(older)) break;
                    next.Segments[start + count++] = older;
                    Append(older.Point, older.SegmentEnd);
                }
            }
            next.Ranges.Add(item.Id, (start, count));

            void Append(float3 from, float3 to)
            {
                float requested = math.distance(from, to);
                if (reduced && requested > limit)
                {
                    Budget.Current.ShortenedTrails++;
                    reduced = false;
                }
                float length = math.min(limit, requested);
                if (length <= .001f) return;
                trails.Matrices[trails.Count++] = Matrix4x4.TRS(to, Facing(math.normalize(to - from)),
                    new Vector3(width, width, length));
                limit -= length;
                width *= .8f;
            }
        }

        // 使用混合投影下事件所在深度的半屏世界高度，兼容近景透视和远景正交。
        void DrawVisibleRounds(ref MapBlueprintBlob map, int team, bool dense)
        {
            var frame = VisibleEvents;
            events.ThisDraw.Clear();
            float phase = math.saturate((float)((World.Time.ElapsedTime - events.CommittedAt) * MatchState.TickRate));
            var projection = camera.projectionMatrix;
            var halfHeight = (projection * camera.worldToCameraMatrix).GetRow(3) / projection.m11;
            for (int i = 0; i < frame.Count; i++)
            {
                var item = frame[i];
                if (item.Beam || !(item.IsLaunch || item.Kind == CombatEventKind.Flight)) continue;
                float3 delta = item.SegmentEnd - item.Point;
                float distance = math.length(delta);
                float3 axis = math.normalizesafe(delta);
                float3 head = math.lerp(item.Point, item.SegmentEnd, phase);
                if (factions[item.Seat] != Faction.Atlas)
                {
                    if (!item.IsLaunch)
                        Add((item.Model ? FirstModelSpore : FirstSpore) + item.Seat, head, Facing(axis), item.Model);
                    continue;
                }

                float size = Vector4.Dot(halfHeight, new Vector4(head.x, head.y, head.z, 1));
                bool near = size <= 6, far = size > 14;
                float scale = near ? 1 : far ? 2.6f : 1.55f;
                if (item.Tier != StrategicMissileTier.None) scale *= 1.6f;
                bool reduce = dense && item.SmallRound;
                if (item.IsLaunch)
                {
                    // 只有同刻获准的非零弹号飞行段才能给炮口焰定向。孤立炮口只闪一个亮点。
                    // 事件按优先级、刻、弹号和类型排序，发射与同刻飞行相邻。
                    if (item.Id != 0 && i + 1 < frame.Count)
                    {
                        var flight = frame[i + 1];
                        if (flight.Kind == CombatEventKind.Flight && flight.Id == item.Id && flight.Tick == item.Tick)
                            axis = math.normalizesafe(flight.SegmentEnd - flight.Point);
                    }
                    float radius = (item.Model ? .16f : .28f) * scale;
                    float length = math.any(axis != 0) ? radius * 1.8f : radius;
                    var flash = batches[Flash];
                    flash.Matrices[flash.Count++] = Matrix4x4.TRS(head, Facing(axis),
                        new Vector3(radius / .44f, radius / .44f, length / .52f));
                    if (near && item.GroundVisible && TryGroundPatch(ref map, head, team, out var center))
                    {
                        if (reduce) Budget.Current.ReducedPatches++;
                        float r = reduce ? PatchRadius * .55f : PatchRadius;
                        patches.Matrices[patches.Count++] = Matrix4x4.TRS(center, Quaternion.identity, new Vector3(r, 1, r));
                    }
                    continue;
                }

                float width = (item.Model ? .055f : .09f) * scale;
                float extent = distance > .001f ? width * (far ? 2 : 2.8f) : width;
                var body = batches[0];
                body.Matrices[body.Count++] = Matrix4x4.TRS(head, Facing(axis),
                    new Vector3(width / .13f, width / .13f, extent / .76f));
                DrawTrail(item, head, width, (near ? 1.7f : far ? 3.5f : 2.5f) * (reduce ? .4f : 1), reduce);
            }
            (events.LastDraw, events.ThisDraw) = (events.ThisDraw, events.LastDraw);
        }
    }
}

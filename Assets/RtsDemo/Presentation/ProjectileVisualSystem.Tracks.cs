using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Presentation
{
    public partial class ProjectileVisualSystem
    {
        internal enum TrackKind : byte { Tread, Tire, Foot, Wake }
        internal const int TracksPerRegion = 64;
        TrackPool tracks;
        internal int TrackCount => tracks?.Count ?? 0;
        internal int DrawnTracks(TrackKind kind) => tracks.Drawn[(int)kind];
        internal int TrackStrength => tracks.Strongest;

        // 只留连续两次获准的采样。没有绘制帧的固定步也会丢弃失视、装载或潜入水下的来源。
        void ObserveTracks()
        {
            var map = SystemAPI.GetSingleton<MapBlueprintSingleton>();
            ref var terrain = ref map.Blueprint.Value;
            tracks.BeginStep();
            foreach (var (identity, pose, unit) in SystemAPI.Query<RefRO<UnitIdentity>, RefRO<UnitPose>>()
                .WithAll<SimId, Health, UnitSeatTeam>().WithNone<EmbarkedState>().WithEntityAccess())
            {
                var id = identity.ValueRO;
                if (id.IsStructure || id.Hover || id.Faction != Faction.Atlas ||
                    id.Domain is not (CombatDomain.Land or CombatDomain.SeaSurface)) continue;
                bool sea = id.Domain == CombatDomain.SeaSurface;
                if (sea && UnitPlacement.Draft(id.UnitId) <= 0) continue;
                var kind = sea ? TrackKind.Wake : id.UnitId switch
                {
                    113 or 124 => TrackKind.Tire,
                    118 => TrackKind.Foot,
                    _ when AtlasBuilding.IsEngineer(id.UnitId) => TrackKind.Foot,
                    _ => TrackKind.Tread
                };
                var point = pose.ValueRO.Center;
                if (point.y < terrain.WaterY) continue;
                float3 normal = math.up();
                if (terrain.HeightField.IsCreated)
                {
                    if (!UnitLayerPose.TryFace(ref terrain.HeightField, point.xz, out point.y, out normal)) continue;
                }
                else
                {
                    if (!MapQuery.TryGetSurfaceHeight(ref terrain, point.xz, out point.y)) continue;
                    normal = UnitLayerPose.GroundNormal(map, point.xz);
                }
                if (sea != (point.y < terrain.WaterY)) continue;
                if (sea)
                {
                    point.y = terrain.WaterY;
                    normal = math.up();
                }
                if (!TryObserveTrace(unit, point, TrackRadius(kind), out var sample)) continue;
                tracks.Sample(unit, sample, kind, normal);
            }
        }

        static float TrackRadius(TrackKind kind) => kind == TrackKind.Wake ? 1.25f : .75f;

        sealed class TrackPool
        {
            struct Step
            {
                public TrackKind Kind;
                public float2 Last, Start;
                public bool Left;
            }

            struct Stamp
            {
                public CombatEvent Sample;
                public TrackKind Kind;
                public float2 Forward;
                public float3 Normal;
                public int Strength;
                public bool Left;

                public float Age(uint tick) => (tick - Sample.Tick) /
                    (MatchState.TickRate * (Kind == TrackKind.Wake ? 2f : 45f));
            }

            Dictionary<Entity, Step> previous = new(), current = new();
            readonly Dictionary<int2, List<Stamp>> regions = new();
            readonly List<int2> emptyRegions = new();
            readonly List<Vector3> vertices = new();
            readonly List<Color32> colors = new();
            readonly List<int> indices = new();
            Mesh mesh;
            Material surface;
            public readonly int[] Drawn = new int[4];
            public int Count { get; private set; }
            public int Strongest { get; private set; }

            public void BreakContinuity()
            {
                previous.Clear();
                current.Clear();
            }

            public void Clear()
            {
                BreakContinuity();
                regions.Clear();
                Count = 0;
                ResetDrawing();
                mesh?.Clear();
            }

            public void Dispose()
            {
                if (mesh != null) Release(mesh);
                if (surface != null) Release(surface);
            }

            public void BeginStep()
            {
                (previous, current) = (current, previous);
                current.Clear();
            }

            public void Sample(Entity unit, CombatEvent sample, TrackKind kind, float3 normal)
            {
                float2 p = sample.Point.xz;
                if (!previous.TryGetValue(unit, out var step) || step.Kind != kind ||
                    math.distancesq(step.Last, p) > 1)
                    step = new Step { Start = p, Kind = kind };
                step.Last = p;
                float2 delta = p - step.Start;
                float spacing = kind == TrackKind.Foot ? .85f : .45f;
                if (math.lengthsq(delta) >= spacing * spacing)
                {
                    Add(new Stamp { Sample = sample, Kind = kind, Forward = math.normalize(delta),
                        Normal = normal, Left = step.Left, Strength = 1 });
                    step.Start = p;
                    step.Left = !step.Left;
                }
                current[unit] = step;
            }

            // 合并同向压印时只加深最近一次获准的形状，不扩大范围，也不保留来源列表。
            void Add(Stamp stamp)
            {
                float2 p = stamp.Sample.Point.xz;
                int2 key = (int2)math.floor(p / 16);
                if (!regions.TryGetValue(key, out var list))
                    regions.Add(key, list = new List<Stamp>());
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var old = list[i];
                    if (old.Kind != stamp.Kind || old.Age(stamp.Sample.Tick) >= 1 ||
                        stamp.Kind == TrackKind.Foot && old.Left != stamp.Left ||
                        math.dot(old.Forward, stamp.Forward) < .9f ||
                        math.distancesq(p, old.Sample.Point.xz) > .09f) continue;
                    stamp.Strength = math.min(4, old.Strength + 1);
                    list.RemoveAt(i);
                    Count--;
                    break;
                }
                if (list.Count == TracksPerRegion)
                {
                    list.RemoveAt(0);
                    Count--;
                }
                list.Add(stamp);
                Count++;
            }

            void ResetDrawing()
            {
                vertices.Clear();
                colors.Clear();
                indices.Clear();
                Strongest = 0;
                System.Array.Clear(Drawn, 0, Drawn.Length);
            }

            public void Draw(ProjectileVisualSystem view, uint tick, RenderParams render, ref MapBlueprintBlob map)
            {
                ResetDrawing();
                foreach (var region in regions)
                {
                    var list = region.Value;
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        var mark = list[i];
                        float age = mark.Age(tick);
                        if (age >= 1)
                        {
                            list.RemoveAt(i);
                            Count--;
                            continue;
                        }
                        if (vertices.Count + (mark.Kind == TrackKind.Foot ? 4 : 8) > 16384 || !view.InView(mark.Sample.Point) ||
                            !view.CanDisplay(mark.Sample, TrackRadius(mark.Kind))) continue;
                        Drawn[(int)mark.Kind]++;
                        Strongest = math.max(Strongest, mark.Strength);
                        Append(mark, age);
                    }
                    if (list.Count == 0) emptyRegions.Add(region.Key);
                }
                foreach (var key in emptyRegions) regions.Remove(key);
                emptyRegions.Clear();
                view.scars.Draw(view, ref map, render, vertices, colors, indices);
                if (vertices.Count == 0) return;
                if (mesh == null)
                {
                    mesh = new Mesh { name = "Canal surface tracks" };
                    mesh.MarkDynamic();
                    // 排在水面和岸线之后、透明单位之前，防止整张合并网格盖住车身。
                    surface = new Material(render.material) { renderQueue = (int)RenderQueue.Transparent - 9 };
                }
                mesh.Clear();
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetTriangles(indices, 0);
                render.material = surface;
                Graphics.RenderMesh(render, mesh, 0, Matrix4x4.identity);
            }

            void Append(Stamp mark, float age)
            {
                bool wake = mark.Kind == TrackKind.Wake;
                bool foot = mark.Kind == TrackKind.Foot;
                var tint = Palette.GetColor(wake ? PaletteToken.CoastFoam : PaletteToken.UnitInkOutline);
                tint.a = (byte)((wake ? 135 * (1 - age) : (55 + 25 * mark.Strength) * (1 - age * age)));
                float length = wake ? .5f : foot ? .24f : mark.Kind == TrackKind.Tread ? .19f : .33f;
                float width = wake ? .14f * (1 - age * .65f) : foot ? .16f : mark.Kind == TrackKind.Tire ? .055f : .13f;
                float gap = wake ? .38f + .36f * age : mark.Kind == TrackKind.Tire ? .26f : .39f;
                float flare = wake ? .17f : 0;
                for (int side = -1; side <= 1; side += 2)
                {
                    if (foot && mark.Left != (side < 0)) continue;
                    int start = vertices.Count;
                    Corner(-length, (gap + flare) * side - width);
                    Corner(-length, (gap + flare) * side + width);
                    Corner(length, (gap - flare) * side + width);
                    Corner(length, (gap - flare) * side - width);
                    indices.Add(start); indices.Add(start + 2); indices.Add(start + 1);
                    indices.Add(start); indices.Add(start + 3); indices.Add(start + 2);
                }

                void Corner(float along, float across)
                {
                    float2 offset = mark.Forward * along + new float2(mark.Forward.y, -mark.Forward.x) * across;
                    float rise = -math.dot(mark.Normal.xz, offset) / mark.Normal.y;
                    vertices.Add(mark.Sample.Point + new float3(offset.x, rise + .035f, offset.y));
                    colors.Add(tint);
                }
            }
        }
    }
}

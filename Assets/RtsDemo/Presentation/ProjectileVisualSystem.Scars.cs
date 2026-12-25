using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Presentation
{
    public partial class ProjectileVisualSystem
    {
        internal const int ScarsPerRegion = 16;
        ScarPool scars;
        internal int ScarCount => scars?.Count ?? 0;
        internal int DrawnScars => scars?.Drawn ?? 0;
        internal int ScarStrength => scars?.Strongest ?? 0;
        internal int BurntTufts => scars?.Burnt ?? 0;
        internal int GreenTufts => scars?.Green ?? 0;

        // 每片地独立取样，草簇可以越过分区边界。过滤水面与陡坡时不改变后续取样。
        internal static IEnumerable<(float2 Root, float Yaw, Vector3 Scale)> GrassCandidates(float2 size)
        {
            const int span = 16;
            for (int z = 0; z * span < size.y; z++)
            for (int x = 0; x * span < size.x; x++)
            {
                uint seed = unchecked(0x12345678u ^ (uint)x * 0x9e3779b9u ^ (uint)z * 0x85ebca6bu);
                var random = new Unity.Mathematics.Random(seed == 0 ? 1u : seed);
                int patches = random.NextInt(1, 7);
                for (int patch = 0; patch < patches; patch++)
                {
                    float2 center = (new float2(x, z) + random.NextFloat2()) * span;
                    math.sincos(random.NextFloat(0, 2 * math.PI), out float sin, out float cos);
                    float2 radii = new float2(random.NextFloat(1.5f, 3.5f), random.NextFloat(.55f, 1.4f));
                    int count = random.NextInt(5, 15);
                    for (int i = 0; i < count; i++)
                    {
                        math.sincos(random.NextFloat(0, 2 * math.PI), out float s, out float c);
                        float2 offset = new float2(c, s) * math.sqrt(random.NextFloat()) * radii;
                        float2 root = center + new float2(cos * offset.x - sin * offset.y, sin * offset.x + cos * offset.y);
                        float yaw = random.NextFloat(0, 360);
                        var scale = new Vector3(random.NextFloat(.65f, 1.2f), random.NextFloat(.55f, 1.28f),
                            random.NextFloat(.65f, 1.2f));
                        if (math.all(root >= 0) && math.all(root < size)) yield return (root, yaw, scale);
                    }
                }
            }
        }

        sealed class ScarPool
        {
            const int Region = 16, DrawLimit = 512, Sides = 10;
            // 包围焦痕、受损草根和最外侧叶尖。加深时不扩大获准的范围。
            const float Radius = 2, BurnRadius = 1.62f, MaxRise = .7f;
            struct Scar
            {
                public CombatEvent Sample;
                public int Strength;
            }

            readonly Dictionary<int2, List<Scar>> regions = new();
            readonly HashSet<int> burnt = new();
            readonly Plane[] planes = new Plane[6];
            readonly Dictionary<int2, Meadow> meadows = new();
            readonly Matrix4x4[] greenBatch = new Matrix4x4[256], burntBatch = new Matrix4x4[256];
            Mesh greenMesh, burntMesh;
            Material foliage;
            public int Count, Drawn, Strongest, Green, Burnt;

            public void ResetDrawing()
            {
                Drawn = Strongest = Green = Burnt = 0;
                burnt.Clear();
            }

            public void Clear()
            {
                regions.Clear();
                Count = 0;
                ResetDrawing();
            }

            public void Dispose()
            {
                if (greenMesh != null) Release(greenMesh);
                if (burntMesh != null) Release(burntMesh);
                if (foliage != null) Release(foliage);
            }

            static bool Ground(ref MapBlueprintBlob map, float2 p, out float y) =>
                map.HeightField.IsCreated ? map.HeightField.TryHeight(p, out y) :
                    MapQuery.TryGetSurfaceHeight(ref map, p, out y);

            // 在固定步逐条接收，和短时粒子的屏幕预算、显示帧数及匿名弹号无关。
            public void Observe(ProjectileVisualSystem view, ref MapBlueprintBlob map, CombatEvent hit)
            {
                float2 p = hit.Point.xz;
                // 只容许弹道求交的厘米级余差，不能把悬空终点或崖壁中段移到地表。
                if (hit.Point.y < map.WaterY || !Ground(ref map, p, out float y) || y < map.WaterY ||
                    math.abs(hit.Point.y - y) > .01f || !view.CanDisplay(hit, Radius)) return;
                var key = (int2)math.floor(p / Region);
                if (!regions.TryGetValue(key, out var list))
                    regions.Add(key, list = new List<Scar>(ScarsPerRegion));
                // 仅保存地表位置和观察代次，不保留弹号、来源、目标身份或战略等级。
                var sample = new CombatEvent { Kind = CombatEventKind.Trace, Generation = hit.Generation,
                    Point = new float3(p.x, y, p.y) };
                int strength = 1;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    var old = list[i];
                    if (math.distancesq(old.Sample.Point, sample.Point) > .16f) continue;
                    strength = math.min(4, old.Strength + 1);
                    list.RemoveAt(i);
                    Count--;
                    break;
                }
                if (list.Count == ScarsPerRegion)
                {
                    list.RemoveAt(0);
                    Count--;
                }
                list.Add(new Scar { Sample = sample, Strength = strength });
                Count++;
            }

            public void Draw(ProjectileVisualSystem view, ref MapBlueprintBlob map, RenderParams render,
                List<Vector3> vertices, List<Color32> colors, List<int> indices)
            {
                if (greenMesh == null) Plant(ref map, render.material);
                GeometryUtility.CalculateFrustumPlanes(render.camera, planes);
                // 水平覆盖焦边和草簇，垂直覆盖坡面高差及完整叶尖。
                var size = new Vector3(Radius, MaxRise + .4f, Radius) * 2;
                foreach (var list in regions.Values)
                {
                    if (Drawn == DrawLimit) break;
                    for (int i = list.Count - 1; i >= 0 && Drawn < DrawLimit; i--)
                    {
                        var scar = list[i];
                        float3 center = scar.Sample.Point;
                        if (!GeometryUtility.TestPlanesAABB(planes, new Bounds(center, size)) ||
                            !view.CanDisplay(scar.Sample, Radius)) continue;
                        Drawn++;
                        Strongest = math.max(Strongest, scar.Strength);
                        Append(ref map, center, scar.Strength, vertices, colors, indices);
                        BurnNearby(center);
                    }
                }
                DrawGrass(render);
            }

            // 深色坑底、偏亮的土沿和不规则的淡出焦边共用行进痕迹网格，不生成残骸实体。
            static void Append(ref MapBlueprintBlob map, float3 center, int strength,
                List<Vector3> vertices, List<Color32> colors, List<int> indices)
            {
                int start = vertices.Count;
                var ink = Palette.GetColor(PaletteToken.UnitInkOutline);
                var soil = Palette.GetColor(PaletteToken.CoastRamp);
                ink.a = (byte)(175 + strength * 19);
                vertices.Add(center + math.up() * .026f);
                colors.Add(ink);
                float phase = math.frac(math.dot(center.xz, new float2(.37f, .61f))) * 6.28f;
                for (int i = 0; i < Sides; i++)
                {
                    float angle = phase + i * (2 * math.PI / Sides);
                    float2 ray = new float2(math.cos(angle), math.sin(angle)) * (1 + .13f * math.sin(3 * angle));
                    int a = vertices.Count, b = start + 1 + (i + 1) % Sides * 3;
                    for (int ring = 0; ring < 3; ring++)
                    {
                        float2 p = center.xz + ray * (ring == 0 ? .42f : ring == 1 ? .6f : 1.24f);
                        bool dry = Ground(ref map, p, out float y) && y >= map.WaterY && math.abs(y - center.y) < MaxRise;
                        var color = ring == 0 && ray.y > 0 ? soil : ink;
                        color.a = (byte)(!dry || ring == 2 ? 0 : 90 + strength * 26);
                        vertices.Add(dry ? new float3(p.x, y + .026f, p.y) : center + math.up() * .026f);
                        colors.Add(color);
                    }
                    indices.Add(start); indices.Add(a); indices.Add(b);
                    for (int j = 0; j < 2; j++, a++, b++)
                    {
                        indices.Add(a); indices.Add(a + 1); indices.Add(b);
                        indices.Add(b); indices.Add(a + 1); indices.Add(b + 1);
                    }
                }
            }

            // 连续地形没有旧版岸边松树。固定草根在命中前就存在，受损时原位替换为焦黑短茬。
            const int MeadowSize = 8;
            sealed class Meadow
            {
                public Bounds Bounds;
                public readonly List<(int Id, float3 Root, Matrix4x4 Pose)> Tufts = new();
            }

            static int2 MeadowKey(float2 p) => (int2)math.floor(p / MeadowSize);

            void BurnNearby(float3 center)
            {
                int2 first = MeadowKey(center.xz - BurnRadius), last = MeadowKey(center.xz + BurnRadius);
                for (int z = first.y; z <= last.y; z++)
                for (int x = first.x; x <= last.x; x++)
                {
                    if (!meadows.TryGetValue(new int2(x, z), out var meadow)) continue;
                    foreach (var tuft in meadow.Tufts)
                        if (math.distancesq(tuft.Root.xz, center.xz) <= BurnRadius * BurnRadius &&
                            math.abs(tuft.Root.y - center.y) < MaxRise) burnt.Add(tuft.Id);
                }
            }

            void Plant(ref MapBlueprintBlob map, Material source)
            {
                greenMesh = Grass(false);
                burntMesh = Grass(true);
                foliage = new Material(source)
                    { enableInstancing = true, renderQueue = (int)RenderQueue.Transparent - 8 };
                int id = 0;
                foreach (var (p, yaw, scale) in GrassCandidates((float2)map.Size * map.CellSize))
                {
                    float3 normal = math.up();
                    float y;
                    if (!(map.HeightField.IsCreated ? UnitLayerPose.TryFace(ref map.HeightField, p, out y, out normal)
                        : Ground(ref map, p, out y)) || y < map.WaterY + .75f || normal.y < .92f) continue;
                    var root = new Vector3(p.x, y, p.y);
                    int2 key = MeadowKey(p);
                    if (!meadows.TryGetValue(key, out var meadow))
                        meadows.Add(key, meadow = new Meadow { Bounds = new Bounds(root, Vector3.zero) });
                    meadow.Bounds.Encapsulate(root);
                    meadow.Tufts.Add((id++, root, Matrix4x4.TRS(root, Quaternion.Euler(0, yaw, 0), scale)));
                }
                foreach (var meadow in meadows.Values) meadow.Bounds.Expand(1);
            }

            void DrawGrass(RenderParams render)
            {
                render.material = foliage;
                int healthy = 0, damaged = 0;
                foreach (var meadow in meadows.Values)
                {
                    if (!GeometryUtility.TestPlanesAABB(planes, meadow.Bounds)) continue;
                    foreach (var tuft in meadow.Tufts)
                    {
                        bool charred = burnt.Count != 0 && burnt.Contains(tuft.Id);
                        var batch = charred ? burntBatch : greenBatch;
                        ref int count = ref (charred ? ref damaged : ref healthy);
                        batch[count++] = tuft.Pose;
                        if (charred) Burnt++;
                        else Green++;
                        if (count < batch.Length) continue;
                        Graphics.RenderMeshInstanced(render, charred ? burntMesh : greenMesh, 0, batch, count);
                        count = 0;
                    }
                }
                if (healthy > 0) Graphics.RenderMeshInstanced(render, greenMesh, 0, greenBatch, healthy);
                if (damaged > 0) Graphics.RenderMeshInstanced(render, burntMesh, 0, burntBatch, damaged);
            }

            static Mesh Grass(bool burnt)
            {
                var mesh = new Mesh { name = burnt ? "Canal burnt stems" : "Canal grass" };
                var points = new Vector3[12];
                var colors = new Color32[12];
                var triangles = new int[12];
                for (int i = 0; i < 12; i += 3)
                {
                    var turn = Quaternion.Euler(0, i * 43, 0);
                    points[i] = turn * new Vector3(-.09f, -.025f, 0);
                    points[i + 1] = turn * new Vector3(.09f, -.025f, 0);
                    points[i + 2] = turn * new Vector3(.05f, burnt ? .09f : .36f - i * .014f, burnt ? .12f : .25f);
                    colors[i] = colors[i + 1] = burnt ? Palette.GetColor(PaletteToken.UnitInkOutline) :
                        Color32.Lerp(Palette.GetColor(PaletteToken.CoastGrass), Palette.GetColor(PaletteToken.CoastFir), .55f);
                    colors[i + 2] = Palette.GetColor(burnt ? PaletteToken.CoastStone : PaletteToken.CoastPine);
                    triangles[i] = i;
                    triangles[i + 1] = i + 1;
                    triangles[i + 2] = i + 2;
                }
                mesh.vertices = points;
                mesh.colors32 = colors;
                mesh.triangles = triangles;
                return mesh;
            }
        }
    }
}

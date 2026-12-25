using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Presentation
{
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BattlefieldRenderer : MonoBehaviour
    {
        private static readonly Vector2[] Corners =
            { new(0, 0), new(0, 1), new(1, 1), new(1, 0) };
        private static readonly int2[] Neighbors =
            { new(-1, 0), new(0, 1), new(1, 0), new(0, -1) };
        private static readonly Vector2 ShadowSlope = new(60f / 73f, -32f / 73f);
        private const float OverlayLift = .045f;

        [SerializeField] private Material opaque;
        [SerializeField] private Material overlay;
        private Material water;
        private Mesh mesh;
        private readonly List<MeshRenderer> chunks = new();
        private static readonly int CoastSeconds = Shader.PropertyToID("_CoastSeconds");
        private MeshRenderer target;
        private MaterialPropertyBlock properties;
        private float matchSeconds;
        private bool wavesEnabled = true;

        public bool WavesEnabled
        {
            get => wavesEnabled;
            set
            {
                wavesEnabled = value;
                if (water != null) CanalWaves.Configure(water, value);
            }
        }

        public void SetMaterials(Material opaqueMaterial, Material overlayMaterial)
        {
            opaque = opaqueMaterial;
            overlay = overlayMaterial;
            foreach (var chunk in chunks) chunk.sharedMaterial = opaque;
            GetComponent<MeshRenderer>().sharedMaterials = water == null
                ? new[] { opaque, overlay } : new[] { opaque, overlay, water };
        }

        internal void SetMarkersVisible(bool visible)
        {
            target.GetPropertyBlock(properties);
            properties.SetFloat("_HideMarkers", visible ? 0 : 1);
            target.SetPropertyBlock(properties);
        }

        public void SetMatchTime(float seconds)
        {
            if (matchSeconds == seconds) return;
            matchSeconds = seconds;
            target.GetPropertyBlock(properties);
            properties.SetFloat(CoastSeconds, seconds);
            foreach (var chunk in chunks) chunk.SetPropertyBlock(properties);
            target.SetPropertyBlock(properties);
        }

        public void Build(MapBlueprint map, bool heightShadows = false)
        {
            // 独立预览没有对局持有的蓝图。正常开局直接复用模拟的只读数据。
            if (!map.BakeHeightField)
            {
                Build(map, heightShadows, default);
                return;
            }
            using var preview = MapBlueprintBlob.Create(map, Allocator.Persistent);
            Build(map, heightShadows, preview);
        }

        internal void Build(MapBlueprint map, bool heightShadows, BlobAssetReference<MapBlueprintBlob> blob)
        {
            ReleaseMesh();
            target = GetComponent<MeshRenderer>();
            properties ??= new MaterialPropertyBlock();
            target.GetPropertyBlock(properties);
            matchSeconds = 0;
            properties.SetFloat(CoastSeconds, matchSeconds);
            properties.SetVector("_CoastSun", Geometry.Tint(PaletteToken.CoastSun));
            properties.SetVector("_CoastHaze", Geometry.Tint(PaletteToken.CoastHaze));
            properties.SetVector("_CoastField", Geometry.Tint(PaletteToken.CoastField));
            properties.SetVector("_CoastChannel", Geometry.Tint(PaletteToken.CoastChannel));
            properties.SetFloat("_WaterY", map.WaterY);
            bool continuous = blob.IsCreated && blob.Value.HeightField.IsCreated;
            bool canal = continuous && blob.Value.HeightField.HasCompetitiveEnvironment;
            if (canal)
            {
                water = new Material(Resources.Load<Shader>("CanalWater")) { hideFlags = HideFlags.HideAndDontSave };
                CanalWaves.Configure(water, wavesEnabled);
                properties.SetVector("_Lagoon", Geometry.Tint(PaletteToken.CoastLagoon));
                properties.SetVector("_OpenWater", Geometry.Tint(PaletteToken.CoastWater));
                SetMaterials(opaque, overlay);
            }
            properties.SetFloat("_ContinuousGround", continuous ? 1 : 0);
            properties.SetVector("_Grass", Geometry.Tint(PaletteToken.CoastGrass));
            properties.SetVector("_Sand", Geometry.Tint(PaletteToken.CoastRamp));
            properties.SetVector("_Stone", Geometry.Tint(PaletteToken.CoastStone));
            target.SetPropertyBlock(properties);
            var solid = new Geometry();
            var markings = new Geometry();
            var scenery = Unity.Mathematics.Random.CreateFromIndex(42);
            for (int z = 0; z < map.Size.y; z++)
            for (int x = 0; x < map.Size.x; x++)
            {
                var cell = new int2(x, z);
                var origin = new Vector2(x, z);
                var data = map[cell];
                bool ramp = data.Ramp != RampDirection.None;
                PaletteToken fill = ramp ? PaletteToken.CoastRamp : data.Tier switch
                {
                    ElevationTier.Seabed => PaletteToken.CoastChannel,
                    ElevationTier.Shallows => PaletteToken.CoastShelf,
                    ElevationTier.Plains => PaletteToken.CoastGrass,
                    _ => PaletteToken.CoastHighland
                };
                if (!continuous)
                    solid.Quad(Point(cell, origin), Point(cell, origin + Corners[1]),
                        Point(cell, origin + Corners[2]), Point(cell, origin + Corners[3]), fill);

                bool wet = data.Tier <= ElevationTier.Shallows;
                if (wet && !canal)
                    markings.Quad(Water(origin), Water(origin + Corners[1]), Water(origin + Corners[2]),
                        Water(origin + Corners[3]), data.Tier == ElevationTier.Shallows
                            ? PaletteToken.CoastLagoon : PaletteToken.CoastWater);

                if (continuous) continue;
                for (int edge = 0; edge < 4; edge++)
                {
                    Vector2 a = origin + Corners[edge], b = origin + Corners[(edge + 1) % 4];
                    Vector2 inside = new(-Neighbors[edge].x, -Neighbors[edge].y);
                    if (!wet) Strip(markings, cell, a, b, inside * .005f, OverlayLift, PaletteToken.TerrainGridLine);
                    var other = cell + Neighbors[edge];
                    if (math.any(other < 0 | other >= map.Size))
                    {
                        if (data.Tier == ElevationTier.Plains && scenery.NextFloat() < .59f)
                        {
                            for (int i = 0; i < 4; i++)
                            {
                                Vector2 grid = Vector2.Lerp(a, b, .14f + .23f * i) + inside * scenery.NextFloat(.12f, .47f);
                                DrawPine(Point(cell, grid), scenery.NextFloat(.85f, 1.95f));
                            }
                        }
                        continue;
                    }
                    if (wet && map[other].Tier >= ElevationTier.Plains)
                    {
                        Vector2 foam = inside * (.24f / map.CellSize);
                        markings.Quad(Water(a), Water(b), Water(b + foam), Water(a + foam), PaletteToken.CoastFoam);
                    }
                    Vector3 topA = Point(cell, a), topB = Point(cell, b);
                    Vector3 bottomA = Point(other, a), bottomB = Point(other, b);
                    float gapA = topA.y - bottomA.y, gapB = topB.y - bottomB.y;
                    if (gapA <= 0 && gapB <= 0)
                        continue;
                    if (gapA < 0 || gapB < 0)
                    {
                        float t = gapA / (gapA - gapB);
                        Vector2 crossing = Vector2.Lerp(a, b, t);
                        if (gapA < 0) a = crossing;
                        else b = crossing;
                        topA = Point(cell, a);
                        bottomA = Point(other, a);
                        topB = Point(cell, b);
                        bottomB = Point(other, b);
                    }
                    solid.Quad(topB, topA, bottomA, bottomB, PaletteToken.CoastStone);
                    if (wet) continue;
                    float rimWidth = Mathf.Min(.08f, 3f * Mathf.Max(map.Size.y, map.Size.x / (4f / 3f)) / 1080f);
                    Strip(solid, cell, a, b, inside * rimWidth, .012f, PaletteToken.CoastRim);
                    if (!ramp && map[other].Ramp == RampDirection.None)
                    {
                        var lower = map[other].Tier;
                        if (!heightShadows && lower >= ElevationTier.Plains && Vector2.Dot(ShadowSlope, inside) < 0)
                            ProjectShadow(a, b, ShadowSlope * (gapA / map.CellSize), topA.y);
                        DrawOutcrop(topA, topB, Mathf.Max(map.WaterY, bottomA.y),
                            new Vector3(-inside.x, 0, -inside.y));
                    }
                }

                if (ramp)
                    DrawChevrons(cell, origin, data.Ramp);
            }

            // 交火运河的水面单独占用第三个子网格，不随标记隐藏。
            var surface = canal ? new Geometry() : null;
            if (continuous) BuildChunks(ref blob.Value.HeightField, map.WaterY, surface);

            foreach (var deposit in map.UniqueMassDeposits())
            {
                var center = new Vector2(deposit.x + .5f, deposit.y + .5f) * map.CellSize;
                float height = Mathf.Max(map.WaterY, map.Elevations[map[deposit].Tier]) + OverlayLift;
                if (continuous && blob.Value.HeightField.TryHeight(new float2(center.x, center.y), out float y))
                    height = Mathf.Max(map.WaterY, y) + OverlayLift;
                Ring(center, height, .25f * map.CellSize, .19f * map.CellSize);
                Ring(center, height, .075f * map.CellSize, 0);
            }

            mesh = new Mesh { name = "Spectator Battlefield", hideFlags = HideFlags.HideAndDontSave,
                indexFormat = IndexFormat.UInt32, subMeshCount = canal ? 3 : 2 };
            int firstOverlayVertex = solid.Vertices.Count;
            solid.Vertices.AddRange(markings.Vertices);
            solid.Colors.AddRange(markings.Colors);
            solid.Styles.AddRange(markings.Styles);
            int firstWaterVertex = solid.Vertices.Count;
            if (canal)
            {
                solid.Vertices.AddRange(surface.Vertices);
                solid.Styles.AddRange(surface.Styles);
                solid.Colors.AddRange(surface.Colors);
            }
            mesh.SetVertices(solid.Vertices);
            mesh.SetUVs(0, solid.Styles);
            mesh.SetColors(solid.Colors);
            mesh.SetTriangles(solid.Indices, 0, false);
            mesh.SetTriangles(markings.Indices, 1, true, firstOverlayVertex);
            if (canal) mesh.SetTriangles(surface.Indices, 2, true, firstWaterVertex);
            if (mesh.vertexCount != 0) mesh.RecalculateNormals();
            GetComponent<MeshFilter>().sharedMesh = mesh;

            Vector3 Water(Vector2 grid) => new(grid.x * map.CellSize, map.WaterY, grid.y * map.CellSize);

            Vector3 Point(int2 cell, Vector2 grid, float lift = 0)
            {
                Vector2 local = grid - new Vector2(cell.x, cell.y);
                float height = MapQuery.SurfaceHeight(map[cell], new float2(local.x, local.y), map.Elevations);
                return new Vector3(grid.x * map.CellSize, height + lift, grid.y * map.CellSize);
            }

            void Strip(Geometry geometry, int2 cell, Vector2 a, Vector2 b, Vector2 width, float lift, PaletteToken token) =>
                geometry.Quad(Point(cell, a, lift), Point(cell, b, lift),
                    Point(cell, b + width, lift), Point(cell, a + width, lift), token);

            // Confine tall silhouettes to the margins. Short facets hug impassable edges.
            void DrawOutcrop(Vector3 start, Vector3 end, float foot, Vector3 outward)
            {
                bool bank = foot == map.WaterY;
                float rise = start.y - foot;
                if (bank && scenery.NextFloat() < .36f)
                {
                    Vector3 pine = Vector3.Lerp(start, end, .34f) - outward * .57f;
                    DrawPine(pine, scenery.NextFloat(.92f, 1.52f));
                    DrawPine(Vector3.Lerp(start, end, .58f) - outward * .46f, .73f);
                }
                for (int i = 0; i < 6; i++)
                {
                    float height = rise * scenery.NextFloat(.21f, 1f);
                    float radius = scenery.NextFloat(.22f, .51f);
                    Vector3 p = Vector3.Lerp(start, end, .09f + i * .164f) - outward * (.20f * radius);
                    p.y = foot - .06f;
                    var color = scenery.NextBool() ? PaletteToken.CoastStone : PaletteToken.CoastRim;
                    Column(p, radius, height, scenery.NextFloat(.54f, .89f), color);
                    if (i % 2 == 1)
                        Column(p + outward * (.9f * radius), .48f * radius, .34f * height, .72f, color);
                }
            }

            void DrawPine(Vector3 root, float height)
            {
                var color = scenery.NextBool() ? PaletteToken.CoastPine : PaletteToken.CoastFir;
                Column(root, height * .066f, height * .28f, .76f, PaletteToken.TerrainCliffShadow);
                for (int i = 0; i < 3; i++)
                    Column(root + Vector3.up * (height * (.17f + .19f * i)), height * (.269f - .033f * i),
                        height * .45f, 0, color);
                var drift = new Vector3(ShadowSlope.x, 0, ShadowSlope.y) * Mathf.Min(.52f, height);
                var side = new Vector3(-drift.z, 0, drift.x) * .57f;
                root.y += .018f;
                markings.Quad(root - side, root - .13f * drift, root + side, root + drift, PaletteToken.CoastShade);
            }

            void Column(Vector3 root, float radius, float height, float taper, PaletteToken color)
            {
                const int sides = 6;
                var top = root + Vector3.up * height;
                float phase = scenery.NextFloat(0, 1);
                Vector3 previous = Offset(0);
                for (int i = 1; i <= sides; i++)
                {
                    var next = Offset(i % sides);
                    if (taper > 0)
                    {
                        solid.Quad(root + previous, top + previous * taper, top + next * taper, root + next, color);
                        solid.Triangle(top, top + next * taper, top + previous * taper, color);
                    }
                    else solid.Triangle(root + previous, top, root + next, color);
                    previous = next;
                }

                Vector3 Offset(int i)
                {
                    float angle = phase + i * 2 * Mathf.PI / sides;
                    return radius * new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                }
            }

            void DrawChevrons(int2 cell, Vector2 origin, RampDirection direction)
            {
                Vector2 uphill = direction switch
                {
                    RampDirection.PositiveX => Vector2.right,
                    RampDirection.NegativeX => Vector2.left,
                    RampDirection.PositiveZ => Vector2.up,
                    _ => Vector2.down
                };
                Vector2 across = new(-uphill.y, uphill.x);
                var center = origin + Vector2.one * .5f;
                for (int stripe = -1; stripe <= 1; stripe++)
                {
                    Vector2 tip = center + uphill * (stripe * .23f + .09f);
                    Vector2 tail = tip - uphill * .14f;
                    Strip(markings, cell, tail - across * .24f, tip, -uphill * .055f, OverlayLift,
                        PaletteToken.RampStripe);
                    Strip(markings, cell, tip, tail + across * .24f, -uphill * .055f, OverlayLift,
                        PaletteToken.RampStripe);
                }
            }

            void ProjectShadow(Vector2 a, Vector2 b, Vector2 offset, float lip)
            {
                var polygon = new[] { a, b, b + offset, a + offset };
                Vector2 min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(a + offset, b + offset));
                Vector2 max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(a + offset, b + offset));
                for (int z = Mathf.Max(0, Mathf.FloorToInt(min.y)); z < Mathf.Min(map.Size.y, Mathf.CeilToInt(max.y)); z++)
                for (int x = Mathf.Max(0, Mathf.FloorToInt(min.x)); x < Mathf.Min(map.Size.x, Mathf.CeilToInt(max.x)); x++)
                {
                    var receiver = new int2(x, z);
                    if (map[receiver].Ramp != RampDirection.None || map[receiver].Tier < ElevationTier.Plains ||
                        Point(receiver, new Vector2(x + .5f, z + .5f)).y >= lip)
                        continue;
                    var clipped = Clip(Clip(Clip(Clip(polygon, 0, x, 1), 0, x + 1, -1), 1, z, 1), 1, z + 1, -1);
                    for (int i = 1; i + 1 < clipped.Count; i++)
                        markings.Triangle(Point(receiver, clipped[0], .012f), Point(receiver, clipped[i], .012f),
                            Point(receiver, clipped[i + 1], .012f), PaletteToken.CoastShade);
                }
            }

            void Ring(Vector2 center, float height, float outer, float inner)
            {
                const int segments = 24;
                for (int i = 0; i < segments; i++)
                {
                    Vector3 a = Radial(i, outer), b = Radial(i + 1, outer);
                    if (inner == 0)
                        markings.Triangle(new Vector3(center.x, height, center.y), a, b, PaletteToken.MassDeposit);
                    else
                        markings.Quad(a, b, Radial(i + 1, inner), Radial(i, inner), PaletteToken.MassDeposit);
                }

                Vector3 Radial(int segment, float radius)
                {
                    float angle = segment * (2 * Mathf.PI / segments);
                    return new Vector3(center.x + radius * Mathf.Cos(angle), height,
                        center.y + radius * Mathf.Sin(angle));
                }
            }
        }

        private static List<Vector2> Clip(IReadOnlyList<Vector2> polygon, int axis, float boundary, int sign)
        {
            var result = new List<Vector2>();
            for (int i = 0; i < polygon.Count; i++)
            {
                Vector2 a = polygon[i], b = polygon[(i + 1) % polygon.Count];
                float da = (a[axis] - boundary) * sign, db = (b[axis] - boundary) * sign;
                if (da >= 0)
                    result.Add(a);
                if ((da < 0 && db > 0) || (da > 0 && db < 0))
                    result.Add(Vector2.Lerp(a, b, da / (da - db)));
            }
            return result;
        }

        private void BuildChunks(ref TerrainHeightField field, float waterY, Geometry surface)
        {
            const int span = 16 * TerrainHeightField.Side;
            var geometry = new Geometry();
            var shared = new Dictionary<Vector3, int>();
            for (int z = 0; z < field.Size.y; z += span)
            for (int x = 0; x < field.Size.x; x += span)
            {
                int2 start = new(x, z), end = math.min(start + span, field.Size);
                var part = new GameObject($"Ground {x},{z}", typeof(MeshFilter), typeof(MeshRenderer))
                {
                    layer = gameObject.layer, hideFlags = HideFlags.HideAndDontSave
                };
                part.transform.SetParent(transform, false);
                var renderer = part.GetComponent<MeshRenderer>();
                chunks.Add(renderer);
                renderer.sharedMaterial = opaque;
                renderer.renderingLayerMask = target.renderingLayerMask;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.SetPropertyBlock(properties);
                var ground = new Mesh { name = part.name, hideFlags = HideFlags.HideAndDontSave };
                part.GetComponent<MeshFilter>().sharedMesh = ground;
                geometry.Chunk(ref field, start, end, waterY, shared, surface);
                ground.SetVertices(geometry.Vertices);
                ground.SetColors(geometry.Colors);
                ground.SetNormals(geometry.Normals);
                ground.SetTriangles(geometry.Indices, 0);
            }
        }

        private void OnDisable() => ReleaseMesh();

        private void ReleaseMesh()
        {
            if (water != null)
            {
                Release(water);
                water = null;
                GetComponent<MeshRenderer>().sharedMaterials = new[] { opaque, overlay };
            }
            foreach (var chunk in chunks)
            {
                if (chunk == null) continue;
                chunk.enabled = false;
                Release(chunk.GetComponent<MeshFilter>().sharedMesh);
                Release(chunk.gameObject);
            }
            chunks.Clear();
            if (mesh == null) return;
            GetComponent<MeshFilter>().sharedMesh = null;
            Release(mesh);
            mesh = null;

            static void Release(Object item)
            {
                if (Application.isPlaying) Destroy(item);
                else DestroyImmediate(item);
            }
        }

        internal sealed class Geometry
        {
            public readonly List<Vector3> Vertices = new();
            public readonly List<Vector3> Normals = new();
            public readonly List<Color> Colors = new();
            public readonly List<Vector2> Styles = new();
            public readonly List<int> Indices = new();
            public static Color Tint(PaletteToken token)
            {
                Color tint = Palette.GetColor(token);
                return QualitySettings.activeColorSpace == ColorSpace.Linear ? tint.linear : tint;
            }

            // 以完整三维坐标为键，断崖上下沿即使水平坐标相同也不会焊接。
            public void Chunk(ref TerrainHeightField field, int2 start, int2 end, float waterY,
                Dictionary<Vector3, int> shared, Geometry surface = null)
            {
                Vertices.Clear();
                Colors.Clear();
                Styles.Clear();
                Indices.Clear();
                shared.Clear();
                Normals.Clear();
                for (int z = start.y; z < end.y; z++)
                for (int x = start.x; x < end.x; x++)
                {
                    int2 cell = new(x, z);
                    int sw = Corner(ref field, cell, cell);
                    int nw = Corner(ref field, cell, cell + new int2(0, 1));
                    int ne = Corner(ref field, cell, cell + 1);
                    int se = Corner(ref field, cell, cell + new int2(1, 0));
                    if (TerrainHeightField.SouthWestToNorthEast(cell))
                    {
                        Face(sw, nw, ne);
                        Face(sw, ne, se);
                    }
                    else
                    {
                        Face(sw, nw, se);
                        Face(se, nw, ne);
                    }
                }

                surface?.AppendWater(this, waterY, shared, ref field);

                // 每段独立壁面只归属一个宏格。保留硬边，壁面法线不参与地表平均。
                const int side = TerrainHeightField.Side;
                for (int z = start.y; z < end.y; z += side)
                for (int x = start.x; x < end.x; x += side)
                {
                    var macro = field.Macros[z / side * (field.Size.x / side) + x / side];
                    for (int i = 0; i < macro.WallCount; i++) Wall(field.Walls[macro.FirstWall + i]);
                }
                int Corner(ref TerrainHeightField terrain, int2 cell, int2 p)
                {
                    float y = terrain.FaceVertex(cell, p);
                    Vector3 point = new(p.x, y, p.y);
                    if (shared.TryGetValue(point, out int index)) return index;
                    index = Vertices.Count;
                    shared.Add(point, index);
                    Vertices.Add(point);
                    var n = SurfaceNormal(ref terrain, p, y);
                    Normals.Add(n);
                    // RGBA 分别是草地、沙土、岩石和河床的覆盖率。
                    // 先划分比例再相乘，避免从总量扣除已舍入的分量产生微小负权重。
                    float rock = math.saturate(math.smoothstep(.08f, .38f, 1 - n.y));
                    float submerged = math.saturate(math.smoothstep(.2f, 4f, waterY - y));
                    float meadow = math.saturate(math.smoothstep(.15f, 1.25f, y - waterY));
                    float land = (1 - rock) * (1 - submerged);
                    Colors.Add(Palette.TerrainWeights(land * meadow, land * (1 - meadow), rock, (1 - rock) * submerged));
                    return index;
                }
            }

            // 沿用地表三角形和断崖分缝。岸边保留有符号深度，插值后再裁掉露出水面的部分。
            private void AppendWater(Geometry ground, float waterY, Dictionary<Vector3, int> shared,
                ref TerrainHeightField field)
            {
                shared.Clear();
                for (int i = 0; i < ground.Indices.Count; i += 3)
                {
                    var a = ground.Vertices[ground.Indices[i]];
                    var b = ground.Vertices[ground.Indices[i + 1]];
                    var c = ground.Vertices[ground.Indices[i + 2]];
                    if (a.y >= waterY && b.y >= waterY && c.y >= waterY) continue;
                    Face(Project(a, ref field), Project(b, ref field), Project(c, ref field));
                }

                int Project(Vector3 bed, ref TerrainHeightField terrain)
                {
                    if (shared.TryGetValue(bed, out int index)) return index;
                    index = Vertices.Count;
                    shared.Add(bed, index);
                    Vertices.Add(new Vector3(bed.x, waterY, bed.z));
                    // 断崖共边两侧取同一最高点抑制浪高，透明度仍取各自的真实河床。
                    float shore = terrain.Vertex(new int2((int)bed.x, (int)bed.z));
                    Styles.Add(new Vector2(waterY - bed.y, CanalWaves.Exposure(waterY - shore)));
                    Colors.Add(Palette.NeutralVertexTint);
                    return index;
                }
            }

            // 块边界也取完整邻域。对角线端点属于两面，其余角只属于所在半面。
            private static Vector3 SurfaceNormal(ref TerrainHeightField field, int2 p, float y)
            {
                float3 sum = default;
                for (int z = 0; z <= 1; z++)
                for (int x = 0; x <= 1; x++)
                {
                    int2 cell = p - new int2(x, z);
                    if (math.any(cell < 0 | cell >= field.Size) || field.FaceVertex(cell, p) != y) continue;
                    bool both = TerrainHeightField.SouthWestToNorthEast(cell) == (x == z);
                    if (both || z == 1) sum += field.Normal(cell, true);
                    if (both || z == 0) sum += field.Normal(cell, false);
                }
                return math.normalize(sum);
            }

            public void Wall(TerrainWall wall)
            {
                float2 a = wall.Heights(0), b = wall.Heights(1);
                float da = a.x - a.y, db = b.x - b.y;
                // 两侧斜边交叉时，共用交点。各半段只向较低的一侧露出一个三角面。
                if (da * db < 0)
                {
                    float u = da / (da - db);
                    float2 cross = new float2(wall.Heights(u).x);
                    Span(0, a, u, cross, da);
                    Span(u, cross, 1, b, db);
                }
                else Span(0, a, 1, b, da + db);

                void Span(float start, float2 h0, float end, float2 h1, float gap)
                {
                    Vector3 lowA = Point(start, math.cmin(h0)), highA = Point(start, math.cmax(h0));
                    Vector3 lowB = Point(end, math.cmin(h1)), highB = Point(end, math.cmax(h1));
                    bool reverse = (gap < 0) != wall.AlongZ;
                    if (lowA.y != highA.y) Side(lowA, lowB, highA);
                    if (lowB.y != highB.y) Side(highA, lowB, highB);

                    void Side(Vector3 a, Vector3 b, Vector3 c)
                    {
                        if (reverse) (b, c) = (c, b);
                        int first = Vertices.Count;
                        Vertices.Add(a);
                        Vertices.Add(b);
                        Vertices.Add(c);
                        var outward = wall.AlongZ ? Vector3.right : Vector3.forward;
                        for (int k = 0; k < 3; k++)
                        {
                            Normals.Add(gap > 0 ? outward : -outward);
                            Colors.Add(Palette.TerrainWeights(0, 0, 1, 0));
                        }
                        Face(first, first + 1, first + 2);
                    }
                }

                Vector3 Point(float u, float height) => new(wall.Start.x + (wall.AlongZ ? 0 : u),
                    height, wall.Start.y + (wall.AlongZ ? u : 0));
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, PaletteToken token)
            {
                int first = Vertices.Count;
                Vertices.Add(a);
                Vertices.Add(b);
                Vertices.Add(c);
                Color tint = Tint(token);
                Colors.Add(tint);
                Colors.Add(tint);
                Colors.Add(tint);
                Vector2 style = Style(token);
                Styles.Add(style);
                Styles.Add(style);
                Styles.Add(style);
                Face(first, first + 1, first + 2);
            }

            // Opaque X selects rock strata, Y is meadow coverage. Overlay X selects ripples and Y marks guides.
            private static Vector2 Style(PaletteToken token) => token switch
                {
                    PaletteToken.CoastStone or PaletteToken.CoastWater or PaletteToken.CoastLagoon => Vector2.right,
                    PaletteToken.TerrainGridLine or PaletteToken.RampStripe or PaletteToken.MassDeposit => Vector2.up,
                    PaletteToken.CoastGrass => new Vector2(0, .87f),
                    PaletteToken.CoastHighland => new Vector2(0, .19f),
                    _ => Vector2.zero
                };

            private void Face(int a, int b, int c)
            {
                Indices.Add(a);
                Indices.Add(b);
                Indices.Add(c);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, PaletteToken token)
            {
                Triangle(a, b, c, token);
                Triangle(a, c, d, token);
            }
        }
    }
}

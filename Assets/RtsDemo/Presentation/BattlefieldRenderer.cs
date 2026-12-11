using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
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
        private static readonly Vector2 CliffShadowOffset = new(10, 12);
        private const float OverlayLift = .045f;

        [SerializeField] private Material opaque;
        [SerializeField] private Material overlay;
        private Mesh mesh;

        public void SetMaterials(Material opaqueMaterial, Material overlayMaterial)
        {
            opaque = opaqueMaterial;
            overlay = overlayMaterial;
            GetComponent<MeshRenderer>().sharedMaterials = new[] { opaque, overlay };
        }

        public void Build(MapBlueprint map)
        {
            ReleaseMesh();
            var solid = new Geometry();
            var markings = new Geometry();
            for (int z = 0; z < map.Size.y; z++)
            for (int x = 0; x < map.Size.x; x++)
            {
                var cell = new int2(x, z);
                var origin = new Vector2(x, z);
                var data = map[cell];
                bool ramp = data.Ramp != RampDirection.None;
                PaletteToken fill = ramp ? PaletteToken.TerrainRamp : Palette.ForTier(data.Tier);
                solid.Quad(Point(cell, origin), Point(cell, origin + Corners[1]),
                    Point(cell, origin + Corners[2]), Point(cell, origin + Corners[3]), fill);

                for (int edge = 0; edge < 4; edge++)
                {
                    Vector2 a = origin + Corners[edge], b = origin + Corners[(edge + 1) % 4];
                    Vector2 inside = new(-Neighbors[edge].x, -Neighbors[edge].y);
                    Strip(markings, cell, a, b, inside * .013f, OverlayLift, PaletteToken.TerrainGridLine);
                    var other = cell + Neighbors[edge];
                    if (math.any(other < 0 | other >= map.Size))
                        continue;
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
                    solid.Quad(topA, topB, bottomB, bottomA, fill);
                    // Reference rim width for the full-map 1080p Spectator framing.
                    float rimWidth = 3f * Mathf.Max(map.Size.y, map.Size.x / (4f / 3f)) / 1080f;
                    Strip(solid, cell, a, b, inside * rimWidth, .024f, PaletteToken.TerrainCliffRim);
                    Vector2 shadow = CliffShadowOffset / map.CellSize;
                    if (Vector2.Dot(shadow, inside) < 0)
                        ProjectShadow(a, b, shadow, (topA.y + topB.y) * .5f);
                }

                if (ramp)
                    DrawChevrons(cell, origin, data.Ramp);
            }

            foreach (var deposit in map.MassDeposits)
            {
                var center = new Vector2(deposit.x + .5f, deposit.y + .5f) * map.CellSize;
                float height = Mathf.Max(map.WaterY, (int)map[deposit].Tier * map.TierHeight) + OverlayLift;
                Ring(center, height, .25f * map.CellSize, .19f * map.CellSize);
                Ring(center, height, .075f * map.CellSize, 0);
            }

            mesh = new Mesh { name = "Spectator Battlefield", hideFlags = HideFlags.HideAndDontSave,
                indexFormat = IndexFormat.UInt32, subMeshCount = 2 };
            int firstOverlayVertex = solid.Vertices.Count;
            solid.Vertices.AddRange(markings.Vertices);
            solid.Colors.AddRange(markings.Colors);
            mesh.SetVertices(solid.Vertices);
            mesh.SetColors(solid.Colors);
            mesh.SetTriangles(solid.Indices, 0, false);
            mesh.SetTriangles(markings.Indices, 1, true, firstOverlayVertex);
            GetComponent<MeshFilter>().sharedMesh = mesh;

            Vector3 Point(int2 cell, Vector2 grid, float lift = 0)
            {
                Vector2 local = grid - new Vector2(cell.x, cell.y);
                float height = MapQuery.SurfaceHeight(map[cell], new float2(local.x, local.y), map.TierHeight);
                return new Vector3(grid.x * map.CellSize, height + lift, grid.y * map.CellSize);
            }

            void Strip(Geometry geometry, int2 cell, Vector2 a, Vector2 b, Vector2 width, float lift, PaletteToken token) =>
                geometry.Quad(Point(cell, a, lift), Point(cell, b, lift),
                    Point(cell, b + width, lift), Point(cell, a + width, lift), token);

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
                    if (Point(receiver, new Vector2(x + .5f, z + .5f)).y >= lip)
                        continue;
                    var clipped = Clip(Clip(Clip(Clip(polygon, 0, x, 1), 0, x + 1, -1), 1, z, 1), 1, z + 1, -1);
                    for (int i = 1; i + 1 < clipped.Count; i++)
                        solid.Triangle(Point(receiver, clipped[0], .012f), Point(receiver, clipped[i], .012f),
                            Point(receiver, clipped[i + 1], .012f), PaletteToken.TerrainCliffShadow);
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

        private void OnDisable() => ReleaseMesh();

        private void ReleaseMesh()
        {
            if (mesh == null)
                return;
            GetComponent<MeshFilter>().sharedMesh = null;
            if (Application.isPlaying)
                Destroy(mesh);
            else
                DestroyImmediate(mesh);
            mesh = null;
        }

        private sealed class Geometry
        {
            public readonly List<Vector3> Vertices = new();
            public readonly List<Color> Colors = new();
            public readonly List<int> Indices = new();
            private readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, PaletteToken token)
            {
                int first = Vertices.Count;
                Vertices.Add(a);
                Vertices.Add(b);
                Vertices.Add(c);
                Color tint = Palette.GetColor(token);
                if (linear)
                    tint = tint.linear;
                Colors.Add(tint);
                Colors.Add(tint);
                Colors.Add(tint);
                Indices.Add(first);
                Indices.Add(first + 1);
                Indices.Add(first + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, PaletteToken token)
            {
                Triangle(a, b, c, token);
                Triangle(a, c, d, token);
            }
        }
    }
}

using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    public static class DartGenerator
    {
        private const string Folder = "Assets/RtsDemo/Presentation/Dart";
        private const string Appearances = Folder + "/Resources/UnitAppearances";
        private const float Tip = 1.25f;

        [MenuItem("RTS Demo/Unit Art/Rebuild Lattice Dart")]
        public static void Generate()
        {
            if (!AssetDatabase.IsValidFolder(Folder + "/Resources"))
                AssetDatabase.CreateFolder(Folder, "Resources");
            if (!AssetDatabase.IsValidFolder(Appearances))
                AssetDatabase.CreateFolder(Folder + "/Resources", "UnitAppearances");

            var crystal = Finish("Crystal", false);
            var glass = Finish("Lens", true);
            var root = new GameObject("Dart");
            try
            {
                var dart = root.AddComponent<DartAppearance>();
                dart.UnitId = 214;
                dart.VisualBounds = new Bounds(Vector3.zero, new Vector3(3.6f, 2.8f, 3.6f));
                dart.MotionAmplitude = .075f;
                var regions = new List<Renderer>();
                var cradle = Child(root.transform, "Hover");
                var wing = Wing();
                var left = Part(cradle, "Left", wing, crystal);
                left.localScale = new Vector3(-1, 1, 1);
                var right = Part(cradle, "Right", wing, crystal);
                var focus = Part(cradle, "Axis", Axis(), crystal);
                dart.EffectOrigin = Child(focus, "Focus");
                dart.EffectOrigin.localPosition = Vector3.forward * Tip;
                var sphere = Eclipse();
                var core = Part(cradle, "Core", sphere, crystal);
                var lens = Part(core, "Lens", sphere, glass);
                lens.localScale = Vector3.one * 1.24f;
                var orbit = Part(cradle, "Orbit", Orbit(), crystal);
                var midWing = Wing(1);
                var farWing = Wing(2);
                var midCore = Eclipse("CoreMid", 6, 10);
                dart.Details = new[]
                {
                    Detail(left, midWing, farWing),
                    Detail(right, midWing, farWing),
                    Detail(core, midCore, Eclipse("CoreFar", 3, 5)),
                    Detail(lens, midCore, null),
                    Detail(orbit, Orbit(4), null)
                };
                dart.Hover = cradle;
                dart.Left = left;
                dart.Right = right;
                dart.Axis = focus;
                dart.Core = core;
                dart.Orbit = orbit;
                dart.SeatRegions = regions.ToArray();
                dart.MovingParts = new[] { cradle, left, right, focus, core, orbit };
                dart.Pose(new UnitMotion { GroundNormal = Vector3.up });
                PrefabUtility.SaveAsPrefabAsset(root, Appearances + "/214.prefab");
                AssetDatabase.SaveAssets();

                Transform Part(Transform parent, string name, Mesh mesh, Material material)
                {
                    var part = Child(parent, name);
                    part.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = part.gameObject.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    regions.Add(renderer);
                    return part;
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static UnitAppearance.DetailPart Detail(Transform part, Mesh simple, Mesh silhouette) =>
            new() { Filter = part.GetComponent<MeshFilter>(), Simplified = simple, Silhouette = silhouette,
                OmitSilhouette = silhouette == null };

        private static Transform Child(Transform parent, string name)
        {
            var child = new GameObject(name).transform;
            child.SetParent(parent, false);
            return child;
        }

        private static Material Finish(string name, bool glass)
        {
            var material = new Material(AssetDatabase.LoadAssetAtPath<Shader>(Folder + "/Dart.shader"));
            material.SetColor("_Sun", Palette.GetColor(PaletteToken.CoastSun));
            material.SetColor("_Pearl", Palette.GetColor(PaletteToken.TurretHighlight));
            material.SetColor("_Ink", Palette.GetColor(PaletteToken.UnitInkOutline));
            material.SetVector("_SeatColor", Palette.ToFloat4(Palette.GetColor(PaletteToken.SeatA1)));
            material.SetFloat("_Glass", glass ? 1 : 0);
            material.SetFloat("_Write", glass ? 0 : 1);
            material.renderQueue = (int)(glass ? RenderQueue.Transparent : RenderQueue.Geometry);
            if (glass) material.SetOverrideTag("RenderType", "Transparent");
            return GeneratedUnitAsset.Save(material, Folder + "/" + name + ".mat");
        }

        private static Mesh Axis()
        {
            var shape = new Facets();
            shape.Prism(new(0, 0, .24f), new(0, 0, Tip), .18f, .17f);
            shape.Prism(new(0, -.04f, -.26f), new(0, .1f, -1.06f), .18f, .18f, PaletteToken.DormantGrey);
            return shape.Build("Spindle");
        }

        private static Mesh Wing(int level = 0)
        {
            var shape = new Facets();
            // Stagger the leading, trailing and ventral planes around the open core.
            if (level == 2)
            {
                shape.Prism(new(1.17f, .49f, -1.23f), new(.14f, -.07f, .96f), .39f, .36f);
                shape.Prism(new(.23f, -.14f, .3f), new(.67f, -.43f, -.73f), .19f, .2f, PaletteToken.DormantGrey);
                return shape.Build("VanesFar");
            }
            shape.Prism(new(.91f, .17f, -1.02f), new(.14f, -.07f, .96f), .28f, .24f,
                PaletteToken.TurretHighlight, .41f);
            shape.Prism(new(.54f, .14f, -.13f), new(1.17f, .49f, -1.23f), .18f, .21f, PaletteToken.CoastHaze);
            shape.Prism(new(.96f, -.07f, -.82f), new(.61f, -.13f, .54f), .13f, .12f);
            shape.Prism(new(.23f, -.14f, .3f), new(.67f, -.43f, -.73f), .15f, .16f, PaletteToken.DormantGrey);
            shape.Prism(new(.34f, .11f, -.18f), new(.31f, .71f, -.74f), .1f, .18f);
            if (level == 1) return shape.Build("VanesMid");
            for (int i = 0; i < 3; i++)
                shape.Gem(new(.87f, .07f + i * .033f, -.95f - i * .14f), .036f - i * .006f, .065f, i == 0);
            return shape.Build("Vanes");
        }

        private static Mesh Orbit(int stride = 1)
        {
            var shape = new Facets();
            const float radius = .317f;
            Vector3 Point(int index) => Quaternion.Euler(0, index * 360f / 80, 0) * Vector3.forward * radius;
            for (int quadrant = 0; quadrant < 80; quadrant += 20)
            {
                shape.Gem(Point(quadrant), .016f, .032f, true);
                for (int i = 0; i < 17; i += stride)
                {
                    Vector3 a = Point(quadrant + i), b = Point(quadrant + Mathf.Min(17, i + stride));
                    float inset = .925f + i * .0028f;
                    shape.Arc(a, b, a * inset, b * (inset + .0028f), i < 3);
                }
            }
            return shape.Build(stride == 1 ? "Corona" : "CoronaMid");
        }

        private static Mesh Eclipse(string name = "Eclipse", int rings = 16, int sides = 32)
        {
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            for (int row = 0; row <= rings; row++)
            {
                float angle = Mathf.PI * row / rings;
                var p = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0) * .18f;
                for (int i = 0; i < sides; i++)
                {
                    vertices.Add(Quaternion.Euler(0, i * 360f / sides, 0) * p);
                    if (row == rings) continue;
                    int a = row * sides + i, b = row * sides + (i + 1) % sides;
                    if (row > 0) indices.AddRange(new[] { a, a + sides, b });
                    if (row < rings - 1) indices.AddRange(new[] { b, a + sides, b + sides });
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices, 0);
            mesh.normals = vertices.ConvertAll(v => v.normalized).ToArray();
            mesh.uv2 = vertices.ConvertAll(_ => new Vector2((int)Surface.Eclipse, 0)).ToArray();
            return GeneratedUnitAsset.Save(mesh, Folder + "/" + name + ".asset");
        }

        // Barycentric coordinates on each face let the shader cut inlays into the prism
        // without a second coplanar triangle. UV1 identifies its finish.
        private enum Surface { Plain, Pearl, Window, Signal, Spark, Eclipse }

        private sealed class Facets
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector2> uv = new(), surface = new();
            private readonly List<Color32> colors = new();
            private readonly List<int> triangles = new();

            public void Prism(Vector3 start, Vector3 tip, float width, float rise,
                PaletteToken shell = PaletteToken.TurretHighlight, float waist = .34f)
            {
                var direction = (tip - start).normalized;
                var across = Vector3.Cross(Vector3.up, direction).normalized;
                if (across.x < 0) across = -across;
                var up = Vector3.ProjectOnPlane(Vector3.up, direction).normalized;
                var center = Vector3.Lerp(start, tip, waist);
                var crest = center + up * rise;
                var keel = center - up * (rise * .76f);
                for (int side = -1; side <= 1; side += 2)
                {
                    var edge = center + (across * width + (tip - start) * .056f) * side;
                    Face(crest, edge, tip, center, side == 1 ? shell : PaletteToken.TacticalIconBorder,
                        side == 1 ? Surface.Pearl : Surface.Window);
                    Face(crest, edge, start, center, side == 1 ? PaletteToken.DormantGrey : PaletteToken.LatticeCoreBase);
                    Face(keel, edge, start, center, PaletteToken.UnitInkOutline);
                    Face(keel, edge, tip, center, side == 1 ? PaletteToken.LatticeCoreBase : PaletteToken.DormantGrey,
                        side == 1 ? Surface.Window : Surface.Plain);
                }
            }

            public void Gem(Vector3 center, float width, float height, bool spark)
            {
                for (int i = 0; i < 4; i++)
                {
                    var a = center + Quaternion.Euler(0, 90 * i, 0) * Vector3.forward * width;
                    var b = center + Quaternion.Euler(0, 90 * (i + 1), 0) * Vector3.forward * width;
                    for (int s = -1; s <= 1; s += 2)
                        Face(a, b, center + Vector3.up * (height * s), center, PaletteToken.TurretHighlight,
                            spark ? Surface.Spark : Surface.Signal);
                }
            }

            public void Arc(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool spark)
            {
                var style = spark ? Surface.Spark : Surface.Signal;
                foreach (var normal in new[] { Vector3.down, Vector3.up })
                {
                    Face(a, b, c, normal, PaletteToken.TurretHighlight, style);
                    Face(b, d, c, normal, PaletteToken.TurretHighlight, style);
                }
            }

            private void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 inside,
                PaletteToken color, Surface style = Surface.Plain)
            {
                bool reverse = Vector3.Dot(Vector3.Cross(b - a, c - a), inside - a) > 0;
                int i = vertices.Count;
                vertices.AddRange(new[] { a, b, c });
                triangles.AddRange(new[] { i, i + (reverse ? 2 : 1), i + (reverse ? 1 : 2) });
                uv.AddRange(new[] { Vector2.zero, Vector2.right, Vector2.up });
                for (int j = 0; j < 3; j++)
                {
                    colors.Add(Palette.GetColor(color));
                    surface.Add(new Vector2((int)style, 0));
                }
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh();
                mesh.SetVertices(vertices);
                mesh.SetTriangles(triangles, 0);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uv);
                mesh.SetUVs(1, surface);
                mesh.RecalculateNormals();
                return GeneratedUnitAsset.Save(mesh, Folder + "/" + name + ".asset");
            }
        }
    }
}

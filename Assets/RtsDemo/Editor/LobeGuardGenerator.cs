using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    public static class LobeGuardGenerator
    {
        private const string Folder = "Assets/RtsDemo/Presentation/LobeGuard";

        [MenuItem("RTS Demo/Unit Art/Rebuild Amalgam Lobe Guard")]
        public static void Generate()
        {
            if (!AssetDatabase.IsValidFolder(Folder + "/Resources"))
                AssetDatabase.CreateFolder(Folder, "Resources");
            if (!AssetDatabase.IsValidFolder(Folder + "/Resources/UnitAppearances"))
                AssetDatabase.CreateFolder(Folder + "/Resources", "UnitAppearances");

            Mesh Mantle(string name, int resolution)
            {
                var path = $"{Folder}/{name}.asset";
                var surface = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (surface == null)
                {
                    surface = new Mesh { name = name };
                    AssetDatabase.CreateAsset(surface, path);
                }
                Sculpt(surface, resolution);
                EditorUtility.SetDirty(surface);
                return surface;
            }

            var mesh = Mantle("Mantle", 16);
            var simplified = Mantle("MantleMid", 8);
            var silhouette = Mantle("MantleFar", 5);

            var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "/Membrane.shader");
            var coat = AssetDatabase.LoadAssetAtPath<Material>(Folder + "/Membrane.mat");
            if (coat == null)
            {
                coat = new Material(shader);
                AssetDatabase.CreateAsset(coat, Folder + "/Membrane.mat");
            }
            coat.shader = shader;
            coat.SetColor("_Ink", Palette.GetColor(PaletteToken.UnitInkOutline));
            coat.SetColor("_Graphite", Palette.GetColor(PaletteToken.CoastShade));
            coat.SetColor("_Silver", Palette.GetColor(PaletteToken.CoastRim));
            coat.SetColor("_Sun", Palette.GetColor(PaletteToken.CoastSun));
            coat.SetColor("_Nucleus", Palette.GetColor(PaletteToken.AmalgamNucleus));
            coat.SetVector("_SeatColor", Palette.ToFloat4(Palette.GetColor(PaletteToken.SeatA1)));
            EditorUtility.SetDirty(coat);
            AssetDatabase.SaveAssets();

            var root = new GameObject("311");
            try
            {
                var mantle = new GameObject("Mantle");
                mantle.transform.SetParent(root.transform, false);
                var filter = mantle.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                var skin = mantle.AddComponent<MeshRenderer>();
                skin.sharedMaterial = coat;
                skin.shadowCastingMode = ShadowCastingMode.Off;
                var guard = root.AddComponent<LobeGuard>();
                guard.UnitId = 311;
                guard.Details = new[]
                {
                    new UnitAppearance.DetailPart { Filter = filter, Simplified = simplified, Silhouette = silhouette }
                };
                guard.SeatRegions = new Renderer[] { skin };
                guard.MotionAmplitude = .28f;
                guard.EffectOrigin = new GameObject("Spore").transform;
                guard.EffectOrigin.SetParent(mantle.transform, false);
                guard.VisualBounds = mesh.bounds;
                guard.Pose(new UnitMotion { GroundNormal = Vector3.up });
                PrefabUtility.SaveAsPrefabAsset(root, Folder + "/Resources/UnitAppearances/311.prefab");
            }
            finally { Object.DestroyImmediate(root); }
        }

        // Compact kernels describe a single membrane. The crest rolls back on each side
        // of the crown. Five unequal pools taper to a low scalloped contact line.
        private static readonly (Vector3 Center, Vector3 Radius)[] Tissue =
        {
            (new(0, .34f, -.13f), new(.79f, .52f, 1.10f)),
            (new(0, .74f, .33f), new(.71f, .76f, .80f)),
            (new(.04f, .88f, .63f), new(.55f, .50f, .55f)),
            (new(.09f, .62f, -.41f), new(.50f, .52f, .57f)),

            (new(-.42f, .69f, -.11f), new(.32f, .44f, .50f)),
            (new(-.56f, 1.05f, -.37f), new(.26f, .42f, .34f)),
            (new(-.56f, 1.34f, -.68f), new(.24f, .23f, .47f)),
            (new(-.45f, 1.10f, -1.02f), new(.19f, .28f, .33f)),
            (new(-.38f, .72f, -1.07f), new(.22f, .23f, .36f)),

            (new(.42f, .67f, .02f), new(.32f, .45f, .53f)),
            (new(.56f, 1.03f, -.25f), new(.26f, .37f, .38f)),
            (new(.62f, 1.20f, -.61f), new(.23f, .23f, .47f)),
            (new(.59f, .92f, -.96f), new(.18f, .25f, .35f)),
            (new(.44f, .57f, -.98f), new(.23f, .24f, .38f)),

            (new(.02f, .17f, .87f), new(.39f, .28f, .51f)),
            (new(.07f, .08f, 1.38f), new(.21f, .15f, .36f)),
            (new(-.67f, .16f, .41f), new(.38f, .27f, .34f)),
            (new(-1.06f, .08f, .58f), new(.31f, .16f, .20f)),
            (new(.71f, .17f, .34f), new(.35f, .29f, .32f)),
            (new(1.06f, .09f, .43f), new(.29f, .16f, .21f)),
            (new(-.60f, .17f, -.79f), new(.38f, .26f, .43f)),
            (new(-.83f, .08f, -1.21f), new(.21f, .17f, .38f)),
            (new(.53f, .15f, -.86f), new(.35f, .25f, .47f)),
            (new(.59f, .07f, -1.37f), new(.23f, .16f, .33f))
        };

        private static float Density(Vector3 p)
        {
            float d = -1;
            foreach (var (center, radius) in Tissue)
            {
                var q = p - center;
                var r = new Vector3(q.x / radius.x, q.y / radius.y, q.z / radius.z);
                float v = Mathf.Max(0, 2 - r.sqrMagnitude);
                d += v * v * v;
            }
            return d;
        }

        private static Vector3 Gradient(Vector3 p)
        {
            const float h = .01f;
            float Outward(Vector3 axis) => Density(p - h * axis) - Density(p + h * axis);
            return new Vector3(Outward(Vector3.right), Outward(Vector3.up), Outward(Vector3.forward)).normalized;
        }

        // Surface nets. Average the edge crossings in each cell, then connect its
        // vertex with its three already visited neighbours around each grid edge.
        private static void Sculpt(Mesh mesh, int resolution)
        {
            int width = Mathf.CeilToInt(3.5f * resolution) + 1, height = Mathf.CeilToInt(2.75f * resolution) + 1,
                depth = Mathf.CeilToInt(4.25f * resolution) + 1;
            float step = 1f / resolution;
            var origin = new Vector3(-1.75f, -.625f, -2.125f);
            var field = new float[width * height * depth];
            var index = new int[field.Length];
            int[] stride = { 1, width, width * height };
            var points = new List<Vector3>();
            var normals = new List<Vector3>();
            var faces = new List<int>();

            for (int z = 0; z < depth; z++)
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
                field[x + width * (y + height * z)] = Density(origin + new Vector3(x, y, z) * step);

            var corners = new Vector3[8];
            var offsets = new int[8];
            for (int i = 0; i < 8; i++)
            {
                int x = i & 1, y = (i >> 1) & 1, z = i >> 2;
                corners[i] = new Vector3(x, y, z);
                offsets[i] = x + width * (y + height * z);
            }

            for (int z = 0; z < depth - 1; z++)
            for (int y = 0; y < height - 1; y++)
            for (int x = 0; x < width - 1; x++)
            {
                int cell = x + width * (y + height * z);
                int count = 0;
                Vector3 sum = default;
                for (int i = 0; i < 8; i++)
                for (int axis = 1; axis <= 4; axis <<= 1)
                {
                    if ((i & axis) != 0) continue;
                    float a = field[cell + offsets[i]], b = field[cell + offsets[i | axis]];
                    if ((a > 0) == (b > 0)) continue;
                    sum += Vector3.Lerp(corners[i], corners[i | axis], a / (a - b));
                    count++;
                }
                if (count == 0) continue;
                Vector3 p = origin + (new Vector3(x, y, z) + sum / count) * step;
                normals.Add(Gradient(p));
                p.y = Mathf.Max(0, p.y) - 1;
                int here = index[cell] = points.Count;
                points.Add(p);

                bool inside = field[cell] > 0;
                for (int axis = 0; axis < 3; axis++)
                {
                    if (inside == (field[cell + stride[axis]] > 0)) continue;
                    int u = stride[(axis + 1) % 3], v = stride[(axis + 2) % 3];
                    int left = index[cell - u], down = index[cell - v], diagonal = index[cell - u - v];
                    faces.Add(here); faces.Add(inside ? left : down); faces.Add(diagonal);
                    faces.Add(here); faces.Add(diagonal); faces.Add(inside ? down : left);
                }
            }
            mesh.Clear();
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetTriangles(faces, 0);
            // Includes GPU movement and the rise of the contact plane on ramps.
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(4, 5, 4.8f));
        }
    }
}

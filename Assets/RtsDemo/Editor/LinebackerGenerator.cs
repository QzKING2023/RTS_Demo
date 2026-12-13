using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Editor
{
    public static partial class LinebackerGenerator
    {
        private const string Folder = "Assets/RtsDemo/Presentation/Linebacker";
        private const string Resources = Folder + "/Resources/UnitAppearances";

        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas Linebacker")]
        public static void Generate()
        {
            if (!AssetDatabase.IsValidFolder(Folder + "/Resources"))
                AssetDatabase.CreateFolder(Folder, "Resources");
            if (!AssetDatabase.IsValidFolder(Resources))
                AssetDatabase.CreateFolder(Folder + "/Resources", "UnitAppearances");

            var root = new GameObject("111");
            try
            {
                var finish = Finish();
                var model = root.AddComponent<LinebackerAppearance>();
                model.UnitId = 111;
                model.MotionAmplitude = 1;
                model.VisualBounds = new Bounds(Vector3.zero, new Vector3(5, 4, 5));
                model.Tracks = Part(root.transform, Tracks(), "Tracks");
                model.Hull = Part(model.Tracks, Hull(), "Hull");
                model.Turret = Part(model.Hull, Turret(), "Turret");
                var rail = Rail();
                model.Port = Part(model.Turret, rail, "Port");
                model.Starboard = Part(model.Turret, rail, "Starboard");
                var sole = new Press();
                foreach (float x in new[] { -.77f, .77f })
                    sole.Plate(x, Ink, Mark.Plain, Mark.Plain, Mark.Plain,
                        (-1, .205f, -.9f, .91f, .05f), (-.48f, .23f, -1.08f, 1.11f, .075f));
                var tracks = sole.Build("Treads");
                var railPress = new Press();
                railPress.Plate(0, Dark, Mark.Rail, Mark.Rail, Mark.End,
                    (-.045f, .12f, .44f, 1.97f, .04f), (.195f, .12f, .44f, 1.97f, .04f));
                var simpleRail = railPress.Build("Beam");
                model.Details = new[]
                {
                    Detail(model.Tracks, tracks, null),
                    Detail(model.Hull, Body(false), Body(true)),
                    Detail(model.Turret, Crown(false), Crown(true)),
                    Detail(model.Port, simpleRail, simpleRail),
                    Detail(model.Starboard, simpleRail, simpleRail)
                };
                model.PortTip = Marker(model.Port);
                model.StarboardTip = Marker(model.Starboard);
                model.MovingParts = new[] { model.Tracks, model.Hull, model.Turret, model.Port, model.Starboard };
                model.SeatRegions = root.GetComponentsInChildren<Renderer>();
                model.Pose(new UnitMotion { GroundNormal = Vector3.up });
                PrefabUtility.SaveAsPrefabAsset(root, Resources + "/111.prefab");
                AssetDatabase.SaveAssets();

                int triangles = 0;
                foreach (var part in root.GetComponentsInChildren<MeshFilter>())
                    triangles += part.sharedMesh.triangles.Length / 3;
                Debug.Log($"Linebacker generated with {triangles} triangles.");

                Transform Marker(Transform parent)
                {
                    var marker = new GameObject(parent.name + " marker").transform;
                    marker.SetParent(parent, false);
                    marker.localPosition = new Vector3(0, .085f, 1.97f);
                    return marker;
                }

                Transform Part(Transform parent, Mesh mesh, string name)
                {
                    var part = new GameObject(name);
                    part.transform.SetParent(parent, false);
                    part.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = part.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = finish;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    return part.transform;
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        private static Color Ink => Tint(PaletteToken.UnitInkOutline);
        private static Color Dark => Tint(PaletteToken.AtlasHullBase);
        private static Color Steel => Tint(PaletteToken.WreckageNeutral);
        private static Color Panel => Color.Lerp(Dark, Steel, .52f);
        private static Color Enamel => Color.Lerp(Tint(PaletteToken.CoastRim), Tint(PaletteToken.TurretHighlight), .54f);

        private static UnitAppearance.DetailPart Detail(Transform part, Mesh simple, Mesh silhouette) =>
            new() { Filter = part.GetComponent<MeshFilter>(), Simplified = simple, Silhouette = silhouette,
                OmitSilhouette = silhouette == null };

        private static Mesh Body(bool silhouette)
        {
            var mesh = new Press();
            mesh.Plate(0, silhouette ? Dark : Panel, Mark.Glacis, Mark.Plain, Mark.Tail,
                (silhouette ? -1 : -.8f, .96f, -1.1f, 1.2f, .17f), (-.3f, 1, -1.04f, 1.03f, .15f));
            foreach (float x in new[] { -.79f, .79f })
            {
                if (!silhouette)
                    mesh.Plate(x, Steel, Mark.Intake, Mark.Skirt, Mark.Headlight,
                        (-.8f, .26f, -1.14f, 1.24f, .09f), (-.31f, .26f, -1.08f, 1.04f, .08f));
                mesh.Plate(x, Enamel, Mark.Shoulder, Mark.Shoulder, Mark.Plain,
                    (-.68f, .28f, .02f, 1.13f, .08f), (-.235f, .23f, .06f, .99f, .06f));
            }
            return mesh.Build(silhouette ? "BodyFar" : "BodyMid");
        }

        private static Mesh Crown(bool silhouette)
        {
            var mesh = new Press();
            mesh.Plate(0, Panel, silhouette ? Mark.Roof : Mark.Plain, Mark.SideStripe, Mark.Brow,
                (-.22f, .56f, -.72f, .72f, .15f), (silhouette ? .41f : .3f, .49f, -.65f, .52f, .11f));
            if (!silhouette)
                mesh.Plate(0, Enamel, Mark.Roof, Mark.Plain, Mark.Plain,
                    (.29f, .49f, -.65f, .52f, .13f), (.41f, .44f, -.61f, .46f, .096f));
            return mesh.Build(silhouette ? "CrownFar" : "CrownMid");
        }

        private static Mesh Tracks()
        {
            var mesh = new Press();
            mesh.Plate(0, Dark, Mark.Plain, Mark.Plain, Mark.Tail,
                (-.9f, .58f, -.83f, .89f, .1f), (-.56f, .64f, -1, .99f, .08f));
            foreach (var x in new[] { -.77f, .77f })
            {
                mesh.Plate(x, Ink, Mark.Plain, Mark.Plain, Mark.Plain,
                    (-1, .205f, -.88f, .91f, .05f), (-.82f, .226f, -1.08f, 1.11f, .075f),
                    (-.48f, .226f, -1.08f, 1.11f, .075f));
                mesh.Plate(x, Dark, Mark.Plain, Mark.Clasp, Mark.Plain,
                    (-.89f, .23f, -.95f, .96f, .05f), (-.84f, .248f, -1, 1.03f, .05f),
                    (-.71f, .248f, -1, 1.03f, .05f));
            }
            return mesh.Build("Tracks");
        }

        private static Mesh Hull()
        {
            var mesh = new Press();
            mesh.Plate(0, Panel, Mark.Glacis, Mark.Plain, Mark.Tail,
                (-.76f, .59f, -1.01f, .88f, .08f), (-.5f, .64f, -1.1f, 1.08f, .11f),
                (-.32f, .59f, -1.03f, .86f, .09f));
            mesh.Plate(0, Ink, Mark.Plain, Mark.Plain, Mark.Plain,
                (-.34f, .54f, -.94f, .46f, .19f), (-.15f, .54f, -.94f, .46f, .19f));
            // Raised strakes bracket the centre channel on the sloping front deck.
            foreach (var x in new[] { -.373f, .373f })
                mesh.Plate(x, Dark, Mark.Plain, Mark.Plain, Mark.Plain,
                    (-.36f, .08f, .361f, .874f, .032f), (-.279f, .061f, .412f, .795f, .025f));
            foreach (var x in new[] { -.79f, .79f })
            {
                // Recessed inner spine visible between the split skirts.
                mesh.Plate(x, Dark, Mark.Plain, Mark.Vent, Mark.Headlight,
                    (-.79f, .219f, -1.11f, 1.14f, .069f), (-.65f, .24f, -1.18f, 1.21f, .09f),
                    (-.38f, .24f, -1.12f, 1.03f, .09f));
                mesh.Plate(x, Panel, Mark.Intake, Mark.Skirt, Mark.Plain,
                    (-.78f, .264f, -1.08f, -.29f, .066f), (-.4f, .281f, -1.16f, -.1f, .084f),
                    (-.31f, .249f, -1.11f, -.08f, .074f));
                mesh.Plate(x, Steel, Mark.Plain, Mark.Plain, Mark.Headlight,
                    (-.75f, .249f, -.014f, 1.2f, .1f), (-.59f, .264f, -.014f, 1.24f, .092f),
                    (-.33f, .264f, .052f, 1.04f, .078f));
                mesh.Plate(x, Enamel, Mark.Shoulder, Mark.Shoulder, Mark.Plain,
                    (-.7f, .268f, .085f, .85f, .067f), (-.376f, .282f, .013f, 1.025f, .081f),
                    (-.3f, .276f, .006f, 1.045f, .081f), (-.235f, .228f, .057f, .989f, .054f));
            }
            return mesh.Build("Hull");
        }

        private static Mesh Turret()
        {
            var mesh = new Press();
            mesh.Plate(0, Panel, Mark.Plain, Mark.SideStripe, Mark.Brow,
                (-.225f, .49f, -.69f, .65f, .147f), (-.088f, .563f, -.72f, .73f, .13f),
                (.15f, .562f, -.71f, .62f, .145f), (.217f, .513f, -.655f, .524f, .102f));
            mesh.Plate(0, Ink, Mark.Plain, Mark.Plain, Mark.Plain,
                (.2f, .48f, -.64f, .498f, .095f), (.301f, .48f, -.64f, .498f, .095f));
            mesh.Plate(0, Enamel, Mark.Roof, Mark.Plain, Mark.Plain,
                (.284f, .493f, -.653f, .512f, .128f), (.358f, .493f, -.653f, .512f, .128f),
                (.409f, .441f, -.611f, .465f, .096f));
            mesh.Plate(.184f, Dark, Mark.Plain, Mark.Plain, Mark.Plain,
                (.408f, .178f, -.535f, -.252f, .05f), (.451f, .178f, -.535f, -.252f, .05f));
            mesh.Plate(.184f, Steel, Mark.Cap, Mark.Plain, Mark.Plain,
                (.45f, .164f, -.536f, -.254f, .045f), (.526f, .149f, -.511f, -.269f, .032f));
            return mesh.Build("Turret");
        }

        private static Mesh Rail()
        {
            var mesh = new Press();
            const float x = 0;
            mesh.Plate(x, Ink, Mark.Plain, Mark.Plain, Mark.Plain,
                (-.048f, .114f, .443f, 1.107f, .043f), (.112f, .135f, .443f, 1.135f, .048f),
                (.195f, .089f, .443f, 1.125f, .036f));
            mesh.Plate(x, Tint(PaletteToken.CoastStone), Mark.Plain, Mark.Plain, Mark.Plain,
                (.009f, .058f, .92f, 1.79f, .024f), (.061f, .086f, .92f, 1.79f, .024f),
                (.12f, .086f, .92f, 1.79f, .024f), (.161f, .05f, .92f, 1.79f, .024f));
            mesh.Plate(x, Dark, Mark.Rail, Mark.Rail, Mark.End,
                (-.045f, .104f, 1.59f, 1.944f, .036f), (.003f, .132f, 1.57f, 1.97f, .05f),
                (.173f, .132f, 1.57f, 1.97f, .05f), (.215f, .097f, 1.6f, 1.94f, .035f));
            return mesh.Build("Rail");
        }

        // Loft clipped rectangular sections in ascending Y. Split seams for flat normals.
        private sealed class Press
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Color32> colors = new();
            private readonly List<Vector3> uv = new();
            private readonly List<int> indices = new();

            public void Plate(float x, Color paint, Mark top, Mark side, Mark nose,
                params (float y, float half, float back, float front, float cut)[] layers)
            {
                var ring = new Vector3[layers.Length, 8];
                var limits = new Bounds(new Vector3(x, layers[0].y, layers[0].back), Vector3.zero);
                for (int k = 0; k < layers.Length; k++)
                {
                    var (y, half, back, front, cut) = layers[k];
                    float left = x - half, right = x + half;
                    ring[k, 0] = new Vector3(left + cut, y, back);
                    ring[k, 1] = new Vector3(left, y, back + cut);
                    ring[k, 2] = new Vector3(left, y, front - cut);
                    ring[k, 3] = new Vector3(left + cut, y, front);
                    ring[k, 4] = new Vector3(right - cut, y, front);
                    ring[k, 5] = new Vector3(right, y, front - cut);
                    ring[k, 6] = new Vector3(right, y, back + cut);
                    ring[k, 7] = new Vector3(right - cut, y, back);
                    limits.Encapsulate(new Vector3(left, y, back));
                    limits.Encapsulate(new Vector3(right, y, front));
                }

                for (int k = 1; k < layers.Length; ++k)
                for (int i = 0; i < 8; ++i)
                {
                    int j = (i + 1) % 8;
                    var mark = i switch
                    {
                        1 or 5 => side,
                        3 => nose,
                        7 when side == Mark.SideStripe => Mark.Vent,
                        _ => Mark.Plain
                    };
                    float bevel = k == layers.Length - 1 && layers[k].half < layers[k - 1].half ? .53f : 0;
                    Fan(mark, bevel, ring[k - 1, i], ring[k - 1, j], ring[k, j], ring[k, i]);
                }
                var lower = new Vector3[8];
                var upper = new Vector3[8];
                for (int i = 0; i < 8; ++i)
                {
                    lower[7 - i] = ring[0, i];
                    upper[i] = ring[layers.Length - 1, i];
                }
                Fan(Mark.Plain, 0, lower);
                Fan(top, 0, upper);

                void Fan(Mark mark, float bevel, params Vector3[] face)
                {
                    int start = vertices.Count;
                    foreach (var point in face)
                    {
                        var p = point - limits.min;
                        float u = p.x / limits.size.x, v = p.z / limits.size.z;
                        if (mark != Mark.Shoulder && mark != Mark.Rail && face.Length == 4)
                        {
                            // Forward and rear faces use X. The sides use Z.
                            if (Mathf.Approximately(face[0].x, face[1].x)) u = v;
                            v = p.y / limits.size.y;
                        }
                        vertices.Add(point);
                        uv.Add(Stencil(mark, u, v, bevel));
                        colors.Add(paint);
                    }
                    for (int k = 2; k < face.Length; k++)
                    {
                        indices.Add(start);
                        indices.Add(start + k - 1);
                        indices.Add(start + k);
                    }
                }
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uv);
                mesh.SetTriangles(indices, 0);
                mesh.RecalculateNormals();
                return GeneratedUnitAsset.Save(mesh, Folder + "/" + name + ".asset");
            }
        }
    }
}

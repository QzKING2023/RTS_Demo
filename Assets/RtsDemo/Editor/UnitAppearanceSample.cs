using RtsDemo.Core;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    // An opt-in example. Only prefabs under Resources/UnitAppearances ship as match defaults.
    public static class UnitAppearanceSample
    {
        private const string Folder = "Assets/RtsDemo/Editor/Samples";

        [MenuItem("RTS Demo/Unit Art/Rebuild opt-in sample")]
        public static void Generate()
        {
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets/RtsDemo/Editor", "Samples");

            var mesh = new Mesh { name = "Seat kite" };
            mesh.vertices = new[] { Vector3.up, Vector3.right, Vector3.forward, Vector3.left, Vector3.back, Vector3.down };
            mesh.triangles = new[] { 0,2,1, 0,3,2, 0,4,3, 0,1,4, 5,1,2, 5,2,3, 5,3,4, 5,4,1 };
            var ink = Palette.GetColor(PaletteToken.UnitInkOutline);
            mesh.colors32 = new[] { ink, ink, ink, ink, ink, ink };
            mesh.uv = new[] { Vector2.right, Vector2.right, Vector2.right, Vector2.right, Vector2.zero, Vector2.zero };
            mesh.RecalculateNormals();
            AssetDatabase.CreateAsset(mesh, Folder + "/SeatKite.asset");
            var root = new GameObject("Sample111");
            try
            {
                var pivot = new GameObject("Kite").transform;
                pivot.SetParent(root.transform, false);
                pivot.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var region = pivot.gameObject.AddComponent<MeshRenderer>();
                region.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/RtsDemo/Presentation/UnitDotsUnlit.mat");
                var origin = new GameObject("Effect origin").transform;
                origin.SetParent(pivot, false);
                origin.localPosition = Vector3.forward;
                var appearance = root.AddComponent<UnitAppearance>();
                appearance.UnitId = 111;
                appearance.SeatRegions = new Renderer[] { region };
                appearance.MovingParts = new[] { pivot };
                appearance.EffectOrigin = origin;
                appearance.MotionAmplitude = .12f;
                // The pivot turns inside the unit sphere and can recoil and rise together.
                var bounds = mesh.bounds;
                bounds.Expand(new Vector3(0, 1, 1) * (2 * appearance.MotionAmplitude));
                appearance.VisualBounds = bounds;
                PrefabUtility.SaveAsPrefabAsset(root, Folder + "/Sample111.prefab");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }
    }
}

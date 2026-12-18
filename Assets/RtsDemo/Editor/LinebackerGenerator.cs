using System;
using System.Linq;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    public static partial class LinebackerGenerator
    {
        private const string Folder = "Assets/RtsDemo/Presentation/Linebacker";
        private const string Resources = Folder + "/Resources/UnitAppearances";
        private const string Model = Folder + "/Linebacker.fbx";

        // Rebind the editable Blender export. The game and the preview both use this prefab.
        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas Linebacker")]
        public static void Generate()
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath(Model);
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = false;
            importer.importCameras = importer.importLights = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            // SpectatorPicking intersects the actual visible triangles at all three levels.
            importer.isReadable = true;
            importer.SaveAndReimport();
            var meshes = AssetDatabase.LoadAllAssetsAtPath(Model).OfType<Mesh>().ToDictionary(m => m.name);
            if (meshes.Count != 12) throw new InvalidOperationException(string.Join(", ", meshes.Keys));

            var root = new GameObject("111");
            try
            {
                var finish = Finish();
                var model = root.AddComponent<LinebackerAppearance>();
                model.UnitId = 111;
                model.MotionAmplitude = 1;
                model.VisualBounds = new Bounds(Vector3.zero, new Vector3(5, 4, 5));
                model.Tracks = Part(root.transform, "Tracks");
                model.Hull = Part(model.Tracks, "Hull");
                model.Turret = Part(model.Hull, "Turret");
                model.Slide = Part(model.Turret, "Slide");
                model.EffectOrigin = new GameObject("EffectOrigin").transform;
                model.EffectOrigin.SetParent(model.Slide, false);
                model.EffectOrigin.localPosition = new Vector3(0, .195f, 2.003f);
                model.MovingParts = new[] { model.Tracks, model.Hull, model.Turret, model.Slide };
                model.SeatRegions = root.GetComponentsInChildren<Renderer>();
                model.Details = model.MovingParts.Select(t => new UnitAppearance.DetailPart
                {
                    Filter = t.GetComponent<MeshFilter>(),
                    Simplified = meshes[t.name + "_1"],
                    Silhouette = meshes[t.name + "_2"]
                }).ToArray();
                model.Pose(new UnitMotion { GroundNormal = Vector3.up });
                for (int level = 0; level < 3; level++)
                {
                    var tracks = meshes["Tracks_" + level].bounds;
                    var slide = meshes["Slide_" + level].bounds;
                    if (Mathf.Abs(tracks.min.y + 1) > .001f || Mathf.Abs(slide.max.z - 2) > .005f)
                        throw new InvalidOperationException($"Check FBX axes and units. Tracks {tracks}, Slide {slide}");
                    var triangles = model.MovingParts.Sum(t => meshes[t.name + "_" + level].GetIndexCount(0) / 3);
                    Debug.Log($"Linebacker LOD{level} · {triangles} triangles");
                }
                PrefabUtility.SaveAsPrefabAsset(root, Resources + "/111.prefab", out bool saved);
                if (!saved) throw new InvalidOperationException("Could not save 111");
                AssetDatabase.SaveAssets();

                Transform Part(Transform parent, string name)
                {
                    var part = new GameObject(name);
                    part.transform.SetParent(parent, false);
                    part.AddComponent<MeshFilter>().sharedMesh = meshes[name + "_0"];
                    var renderer = part.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = finish;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    return part.transform;
                }
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}

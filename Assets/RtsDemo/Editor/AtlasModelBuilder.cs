using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    // One material and one readable mesh per rigid part and detail level.
    internal static class AtlasModelBuilder
    {
        private const string Art = "Assets/RtsDemo/Presentation/";

        // Rig JSON is shared by the M1b and M1c workshops. Positions are local to their FBX pivots.
#pragma warning disable CS0649
        [Serializable] internal class Rig { public int id, cells; public Part[] parts; }
        [Serializable] internal class Part { public string name, parent; public Point[] sockets; }
        [Serializable] internal class Point
        {
            public string name;
            public float[] point;
            public Vector3 Local => new(point[0], point[1], point[2]);
        }
#pragma warning restore CS0649

        internal static Rig ReadRig(string name, int id)
        {
            var rig = JsonUtility.FromJson<Rig>(File.ReadAllText($"{Art}{name}/{name}Rig.json"));
            if (rig.id != id || rig.parts.Select(p => p.name).Distinct().Count() != rig.parts.Length)
                throw new InvalidDataException(name);
            return rig;
        }

        internal static Transform Socket(Transform parent, string name, Vector3 local)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = local;
            return t;
        }

        internal static (Dictionary<string, Mesh> meshes, Dictionary<string, Vector3> origins, Material finish)
            Import(string name)
        {
            var folder = Art + name;
            var file = folder + "/" + name + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(file);
            if (importer == null) throw new InvalidOperationException("Missing " + file);
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = importer.importCameras = importer.importLights = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.isReadable = true; // Required for spectator ray tests at all detail levels.
            importer.SaveAndReimport();
            var meshes = AssetDatabase.LoadAllAssetsAtPath(file).OfType<Mesh>().ToDictionary(m => m.name);
            var original = AssetDatabase.LoadAssetAtPath<GameObject>(file);
            var origins = original.GetComponentsInChildren<MeshFilter>()
                .ToDictionary(f => f.sharedMesh.name, f => f.transform.position);

            var ao = LinebackerGenerator.ImportOcclusion(folder + "/" + name + "AO.png");
            var material = new Material(AssetDatabase.LoadAssetAtPath<Material>(Art + "Linebacker/Atlas.mat"));
            material.SetTexture("_Occlusion", ao);
            var finish = GeneratedUnitAsset.Save(material, folder + "/Atlas.mat");
            return (meshes, origins, finish);
        }

        internal static void Create<T>(ushort id, string name, bool study, Bounds bounds,
            Action<T, Func<Transform, string, Transform>> bind, Action<T> complete = null, string variant = null)
            where T : UnitAppearance
        {
            var (meshes, origins, finish) = Import(name);
            string folder = Art + name;
            string resources = folder + "/Resources";
            string collection = variant != null ? "AtlasVariants" : study ? "UnitArtStudies" : "UnitAppearances";
            EnsureFolder(folder, "Resources");
            EnsureFolder(resources, collection);
            var root = new GameObject(variant ?? id.ToString());
            var parts = new List<Transform>();
            try
            {
                var model = root.AddComponent<T>();
                model.UnitId = id;
                model.MotionAmplitude = 1;
                model.VisualBounds = bounds;
                bind(model, Add);
                if (parts.Count * 3 != meshes.Count) throw new InvalidOperationException("Unbound meshes: " + name);
                model.MovingParts = parts.ToArray();
                model.SeatRegions = root.GetComponentsInChildren<Renderer>();
                model.Details = parts.Select(part => new UnitAppearance.DetailPart
                {
                    Filter = part.GetComponent<MeshFilter>(),
                    Simplified = meshes[part.name + "_1"],
                    Silhouette = meshes[part.name + "_2"]
                }).ToArray();
                model.Pose(new UnitMotion { GroundNormal = Vector3.up });
                for (int level = 0; level < 3; level++)
                {
                    var triangles = 0L;
                    float contact = float.MaxValue;
                    foreach (var t in parts)
                    {
                        string key = t.name + "_" + level;
                        var mesh = meshes[key];
                        if (mesh.subMeshCount != 1 || !mesh.isReadable || mesh.uv2.Length != mesh.vertexCount ||
                            (origins[key] - t.position).sqrMagnitude > .000001f)
                            throw new InvalidOperationException("Invalid export " + name + "/" + key);
                        contact = Mathf.Min(contact, t.position.y + mesh.bounds.min.y);
                        triangles += mesh.GetIndexCount(0) / 3;
                    }
                    if (Mathf.Abs(contact + 1) > .002f) throw new InvalidOperationException($"Ground {name} {contact}");
                    Debug.Log($"Atlas / {name} LOD{level} / {triangles} triangles / sole {contact}");
                }

                complete?.Invoke(model);
                PrefabUtility.SaveAsPrefabAsset(root, $"{resources}/{collection}/{root.name}.prefab", out bool saved);
                if (!saved) throw new InvalidOperationException("Saving " + id);

                Transform Add(Transform parent, string key)
                {
                    var t = Socket(parent, key, Vector3.zero);
                    t.position = origins[key + "_0"];
                    t.gameObject.AddComponent<MeshFilter>().sharedMesh = meshes[key + "_0"];
                    var renderer = t.gameObject.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = finish;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    parts.Add(t);
                    Debug.Log($"Atlas pivot {id} {key} {t.position:F4}");
                    return t;
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        internal static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }
    }
}

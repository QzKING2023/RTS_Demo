// This file is compiled in the disposable project copy ONLY, inside RtsDemo.Editor.
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Study = RtsDemo.Presentation.AtlasMobileStudyAppearance;

namespace RtsDemo.Editor
{
    public static class DccProbe
    {
        const string Art = "Assets/RtsDemo/Presentation/";
        static readonly Vector3 Hinge = new(0, -.84f, -.76f);
        const float Tolerance = .0002f;
        [Serializable] class PathResult
        {
            public string path, problem;
            public int meshes, animationClips, clipSamples, poseSamples, replaySamples;
            public float floor, width, height, axisX, clipTipError, poseTipError, replayTipError;
            public Vector3 pivot;
            public bool channels, bound;
        }
        [Serializable] class Clearance
        {
            public int id;
            public float radius, width, centeredWidth, height, length, front, rear, widthAtFive;
            public float sweptWidth, sweptHeight, sweptLength, sweptFront, sweptRear;
        }
        [Serializable] class Report
        {
            public string editor = Application.unityVersion;
            public List<PathResult> routes = new();
            public List<Clearance> products = new();
            public List<Clearance> designScale = new();
        }

        static void Require(bool ok, string message)
        {
            if (!ok) throw new InvalidDataException(message);
        }

        public static void Run()
        {
            var dir = Environment.GetEnvironmentVariable("RTS_PROBE");
            if (string.IsNullOrWhiteSpace(dir) || !File.Exists(Path.Combine(Directory.GetCurrentDirectory(), ".atlas-probe")))
                throw new InvalidOperationException("Run only inside the disposable project copy");
            var report = new Report();
            foreach (var (id, radius) in new (int, float)[] {
                (111,.6f), (113,.6f), (123,.6f), (124,.6f), (102,.85f), (115,.9f), (116,.75f)
            }) report.products.Add(Measure(id, radius, dir));
            foreach (var datum in report.products)
                report.designScale.Add(Measure(datum.id, datum.id switch {
                    113 => .4f, 123 => .65f, 124 => .55f, _ => datum.radius
                }));
            foreach (var path in new[] {"Blender", "Max", "MaxZ", "MaxMaya", "MaxBaked"})
            {
                var result = new PathResult { path = path };
                report.routes.Add(result);
                try { Validate(path, (ushort)(65000 + report.routes.Count), result); }
                catch (Exception ex) { result.problem = ex.Message; Debug.Log("Probe " + path + " | " + ex); }
            }
            File.WriteAllText(Path.Combine(dir, "Unity.json"), JsonUtility.ToJson(report, true));
        }

        static Clearance Measure(int id, float radius, string exportDir = null)
        {
            string dir = (id == 111 || id == 113) ? "UnitAppearances" : "UnitArtStudies";
            var prefab = Resources.Load<GameObject>($"{dir}/{id}");
            Require(prefab, $"Missing {id}");
            var root = Object.Instantiate(prefab);
            try
            {
                var unit = root.GetComponent<UnitAppearance>();
                Require(unit.UnitId == id && unit.Details.Length != 0, $"Unexpected binding for {id}");
                if (unit is Study s) Require(Math.Abs(s.StudyRadius - radius) < .0001f, $"Radius {id}");
                unit.Pose(new UnitMotion { GroundNormal = Vector3.up });
                Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
                float widthAtFive = 0;
                float angle = 5 * Mathf.Deg2Rad;
                var points = new HashSet<Vector3>();
                using var data = exportDir == null ? null : new BinaryWriter(
                    File.Create(Path.Combine(exportDir, $"{id}.mesh")));
                foreach (var part in unit.Details)
                {
                    var m = root.transform.worldToLocalMatrix * part.Filter.transform.localToWorldMatrix;
                    foreach (var mesh in new[] {part.Filter.sharedMesh, part.Simplified, part.Silhouette})
                    {
                        Require(mesh && mesh.isReadable, $"No readable LOD for {id}");
                        var vertices = mesh.vertices.Select(p => m.MultiplyPoint3x4(p)).ToArray();
                        if (data != null)
                        {
                            // The clearance page uses every LOD for dimensions and LOD0 for its drawing.
                            data.Write(mesh == part.Filter.sharedMesh);
                            data.Write(vertices.Length);
                            foreach (var p in vertices) { data.Write(p.x); data.Write(p.y); data.Write(p.z); }
                            if (mesh == part.Filter.sharedMesh)
                            {
                                var uv = mesh.uv2;
                                var faces = mesh.triangles;
                                data.Write(faces.Length / 3);
                                for (int i = 0; i < faces.Length; i += 3)
                                {
                                    data.Write(faces[i]); data.Write(faces[i+1]); data.Write(faces[i+2]);
                                    data.Write((byte)Mathf.FloorToInt(uv[faces[i]].x * 16));
                                }
                            }
                        }
                        foreach (var vertex in vertices)
                        {
                            var v = vertex * radius;
                            points.Add(v);
                            min = Vector3.Min(min, v);
                            max = Vector3.Max(max, v);
                            float extent = Mathf.Abs(v.x) * Mathf.Cos(angle) + Mathf.Abs(v.z) * Mathf.Sin(angle);
                            widthAtFive = Mathf.Max(widthAtFive, 2 * extent);
                        }
                    }
                }
                Require(Math.Abs(min.y + radius) < .004f, $"Ground {id} {min.y}");
                var envelope = new Clearance { id = id, radius = radius, width = max.x - min.x,
                    centeredWidth = 2 * Mathf.Max(-min.x, max.x), height = max.y - min.y,
                    length = max.z - min.z, front = max.z, rear = -min.z, widthAtFive = widthAtFive };
                // A proposed envelope in a level rectangular opening, with its bottom at the lowest point.
                // Sample discrete rigid attitudes, not simulated motion, suspension or hull contacts.
                for (int yaw = -5; yaw <= 5; ++yaw)
                for (int pitch = -8; pitch <= 8; ++pitch)
                {
                    var pose = Matrix4x4.Rotate(Quaternion.Euler(pitch,yaw,0));
                    Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                    foreach (var p in points)
                    {
                        var v = pose.MultiplyVector(p);
                        lo = Vector3.Min(lo, v);
                        hi = Vector3.Max(hi, v);
                    }
                    envelope.sweptWidth = Mathf.Max(envelope.sweptWidth, 2*Mathf.Max(hi.x,-lo.x));
                    envelope.sweptHeight = Mathf.Max(envelope.sweptHeight, hi.y-lo.y);
                    envelope.sweptLength = Mathf.Max(envelope.sweptLength, hi.z-lo.z);
                    envelope.sweptFront = Mathf.Max(envelope.sweptFront, hi.z);
                    envelope.sweptRear = Mathf.Max(envelope.sweptRear, -lo.z);
                }
                return envelope;
            }
            finally { Object.DestroyImmediate(root); }
        }

        static void Validate(string path, ushort id, PathResult result)
        {
            string name = "Probe" + path;
            string file = $"{Art}{name}/{name}.fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(file);
            importer.isReadable = true;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.None;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.importAnimation = path == "MaxMaya";
            importer.bakeAxisConversion = path == "MaxZ";
            if (importer.importAnimation)
            {
                importer.animationType = ModelImporterAnimationType.Generic;
                importer.animationCompression = ModelImporterAnimationCompression.Off;
            }
            importer.SaveAndReimport();
            var imported = AssetDatabase.LoadAssetAtPath<GameObject>(file);
            var filters = imported.GetComponentsInChildren<MeshFilter>();
            var gate = filters.Single(f => f.name == "Gate_0");
            var bed = filters.Single(f => f.name == "Bed_0");
            result.meshes = filters.Length;
            result.pivot = gate.transform.position;
            result.axisX = Mathf.DeltaAngle(0, gate.transform.eulerAngles.x);
            result.floor = bed.sharedMesh.bounds.min.y + bed.transform.position.y;
            result.width = gate.sharedMesh.bounds.size.x;
            result.height = gate.sharedMesh.bounds.size.y;
            result.channels = filters.All(f => CheckMesh(f.sharedMesh, f.name));
            var curve = path == "MaxMaya" ? ValidateClip(file, imported, result) : null;
            Require(result.meshes == 6 && result.channels, "Invalid mesh names, normals or UV channels");
            Require(Vector3.Distance(result.pivot, Hinge) < Tolerance, "Incorrect hinge position");
            Require(Mathf.Abs(result.width - 1.24f) < Tolerance &&
                    Mathf.Abs(result.height - .72f) < Tolerance && Mathf.Abs(result.floor + 1) < Tolerance,
                    "Mesh-local axes or units incompatible with AtlasModelBuilder");
            Require(filters.All(f => Quaternion.Angle(f.transform.rotation, Quaternion.identity) < .01f &&
                (f.transform.lossyScale - Vector3.one).magnitude < Tolerance), "Unbaked transform");
            // The only lamp is off-centre at the nose. A reflection would otherwise pass the box tests.
            var verts = bed.sharedMesh.vertices;
            var finish = bed.sharedMesh.uv2;
            var lamp = verts.Where((v,i) => Mathf.FloorToInt(finish[i].x*16) == 10).ToList();
            Require(lamp.Count != 0 && Mathf.Abs(lamp.Min(v => v.x) + .55f) < Tolerance &&
                Mathf.Abs(lamp.Max(v => v.z) - .66f) < Tolerance, "Lamp axes or swatch mismatch");

            AtlasModelBuilder.Create<Study>(id, name, true, new Bounds(Vector3.zero, 4*Vector3.one),
                (model, add) =>
                {
                    var frame = add(model.transform, "Bed");
                    var door = add(frame, "Gate");
                    model.Gestures = new[] { new Study.Gesture { Part = door,
                        Channel = Study.Curve.Stroke, Rotation = new Vector3(-75,0,0),
                        Rest = door.localPosition } };
                    model.Soles = Array.Empty<Transform>();
                    model.EffectOrigin = AtlasModelBuilder.Socket(door, "Tip", .72f * Vector3.up);
                });
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"{Art}{name}/Resources/UnitArtStudies/{id}.prefab");
            var instance = Object.Instantiate(prefab);
            try
            {
                var study = instance.GetComponent<Study>();
                // Repeat, interrupt, reverse, close again. Same input must give the same pose.
                foreach (var lod in new[] {UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2})
                foreach (float phase in new[] {0f,.25f,.5f,.5f,.125f,.75f,.25f,0f})
                {
                    study.Preview(phase, lod);
                    float angle = -37.5f * (1 - Mathf.Cos(phase * 2*Mathf.PI));
                    float error = Vector3.Distance(study.EffectOrigin.position, Tip(angle));
                    result.poseTipError = Mathf.Max(result.poseTipError, error);
                    result.poseSamples++;
                    Require(error < Tolerance, "Pose / LOD mismatch");
                }
                // A single, non-wrapping, one-axis curve only. No root motion or Animator.
                if (curve != null)
                {
                    var door = study.EffectOrigin.parent;
                    foreach (var lod in new[] {UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2})
                    {
                        study.Preview(0, lod);
                        for (int i = 0; i <= 60; ++i)
                        {
                            door.localRotation = Quaternion.Euler(curve.Evaluate(i / 60f), 0, 0);
                            float error = Vector3.Distance(study.EffectOrigin.position, Tip(-2.5f*Mathf.Min(i,60-i)));
                            result.replayTipError = Mathf.Max(result.replayTipError, error);
                            result.replaySamples++;
                            Require(error < Tolerance, "Curve / prefab mismatch");
                        }
                    }
                }
                result.animationClips = AssetDatabase.LoadAllAssetsAtPath(file).OfType<AnimationClip>()
                    .Count(c => !c.name.StartsWith("__preview__"));
                Require(result.animationClips == 0, "Study should have disabled animation import");
                result.bound = true;
            }
            finally { Object.DestroyImmediate(instance); }
        }

        static Vector3 Tip(float angle) => Hinge + Quaternion.Euler(angle,0,0) * (.72f * Vector3.up);

        static AnimationCurve ValidateClip(string file, GameObject imported, PathResult result)
        {
            var clip = AssetDatabase.LoadAllAssetsAtPath(file).OfType<AnimationClip>()
                .Single(c => !c.name.StartsWith("__preview__"));
            Require(Mathf.Abs(clip.length-1) < .001f, $"Clip length {clip.length}");
            var go = Object.Instantiate(imported);
            var curve = new AnimationCurve();
            try
            {
                var gate = go.GetComponentsInChildren<MeshFilter>().Single(f => f.name == "Gate_0");
                for (int i = 0; i <= 30; i++)
                {
                    clip.SampleAnimation(go, i/30f);
                    curve.AddKey(i/30f, Mathf.DeltaAngle(0, gate.transform.localEulerAngles.x));
                    float angle = -5*Mathf.Min(i,30-i);
                    float error = Vector3.Distance(gate.transform.TransformPoint(.72f*Vector3.up), Tip(angle));
                    result.clipTipError = Mathf.Max(result.clipTipError, error);
                    result.clipSamples++;
                }
                Require(result.clipTipError < Tolerance, "Clip does not move the tip as designed");
                for (int i = 0; i < curve.length; ++i)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                }
                return curve;
            }
            finally { Object.DestroyImmediate(go); }
        }

        static bool CheckMesh(Mesh mesh, string name)
        {
            if (mesh.name != name || mesh.subMeshCount != 1 || mesh.uv.Length != mesh.vertexCount ||
                mesh.uv2.Length != mesh.vertexCount || mesh.normals.Length != mesh.vertexCount) return false;
            if (mesh.normals.Any(n => Mathf.Abs(n.sqrMagnitude - 1) > .002f)) return false;
            if (!mesh.uv.Any(uv => uv.x > .99f) || !mesh.uv.Any(uv => uv.y > .99f)) return false;
            string slots = string.Join(",", mesh.uv2.Select(p => Mathf.FloorToInt(p.x * 16)).Distinct().OrderBy(x => x));
            string expected = name.StartsWith("Gate") ? (name.EndsWith("_0") ? "4,7" : "7")
                                                     : (name.EndsWith("_0") ? "2,10" : "2");
            return slots == expected && mesh.uv2.All(uv => Mathf.Abs(uv.y-(name.EndsWith("_0")?1:0)) < Tolerance);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Editor.AtlasModelBuilder;
using Study = RtsDemo.Presentation.AtlasVesselStudyAppearance;

namespace RtsDemo.Editor
{
    public static class AtlasVesselGenerator
    {
#pragma warning disable CS0649
        [Serializable] private class Manifest { public Review review; public Section[] parts; }
        [Serializable] private class Section { public string name, parent; public Anchor[] sockets; }
        [Serializable] private class Anchor { public string name; public float[] point, forward; }
        [Serializable] private class Review
        {
            public float radius, depth, waterline, height, draft, length, width, parkScale;
            public string design, revision, model;
            public int tier, parked;
            public Drive[] gestures;
        }
        [Serializable] private class Drive { public string part, axis; public float amount; public float[] limits; }
#pragma warning restore CS0649

        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas mobile batch 3 studies")]
        public static void Generate()
        {
            GenerateSurface();
            GenerateSubmerged();
        }

        public static void GenerateSurface()
        {
            Build(114, "Cutter");
            Build(117, "Depthguard");
            Build(142, "Bulwark");
            Build(143, "Mariner");
            Build(144, "Harbormaster");
            Build(119, "Ironclad");
            AssetDatabase.SaveAssets();
        }

        public static void GenerateCutter()
        {
            Build(114, "Cutter");
            AssetDatabase.SaveAssets();
        }

        public static void GenerateSubmerged()
        {
            Build(104, "Sounder");
            Build(120, "Undertow");
            AssetDatabase.SaveAssets();
        }

        static void Build(ushort id, string name)
        {
            var rig = ReadRig(name, id);
            var data = JsonUtility.FromJson<Manifest>(File.ReadAllText(
                $"Assets/RtsDemo/Presentation/{name}/{name}Rig.json"));
            var r = data.review;
            if (r.model != name || rig.cells != 0 || r.tier is < 1 or > 3 ||
                r.radius <= 0 || r.height <= 0 || r.width <= 0 || r.width >= r.length ||
                r.revision == null || !r.revision.StartsWith(r.design + "-p", StringComparison.Ordinal))
                throw new InvalidDataException($"Invalid study dimensions for {name}.");
            Create<Study>(id, name, true, default, (model, add) =>
            {
                model.ModelName = name;
                model.Tier = r.tier;
                model.DesignVersion = r.design;
                model.FinishVersion = r.revision;
                model.StudyRadius = r.radius;
                model.Height = r.height;
                model.Length = r.length;
                model.Beam = r.width;
                model.Draft = r.draft;
                model.Datum = r.waterline;
                model.Depth = r.depth;
                model.ParkedAircraft = r.parked;
                model.ParkScale = r.parkScale;
                var pivots = new Dictionary<string, Transform> { [""] = model.transform };
                var points = new Dictionary<string, Transform>();
                foreach (var section in data.parts)
                {
                    var t = add(pivots[section.parent], section.name);
                    pivots.Add(section.name, t);
                    foreach (var s in section.sockets)
                    {
                        var socket = Socket(t, s.name, Vector(s.point));
                        var axis = Vector(s.forward).normalized;
                        if (axis.sqrMagnitude < .99f) throw new InvalidDataException(s.name);
                        socket.localRotation = Quaternion.LookRotation(axis,
                            Mathf.Abs(axis.y) > .999f ? Vector3.forward : Vector3.up);
                        points.Add(s.name, socket);
                    }
                }
                model.Sockets = points.Values.ToArray();
                model.Bow = points["Bow"];
                model.Stern = points["Stern"];
                model.Center = points["Center"];
                model.Keel = points["Keel"];
                model.Wreck = points["Wreck"];
                model.BridgeEye = points.GetValueOrDefault("BridgeEye");
                model.Launch = points.GetValueOrDefault("Launch");
                model.Approach = points.GetValueOrDefault("Approach");
                model.Stop = points.GetValueOrDefault("Stop");
                model.EffectOrigin = model.Sockets.FirstOrDefault(t =>
                    t.name.Contains("Muzzle") || t.name.StartsWith("Tube.", StringComparison.Ordinal)) ?? model.Launch;
                model.Gestures = r.gestures.Select(d => Bind(d, pivots[d.part])).ToArray();
                if (model.Gestures.Length != data.parts.Length - 1 ||
                    model.Gestures.Select(g => g.Part).Distinct().Count() != model.Gestures.Length ||
                    model.Bow.position.z < model.Stern.position.z || Mathf.Abs(model.Keel.position.y + 1) > .001f ||
                    (r.parked != 0 && (!model.Stop || !model.Launch || !model.Approach)))
                    throw new InvalidDataException("Vessel assembly failed for " + name);
            }, Envelope);
        }

        static Vector3 Vector(float[] v) => new(v[0], v[1], v[2]);

        // The rig stores signed angles and normalized offsets already mapped to Unity axes.
        static Study.Gesture Bind(Drive d, Transform t)
        {
            if (d.limits.Length != 2 || d.amount < d.limits[0] - .0001f || d.amount > d.limits[1] + .0001f)
                throw new InvalidDataException(d.part + " outside verified travel.");
            var direction = d.axis switch
            {
                "X" or "linearX" => Vector3.right,
                "Y" or "linearY" => Vector3.up,
                "Z" or "linearZ" => Vector3.forward,
                _ => throw new InvalidDataException(d.axis)
            };
            var g = new Study.Gesture { Part = t, Rest = t.localPosition };
            if (d.axis.StartsWith("linear", StringComparison.Ordinal)) g.Offset = direction * d.amount;
            else g.Rotation = direction * d.amount;
            return g;
        }

        static void Envelope(Study model)
        {
            var bounds = new Bounds();
            for (int i = 0; i <= 64; i++)
            {
                model.Preview(i / 64f, UnitDetail.Lod0);
                foreach (var part in model.Details)
                {
                    var matrix = part.Filter.transform.localToWorldMatrix;
                    Include(part.Filter.sharedMesh.bounds);
                    Include(part.Simplified.bounds);
                    Include(part.Silhouette.bounds);
                    void Include(Bounds b)
                    {
                        for (int k = 0; k < 8; k++)
                            bounds.Encapsulate(matrix.MultiplyPoint3x4(new Vector3(
                                (k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y,
                                (k & 4) == 0 ? b.min.z : b.max.z)));
                    }
                }
            }
            model.Preview(0, UnitDetail.Lod0);
            bounds.Expand(.06f);
            model.VisualBounds = bounds;
        }
    }
}

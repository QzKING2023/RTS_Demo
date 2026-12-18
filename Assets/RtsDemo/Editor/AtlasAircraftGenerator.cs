using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Editor.AtlasModelBuilder;
using Study = RtsDemo.Presentation.AtlasAircraftStudyAppearance;

namespace RtsDemo.Editor
{
    public static class AtlasAircraftGenerator
    {
#pragma warning disable CS0649
        [Serializable] private class Review
        {
            public float radius, height;
            public int tier, revision;
            public string band;
            public Drive[] gestures;
        }
        [Serializable] private class Drive { public string part, axis, curve; public float amount; }
#pragma warning restore CS0649

        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas mobile batch 2 studies")]
        public static void Generate() => GenerateStudies(false);

        // Keep the reviewed bomber files intact when rebuilding the five revised families.
        public static void GenerateRedesign() => GenerateStudies(true);

        private static void GenerateStudies(bool redesignOnly)
        {
            (ushort id, string name)[] studies =
            {
                (105, "Picket"), (131, "Lancer"), (137, "Rapier"),
                (128, "Kestrel"), (132, "Harrier"), (138, "Albatross"),
                (129, "Porter"), (133, "Hauler"), (139, "Overland"),
                (130, "Swift"), (134, "Watcher"), (121, "Osprey"),
                (135, "Shrike"), (140, "Goshawk"), (136, "Petrel"), (141, "Cormorant")
            };
            if (redesignOnly) studies = studies.Where(s => s.id is not (128 or 132 or 138)).ToArray();
            foreach (var (id, name) in studies)
            {
                var rig = ReadRig(name, id);
                var review = JsonUtility.FromJson<Review>(File.ReadAllText(
                    $"Assets/RtsDemo/Presentation/{name}/{name}Rig.json"));
                if (rig.cells != 0 || review.radius <= 0 || review.height <= 0 || review.tier is < 1 or > 3 ||
                    review.revision < 1 || review.band is not ("low" or "high"))
                    throw new InvalidDataException("Invalid aircraft dimensions for " + name);
                Create<Study>(id, name, true, default, (model, add) =>
                {
                    model.ModelName = name;
                    model.Tier = review.tier;
                    model.Revision = review.revision;
                    model.High = review.band == "high";
                    model.StudyRadius = review.radius;
                    model.DesignHeight = review.height;
                    var pivots = new Dictionary<string, Transform> { [""] = model.transform };
                    var points = new Dictionary<string, Transform>();
                    foreach (var part in rig.parts)
                    {
                        var t = add(pivots[part.parent], part.name);
                        pivots.Add(part.name, t);
                        foreach (var s in part.sockets)
                            points.Add(s.name, Socket(t, s.name, s.Local));
                    }
                    model.Center = points["Center"];
                    model.Keel = points["Keel"];
                    model.Wreck = points["Wreck"];
                    model.Sight = points.GetValueOrDefault("Sight");
                    model.Radar = pivots.GetValueOrDefault("Radar");
                    if (pivots.TryGetValue("Indicator", out var lamp)) model.Indicator = lamp.GetComponent<Renderer>();
                    model.Muzzles = All("Muzzle");
                    model.Releases = All("Release");
                    model.Transfers = All("Transfer");
                    model.Hooks = All("HookEnd");
                    model.Feet = All("Foot");
                    model.EffectOrigin = model.Muzzles.Concat(model.Releases).FirstOrDefault();
                    if (model.Transfers.Length != model.Hooks.Length || (model.Transfers.Length > 0 && model.Feet.Length != 4)
                        || (model.EffectOrigin == null) != (id is 130 or 134 or 121 or 129))
                        throw new InvalidDataException("Missing or unexpected aircraft sockets for " + name);
                    model.Gestures = review.gestures.Select(d => Bind(d, pivots[d.part])).ToArray();
                    if (model.Gestures.Length == 0 || model.Gestures.Select(g => g.Part).Distinct().Count() != model.Gestures.Length)
                        throw new InvalidDataException("Invalid gesture set for " + name);

                    Transform[] All(string prefix) => points.Values.Where(p => p.name.StartsWith(prefix,
                        StringComparison.Ordinal)).OrderBy(p => p.name, StringComparer.Ordinal).ToArray();
                }, SetEnvelope);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"Atlas mobile batch 2 | {studies.Length} isolated aircraft studies");
        }

        private static Study.Gesture Bind(Drive drive, Transform part)
        {
            // The FBX map (-x,z,-y) reflects positions and reverses rotational handedness.
            var axis = drive.axis switch
            {
                "X" => Vector3.right, "Y" => Vector3.forward, "Z" => Vector3.down,
                "Slide" or "Across" or "Down" => Vector3.zero,
                _ => throw new InvalidDataException("Unexpected axis " + drive.axis)
            };
            var offset = drive.axis switch
            {
                "Slide" => Vector3.back, "Across" => Vector3.left, "Down" => Vector3.down,
                _ => Vector3.zero
            };
            return new Study.Gesture
            {
                Part = part, Rest = part.localPosition, Channel = Enum.Parse<Study.Curve>(drive.curve),
                Rotation = axis * drive.amount, Offset = offset * drive.amount
            };
        }

        private static void SetEnvelope(Study model)
        {
            // Include the travel of the doors, hoists and payloads as well as the airframe.
            var bounds = new Bounds();
            for (int i = 0; i < 128; i++)
            {
                model.Preview(i / 128f, UnitDetail.Lod0);
                foreach (var detail in model.Details)
                {
                    var matrix = detail.Filter.transform.localToWorldMatrix;
                    Include(matrix, detail.Filter.sharedMesh.bounds);
                    Include(matrix, detail.Simplified.bounds);
                    Include(matrix, detail.Silhouette.bounds);
                }
            }
            model.Preview(0, UnitDetail.Lod0);
            bounds.Expand(.08f);
            model.VisualBounds = bounds;

            void Include(Matrix4x4 matrix, Bounds b)
            {
                for (int i = 0; i < 8; i++)
                    bounds.Encapsulate(matrix.MultiplyPoint3x4(new Vector3(
                        (i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y,
                        (i & 4) == 0 ? b.min.z : b.max.z)));
            }
        }
    }
}

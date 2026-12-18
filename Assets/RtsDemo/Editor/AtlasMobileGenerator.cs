using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Editor.AtlasModelBuilder;
using Study = RtsDemo.Presentation.AtlasMobileStudyAppearance;

namespace RtsDemo.Editor
{
    public static class AtlasMobileGenerator
    {
        private static readonly (ushort id, string name)[] Studies =
        {
            (102, "Bastion"), (115, "Hammer"), (116, "Flakguard"), (118, "Taskmaster"),
            (125, "Vanguard"), (126, "Anvil"), (127, "Canopy"), (168, "EngineerT2"), (169, "EngineerT3")
        };

#pragma warning disable CS0649
        [Serializable] private class Review { public float radius; public int tier; public Drive[] gestures; }
        [Serializable] private class Drive { public string part, axis, curve; public float amount, angle; }
#pragma warning restore CS0649

        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas mobile batch 1 studies")]
        public static void Generate() => GenerateModels(Studies);

        public static void GenerateRevision() =>
            GenerateModels(Studies.Where(s => s.id is 115 or 116 or 118 or 126 or 127).ToArray());

        public static void GeneratePair() =>
            GenerateModels(Studies.Where(s => s.id is 116 or 118).ToArray());

        private static void GenerateModels((ushort id, string name)[] records)
        {
            foreach (var (id, name) in records)
            {
                var rig = ReadRig(name, id);
                var review = JsonUtility.FromJson<Review>(File.ReadAllText(
                    $"Assets/RtsDemo/Presentation/{name}/{name}Rig.json"));
                if (rig.cells != 0 || review.radius <= 0 || review.tier is not (2 or 3))
                    throw new InvalidDataException("Invalid study dimensions for " + name);
                Create<Study>(id, name, true, default, (model, add) =>
                {
                    model.ModelName = name;
                    model.Tier = review.tier;
                    model.StudyRadius = review.radius;
                    var mounts = new Dictionary<string, Transform> { [""] = model.transform };
                    var points = new List<Transform>();
                    var soles = new List<Transform>();
                    foreach (var part in rig.parts)
                    {
                        var t = add(mounts[part.parent], part.name);
                        mounts.Add(part.name, t);
                        foreach (var socket in part.sockets)
                        {
                            var point = Socket(t, socket.name, socket.Local);
                            switch (point.name)
                            {
                                case "Ground": model.Ground = point; break;
                                case "SoleL": case "SoleR": soles.Add(point); break;
                                case "Waterline": model.Waterline = point; break;
                                case "Tool": case "ToolL": case "ToolR": case "Pulse":
                                case "PulseHigh": case "PulseLow": case "RocketHigh": case "RocketLow":
                                    points.Add(point); break;
                            }
                        }
                    }
                    if (points.Count == 0 || !model.Ground || (model.Waterline != null) != (id is 168 or 169))
                        throw new InvalidDataException("Missing study markers for " + name);
                    model.Points = points.ToArray();
                    model.Soles = soles.ToArray();
                    model.EffectOrigin = points[0];
                    model.Gestures = review.gestures.Select(d => Bind(d, mounts[d.part])).ToArray();
                    if (model.Gestures.Length == 0 || model.Gestures.Select(g => g.Part).Distinct().Count() != model.Gestures.Length)
                        throw new InvalidDataException("Invalid gesture set for " + name);
                }, SetEnvelope);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"Atlas mobile batch 1 | {records.Length} isolated studies");
        }

        private static Study.Gesture Bind(Drive drive, Transform part)
        {
            // Blender points (x,y,z) map to (-x,z,-y). The reflection also reverses rotational handedness.
            var axis = drive.axis switch
            {
                "X" => Vector3.right, "Y" => Vector3.forward, "Z" => Vector3.down,
                "Slide" or "Across" or "Down" or "Recoil" => Vector3.zero,
                _ => throw new InvalidDataException("Unexpected axis " + drive.axis)
            };
            var offset = drive.axis switch
            {
                "Slide" => Vector3.back, "Across" => Vector3.left, "Down" => Vector3.down,
                "Recoil" => Quaternion.AngleAxis(-drive.angle, Vector3.right) * Vector3.back,
                _ => Vector3.zero
            };
            return new Study.Gesture
            {
                Part = part, Rest = part.localPosition,
                Channel = Enum.Parse<Study.Curve>(drive.curve),
                Rotation = axis * drive.amount,
                Offset = offset * drive.amount
            };
        }

        private static void SetEnvelope(Study model)
        {
            // Sample all three sets of local bounds and include a small margin between samples.
            var bounds = new Bounds();
            for (int i = 0; i < 64; i++)
            {
                model.Preview(i / 64f, UnitDetail.Lod0);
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

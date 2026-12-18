using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Editor.AtlasModelBuilder;
using Study = RtsDemo.Presentation.AtlasColossusStudyAppearance;

namespace RtsDemo.Editor
{
    public static class AtlasColossusGenerator
    {
#pragma warning disable CS0649
        [Serializable] sealed class Header
        {
            public string design, revision;
            public int shoes;
            public float radius, height, straight, rollerRadius;
        }
#pragma warning restore CS0649

        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas 04 Colossus study")]
        public static void Generate()
        {
            const string name = "Colossus";
            var data = ReadRig(name, 122);
            var meta = JsonUtility.FromJson<Header>(File.ReadAllText("Assets/RtsDemo/Presentation/Colossus/ColossusRig.json"));
            if (data.parts.Length != 40 || meta.shoes != 44 || meta.radius != 4 || meta.height != 5.72f ||
                meta.straight != 4.08f || meta.rollerRadius != .575f)
                throw new InvalidDataException("Unexpected Colossus rig");
            Create<Study>(122, name, true, new Bounds(Vector3.zero, new Vector3(2.95f, 2.01f, 4.32f)), (model, add) =>
            {
                model.DesignVersion = meta.design;
                model.FinishVersion = meta.revision;
                model.StudyRadius = meta.radius;
                model.Height = meta.height;
                var pivots = new Dictionary<string, Transform> { [""] = model.transform };
                var points = new Dictionary<string, Transform>();
                foreach (var part in data.parts)
                {
                    var current = add(pivots[part.parent], part.name);
                    pivots.Add(part.name, current);
                    foreach (var point in part.sockets)
                        points.Add(point.name, Socket(current, point.name, point.Local));
                }
                model.Sockets = points.Values.ToArray();
                model.Ground = points["Ground"];
                model.Wreck = points["Wreck"];
                model.BayOrigin = points["BayOrigin"];
                model.Exit = points["Exit"];
                model.Crown = points["Crown"];
                model.FrontLeft = Gun("FL");
                model.FrontRight = Gun("FR");
                model.RearLeft = Gun("RL");
                model.RearRight = Gun("RR");
                model.LeftAA = AA("L");
                model.RightAA = AA("R");
                model.EffectOrigin = model.FrontLeft.Muzzles[1];
                model.Ramp = pivots["Ramp"];
                model.Hatch = pivots["Hatch"];
                model.LeafL = pivots["LeafL"];
                model.LeafR = pivots["LeafR"];
                model.Crane = pivots["Crane"];
                model.Parked = model.Crane.localPosition;
                model.LeftClosed = model.LeafL.localPosition;
                model.RightClosed = model.LeafR.localPosition;
                model.ToolL = pivots["ToolL"];
                model.ToolR = pivots["ToolR"];
                model.WristL = pivots["WristL"];
                model.WristR = pivots["WristR"];
                model.Tracks = new[] { "FL", "FR", "RL", "RR" }.Select(s =>
                    pivots["Tread" + s].GetComponent<MeshFilter>()).ToArray();

                Study.Mount Gun(string key) => new()
                {
                    Ring = pivots["Ring" + key], Trunnion = pivots["Pitch" + key],
                    Slide = pivots["Bore" + key], Rest = pivots["Bore" + key].localPosition,
                    Muzzles = Enumerable.Range(1, 3).Select(i => points["Muzzle" + key + i]).ToArray()
                };
                Study.Mount AA(string key) => new()
                {
                    Ring = pivots["AA" + key], Trunnion = pivots["Flak" + key],
                    Slide = pivots["Auto" + key + 1], OtherSlide = pivots["Auto" + key + 2],
                    Rest = pivots["Auto" + key + 1].localPosition, OtherRest = pivots["Auto" + key + 2].localPosition,
                    Muzzles = Enumerable.Range(1, 2).Select(i => points["MuzzleAA" + key + i]).ToArray()
                };
            }, model =>
            {
                if (model.Sockets.Length != 32 || model.Details.Length != 40)
                    throw new InvalidDataException("Missing Colossus links");
                foreach (var part in model.Details.Where(d => d.Filter.name.StartsWith("Tread", StringComparison.Ordinal)))
                    foreach (var mesh in new[] {part.Filter.sharedMesh, part.Simplified})
                        if (mesh.uv3.Length != mesh.vertexCount ||
                            mesh.uv3.Select(uv => Mathf.FloorToInt(64 * uv.x)).Distinct().Count() != 44)
                            throw new InvalidDataException("Track channel missing from " + mesh.name);
            });
            AssetDatabase.SaveAssets();
        }
    }
}

using System.Collections.Generic;
using System.IO;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Editor.AtlasModelBuilder;

namespace RtsDemo.Editor
{
    public static class AtlasStrategicGenerator
    {
        private static readonly (ushort id, string name, int cells)[] Studies =
        {
            (160, "LongRangeT2", 3), (161, "LongRangeT3", 5),
            (162, "MissileSilo", 3), (163, "StrategicSilo", 5),
            (164, "MissileDefenseT2", 2), (165, "MissileDefenseT3", 3),
            (166, "ShieldGeneratorT2", 2), (167, "ShieldGeneratorT3", 3)
        };

        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas strategic studies")]
        public static void Generate()
        {
            foreach (var (id, name, cells) in Studies)
            {
                var rig = ReadRig(name, id);
                if (rig.cells != cells) throw new InvalidDataException("Unexpected footprint for " + name);
                Create<AtlasStrategicAppearance>(id, name, true, default, (model, add) =>
                {
                    model.SiteCells = rig.cells;
                    var mounts = new Dictionary<string, Transform> { [""] = model.transform };
                    foreach (var part in rig.parts)
                    {
                        var t = add(mounts[part.parent], part.name);
                        mounts.Add(part.name, t);
                        foreach (var point in part.sockets)
                        {
                            var marker = Socket(t, point.name, point.Local);
                            if (point.name == "Crest") model.EffectOrigin = marker;
                        }
                        switch (part.name)
                        {
                            case "Foundation": model.Foundation = t; break;
                            case "Upper": model.Upper = t; break;
                            case "Beacon": model.Beacon = t; break;
                            case "Crown": model.Crown = t; break;
                            case "Spine": model.Spine = t; break;
                            case "West": model.West = new AtlasStructureAppearance.Slide(t); break;
                            case "East": model.East = new AtlasStructureAppearance.Slide(t); break;
                            case "Lantern": model.Lantern = new AtlasStructureAppearance.Slide(t); break;
                            case "Halo": model.Halo = t; break;
                            default: throw new InvalidDataException(name + " / " + part.name);
                        }
                    }
                    bool complete = id switch
                    {
                        160 or 161 => model.Crown && model.Spine && model.Spine.parent == model.Crown,
                        162 or 163 => model.West.Part && model.East.Part && model.West.Rest.x > model.East.Rest.x,
                        164 or 165 => model.Lantern.Part,
                        166 or 167 => model.Halo,
                        _ => false
                    };
                    if (!complete || !model.EffectOrigin || !model.Foundation || !model.Upper || !model.Beacon)
                        throw new InvalidDataException("Missing or invalid art binding for " + name);
                }, SetEnvelope);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Atlas M1d | 8 studies, 160 through 167");
        }

        private static void SetEnvelope(AtlasStrategicAppearance model)
        {
            float top = 0;
            foreach (var p in model.Details)
            {
                float y = p.Filter.transform.position.y;
                top = Mathf.Max(top, y + Mathf.Max(p.Filter.sharedMesh.bounds.max.y,
                    Mathf.Max(p.Simplified.bounds.max.y, p.Silhouette.bounds.max.y)));
            }
            // Padding includes the authored gesture and the common collapse pose.
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(-1.12f, -1.09f, -1.12f),
                new Vector3(1.12f, top + (model.Spine ? .3f : .19f), 1.12f));
            model.VisualBounds = bounds;
        }
    }
}

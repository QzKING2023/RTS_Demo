using System;
using System.Collections.Generic;
using System.IO;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Editor.AtlasModelBuilder;

namespace RtsDemo.Editor
{
    public static class AtlasDefenseGenerator
    {
        private static readonly string[] Families =
            { "PointDefense", "AirDefense", "TorpedoTower", "RadarStation", "SonarStation" };

        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas defense studies")]
        public static void Generate()
        {
            for (ushort id = 145; id <= 159; id++)
            {
                string name = Families[(id - 145) / 3] + "T" + AtlasDefenseAppearance.FixedTier(id);
                Bind(id, name);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("Atlas M1c | 15 studies, 145 through 159");
        }

        private static void Bind(ushort id, string name)
        {
            var rig = ReadRig(name, id);
            Create<AtlasDefenseAppearance>(id, name, true, default, (model, add) =>
            {
                model.SiteCells = rig.cells;
                var mounts = new Dictionary<string, Transform> { [""] = model.transform };
                foreach (var p in rig.parts)
                {
                    var t = add(mounts[p.parent], p.name);
                    mounts.Add(p.name, t);
                    foreach (var point in p.sockets)
                    {
                        var marker = Socket(t, point.name, point.Local);
                        if (point.name == "Waterline") model.Waterline = marker;
                        if (point.name is "Accent" or "Crest1" or "West1" or "Glow")
                            model.EffectOrigin = marker;
                    }
                    switch (p.name)
                    {
                        case "Foundation": model.Foundation = t; break;
                        case "Upper": model.Upper = t; break;
                        case "Crown": model.Crown = t; break;
                        case "Leaf": model.Leaf = t; break;
                        case "Band": model.Band = t; break;
                        case "Beacon": model.Beacon = t; break;
                        case "Cap": model.Cap = new AtlasStructureAppearance.Slide(t); break;
                        default: throw new InvalidDataException(name + " / " + p.name);
                    }
                }
                if (model.EffectOrigin == null || model.Foundation == null || model.Upper == null ||
                    (model.Beacon != null) != AtlasDefenseAppearance.IsStation(id) ||
                    (model.Waterline != null) != AtlasDefenseAppearance.IsMarine(id) ||
                    (model.Waterline && model.Waterline.parent != model.Foundation))
                    throw new InvalidDataException("Missing or invalid rig marker for " + name);
            }, SetEnvelope);
        }

        private static void SetEnvelope(AtlasDefenseAppearance model)
        {
            float top = 0;
            foreach (var p in model.Details)
            {
                float y = p.Filter.transform.position.y;
                top = Mathf.Max(top, y + Mathf.Max(p.Filter.sharedMesh.bounds.max.y,
                    Mathf.Max(p.Simplified.bounds.max.y, p.Silhouette.bounds.max.y)));
            }
            // Room for the articulated tips, the sliding cover and the common damage pose.
            top += model.Leaf ? .34f : model.Cap.Part ? .18f : .09f;
            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(-1.11f, -1.06f, -1.11f), new Vector3(1.11f, top, 1.11f));
            model.VisualBounds = bounds;
        }
    }
}

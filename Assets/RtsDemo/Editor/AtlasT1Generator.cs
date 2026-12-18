using System;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Editor.AtlasModelBuilder;

namespace RtsDemo.Editor
{
    // Rebuilds game assets from the committed FBX and AO exports. No Blender dependency.
    public static class AtlasT1Generator
    {
        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas T1 vehicles")]
        public static void Generate()
        {
            Create<SurveyorAppearance>(113, "Surveyor", false, (model, add) =>
            {
                model.Fore = add(model.Frame, "Fore");
                model.Aft = add(model.Frame, "Aft");
                model.Mast = add(model.Hull, "Mast");
                model.Eye = add(model.Mast, "Eye");
            });
            Create<LobberAppearance>(123, "Lobber", true, (model, add) =>
            {
                model.Yoke = add(model.Hull, "Yoke");
                model.Pod = add(model.Yoke, "Pod");
                model.EffectOrigin = Socket(model.Pod, "Pulse", Quaternion.Euler(-37, 0, 0) * Vector3.forward * 2.02f);
            });
            Create<SkipperAppearance>(124, "Skipper", true, (model, add) =>
            {
                model.Fore = add(model.Frame, "Fore");
                model.Middle = add(model.Frame, "Middle");
                model.Aft = add(model.Frame, "Aft");
                model.Crown = add(model.Hull, "Crown");
                model.Port = add(model.Crown, "Port");
                model.Starboard = add(model.Crown, "Starboard");
                var offset = Quaternion.Euler(-23, 0, 0) * Vector3.forward * 1.789f;
                model.PortLight = Socket(model.Port, "PortLight", offset);
                model.StarboardLight = Socket(model.Starboard, "StarboardLight", offset);
            });
            Create<EngineerAppearance>(106, "Engineer", false, (model, add) =>
            {
                model.Lift = add(model.Hull, "Lift");
                model.Reach = add(model.Lift, "Reach");
                model.Grab = add(model.Reach, "Grab");
                model.Left = add(model.Grab, "Left");
                model.Right = add(model.Grab, "Right");
                model.Tool = Socket(model.Grab, "Tool", Vector3.down * .406f);
            });
            AssetDatabase.SaveAssets();
        }

        private static void Create<T>(ushort id, string name, bool study, Action<T, Func<Transform, string, Transform>> bind)
            where T : AtlasVehicleAppearance
        {
            var bounds = new Bounds(Vector3.zero, new Vector3(4.25f, 4, 4.25f));
            AtlasModelBuilder.Create<T>(id, name, study, bounds, (model, add) =>
            {
                model.Frame = add(model.transform, "Frame");
                model.Hull = add(model.Frame, "Hull");
                bind(model, add);
            });
        }
    }
}

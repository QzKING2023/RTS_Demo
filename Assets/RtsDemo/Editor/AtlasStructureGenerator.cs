using System;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Editor.AtlasModelBuilder;
using Slide = RtsDemo.Presentation.AtlasStructureAppearance.Slide;

namespace RtsDemo.Editor
{
    public static class AtlasStructureGenerator
    {
        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas opening structures")]
        public static void Generate()
        {
            Structure<CoreBaseAppearance>(175, "CoreBase", 5, 1.40f, (model, add) =>
            {
                model.Bridge = add(model.Upper, "Bridge");
                model.Mast = new Slide(add(model.Bridge, "Mast"));
                model.WestDoor = new Slide(add(model.Upper, "WestDoor"));
                model.EastDoor = new Slide(add(model.Upper, "EastDoor"));
                model.Impellers = new[] { add(model.Upper, "FL"), add(model.Upper, "FR"),
                    add(model.Upper, "AL"), add(model.Upper, "AR") };
                model.Dispatch = Socket(model.Foundation, "Dispatch", new Vector3(0, .04f - 5, 4.83f) / 5);
                model.Beacon = Socket(model.Mast.Part, "Beacon", new Vector3(.011f, 1.806f, -.56f) / 5);
                foreach (var pod in model.Impellers)
                    Socket(pod, "Lift" + pod.name, Vector3.down * (1.857f / 5));
            });

            GenerateFactory();

            Structure<MassExtractorAppearance>(107, "MassExtractor", 1, 1.38f, (model, add) =>
            {
                model.Chuck = add(model.Upper, "Chuck");
                model.Ram = new Slide(add(model.Upper, "Ram"));
                model.Deposit = Socket(model.Upper, "Deposit", Vector3.up * (.01f * .915f - 1));
                Socket(model.Ram.Part, "Stroke", Vector3.up * (.48f * .915f));
            });

            Structure<GeneratorAppearance>(109, "Generator", 1, 1.92f, (model, add) =>
            {
                model.WestFan = add(model.Upper, "WestFan");
                model.EastFan = add(model.Upper, "EastFan");
                model.ExhaustL = Socket(model.WestFan, "ExhaustL", Vector3.up * .095f);
                model.ExhaustR = Socket(model.EastFan, "ExhaustR", Vector3.up * .095f);
                Socket(model.Foundation, "Bus", new Vector3(0, -.923f, .895f));
            });
            AssetDatabase.SaveAssets();
        }

        internal static void GenerateFactory()
        {
            Structure<UniversalFactoryAppearance>(108, "UniversalFactory", 3, 1.66f, (model, add) =>
            {
                model.Gantry = add(model.Upper, "Gantry");
                model.Rail = new Slide(add(model.Upper, "Rail"));
                model.Trolley = new Slide(add(model.Rail.Part, "Trolley"));
                model.Hoist = new Slide(add(model.Trolley.Part, "Hoist"));
                model.Delivery = Socket(model.Foundation, "Delivery", Vector3.up * (.369f / 3 - 1));
                model.Exit = Socket(model.Foundation, "Exit", new Vector3(0, .075f - 3, 2.921f) / 3);
                model.HoistTip = Socket(model.Hoist.Part, "HoistTip", Vector3.down * (.646f / 3));
                Socket(model.Gantry, "Module", new Vector3(-.691f, .339f, 0) / 3);
            }, AtlasExpansionGenerator.EquipFactory);
        }

        private static void Structure<T>(ushort id, string name, int cells, float height,
            Action<T, Func<Transform, string, Transform>> bind, Action<T> complete = null) where T : AtlasStructureAppearance
        {
            var bounds = new Bounds(Vector3.up * (height * .5f - 1), new Vector3(2.14f, height + .12f, 2.14f));
            Create<T>(id, name, id == 175, bounds, (model, add) =>
            {
                model.SiteCells = cells;
                model.Foundation = add(model.transform, "Foundation");
                model.Upper = add(model.Foundation, "Upper");
                bind(model, add);
            }, complete);
        }
    }
}

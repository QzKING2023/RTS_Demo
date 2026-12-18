using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using UnityEditor;
using UnityEngine;
using static RtsDemo.Editor.AtlasModelBuilder;
using Slide = RtsDemo.Presentation.AtlasStructureAppearance.Slide;
using Rotor = RtsDemo.Presentation.AtlasIndustryAppearance.Rotor;

namespace RtsDemo.Editor
{
    public static class AtlasExpansionGenerator
    {
        private const string Art = "Assets/RtsDemo/Presentation/";
        private const string Kit = Art + "AtlasRefit/Resources/AtlasRefit.asset";

        [MenuItem("RTS Demo/Unit Art/Rebuild Atlas expansion")]
        public static void Generate()
        {
            BuildLibrary();
            AtlasStructureGenerator.GenerateFactory();
            Industry(170, "GeneratorT2", TechTier.T2, 1.62f);
            Industry(171, "GeneratorT3", TechTier.T3, 1.44f);
            for (int level = 1; level <= 3; level++)
            {
                string suffix = level > 1 ? "T" + level : "";
                Industry(172, "MassStorage" + suffix, (TechTier)level, 1.06f + (level - 1) * .225f);
                Industry(173, "EnergyStorage" + suffix, (TechTier)level, 1.27f + (level - 1) * .208f);
            }
            Industry(174, "MassFabricator", TechTier.T3, 1.57f);
            AssetDatabase.SaveAssets();
            Debug.Log("Atlas M1b | bound 5 studies, 4 warehouse variants, retrofit library and 108");
        }

        private static void BuildLibrary()
        {
            const string name = "AtlasRefit";
            var rig = ReadRig(name, 0);
            var (meshes, origins, finish) = Import(name);
            if (meshes.Count != rig.parts.Length * 3) throw new InvalidDataException(name);
            var library = ScriptableObject.CreateInstance<AtlasRefitLibrary>();
            library.Finish = finish;
            library.Parts = rig.parts.Select(p =>
            {
                var origin = origins[p.name + "_0"];
                for (int i = 0; i < 3; i++)
                {
                    string key = p.name + "_" + i;
                    var mesh = meshes[key];
                    if ((origins[key] - origin).sqrMagnitude > .000001f || !mesh.isReadable ||
                        mesh.uv2.Length != mesh.vertexCount || mesh.subMeshCount != 1)
                        throw new InvalidDataException(key);
                }
                return new AtlasRefitLibrary.Fitting
                {
                    Name = p.name, Origin = origin, Near = meshes[p.name + "_0"],
                    Middle = meshes[p.name + "_1"], Far = meshes[p.name + "_2"],
                    Sockets = p.sockets.Select(s => new AtlasRefitLibrary.Socket
                        { Name = s.name, Offset = s.Local }).ToArray()
                };
            }).ToArray();
            EnsureFolder(Art + name, "Resources");
            GeneratedUnitAsset.Save(library, Kit);
        }

        internal static void EquipFactory(UniversalFactoryAppearance factory)
        {
            var library = AssetDatabase.LoadAssetAtPath<AtlasRefitLibrary>(Kit);
            if (library == null) throw new InvalidOperationException("Rebuild Atlas expansion first");
            factory.AirDeck = library.Mount(factory, "AirDeck");
            factory.Slipway = library.Mount(factory, "Slipway");
            factory.DockLift = library.Mount(factory, "DockLift");
            factory.DockSpine = library.Mount(factory, "DockSpine");
            factory.SetConfiguration(FactoryModuleKind.Land, TechTier.T1);
        }

        private static void Industry(ushort id, string name, TechTier tier, float height)
        {
            var rig = ReadRig(name, id);
            string variant = id is 172 or 173 && tier != TechTier.T1 ? $"{id}-{(int)tier}" : null;
            var bounds = new Bounds(Vector3.up * (height * .5f - 1), new Vector3(2.14f, height + .12f, 2.14f));
            Create<AtlasIndustryAppearance>(id, name, true, bounds, (model, add) =>
            {
                model.SiteCells = rig.cells;
                model.Tier = tier;
                var mounts = new Dictionary<string, Transform> { [""] = model.transform };
                var rotors = new List<Rotor>();
                foreach (var p in rig.parts)
                {
                    var t = add(mounts[p.parent], p.name);
                    mounts.Add(p.name, t);
                    foreach (var point in p.sockets) Socket(t, point.name, point.Local);
                    switch (p.name)
                    {
                        case "Foundation": model.Foundation = t; break;
                        case "Upper": model.Upper = t; break;
                        case "Contact": case "Magazine": case "Lift":
                            model.Lift = new Slide(t);
                            model.Travel = id == 174 ? .098f : .096f;
                            break;
                        case "DieL": model.Left = new Slide(t); break;
                        case "DieR": model.Right = new Slide(t); break;
                        default:
                            float speed = p.name switch
                            {
                                "Peak" or "East" or "WestFore" or "EastAft" => 92,
                                "West" or "EastFore" or "WestAft" => -92,
                                "Rotor" => -52, "Inductor" => 21, "Collet" => 36,
                                _ => throw new InvalidDataException(p.name)
                            };
                            rotors.Add(new Rotor { Part = t, DegreesPerSecond = speed });
                            break;
                    }
                }
                model.Rotors = rotors.ToArray();
            }, variant: variant);
        }
    }
}

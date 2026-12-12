using System;
using System.Collections.Generic;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Editor
{
    // One isolated, reusable scene. Each column sees exactly the same light, ground and camera.
    public sealed class UnitArtPreview : IDisposable
    {
        private readonly PreviewRenderUtility preview = new();
        private readonly BattlefieldRenderer field;
        private readonly Dictionary<ushort, UnitAppearance> models = new();
        private readonly Dictionary<ushort, UnitDefinitionAsset> definitions;
        private readonly List<Mesh> shadows = new();
        internal readonly Vector3 Ground;
        internal Camera Camera => preview.camera;
        internal float Azimuth = 145, Elevation = 23, Distance = 3.5f;
        internal const int LastTick = 89;

        public UnitArtPreview()
        {
            try
            {
                const string path = "Assets/RtsDemo/Presentation/";
                definitions = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset")
                    .Definitions.ToDictionary(d => d.UnitId);
                field = new GameObject("Daylight coast").AddComponent<BattlefieldRenderer>();
                preview.AddSingleGO(field.gameObject);
                field.SetMaterials(AssetDatabase.LoadAssetAtPath<Material>(path + "BattlefieldUnlitOpaque.mat"),
                    AssetDatabase.LoadAssetAtPath<Material>(path + "BattlefieldUnlitOverlay.mat"));
                var map = MatchLaunchConfig.CreateDefault(4).BuildMap();
                field.Build(map);
                Ground = new Vector3(144, map.Elevations.PlainsY, 50);
                Camera.gameObject.AddComponent<Skybox>().material = AssetDatabase.LoadAssetAtPath<Material>(path + "CoastSky.mat");
                Camera.backgroundColor = Palette.GetColor(PaletteToken.TerrainSeabed);
                Camera.clearFlags = CameraClearFlags.Skybox;
                Camera.allowHDR = false;
                Camera.nearClipPlane = .05f;
                Camera.farClipPlane = 450;
                Camera.fieldOfView = 40;
                var shadowMaterial = AssetDatabase.LoadAssetAtPath<Material>(path + "UnitDotsUnlit.mat");
                foreach (var prefab in UnitAppearance.LoadDefaults())
                {
                    var model = UnityEngine.Object.Instantiate(prefab);
                    preview.AddSingleGO(model.gameObject);
                    models.Add(model.UnitId, model);
                    var def = definitions[model.UnitId];
                    var shadow = UnitMeshLibrary.BuildShadow(def.Faction);
                    shadows.Add(shadow);
                    var contact = new GameObject("Contact");
                    contact.transform.SetParent(model.transform, false);
                    contact.transform.localPosition = new Vector3(.18f, (.025f - def.Space.HalfHeight) / def.Chassis.ChassisRadius, -.18f);
                    contact.AddComponent<MeshFilter>().sharedMesh = shadow;
                    contact.AddComponent<MeshRenderer>().sharedMaterial = shadowMaterial;
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            preview.Cleanup();
            foreach (var mesh in shadows) UnityEngine.Object.DestroyImmediate(mesh);
        }

        internal UnitDefinitionAsset Definition(ushort id) => definitions[id];

        public void Render(ushort id, RenderTexture target, int tick, byte seat, bool common, float motionScale = 1)
        {
            var model = models[id];
            foreach (var instance in models.Values) instance.gameObject.SetActive(instance == model);
            var def = definitions[id];
            var center = Ground + Vector3.up * def.Space.HalfHeight;
            model.transform.position = center;
            model.transform.localScale = Vector3.one * def.Chassis.ChassisRadius;
            model.SetColors(UnitSeatColor.FromSeat(seat, common).Value, new Vector4(1, 0, 0, 0));
            float amplitude = model.MotionAmplitude;
            model.MotionAmplitude *= motionScale;
            model.Pose(Sample(tick));
            field.SetMatchTime(model.Motion.Time);
            model.MotionAmplitude = amplitude;
            Camera.transform.rotation = Quaternion.Euler(Elevation, Azimuth, 0);
            Camera.transform.position = center - Camera.transform.forward * Distance;
            Camera.aspect = (float)target.width / target.height;
            RenderPipeline.SubmitRenderRequest(Camera, new RenderPipeline.StandardRequest { destination = target });
        }

        // Art study only. Scrub absolute poses without creating a World or advancing any match.
        private static UnitMotion Sample(int tick)
        {
            int shot = tick >= 51 ? 51 : tick >= 33 ? 33 : 0;
            return new UnitMotion
            {
                Tick = (uint)tick, Time = tick / (float)MatchState.TickRate, GroundNormal = Vector3.up,
                Speed = Mathf.SmoothStep(0, 1, (tick - 10) / 8f) * Mathf.SmoothStep(1, 0, (tick - 60) / 10f),
                Turn = tick is >= 18 and < 33 ? Mathf.Sin((tick - 18) * Mathf.PI / 15) : 0,
                AimDegrees = tick is >= 18 and < 60 ? 18 * Mathf.Sin((tick - 18) * Mathf.PI / 42) : 0,
                ShotNumber = tick >= 51 ? 2u : tick >= 33 ? 1u : 0u,
                ShotTick = (uint)shot, Fire = shot == 0 ? 0 : Mathf.Clamp01(1 - (tick - shot) / 5f),
                HitTick = tick >= 58 ? 58u : 0u, Hit = tick < 58 ? 0 : Mathf.Clamp01(1 - (tick - 58) / 6f),
                Death = Mathf.Clamp01((tick - 83) / 6f)
            };
        }
    }
}

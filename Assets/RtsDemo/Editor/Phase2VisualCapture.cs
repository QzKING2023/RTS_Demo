using System;
using System.IO;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using Unity.Mathematics;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    public static class Phase2VisualCapture
    {
        const string SampleSpec = "local-phase2-v-1";
        const string DaylightSpec = "local-phase2-v-2";
        const string ShadowSpec = "local-phase2-v-3";
        const string CanalSpec = "local-phase2-v-4";
        const string WaterSpec = "local-phase2-v-5";
        const string CombatSpec = "local-phase2-v-6";
        const string ProductionSpec = "local-phase2-v-7";
        const string ArtSpec = "local-phase2-art-canal";
        public static void Capture()
        {
            string spec = Environment.GetEnvironmentVariable("RTS_SPEC_ID");
            try
            {
                CaptureSpec(spec);
            }
            catch (Exception error) when (Application.isBatchMode && (spec == CombatSpec || spec == ArtSpec || spec == ProductionSpec))
            {
                // 跨帧取景不传 -quit，连场景打开或入口校验失败也必须主动退出。
                try { Debug.LogException(error); }
                finally { UnityEditor.EditorApplication.Exit(1); }
            }
        }

        static void CaptureSpec(string spec)
        {
            if (!Application.isBatchMode || (spec != SampleSpec && spec != DaylightSpec && spec != ShadowSpec &&
                spec != CanalSpec && spec != WaterSpec && spec != CombatSpec && spec != ArtSpec && spec != ProductionSpec) ||
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("RTS_SPEC_RUN")))
                throw new InvalidOperationException("请通过受管目视入口取景。");
            const string followup = "followup-20261224";
            string suffix = Environment.GetEnvironmentVariable("RTS_PHASE2_FOLLOWUP") == followup ? "-" + followup : "";
            var folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "VisualChecks", spec + suffix);
            if (!File.Exists(Path.Combine(folder, "run.json")) || Directory.GetFiles(folder, "*.png").Length != 0)
                throw new InvalidOperationException("目录未经登记或已有静帧。");
            var scene = EditorSceneManager.OpenScene(SpectatorSceneSetup.ScenePath, OpenSceneMode.Single);
            T Find<T>() where T : Component => scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>()).Single();
            var camera = Find<Camera>();
            var volume = Find<Volume>();
            var sun = Find<Light>();
            if (!camera.allowHDR || !camera.GetUniversalAdditionalCameraData().renderPostProcessing ||
                sun != RenderSettings.sun || !volume.isGlobal || !volume.sharedProfile.TryGet<Tonemapping>(out var tone)
                || tone.mode.value != TonemappingMode.AgX)
                throw new InvalidOperationException("观战场景主光或后处理配置不符。");
            var field = Find<BattlefieldRenderer>();
            if ((spec == CombatSpec || spec == ArtSpec))
            {
                Phase2CombatCapture.Run(folder, camera, sun, field);
                return;
            }
            if (spec == ProductionSpec)
            {
                if (sun.shadows == LightShadows.None || !camera.GetUniversalAdditionalCameraData().renderShadows)
                    throw new InvalidOperationException("观战相机或主光未启用阴影。");
                Phase2CombatCapture.RunFrames(new Phase2ProductionCapture().Frames(folder, camera, sun, field));
                return;
            }
            if (spec == WaterSpec)
            {
                Phase2WaterCapture.Run(folder, camera, sun, field);
                return;
            }
            if (spec == CanalSpec)
            {
                Phase2CanalCapture.Run(folder, camera, sun, field);
                return;
            }
            if (spec == SampleSpec)
            {
                Phase2SampleCapture.Run(folder, camera, volume, sun, field);
                return;
            }
            if (spec == ShadowSpec)
            {
                Phase2ShadowCapture.Run(folder, camera, volume, sun, field);
                return;
            }
            var cells = new MapCell[16 * 12];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i % 16 >= 9 ? ElevationTier.Shallows : ElevationTier.Plains);
            var map = new MapBlueprint(new int2(16, 12), 4, MapElevations.Default, MapSymmetry.MirrorZ,
                cells, Array.Empty<int2>());
            field.Build(map);
            field.SetMatchTime(2);
            var origin = new Vector3(30, map.Elevations.PlainsY, 24);
            camera.transform.rotation = Quaternion.Euler(44, 0, 0);
            camera.transform.position = origin + Vector3.up - camera.transform.forward * 35;
            camera.orthographicSize = 5.2f;
            camera.aspect = 1.6f;
            var tanks = new UnitAppearance[8];
            var prefab = Resources.Load<GameObject>("UnitAppearances/111");
            for (int i = 0; i < tanks.Length; i++)
            {
                var tank = Object.Instantiate(prefab).GetComponent<UnitAppearance>();
                tank.transform.SetPositionAndRotation(origin + new Vector3(-1.4f + 1.85f * (i % 4),
                    .6f, i < 4 ? 1.5f : -1.5f), Quaternion.Euler(0, 145, 0));
                tank.transform.localScale = Vector3.one * .6f;
                tanks[i] = tank;
            }
            var factory = Object.Instantiate(Resources.Load<GameObject>("UnitAppearances/108"))
                .GetComponent<UniversalFactoryAppearance>();
            factory.SetConfiguration(FactoryModuleKind.Land, TechTier.T1);
            factory.transform.SetPositionAndRotation(origin + new Vector3(-5, 2, 0), Quaternion.identity);
            factory.transform.localScale = Vector3.one * 2;
            factory.Pose(new UnitMotion { GroundNormal = Vector3.up, Battlefield = true });
            // An in-world alert colour reference, not a substitute for a HUD layout check.
            var warning = new GameObject("AlertDanger reference", typeof(MeshFilter), typeof(MeshRenderer));
            warning.transform.SetPositionAndRotation(origin + new Vector3(4, 1.3f, 3.7f), camera.transform.rotation);
            var marker = new Mesh { vertices = new[] { new Vector3(-.55f, -.43f, 0), new Vector3(0, .53f, 0),
                new Vector3(.55f, -.43f, 0) }, triangles = new[] { 0, 1, 2 } };
            warning.GetComponent<MeshFilter>().sharedMesh = marker;
            var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            material.SetColor("_BaseColor", Palette.GetColor(PaletteToken.AlertDanger));
            warning.GetComponent<MeshRenderer>().sharedMaterial = material;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(1600, 1000, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                foreach (var preset in new[] { Daylight.Dawn, Daylight.Noon, Daylight.Afternoon, Daylight.Dusk, Daylight.Night })
                {
                    using var sky = new SpectatorDaylight(sun, preset);
                    bool night = preset == Daylight.Night;
                    factory.SetColors(UnitSeatColor.FromSeat(0).Value, new Vector4(1, 0, 0, 0),
                        SpectatorDaylight.LampBoost(night, true, 0));
                    PositionTanks(night, true);
                    Shot(preset.ToString(), TonemappingMode.AgX);
                    if (preset == Daylight.Noon)
                    {
                        Shot("Noon-ACES", TonemappingMode.ACES);
                        Shot("Noon-Neutral", TonemappingMode.Neutral);
                        sky.UseLegacyUnitLight = true;
                        Shot("Noon-Legacy", TonemappingMode.AgX);
                    }
                    if (night)
                    {
                        PositionTanks(true, false);
                        Shot("Night-Idle", TonemappingMode.AgX);
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(image);
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(marker);
            }

            void PositionTanks(bool night, bool flash)
            {
                for (byte i = 0; i < tanks.Length; i++)
                {
                    float fire = flash && i == 7 ? 1 : 0;
                    tanks[i].SetColors(UnitSeatColor.FromSeat(i).Value, new Vector4(1, 0, 0, 0),
                        SpectatorDaylight.LampBoost(night, false, fire));
                    tanks[i].Pose(new UnitMotion { GroundNormal = Vector3.up, Battlefield = true,
                        Fire = fire, Tick = 60, ShotTick = fire > 0 ? 60u : 0u, Time = 2 });
                }
            }

            void Shot(string name, TonemappingMode mode)
            {
                SpectatorGrade.Select(volume, mode);
                SaveFrame(folder, name, camera, target, image);
            }
        }

        internal static void SaveFrame(string folder, string name, Camera camera, RenderTexture target, Texture2D image)
        {
            if (Environment.GetEnvironmentVariable("RTS_SPEC_ID") == CanalSpec &&
                Environment.GetEnvironmentVariable("RTS_PHASE2_FOLLOWUP") == "followup-20261224" &&
                name.Substring(3, 2) is not ("05" or "06" or "07")) return;
            ReadCell(camera, target, image, 0, 0);
            SaveImage(folder, name, image);
        }

        internal static void ReadCell(Camera camera, RenderTexture target, Texture2D image, int x, int y)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, target.width, target.height), x, y, false);
            }
            finally
            {
                RenderTexture.active = previous;
            }
        }

        internal static void SaveImage(string folder, string name, Texture2D image)
        {
            using var file = new FileStream(Path.Combine(folder, name + ".png"), FileMode.CreateNew);
            var bytes = image.EncodeToPNG();
            file.Write(bytes, 0, bytes.Length);
        }
    }
}

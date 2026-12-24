using System;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    public static class Phase2SampleCapture
    {
        const int Side = 320;
        static readonly Daylight[] Skies =
            { Daylight.Dawn, Daylight.Noon, Daylight.Afternoon, Daylight.Dusk, Daylight.Night };

        public static UnitAppearance Prefab(int id) => id switch
        {
            111 => Resources.Load<GameObject>("UnitAppearances/111").GetComponent<LinebackerAppearance>(),
            108 => Resources.Load<GameObject>("UnitAppearances/108").GetComponent<UniversalFactoryAppearance>(),
            114 => Resources.Load<GameObject>("UnitArtStudies/114").GetComponent<AtlasVesselStudyAppearance>(),
            122 => Resources.Load<GameObject>("UnitArtStudies/122").GetComponent<AtlasColossusStudyAppearance>(),
            _ => throw new ArgumentOutOfRangeException(nameof(id))
        };

        internal static void Run(string folder, Camera camera, Volume volume, Light sun, BattlefieldRenderer field)
        {
            if (!camera.orthographic) throw new InvalidOperationException("样板需要正交相机。");
            SpectatorGrade.Select(volume, TonemappingMode.AgX);
            camera.aspect = 1;
            camera.transform.rotation = Quaternion.Euler(65, 32, 0);
            var cells = new MapCell[32 * 16];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i % 32 < 16 ? ElevationTier.Plains : ElevationTier.Shallows);
            var map = new MapBlueprint(new int2(32, 16), 4, MapElevations.Default, MapSymmetry.MirrorZ,
                cells, Array.Empty<int2>());
            field.Build(map);
            field.SetMatchTime(2);
            var target = RenderTexture.GetTemporary(Side, Side, 24, RenderTextureFormat.ARGB32);
            var light = new Texture2D(5 * Side, 2 * Side, TextureFormat.RGB24, false);
            var seats = new Texture2D(4 * Side, 5 * Side, TextureFormat.RGB24, false);
            var silhouette = new Texture2D(Side, Side, TextureFormat.RGB24, false);
            try
            {
                foreach (int id in new[] { 111, 108, 114, 122 })
                {
                    var model = Object.Instantiate(Prefab(id));
                    try
                    {
                        var land = new Vector3(32, map.Elevations.PlainsY, 32);
                        switch (model)
                        {
                            case AtlasVesselStudyAppearance ship:
                                ship.Place(new Vector3(96, map.WaterY, 32));
                                break;
                            case AtlasColossusStudyAppearance giant:
                                giant.Place(land, 0);
                                break;
                            case UniversalFactoryAppearance factory:
                                factory.transform.SetPositionAndRotation(land + Vector3.up * 2, Quaternion.identity);
                                factory.transform.localScale = Vector3.one * 2;
                                factory.SetConfiguration(FactoryModuleKind.Land, TechTier.T1);
                                break;
                            case LinebackerAppearance tank:
                                tank.transform.SetPositionAndRotation(land + Vector3.up * .6f, Quaternion.identity);
                                tank.transform.localScale = Vector3.one * .6f;
                                break;
                        }
                        Apply(model, Daylight.Noon, 0, Idle());
                        Frame(camera, model);
                        for (int col = 0; col < Skies.Length; col++)
                        {
                            var preset = Skies[col];
                            using var sky = new SpectatorDaylight(sun, preset);
                            Apply(model, preset, 0, Idle());
                            Cell(light, col, 0);
                            sky.UseLegacyUnitLight = true;
                            Cell(light, col, 1);
                            sky.UseLegacyUnitLight = false;
                            if (preset != Daylight.Noon && preset != Daylight.Night) continue;
                            for (byte seat = 0; seat < 8; seat++)
                            {
                                Apply(model, preset, seat, Idle());
                                Cell(seats, seat % 4, seat / 4 + (preset == Daylight.Night ? 2 : 0));
                            }
                            if (preset != Daylight.Night) continue;
                            for (int i = 0; i < 4; i++)
                            {
                                Apply(model, preset, 0, Battle(model, i));
                                Cell(seats, i, 4);
                            }
                        }
                        Phase2VisualCapture.SaveImage(folder, $"{id}-Light", light);
                        Phase2VisualCapture.SaveImage(folder, $"{id}-Seats", seats);
                        Apply(model, Daylight.Noon, 0, Idle(), true);
                        var data = camera.GetUniversalAdditionalCameraData();
                        var flags = camera.clearFlags;
                        var color = camera.backgroundColor;
                        bool shadows = data.renderShadows;
                        var ground = field.GetComponent<MeshRenderer>();
                        try
                        {
                            ground.enabled = false;
                            data.renderShadows = data.renderPostProcessing = false;
                            camera.clearFlags = CameraClearFlags.SolidColor;
                            camera.backgroundColor = Color.white;
                            Phase2VisualCapture.SaveFrame(folder, $"{id}-Silhouette", camera, target, silhouette);
                        }
                        finally
                        {
                            camera.clearFlags = flags;
                            camera.backgroundColor = color;
                            data.renderShadows = shadows;
                            data.renderPostProcessing = true;
                            ground.enabled = true;
                        }
                    }
                    finally { Object.DestroyImmediate(model.gameObject); }
                }
            }
            finally
            {
                Object.DestroyImmediate(light);
                Object.DestroyImmediate(seats);
                Object.DestroyImmediate(silhouette);
                RenderTexture.ReleaseTemporary(target);
            }

            // ReadPixels 从左下角计数，清单从左上角计数。直接写入原尺寸格子。
            void Cell(Texture2D board, int col, int row) =>
                Phase2VisualCapture.ReadCell(camera, target, board, col * Side, board.height - (row + 1) * Side);
        }

        static void Frame(Camera camera, UnitAppearance model)
        {
            // 只用静止姿态确定构图，避免后坐和受击导致镜头移动。
            var inverse = Quaternion.Inverse(camera.transform.rotation);
            var bounds = new Bounds(inverse * model.transform.position, Vector3.zero);
            foreach (var part in model.GetComponentsInChildren<MeshRenderer>())
            {
                if (!part.enabled) continue;
                var box = part.localBounds;
                for (int i = 0; i < 8; i++)
                    bounds.Encapsulate(inverse * part.transform.TransformPoint(new Vector3(
                        (i & 1) == 0 ? box.min.x : box.max.x, (i & 2) == 0 ? box.min.y : box.max.y,
                        (i & 4) == 0 ? box.min.z : box.max.z)));
            }
            camera.orthographicSize = 1.15f * Mathf.Max(bounds.extents.x, bounds.extents.y);
            camera.transform.position = camera.transform.rotation * bounds.center - camera.transform.forward * 30;
        }

        static UnitMotion Idle() => new() { Battlefield = true, GroundNormal = Vector3.up, Tick = 60, Time = 2 };

        public static UnitMotion Battle(UnitAppearance model, int col)
        {
            if ((uint)col >= 4) throw new ArgumentOutOfRangeException(nameof(col));
            var pose = Idle();
            if (model is UniversalFactoryAppearance) pose.Hit = col / 3f;
            else if (model is LinebackerAppearance)
            {
                pose.Fire = col % 2;
                pose.Hit = col >= 2 ? 1 : 0;
            }
            else if (col == 3) pose.Hit = 1;
            else
            {
                bool paired = model is AtlasColossusStudyAppearance;
                pose.Fire = col == 0 ? 1 : 0;
                // 编辑器程序集没有引用 Unity.Collections。只在构造样板动作时装箱，
                // 通过正式的 Add 写入附加炮位，保留 UnitMotion 自身的容量检查。
                var field = typeof(UnitMotion).GetField("Additional");
                object boxed = pose;
                var mounts = field.GetValue(boxed);
                var add = field.FieldType.GetMethods().Single(method =>
                {
                    if (method.Name != "Add" || method.IsGenericMethod) return false;
                    var args = method.GetParameters();
                    return args.Length == 1 && (args[0].ParameterType == typeof(MountMotion) ||
                        args[0].ParameterType == typeof(MountMotion).MakeByRefType());
                });
                for (int index = 1; index < (paired ? 6 : 3); index++)
                {
                    bool firing = (paired ? index / 2 : index) == col;
                    var mount = firing ? new MountMotion
                    {
                        Fire = 1, ShotNumber = 1, ShotTick = pose.Tick,
                        AimDegrees = paired && col == 1 ? 180 : 0
                    } : default;
                    add.Invoke(mounts, new object[] { mount });
                }
                field.SetValue(boxed, mounts);
                pose = (UnitMotion)boxed;
            }
            if (pose.Fire > 0) { pose.ShotTick = pose.Tick; pose.ShotNumber = 1; }
            if (pose.Hit > 0) pose.HitTick = pose.Tick;
            return pose;
        }

        static void Apply(UnitAppearance model, Daylight sky, byte seat, UnitMotion pose, bool silhouette = false)
        {
            float pixels = silhouette ? 0 : Side / 1.15f;
            switch (model)
            {
                case LinebackerAppearance tank:
                    Phase2TankSample.Apply(tank, UnitDetail.Lod0, pixels, sky, seat, pose, silhouette);
                    break;
                case UniversalFactoryAppearance factory:
                    Phase2FactorySample.Apply(factory, UnitDetail.Lod0, pixels, sky, seat, pose, silhouette);
                    break;
                case AtlasVesselStudyAppearance ship:
                    Phase2DestroyerSample.Apply(ship, UnitDetail.Lod0, pixels, sky, seat, pose, silhouette);
                    break;
                case AtlasColossusStudyAppearance giant:
                    Phase2ColossusSample.Apply(giant, UnitDetail.Lod0, pixels, sky, seat, pose, silhouette);
                    break;
                default: throw new InvalidOperationException("样板类型不符。");
            }
        }
    }
}

using System;
using System.Reflection;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    internal static class Phase2WaterCapture
    {
        internal static void Run(string folder, Camera camera, Light sun, BattlefieldRenderer field)
        {
            var blueprint = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var terrain = MapBlueprintBlob.Create(blueprint, Allocator.Persistent);
            field.Build(blueprint);
            var water = field.GetComponent<MeshRenderer>().sharedMaterials[2];
            if (water.shader.name != "RtsDemo/CanalWater" || UnityEditor.ShaderUtil.ShaderHasError(water.shader))
                throw new InvalidOperationException("交火运河水面着色器不可用。");
            using var sky = new SpectatorDaylight(sun, Daylight.Afternoon, MapPreset.CrossfireCanal);
            var roster = UnitRosterFactory.CreateDefaultCatalog();
            var material = new Material(Shader.Find(SpectatorBootstrap.UnitShaderName));
            var target = RenderTexture.GetTemporary(1280, 800, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                using var catalog = UnitCatalogBlob.Create(roster, Allocator.Persistent);
                using var meshes = new UnitMeshLibrary(material);
                camera.aspect = 1.6f;
                camera.nearClipPlane = .03f;
                camera.farClipPlane = 160;
                float level = blueprint.WaterY;
                field.WavesEnabled = true;
                field.SetMatchTime(72f / MatchState.TickRate);
                bool selectionOnly = Environment.GetEnvironmentVariable("RTS_PHASE2_FOLLOWUP") == "followup-20261224";
                if (selectionOnly)
                {
                    Vessel(104, "Below", 72);
                    return;
                }
                var slope = new Vector3(165, level, 114);
                View(slope, new Vector3(.35f, 2, -1), 15);
                Save("Depth-High");
                View(slope, new Vector3(.35f, .45f, -1), 15);
                Save("Depth-Low");

                Vessel(104, "Below", 72);
                View(new Vector3(184, level + .5f, 114), new Vector3(1, .32f, -.55f), 3.8f);
                Vessel(114, "Destroyer-A", 72);
                Vessel(114, "Destroyer-B", 114);
                Vessel(119, "Battleship-A", 72);
                Vessel(119, "Battleship-B", 114);
                Vessel(114, "Destroyer-Accelerate", 72, accelerate: true);
                Vessel(114, "Destroyer-Turn", 72, turn: true);
                Vessel(114, "Destroyer-Recoil", 72, fire: true);

                void Save(string name) => Phase2VisualCapture.SaveFrame(folder, name, camera, target, image);

                void View(Vector3 center, Vector3 offset, float size)
                {
                    camera.orthographic = true;
                    camera.orthographicSize = size;
                    camera.transform.SetPositionAndRotation(center + offset.normalized * 45,
                        Quaternion.LookRotation(-offset));
                }

                // 每组从独立的上一刻开始，避免加速、转向和后坐的衰减混入下一组。
                void Vessel(ushort id, string name, uint tick, bool accelerate = false, bool turn = false, bool fire = false)
                {
                    float2 point = new(184, 114);
                    if (!catalog.Value.TryGetById(id, out var def) ||
                        !UnitPlacement.TryPlace(ref terrain.Value, def, point, out float y))
                        throw new InvalidOperationException($"{name} 无法在深水落位。");
                    using var world = new World("交火运河受控取景");
                    var manager = world.EntityManager;
                    var match = manager.CreateEntity(typeof(MatchState), typeof(IntelObserverSingleton),
                        typeof(StrategicZoomSingleton));
                    manager.AddComponentData(match, new MapBlueprintSingleton { Blueprint = terrain });
                    manager.AddComponentData(match, new UnitCatalogSingleton { Catalog = catalog });
                    manager.AddBuffer<Projectile>(match);
                    manager.AddBuffer<LaserLance>(match);
                    var observer = world.GetOrCreateSystemManaged<UnitMotionSystem>();
                    var visual = world.GetOrCreateSystem(typeof(UnitVisualSystem));
                    var appearances = world.GetOrCreateSystemManaged<UnitAppearanceSystem>();
                    var prefab = Resources.Load<GameObject>($"UnitArtStudies/{id}").GetComponent<AtlasVesselStudyAppearance>();
                    appearances.Bind(new[] { prefab });
                    // 仅接入观战启动器内部的场地引用，不改运行时程序集的访问范围。
                    var binding = typeof(UnitAppearanceSystem).GetProperty("Battlefield",
                        BindingFlags.Instance | BindingFlags.NonPublic)
                        ?? throw new MissingMemberException(nameof(UnitAppearanceSystem), "Battlefield");
                    binding.SetValue(appearances, field);
                    var unit = manager.CreateEntity(typeof(UnitSeatTeam), typeof(UnitTurretYaw), typeof(TeamIntel),
                        typeof(WeaponState), typeof(UnitPose));
                    manager.AddComponentData(unit, def.Identity);
                    manager.AddComponentData(unit, new SimId { Value = 1 });
                    var pose = new UnitPose { Position = point, Elevation = y };
                    if (accelerate) pose.Position.y -= def.Combat.MoveSpeed / MatchState.TickRate;
                    if (turn) pose.HeadingRadians = math.radians(-22.5f);
                    manager.SetComponentData(unit, pose);
                    UnitPresentationSpawner.Attach(manager, unit, def, meshes, appearances);
                    var chassis = manager.GetComponentData<UnitLayerLinks>(unit).ChassisEntity;
                    Publish(tick - 1);
                    manager.SetComponentData(unit, new UnitPose { Position = point, Elevation = y });
                    if (fire)
                    {
                        var weapon = new WeaponState();
                        weapon.Additional.Add(new WeaponMount { LastFireTick = tick, ShotCount = 1 });
                        manager.SetComponentData(unit, weapon);
                    }
                    Publish(tick);
                    field.SetMatchTime(tick / (float)MatchState.TickRate);
                    if (id != 104)
                    {
                        Draw(name);
                        return;
                    }

                    camera.orthographic = false;
                    camera.fieldOfView = 48;
                    var eye = new Vector3(189, level, 112);
                    camera.transform.rotation = Quaternion.LookRotation(new Vector3(184, y, 114) - eye);
                    camera.transform.position = eye + Vector3.up;
                    Draw("Above");
                    Draw("Above-Selected", true);
                    camera.transform.position = eye;
                    if (!selectionOnly) Draw("Waterline");
                    camera.transform.position = eye - Vector3.up;
                    Draw(name);
                    var submerged = appearances.VisibleModel(1).transform.localToWorldMatrix;
                    field.WavesEnabled = false;
                    if (!selectionOnly) Draw("Below-Flat");
                    if (appearances.VisibleModel(1).transform.localToWorldMatrix != submerged)
                        throw new InvalidOperationException("开关海浪改变了潜航模型姿态。");
                    field.WavesEnabled = true;
                    Draw("Below-Selected", true);
                    manager.SetComponentData(match, new IntelObserverSingleton { TeamIndex = 1 });
                    observer.Update();
                    Draw("Below-Fog", true, true);

                    void Publish(uint step)
                    {
                        world.SetTime(new TimeData(step / (double)MatchState.TickRate, 1f / MatchState.TickRate));
                        manager.SetComponentData(match, new MatchState { Tick = step });
                        observer.Update();
                    }

                    void Draw(string shot, bool selected = false, bool hidden = false)
                    {
                        world.SetTime(new TimeData((tick + 1d) / MatchState.TickRate, 1f / MatchState.TickRate));
                        manager.SetComponentData(match, new StrategicZoomSingleton
                        {
                            World25DAlpha = 1, IconWorldScale = 1, SelectedUnit = selected ? unit : Entity.Null,
                            CameraRight = camera.transform.right, CameraUp = camera.transform.up,
                            CameraForward = camera.transform.forward,
                            WaterImmersion = Mathf.SmoothStep(0, 1, .5f + 2 * (level - camera.transform.position.y))
                        });
                        visual.Update(world.Unmanaged);
                        appearances.Update();
                        var layer = manager.GetComponentData<UnitVisualParams>(chassis).Value;
                        if (hidden ? appearances.VisibleModel(1) != null || math.any(layer != 0)
                            : appearances.VisibleModel(1) == null || layer.x <= 0 || (layer.w > .5f) != selected)
                            throw new InvalidOperationException($"{shot} 模型可见性或选中轮廓权限异常。");
                        if (!hidden)
                        {
                            var motion = appearances.VisibleModel(1).Motion;
                            if (accelerate && motion.Acceleration < .99f || turn && motion.Turn < .249f ||
                                fire && motion.Mount(1).Fire < .99f)
                                throw new InvalidOperationException($"{shot} 舰体未收到预期的受控动作。");
                        }
                        Save(shot);
                    }
                }
            }
            finally
            {
                field.WavesEnabled = true;
                foreach (var asset in roster.Definitions) Object.DestroyImmediate(asset);
                Object.DestroyImmediate(roster);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(image);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}

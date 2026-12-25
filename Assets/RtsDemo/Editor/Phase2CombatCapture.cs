using System;
using System.Collections.Generic;
using System.Reflection;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    internal sealed class Phase2CombatCapture
    {
        // 编辑器更新可能多次落在同一个引擎帧内。上一张读回后必须跨过帧边界，
        // 才能向同一相机重新提交 RenderMeshInstanced 和 RenderMesh。
        internal static void Run(string folder, Camera camera, Light sun, BattlefieldRenderer field)
        {
            var capture = new Phase2CombatCapture { camera = camera };
            RunFrames(capture.Frames(folder, sun, field));
        }

        internal static void RunFrames(IEnumerator<string> frames)
        {
            int? lastFrame = null;
            double deadline = 0;
            EditorApplication.update += Advance;

            void Advance()
            {
                try
                {
                    if (lastFrame == Time.frameCount)
                    {
                        if (EditorApplication.timeSinceStartup >= deadline)
                            throw new TimeoutException($"{frames.Current} 读回后 5 秒内引擎帧号未推进，停止取景。");
                        EditorApplication.QueuePlayerLoopUpdate();
                        return;
                    }
                    if (frames.MoveNext())
                    {
                        lastFrame = Time.frameCount;
                        deadline = EditorApplication.timeSinceStartup + 5;
                        EditorApplication.QueuePlayerLoopUpdate();
                        return;
                    }
                }
                catch (Exception error)
                {
                    try { Debug.LogException(error); }
                    finally { Finish(1); }
                    return;
                }
                Finish(0);
            }

            void Finish(int code)
            {
                try
                {
                    EditorApplication.update -= Advance;
                    frames.Dispose();
                }
                catch (Exception error)
                {
                    code = 1;
                    Debug.LogException(error);
                }
                finally { EditorApplication.Exit(code); }
            }
        }

        Camera camera;
        BlobAssetReference<MapBlueprintBlob> map;
        BlobAssetReference<UnitCatalogBlob> catalog;
        UnitMeshLibrary meshes;
        EntityManager manager;
        Entity match, wreck;
        UnitMotionSystem motion;
        UnitAppearanceSystem appearances;
        ProjectileVisualSystem effects;
        uint tick;

        IEnumerator<string> Frames(string folder, Light sun, BattlefieldRenderer field)
        {
            var blueprint = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            field.Build(blueprint);
            field.WavesEnabled = true;
            using var sky = new SpectatorDaylight(sun, Daylight.Afternoon, MapPreset.CrossfireCanal);
            using var terrain = MapBlueprintBlob.Create(blueprint, Allocator.Persistent);
            map = terrain;
            var roster = UnitRosterFactory.CreateDefaultCatalog();
            var material = new Material(Shader.Find(SpectatorBootstrap.UnitShaderName));
            var target = RenderTexture.GetTemporary(1280, 800, 24, RenderTextureFormat.ARGB32);
            var image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            camera.enabled = false;
            camera.targetTexture = target;
            camera.aspect = 1.6f;
            camera.nearClipPlane = .03f;
            camera.farClipPlane = 600;
            try
            {
                using var definitions = UnitCatalogBlob.Create(roster, Allocator.Persistent);
                using var library = new UnitMeshLibrary(material);
                catalog = definitions;
                meshes = library;
                bool recheck = Environment.GetEnvironmentVariable("RTS_PHASE2_FOLLOWUP") == "followup-20261224";
                bool art = Environment.GetEnvironmentVariable("RTS_SPEC_ID") == "local-phase2-art-canal";
                foreach (var sequence in recheck ? new[] { Destruction(122), Destruction(119) }
                             : new[] { Fire(), Traces(), Destruction(122), Destruction(119) })
                {
                    using var world = new World("交火运河战斗取景");
                    manager = world.EntityManager;
                    wreck = Entity.Null;
                    match = manager.CreateEntity(typeof(MatchState), typeof(StrategicZoomSingleton));
                    manager.AddComponentData(match, new IntelObserverSingleton { TeamIndex = 0 });
                    manager.AddComponentData(match, new MapBlueprintSingleton { Blueprint = map });
                    manager.AddComponentData(match, new UnitCatalogSingleton { Catalog = catalog });
                    manager.AddBuffer<Projectile>(match);
                    manager.AddBuffer<LaserLance>(match);
                    motion = world.GetOrCreateSystemManaged<UnitMotionSystem>();
                    var visual = world.GetOrCreateSystem(typeof(UnitVisualSystem));
                    appearances = world.GetOrCreateSystemManaged<UnitAppearanceSystem>();
                    typeof(UnitAppearanceSystem).GetProperty("Battlefield", BindingFlags.Instance | BindingFlags.NonPublic)
                        .SetValue(appearances, field);
                    effects = world.GetOrCreateSystemManaged<ProjectileVisualSystem>();
                    effects.Bind(match, MatchLaunchConfig.CreateDefault(3, MapPreset.CrossfireCanal), camera, material);
                    foreach (string name in sequence)
                    {
                        field.SetMatchTime(tick / (float)MatchState.TickRate);
                        manager.SetComponentData(match, new StrategicZoomSingleton
                        {
                            World25DAlpha = 1, IconWorldScale = 1, CameraRight = camera.transform.right,
                            CameraUp = camera.transform.up, CameraForward = camera.transform.forward,
                            WaterImmersion = camera.transform.position.y < blueprint.WaterY ? 1 : 0
                        });
                        visual.Update(world.Unmanaged);
                        appearances.Update();
                        effects.Update();
                        bool chassis = DrawChassis();
                        Debug.Log($"{name} 弹体 {effects.TracerCount}，炮口 {effects.FlashCount}，曳光 {Count("TrailCount")}，" +
                            $"贴片 {Count("PatchCount")}，粒子 {Count("ImpactParticleCount")}，计费面积 {Count("ImpactPixels")}，" +
                            $"痕迹 {Count("TrackCount")}，叠加 {Count("TrackStrength")}，焦痕 {Count("DrawnScars")}，" +
                            $"受损草簇 {Count("BurntTufts")}，烟羽 {Count("WreckPlumes")}，中立底盘 {chassis}");
                        // 演出仍逐帧推进，复核只读回获准的四张。
                        if (recheck && name is not ("Colossus-Mid" or "Colossus-Wreck" or "Colossus-Fog" or "Battleship-Bed") ||
                            art && name is not ("Fire-Clear" or "Fire-Mid" or "Fire-Far" or "Tracks-Clear" or
                                "Tracks-Scar" or "Colossus-Mid" or "Colossus-Far" or "Colossus-Wreck" or "Battleship-Bed"))
                        {
                            yield return name;
                            continue;
                        }
                        bool rendered = false;
                        void EndCamera(ScriptableRenderContext context, Camera view) => rendered |= view == camera;
                        RenderPipelineManager.endCameraRendering += EndCamera;
                        try { Phase2VisualCapture.SaveFrame(folder, name, camera, target, image); }
                        finally { RenderPipelineManager.endCameraRendering -= EndCamera; }
                        if (!rendered) throw new InvalidOperationException($"{name} 未收到观战相机渲染结束通知。");
                        if (name.EndsWith("-Fog") && (effects.VisibleEvents.Count != 0 || chassis ||
                            effects.TracerCount + effects.FlashCount + Count("TrailCount") + Count("PatchCount") != 0 ||
                            Count("ImpactParticleCount") + Count("TrackCount") + Count("DrawnScars") != 0 ||
                            Count("WreckPlumes") + Count("BurntTufts") != 0 ||
                            ((System.Collections.ICollection)ReadEffect("Wrecks")).Count != 0 ||
                            appearances.VisibleModel(1) != null))
                            throw new InvalidOperationException($"{name} 切队后仍有战斗表现，停止取景。");
                        yield return name;
                    }
                }
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(material);
                foreach (var asset in roster.Definitions) Object.DestroyImmediate(asset);
                Object.DestroyImmediate(roster);
            }
        }

        // 只读实装测试已有的计数，不放宽运行时程序集的访问权限。
        object ReadEffect(string name) => typeof(ProjectileVisualSystem)
            .GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(effects);
        int Count(string name) => (int)ReadEffect(name);

        void View(Vector3 center, float size, float yaw = 0)
        {
            camera.orthographic = true;
            camera.orthographicSize = size;
            var rotation = Quaternion.Euler(52, yaw, 0);
            // 俯角 52 度，按地面前后缘的深度差拉开距离，另留 32 米覆盖高地和海床。
            float reach = size / Mathf.Tan(52 * Mathf.Deg2Rad) + 32;
            float distance = Mathf.Max(55, size * 1.6f, reach + 1);
            if (distance - reach <= camera.nearClipPlane || distance + reach >= camera.farClipPlane)
                throw new InvalidOperationException("正交机位裁剪范围不足以覆盖交火运河地表。");
            camera.transform.SetPositionAndRotation(center - rotation * Vector3.forward * distance, rotation);
        }

        float3 Ground(float x, float z = 114)
        {
            if (!map.Value.HeightField.TryHeight(new float2(x, z), out float y))
                throw new InvalidOperationException($"无法读取交火运河地表 ({x}, {z})。");
            return new float3(x, y, z);
        }

        DynamicBuffer<CombatSample> At(uint step)
        {
            tick = step;
            manager.World.SetTime(new TimeData(step / (double)MatchState.TickRate, 1f / MatchState.TickRate));
            manager.SetComponentData(match, new MatchState { Tick = tick });
            var samples = manager.GetBuffer<CombatSample>(match);
            samples.Clear();
            return samples;
        }

        void Switch()
        {
            manager.SetComponentData(match, new IntelObserverSingleton { TeamIndex = 1 });
            motion.Update();
        }

        IEnumerable<string> Fire()
        {
            Spawn(113, 1, 134);
            var start = Ground(138) + math.up();
            View(start + math.right(), 5);
            At(1);
            motion.Update();
            yield return "Fire-Clear";
            At(2).Add(new CombatSample { Tick = tick, Round = new Projectile
            {
                ShotId = 1, LaunchTick = tick, Origin = start, Velocity = new float3(120, 0, 0), Lifetime = 2
            } });
            motion.Update();
            manager.World.SetTime(new TimeData((tick + .5) / MatchState.TickRate, 0));
            yield return "Fire-Near";
            if (effects.FlashCount != 1 || effects.TracerCount != 1 || Count("TrailCount") == 0 || Count("PatchCount") != 1)
                throw new InvalidOperationException("近景缺少弹体、曳光、炮口焰或地面受光。");
            camera.orthographicSize = 10;
            yield return "Fire-Mid";
            camera.orthographicSize = 24;
            yield return "Fire-Far";
            camera.orthographicSize = 5;
            Switch();
            yield return "Fire-Fog";
        }

        Entity Spawn(ushort type, uint id, float x, bool model = false)
        {
            if (!catalog.Value.TryGetById(type, out var def) ||
                !UnitPlacement.TryPlace(ref map.Value, def, new float2(x, 114), out float y))
                throw new InvalidOperationException($"无法在交火运河放置单位 {type}。");
            var unit = manager.CreateEntity(typeof(UnitSeatTeam), typeof(TeamIntel), typeof(WeaponState));
            manager.AddComponentData(unit, def.Identity);
            manager.AddComponentData(unit, new UnitPose { Position = new float2(x, 114), Elevation = y });
            manager.AddComponentData(unit, new UnitTurretYaw { WorldYawRadians = .65f });
            manager.AddComponentData(unit, new SimId { Value = id });
            manager.AddComponentData(unit, new Health { Current = 1 });
            if (model) UnitPresentationSpawner.Attach(manager, unit, def, meshes, appearances);
            return unit;
        }

        IEnumerable<string> Traces()
        {
            var movers = new[] { Spawn(111, 1, 135), Spawn(113, 2, 139), Spawn(118, 3, 143), Spawn(114, 4, 158) };
            View(Ground(146), 9);
            At(1);
            motion.Update();
            yield return "Tracks-Clear";
            Pass(2);
            yield return "Tracks-One";
            Pass(23);
            Hits(44, false);
            yield return "Tracks-Two";
            if (Count("TrackStrength") < 2 || Count("ImpactParticleCount") != 21 || Count("BurntTufts") == 0)
                throw new InvalidOperationException("未同时显示重复压印、四类命中和受损植被。");
            At(44 + 2 * MatchState.TickRate);
            motion.Update();
            yield return "Tracks-Dry";
            At(44 + 45 * MatchState.TickRate);
            motion.Update();
            yield return "Tracks-Scar";
            Pass(tick + 1);
            Hits(tick + 1, true);
            yield return "Tracks-Dense";
            // 池最多保留 128 次命中。仅被这个上限截断仍有 21 + 124 × 5 个粒子，
            // 此处应在达到池上限之前就因同区面积不足而少画烟尘。
            if (Count("ImpactParticleCount") is <= 21 or >= 641)
                throw new InvalidOperationException("密集命中无法对照烟尘限流。");
            Switch();
            yield return "Tracks-Fog";

            void Pass(uint first)
            {
                for (uint i = 0; i <= 20; i++)
                {
                    foreach (var unit in movers)
                    {
                        var pose = manager.GetComponentData<UnitPose>(unit);
                        pose.Position.y = 109 + .5f * i;
                        manager.SetComponentData(unit, pose);
                    }
                    At(first + i);
                    motion.Update();
                }
            }

            void Hits(uint step, bool dense)
            {
                var samples = At(step);
                Add(1, ProjectileImpact.Body, Ground(135) + math.up());
                Add(2, ProjectileImpact.Terrain, Ground(139));
                Add(3, ProjectileImpact.Shield, Ground(143) + math.up());
                Add(4, ProjectileImpact.Terrain, Ground(158), true);
                if (dense)
                    for (uint id = 5; id <= 204; id++) Add(id, ProjectileImpact.Terrain, Ground(139));
                motion.Update();

                void Add(uint id, ProjectileImpact kind, float3 point, bool water = false) =>
                    samples.Add(new CombatSample { Tick = step, Point = point, Collision = kind, Water = water,
                        Round = new Projectile { ShotId = id, LaunchTick = step - 2, Origin = point } });
            }
        }

        IEnumerable<string> Destruction(ushort type)
        {
            bool ship = type == 119;
            string prefix = ship ? "Battleship" : "Colossus";
            appearances.Bind(new[] { Resources.Load<GameObject>($"UnitArtStudies/{type}").GetComponent<UnitAppearance>() });
            // 海床残骸只有全知机位可以稳定核对。巨像由同队的侦察车持续观察。
            if (ship) manager.SetComponentData(match, new IntelObserverSingleton { TeamIndex = -1 });
            else Spawn(113, 2, 126);
            var unit = Spawn(type, 1, ship ? 184 : 136, true);
            var pose = manager.GetComponentData<UnitPose>(unit);
            View(pose.Center, ship ? 6 : 10, -62);
            At(72);
            motion.Update();
            yield return prefix + "-Live";
            var live = appearances.VisibleModel(1);
            if (!live) throw new InvalidOperationException($"{prefix} 未显示阵亡前模型。");
            var size = live.VisualBounds.size;
            float extent = Mathf.Max(size.x, size.z) * live.transform.localScale.x;
            ConvertToWreck(unit);
            yield return prefix + "-Shock";
            AdvanceTo(94);
            yield return prefix + "-Parts";
            // 深水区后半程舰体已完全没入水下，取舰桥尚在水线附近的一刻。
            AdvanceTo(ship ? 99u : 110u);
            yield return prefix + "-Fall";
            AdvanceTo(127);
            wreck = unit;
            SpectatorBootstrap.AttachWreck(manager, wreck, catalog, meshes);
            if (ship)
            {
                yield return "Battleship-Wreck";
                var bed = (Vector3)Ground(184);
                camera.orthographic = false;
                camera.fieldOfView = 48;
                camera.transform.position = bed + new Vector3(1, 0, -.45f).normalized * extent + Vector3.up * 5;
                camera.transform.LookAt(bed + Vector3.up * 1.5f);
                yield return "Battleship-Bed";
                if (manager.GetComponentData<UnitVisualParams>(wreck).Value.x > 0 || Count("WreckPlumes") != 0)
                    throw new InvalidOperationException("海床近景未切换为无烟残骸。");
                yield break;
            }

            // 与 CombatEventTests 一样用包围盒投影选择细节，最终回到原机位检查烟羽切队。
            float near = camera.orthographicSize;
            View(pose.Center, .5f * camera.pixelHeight * extent / 135, -62);
            yield return "Colossus-Mid";
            if (manager.GetComponentData<UnitVisualParams>(wreck).Value.x > 0)
                throw new InvalidOperationException("中景简模未接替中立底盘。");
            View(pose.Center, .5f * camera.pixelHeight * extent / 60, -62);
            yield return "Colossus-Far";
            if (manager.GetComponentData<UnitVisualParams>(wreck).Value.x <= 0)
                throw new InvalidOperationException("远景未切回中立底盘。");
            View(pose.Center, near, -62);
            yield return "Colossus-Wreck";
            if (Count("WreckPlumes") != 1 || manager.GetComponentData<UnitVisualParams>(wreck).Value.x > 0)
                throw new InvalidOperationException("切队前缺少近景残骸烟羽或底盘未隐藏。");
            Switch();
            yield return "Colossus-Fog";

            void AdvanceTo(uint last)
            {
                while (tick < last)
                {
                    At(tick + 1);
                    motion.Update();
                }
            }
        }

        // 在隔离世界复现销毁提交后的组件和事件。先移除活体图层，保留原实体供正式表现系统裁决。
        void ConvertToWreck(Entity unit)
        {
            var death = new CombatSample
            {
                Unit = 1, Subject = unit, Tick = tick + 1, Pose = manager.GetComponentData<UnitPose>(unit),
                Identity = manager.GetComponentData<UnitIdentity>(unit), Owner = manager.GetComponentData<UnitSeatTeam>(unit),
                Turret = manager.GetComponentData<UnitTurretYaw>(unit)
            };
            var links = manager.GetComponentData<UnitLayerLinks>(unit);
            foreach (var layer in new[] { links.ShadowEntity, links.ChassisEntity, links.TurretEntity, links.IconEntity,
                         links.RadarSquare, links.RadarHeading, links.SonarRings, links.SonarDiamond })
                if (layer != Entity.Null) manager.DestroyEntity(layer);
            manager.RemoveComponent<UnitLayerLinks>(unit);
            manager.RemoveComponent<UnitTurretYaw>(unit);
            manager.RemoveComponent<TeamIntel>(unit);
            manager.RemoveComponent<Health>(unit);
            manager.RemoveComponent<WeaponState>(unit);
            var def = catalog.Value.GetByIndex(death.Identity.CatalogIndex);
            manager.AddComponentData(unit, new Wreckage { MassValue = def.Combat.MassCost * def.WreckageFraction });
            At(death.Tick).Add(death);
            motion.Update();
        }

        // 临时世界没有 Entities Graphics 的渲染循环。只提交正式 AttachWreck 创建且当前获准的底盘。
        bool DrawChassis()
        {
            if (wreck == Entity.Null) return false;
            var visual = manager.GetComponentData<UnitVisualParams>(wreck).Value;
            if (visual.x <= 0) return false;
            var info = manager.GetComponentData<MaterialMeshInfo>(wreck);
            var array = manager.GetSharedComponent<RenderMeshArray>(wreck);
            var pose = manager.GetComponentData<LocalTransform>(wreck);
            var props = new MaterialPropertyBlock();
            props.SetVector("_SeatColor", (Vector4)manager.GetComponentData<UnitSeatColor>(wreck).Value);
            props.SetVector("_VisualParams", (Vector4)visual);
            var render = new RenderParams(array.GetMaterial(info))
            {
                camera = camera, matProps = props, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
            };
            Graphics.RenderMesh(render, array.GetMesh(info), 0,
                Matrix4x4.TRS(pose.Position, pose.Rotation, Vector3.one * pose.Scale));
            return true;
        }
    }
}

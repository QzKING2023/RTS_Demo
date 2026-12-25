using System;
using System.Collections.Generic;
using System.Linq;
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
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RtsDemo.Editor
{
    internal sealed class Phase2ProductionCapture
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        readonly SpectatorPlaybackState playback = new() { IsPaused = true };
        BlobAssetReference<MapBlueprintBlob> map;
        BlobAssetReference<UnitCatalogBlob> catalog;
        UnitMeshLibrary meshes;
        EconomyVisualMeshLibrary economy;
        EntityManager manager;
        Entity match, line, engineer;
        UnitAppearanceSystem appearances;
        Camera camera;
        object construction, production;
        uint tick;
        int team;
        bool fog;
        WorkOrder order;
        Vector3 pausedCenter;
        Color[] pausedPixels;

        internal IEnumerator<string> Frames(string folder, Camera view, Light sun, BattlefieldRenderer field)
        {
            var shader = Resources.Load<Shader>("CanalProduction");
            if (!shader || !shader.isSupported || shader.passCount != 1 || UnityEditor.ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("生产预览着色器不可用或出现额外通道。");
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
            camera = view;
            camera.enabled = false;
            camera.targetTexture = target;
            camera.aspect = 1.6f;
            camera.nearClipPlane = .03f;
            camera.farClipPlane = 600;
            camera.orthographic = true;
            try
            {
                using var definitions = UnitCatalogBlob.Create(roster, Allocator.Persistent);
                using var library = new UnitMeshLibrary(material);
                using var overlays = new EconomyVisualMeshLibrary(material);
                catalog = definitions;
                meshes = library;
                economy = overlays;
                foreach (var sequence in new[] { Site(), Factory(), Core(), Mobile() })
                {
                    using var world = new World("交火运河施工与生产取景");
                    manager = world.EntityManager;
                    match = manager.CreateEntity(typeof(MatchState), typeof(IntelObserverSingleton));
                    manager.AddComponentData(match, new MapBlueprintSingleton { Blueprint = map });
                    manager.AddComponentData(match, new UnitCatalogSingleton { Catalog = catalog });
                    manager.AddBuffer<Projectile>(match);
                    manager.AddBuffer<LaserLance>(match);
                    manager.AddBuffer<ConstructionOutput>(match);
                    manager.AddBuffer<WorkOrder>(match);
                    var seats = manager.AddBuffer<SeatState>(match);
                    seats.Add(new SeatState { Faction = Faction.Atlas });
                    seats.Add(new SeatState { SeatIndex = 4, TeamIndex = 1, Faction = Faction.Atlas });
                    world.GetOrCreateSystemManaged<UnitMotionSystem>();
                    var visual = world.GetOrCreateSystem(typeof(UnitVisualSystem));
                    var fittings = world.GetOrCreateSystem(typeof(EconomyVisualSystem));
                    appearances = world.GetOrCreateSystemManaged<UnitAppearanceSystem>();
                    appearances.Bind(UnitAppearance.LoadDefaults());
                    // 与观战启动时相同的两项绑定，不为编辑器放开运行时程序集。
                    typeof(UnitAppearanceSystem).GetProperty("Battlefield", Hidden).SetValue(appearances, field);
                    var property = typeof(UnitAppearanceSystem).GetProperty("Construction", Hidden);
                    construction = Activator.CreateInstance(property.PropertyType, Hidden, null, new object[] { economy, camera }, null);
                    property.SetValue(appearances, construction);
                    production = property.PropertyType.GetField("Production", Hidden).GetValue(construction);
                    engineer = Entity.Null;
                    At(75);
                    foreach (var shot in sequence)
                    {
                        field.SetMatchTime(tick / (float)MatchState.TickRate);
                        visual.Update(world.Unmanaged);
                        fittings.Update(world.Unmanaged);
                        appearances.Update();
                        Check(shot.name, shot.product);
                        Capture(folder, shot.name, target, image);
                        yield return shot.name;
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

        void At(uint step)
        {
            tick = step;
            manager.World.SetTime(new TimeData(step / (double)MatchState.TickRate, 1f / MatchState.TickRate));
            manager.SetComponentData(match, new MatchState { Tick = step });
        }

        UnitPose Pose(ushort type, float x)
        {
            if (!catalog.Value.TryGetById(type, out var def)) throw new InvalidOperationException($"缺少单位 {type}");
            var site = UnitPlacement.At(ref map.Value, def, new float2(x, 114));
            if (!site.Allowed) throw new InvalidOperationException($"交火运河无法放置单位 {type}，位置 {site.Center}");
            return new UnitPose { Position = site.Center.xz, Elevation = site.Center.y,
                HeadingRadians = type == 122 ? math.PI * .5f : 0 };
        }

        Entity Spawn(ushort type, uint id, float x)
        {
            var pose = Pose(type, x);
            catalog.Value.TryGetById(type, out var def);
            var unit = manager.CreateEntity(typeof(UnitSeatTeam), typeof(TeamIntel), typeof(UnitTurretYaw));
            manager.AddComponentData(unit, new SimId { Value = id });
            manager.AddComponentData(unit, new Health { Current = 1 });
            manager.AddComponentData(unit, def.Identity);
            manager.AddComponentData(unit, pose);
            manager.AddComponentData(unit, new WorkAssignment { OrderId = 1 });
            UnitPresentationSpawner.Attach(manager, unit, def, meshes, appearances);
            economy.Attach(manager, unit, def.Identity, def.Identity.IsUniversalFactory);
            return unit;
        }

        void Open(ushort type, float size, bool site = false)
        {
            line = Spawn(type, 1, 130);
            if (type == 122) manager.AddComponentData(line, new AtlasColossusBayState { Assembling = true });
            else manager.AddComponentData(line, new AtlasBuilding { SiteOrderId = site ? 1u : 0 });
            if (type == 108) manager.AddComponent<UniversalFactoryState>(line);
            if (site) engineer = Spawn(106, 2, 124);
            camera.orthographicSize = size;
            var rotation = Quaternion.Euler(54, 28, 0);
            Vector3 center = manager.GetComponentData<UnitPose>(line).Center;
            center += Vector3.up * 1.2f + Vector3.left * (site ? 2 : 0);
            camera.transform.SetPositionAndRotation(center - rotation * Vector3.forward * 40, rotation);
            manager.AddComponentData(match, new StrategicZoomSingleton
            {
                World25DAlpha = 1, IconWorldScale = 1, CameraRight = camera.transform.right,
                CameraUp = camera.transform.up, CameraForward = camera.transform.forward,
                OrthographicSize = size, DiegeticBadgesVisible = 1
            });
        }

        void Observe(int observer = 0, bool radar = false)
        {
            team = observer;
            fog = radar;
            var orders = manager.GetBuffer<WorkOrder>(match);
            orders.Clear();
            orders.Add(order);
            foreach (var unit in new[] { line, engineer })
                if (unit != Entity.Null)
                    manager.SetComponentData(unit, new TeamIntel { Team1 = new IntelEcho
                    {
                        Position = manager.GetComponentData<UnitPose>(unit).Position,
                        Mask = radar ? IntelMask.Radar : IntelMask.Optical
                    } });
            playback.ObserverTeamIndex = team;
            playback.ApplyObserverIntel(manager);
            if (Count != 0 || Pending != null) throw new InvalidOperationException("观察者更新后仍有待绘制订单。");
            if (fog) return;
            StrategicZoomController.PublishDetail(manager, line, 240, true, false, true);
            if (engineer != Entity.Null) StrategicZoomController.PublishDetail(manager, engineer, 240, true, false, true);
        }

        IEnumerable<(string name, int product)> Site()
        {
            Open(108, 5, true);
            order = new WorkOrder { Kind = WorkKind.Construction, Id = 1, SiteId = 1, UnitId = 108, Progress = .25f };
            void Pay() => manager.GetBuffer<ConstructionOutput>(match).Add(new ConstructionOutput
                { Tick = tick, EngineerId = 2, SiteId = 1, OrderId = 1, Power = 10 });
            Pay();
            Observe();
            yield return ("Site-Early", 0);
            Observe(1);
            yield return ("Site-EnemyEarly", 0);
            At(90);
            order.Progress = .75f;
            manager.GetBuffer<ConstructionOutput>(match).Clear();
            Pay();
            Observe();
            yield return ("Site-Late", 0);
            At(91);
            manager.GetBuffer<ConstructionOutput>(match).Clear();
            Observe();
            yield return ("Site-Stalled", 0);
            Observe(1);
            yield return ("Site-EnemyLate", 0);
            Observe(1, true);
            yield return ("Site-Fog", 0);
        }

        void Produce(ushort product, FactoryModuleKind module = FactoryModuleKind.None)
        {
            order = new WorkOrder { Id = 1, Kind = WorkKind.Production, ProducerId = 1, UnitId = product,
                CompletedWork = 1, InvestedMass = 5, Progress = .375f };
            if (module != FactoryModuleKind.None)
                manager.SetComponentData(line, new UniversalFactoryState
                    { BaseTier = TechTier.T1, ActiveModule = module, ActiveOrderId = 1, RetoolProgress = order.Progress });
            Observe();
        }

        IEnumerable<(string name, int product)> Factory()
        {
            Open(108, 4);
            Produce(111, FactoryModuleKind.Land);
            yield return ("Factory-Land", 111);
            // 在下一帧先让本队排入一次绘制，再在相机开始前切队，检验未提交的回调也被撤销。
            appearances.Update();
            if (Pending != camera) throw new InvalidOperationException("未排入切队前的预览。");
            Observe(1);
            yield return ("Factory-Enemy", 0);
            Observe(1, true);
            yield return ("Factory-Fog", 0);
            order.Status = WorkStatus.Paused;
            Observe();
            yield return ("Factory-Paused", 111);
            order.Status = WorkStatus.Canceled;
            Observe();
            yield return ("Factory-Canceled", 0);
            order.Status = WorkStatus.Active;
            catalog.Value.TryGetById(111, out var tank);
            order.CompletedWork = tank.Combat.BuildTime;
            order.InvestedMass = tank.Combat.MassCost;
            order.InvestedEnergy = tank.Combat.EnergyCost;
            order.Progress = 1;
            order.ExitBlocked = true;
            Observe();
            yield return ("Factory-Blocked", 111);
            order.ExitBlocked = false;
            order.DeliveredTick = tick;
            order.DeliveredSimId = 3;
            order.Status = WorkStatus.Complete;
            Observe();
            yield return ("Factory-Delivered", 0);
            var state = manager.GetComponentData<UniversalFactoryState>(line);
            state.PendingRetool = new FactoryRetoolCommand { TargetModule = FactoryModuleKind.Naval };
            state.RetoolTicksRemaining = 45;
            state.RetoolProgress = .5f;
            manager.SetComponentData(line, state);
            Observe(1);
            yield return ("Factory-Refit", 0);
            state.RetoolProgress = .95f;
            state.RetoolFlashTicks = 1;
            manager.SetComponentData(line, state);
            Observe(1);
            yield return ("Factory-RefitLate", 0);
            Produce(114, FactoryModuleKind.Naval);
            yield return ("Factory-Naval", 114);
            Produce(105, FactoryModuleKind.Air);
            yield return ("Factory-Air", 105);
        }

        IEnumerable<(string name, int product)> Core()
        {
            Open(175, 6);
            Produce(106);
            yield return ("Core-Engineer", 106);
        }

        IEnumerable<(string name, int product)> Mobile()
        {
            Open(122, 10);
            Produce(111);
            yield return ("Mobile-Start", 111);
            At(76);
            manager.SetComponentData(line, Pose(122, 131));
            Observe();
            At(77);
            manager.SetComponentData(line, Pose(122, 132));
            order.Progress = .5f;
            Observe();
            yield return ("Mobile-Moving", 111);
            Observe(1);
            yield return ("Mobile-Enemy", 0);
            Observe(1, true);
            yield return ("Mobile-Fog", 0);
            Observe();
            At(78);
            manager.SetComponentData(line, Pose(122, 184));
            Observe();
            yield return ("Mobile-Wading", 0);
        }

        int Count => (int)production.GetType().GetProperty("Count", Hidden).GetValue(production);
        Camera Pending => (Camera)production.GetType().GetField("pending", Hidden).GetValue(production);

        void Check(string name, int product)
        {
            void Require(bool ok, string reason)
            {
                if (!ok) throw new InvalidOperationException($"{name} {reason}");
            }
            float Alpha(Entity layer) => manager.GetComponentData<UnitVisualParams>(layer).Value.x;
            var model = appearances.VisibleModel(1);
            Require((model == null) == fog, "主体与目视权限不符。");
            Require(Count == (product == 0 ? 0 : 1) && Pending == (product == 0 ? null : camera),
                "订单数量或待绘制相机不符。");
            if (product != 0)
            {
                var item = ((WorkOrder Order, UnitAppearance Product, Vector3 Center, Quaternion Rotation, float Radius))
                    production.GetType().GetMethod("Preview", Hidden).Invoke(production, new object[] { 0 });
                Require(item.Order.Equals(order) && item.Product && item.Product.UnitId == product &&
                    item.Product.Details.Any(p => p.Filter && p.Simplified), "订单或预览模型不符。");
                var point = camera.WorldToViewportPoint(item.Center);
                Require(point.z > 0 && point.x > .05f && point.x < .95f && point.y > .05f && point.y < .95f,
                    "预览中心未入镜。");
                if (name == "Factory-Paused") pausedCenter = camera.WorldToScreenPoint(item.Center);
            }
            foreach (var unit in new[] { line, engineer })
            {
                if (unit == Entity.Null) continue;
                var links = manager.GetComponentData<UnitLayerLinks>(unit);
                var body = appearances.VisibleModel(manager.GetComponentData<SimId>(unit).Value);
                Require(Alpha(links.ShadowEntity) == 0, "仍有独立底影。");
                Require(fog ? body == null && Alpha(links.ChassisEntity) == 0 :
                    body && body.SeatRegions.Any(p => p.enabled && p.gameObject.activeInHierarchy &&
                        p.shadowCastingMode == ShadowCastingMode.On), "模型或动态投影权限不符。");
            }
            if (team == 1 && manager.HasComponent<UniversalFactoryVisualLinks>(line))
            {
                var layers = manager.GetComponentData<UniversalFactoryVisualLinks>(line);
                foreach (var layer in new[] { layers.ProgressRing, layers.ProgressFill, layers.BadgeBg,
                             layers.DigitHundreds, layers.DigitTens, layers.DigitOnes, layers.PercentGlyph })
                    Require(Alpha(layer) == 0, "敌方可见生产进度。");
            }
            if (engineer != Entity.Null)
            {
                var args = new object[] { 2u, null, null };
                bool beam = (bool)construction.GetType().GetMethod("TryBeam", Hidden).Invoke(construction, args);
                Require(beam == (name is "Site-Early" or "Site-Late"), "施工光束与出力或权限不符。");
                if (fog) return;
                var block = new MaterialPropertyBlock();
                model.SeatRegions[0].GetPropertyBlock(block);
                var plane = block.GetVector("_RtsConstruction");
                float bottom = model.transform.TransformPoint(model.VisualBounds.min).y;
                Require(team == 1 ? plane.z == 2 && plane.x == 0 :
                    plane.z == 1 && Mathf.Abs((plane.x - bottom) * plane.y - order.Progress) < .0001f,
                    "施工面与投入进度或固定外壳不符。");
                if (beam) Require(Mathf.Approximately(((Vector3)args[2]).y, plane.x), "光束偏离施工面。");
            }
            if (model is UniversalFactoryAppearance factory)
            {
                var module = manager.GetComponentData<UniversalFactoryState>(line).ActiveModule;
                Require(factory.Gantry.gameObject.activeSelf == (module == FactoryModuleKind.Land) &&
                    factory.Slipway.gameObject.activeSelf == (module == FactoryModuleKind.Naval) &&
                    factory.AirDeck.gameObject.activeSelf == (module == FactoryModuleKind.Air), "挂件不符。");
                if (name.StartsWith("Factory-Refit"))
                    Require(factory.Hoist.Part.localPosition.y < factory.Hoist.Rest.y, "未显示中性改装动作。");
            }
            if (name == "Mobile-Moving") Require(model.Motion.Speed > 0 && model.transform.position.x > 130,
                "巨像尚未移动。");
            if (name == "Mobile-Wading") Require(model.Motion.TransportPose && model.transform.position.x < 140,
                "未覆盖画面仍在干地时的涉水封舱。");
        }

        void Capture(string folder, string name, RenderTexture target, Texture2D image)
        {
            bool begun = false, ended = false;
            void Begin(ScriptableRenderContext context, Camera view) => begun |= view == camera;
            void End(ScriptableRenderContext context, Camera view) => ended |= view == camera && begun;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
            try { Phase2VisualCapture.SaveFrame(folder, name, camera, target, image); }
            finally
            {
                RenderPipelineManager.beginCameraRendering -= Begin;
                RenderPipelineManager.endCameraRendering -= End;
            }
            if (!ended || Pending != null) throw new InvalidOperationException($"{name} 相机未完成预览提交和读回。");
            Debug.Log($"{name} 第 {tick} 刻，观察队伍 {team + 1}，预览数 {Count}。");
            // 同刻同机位，只改订单状态。检查模型中心附近，避开外圈和地面。
            if (name is not ("Factory-Paused" or "Factory-Canceled")) return;
            var pixels = image.GetPixels(Mathf.RoundToInt(pausedCenter.x) - 24, Mathf.RoundToInt(pausedCenter.y) - 24, 48, 48);
            if (name == "Factory-Paused") pausedPixels = pixels;
            else
            {
                int changed = 0;
                for (int i = 0; i < pixels.Length; i++)
                    if (((Vector4)(pixels[i] - pausedPixels[i])).sqrMagnitude > .0025f) changed++;
                Debug.Log($"暂停与取消的预览中心有 {changed} 个像素明显变化。");
                if (changed == 0) throw new InvalidOperationException("取消前后预览区域没有变化，无法确认预览入镜。");
            }
        }
    }
}

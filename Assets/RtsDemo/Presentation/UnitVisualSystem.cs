using System;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine.Rendering;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("RtsDemo.Tests.EditMode")]

namespace RtsDemo.Presentation
{
    [WriteGroup(typeof(LocalToWorld))]
    internal struct UnitRenderTransform : IComponentData { }

    public static class UnitPresentationSpawner
    {
        internal const byte PrefabBody = 1;

        public static Entity SpawnUnit(EntityManager manager, ref UnitCatalogBlob catalog, ushort unitId,
            byte seatIndex, UnitPose pose, float turretWorldYaw, UnitMeshLibrary meshLibrary,
            UnitAppearanceSystem appearances = null)
        {
            if (!catalog.TryGetById(unitId, out var definition))
                throw new ArgumentException($"Unknown unit ID {unitId}.", nameof(unitId));

            var unit = manager.CreateEntity(typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(UnitPose), typeof(UnitTurretYaw));
            try
            {
                manager.SetComponentData(unit, definition.Identity);
                manager.SetComponentData(unit, new UnitSeatTeam { SeatIndex = seatIndex, TeamIndex = Palette.TeamForSeat(seatIndex) });
                manager.SetComponentData(unit, pose);
                manager.SetComponentData(unit, new UnitTurretYaw { WorldYawRadians = turretWorldYaw });
                Attach(manager, unit, definition, meshLibrary, appearances);
            }
            catch
            {
                DestroyUnit(manager,unit);
                throw;
            }
            return unit;
        }

        public static void Attach(EntityManager manager, Entity unit, UnitDefinitionBlob definition, UnitMeshLibrary meshLibrary,
            UnitAppearanceSystem appearances = null)
        {
            using var observers = manager.CreateEntityQuery(typeof(IntelObserverSingleton));
            int team = observers.IsEmptyIgnoreFilter ? -1 : observers.GetSingleton<IntelObserverSingleton>().TeamIndex;
            Attach(manager, unit, definition, meshLibrary, team, appearances);
        }

        public static void Attach(EntityManager manager, Entity unit, UnitDefinitionBlob definition, UnitMeshLibrary meshLibrary, int observerTeam,
            UnitAppearanceSystem appearances = null, bool commonColor = false)
        {
            var identity = definition.Identity;
            var seatColor = UnitSeatColor.FromSeat(manager.GetComponentData<UnitSeatTeam>(unit).SeatIndex, commonColor);
            var pose = manager.GetComponentData<UnitPose>(unit);
            var turret = manager.GetComponentData<UnitTurretYaw>(unit);
            var prefab = appearances?.Find(identity.UnitId);
            var visual = new UnitVisualState { VisualScale = 1f, Flags = prefab != null ? PrefabBody : (byte)0 };
            manager.AddComponentData(unit,visual);
            manager.AddComponent<UnitPoseSamples>(unit);
            manager.AddComponent<UnitLayerLinks>(unit);
            var shape = TacticalIconClassifier.Classify(identity.Domain, identity.Role, identity.IsCommandCore);
            bool identified = Observation.Allows(Observation.Teams(manager, unit), observerTeam);
            var layers = new UnitLayerLinks();
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            var map = maps.IsEmptyIgnoreFilter ? default : maps.GetSingleton<MapBlueprintSingleton>();
            var initial = identified ? new UnitLayerPose(definition, pose, turret, visual, UnitVisualSystem.DefaultZoom, map) : default;
            CreateLayer(ref layers.ShadowEntity, UnitLayerKind.Shadow, prefab switch
            {
                LinebackerAppearance or AtlasMobileStudyAppearance or AtlasColossusStudyAppearance
                    => UnitMeshLibrary.TreadShadow,
                AtlasVehicleAppearance => UnitMeshLibrary.LightVehicleShadow,
                AtlasStructureAppearance => UnitMeshLibrary.StructureShadow,
                _ => UnitMeshLibrary.GetShadowIndex(identity.Faction)
            });
            CreateLayer(ref layers.ChassisEntity, UnitLayerKind.Chassis,
                UnitMeshLibrary.GetChassisIndex(identity));
            if (prefab != null)
                appearances.Track(unit, layers.ChassisEntity, prefab, definition);
            else if (identity.HasTurret)
                CreateLayer(ref layers.TurretEntity, UnitLayerKind.Turret, UnitMeshLibrary.GetTurretIndex(identity.Faction));
            CreateLayer(ref layers.IconEntity, UnitLayerKind.TacticalIcon,
                UnitMeshLibrary.GetTacticalIconIndex(shape, identity.Tier, identity.Faction));

            manager.AddComponent<IconShift>(layers.IconEntity);
            CreateLayer(ref layers.RadarSquare, UnitLayerKind.RadarSquare, UnitMeshLibrary.ContactStart + 0);
            CreateLayer(ref layers.RadarHeading, UnitLayerKind.RadarHeading, UnitMeshLibrary.ContactStart + 1);
            CreateLayer(ref layers.SonarRings, UnitLayerKind.SonarRings, UnitMeshLibrary.ContactStart + 2);
            CreateLayer(ref layers.SonarDiamond, UnitLayerKind.SonarDiamond, UnitMeshLibrary.ContactStart + 3);

            void CreateLayer(ref Entity slot, UnitLayerKind kind, int meshIndex)
            {
                slot = manager.CreateEntity(typeof(LocalTransform), typeof(UnitRenderTransform),
                    typeof(UnitSeatColor), typeof(UnitVisualParams), typeof(UnitLayerTag));
                manager.SetComponentData(unit, layers);
                manager.SetComponentData(slot, new UnitLayerTag { OwnerUnit = unit, Kind = kind });
                // Authored bodies retain the authorized transform without drawing a second mesh.
                if (kind == UnitLayerKind.Chassis && prefab != null)
                    manager.AddComponent<LocalToWorld>(slot);
                else
                    RenderMeshUtility.AddComponents(slot, manager, new RenderMeshDescription(ShadowCastingMode.Off),
                        meshLibrary.RenderMeshes, UnitMeshLibrary.GetMaterialMeshInfo(meshIndex));
                var layer = identified && kind <= UnitLayerKind.TacticalIcon ? initial.Get(kind) : default;
                manager.SetComponentData(slot, layer.Transform);
                float alpha = layer.Alpha;
                manager.SetComponentData(slot, UnitLayerPose.RenderMatrix(layer,
                    kind == UnitLayerKind.Chassis ? initial.HullDepth : 0));
                manager.SetComponentData(slot, identified && kind <= UnitLayerKind.TacticalIcon
                    ? seatColor : new UnitSeatColor { Value = new float4(1) });
                manager.SetComponentData(slot, new UnitVisualParams { Value = new float4(alpha, 0, 0, 0) });
            }
        }

        public static void DestroyUnit(EntityManager manager, Entity unit)
        {
            if (!manager.Exists(unit))
                return;
            var links = manager.HasComponent<UnitLayerLinks>(unit) ? manager.GetComponentData<UnitLayerLinks>(unit) : default;
            DestroyLayer(links.ShadowEntity);
            DestroyLayer(links.ChassisEntity);
            DestroyLayer(links.TurretEntity);
            DestroyLayer(links.IconEntity);
            DestroyLayer(links.RadarSquare);
            DestroyLayer(links.RadarHeading);
            DestroyLayer(links.SonarRings);
            DestroyLayer(links.SonarDiamond);
            manager.DestroyEntity(unit);

            void DestroyLayer(Entity layer)
            {
                if (layer != Entity.Null && manager.Exists(layer))
                    manager.DestroyEntity(layer);
            }
        }
    }

    internal readonly struct UnitLayerPose
    {
        private readonly UnitDefinitionBlob definition;
        private readonly UnitPose pose;
        private readonly UnitTurretYaw turret;
        private readonly StrategicZoomSingleton zoom;
        private readonly float scale;
        private readonly float3 shadowPosition, shadowNormal;
        private readonly float3 supportNormal;
        private readonly bool prefabBody;

        public UnitLayerPose(UnitDefinitionBlob definition, UnitPose pose, UnitTurretYaw turret,
            UnitVisualState visual, StrategicZoomSingleton zoom, MapBlueprintSingleton map, float transportLanding = 0f)
        {
            this.definition = definition;
            supportNormal = math.up();
            var id = definition.Identity;
            bool continuous = map.Blueprint.IsCreated && map.Blueprint.Value.HeightField.IsCreated;
            if (continuous && MovementSupport.TryGet(ref map.Blueprint.Value, definition, pose, out var support) &&
                support.Allowed)
            {
                supportNormal = support.Normal;
                pose.Elevation = support.Height + definition.Space.HalfHeight;
            }
            else if (continuous && !id.IsStructure && (id.Domain == CombatDomain.Land || id.WalksOnSeabed) &&
                TryFace(ref map.Blueprint.Value.HeightField, pose.Position, out float height, out float3 normal))
            {
                bool afloat = !id.WalksOnSeabed && (id.Hover || id.IsAmphibious || id.IsUniversalFactory) &&
                    height < map.Blueprint.Value.WaterY;
                supportNormal = afloat ? math.up() : normal;
                pose.Elevation = (afloat ? map.Blueprint.Value.WaterY : height) + definition.Space.HalfHeight;
            }
            this.pose = pose;
            this.turret = turret;
            this.zoom = zoom;
            prefabBody = (visual.Flags & UnitPresentationSpawner.PrefabBody) != 0;
            scale = definition.ChassisRadius * visual.VisualScale;
            float shiftFactor = definition.Identity.Domain == CombatDomain.Air
                ? math.lerp(14f, 3f, math.saturate(transportLanding)) : 3f;
            float shift = shiftFactor * (.06f * scale);
            var receiver = pose.Position + new float2(shift, -shift);
            float shadowY = pose.BottomY(definition.Space);
            shadowNormal = math.up();
            if (continuous)
            {
                if (TryFace(ref map.Blueprint.Value.HeightField, receiver, out float y, out float3 up))
                {
                    shadowY = math.max(y, map.Blueprint.Value.WaterY);
                    if (y >= map.Blueprint.Value.WaterY) shadowNormal = up;
                }
            }
            else if (map.Blueprint.IsCreated && MapQuery.TryGetSurfaceHeight(ref map.Blueprint.Value, receiver, out float ground))
            {
                shadowY = math.max(ground, map.Blueprint.Value.WaterY);
                if (ground >= map.Blueprint.Value.WaterY) shadowNormal = GroundNormal(map, receiver);
            }
            shadowPosition = new float3(receiver.x, shadowY + .025f, receiver.y);
        }

        // 调试预览以中心所在面为准。共边和共角沿用 TryHeight 的最高面，法线也取自该面。
        // 不跨壁差分，也不以这里的显示姿态判定底盘通行。
        internal static bool TryFace(ref TerrainHeightField field, float2 p, out float height, out float3 normal)
        {
            normal = math.up();
            height = float.MinValue;
            if (!field.IsCreated || !math.all(p >= 0 & p <= (float2)field.Size)) return false;
            int2 last = math.min((int2)p, field.Size - 1);
            int2 first = math.max(0, (int2)math.ceil(p) - 1);
            int2 selected = first;
            for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
            {
                int2 cell = new int2(x, z);
                float y = field.FaceHeight(cell, p);
                if (y <= height) continue;
                height = y;
                selected = cell;
            }
            double2 local = (double2)p - (double2)selected;
            bool upper = local.y > (TerrainHeightField.SouthWestToNorthEast(selected) ? local.x : 1 - local.x);
            normal = field.Normal(selected, upper);
            return true;
        }

        internal static float3 GroundNormal(MapBlueprintSingleton map, float2 position)
        {
            if (!map.Blueprint.IsCreated) return math.up();
            ref var terrain = ref map.Blueprint.Value;
            int2 cell = (int2)math.floor(position / terrain.CellSize);
            if (math.any(cell < 0 | cell >= terrain.Size)) return math.up();
            var tile = terrain.Cells[cell.y * terrain.Size.x + cell.x];
            if (tile.Ramp == RampDirection.None) return math.up();
            var uphill = MapSymmetryTransform.Offset(tile.Ramp);
            float rise = terrain.Elevations[tile.Tier + 1] - terrain.Elevations[tile.Tier];
            return math.normalize(new float3(-uphill.x * rise, terrain.CellSize, -uphill.y * rise));
        }

        public float3 IconAnchor => pose.Center;

        private const float ChassisLift = .06f;
        public float HullDepth => !prefabBody
            ? definition.Space.HalfHeight + ChassisLift : 0;

        public static LocalToWorld RenderMatrix((LocalTransform Transform, float Alpha) layer, float hullDepth)
        {
            if (layer.Alpha <= .001f) return default;
            var matrix = layer.Transform.ToMatrix();
            if (hullDepth > 0) matrix.c1 = new float4(math.rotate(layer.Transform.Rotation, math.up()) * hullDepth, 0);
            return new LocalToWorld { Value = matrix };
        }

        public (LocalTransform Transform, float Alpha) Get(UnitLayerKind kind)
        {
            var domain = definition.Identity.Domain;
            var heading = MovementSupport.Rotation(pose.HeadingRadians, supportNormal);
            bool tilted = supportNormal.x != 0 || supportNormal.z != 0;
            bool submerged = domain == CombatDomain.Submerged;
            float3 upright = pose.Center + new float3(0, ChassisLift, 0);
            float3 chassis = upright;
            if (tilted) chassis += (supportNormal - math.up()) * (definition.Space.HalfHeight + ChassisLift);
            float bodyAlpha = zoom.World25DAlpha * (submerged ? math.lerp(.58f, 1f, zoom.WaterImmersion) : 1f);

            switch (kind)
            {
                case UnitLayerKind.Shadow:
                    var slope = quaternion.LookRotationSafe(math.cross(math.right(), shadowNormal), shadowNormal);
                    float shadow = domain == CombatDomain.SeaSurface ? 1 - zoom.WaterImmersion : 1;
                    return (LocalTransform.FromPositionRotationScale(shadowPosition, math.mul(slope, quaternion.RotateY(pose.HeadingRadians)), scale),
                        submerged ? 0f : shadow * zoom.World25DAlpha);
                case UnitLayerKind.Chassis:
                    float3 center = prefabBody ? pose.Center : chassis;
                    // 通用预制体的底面位于局部 Y = -1。阿特拉斯由 AtlasModelPose 按实际轴心对齐。
                    if (tilted && prefabBody && definition.Identity.Faction != Faction.Atlas)
                        center += (supportNormal - math.up()) * scale;
                    return (LocalTransform.FromPositionRotationScale(center, heading, scale), bodyAlpha);
                case UnitLayerKind.Turret:
                    float3 offset = definition.TurretOffset * scale;
                    offset.y = math.max(0, offset.y);
                    float3 turretPosition = chassis + math.rotate(heading, offset) + supportNormal * (.035f * scale);
                    var aim = tilted ? math.mul(heading, quaternion.RotateY(turret.WorldYawRadians - pose.HeadingRadians))
                        : quaternion.RotateY(turret.WorldYawRadians);
                    return (LocalTransform.FromPositionRotationScale(turretPosition,
                        aim, scale), bodyAlpha);
                default:
                    var billboard = new quaternion(new float3x3(zoom.CameraRight, zoom.CameraUp,
                        math.cross(zoom.CameraRight, zoom.CameraUp)));
                    float iconLift = (definition.Identity.HasTurret ? math.max(0, definition.TurretOffset.y) : 0) * scale;
                    float3 iconPosition = upright + new float3(0, iconLift + .16f * scale, 0) - .08f * zoom.CameraForward;
                    return (LocalTransform.FromPositionRotationScale(iconPosition, billboard, zoom.IconWorldScale),
                        zoom.TacticalIconAlpha);
            }
        }
    }

    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(UpdatePresentationSystemGroup))]
    public partial struct UnitVisualSystem : ISystem
    {
        private FixedList128Bytes<float3> seatPalette;
        private int lastObserver;

        internal static StrategicZoomSingleton DefaultZoom => new()
        {
            World25DAlpha = 1f, IconWorldScale = 1f,
            CameraRight = new float3(1, 0, 0), CameraUp = new float3(0, 1, 0), CameraForward = new float3(0, 0, 1)
        };

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<UnitCatalogSingleton>();
            lastObserver = -2;
            for (byte seat = 0; seat < 8; seat++)
                seatPalette.Add(UnitSeatColor.FromSeat(seat).Value.xyz);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            var zoom = SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var currentZoom) ? currentZoom : DefaultZoom;
            int team = SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var observer) ? observer.TeamIndex : -1;
            SystemAPI.TryGetSingleton<SpectatorDisplay>(out var display);
            if (display.CleanView) zoom.TacticalIconAlpha = 0;
            // Wreckage has no optical identification. Never expose a former enemy's silhouette.
            if (team != lastObserver)
            {
                foreach (var (owner, visual) in SystemAPI.Query<RefRO<UnitSeatTeam>, RefRW<UnitVisualParams>>().WithAll<Wreckage>())
                    visual.ValueRW.Value.x = team < 0 || team == owner.ValueRO.TeamIndex ? 1 : 0;
                lastObserver = team;
            }
            var intel = SystemAPI.GetComponentLookup<TeamIntel>(true);
            bool hasMap = SystemAPI.TryGetSingleton<RtsDemo.Map.MapBlueprintSingleton>(out var map);
            float elapsed = (float)SystemAPI.Time.ElapsedTime;
            float pulse = .5f + math.frac(elapsed);
            float breathing = 1f + .03f * math.sin(2f * math.PI * 2.4f * elapsed);
            var mothers = SystemAPI.GetComponentLookup<MotherMassState>(true);
            var connections = SystemAPI.GetComponentLookup<LatticeConnection>(true);
            var transportBays = SystemAPI.GetComponentLookup<AtlasTransportBayState>(true);
            var writer = new LayerWriter
            {
                Shifts = SystemAPI.GetComponentLookup<IconShift>(true),
                Zoom = zoom,
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(),
                WorldTransforms = SystemAPI.GetComponentLookup<LocalToWorld>(),
                Meshes = SystemAPI.GetComponentLookup<MaterialMeshInfo>(),
                Colors = SystemAPI.GetComponentLookup<UnitSeatColor>(),
                VisualParams = SystemAPI.GetComponentLookup<UnitVisualParams>()
            };

            var colors = seatPalette;
            if (display.CommonColor)
            {
                var common = Palette.ToFloat4(Palette.GetColor(UnitSeatColor.CommonTint)).xyz;
                for (int i = 0; i < colors.Length; i++) colors[i] = common;
            }
            using var schedule = StageDiagnostics.Measure(Stage.PresentationSchedule);
            bool live = SystemAPI.TryGetSingleton<MatchState>(out var match);
            state.Dependency = new HideEmbarkedLayers { writer = writer }.ScheduleParallel(state.Dependency);
            state.Dependency = new UpdateLayers
            {
                sampleMotion = live && SystemAPI.HasSingleton<IntelObserverSingleton>(), tick = match.Tick, time = SystemAPI.Time.ElapsedTime,
                catalog = catalog, zoom = zoom, team = team, intel = intel, hasMap = hasMap, map = map,
                mothers = mothers, connections = connections, transportBays = transportBays, seatPalette = colors,
                cleanView = display.CleanView, pulse = pulse, breathing = breathing, writer = writer
            }.ScheduleParallel(state.Dependency);
        }

        [BurstCompile, WithAll(typeof(EmbarkedState))]
        private partial struct HideEmbarkedLayers : IJobEntity
        {
            public LayerWriter writer;

            private void Execute(in UnitLayerLinks links)
            {
                writer.Apply(links.ShadowEntity, default, default);
                writer.Apply(links.ChassisEntity, default, default);
                if (links.TurretEntity != Entity.Null) writer.Apply(links.TurretEntity, default, default);
                writer.Apply(links.IconEntity, default, default);
                writer.Apply(links.RadarSquare, default, default);
                writer.Apply(links.RadarHeading, default, default);
                writer.Apply(links.SonarDiamond, default, default);
                writer.Apply(links.SonarRings, default, default);
            }
        }

        [BurstCompile, WithNone(typeof(EmbarkedState))]
        private partial struct UpdateLayers : IJobEntity
        {
            public BlobAssetReference<UnitCatalogBlob> catalog;
            public StrategicZoomSingleton zoom;
            public RtsDemo.Map.MapBlueprintSingleton map;
            public int team;
            public bool hasMap, cleanView;
            public bool sampleMotion;
            public uint tick;
            public double time;
            public float pulse, breathing;
            public FixedList128Bytes<float3> seatPalette;
            [ReadOnly] public ComponentLookup<TeamIntel> intel;
            [ReadOnly] public ComponentLookup<MotherMassState> mothers;
            [ReadOnly] public ComponentLookup<LatticeConnection> connections;
            [ReadOnly] public ComponentLookup<AtlasTransportBayState> transportBays;
            public LayerWriter writer;

            private void Execute(Entity entity, in UnitIdentity identity, in UnitSeatTeam seat, in UnitPose pose,
                in UnitTurretYaw turret, in UnitVisualState visual, in UnitLayerLinks links, ref UnitPoseSamples samples)
            {
                var definition = catalog.Value.GetByIndex(identity.CatalogIndex);
                // 升阶、起降和潜入水下都发生在同一实体上，目录只记录出厂时的形态。
                definition.Identity = identity;
                intel.TryGetComponent(entity, out var contacts);
                int teams = Observation.Teams(seat.TeamIndex, contacts);
                bool identified = Observation.Allows(teams, team);
                IntelEcho echo = identified ? default : contacts.ForTeam(team);
                var unitVisual = visual;
                if (mothers.TryGetComponent(entity, out var mother))
                    unitVisual.VisualScale *= MotherMassRules.Scale(mother.CurrentMass) * breathing;
                var body = pose;
                var aim = turret;
                if (sampleMotion)
                {
                    // Seed before the first step, also refreshing permission while paused.
                    samples.Observe(tick, time, team, teams, body, aim);
                    // A newly attached mesh may be drawn before its first fixed step.
                    if (!samples.Sight.Published)
                        samples.Sight = new ObserverSight(tick, team, teams, contacts);
                    samples.Interpolate(time, ref body, ref aim);
                }
                var localZoom = zoom;
                if (samples.Detail != UnitDetail.Legacy)
                {
                    bool symbol = samples.Detail == UnitDetail.Symbol;
                    localZoom.World25DAlpha = symbol ? 0 : 1;
                    localZoom.TacticalIconAlpha = symbol && !cleanView ? 1 : 0;
                }
                float landing = identified && identity.Domain == CombatDomain.Air &&
                    transportBays.TryGetComponent(entity, out var bay) ? bay.LandingProgress : 0f;
                var layerPose = identified ? new UnitLayerPose(definition, body, aim, unitVisual, localZoom, map, landing) : default;
                var neutral = new float4(1);
                var color = identified ? new float4(seatPalette[seat.SeatIndex], 1f) : neutral;
                var layers = links;
                writer.Apply(layers.ShadowEntity, identified && !samples.CastShadow ?
                    layerPose.Get(UnitLayerKind.Shadow) : default, color);
                bool dormant = identified && connections.TryGetComponent(entity,out var connection) && connection.Disconnected;
                // 仅模型层使用 w 标记选中轮廓。图标、声呐回波和雷达标记不接收它。
                bool highlight = identified && !cleanView && entity == zoom.SelectedUnit &&
                    team >= 0 && team == seat.TeamIndex && samples.Continuity == zoom.SelectionContinuity &&
                    samples.Sight.At(tick, team) == ObserverContact.Identified &&
                    (identity.Domain == CombatDomain.Submerged || identity.WalksOnSeabed) &&
                    hasMap && map.Blueprint.IsCreated && map.Blueprint.Value.HeightField.HasCompetitiveEnvironment &&
                    !body.Surfaced && body.Elevation < map.Blueprint.Value.WaterY;
                writer.Apply(layers.ChassisEntity, identified ? layerPose.Get(UnitLayerKind.Chassis) : default,
                    color, dormant, layerPose.HullDepth, parameters: new float3(0, 0, highlight ? 1 : 0));
                if (layers.TurretEntity != Entity.Null)
                    writer.Apply(layers.TurretEntity, identified ? layerPose.Get(UnitLayerKind.Turret) : default, color,dormant);
                if (identified && identity.Faction == Faction.Atlas && localZoom.TacticalIconAlpha > .001f)
                    writer.UpdateSymbol(layers.IconEntity, identity);
                writer.Apply(layers.IconEntity, identified ? layerPose.Get(UnitLayerKind.TacticalIcon) : default,
                    color, billboard: true, anchor: layerPose.IconAnchor,
                    parameters: identified && samples.Detail == UnitDetail.Symbol ? samples.IconPose : default);
                bool sonar = !cleanView && !identified && (echo.Mask & IntelMask.Sonar) != 0;
                bool radar = !cleanView && !identified && !sonar && (echo.Mask & IntelMask.Radar) != 0;
                var billboard = new quaternion(new float3x3(zoom.CameraRight,zoom.CameraUp,math.cross(zoom.CameraRight,zoom.CameraUp)));
                float surface = 0;
                if ((radar || sonar) && hasMap)
                {
                    if (!map.Blueprint.Value.HeightField.TryHeight(echo.Position, out surface))
                        MapQuery.TryGetSurfaceHeight(ref map.Blueprint.Value, echo.Position, out surface);
                    surface = math.max(surface,map.Blueprint.Value.WaterY);
                }
                var marker = LocalTransform.FromPositionRotationScale(new float3(echo.Position.x,surface+.15f,echo.Position.y),
                    billboard,zoom.IconWorldScale);
                if (!radar && !sonar) marker = default;
                writer.Apply(layers.RadarSquare,(marker,radar ? 1f : 0f),neutral,billboard: true, anchor: marker.Position);
                writer.Apply(layers.SonarDiamond,(marker,sonar ? 1f : 0f),neutral,billboard: true, anchor: marker.Position);
                var heading = marker;
                float3 velocity = new(echo.Velocity.x,0,echo.Velocity.y);
                float2 projected = new(math.dot(velocity,zoom.CameraRight),math.dot(velocity,zoom.CameraUp));
                heading.Rotation = math.mul(billboard,quaternion.RotateZ(math.atan2(projected.y,projected.x)));
                writer.Apply(layers.RadarHeading,(heading,radar && math.lengthsq(projected)>0 ? 1f : 0f),neutral,
                    billboard: true, anchor: marker.Position);
                marker.Scale *= pulse;
                writer.Apply(layers.SonarRings,(marker,sonar ? 1f : 0f),neutral,billboard: true, anchor: marker.Position);
            }
        }

        private struct LayerWriter
        {
            [ReadOnly] public ComponentLookup<IconShift> Shifts;
            public StrategicZoomSingleton Zoom;
            [NativeDisableParallelForRestriction] public ComponentLookup<LocalTransform> Transforms;
            [NativeDisableParallelForRestriction] public ComponentLookup<LocalToWorld> WorldTransforms;
            [NativeDisableParallelForRestriction] public ComponentLookup<UnitSeatColor> Colors;
            [NativeDisableParallelForRestriction] public ComponentLookup<UnitVisualParams> VisualParams;
            [NativeDisableParallelForRestriction] public ComponentLookup<MaterialMeshInfo> Meshes;

            public void UpdateSymbol(Entity icon, in UnitIdentity identity)
            {
                var shape = TacticalIconClassifier.Classify(identity.Domain, identity.Role, identity.IsCommandCore);
                int index = UnitMeshLibrary.GetTacticalIconIndex(shape, identity.Tier, identity.Faction);
                var next = UnitMeshLibrary.GetMaterialMeshInfo(index);
                if (Meshes[icon].Mesh != next.Mesh) Meshes[icon] = next;
            }

            public void Apply(Entity entity, (LocalTransform Transform, float Alpha) layer, float4 color,
                bool dormant = false, float hullDepth = 0, bool billboard = false, float3 anchor = default,
                float3 parameters = default)
            {
                Transforms[entity] = layer.Transform;
                if (billboard && layer.Alpha > .001f)
                {
                    // Keep the logical anchor. Only the draw matrix moves onto the
                    // unobstructed plane, with homogeneous w normalized at the focus.
                    var delta = anchor - Zoom.CameraFocus;
                    float depth = math.dot(delta, Zoom.CameraForward);
                    float w = 1 + Zoom.ProjectionSlope * depth;
                    float planeW = 1 + Zoom.ProjectionSlope * Zoom.BillboardDepth;
                    if (w <= 0) layer.Alpha = 0;
                    else
                    {
                        layer.Transform.Position = Zoom.CameraFocus + Zoom.CameraForward * Zoom.BillboardDepth
                            + (delta - Zoom.CameraForward * depth) * (planeW / w);
                        layer.Transform.Scale *= planeW;
                        if (Shifts.TryGetComponent(entity, out var shift))
                        {
                            if (shift.Folded) layer.Alpha = 0;
                            layer.Transform.Position += layer.Transform.Scale *
                                (Zoom.CameraRight * shift.Value.x + Zoom.CameraUp * shift.Value.y);
                        }
                    }
                }
                WorldTransforms[entity] = UnitLayerPose.RenderMatrix(layer, hullDepth);
                if (dormant)
                {
                    var grey = Palette.GetColor(PaletteToken.DormantGrey);
                    color = Palette.ToFloat4(grey);
                }
                if (math.any(Colors[entity].Value != color))
                    Colors[entity] = new UnitSeatColor { Value = color };
                if (dormant) parameters.x = 1;
                VisualParams[entity] = new UnitVisualParams { Value = new float4(layer.Alpha, parameters) };
            }
        }
    }
}

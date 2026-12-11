using System;
using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine.Rendering;

namespace RtsDemo.Presentation
{
    [WriteGroup(typeof(LocalToWorld))]
    internal struct UnitRenderTransform : IComponentData { }

    public static class UnitPresentationSpawner
    {
        public static Entity SpawnUnit(EntityManager manager, ref UnitCatalogBlob catalog, ushort unitId,
            byte seatIndex, UnitPose pose, float turretWorldYaw, UnitMeshLibrary meshLibrary)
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
                Attach(manager,unit,definition,meshLibrary);
            }
            catch
            {
                DestroyUnit(manager,unit);
                throw;
            }
            return unit;
        }

        public static void Attach(EntityManager manager, Entity unit, UnitDefinitionBlob definition, UnitMeshLibrary meshLibrary)
        {
            var identity = definition.Identity;
            var seatColor = UnitSeatColor.FromSeat(manager.GetComponentData<UnitSeatTeam>(unit).SeatIndex);
            var pose = manager.GetComponentData<UnitPose>(unit);
            var turret = manager.GetComponentData<UnitTurretYaw>(unit);
            var visual = new UnitVisualState { VisualScale = 1f };
            manager.AddComponentData(unit,visual);
            manager.AddComponent<UnitLayerLinks>(unit);
            var shape = TacticalIconClassifier.Classify(identity.Domain, identity.Role, identity.IsCommandCore);
            var layers = new UnitLayerLinks();
            CreateLayer(ref layers.ShadowEntity, UnitLayerKind.Shadow, UnitMeshLibrary.GetShadowIndex(identity.Faction));
            CreateLayer(ref layers.ChassisEntity, UnitLayerKind.Chassis,
                UnitMeshLibrary.GetChassisIndex(identity.Faction, identity.Domain, identity.IsCommandCore));
            if (identity.HasTurret)
                CreateLayer(ref layers.TurretEntity, UnitLayerKind.Turret, UnitMeshLibrary.GetTurretIndex(identity.Faction));
            CreateLayer(ref layers.IconEntity, UnitLayerKind.TacticalIcon,
                UnitMeshLibrary.GetTacticalIconIndex(shape, identity.Tier));

            void CreateLayer(ref Entity slot, UnitLayerKind kind, int meshIndex)
            {
                slot = manager.CreateEntity(typeof(LocalTransform), typeof(UnitRenderTransform),
                    typeof(UnitSeatColor), typeof(UnitVisualParams), typeof(UnitLayerTag));
                manager.SetComponentData(unit, layers);
                manager.SetComponentData(slot, new UnitLayerTag { OwnerUnit = unit, Kind = kind });
                RenderMeshUtility.AddComponents(slot, manager, new RenderMeshDescription(ShadowCastingMode.Off),
                    meshLibrary.RenderMeshes, UnitMeshLibrary.GetMaterialMeshInfo(meshIndex));
                var layer = new UnitLayerPose(definition, pose, turret, visual, UnitVisualSystem.DefaultZoom).Get(kind);
                manager.SetComponentData(slot, layer.Transform);
                manager.SetComponentData(slot, new LocalToWorld { Value = layer.Transform.ToMatrix() });
                manager.SetComponentData(slot, seatColor);
                manager.SetComponentData(slot, new UnitVisualParams { Value = new float4(layer.Alpha, 0, 0, 0) });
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

        public UnitLayerPose(UnitDefinitionBlob definition, UnitPose pose, UnitTurretYaw turret,
            UnitVisualState visual, StrategicZoomSingleton zoom)
        {
            this.definition = definition;
            this.pose = pose;
            this.turret = turret;
            this.zoom = zoom;
            scale = definition.ChassisRadius * visual.VisualScale;
        }

        public (LocalTransform Transform, float Alpha) Get(UnitLayerKind kind)
        {
            var domain = definition.Identity.Domain;
            float3 basePosition = new(pose.Position.x, pose.Elevation, pose.Position.y);
            var heading = quaternion.RotateY(pose.HeadingRadians);
            bool submerged = domain == CombatDomain.Submerged;
            bool air = domain == CombatDomain.Air;
            float3 chassis = basePosition + new float3(0, .06f + (air ? 2f * scale : 0f), 0);
            float bodyAlpha = zoom.World25DAlpha * (submerged ? .58f : 1f);

            switch (kind)
            {
                case UnitLayerKind.Shadow:
                    // Use one reference pixel unit for both shadow offsets, scaled with the chassis.
                    float shift = (air ? 14f : 3f) * (.06f * scale);
                    return (LocalTransform.FromPositionRotationScale(
                            basePosition + new float3(shift, .025f, -shift), heading, scale),
                        submerged ? 0f : zoom.World25DAlpha);
                case UnitLayerKind.Chassis:
                    return (LocalTransform.FromPositionRotationScale(chassis, heading, scale), bodyAlpha);
                case UnitLayerKind.Turret:
                    float3 turretPosition = chassis + math.rotate(heading, definition.TurretOffset * scale);
                    turretPosition.y = math.max(chassis.y, turretPosition.y) + .035f * scale;
                    return (LocalTransform.FromPositionRotationScale(turretPosition,
                        quaternion.RotateY(turret.WorldYawRadians), scale), bodyAlpha);
                default:
                    var billboard = new quaternion(new float3x3(zoom.CameraRight, zoom.CameraUp,
                        math.cross(zoom.CameraRight, zoom.CameraUp)));
                    float iconLift = (definition.Identity.HasTurret ? math.max(0, definition.TurretOffset.y) : 0) * scale;
                    float3 iconPosition = chassis + new float3(0, iconLift + .16f * scale, 0) - .08f * zoom.CameraForward;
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

        internal static StrategicZoomSingleton DefaultZoom => new()
        {
            World25DAlpha = 1f, IconWorldScale = 1f,
            CameraRight = new float3(1, 0, 0), CameraUp = new float3(0, 1, 0), CameraForward = new float3(0, 0, 1)
        };

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<UnitCatalogSingleton>();
            for (byte seat = 0; seat < 8; seat++)
                seatPalette.Add(UnitSeatColor.FromSeat(seat).Value.xyz);
        }

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            var zoom = SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var currentZoom) ? currentZoom : DefaultZoom;
            var writer = new LayerWriter
            {
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(),
                WorldTransforms = SystemAPI.GetComponentLookup<LocalToWorld>(),
                Colors = SystemAPI.GetComponentLookup<UnitSeatColor>(),
                VisualParams = SystemAPI.GetComponentLookup<UnitVisualParams>()
            };

            foreach (var (identity, seat, pose, turret, visual, links) in SystemAPI.Query<RefRO<UnitIdentity>,
                         RefRO<UnitSeatTeam>, RefRO<UnitPose>, RefRO<UnitTurretYaw>, RefRO<UnitVisualState>,
                         RefRO<UnitLayerLinks>>())
            {
                var definition = catalog.Value.GetByIndex(identity.ValueRO.CatalogIndex);
                var layerPose = new UnitLayerPose(definition, pose.ValueRO, turret.ValueRO, visual.ValueRO, zoom);
                var color = new float4(seatPalette[seat.ValueRO.SeatIndex], 1f);
                var layers = links.ValueRO;
                writer.Apply(layers.ShadowEntity, layerPose.Get(UnitLayerKind.Shadow), color);
                writer.Apply(layers.ChassisEntity, layerPose.Get(UnitLayerKind.Chassis), color);
                if (layers.TurretEntity != Entity.Null)
                    writer.Apply(layers.TurretEntity, layerPose.Get(UnitLayerKind.Turret), color);
                writer.Apply(layers.IconEntity, layerPose.Get(UnitLayerKind.TacticalIcon), color);
            }
        }

        private struct LayerWriter
        {
            public ComponentLookup<LocalTransform> Transforms;
            public ComponentLookup<LocalToWorld> WorldTransforms;
            public ComponentLookup<UnitSeatColor> Colors;
            public ComponentLookup<UnitVisualParams> VisualParams;

            public void Apply(Entity entity, (LocalTransform Transform, float Alpha) layer, float4 color)
            {
                Transforms[entity] = layer.Transform;
                WorldTransforms[entity] = new LocalToWorld { Value = layer.Transform.ToMatrix() };
                if (math.any(Colors[entity].Value != color))
                    Colors[entity] = new UnitSeatColor { Value = color };
                VisualParams[entity] = new UnitVisualParams { Value = new float4(layer.Alpha, 0, 0, 0) };
            }
        }
    }
}

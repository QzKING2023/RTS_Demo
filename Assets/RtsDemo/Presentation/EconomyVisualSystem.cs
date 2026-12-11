using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Burst;
using UnityEngine;
using System.Collections.Generic;
using RtsDemo.Map;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;

namespace RtsDemo.Presentation
{
    public sealed class LatticeOverlayRenderer
    {
        public EconomyVisualMeshLibrary Library;
        public Camera Camera;
    }

    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class LatticeOverlaySystem : SystemBase
    {
        private readonly Dictionary<uint,(float3 socket,byte seat)> visible = new();
        private Entity lastMatch;
        private uint lastTick;
        private double tickTime;

        private Entity match;
        private LatticeOverlayRenderer renderer;

        public void Bind(Entity owner, LatticeOverlayRenderer overlay)
        {
            match = owner;
            renderer = overlay;
        }

        protected override void OnUpdate()
        {
            if (renderer == null) return;
            if (!EntityManager.Exists(match))
            {
                renderer = null;
                visible.Clear();
                return;
            }
            var camera = renderer.Camera != null ? renderer.Camera : Camera.main;
            if (camera == null) return;
            var state = EntityManager.GetComponentData<MatchState>(match);
            double now = SystemAPI.Time.ElapsedTime;
            if (match != lastMatch || state.Tick != lastTick)
            {
                lastMatch = match;
                lastTick = state.Tick;
                tickTime = now;
            }
            bool hasZoom = SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var zoom);
            float size = hasZoom && zoom.OrthographicSize > 0 ? zoom.OrthographicSize : camera.orthographicSize;
            float pixel = 2 * math.max(.01f,size) / (camera.pixelHeight > 0 ? camera.pixelHeight : 1080);
            bool badges = hasZoom && zoom.DiegeticBadgesVisible != 0;
            int team = SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var observer) ? observer.TeamIndex : -1;
            float water = SystemAPI.TryGetSingleton<MapBlueprintSingleton>(out var map) ? map.Blueprint.Value.WaterY : float.MinValue;
            var intel = SystemAPI.GetComponentLookup<TeamIntel>(true);
            var connections = SystemAPI.GetComponentLookup<LatticeConnection>(true);
            visible.Clear();
            foreach (var (id,owner,pose,hp,entity) in SystemAPI.Query<RefRO<SimId>,RefRO<UnitSeatTeam>,RefRO<UnitPose>,RefRO<Health>>().WithEntityAccess())
            {
                if (hp.ValueRO.Current <= 0 || (team >= 0 && team != owner.ValueRO.TeamIndex &&
                    (!intel.TryGetComponent(entity,out var contact) || (contact.ForTeam(team).Mask & IntelMask.Optical) == 0))) continue;
                float3 point = new(pose.ValueRO.Position.x,math.max(water,pose.ValueRO.Elevation),pose.ValueRO.Position.y);
                visible[id.ValueRO.Value] = (point + new float3(0,1,0),owner.ValueRO.SeatIndex);
                if (badges && connections.TryGetComponent(entity,out var connection))
                    renderer.Library.DrawNetworkBadge(camera,point + new float3(0,.06f,-2),connection.Hops);
            }
            foreach (var edge in EntityManager.GetBuffer<LatticeLink>(match,true))
            {
                if (!visible.TryGetValue(edge.FromId,out var a) || !visible.TryGetValue(edge.ToId,out var b)) continue;
                float t = math.saturate((edge.Hops-1)*.5f);
                renderer.Library.DrawStrip(camera,a.socket,b.socket,pixel*math.lerp(3.2f,1.6f,t),math.lerp(.88f,.48f,t),a.seat);
            }
            foreach (var shot in EntityManager.GetBuffer<LaserLance>(match,true))
            {
                uint age = state.Tick-shot.Tick;
                if (age >= 3 || (state.Finished && now-tickTime >= (3-age)/(double)MatchState.TickRate)) continue;
                if (team >= 0 && !(visible.ContainsKey(shot.SourceId) && visible.ContainsKey(shot.HitId))) continue;
                renderer.Library.DrawStrip(camera,shot.Start,shot.End,3*pixel,1,shot.SeatIndex);
            }
        }
    }

    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(UpdatePresentationSystemGroup))]
    public partial struct EconomyVisualSystem : ISystem
    {
        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            uint stalledSeats = 0;
            if (SystemAPI.TryGetSingletonBuffer<SeatEconomy>(out var seats, true))
                foreach (var seat in seats)
                    if (seat.EnergyStalled) stalledSeats |= 1u << seat.SeatIndex;
            bool hasZoom = SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var zoom);
            bool badges = hasZoom && zoom.DiegeticBadgesVisible != 0;
            float worldAlpha = hasZoom ? zoom.World25DAlpha : 1f;
            int team = SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var observer) ? observer.TeamIndex : -1;
            var intel = SystemAPI.GetComponentLookup<TeamIntel>(true);
            var shields = SystemAPI.GetComponentLookup<EnergyShield>(true);
            var consumers = SystemAPI.GetComponentLookup<EnergyConsumer>(true);
            var writer = new LayerWriter
            {
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(),
                Matrices = SystemAPI.GetComponentLookup<LocalToWorld>(),
                Visuals = SystemAPI.GetComponentLookup<UnitVisualParams>(),
                Meshes = SystemAPI.GetComponentLookup<MaterialMeshInfo>()
            };
            foreach (var (pose, owner, identity, links, entity) in SystemAPI.Query<RefRO<UnitPose>,
                RefRO<UnitSeatTeam>, RefRO<UnitIdentity>, RefRO<EconomyVisualLinks>>().WithEntityAccess())
            {
                bool identified = Identified(team, owner.ValueRO.TeamIndex, entity, intel);
                var position = new float3(pose.ValueRO.Position.x, pose.ValueRO.Elevation, pose.ValueRO.Position.y);
                var layers = links.ValueRO;
                if (shields.TryGetComponent(entity, out var shield))
                {
                    var dome = LocalTransform.FromPositionRotationScale(position, quaternion.identity, shield.Radius);
                    writer.Apply(layers.Dome, dome, identified && shield.Mode == ShieldMode.Active ? 1f : 0f);
                    writer.Apply(layers.Alarm, dome, identified && shield.Mode == ShieldMode.EnergyStalled ? 1f : 0f);
                }
                bool stalled = identity.ValueRO.IsCommandCore
                    ? (stalledSeats & (1u << owner.ValueRO.SeatIndex)) != 0
                    : consumers.TryGetComponent(entity, out var consumer) && consumer.Stalled;
                float3 badgeOffset = new(0, .04f, -1.6f);
                writer.Apply(layers.Badge, LocalTransform.FromPosition(position + badgeOffset),
                    identified && badges && stalled ? 1f : 0f);
            }

            foreach (var (pose, owner, factory, links, entity) in SystemAPI.Query<RefRO<UnitPose>,
                RefRO<UnitSeatTeam>, RefRO<UniversalFactoryState>, RefRO<UniversalFactoryVisualLinks>>().WithEntityAccess())
            {
                bool identified = Identified(team, owner.ValueRO.TeamIndex, entity, intel);
                UpdateFactory(pose.ValueRO, factory.ValueRO, links.ValueRO,
                    identified ? worldAlpha : 0f, identified && badges, ref writer);
            }
        }

        private static bool Identified(int team, int ownerTeam, Entity unit, ComponentLookup<TeamIntel> intel) =>
            team < 0 || team == ownerTeam ||
            (intel.TryGetComponent(unit, out var contact) && (contact.ForTeam(team).Mask & IntelMask.Optical) != 0);

        private static void UpdateFactory(UnitPose pose, UniversalFactoryState factory, UniversalFactoryVisualLinks layers,
            float worldAlpha, bool badges, ref LayerWriter writer)
        {
            var position = new float3(pose.Position.x, pose.Elevation, pose.Position.y);
            var heading = quaternion.RotateY(pose.HeadingRadians);
            var berth = LocalTransform.FromPositionRotation(position + math.rotate(heading, new float3(.64f, .07f, 0)), heading);
            var module = factory.ActiveModule;
            writer.Apply(layers.GantryLand, berth, module == FactoryModuleKind.Land ? worldAlpha : 0f);
            writer.Apply(layers.GantryAir, berth, module == FactoryModuleKind.Air ? worldAlpha : 0f);
            writer.Apply(layers.GantryNaval, berth, module == FactoryModuleKind.Naval ? worldAlpha : 0f);

            float progress = math.saturate(factory.RetoolProgress);
            bool showRing = module != FactoryModuleKind.None &&
                (factory.RetoolFlashTicks > 0 || (factory.ActiveOrderId != 0 && progress > 0f));
            var ring = berth;
            ring.Position.y += .015f;
            float ringStrength = factory.RetoolFlashTicks > 0 ? 1f : math.lerp(.35f, 1f, progress);
            writer.Apply(layers.ProgressRing, ring, showRing ? worldAlpha * ringStrength : 0f);

            float badgeAlpha = badges && module != FactoryModuleKind.None ? 1f : 0f;
            var badge = position + new float3(0, .045f, -2.43f);
            writer.Apply(layers.BadgeBg, LocalTransform.FromPosition(badge), badgeAlpha);
            var label = LocalTransform.FromPosition(badge + new float3(-1.07f, .025f, -.043f));
            writer.Apply(layers.LabelLand, label, module == FactoryModuleKind.Land ? badgeAlpha : 0f);
            writer.Apply(layers.LabelAir, label, module == FactoryModuleKind.Air ? badgeAlpha : 0f);
            writer.Apply(layers.LabelNaval, label, module == FactoryModuleKind.Naval ? badgeAlpha : 0f);
            var bar = LocalTransform.FromPosition(badge + new float3(-1.08f, .025f, -.155f));
            writer.Apply(layers.ProgressFill, bar, progress > 0f ? badgeAlpha : 0f, 2.16f * progress);

            int percent = (int)math.clamp(math.round(progress * 100f), 0f, 100f);
            var digits = label;
            digits.Position.x = badge.x + .23f;
            writer.Digit(layers.DigitHundreds, digits, percent / 100, percent >= 100 ? badgeAlpha : 0f);
            digits.Position.x += .22f;
            writer.Digit(layers.DigitTens, digits, percent / 10 % 10, percent >= 10 ? badgeAlpha : 0f);
            digits.Position.x += .22f;
            writer.Digit(layers.DigitOnes, digits, percent % 10, badgeAlpha);
            digits.Position.x += .22f;
            writer.Apply(layers.PercentGlyph, digits, badgeAlpha);
        }

        private struct LayerWriter
        {
            public ComponentLookup<LocalTransform> Transforms;
            public ComponentLookup<LocalToWorld> Matrices;
            public ComponentLookup<UnitVisualParams> Visuals;
            public ComponentLookup<MaterialMeshInfo> Meshes;

            public void Apply(Entity layer, LocalTransform transform, float alpha, float width = 1f)
            {
                if (layer == Entity.Null) return;
                Transforms[layer] = transform;
                var matrix = transform.ToMatrix();
                matrix.c0 *= width;
                Matrices[layer] = new LocalToWorld { Value = matrix };
                Visuals[layer] = new UnitVisualParams { Value = new float4(alpha, 0, 0, 0) };
            }

            public void Digit(Entity layer, LocalTransform transform, int digit, float alpha)
            {
                if (layer == Entity.Null) return;
                var mesh = MaterialMeshInfo.FromRenderMeshArrayIndices(0, EconomyVisualMeshLibrary.DigitStartIndex + digit);
                if (Meshes[layer].Mesh != mesh.Mesh) Meshes[layer] = mesh;
                Apply(layer, transform, alpha);
            }
        }
    }
}

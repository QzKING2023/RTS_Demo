using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Burst;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;

namespace RtsDemo.Presentation
{
    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(UpdatePresentationSystemGroup))]
    public partial struct EconomyVisualSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<SeatEconomy>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            var seats = SystemAPI.GetSingletonBuffer<SeatEconomy>(true);
            uint stalledSeats = 0;
            foreach (var seat in seats)
                if (seat.EnergyStalled) stalledSeats |= 1u << seat.SeatIndex;
            bool badges = SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var zoom) &&
                zoom.DiegeticBadgesVisible != 0;
            int team = SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var observer) ? observer.TeamIndex : -1;
            var intel = SystemAPI.GetComponentLookup<TeamIntel>(true);
            var shields = SystemAPI.GetComponentLookup<EnergyShield>(true);
            var consumers = SystemAPI.GetComponentLookup<EnergyConsumer>(true);
            var transforms = SystemAPI.GetComponentLookup<LocalTransform>();
            var matrices = SystemAPI.GetComponentLookup<LocalToWorld>();
            var visuals = SystemAPI.GetComponentLookup<UnitVisualParams>();
            foreach (var (pose, owner, identity, links, entity) in SystemAPI.Query<RefRO<UnitPose>,
                RefRO<UnitSeatTeam>, RefRO<UnitIdentity>, RefRO<EconomyVisualLinks>>().WithEntityAccess())
            {
                bool identified = team < 0 || team == owner.ValueRO.TeamIndex ||
                    (intel.TryGetComponent(entity,out var contact) && (contact.ForTeam(team).Mask & IntelMask.Optical) != 0);
                var position = new float3(pose.ValueRO.Position.x, pose.ValueRO.Elevation, pose.ValueRO.Position.y);
                var layers = links.ValueRO;
                if (shields.TryGetComponent(entity, out var shield))
                {
                    var dome = LocalTransform.FromPositionRotationScale(position, quaternion.identity, shield.Radius);
                    Apply(layers.Dome, dome, identified && shield.Mode == ShieldMode.Active, transforms, matrices, visuals);
                    Apply(layers.Alarm, dome, identified && shield.Mode == ShieldMode.EnergyStalled, transforms, matrices, visuals);
                }
                bool stalled = identity.ValueRO.IsCommandCore
                    ? (stalledSeats & (1u << owner.ValueRO.SeatIndex)) != 0
                    : consumers.TryGetComponent(entity, out var consumer) && consumer.Stalled;
                float3 badgeOffset = new(0, .04f, -1.6f);
                Apply(layers.Badge, LocalTransform.FromPosition(position + badgeOffset),
                    identified && badges && stalled, transforms, matrices, visuals);
            }
        }

        private static void Apply(Entity layer, LocalTransform transform, bool visible,
            ComponentLookup<LocalTransform> transforms, ComponentLookup<LocalToWorld> matrices,
            ComponentLookup<UnitVisualParams> visuals)
        {
            if (layer == Entity.Null) return;
            transforms[layer] = transform;
            matrices[layer] = new LocalToWorld { Value = transform.ToMatrix() };
            visuals[layer] = new UnitVisualParams { Value = new float4(visible ? 1 : 0, 0, 0, 0) };
        }
    }
}

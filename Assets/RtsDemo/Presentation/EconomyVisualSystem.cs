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
        private readonly HashSet<uint> endpoints = new();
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
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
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
            SystemAPI.TryGetSingleton<SpectatorDisplay>(out var display);
            bool badges = !display.CleanView && hasZoom && zoom.DiegeticBadgesVisible != 0;
            var links = EntityManager.GetBuffer<LatticeLink>(match,true);
            var lances = EntityManager.GetBuffer<LaserLance>(match,true);
            if (!badges && (display.CleanView || links.Length == 0) && lances.Length == 0) return;
            endpoints.Clear();
            for (int i = 0; !display.CleanView && i < links.Length; i++)
            {
                var edge = links[i];
                endpoints.Add(edge.FromId);
                endpoints.Add(edge.ToId);
            }
            foreach (var shot in lances)
            {
                uint age = state.Tick - shot.Tick;
                if (age >= 3 || (state.Finished && now-tickTime >= (3-age)/(double)MatchState.TickRate)) continue;
                endpoints.Add(shot.SourceId);
                endpoints.Add(shot.HitId);
            }
            int team = SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var observer) ? observer.TeamIndex : -1;
            SystemAPI.TryGetSingleton<MapBlueprintSingleton>(out var map);
            var intel = SystemAPI.GetComponentLookup<TeamIntel>(true);
            var connections = SystemAPI.GetComponentLookup<LatticeConnection>(true);
            visible.Clear();
            foreach (var (id,owner,pose,hp,entity) in SystemAPI.Query<RefRO<SimId>,RefRO<UnitSeatTeam>,RefRO<UnitPose>,RefRO<Health>>().WithNone<EmbarkedState>().WithEntityAccess())
            {
                bool node = connections.TryGetComponent(entity,out var connection);
                if (!node && !endpoints.Contains(id.ValueRO.Value)) continue;
                if (hp.ValueRO.Current <= 0 || (team >= 0 && team != owner.ValueRO.TeamIndex &&
                    (!intel.TryGetComponent(entity,out var contact) || (contact.ForTeam(team).Mask & IntelMask.Optical) == 0))) continue;
                var point = EconomyVisualSystem.SurfacePoint(pose.ValueRO, map);
                visible[id.ValueRO.Value] = (point + new float3(0,1,0),owner.ValueRO.SeatIndex);
                if (badges && node)
                    renderer.Library.DrawNetworkBadge(camera,point + new float3(0,.06f,-2),connection.Hops);
            }
            for (int i = 0; !display.CleanView && i < links.Length; i++)
            {
                var edge = links[i];
                if (!visible.TryGetValue(edge.FromId,out var a) || !visible.TryGetValue(edge.ToId,out var b)) continue;
                float t = math.saturate((edge.Hops-1)*.5f);
                renderer.Library.DrawStrip(camera,a.socket,b.socket,pixel*math.lerp(3.2f,1.6f,t),math.lerp(.88f,.48f,t),display.Tint(a.seat));
            }
            var view = World.GetExistingSystemManaged<UnitAppearanceSystem>();
            foreach (var shot in lances)
            {
                uint age = state.Tick-shot.Tick;
                if (view != null && !view.CanShowShot(shot.ShotId)) continue;
                if (age >= 3 || (state.Finished && now-tickTime >= (3-age)/(double)MatchState.TickRate)) continue;
                if (team >= 0 && !(visible.ContainsKey(shot.SourceId) && visible.ContainsKey(shot.HitId))) continue;
                float3 start = view?.Origin(shot.SourceId, shot.Tick, shot.Start) ?? shot.Start;
                renderer.Library.DrawStrip(camera,start,shot.End,LanceWidth(camera,start,shot.End),1,display.Tint(shot.SeatIndex));
            }
        }

        // A detail camera may frame a much smaller area than the map zoom. For
        // perspective, measure the three-pixel strip at the visible beam's midpoint.
        private static float LanceWidth(Camera camera, Vector3 start, Vector3 end)
        {
            var projection = camera.projectionMatrix;
            float depth = Mathf.Max(camera.nearClipPlane, camera.WorldToViewportPoint((start + end) * .5f).z);
            float halfHeight = (projection.m33 - projection.m32 * depth) / projection.m11;
            return 3 * 2 * halfHeight / Mathf.Max(1, camera.pixelHeight);
        }
    }

    public readonly struct MotherMassOverlayState
    {
        public readonly float RimRadius;
        public readonly bool BadgeVisible, FeedingParticlesVisible;

        internal MotherMassOverlayState(float rimRadius, bool badgeVisible, bool feedingParticlesVisible)
        {
            RimRadius = rimRadius;
            BadgeVisible = badgeVisible;
            FeedingParticlesVisible = feedingParticlesVisible;
        }
    }

    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class AmalgamOverlaySystem : SystemBase
    {
        private readonly Dictionary<uint, (float3 Socket, MotherMassOverlayState State)> mothers = new();
        private readonly Dictionary<uint, uint> veins = new();
        private Entity match;
        private EconomyVisualMeshLibrary library;
        private Camera boundCamera;

        public void Bind(Entity owner, EconomyVisualMeshLibrary meshes, Camera camera)
        {
            match = owner;
            library = meshes;
            boundCamera = camera;
            mothers.Clear();
            veins.Clear();
        }

        public bool TryGetMotherVisual(uint motherId, out MotherMassOverlayState state)
        {
            bool visible = mothers.TryGetValue(motherId, out var mother);
            state = mother.State;
            return visible;
        }

        public bool TryGetBioVeinParent(uint cystId, out uint parentId) => veins.TryGetValue(cystId, out parentId);

        protected override void OnUpdate()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            mothers.Clear();
            veins.Clear();
            if (library == null || !EntityManager.Exists(match)) return;
            if (SystemAPI.TryGetSingleton<SpectatorDisplay>(out var display) && display.CleanView) return;
            var camera = boundCamera != null ? boundCamera : Camera.main;
            if (camera == null) return;

            uint tick = EntityManager.GetComponentData<MatchState>(match).Tick;
            int team = SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var observer) ? observer.TeamIndex : -1;
            bool hasZoom = SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var zoom);
            bool badges = hasZoom && zoom.DiegeticBadgesVisible != 0;
            float orthoSize = hasZoom && zoom.OrthographicSize > 0 ? zoom.OrthographicSize : camera.orthographicSize;
            float pixel = 2f * orthoSize / math.max(1, camera.pixelHeight);
            float elapsed = (float)SystemAPI.Time.ElapsedTime;
            bool hasMap = SystemAPI.TryGetSingleton<MapBlueprintSingleton>(out var map);
            float water = hasMap ? map.Blueprint.Value.WaterY : float.MinValue;
            var intel = SystemAPI.GetComponentLookup<TeamIntel>(true);

            foreach (var (id, owner, pose, hp, state, entity) in SystemAPI.Query<RefRO<SimId>,
                RefRO<UnitSeatTeam>, RefRO<UnitPose>, RefRO<Health>, RefRO<MotherMassState>>().WithNone<EmbarkedState>().WithEntityAccess())
            {
                if (hp.ValueRO.Current <= 0 || !EconomyVisualSystem.Identified(team, owner.ValueRO.TeamIndex, entity, intel))
                    continue;
                var mother = state.ValueRO;
                var point = EconomyVisualSystem.SurfacePoint(pose.ValueRO, map);
                float radius = MotherMassRules.Radius(mother.CurrentMass);
                float rimRadius = mother.IsDegenerated ? radius : 0;
                bool badgeVisible = mother.IsDegenerated && badges;
                uint age = tick - mother.LastFedTick;
                bool feeding = mother.LastFedTick != 0 && age <= 15;

                if (rimRadius > 0)
                    library.DrawDegenerationRim(camera, point + new float3(0, .08f, 0), rimRadius);
                if (badgeVisible)
                    library.DrawDegenerationBadge(camera, point + new float3(0, .1f, -radius - .5f));
                if (feeding)
                {
                    float y = pose.ValueRO.Elevation;
                    if (hasMap && MapQuery.TryGetSurfaceHeight(ref map.Blueprint.Value, mother.FeedPoint, out float ground))
                        y = ground;
                    var feedPoint = new float3(mother.FeedPoint.x, math.max(water, y), mother.FeedPoint.y);
                    library.DrawFeedingParticles(camera, feedPoint, age / 15f, display.Tint(owner.ValueRO.SeatIndex));
                }

                mothers[id.ValueRO.Value] = (point + new float3(0, .5f * radius, 0),
                    new MotherMassOverlayState(rimRadius, badgeVisible, feeding));
            }

            foreach (var (id, owner, pose, hp, binding, entity) in SystemAPI.Query<RefRO<SimId>,
                RefRO<UnitSeatTeam>, RefRO<UnitPose>, RefRO<Health>, RefRO<SiphonCystState>>().WithNone<EmbarkedState>().WithEntityAccess())
            {
                uint parent = binding.ValueRO.ParentMotherId;
                if (hp.ValueRO.Current <= 0 || !mothers.TryGetValue(parent, out var mother) ||
                    !EconomyVisualSystem.Identified(team, owner.ValueRO.TeamIndex, entity, intel)) continue;
                var socket = EconomyVisualSystem.SurfacePoint(pose.ValueRO, map) + new float3(0, .4f, 0);
                library.DrawBioVein(camera, socket, mother.Socket, 2f * pixel, elapsed, display.Tint(owner.ValueRO.SeatIndex));
                veins[id.ValueRO.Value] = parent;
            }
        }

    }

    [BurstCompile]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateBefore(typeof(UpdatePresentationSystemGroup))]
    public partial struct EconomyVisualSystem : ISystem
    {
        public void OnCreate(ref SystemState state) => state.RequireForUpdate<UnitCatalogSingleton>();

        [BurstCompile]
        public void OnUpdate(ref SystemState state)
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            using (StageDiagnostics.Measure(Stage.PresentationComplete)) state.CompleteDependency();
            uint stalledSeats = 0;
            if (SystemAPI.TryGetSingletonBuffer<SeatEconomy>(out var seats, true))
                foreach (var seat in seats)
                    if (seat.EnergyStalled) stalledSeats |= 1u << seat.SeatIndex;
            bool hasZoom = SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var zoom);
            SystemAPI.TryGetSingleton<SpectatorDisplay>(out var display);
            bool badges = !display.CleanView && hasZoom && zoom.DiegeticBadgesVisible != 0;
            float worldAlpha = hasZoom ? zoom.World25DAlpha : 1f;
            int team = SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var observer) ? observer.TeamIndex : -1;
            var intel = SystemAPI.GetComponentLookup<TeamIntel>(true);
            var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            var shields = SystemAPI.GetComponentLookup<EnergyShield>(true);
            var consumers = SystemAPI.GetComponentLookup<EnergyConsumer>(true);
            var samples = SystemAPI.GetComponentLookup<UnitPoseSamples>(true);
            var writer = new LayerWriter
            {
                Transforms = SystemAPI.GetComponentLookup<LocalTransform>(),
                Matrices = SystemAPI.GetComponentLookup<LocalToWorld>(),
                Visuals = SystemAPI.GetComponentLookup<UnitVisualParams>(),
                Meshes = SystemAPI.GetComponentLookup<MaterialMeshInfo>()
            };
            foreach (var (pose, owner, identity, links, entity) in SystemAPI.Query<RefRO<UnitPose>,
                RefRO<UnitSeatTeam>, RefRO<UnitIdentity>, RefRO<EconomyVisualLinks>>().WithNone<EmbarkedState>().WithEntityAccess())
            {
                bool showEconomy = !display.CleanView && (team < 0 || team == owner.ValueRO.TeamIndex);
                var position = pose.ValueRO.Center;
                var layers = links.ValueRO;
                if (shields.TryGetComponent(entity, out var shield))
                {
                    bool identified = Identified(team, owner.ValueRO.TeamIndex, entity, intel);
                    var center = pose.ValueRO;
                    float alpha = worldAlpha;
                    if (samples.TryGetComponent(entity, out var sample))
                    {
                        if (sample.Detail != UnitDetail.Legacy) alpha = sample.Detail == UnitDetail.Symbol ? 0 : 1;
                        var yaw = default(UnitTurretYaw);
                        sample.Interpolate(SystemAPI.Time.ElapsedTime, ref center, ref yaw);
                    }
                    var origin = center.Center;
                    if (identity.ValueRO.UnitId != 139)
                        origin.y = center.BottomY(catalog.Value.GetByIndex(identity.ValueRO.CatalogIndex).Space);
                    var dome = LocalTransform.FromPositionRotationScale(origin, quaternion.identity, shield.Radius);
                    writer.Apply(layers.Dome, dome, identified && shield.Mode == ShieldMode.Active ? alpha : 0);
                    writer.Apply(layers.Alarm, dome, showEconomy && shield.Mode == ShieldMode.EnergyStalled ? alpha : 0);
                }
                bool stalled = identity.ValueRO.IsCommandCore
                    ? (stalledSeats & (1u << owner.ValueRO.SeatIndex)) != 0
                    : consumers.TryGetComponent(entity, out var consumer) && consumer.Stalled;
                float3 badgeOffset = new(0, .04f, -1.6f);
                writer.Apply(layers.Badge, LocalTransform.FromPosition(position + badgeOffset),
                    showEconomy && badges && stalled ? 1f : 0f);
            }

            var fittings = SystemAPI.GetComponentLookup<FactoryAppearanceState>();
            foreach (var (pose, owner, factory, links, entity) in SystemAPI.Query<RefRO<UnitPose>,
                RefRO<UnitSeatTeam>, RefRO<UniversalFactoryState>, RefRO<UniversalFactoryVisualLinks>>().WithNone<EmbarkedState>().WithEntityAccess())
            {
                bool showProduction = team < 0 || team == owner.ValueRO.TeamIndex;
                // A detailed factory switches to its symbol by projected size, like the other authored bodies.
                float bodyAlpha = worldAlpha;
                if (samples.TryGetComponent(entity, out var sample) && sample.Detail != UnitDetail.Legacy)
                    bodyAlpha = sample.Detail == UnitDetail.Symbol ? 0f : 1f;
                var visible = showProduction ? factory.ValueRO : default;
                // 目视能认出已装挂件和正在改装的动作。订单、目标挂件、进度和告警仍只给本队。
                if (fittings.HasComponent(entity))
                    fittings[entity] = Identified(team, owner.ValueRO.TeamIndex, entity, intel)
                        ? new FactoryAppearanceState
                        {
                            Module = factory.ValueRO.ActiveModule, Tier = factory.ValueRO.BaseTier,
                            Retooling = factory.ValueRO.Retooling
                        } : default;
                UpdateFactory(pose.ValueRO, visible, links.ValueRO,
                    bodyAlpha, badges && bodyAlpha > 0f, display.CleanView, ref writer);
            }
        }

        // Network sockets and resource effects are local to the surface, including on water.
        internal static float3 SurfacePoint(UnitPose pose, MapBlueprintSingleton map)
        {
            var point = pose.Center;
            if (map.Blueprint.IsCreated && MapQuery.TryGetSurfaceHeight(ref map.Blueprint.Value, pose.Position, out float ground))
                point.y = math.max(ground, map.Blueprint.Value.WaterY);
            return point;
        }

        internal static bool Identified(int team, int ownerTeam, Entity unit, ComponentLookup<TeamIntel> intel) =>
            team < 0 || team == ownerTeam ||
            (intel.TryGetComponent(unit, out var contact) && (contact.ForTeam(team).Mask & IntelMask.Optical) != 0);

        private static void UpdateFactory(UnitPose pose, UniversalFactoryState factory, UniversalFactoryVisualLinks layers,
            float worldAlpha, bool badges, bool cleanView, ref LayerWriter writer)
        {
            var position = pose.Center;
            var heading = quaternion.RotateY(pose.HeadingRadians);
            var berth = LocalTransform.FromPositionRotation(position + math.rotate(heading, new float3(.64f, .07f, 0)), heading);
            var module = factory.ActiveModule;
            writer.Apply(layers.GantryLand, berth, module == FactoryModuleKind.Land ? worldAlpha : 0f);
            writer.Apply(layers.GantryAir, berth, module == FactoryModuleKind.Air ? worldAlpha : 0f);
            writer.Apply(layers.GantryNaval, berth, module == FactoryModuleKind.Naval ? worldAlpha : 0f);

            float progress = math.saturate(factory.RetoolProgress);
            bool showProgress = module != FactoryModuleKind.None || factory.ActiveOrderId != 0;
            bool showRing = !cleanView && showProgress &&
                (factory.RetoolFlashTicks > 0 || (factory.ActiveOrderId != 0 && progress > 0f));
            var ring = berth;
            ring.Position.y += .015f;
            float ringStrength = factory.RetoolFlashTicks > 0 ? 1f : math.lerp(.35f, 1f, progress);
            writer.Apply(layers.ProgressRing, ring, showRing ? worldAlpha * ringStrength : 0f);

            float badgeAlpha = badges && showProgress ? 1f : 0f;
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

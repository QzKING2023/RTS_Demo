using System;
using System.Collections.Generic;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Presentation
{
    // A frame can span several ticks. Observe each commit, including transient losses of sight.
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateAfter(typeof(LandCombatSystem))]
    public partial class UnitMotionSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<IntelObserverSingleton>();

        protected override void OnUpdate()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            if (SystemAPI.TryGetSingletonEntity<MatchState>(out var match))
                World.GetExistingSystemManaged<UnitAppearanceSystem>()?.Observe(
                    match, SystemAPI.GetSingleton<IntelObserverSingleton>().TeamIndex);
        }
    }

    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(UnitVisualSystem))]
    [UpdateBefore(typeof(ProjectileVisualSystem))]
    [UpdateBefore(typeof(LatticeOverlaySystem))]
    public partial class UnitAppearanceSystem : SystemBase
    {
        private sealed class Binding
        {
            public Entity Unit, Chassis;
            public uint Source;
            public float MoveSpeed;
            public UnitAppearance Prefab, Instance;
            public float3 Emission;
            public uint EmissionTick;
            private UnitPose last;
            private UnitMotion motion;
            private uint nextFire, deathTick;
            private float health;
            private bool known;

            public void Observe(EntityManager manager, uint tick, int team)
            {
                if (!manager.Exists(Chassis))
                {
                    if (deathTick == 0 && known && manager.HasComponent<Wreckage>(Unit) &&
                        (team < 0 || manager.GetComponentData<UnitSeatTeam>(Unit).TeamIndex == team))
                        deathTick = tick;
                    return;
                }
                if (team >= 0 && manager.GetComponentData<UnitSeatTeam>(Unit).TeamIndex != team &&
                    (!manager.HasComponent<TeamIntel>(Unit) ||
                     (manager.GetComponentData<TeamIntel>(Unit).ForTeam(team).Mask & IntelMask.Optical) == 0))
                {
                    Release();
                    return;
                }
                Sample(manager, tick);
            }

            private UnitMotion Sample(EntityManager manager, uint tick)
            {
                if (known && motion.Tick == tick) return motion;
                var pose = manager.GetComponentData<UnitPose>(Unit);
                float yaw = manager.GetComponentData<UnitTurretYaw>(Unit).WorldYawRadians;
                uint cooldown = manager.HasComponent<WeaponState>(Unit)
                    ? manager.GetComponentData<WeaponState>(Unit).NextFireTick : 0;
                float hp = manager.HasComponent<Health>(Unit) ? manager.GetComponentData<Health>(Unit).Current : 0;
                if (known && tick == motion.Tick + 1)
                {
                    float distance = math.distance(last.Position, pose.Position);
                    motion.Speed = math.saturate(distance * MatchState.TickRate / math.max(.001f, MoveSpeed));
                    float turn = Mathf.DeltaAngle(math.degrees(last.HeadingRadians), math.degrees(pose.HeadingRadians));
                    motion.Turn = math.clamp(motion.Turn * .72f + turn / 90, -1f, 1f);
                    // Only a successful shot advances cooldown, including energy-funded beams.
                    if (cooldown > nextFire)
                    {
                        motion.ShotTick = tick;
                        motion.ShotNumber++;
                    }
                    if (hp < health) motion.HitTick = tick;
                }
                health = hp;
                nextFire = cooldown;
                motion.Fire = motion.ShotTick == 0 ? 0 : math.saturate(1 - (tick - motion.ShotTick) / 5f);
                motion.Hit = motion.HitTick == 0 ? 0 : math.saturate(1 - (tick - motion.HitTick) / 6f);
                motion.AimDegrees = Mathf.DeltaAngle(math.degrees(pose.HeadingRadians), math.degrees(yaw));
                motion.Tick = tick;
                motion.Time = tick / (float)MatchState.TickRate;
                last = pose;
                known = true;
                return motion;
            }

            public UnitMotion Pose(EntityManager manager, uint tick, MapBlueprintSingleton map, LocalTransform body)
            {
                Sample(manager, tick);
                motion.GroundNormal = Vector3.up;
                if (!map.Blueprint.IsCreated) return motion;
                ref var terrain = ref map.Blueprint.Value;
                int2 cell = (int2)math.floor(body.Position.xz / terrain.CellSize);
                if (math.any(cell < 0 | cell >= terrain.Size)) return motion;
                var tile = terrain.Cells[cell.y * terrain.Size.x + cell.x];
                if (tile.Ramp == RampDirection.None) return motion;
                var uphill = MapSymmetryTransform.Offset(tile.Ramp);
                float rise = terrain.Elevations[tile.Tier + 1] - terrain.Elevations[tile.Tier];
                var normal = math.normalize(new float3(-uphill.x * rise, terrain.CellSize, -uphill.y * rise));
                motion.GroundNormal = math.rotate(math.inverse(body.Rotation), normal);
                return motion;
            }

            public bool PresentDeath(EntityManager manager, uint tick, bool commonColor)
            {
                if (Instance == null || deathTick == 0 || tick - deathTick >= 6 || !manager.HasComponent<Wreckage>(Unit))
                    return false;
                var pose = manager.GetComponentData<UnitPose>(Unit);
                byte seat = manager.GetComponentData<UnitSeatTeam>(Unit).SeatIndex;
                Instance.SetColors(UnitSeatColor.FromSeat(seat, commonColor).Value, new Vector4(1, 0, 0, 0));
                Instance.transform.SetPositionAndRotation(pose.Center, quaternion.RotateY(pose.HeadingRadians));
                motion.Tick = tick;
                motion.Time = tick / (float)MatchState.TickRate;
                motion.Speed = motion.Fire = motion.Hit = 0;
                motion.Death = (tick - deathTick + 1) / 6f;
                Instance.Pose(motion);
                return true;
            }

            public void Release()
            {
                known = false;
                last = default;
                health = 0;
                nextFire = 0;
                motion = default;
                Emission = default;
                EmissionTick = 0;
                deathTick = 0;
                Hide();
            }

            public void Hide()
            {
                if (Instance == null) return;
                // Destroy is deferred. Suppress the whole hierarchy, including shadows, now.
                Instance.gameObject.SetActive(false);
                Object.Destroy(Instance.gameObject);
                Instance = null;
            }
        }

        private readonly Dictionary<ushort, UnitAppearance> definitions = new();
        private readonly List<Binding> bindings = new();

        internal void Bind(IEnumerable<UnitAppearance> appearances)
        {
            Clear();
            foreach (var prefab in appearances)
                if (prefab != null && !definitions.TryAdd(prefab.UnitId, prefab))
                    throw new ArgumentException($"Duplicate appearance for Unit ID {prefab.UnitId}.");
        }

        internal UnitAppearance Find(ushort id) => definitions.GetValueOrDefault(id);

        internal void Track(Entity unit, Entity chassis, UnitAppearance prefab, float moveSpeed)
        {
            var binding = new Binding { Unit = unit, Chassis = chassis, Prefab = prefab, MoveSpeed = moveSpeed };
            bindings.Add(binding);
            if (!EntityManager.HasComponent<SimId>(unit)) return;
            binding.Source = EntityManager.GetComponentData<SimId>(unit).Value;
            emitters[binding.Source] = binding;
        }

        private readonly HashSet<uint> identified = new();
        private readonly Dictionary<uint, Binding> emitters = new();
        // A shot may span several commits before its first draw. Keep that first visible
        // Tick with the authorization so pausing and repeated camera draws are idempotent.
        private struct ShotView
        {
            public uint FirstVisibleTick;
            public bool HasModel;
        }

        private Dictionary<uint, ShotView> allowed = new(), current = new();
        private uint observedTick;
        private int observer = -2;

        internal bool CanShowShot(uint id) => allowed.ContainsKey(id);

        internal bool HasModelEffect(uint id) => allowed.TryGetValue(id, out var shot) && shot.HasModel;

        internal bool StartsAtEmitter(Projectile shot)
        {
            if (!allowed.TryGetValue(shot.ShotId, out var state) ||
                state.FirstVisibleTick != 0 && state.FirstVisibleTick != observedTick)
                return false;
            return emitters.TryGetValue(shot.SourceId, out var binding) && binding.Instance != null &&
                binding.Instance.Motion.Fire > 0 && binding.EmissionTick == shot.LaunchTick;
        }

        internal void MarkVisible(uint id)
        {
            if (!allowed.TryGetValue(id, out var shot) || shot.FirstVisibleTick != 0) return;
            shot.FirstVisibleTick = observedTick;
            allowed[id] = shot;
        }

        internal float3 Origin(uint source, uint tick, float3 fallback, bool follow = false)
        {
            if (!emitters.TryGetValue(source, out var binding) || binding.Instance == null ||
                binding.Instance.Motion.Fire <= 0 || binding.EmissionTick != tick)
                return fallback;
            return follow ? (float3)binding.Instance.EffectOrigin.position : binding.Emission;
        }

        internal void Observe(Entity match, int team)
        {
            uint tick = EntityManager.GetComponentData<MatchState>(match).Tick;
            if (team != observer)
            {
                foreach (var binding in bindings) binding.Release();
                allowed.Clear();
                observer = team;
            }
            foreach (var binding in bindings) binding.Observe(EntityManager, tick, team);

            // Admit effects only at launch, then require uninterrupted authorization.
            // In particular a visible impact point cannot reveal a hidden source.
            var rounds = EntityManager.GetBuffer<Projectile>(match, true);
            var beams = EntityManager.GetBuffer<LaserLance>(match, true);
            current.Clear();
            if (team >= 0 && (rounds.Length > 0 || beams.Length > 0))
            {
                identified.Clear();
                foreach (var (id, owner, intel) in SystemAPI.Query<RefRO<SimId>, RefRO<UnitSeatTeam>, RefRO<TeamIntel>>())
                    if (owner.ValueRO.TeamIndex == team || (intel.ValueRO.ForTeam(team).Mask & IntelMask.Optical) != 0)
                        identified.Add(id.ValueRO.Value);
            }
            foreach (var shot in rounds)
                if (team < 0 || team == shot.Team || identified.Contains(shot.SourceId))
                    Admit(shot.ShotId, shot.LaunchTick, shot.SourceId);
            foreach (var shot in beams)
                if (team < 0 || identified.Contains(shot.SourceId) && identified.Contains(shot.HitId))
                    Admit(shot.ShotId, shot.Tick, shot.SourceId);
            (allowed, current) = (current, allowed);
            observedTick = tick;

            void Admit(uint id, uint launch, uint source)
            {
                // Keep the launch style even if the source is destroyed during flight.
                if (allowed.TryGetValue(id, out var shot)) current[id] = shot;
                else if (launch == tick && observedTick != tick)
                    current[id] = new ShotView { HasModel = emitters.ContainsKey(source) };
            }
        }

        protected override void OnUpdate()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            if (SystemAPI.TryGetSingletonEntity<MatchState>(out var match) &&
                SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var intel))
                Observe(match, intel.TeamIndex);
            // No further Tick will retire a destruction pose after the last assassination.
            bool playDeaths = match != Entity.Null && !EntityManager.GetComponentData<MatchState>(match).Finished &&
                (!SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var zoom) || zoom.World25DAlpha > .001f);
            SystemAPI.TryGetSingleton<MapBlueprintSingleton>(out var map);
            SystemAPI.TryGetSingleton<SpectatorDisplay>(out var display);
            // Consume only the pose, visibility and palette already authorized for this view.
            for (int i = bindings.Count - 1; i >= 0; i--)
            {
                var binding = bindings[i];
                var chassis = binding.Chassis;
                if (!EntityManager.Exists(chassis))
                {
                    if (playDeaths && binding.PresentDeath(EntityManager, observedTick, display.CommonColor)) continue;
                    binding.Release();
                    emitters.Remove(binding.Source);
                    bindings[i] = bindings[^1];
                    bindings.RemoveAt(bindings.Count - 1);
                    continue;
                }
                var visual = EntityManager.GetComponentData<UnitVisualParams>(chassis).Value;
                if (visual.x <= .001f)
                {
                    // Observe clears history on identification loss. A zoom change only hides the mesh.
                    binding.Hide();
                    continue;
                }
                var pose = EntityManager.GetComponentData<LocalTransform>(chassis);
                var color = EntityManager.GetComponentData<UnitSeatColor>(chassis).Value;
                if (binding.Instance == null)
                    binding.Instance = Object.Instantiate(binding.Prefab);
                var model = binding.Instance;
                model.transform.SetPositionAndRotation(pose.Position, pose.Rotation);
                model.transform.localScale = Vector3.one * pose.Scale;
                model.SetColors(color, visual);
                model.Pose(binding.Pose(EntityManager, observedTick, map, pose));
                if (model.Motion.Fire > 0 && model.EffectOrigin != null && binding.EmissionTick != model.Motion.ShotTick)
                {
                    binding.Emission = model.EffectOrigin.position;
                    binding.EmissionTick = model.Motion.ShotTick;
                }
            }
        }

        internal void Clear()
        {
            foreach (var binding in bindings)
                binding.Release();
            bindings.Clear();
            definitions.Clear();
            emitters.Clear();
            observedTick = 0;
            observer = -2;
            allowed.Clear();
            current.Clear();
            identified.Clear();
        }

        protected override void OnDestroy() => Clear();
    }
}

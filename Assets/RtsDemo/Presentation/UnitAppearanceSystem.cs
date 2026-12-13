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

        internal bool CanIdentify(Entity unit)
        {
            if (!SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var observer)) return false;
            int team = observer.TeamIndex;
            return team < 0 || team == EntityManager.GetComponentData<UnitSeatTeam>(unit).TeamIndex ||
                (EntityManager.HasComponent<TeamIntel>(unit) &&
                 (EntityManager.GetComponentData<TeamIntel>(unit).ForTeam(team).Mask & IntelMask.Optical) != 0);
        }

        internal event Action Observed;

        protected override void OnUpdate() => Observe();

        internal void Observe()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            if (!SystemAPI.TryGetSingletonEntity<MatchState>(out var match)) return;
            var state = SystemAPI.GetComponent<MatchState>(match);
            int team = SystemAPI.GetSingleton<IntelObserverSingleton>().TeamIndex;
            double time = SystemAPI.Time.ElapsedTime;
            foreach (var (samples, pose, yaw, owner, intel) in SystemAPI.Query<RefRW<UnitPoseSamples>, RefRO<UnitPose>,
                         RefRO<UnitTurretYaw>, RefRO<UnitSeatTeam>, RefRO<TeamIntel>>().WithAll<UnitLayerLinks>())
            {
                bool identified = team < 0 || team == owner.ValueRO.TeamIndex ||
                    (intel.ValueRO.ForTeam(team).Mask & IntelMask.Optical) != 0;
                samples.ValueRW.Observe(state.Tick, time, team, identified, pose.ValueRO, yaw.ValueRO);
            }
            World.GetExistingSystemManaged<UnitAppearanceSystem>()?.Observe(match, team);
            Observed?.Invoke();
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
            private UnitPose last;
            private UnitMotion motion, previous;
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
                previous = motion;
                bool adjacent = known && tick == motion.Tick + 1;
                if (adjacent)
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
                if (!adjacent) previous = motion;
                return motion;
            }

            public UnitMotion Pose(EntityManager manager, uint tick, MapBlueprintSingleton map, LocalTransform body, double time)
            {
                var frame = Sample(manager, tick);
                var samples = manager.GetComponentData<UnitPoseSamples>(Unit);
                float t = samples.Phase(time);
                frame.Time = math.lerp(previous.Time, motion.Time, t);
                frame.Speed = math.lerp(previous.Speed, motion.Speed, t);
                frame.Turn = math.lerp(previous.Turn, motion.Turn, t);
                var pose = last;
                var yaw = manager.GetComponentData<UnitTurretYaw>(Unit);
                samples.Interpolate(time, ref pose, ref yaw);
                frame.AimDegrees = Mathf.DeltaAngle(math.degrees(pose.HeadingRadians), math.degrees(yaw.WorldYawRadians));
                // Action onset belongs to the committed event. Smooth only its recovery.
                if (previous.ShotTick == motion.ShotTick) frame.Fire = math.lerp(previous.Fire, motion.Fire, t);
                if (previous.HitTick == motion.HitTick) frame.Hit = math.lerp(previous.Hit, motion.Hit, t);
                frame.GroundNormal = math.rotate(math.inverse(body.Rotation), UnitLayerPose.GroundNormal(map, body.Position.xz));
                return frame;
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
                motion = previous = default;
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

        internal UnitAppearance VisibleModel(uint source) =>
            emitters.TryGetValue(source, out var binding) ? binding.Instance : null;

        internal void Track(Entity unit, Entity chassis, UnitAppearance prefab, float moveSpeed)
        {
            var binding = new Binding { Unit = unit, Chassis = chassis, Prefab = prefab, MoveSpeed = moveSpeed };
            bindings.Add(binding);
            if (!EntityManager.HasComponent<SimId>(unit)) return;
            binding.Source = EntityManager.GetComponentData<SimId>(unit).Value;
            emitters[binding.Source] = binding;
        }

        private readonly Dictionary<uint, Entity> identified = new();
        private readonly Dictionary<uint, Binding> emitters = new();
        // A shot may span several commits before its first draw. Keep that first visible
        // Tick with the authorization so pausing and repeated camera draws are idempotent.
        private struct ShotView
        {
            public uint FirstVisibleTick;
            public float3 Emission;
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
                binding.Instance.Motion.Fire > 0 && binding.Instance.Motion.ShotTick == shot.LaunchTick;
        }

        internal void MarkVisible(uint id, float3 origin)
        {
            if (!allowed.TryGetValue(id, out var shot) ||
                shot.FirstVisibleTick != 0 && shot.FirstVisibleTick != observedTick) return;
            shot.FirstVisibleTick = observedTick;
            shot.Emission = origin;
            allowed[id] = shot;
        }

        internal float3 Origin(Projectile shot)
        {
            if (allowed.TryGetValue(shot.ShotId, out var state) &&
                state.FirstVisibleTick != 0 && state.FirstVisibleTick != observedTick)
                return state.Emission;
            return Origin(shot.SourceId, shot.LaunchTick, shot.Origin);
        }

        internal float3 Origin(uint source, uint tick, float3 fallback)
        {
            if (!emitters.TryGetValue(source, out var binding))
            {
                // Legacy bodies emit from the center, with no authored marker.
                return identified.TryGetValue(source, out var unit) && SpectatorMotion.TryGetPose(EntityManager, unit, out var pose, out _)
                    ? pose.Center : fallback;
            }
            if (binding.Instance == null ||
                binding.Instance.Motion.Fire <= 0 || binding.Instance.Motion.ShotTick != tick ||
                binding.Instance.EffectOrigin == null)
                return fallback;
            return binding.Instance.EffectOrigin.position;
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
            if (rounds.Length > 0 || beams.Length > 0)
            {
                identified.Clear();
                foreach (var (id, owner, intel, entity) in SystemAPI.Query<RefRO<SimId>, RefRO<UnitSeatTeam>, RefRO<TeamIntel>>().WithEntityAccess())
                    if (team < 0 || owner.ValueRO.TeamIndex == team || (intel.ValueRO.ForTeam(team).Mask & IntelMask.Optical) != 0)
                        identified.Add(id.ValueRO.Value, entity);
            }
            foreach (var shot in rounds)
                if (team < 0 || team == shot.Team || identified.ContainsKey(shot.SourceId))
                    Admit(shot.ShotId, shot.LaunchTick, shot.SourceId);
            foreach (var shot in beams)
                if (team < 0 || identified.ContainsKey(shot.SourceId) && identified.ContainsKey(shot.HitId))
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
                model.Pose(binding.Pose(EntityManager, observedTick, map, pose, SystemAPI.Time.ElapsedTime));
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

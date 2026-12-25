using System;
using System.Collections.Generic;
using RtsDemo.Core;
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
            return !EntityManager.HasComponent<EmbarkedState>(unit) &&
                Observation.Allows(Observation.Teams(EntityManager, unit), observer.TeamIndex);
        }

        internal event Action Observed;

        protected override void OnUpdate() => Observe();

        internal void Observe()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            using var sync = StageDiagnostics.Measure(Stage.AppearanceSync);
            if (!SystemAPI.TryGetSingletonEntity<MatchState>(out var match)) return;
            var state = SystemAPI.GetComponent<MatchState>(match);
            int team = SystemAPI.GetSingleton<IntelObserverSingleton>().TeamIndex;
            double time = SystemAPI.Time.ElapsedTime;
            foreach (var sample in SystemAPI.Query<RefRW<UnitPoseSamples>>().WithAll<EmbarkedState>())
                sample.ValueRW = new UnitPoseSamples { Continuity = sample.ValueRO.Continuity + 1 };
            foreach (var (samples, pose, yaw, owner, intel) in SystemAPI.Query<RefRW<UnitPoseSamples>, RefRO<UnitPose>,
                         RefRO<UnitTurretYaw>, RefRO<UnitSeatTeam>, RefRO<TeamIntel>>().WithAll<UnitLayerLinks>().WithNone<EmbarkedState>())
            {
                int teams = Observation.Teams(owner.ValueRO.TeamIndex, intel.ValueRO);
                samples.ValueRW.Observe(state.Tick, time, team, teams, pose.ValueRO, yaw.ValueRO);
                samples.ValueRW.Sight = new ObserverSight(state.Tick, team, teams, intel.ValueRO);
            }
            World.GetExistingSystemManaged<UnitAppearanceSystem>()?.Observe(match, team);
            World.GetExistingSystemManaged<ProjectileVisualSystem>()?.ObserveCombat(match, state.Tick, team);
            Observed?.Invoke();
        }
    }

    [UpdateInGroup(typeof(PresentationSystemGroup))]
    [UpdateAfter(typeof(UnitVisualSystem))]
    [UpdateAfter(typeof(EconomyVisualSystem))]
    [UpdateBefore(typeof(Unity.Rendering.UpdatePresentationSystemGroup))]
    [UpdateBefore(typeof(ProjectileVisualSystem))]
    [UpdateBefore(typeof(LatticeOverlaySystem))]
    public partial class UnitAppearanceSystem : SystemBase
    {
        public bool UseObserverSnapshot { get; set; } = true;
        internal CanalConstruction Construction { get; set; }
        internal bool Moonlit { get; set; }
        internal BattlefieldRenderer Battlefield { get; set; }
        public bool InstanceMidrangeTanks { get; set; } = true;
        private readonly Dictionary<ushort, ArmyBatch> armyBatches = new();
        private readonly Dictionary<AtlasStructureAppearance, ArmyBatch> structureBatches = new();
        private readonly ArmyModelPool armyPool = new();

        internal static float OutlineWidth(float width, float alpha, bool highlight)
        {
            if (!highlight) return width;
            // 抖动透明的主体不能遮住完整亮壳。普通线宽最大 1.45，加深后仍低于 2.5 的亮壳标记。
            return alpha == 1f ? 2.5f : width + .85f;
        }

        private sealed class Binding
        {
            public Entity Unit, Chassis;
            public uint Source;
            public byte Seat;
            public float MoveSpeed;
            public int SettleTicks;
            public UnitAppearance Prefab, Instance;
            public ArmyBatch Batch;
            public ArmyModelPool Pool;
            public TankInstances Parts;
            public AtlasBuildingStudy Structure;
            private UnitPose last;
            private UnitMotion motion, previous;
            private uint nextFire, deathTick;
            private CanalDestruction destruction;
            private bool capturedWreck;
            private uint observedLaunchTick, observedTransferTick;
            private uint observedStrategicLaunchTick, observedStrategicInterceptTick;
            private float bayPhase, carrierArmPhase;
            private AtlasAircraftStudyAppearance deckAircraft;
            private AtlasAircraftStudyAppearance deckPrefab;
            private float health;
            private bool known;
            private int historyTeams;

            internal AtlasAircraftStudyAppearance DeckAircraft => deckAircraft;

            public AtlasAircraftStudyAppearance EnsureDeckAircraft(AtlasAircraftStudyAppearance prefab)
            {
                if (deckAircraft != null && deckPrefab == prefab) return deckAircraft;
                HideDeckAircraft();
                using var spawn = StageDiagnostics.Measure(Stage.AppearanceSpawnDestroy);
                deckAircraft = (AtlasAircraftStudyAppearance)Pool.Rent(prefab);
                deckPrefab = prefab;
                return deckAircraft;
            }

            public void HideDeckAircraft()
            {
                if (deckAircraft == null) return;
                using var destroy = StageDiagnostics.Measure(Stage.AppearanceSpawnDestroy);
                Pool.Return(deckPrefab, deckAircraft);
                deckAircraft = null;
                deckPrefab = null;
            }

            public UnitAppearance EnsureModel(in UnitIdentity identity, in AtlasBuilding building,
                Dictionary<AtlasStructureAppearance, ArmyBatch> structures)
            {
                if (Prefab is not AtlasStructureAppearance source)
                {
                    if (Instance == null)
                    {
                        using var spawn = StageDiagnostics.Measure(Stage.AppearanceSpawnDestroy);
                        Instance = Pool != null ? Pool.Rent(Prefab) : Object.Instantiate(Prefab);
                    }
                    return Instance;
                }

                var form = building.CoreForm switch
                {
                    AtlasCoreForm.Fortress => AtlasBuildingStudy.CoreForm.Fortress,
                    AtlasCoreForm.Radar => AtlasBuildingStudy.CoreForm.Radar,
                    _ => AtlasBuildingStudy.CoreForm.Base
                };
                var site = !building.IsDeployed ? AtlasBuildingStudy.Site.Flight :
                    identity.Domain == CombatDomain.SeaSurface || AtlasDefenseAppearance.IsMarine(identity.UnitId)
                        ? AtlasBuildingStudy.Site.Water : AtlasBuildingStudy.Site.Ground;
                if (Instance != null && Structure.Location == site && Structure.Form == form &&
                    Structure.Tier == (int)identity.Tier) return Instance;
                Hide();
                using var create = StageDiagnostics.Measure(Stage.AppearanceSpawnDestroy);
                Structure = Pool.RentStructure(source, (int)identity.Tier, form, site);
                // 物质储仓和能量储仓按等级更换整套预制体。额外挂件、浮台和飞行形态保留原装配。
                var actual = Structure.Prefab;
                ArmyBatch next = null;
                if (site != AtlasBuildingStudy.Site.Flight && Structure.PartCount == actual.Details.Length &&
                    !structures.TryGetValue(actual, out next))
                {
                    next = ArmyBatch.RegisterStructure(actual);
                    structures.Add(actual, next);
                }
                if (Batch != next)
                {
                    Parts?.Release();
                    Parts = null;
                    Batch = next;
                }
                return Instance = Structure.Model;
            }

            public void Observe(EntityManager manager, uint tick, int team, bool capture, bool sameObserver)
            {
                // 暂停切队时，即使敌方仍目视航母，也须在下一次绘制前撤下甲板机。
                if (deckAircraft && team >= 0 && (!manager.HasComponent<UnitSeatTeam>(Unit) ||
                    manager.GetComponentData<UnitSeatTeam>(Unit).TeamIndex != team)) HideDeckAircraft();
                if (manager.HasComponent<EmbarkedState>(Unit))
                {
                    Release();
                    return;
                }
                if (!manager.Exists(Chassis))
                {
                    // 交火运河本刻稍后才发布 Death。只把同一观察者已目视的实例留给它裁决，
                    // 不从失去 TeamIntel 的残骸推断新权限，也不为未看见的阵亡补建模型。
                    if (!manager.HasComponent<Wreckage>(Unit) || (capture
                        ? !sameObserver || !known || !Observation.Allows(historyTeams, team)
                        : team >= 0 && manager.GetComponentData<UnitSeatTeam>(Unit).TeamIndex != team))
                        Release();
                    else if (deathTick == 0 && known) deathTick = tick;
                    return;
                }
                int teams = Observation.Teams(manager, Unit);
                if (known && !Observation.Allows(historyTeams & teams, team)) Release();
                if (!Observation.Allows(teams, team))
                {
                    if (Instance) Hide();
                    return;
                }
                historyTeams = known ? historyTeams & teams : teams;
                Sample(manager, tick);
            }

            private void Sample(EntityManager manager, uint tick)
            {
                if (known && motion.Tick == tick) return;
                var pose = manager.GetComponentData<UnitPose>(Unit);
                float yaw = manager.GetComponentData<UnitTurretYaw>(Unit).WorldYawRadians;
                var weapon = manager.HasComponent<WeaponState>(Unit)
                    ? manager.GetComponentData<WeaponState>(Unit) : default;
                float hp = manager.HasComponent<Health>(Unit) ? manager.GetComponentData<Health>(Unit).Current : 0;
                previous = motion;
                bool adjacent = known && tick == motion.Tick + 1;
                if (adjacent)
                {
                    float distance = math.distance(last.Position, pose.Position);
                    motion.Travel += distance;
                    motion.Speed = math.saturate(distance * MatchState.TickRate / math.max(.001f, MoveSpeed));
                    if (Prefab is AtlasVesselStudyAppearance)
                        motion.Acceleration = math.clamp(previous.Acceleration * .86f + motion.Speed - previous.Speed, -1, 1);
                    float turn = Mathf.DeltaAngle(math.degrees(last.HeadingRadians), math.degrees(pose.HeadingRadians));
                    motion.Turn = math.clamp(motion.Turn * .72f + turn / 90, -1f, 1f);
                    motion.TurnRadians += math.radians(turn);
                    // 仅消费本次连续目视中实际发生的发射。恢复目视不补演之前的动作。
                    if (weapon.LastFireTick == tick && weapon.ShotCount > 0 ||
                        weapon.LastFireTick == 0 && Prefab.UnitId >= 200 && weapon.NextFireTick > nextFire)
                    {
                        motion.ShotTick = tick;
                        motion.ShotNumber = weapon.ShotCount > 0 ? weapon.ShotCount : motion.ShotNumber + 1;
                        motion.Missile = weapon.LastMissile;
                        motion.MissileNumber = weapon.MissileCount;
                    }
                    if (hp < health) motion.HitTick = tick;
                }
                if (Prefab is AtlasColossusStudyAppearance && manager.HasComponent<AtlasColossusBayState>(Unit))
                {
                    var bay = manager.GetComponentData<AtlasColossusBayState>(Unit);
                    if (adjacent && bay.LastLaunchTick == tick && tick != 0) observedLaunchTick = tick;
                    bool launching = bay.BayOccupied || (observedLaunchTick != 0 && tick - observedLaunchTick <= 15);
                    bool assembling = bay.Assembling && !launching;
                    motion.BayRoof = math.saturate(motion.BayRoof + (assembling || launching ? .25f : -.25f));
                    motion.BayDoor = math.saturate(motion.BayDoor + (launching ? .34f : -.25f));

                    // 吊具只沿目视期间的装配节拍运动。关盖时保持天车相对位置，随顶盖一起归位。
                    if (assembling) bayPhase = (bayPhase + 1f / MatchState.TickRate) % 12f;
                    float carriage = launching ? .75f : assembling ? .5f - .45f * math.cos(.5f * math.PI * bayPhase)
                        : previous.BayTrolley / math.max(.25f, previous.BayRoof);
                    motion.BayTrolley = carriage * motion.BayRoof;
                    motion.BayTool = assembling && motion.BayDoor == 0
                        ? (.65f - .33f * math.sin(2f * math.PI * bayPhase / 3f)) * motion.BayRoof : 0;
                }
                if (Prefab is AtlasAircraftStudyAppearance aircraft && aircraft.Transfers.Length > 0 &&
                    manager.HasComponent<AtlasTransportBayState>(Unit))
                {
                    var bay = manager.GetComponentData<AtlasTransportBayState>(Unit);
                    if (adjacent && bay.LastTransferTick == tick && tick != 0) observedTransferTick = tick;
                    bool transferPulse = observedTransferTick != 0 && tick - observedTransferTick <= 8;
                    float landing = math.saturate(bay.LandingProgress);
                    bool grounded = landing > .001f;
                    if (grounded)
                    {
                        observedTransferTick = 0;
                        motion.BayShutter = motion.BayTransfer = motion.BayLower = 0;
                    }
                    else
                    {
                        bool wantTransfer = bay.Transferring || transferPulse;
                        bool wantDoors = bay.DoorsOpen || wantTransfer;
                        motion.BayLower = math.saturate(motion.BayLower + (wantTransfer && previous.BayTransfer >= 1f ? .34f : -.34f));
                        motion.BayTransfer = math.saturate(motion.BayTransfer + (wantTransfer && previous.BayShutter >= 1f ? .25f : motion.BayLower <= 0f ? -.25f : 0f));
                        motion.BayShutter = math.saturate(motion.BayShutter + (wantDoors ? .25f : motion.BayTransfer <= 0f && motion.BayLower <= 0f ? -.25f : 0f));
                    }
                    motion.TransportLanding = landing;
                }
                if (Prefab is AtlasVesselStudyAppearance && AtlasContainerRules.IsAircraftCarrier(Prefab.UnitId) &&
                    manager.HasComponent<AtlasCarrierDeckState>(Unit))
                {
                    var deck = manager.GetComponentData<AtlasCarrierDeckState>(Unit);
                    if (deck.Repairing)
                    {
                        motion.CarrierArmLift = math.saturate(previous.CarrierArmLift + .25f);
                        motion.CarrierArmReach = previous.CarrierArmLift >= 1f
                            ? math.saturate(previous.CarrierArmReach + .25f) : 0f;
                        if (previous.CarrierArmReach >= 1f)
                        {
                            carrierArmPhase = (carrierArmPhase + 1f / MatchState.TickRate) % 12f;
                            motion.CarrierArmTool = .65f - .35f * math.cos(2f * math.PI * carrierArmPhase / 2f);
                        }
                        else
                        {
                            carrierArmPhase = 0f;
                            motion.CarrierArmTool = 0f;
                        }
                    }
                    else
                    {
                        motion.CarrierArmTool = math.saturate(previous.CarrierArmTool - .34f);
                        if (motion.CarrierArmTool <= 0f) carrierArmPhase = 0f;
                        motion.CarrierArmReach = motion.CarrierArmTool <= 0f
                            ? math.saturate(previous.CarrierArmReach - .25f) : previous.CarrierArmReach;
                        motion.CarrierArmLift = motion.CarrierArmReach <= 0f && motion.CarrierArmTool <= 0f
                            ? math.saturate(previous.CarrierArmLift - .25f) : previous.CarrierArmLift;
                    }
                    motion.CarrierDeckActivity = (byte)deck.Activity;
                    motion.CarrierRunwayProgress = math.saturate(deck.RunwayProgress);
                }
                if (AtlasStrategicRules.HasStrategicAperture(Prefab.UnitId) &&
                    manager.HasComponent<AtlasStrategicApertureState>(Unit))
                {
                    var aperture = manager.GetComponentData<AtlasStrategicApertureState>(Unit);
                    bool wantOpen;
                    if (AtlasStrategicRules.IsMissileDefense(Prefab.UnitId))
                    {
                        if (adjacent && aperture.LastInterceptTick == tick && tick != 0)
                            observedStrategicInterceptTick = tick;
                        wantOpen = observedStrategicInterceptTick != 0 && tick >= observedStrategicInterceptTick &&
                            tick - observedStrategicInterceptTick <= 12;
                    }
                    else
                    {
                        if (adjacent && aperture.LastLaunchTick == tick && tick != 0)
                            observedStrategicLaunchTick = tick;
                        wantOpen = observedStrategicLaunchTick != 0 && tick >= observedStrategicLaunchTick &&
                            tick - observedStrategicLaunchTick <= 24;
                    }
                    motion.StrategicAperture = math.saturate(previous.StrategicAperture + (wantOpen ? .34f : -.17f));
                }
                health = hp;
                nextFire = weapon.NextFireTick;
                motion.Battlefield = true;
                motion.Deployment = SettleTicks == 0 ? 0 : math.saturate(weapon.StillTicks / (float)SettleTicks);
                motion.Tracking = weapon.TargetId != 0;
                motion.Fire = Recoil(tick, motion.ShotTick);
                motion.Additional.Clear();
                for (int i = 0; i < weapon.Additional.Length; ++i)
                {
                    var state = weapon.Additional[i];
                    var mount = adjacent ? previous.Mount(i + 1) : default;
                    if (adjacent && state.LastFireTick == tick && state.ShotCount != 0)
                    {
                        mount.ShotTick = tick;
                        mount.ShotNumber = state.ShotCount;
                    }
                    mount.Tracking = state.TargetId != 0;
                    mount.AimDegrees = Mathf.DeltaAngle(math.degrees(pose.HeadingRadians),
                        math.degrees(state.WorldYawRadians));
                    mount.Fire = Recoil(tick, mount.ShotTick);
                    motion.Additional.Add(mount);
                }
                motion.Hit = motion.HitTick == 0 ? 0 : math.saturate(1 - (tick - motion.HitTick) / 6f);
                motion.AimDegrees = Mathf.DeltaAngle(math.degrees(pose.HeadingRadians), math.degrees(yaw));
                motion.Tick = tick;
                motion.Time = tick / (float)MatchState.TickRate;
                last = pose;
                known = true;
                if (!adjacent) previous = motion;
            }

            private static float Recoil(uint tick, uint shotTick) =>
                shotTick == 0 ? 0 : math.saturate(1 - (tick - shotTick) / 5f);

            public UnitMotion Pose(EntityManager manager, bool transport, MapBlueprintSingleton map, LocalTransform body, double time)
            {
                // 封舱后即使很快回到干地，也不再延续入水前的开门动作。
                if (transport && Prefab is AtlasColossusStudyAppearance)
                {
                    observedLaunchTick = 0;
                    motion.BayRoof = motion.BayDoor = motion.BayTrolley = motion.BayTool = 0;
                }
                if (motion.TransportLanding > .001f && Prefab is AtlasAircraftStudyAppearance groundedAircraft &&
                    groundedAircraft.Transfers.Length > 0)
                {
                    observedTransferTick = 0;
                    motion.BayShutter = motion.BayTransfer = motion.BayLower = 0;
                }
                var frame = motion;
                frame.TransportPose = transport;
                var samples = manager.GetComponentData<UnitPoseSamples>(Unit);
                float t = samples.Phase(time);
                frame.Time = math.lerp(previous.Time, motion.Time, t);
                frame.Speed = math.lerp(previous.Speed, motion.Speed, t);
                frame.Acceleration = math.lerp(previous.Acceleration, motion.Acceleration, t);
                frame.Travel = math.lerp(previous.Travel, motion.Travel, t);
                frame.Turn = math.lerp(previous.Turn, motion.Turn, t);
                frame.TurnRadians = math.lerp(previous.TurnRadians, motion.TurnRadians, t);
                if (!transport && Prefab is AtlasColossusStudyAppearance)
                {
                    bool opening = previous.BayRoof == 0 && motion.BayRoof > 0;
                    bool launching = previous.BayDoor == 0 && motion.BayDoor > 0;
                    if (!opening) frame.BayRoof = math.lerp(previous.BayRoof, motion.BayRoof, t);
                    if (!launching) frame.BayDoor = math.lerp(previous.BayDoor, motion.BayDoor, t);
                    if (!opening && !launching)
                        frame.BayTrolley = math.lerp(previous.BayTrolley, motion.BayTrolley, t);
                    if (!opening && frame.BayDoor == 0)
                        frame.BayTool = math.lerp(previous.BayTool, motion.BayTool, t);
                }
                if (Prefab is AtlasAircraftStudyAppearance aircraft && aircraft.Transfers.Length > 0)
                {
                    if (motion.TransportLanding <= .001f)
                    {
                        bool openingShutter = previous.BayShutter == 0 && motion.BayShutter > 0;
                        bool openingTransfer = previous.BayTransfer == 0 && motion.BayTransfer > 0;
                        bool openingLower = previous.BayLower == 0 && motion.BayLower > 0;
                        if (!openingShutter) frame.BayShutter = math.lerp(previous.BayShutter, motion.BayShutter, t);
                        if (!openingTransfer) frame.BayTransfer = math.lerp(previous.BayTransfer, motion.BayTransfer, t);
                        if (!openingLower) frame.BayLower = math.lerp(previous.BayLower, motion.BayLower, t);
                        if (frame.BayShutter < 1f) frame.BayTransfer = 0;
                        if (frame.BayTransfer < 1f) frame.BayLower = 0;
                    }
                    bool landingEdge = previous.TransportLanding <= .001f && motion.TransportLanding > .001f ||
                        previous.TransportLanding > .001f && motion.TransportLanding <= .001f;
                    if (!landingEdge)
                        frame.TransportLanding = math.lerp(previous.TransportLanding, motion.TransportLanding, t);
                }
                if (Prefab is AtlasVesselStudyAppearance && AtlasContainerRules.IsAircraftCarrier(Prefab.UnitId))
                {
                    bool openingLift = previous.CarrierArmLift == 0 && motion.CarrierArmLift > 0;
                    bool openingReach = previous.CarrierArmReach == 0 && motion.CarrierArmReach > 0;
                    bool openingTool = previous.CarrierArmTool == 0 && motion.CarrierArmTool > 0;
                    if (!openingLift) frame.CarrierArmLift = math.lerp(previous.CarrierArmLift, motion.CarrierArmLift, t);
                    if (!openingReach) frame.CarrierArmReach = math.lerp(previous.CarrierArmReach, motion.CarrierArmReach, t);
                    if (!openingTool) frame.CarrierArmTool = math.lerp(previous.CarrierArmTool, motion.CarrierArmTool, t);
                    if (frame.CarrierArmLift < 1f) frame.CarrierArmReach = 0f;
                    if (frame.CarrierArmReach < 1f) frame.CarrierArmTool = 0f;
                    if (previous.CarrierDeckActivity == motion.CarrierDeckActivity && motion.CarrierDeckActivity != 0 &&
                        motion.CarrierRunwayProgress >= previous.CarrierRunwayProgress)
                        frame.CarrierRunwayProgress = math.lerp(previous.CarrierRunwayProgress, motion.CarrierRunwayProgress, t);
                }
                if (AtlasStrategicRules.HasStrategicAperture(Prefab.UnitId))
                {
                    bool opening = previous.StrategicAperture == 0 && motion.StrategicAperture > 0;
                    if (!opening)
                        frame.StrategicAperture = math.lerp(previous.StrategicAperture, motion.StrategicAperture, t);
                }
                for (int i = 0; i < frame.Additional.Length && i < previous.Additional.Length; ++i)
                {
                    var mount = frame.Additional[i];
                    var prior = previous.Additional[i];
                    mount.AimDegrees = Mathf.LerpAngle(prior.AimDegrees, mount.AimDegrees, t);
                    if (mount.ShotTick == prior.ShotTick) mount.Fire = math.lerp(prior.Fire, mount.Fire, t);
                    frame.Additional[i] = mount;
                }
                var pose = last;
                var yaw = manager.GetComponentData<UnitTurretYaw>(Unit);
                samples.Interpolate(time, ref pose, ref yaw);
                frame.AimDegrees = Mathf.DeltaAngle(math.degrees(pose.HeadingRadians), math.degrees(yaw.WorldYawRadians));
                // Action onset belongs to the committed event. Smooth only its recovery.
                if (previous.ShotTick == motion.ShotTick) frame.Fire = math.lerp(previous.Fire, motion.Fire, t);
                if (previous.HitTick == motion.HitTick) frame.Hit = math.lerp(previous.Hit, motion.Hit, t);
                // 连续地形已旋转整个模型，不能再让履带或支架叠加一次坡度。
                frame.GroundNormal = map.Blueprint.IsCreated && map.Blueprint.Value.HeightField.IsCreated
                    ? math.up() : math.rotate(math.inverse(body.Rotation), UnitLayerPose.GroundNormal(map, body.Position.xz));
                return frame;
            }

            public bool PresentDeath(EntityManager manager, uint tick, bool commonColor, ProjectileVisualSystem canal)
            {
                HideDeckAircraft();
                if (Instance == null || deathTick == 0 || !manager.HasComponent<Wreckage>(Unit))
                    return false;
                if (canal != null)
                {
                    if (!canal.TryDeath(Unit, out var death) || death.Tick != deathTick) return false;
                    // 毁灭演出会改变关节、隐藏模块，普通单位也会重设姿态。必须在第一次改动前取样。
                    if (!capturedWreck)
                    {
                        canal.CaptureWreck(Instance, Prefab, death);
                        capturedWreck = true;
                    }
                    if (CanalDestruction.Staged(death.UnitType) || Instance is AtlasVesselStudyAppearance)
                    {
                        destruction ??= new CanalDestruction(Instance, death, canal.SinkingHeight(Instance, death));
                        return destruction.Draw(Instance, tick - death.Tick + canal.CombatPhase);
                    }
                }
                if (tick - deathTick >= CanalDestruction.Brief) return false;
                var pose = manager.GetComponentData<UnitPose>(Unit);
                byte seat = manager.GetComponentData<UnitSeatTeam>(Unit).SeatIndex;
                Instance.SetCasting(false);
                Instance.SetColors(UnitSeatColor.FromSeat(seat, commonColor).Value, new Vector4(1, 0, 0, 0));
                var center = pose.Center;
                center.y = Instance.transform.position.y;
                Instance.transform.SetPositionAndRotation(center, quaternion.RotateY(pose.HeadingRadians));
                if (Instance is AtlasStructureAppearance structure) structure.SetPassage(null);
                motion.Tick = tick;
                motion.Time = tick / (float)MatchState.TickRate;
                motion.Speed = motion.Fire = motion.Hit = 0;
                motion.Additional.Clear();
                motion.Death = (tick - deathTick + 1) / (float)CanalDestruction.Brief;
                Instance.Pose(motion);
                return true;
            }

            public void Release()
            {
                known = false;
                last = default;
                health = 0;
                nextFire = 0;
                observedLaunchTick = 0;
                observedTransferTick = 0;
                observedStrategicLaunchTick = 0;
                observedStrategicInterceptTick = 0;
                bayPhase = 0;
                carrierArmPhase = 0;
                motion = previous = default;
                deathTick = 0;
                Hide();
                destruction = null;
                capturedWreck = false;
            }

            public void Hide()
            {
                Parts?.Hide();
                HideDeckAircraft();
                if (Instance == null) return;
                using var destroy = StageDiagnostics.Measure(Stage.AppearanceSpawnDestroy);
                // Destroy is deferred. Suppress the whole hierarchy, including shadows, now.
                if (Pool != null && destruction == null) Pool.Return(Prefab, Instance, Structure);
                else
                {
                    Instance.gameObject.SetActive(false);
                    ArmyModelPool.Destroy(Instance);
                }
                Instance = null;
                Structure = null;
            }
        }

        private readonly Dictionary<ushort, UnitAppearance> definitions = new();
        private readonly List<Binding> bindings = new();
        private readonly List<(byte Seat, Bounds Body)> departures = new();
        private readonly List<(Binding Binding, AtlasStructureAppearance Model, bool Batch,
            float4 Color, float4 Visual, float Boost, bool Cast)> structures = new();

        public void Bind(IEnumerable<UnitAppearance> appearances)
        {
            Clear();
            foreach (var prefab in appearances)
            {
                if (!prefab) continue;
                if (!definitions.TryAdd(prefab.UnitId, prefab))
                    throw new ArgumentException($"Duplicate appearance for Unit ID {prefab.UnitId}.");
                var batch = prefab switch
                {
                    AtlasVesselStudyAppearance vessel => ArmyBatch.RegisterVessel(vessel),
                    AtlasAircraftStudyAppearance plane => ArmyBatch.RegisterAircraft(plane),
                    _ => ArmyBatch.Register(prefab)
                };
                if (batch != null) armyBatches.Add(prefab.UnitId, batch);
            }
        }

        internal UnitAppearance Find(ushort id) => definitions.GetValueOrDefault(id);

        public UnitAppearance VisibleModel(uint source) =>
            emitters.TryGetValue(source, out var binding) ? binding.Instance : null;

        public UnitAppearance VisibleDeckAircraft(uint source) =>
            emitters.TryGetValue(source, out var binding) ? binding.DeckAircraft : null;

        internal void Track(Entity unit, Entity chassis, UnitAppearance prefab, in UnitDefinitionBlob definition)
        {
            armyBatches.TryGetValue(prefab.UnitId, out var batch);
            var binding = new Binding
            {
                Batch = batch,
                Pool = batch != null || prefab is AtlasColossusStudyAppearance or AtlasStructureAppearance
                    or AtlasVesselStudyAppearance or AtlasAircraftStudyAppearance ? armyPool : null,
                Unit = unit, Chassis = chassis, Prefab = prefab, MoveSpeed = definition.Combat.MoveSpeed,
                Seat = EntityManager.GetComponentData<UnitSeatTeam>(unit).SeatIndex,
                SettleTicks = definition.Weapon.SettleTicks
            };
            bindings.Add(binding);
            if (!EntityManager.HasComponent<SimId>(unit)) return;
            binding.Source = EntityManager.GetComponentData<SimId>(unit).Value;
            emitters[binding.Source] = binding;
        }

        private readonly Dictionary<uint, (Entity Unit, int Teams)> sources = new();
        private readonly Dictionary<uint, Binding> emitters = new();
        // A shot may span several commits before its first draw. Keep that first visible
        // Tick with the authorization so pausing and repeated camera draws are idempotent.
        private struct ShotView
        {
            public uint FirstVisibleTick;
            public float3 Emission;
            public bool HasModel;
            public int Teams;
        }

        private Dictionary<uint, ShotView> allowed = new(), current = new();
        private uint observedTick;
        private int combatTeam = -2;
        private readonly List<(Projectile Round, bool Model)> teamTracers = new();
        // 暗处命中会移除真实弹体，却不能改变本队曳光的首帧和寿命。
        private readonly Dictionary<uint, uint> tracerFirstVisible = new();
        internal IReadOnlyList<(Projectile Round, bool Model)> TeamTracers => teamTracers;

        internal Entity ShotSource(uint id) => sources.TryGetValue(id, out var entry) ? entry.Unit : Entity.Null;

        internal bool CanShowShot(uint id) => allowed.ContainsKey(id);

        internal bool HasModelEffect(uint id) => allowed.TryGetValue(id, out var shot) && shot.HasModel;

        internal bool StartsAtEmitter(Projectile shot, bool trace)
        {
            uint first;
            if (trace) first = tracerFirstVisible[shot.ShotId];
            else if (allowed.TryGetValue(shot.ShotId, out var state)) first = state.FirstVisibleTick;
            else return false;
            if (first != 0 && first != observedTick) return false;
            if (!emitters.TryGetValue(shot.SourceId, out var binding) || binding.Instance == null) return false;
            var weapon = binding.Instance.Motion.Mount(shot.MountIndex);
            return weapon.Fire > 0 && weapon.ShotTick == shot.LaunchTick;
        }

        internal void MarkVisible(uint id, float3 origin)
        {
            // 切换全知和本队视角时，已经离膛的弹体不能再次从炮口出发。
            if (tracerFirstVisible.TryGetValue(id, out uint first) && first == 0)
                tracerFirstVisible[id] = observedTick;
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
            return Origin(shot.SourceId, shot.LaunchTick, shot.PositionAt(0), shot.MountIndex, shot.ShotId);
        }

        internal float3 Origin(uint source, uint tick, float3 fallback, int mountIndex = 0, uint shotId = 0)
        {
            if (!emitters.TryGetValue(source, out var binding))
            {
                // Legacy bodies emit from the center, with no authored marker.
                return sources.TryGetValue(source, out var entry) && SpectatorMotion.TryGetPose(EntityManager, entry.Unit, out var pose, out _)
                    ? pose.Center : fallback;
            }
            if (binding.Instance == null) return fallback;
            var weapon = binding.Instance.Motion.Mount(mountIndex);
            if (weapon.Fire <= 0 || weapon.ShotTick != tick) return fallback;
            var muzzle = binding.Instance.Muzzle(mountIndex, shotId);
            return muzzle != null ? (float3)muzzle.position : fallback;
        }

        internal void Observe(Entity match, int team)
        {
            // 暂停中也可连续切队，下一次绘制前先撤销上个视角的订单与投影。
            Construction?.Production.Clear();
            uint tick = EntityManager.GetComponentData<MatchState>(match).Tick;
            bool capture = EntityManager.HasBuffer<CombatSample>(match);
            foreach (var binding in bindings) binding.Observe(EntityManager, tick, team, capture, combatTeam == team);

            // Admit effects only at launch, then require uninterrupted authorization.
            // In particular a visible impact point cannot reveal a hidden source.
            var rounds = EntityManager.GetBuffer<Projectile>(match, true);
            var beams = EntityManager.GetBuffer<LaserLance>(match, true);
            current.Clear();
            var samples = capture ? EntityManager.GetBuffer<CombatSample>(match, true) : default;
            if (capture && combatTeam != team)
            {
                allowed.Clear();
                teamTracers.Clear();
                tracerFirstVisible.Clear();
                combatTeam = team;
            }
            if (rounds.Length > 0 || beams.Length > 0 || capture && samples.Length > 0)
            {
                sources.Clear();
                foreach (var (id, owner, intel, entity) in SystemAPI.Query<RefRO<SimId>, RefRO<UnitSeatTeam>, RefRO<TeamIntel>>().WithNone<EmbarkedState>().WithEntityAccess())
                    sources.Add(id.ValueRO.Value, (entity, Observation.Teams(owner.ValueRO.TeamIndex, intel.ValueRO)));
            }
            if (observedTick != tick)
            {
                for (int i = teamTracers.Count - 1; i >= 0; i--)
                {
                    var tracer = teamTracers[i].Round;
                    if ((tick - tracer.LaunchTick) / (float)MatchState.TickRate >= tracer.Lifetime)
                    {
                        tracerFirstVisible.Remove(tracer.ShotId);
                        teamTracers.RemoveAt(i);
                    }
                }
            }
            // 本刻已经移除的弹也要留下发射许可。本队仍只使用发射时可推算的曳光。
            if (capture)
            {
                foreach (var sample in samples)
                    if (sample.Tick == tick && !sample.Death && !sample.Beam) ObserveRound(sample.Round);
            }
            else foreach (var shot in rounds) ObserveRound(shot);

            void ObserveRound(Projectile shot)
            {
                if (shot.LaunchTick == tick && observedTick != tick && (!capture || shot.Team == team))
                    RememberTeamTracer(shot, capture);
                Admit(shot.ShotId, shot.LaunchTick, shot.SourceId, (1 << shot.Team) | Teams(shot.SourceId));
            }
            foreach (var shot in beams)
                Admit(shot.ShotId, shot.Tick, shot.SourceId, Teams(shot.SourceId) & Teams(shot.HitId));
            (allowed, current) = (current, allowed);
            observedTick = tick;

            int Teams(uint id) => sources.TryGetValue(id, out var entry) ? entry.Teams : 0;

            void Admit(uint id, uint launch, uint source, int teams)
            {
                // Keep the launch style even if the source is destroyed during flight.
                if (allowed.TryGetValue(id, out var shot)) shot.Teams &= teams;
                else if (launch == tick && observedTick != tick)
                    shot = new ShotView { HasModel = emitters.ContainsKey(source), Teams = teams };
                else return;
                if (Observation.Allows(shot.Teams, team)) current[id] = shot;
            }
        }

        // Use only information available to the firing team at launch. Even an optical
        // target can disappear in flight, so a hidden impact must not end this trace.
        private void RememberTeamTracer(in Projectile shot, bool capture)
        {
            float3 velocity;
            float duration;
            if (shot.AnonymousAim)
            {
                // Project the signal onto the muzzle plane. The physical round's pitch
                // and travel time would both reveal the height of the hidden hull.
                if (!sources.TryGetValue(shot.SourceId, out var source)) return;
                var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
                var id = EntityManager.GetComponentData<UnitIdentity>(source.Unit);
                var definition = catalog.Value.GetByIndex(id.CatalogIndex);
                if (EntityManager.HasComponent<AtlasBuilding>(source.Unit))
                    EntityManager.GetComponentData<AtlasBuilding>(source.Unit).Apply(ref definition, id);
                var weapon = shot.MountIndex == 0 ? definition.Weapon
                    : catalog.Value.GetAdditionalWeapon(definition, shot.MountIndex);
                float2 delta = shot.AimPosition - shot.Origin.xz;
                if (shot.MountIndex == 0 && id.Faction == Faction.Atlas)
                    weapon = AtlasWeapons.AtRange(id.UnitId, weapon, math.lengthsq(delta));
                if (!Ballistics.Solve(new float3(delta.x, 0, delta.y), weapon, out velocity, out duration)) return;
                duration += shot.DropSeconds;
            }
            else
            {
                velocity = shot.Velocity;
                duration = shot.AimDuration;
            }
            tracerFirstVisible[shot.ShotId] = 0;
            teamTracers.Add((new Projectile
            {
                ShotId = shot.ShotId,
                Team = shot.Team, SourceSeat = shot.SourceSeat, SourceId = shot.SourceId, LaunchTick = shot.LaunchTick,
                MountIndex = shot.MountIndex, LaunchHeight = shot.LaunchHeight, DropSeconds = shot.DropSeconds,
                Origin = shot.Origin, Velocity = velocity, Gravity = shot.Gravity, Lifetime = duration,
                StrategicTier = shot.StrategicTier,
                // 交火运河只用己方发射时已知的武器参数区分次要曳光。
                Damage = capture ? shot.Damage : 0, SplashRadius = capture ? shot.SplashRadius : 0
            }, emitters.ContainsKey(shot.SourceId)));
        }

        protected override void OnUpdate()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            using var sync = StageDiagnostics.Measure(Stage.AppearanceSync);
            bool hasObserver = SystemAPI.TryGetSingleton<IntelObserverSingleton>(out var intel);
            if (SystemAPI.TryGetSingletonEntity<MatchState>(out var match) && hasObserver)
                Observe(match, intel.TeamIndex);
            // Preview worlds can draw directly without installing a fixed-step publisher.
            bool requireSight = UseObserverSnapshot && World.GetExistingSystemManaged<UnitMotionSystem>() != null;
            // No further Tick will retire a destruction pose after the last assassination.
            bool playDeaths = match != Entity.Null && !EntityManager.GetComponentData<MatchState>(match).Finished &&
                (!SystemAPI.TryGetSingleton<StrategicZoomSingleton>(out var zoom) || zoom.World25DAlpha > .001f);
            ProjectileVisualSystem canal = null;
            if (match != Entity.Null && EntityManager.HasBuffer<CombatSample>(match))
            {
                canal = World.GetExistingSystemManaged<ProjectileVisualSystem>();
                if (canal == null || !hasObserver || !canal.PrepareDeaths(match, observedTick, intel.TeamIndex))
                {
                    playDeaths = false;
                    canal = null;
                }
            }
            SystemAPI.TryGetSingleton<MapBlueprintSingleton>(out var map);
            bool waves = Battlefield != null && Battlefield.WavesEnabled && map.Blueprint.IsCreated &&
                map.Blueprint.Value.HeightField.IsCreated && map.Blueprint.Value.HeightField.HasCompetitiveEnvironment;
            float waveTime = (float)(observedTick / (double)MatchState.TickRate);
            SystemAPI.TryGetSingleton<UnitCatalogSingleton>(out var catalog);
            SystemAPI.TryGetSingleton<SpectatorDisplay>(out var display);
            Construction?.Begin(EntityManager, hasObserver ? match : Entity.Null, intel.TeamIndex, observedTick);
            armyPool.Expire(UnityEngine.Time.realtimeSinceStartupAsDouble);
            departures.Clear();
            structures.Clear();
            // Consume only the pose, visibility and palette already authorized for this view.
            for (int i = bindings.Count - 1; i >= 0; i--)
            {
                var binding = bindings[i];
                var chassis = binding.Chassis;
                if (!EntityManager.Exists(chassis))
                {
                    binding.Parts?.Release();
                    binding.Parts = null;
                    if (binding.Instance) binding.Instance.SetInstanced(false);
                    if (playDeaths && binding.PresentDeath(EntityManager, observedTick, display.CommonColor, canal)) continue;
                    canal?.RetireDeath(binding.Unit);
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
                var samples = EntityManager.GetComponentData<UnitPoseSamples>(binding.Unit);
                if (requireSight && (!hasObserver || match == Entity.Null ||
                    samples.Sight.At(observedTick, intel.TeamIndex) != ObserverContact.Identified))
                {
                    binding.Hide();
                    continue;
                }
                var pose = EntityManager.GetComponentData<LocalTransform>(chassis);
                var color = EntityManager.GetComponentData<UnitSeatColor>(chassis).Value;
                var identity = EntityManager.GetComponentData<UnitIdentity>(binding.Unit);
                var building = EntityManager.HasComponent<AtlasBuilding>(binding.Unit)
                    ? EntityManager.GetComponentData<AtlasBuilding>(binding.Unit) : default;
                bool identified = hasObserver && samples.Sight.At(observedTick, intel.TeamIndex) == ObserverContact.Identified;
                if (Construction != null && building.IsSite && !identified)
                {
                    binding.Hide();
                    continue;
                }
                var model = binding.EnsureModel(identity, building, structureBatches);
                bool cast = identified && samples.CastShadow;
                bool leaving = EntityManager.HasComponent<FactoryEgress>(binding.Unit);
                bool eligible = InstanceMidrangeTanks && binding.Batch != null && identified &&
                    identity.Faction == Faction.Atlas && identity.UnitId == model.UnitId &&
                    !building.IsSite && !leaving && samples.Detail == UnitDetail.Lod1;
                bool structureBatch = eligible && identity.IsStructure && building.IsDeployed && model is AtlasStructureAppearance;
                bool batch = eligible && !identity.IsStructure && model is not AtlasStructureAppearance;
                if (!structureBatch)
                {
                    if (batch) binding.Parts ??= binding.Batch.Create(EntityManager);
                    else binding.Parts?.Hide();
                    model.SetInstanced(batch);
                    model.SetCasting(!batch && cast);
                }
                float transportLanding = model is AtlasAircraftStudyAppearance plane && plane.Transfers.Length > 0 &&
                    EntityManager.HasComponent<AtlasTransportBayState>(binding.Unit)
                    ? EntityManager.GetComponentData<AtlasTransportBayState>(binding.Unit).LandingProgress : 0f;
                if (identity.Faction == Faction.Atlas && catalog.Catalog.IsCreated)
                    AtlasModelPose.Align(ref pose, model, identity, catalog.Catalog.Value.GetByIndex(identity.CatalogIndex),
                        building, map, transportLanding);
                bool mobile = Construction != null && model is AtlasColossusStudyAppearance &&
                    AtlasColossusFactory.IsMobileFactory(identity, building.IsSite) &&
                    map.Blueprint.IsCreated && catalog.Catalog.IsCreated;
                // 尾舱和投影共用生产系统当刻的涉水判定，不能等插值后的车身跟上。
                bool transport = leaving || (mobile
                    ? AtlasColossusFactory.IsWading(ref map.Blueprint.Value,
                        catalog.Catalog.Value.GetByIndex(identity.CatalogIndex), EntityManager.GetComponentData<UnitPose>(binding.Unit))
                    : !building.IsSite && identity.WalksOnSeabed && map.Blueprint.IsCreated &&
                        pose.Position.y - math.rotate(pose.Rotation, math.up()).y * pose.Scale < map.Blueprint.Value.WaterY);
                var motion = binding.Pose(EntityManager, transport, map, pose, SystemAPI.Time.ElapsedTime);
                if (waves && identified && model is AtlasVesselStudyAppearance vessel)
                    CanalWaves.Apply(ref pose, identity, vessel.Datum, ref map.Blueprint.Value, waveTime, motion);
                model.transform.SetPositionAndRotation(pose.Position, pose.Rotation);
                model.transform.localScale = Vector3.one * pose.Scale;
                var detail = samples.Detail;
                bool highlight = identified && visual.w > .5f && detail != UnitDetail.Symbol;
                visual.z = OutlineWidth(samples.Outline.x, visual.x, highlight);
                visual.w = highlight ? math.max(.45f, samples.Outline.y) : samples.Outline.y;
                model.SetDetail(detail == UnitDetail.Legacy && model is AtlasColossusStudyAppearance ? UnitDetail.Lod0 : detail);
                if (model is UniversalFactoryAppearance factory)
                {
                    var state = EntityManager.HasComponent<FactoryAppearanceState>(binding.Unit)
                        ? EntityManager.GetComponentData<FactoryAppearanceState>(binding.Unit) : default;
                    factory.SetConfiguration(state.Module, state.Tier);
                    factory.Retooling = state.Retooling;
                }
                bool own = intel.TeamIndex < 0 ||
                    EntityManager.GetComponentData<UnitSeatTeam>(binding.Unit).TeamIndex == intel.TeamIndex;
                // 只有本队和全知视角能看见单独关闭雷达的状态。
                var consumer = own && EntityManager.HasComponent<EnergyConsumer>(binding.Unit)
                    ? EntityManager.GetComponentData<EnergyConsumer>(binding.Unit) : default;
                if (Construction != null && building.IsSite)
                {
                    // 未竣工的风机、吊臂和雷达都保持静止，模型切队时也不带入受击或作业姿势。
                    motion = new UnitMotion { Battlefield = true, GroundNormal = motion.GroundNormal };
                    model.SetConstruction(Construction.Site(model, binding.Source, binding.Seat, building.SiteOrderId, own));
                }
                else if (model is AtlasStructureAppearance || Construction != null && model is AtlasColossusStudyAppearance)
                    model.SetConstruction(default);
                bool powered = !building.IsSite && building.IsDeployed && !consumer.Offline;
                if (model is AtlasDefenseAppearance tower) tower.Powered = powered;
                if (model is AtlasStrategicAppearance battery) battery.Powered = powered;
                // 连续坡面由模拟逐炮清除失效目标。旧图完全没顶、出厂和静态封舱样板仍整车收炮。
                if (model is AtlasColossusStudyAppearance && transport && !leaving)
                    motion.ColossusMountsIndependent = map.Blueprint.Value.HeightField.IsCreated ||
                        (identity.Domain != CombatDomain.Submerged &&
                         pose.Position.y - pose.Scale + ColossusMounts.BodyHeight > map.Blueprint.Value.WaterY);
                // Only the current visible binding's authorized motion may drive a flash.
                float boost = SpectatorDaylight.LampBoost(Moonlit,
                    identity.IsStructure || identity.IsCommandCore, Mathf.Max(motion.Fire, motion.Hit));
                if (!batch) model.SetColors(color, visual, boost);
                motion.Offline = !powered;
                if (!powered && model is AtlasStrategicAppearance) motion.StrategicAperture = 0;
                motion.RadarPaused = consumer.RadarPaused;
                motion.ShieldActive = model is AtlasStrategicAppearance &&
                    EntityManager.HasComponent<EnergyShield>(binding.Unit) &&
                    EntityManager.GetComponentData<EnergyShield>(binding.Unit).Mode == ShieldMode.Active;
                WorkAssignment work = default;
                if (AtlasBuilding.IsEngineer(identity.UnitId) && !motion.TransportPose &&
                    own && EntityManager.HasComponent<WorkAssignment>(binding.Unit))
                {
                    work = EntityManager.GetComponentData<WorkAssignment>(binding.Unit);
                    motion.Working = Construction == null ? work.OrderId != 0 || work.WreckId != 0 :
                        identified && Construction.Working(binding.Source, binding.Seat, work);
                }
                if (identity.Domain is CombatDomain.SeaSurface or CombatDomain.Air) motion.GroundNormal = Vector3.up;
                model.Pose(motion);
                if (motion.Working && own && identified) Construction?.Tool(binding.Source, model, work);
                if (model is AtlasColossusStudyAppearance colossus && map.Blueprint.IsCreated)
                {
                    colossus.FitLanding(ref map.Blueprint.Value.HeightField);
                    if (mobile && !transport && identified && own && EntityManager.HasComponent<Health>(binding.Unit) &&
                        EntityManager.GetComponentData<Health>(binding.Unit).Current > 0)
                        Construction.Production.MobileLine(EntityManager, binding.Unit, binding.Source, colossus, definitions);
                }
                if (batch)
                    binding.Parts.Draw(model, color, visual, boost, cast);
                if (model is AtlasVesselStudyAppearance carrierModel && AtlasContainerRules.IsAircraftCarrier(identity.UnitId))
                {
                    AtlasAircraftStudyAppearance deckPrefab = null;
                    if (own && EntityManager.HasComponent<AtlasCarrierState>(binding.Unit) &&
                        EntityManager.HasBuffer<EmbarkedPassenger>(binding.Unit))
                    {
                        var carrierState = EntityManager.GetComponentData<AtlasCarrierState>(binding.Unit);
                        if (carrierState.Phase == AtlasCarrierPhase.Launching && carrierState.ActiveAircraftSimId != 0)
                        {
                            var passengers = EntityManager.GetBuffer<EmbarkedPassenger>(binding.Unit, true);
                            for (int p = 0; p < passengers.Length; p++)
                            {
                                if (passengers[p].PassengerSimId != carrierState.ActiveAircraftSimId) continue;
                                var passengerEntity = passengers[p].PassengerEntity;
                                if (EntityManager.Exists(passengerEntity) &&
                                    EntityManager.HasComponent<UnitIdentity>(passengerEntity))
                                {
                                    ushort aircraftUnitId = EntityManager.GetComponentData<UnitIdentity>(passengerEntity).UnitId;
                                    if (!AtlasContainerRules.IsAirTransport(aircraftUnitId))
                                        deckPrefab = definitions.GetValueOrDefault(aircraftUnitId) as AtlasAircraftStudyAppearance;
                                }
                                break;
                            }
                        }
                    }
                    if (deckPrefab != null)
                    {
                        var deckModel = binding.EnsureDeckAircraft(deckPrefab);
                        var deckDetail = detail is UnitDetail.Lod0 or UnitDetail.Lod1 or UnitDetail.Lod2
                            ? detail : UnitDetail.Lod0;
                        carrierModel.PositionOnDeck(deckModel, deckDetail, motion.CarrierRunwayProgress, landing: false);
                        deckModel.SetColors(color, visual, SpectatorDaylight.LampBoost(Moonlit, false, 0));
                    }
                    else binding.HideDeckAircraft();
                }
                binding.Structure?.Aim(motion, powered);
                if (Construction != null && identified && own && !building.IsSite && building.IsDeployed &&
                    identity.Faction == Faction.Atlas && identity.UnitId is 108 or 175 && catalog.Catalog.IsCreated &&
                    EntityManager.HasComponent<Health>(binding.Unit) && EntityManager.GetComponentData<Health>(binding.Unit).Current > 0)
                    Construction.Production.FixedLine(EntityManager, binding.Unit, binding.Source, identity,
                        building, model, ref catalog.Catalog.Value, definitions);
                if (model is AtlasStructureAppearance structure && building.IsDeployed)
                    structures.Add((binding, structure, structureBatch, color, visual, boost, cast));
                else if (leaving && identity.Faction == Faction.Atlas && VisibleBounds(model) is Bounds box)
                    departures.Add((binding.Seat, box));
            }
            using (StageDiagnostics.Measure(Stage.AppearanceOpenPassages)) OpenPassages();
            Construction?.Draw(display);
        }

        private static Bounds? VisibleBounds(UnitAppearance model)
        {
            Bounds? body = null;
            foreach (var part in model.SeatRegions)
            {
                if (!part.enabled || !part.gameObject.activeInHierarchy) continue;
                var bounds = part.bounds;
                if (body.HasValue) bounds.Encapsulate(body.Value);
                body = bounds;
            }
            return body;
        }

        // 两边都已通过本视角的目视与缩放判定。沿途的相邻建筑也要给同席单位让出通道。
        private void OpenPassages()
        {
            foreach (var (binding, model, batch, color, visual, boost, cast) in structures)
            {
                Bounds? passage = null;
                foreach (var (owner, body) in departures)
                {
                    if (binding.Seat != owner) continue;
                    var box = body;
                    box.Expand(.06f);
                    foreach (var part in model.SeatRegions)
                    {
                        if (!part.enabled || !part.gameObject.activeInHierarchy || !part.bounds.Intersects(box)) continue;
                        if (passage.HasValue) box.Encapsulate(passage.Value);
                        passage = box;
                        break;
                    }
                }
                model.SetPassage(passage);
                if (!batch) continue;
                // 等同席出厂单位全部定位后才决定是否合批，门洞裁剪同时影响主体、描边和阴影。
                bool instance = !passage.HasValue;
                model.SetInstanced(instance);
                model.SetCasting(!instance && cast);
                if (instance)
                {
                    binding.Parts ??= binding.Batch.Create(EntityManager);
                    binding.Parts.Draw(model, color, visual, boost, cast);
                }
                else binding.Parts?.Hide();
            }
        }

        internal void Clear()
        {
            Battlefield = null;
            Construction?.Production.Dispose();
            Construction = null;
            foreach (var binding in bindings)
            {
                binding.Release();
                binding.Parts?.Release();
            }
            armyBatches.Clear();
            structureBatches.Clear();
            armyPool.Clear();
            bindings.Clear();
            departures.Clear();
            structures.Clear();
            definitions.Clear();
            emitters.Clear();
            observedTick = 0;
            combatTeam = -2;
            teamTracers.Clear();
            tracerFirstVisible.Clear();
            allowed.Clear();
            current.Clear();
            sources.Clear();
        }

        protected override void OnDestroy() => Clear();
    }
}

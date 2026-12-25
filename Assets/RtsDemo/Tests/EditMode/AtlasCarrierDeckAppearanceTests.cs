using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasCarrierDeckAppearanceTests
    {
        private static readonly string[] LiftParts = { "ServiceL", "ServiceR" };
        private static readonly string[] ReachParts =
        {
            "ServiceLSlew", "ServiceRSlew",
            "ServiceLLift", "ServiceRLift",
            "ServiceLElbow", "ServiceRElbow"
        };
        private static readonly string[] ToolParts = { "ServiceLWrist", "ServiceRWrist" };

        private static CombatTestWorld CreateOceanWorld(params ushort[] team0Roster) =>
            new(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, team0Roster),
                CombatTestWorld.Funded(4, 20, 2, 175)
            }, 24, 16, terrain: (_, y) => new MapCell(y >= 6 ? ElevationTier.Seabed : ElevationTier.Plains));

        private static Entity FindUnit(CombatTestWorld game, ushort unitId) =>
            game.Units.First(u => game.Manager.GetComponentData<UnitIdentity>(u).UnitId == unitId);

        private static uint NextTick(CombatTestWorld game) =>
            game.Manager.GetComponentData<MatchState>(game.Match).Tick + 1;

        private static UnitAppearance DeckAircraft(CombatTestWorld game, Entity carrier) =>
            game.Manager.World.GetExistingSystemManaged<UnitAppearanceSystem>()
                .VisibleDeckAircraft(game.Manager.GetComponentData<SimId>(carrier).Value);

        private static void EmbarkDirect(EntityManager manager, Entity carrier, Entity aircraft, int sequence)
        {
            uint carrierSimId = manager.GetComponentData<SimId>(carrier).Value;
            uint aircraftSimId = manager.GetComponentData<SimId>(aircraft).Value;
            var aircraftId = manager.GetComponentData<UnitIdentity>(aircraft);
            byte weight = AtlasContainerRules.SlotWeightOf(aircraftId.Tier);
            manager.AddComponentData(aircraft, new EmbarkedState
            {
                HostEntity = carrier,
                HostSimId = carrierSimId,
                HostKind = EmbarkHostKind.AircraftCarrier,
                SlotWeight = weight,
                EmbarkTick = 1,
                Sequence = sequence
            });
            manager.GetBuffer<EmbarkedPassenger>(carrier).Add(new EmbarkedPassenger
            {
                PassengerEntity = aircraft,
                PassengerSimId = aircraftSimId,
                SlotWeight = weight,
                Sequence = sequence
            });
        }

        private static void Draw(CombatTestWorld game, AtlasBattlefieldAppearanceTests.View view,
            Entity[] units, uint advance = 1, IntelMask sight = IntelMask.Optical)
        {
            var manager = game.Manager;
            var state = manager.GetComponentData<MatchState>(game.Match);
            state.Tick += advance;
            manager.SetComponentData(game.Match, state);
            foreach (var unit in units)
            {
                if (!manager.Exists(unit) || !manager.HasComponent<UnitPose>(unit)) continue;
                var pose = manager.GetComponentData<UnitPose>(unit);
                manager.SetComponentData(unit, new TeamIntel
                {
                    Team1 = new IntelEcho { Mask = sight, Position = pose.Position }
                });
            }
            view.Draw();
        }

        private static float GestureDrive(AtlasVesselStudyAppearance model, string partName)
        {
            var g = model.Gestures.Single(x => x.Part.name == partName);
            if (g.Offset.sqrMagnitude > 1e-6f)
                return Vector3.Dot(g.Part.localPosition - g.Rest, g.Offset) / g.Offset.sqrMagnitude;
            return Quaternion.Angle(Quaternion.identity, g.Part.localRotation) / g.Rotation.magnitude;
        }

        private static void AssertServiceArmsStowed(AtlasVesselStudyAppearance model)
        {
            Assert.That(model.Motion.CarrierArmLift, Is.EqualTo(0f));
            Assert.That(model.Motion.CarrierArmReach, Is.EqualTo(0f));
            Assert.That(model.Motion.CarrierArmTool, Is.EqualTo(0f));
            foreach (var name in LiftParts.Concat(ReachParts).Concat(ToolParts))
            {
                var g = model.Gestures.Single(x => x.Part.name == name);
                Assert.That(g.Part.localPosition, Is.EqualTo(g.Rest));
                Assert.That(g.Part.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(GestureDrive(model, name), Is.EqualTo(0f).Within(.001f));
            }
        }

        private static void AssertServiceArmTransformsMatchMotion(AtlasVesselStudyAppearance model)
        {
            foreach (var name in LiftParts)
                Assert.That(GestureDrive(model, name), Is.EqualTo(model.Motion.CarrierArmLift).Within(.001f));
            foreach (var name in ReachParts)
                Assert.That(GestureDrive(model, name), Is.EqualTo(model.Motion.CarrierArmReach).Within(.001f));
            foreach (var name in ToolParts)
                Assert.That(GestureDrive(model, name), Is.EqualTo(model.Motion.CarrierArmTool).Within(.001f));
        }

        [Test]
        public void HarbormasterServiceArmsFollowLiftReachToolInterlockAndStayStowedWhenIdle()
        {
            using var game = CreateOceanWorld(175, 144, 143, 142);
            var harbormaster = FindUnit(game, 144);
            var mariner = FindUnit(game, 143);
            var destroyer = FindUnit(game, 142);
            game.Place(harbormaster, 20, 40);
            game.Place(mariner, 44, 40);
            game.Place(destroyer, 68, 40);
            var ships = new[] { harbormaster, mariner, destroyer };

            using var view = new AtlasBattlefieldAppearanceTests.View(game);
            foreach (var ship in ships) view.Attach(ship);

            Draw(game, view, ships);
            var harbormasterModel = (AtlasVesselStudyAppearance)view.Model(harbormaster);
            var marinerModel = (AtlasVesselStudyAppearance)view.Model(mariner);
            var destroyerModel = (AtlasVesselStudyAppearance)view.Model(destroyer);
            Assert.That(harbormasterModel, Is.Not.Null);
            Assert.That(marinerModel, Is.Not.Null);
            Assert.That(destroyerModel, Is.Not.Null);
            Assert.That(marinerModel.Gestures.Any(g => g.Part.name.StartsWith("Service")), Is.False);
            Assert.That(destroyerModel.Gestures.Any(g => g.Part.name.StartsWith("Service")), Is.False);
            AssertServiceArmsStowed(harbormasterModel);

            // 展开顺序：先升柱到 1，再旋臂与俯仰伸展到 1，最后腕部工具持续往复工作。
            game.Manager.SetComponentData(harbormaster, new AtlasCarrierDeckState { Repairing = true });
            game.Manager.SetComponentData(mariner, new AtlasCarrierDeckState { Repairing = true });
            bool sawLiftOnly = false;
            bool sawReachOnly = false;
            bool sawToolActive = false;
            bool sawToolRising = false;
            bool sawToolFalling = false;
            float previousTool = 0f;
            float maxTool = 0f;

            for (int tick = 0; tick < 50; tick++)
            {
                Draw(game, view, ships);
                harbormasterModel = (AtlasVesselStudyAppearance)view.Model(harbormaster);
                AssertServiceArmTransformsMatchMotion(harbormasterModel);
                float lift = GestureDrive(harbormasterModel, "ServiceL");
                float reach = GestureDrive(harbormasterModel, "ServiceLSlew");
                float tool = GestureDrive(harbormasterModel, "ServiceLWrist");

                if (reach > .001f) Assert.That(lift, Is.EqualTo(1f).Within(.001f));
                if (tool > .001f)
                {
                    Assert.That(lift, Is.EqualTo(1f).Within(.001f));
                    Assert.That(reach, Is.EqualTo(1f).Within(.001f));
                }
                if (lift > .001f && lift < .999f && reach <= .001f && tool <= .001f) sawLiftOnly = true;
                if (lift >= .999f && reach > .001f && reach < .999f && tool <= .001f) sawReachOnly = true;
                if (lift >= .999f && reach >= .999f && tool > .05f)
                {
                    sawToolActive = true;
                    if (previousTool > .05f)
                    {
                        if (tool > previousTool + .001f) sawToolRising = true;
                        if (tool < previousTool - .001f) sawToolFalling = true;
                    }
                    if (tool > maxTool) maxTool = tool;
                    previousTool = tool;
                }
            }

            Assert.That(sawLiftOnly, Is.True);
            Assert.That(sawReachOnly, Is.True);
            Assert.That(sawToolActive, Is.True);
            Assert.That(sawToolRising, Is.True);
            Assert.That(sawToolFalling, Is.True);
            Assert.That(maxTool, Is.GreaterThan(.95f));

            // 逆序收拢：先收腕部工具到 0，再收旋臂与俯仰到 0，最后降柱归位。
            game.Manager.SetComponentData(harbormaster, default(AtlasCarrierDeckState));
            game.Manager.SetComponentData(mariner, default(AtlasCarrierDeckState));
            bool sawToolRetracting = false;
            bool sawReachRetracting = false;
            bool sawLiftRetracting = false;
            float retractStartTool = GestureDrive(harbormasterModel, "ServiceLWrist");

            for (int tick = 0; tick < 16; tick++)
            {
                Draw(game, view, ships);
                harbormasterModel = (AtlasVesselStudyAppearance)view.Model(harbormaster);
                AssertServiceArmTransformsMatchMotion(harbormasterModel);
                float lift = GestureDrive(harbormasterModel, "ServiceL");
                float reach = GestureDrive(harbormasterModel, "ServiceLSlew");
                float tool = GestureDrive(harbormasterModel, "ServiceLWrist");

                if (tool > .001f)
                {
                    Assert.That(reach, Is.EqualTo(1f).Within(.001f));
                    Assert.That(lift, Is.EqualTo(1f).Within(.001f));
                }
                if (reach > .001f) Assert.That(lift, Is.EqualTo(1f).Within(.001f));
                if (tool > .001f && tool < retractStartTool - .01f && reach >= .999f && lift >= .999f)
                    sawToolRetracting = true;
                if (tool <= .001f && reach > .001f && reach < .999f && lift >= .999f)
                    sawReachRetracting = true;
                if (tool <= .001f && reach <= .001f && lift > .001f && lift < .999f)
                    sawLiftRetracting = true;
            }

            Assert.That(sawToolRetracting, Is.True);
            Assert.That(sawReachRetracting, Is.True);
            Assert.That(sawLiftRetracting, Is.True);
            AssertServiceArmsStowed(harbormasterModel);

            // 非航母（142）与无机械臂航母（143）在维修通道下不受影响。
            Assert.That(view.Model(mariner), Is.Not.Null);
            Assert.That(view.Model(destroyer), Is.Not.Null);
            destroyerModel = (AtlasVesselStudyAppearance)view.Model(destroyer);
            var restRotations = destroyerModel.Gestures
                .Where(g => g.Part.name != "Radar")
                .ToDictionary(g => g.Part.name, g => (g.Part.localPosition, g.Part.localRotation));
            destroyerModel.Pose(new UnitMotion
            {
                Battlefield = true, Time = 1f,
                CarrierArmLift = 1f, CarrierArmReach = 1f, CarrierArmTool = 1f
            });
            foreach (var g in destroyerModel.Gestures.Where(g => g.Part.name != "Radar"))
            {
                var rest = restRotations[g.Part.name];
                Assert.That(g.Part.localPosition, Is.EqualTo(rest.localPosition));
                Assert.That(g.Part.localRotation, Is.EqualTo(rest.localRotation));
            }
        }

        [Test]
        public void CarrierDeckLaunchTaxiAlignsAlongStopToLaunchForOwnAndOmniscientView()
        {
            VerifyLaunchTaxi(0);
            VerifyLaunchTaxi(-1);

            static void VerifyLaunchTaxi(int observerTeam)
            {
                using var game = CreateOceanWorld(175, 143, 144, 131, 138, 105);
                var mariner = FindUnit(game, 143);
                var harbormaster = FindUnit(game, 144);
                var fighter = FindUnit(game, 131);
                var bomber = FindUnit(game, 138);
                var interceptor = FindUnit(game, 105);
                game.Place(mariner, 20, 40);
                game.Place(harbormaster, 52, 40);
                var tracked = new[] { mariner, harbormaster, fighter, bomber, interceptor };

                using var view = new AtlasBattlefieldAppearanceTests.View(game, observerTeam);
                foreach (var unit in tracked) view.Attach(unit);

                EmbarkDirect(game.Manager, mariner, fighter, 1);
                EmbarkDirect(game.Manager, harbormaster, bomber, 1);
                EmbarkDirect(game.Manager, harbormaster, interceptor, 2);

                Draw(game, view, tracked);
                Assert.That(view.Model(fighter), Is.Null);
                Assert.That(view.Model(bomber), Is.Null);
                Assert.That(view.Model(interceptor), Is.Null);
                Assert.That(DeckAircraft(game, mariner), Is.Null);
                Assert.That(DeckAircraft(game, harbormaster), Is.Null);

                AssertLaunchSweep(game, view, tracked, mariner, fighter, 131);
                AssertLaunchSweep(game, view, tracked, harbormaster, bomber, 138);
                AssertLaunchSweep(game, view, tracked, harbormaster, interceptor, 105);

                // 返回 Idle 后立即撤下甲板滑跑机。
                game.Manager.SetComponentData(mariner, default(AtlasCarrierState));
                game.Manager.SetComponentData(mariner, default(AtlasCarrierDeckState));
                game.Manager.SetComponentData(harbormaster, default(AtlasCarrierState));
                game.Manager.SetComponentData(harbormaster, default(AtlasCarrierDeckState));
                Draw(game, view, tracked);
                Assert.That(DeckAircraft(game, mariner), Is.Null);
                Assert.That(DeckAircraft(game, harbormaster), Is.Null);

                // 重新进入 Launching，随后分别验证航母销毁与隐藏时的清理。
                uint fighterSimId = game.Manager.GetComponentData<SimId>(fighter).Value;
                uint bomberSimId = game.Manager.GetComponentData<SimId>(bomber).Value;
                uint marinerSimId = game.Manager.GetComponentData<SimId>(mariner).Value;
                uint harbormasterSimId = game.Manager.GetComponentData<SimId>(harbormaster).Value;
                game.Manager.SetComponentData(mariner, new AtlasCarrierState
                {
                    Phase = AtlasCarrierPhase.Launching, ActiveAircraftSimId = fighterSimId
                });
                game.Manager.SetComponentData(mariner, new AtlasCarrierDeckState
                {
                    Activity = AtlasCarrierDeckActivity.Launching, RunwayProgress = .5f
                });
                game.Manager.SetComponentData(harbormaster, new AtlasCarrierState
                {
                    Phase = AtlasCarrierPhase.Launching, ActiveAircraftSimId = bomberSimId
                });
                game.Manager.SetComponentData(harbormaster, new AtlasCarrierDeckState
                {
                    Activity = AtlasCarrierDeckActivity.Launching, RunwayProgress = .5f
                });
                Draw(game, view, tracked);
                Assert.That(DeckAircraft(game, mariner), Is.Not.Null);
                Assert.That(DeckAircraft(game, harbormaster), Is.Not.Null);

                var appearances = game.Manager.World.GetExistingSystemManaged<UnitAppearanceSystem>();
                UnitPresentationSpawner.DestroyUnit(game.Manager, harbormaster);
                Draw(game, view, new[] { mariner });
                Assert.That(appearances.VisibleModel(harbormasterSimId), Is.Null);
                Assert.That(appearances.VisibleDeckAircraft(harbormasterSimId), Is.Null);

                var camera = game.Manager.CreateEntity(typeof(StrategicZoomSingleton));
                game.Manager.SetComponentData(camera, new StrategicZoomSingleton
                {
                    World25DAlpha = 0f, IconWorldScale = 1f,
                    CameraRight = new float3(1, 0, 0), CameraUp = new float3(0, 1, 0), CameraForward = new float3(0, 0, 1)
                });
                Draw(game, view, new[] { mariner });
                Assert.That(appearances.VisibleModel(marinerSimId), Is.Null);
                Assert.That(appearances.VisibleDeckAircraft(marinerSimId), Is.Null);
            }

            static void AssertLaunchSweep(CombatTestWorld game, AtlasBattlefieldAppearanceTests.View view,
                Entity[] tracked, Entity carrier, Entity aircraft, ushort expectedUnitId)
            {
                uint aircraftSimId = game.Manager.GetComponentData<SimId>(aircraft).Value;
                game.Manager.SetComponentData(carrier, new AtlasCarrierState
                {
                    Phase = AtlasCarrierPhase.Launching, ActiveAircraftSimId = aircraftSimId
                });
                // 先重置一次 Activity，确保跨机型切换时进度从 0 干净起步。
                game.Manager.SetComponentData(carrier, default(AtlasCarrierDeckState));
                Draw(game, view, tracked);

                foreach (float progress in new[] { 0f, .5f, 1f })
                {
                    game.Manager.SetComponentData(carrier, new AtlasCarrierDeckState
                    {
                        Activity = AtlasCarrierDeckActivity.Launching, RunwayProgress = progress
                    });
                    Draw(game, view, tracked);
                    if (progress > 0f) Draw(game, view, tracked);

                    var carrierModel = (AtlasVesselStudyAppearance)view.Model(carrier);
                    var deckAir = DeckAircraft(game, carrier) as AtlasAircraftStudyAppearance;
                    Assert.That(carrierModel, Is.Not.Null);
                    Assert.That(deckAir, Is.Not.Null);
                    Assert.That(deckAir.UnitId, Is.EqualTo(expectedUnitId));
                    float radius = deckAir.StudyRadius * carrierModel.ParkScale;
                    Assert.That(deckAir.transform.localScale, Is.EqualTo(Vector3.one * radius));
                    float clearance = Mathf.Approximately(progress, 0f) ? .022f : .040f;
                    var expectedPos = Vector3.Lerp(carrierModel.Stop.position, carrierModel.Launch.position, progress)
                        + Vector3.up * (radius + clearance);
                    Assert.That(Vector3.Distance(deckAir.transform.position, expectedPos), Is.LessThan(.001f));
                    var lane = (carrierModel.Launch.position - carrierModel.Approach.position).normalized;
                    Assert.That(Vector3.Dot(deckAir.transform.forward, lane), Is.GreaterThan(.999f));
                }
            }
        }

        [Test]
        public void FlightAndDeckReuseOneAircraftWithoutDuplicatePartsOrStalePreviewPose()
        {
            using var game = CreateOceanWorld(175, 144, 138);
            var manager = game.Manager;
            var carrier = FindUnit(game, 144);
            var aircraft = FindUnit(game, 138);
            game.Place(carrier, 36, 40);
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 0);
            view.Attach(carrier);
            view.Attach(aircraft);
            var motion = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            motion.Update();
            StrategicZoomController.PublishDetail(manager, carrier, 128, true, false, true);
            StrategicZoomController.PublishDetail(manager, aircraft, 128, true, false, true);
            view.Draw();
            var flying = view.Model(aircraft);
            int hull = view.Model(carrier).Details.Length;
            Assert.AreEqual(hull + flying.Details.Length, visible.CalculateEntityCount());

            EmbarkDirect(manager, carrier, aircraft, 1);
            manager.SetComponentData(carrier, new AtlasCarrierState
            {
                Phase = AtlasCarrierPhase.Launching,
                ActiveAircraftSimId = manager.GetComponentData<SimId>(aircraft).Value
            });
            motion.Update();
            Assert.AreEqual(hull, visible.CalculateEntityCount());
            Assert.IsNull(view.Model(aircraft));
            view.Draw();
            Assert.AreSame(flying, DeckAircraft(game, carrier));
            Assert.Zero(flying.MotionAmplitude);
            Assert.IsTrue(flying.SeatRegions.All(r => !r.forceRenderingOff && r.shadowCastingMode == ShadowCastingMode.Off));
            Assert.AreEqual(hull, visible.CalculateEntityCount());

            manager.SetComponentData(carrier, default(AtlasCarrierState));
            view.Draw();
            Assert.IsNull(DeckAircraft(game, carrier));
            Assert.IsFalse(flying.gameObject.activeSelf);
            manager.GetBuffer<EmbarkedPassenger>(carrier).Clear();
            manager.RemoveComponent<EmbarkedState>(aircraft);
            motion.Update();
            StrategicZoomController.PublishDetail(manager, aircraft, 128, true, false, true);
            view.Draw();
            Assert.AreSame(flying, view.Model(aircraft));
            Assert.AreEqual(1, flying.MotionAmplitude);
            Assert.IsTrue(flying.Motion.Battlefield && flying.Instanced);
            Assert.IsTrue(flying.SeatRegions.All(r => r.forceRenderingOff && !r.HasPropertyBlock()));
            Assert.AreEqual(hull + flying.Details.Length, visible.CalculateEntityCount());
        }

        [TestCase(143, 131)]
        [TestCase(144, 138)]
        public void PausedEnemyKeepsOnlyTheOpticallyVisibleCarrierAndLosesItsDeck(int type, int plane)
        {
            using var game = CreateOceanWorld(175, (ushort)type, (ushort)plane);
            var manager = game.Manager;
            var carrier = FindUnit(game, (ushort)type);
            var aircraft = FindUnit(game, (ushort)plane);
            game.Place(carrier, 36, 40);
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 0);
            view.Attach(carrier);
            view.Attach(aircraft);
            EmbarkDirect(manager, carrier, aircraft, 1);
            manager.SetComponentData(carrier, new AtlasCarrierState
            {
                Phase = AtlasCarrierPhase.Launching,
                ActiveAircraftSimId = manager.GetComponentData<SimId>(aircraft).Value
            });
            manager.SetComponentData(carrier, new AtlasCarrierDeckState
            {
                Activity = AtlasCarrierDeckActivity.Launching, RunwayProgress = .5f
            });
            manager.SetComponentData(carrier, new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Optical } });
            var motion = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            motion.Update();
            StrategicZoomController.PublishDetail(manager, carrier, 128, true, false, true);
            view.Draw();
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            var hull = view.Model(carrier);
            Assert.IsTrue(hull.Instanced);
            Assert.AreEqual(hull.Details.Length, visible.CalculateEntityCount());
            var deck = DeckAircraft(game, carrier);
            Assert.AreEqual(plane, deck.UnitId);
            Assert.IsFalse(deck.Instanced);
            Assert.IsNull(view.Model(aircraft));
            new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 1 }.ApplyObserverIntel(manager);
            Assert.IsNull(DeckAircraft(game, carrier));
            Assert.IsFalse(deck.gameObject.activeSelf);
            Assert.AreEqual(hull.Details.Length, visible.CalculateEntityCount());
            view.Draw();
            Assert.IsNull(DeckAircraft(game, carrier));
            Assert.IsNull(view.Model(aircraft));
            Assert.IsTrue(view.Model(carrier).Instanced);
            manager.SetComponentData(carrier, default(TeamIntel));
            motion.Update();
            Assert.Zero(visible.CalculateEntityCount());
            Assert.IsNull(view.Model(carrier));
        }

        [TestCase(104)]
        [TestCase(120)]
        public void SonarOnlyObserverImmediatelyLosesSubmarinePartsAndShadows(int type)
        {
            // 常规测试海域只有 3 米深。两款潜艇都按正式地图标高部署。
            var cells = new MapCell[24 * 16];
            for (int i = 0; i < cells.Length; ++i)
                cells[i] = new MapCell(i / 24 >= 6 ? ElevationTier.Seabed : ElevationTier.Plains);
            var ocean = new MapBlueprint(new int2(24, 16), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>());
            using var game = new CombatTestWorld(ocean, new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 2, 2, 175, (ushort)type),
                    CombatTestWorld.Funded(4, 20, 2, 175)
                }
            });
            var manager = game.Manager;
            var sub = FindUnit(game, (ushort)type);
            game.Place(sub, 36, 40);
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 0);
            view.Attach(sub);
            manager.SetComponentData(sub, new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Sonar } });
            manager.World.GetOrCreateSystemManaged<UnitMotionSystem>().Update();
            var system = manager.World.GetExistingSystemManaged<UnitAppearanceSystem>();
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            foreach (bool cast in new[] { true, false })
            {
                StrategicZoomController.PublishDetail(manager, sub, 128, true, false, cast);
                view.Draw();
                var hull = view.Model(sub);
                Assert.AreEqual(hull.Details.Length, visible.CalculateEntityCount());
                Assert.IsTrue(hull.SeatRegions.All(r => r.forceRenderingOff &&
                    r.shadowCastingMode == ShadowCastingMode.Off));
                using var parts = visible.ToEntityArray(Unity.Collections.Allocator.Temp);
                foreach (var part in parts)
                    Assert.AreEqual(cast ? 1 : 0, manager.GetComponentData<TankLightState>(part).Value.z);
                var shadow = manager.GetComponentData<UnitLayerLinks>(sub).ShadowEntity;
                if (cast) Assert.Zero(manager.GetComponentData<UnitVisualParams>(shadow).Value.x);
            }
            system.InstanceMidrangeTanks = false;
            view.Draw();
            Assert.Zero(visible.CalculateEntityCount());
            Assert.IsTrue(view.Model(sub).SeatRegions.All(r => !r.forceRenderingOff));
            system.InstanceMidrangeTanks = true;
            view.Draw();
            Assert.IsTrue(view.Model(sub).Instanced);
            new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 1 }.ApplyObserverIntel(manager);
            Assert.Zero(visible.CalculateEntityCount());
            Assert.IsNull(view.Model(sub));
            view.Draw();
            Assert.Zero(visible.CalculateEntityCount());
            Assert.IsNull(view.Model(sub));
            Assert.Zero(manager.GetComponentData<UnitVisualParams>(
                manager.GetComponentData<UnitLayerLinks>(sub).ShadowEntity).Value.x);
        }

        [Test]
        public void EnemyOpticalObserverSeesLiveArmsWithoutManifestLeakOrDarkReplay()
        {
            using var game = CreateOceanWorld(175, 144, 138);
            var harbormaster = FindUnit(game, 144);
            var bomber = FindUnit(game, 138);
            game.Place(harbormaster, 36, 40);
            var tracked = new[] { harbormaster, bomber };

            using var view = new AtlasBattlefieldAppearanceTests.View(game, 1);
            foreach (var unit in tracked) view.Attach(unit);
            EmbarkDirect(game.Manager, harbormaster, bomber, 1);

            uint bomberSimId = game.Manager.GetComponentData<SimId>(bomber).Value;
            game.Manager.SetComponentData(harbormaster, new AtlasCarrierState
            {
                Phase = AtlasCarrierPhase.Launching, ActiveAircraftSimId = bomberSimId
            });
            game.Manager.SetComponentData(harbormaster, new AtlasCarrierDeckState
            {
                Repairing = true, Activity = AtlasCarrierDeckActivity.Launching, RunwayProgress = .5f
            });

            // 敌方连续目视可以看到实时展开的维修臂，但严禁看到甲板待飞/滑跑机或读取舱单。
            for (int tick = 0; tick < 10; tick++)
            {
                Draw(game, view, tracked, sight: IntelMask.Optical);
                Assert.That(DeckAircraft(game, harbormaster), Is.Null);
                Assert.That(view.Model(bomber), Is.Null);
            }
            var model = (AtlasVesselStudyAppearance)view.Model(harbormaster);
            Assert.That(model, Is.Not.Null);
            Assert.That(GestureDrive(model, "ServiceL"), Is.EqualTo(1f).Within(.001f));
            Assert.That(GestureDrive(model, "ServiceR"), Is.EqualTo(1f).Within(.001f));
            Assert.That(GestureDrive(model, "ServiceLSlew"), Is.EqualTo(1f).Within(.001f));
            Assert.That(GestureDrive(model, "ServiceRSlew"), Is.EqualTo(1f).Within(.001f));
            Assert.That(GestureDrive(model, "ServiceLWrist"), Is.GreaterThan(.05f));
            Assert.That(GestureDrive(model, "ServiceRWrist"), Is.GreaterThan(.05f));
            Assert.That(AtlasIntelBoundary.TryInspectContainer(game.Manager, harbormaster, 1, out _, out _), Is.False);
            Assert.That(AtlasIntelBoundary.TryInspectCarrierState(game.Manager, harbormaster, 1, out _), Is.False);
            Assert.That(AtlasIntelBoundary.TryInspectContainer(game.Manager, harbormaster, 0, out int cap, out int used), Is.True);
            Assert.That(cap, Is.EqualTo(AtlasContainerRules.CapacityOf(144)));
            Assert.That(used, Is.EqualTo(AtlasContainerRules.SlotWeightOf(TechTier.T3)));

            // 失去目视后在暗处继续维修并更新交接刻；恢复目视且不再维修时，机械臂保持完全收拢，不得补演暗处维修。
            uint darkHandoverTick = NextTick(game) + 2;
            for (int tick = 0; tick < 4; tick++)
            {
                game.Manager.SetComponentData(harbormaster, new AtlasCarrierDeckState
                {
                    Repairing = true, Activity = AtlasCarrierDeckActivity.Launching,
                    RunwayProgress = .8f, LastHandoverTick = darkHandoverTick
                });
                Draw(game, view, tracked, sight: IntelMask.None);
                Assert.That(view.Model(harbormaster), Is.Null);
                Assert.That(DeckAircraft(game, harbormaster), Is.Null);
            }

            game.Manager.SetComponentData(harbormaster, new AtlasCarrierDeckState
            {
                Repairing = false, Activity = AtlasCarrierDeckActivity.None,
                RunwayProgress = 0f, LastHandoverTick = darkHandoverTick
            });
            Draw(game, view, tracked, sight: IntelMask.Optical);
            model = (AtlasVesselStudyAppearance)view.Model(harbormaster);
            Assert.That(model, Is.Not.Null);
            AssertServiceArmsStowed(model);
            Assert.That(DeckAircraft(game, harbormaster), Is.Null);

            Draw(game, view, tracked, sight: IntelMask.Optical);
            AssertServiceArmsStowed((AtlasVesselStudyAppearance)view.Model(harbormaster));
            Assert.That(DeckAircraft(game, harbormaster), Is.Null);
        }
    }
}

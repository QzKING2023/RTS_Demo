using System.Linq;
using NUnit.Framework;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasTransportBayAppearanceTests
    {
        private static Entity FindUnit(CombatTestWorld game, ushort unitId) =>
            game.Units.First(u => game.Manager.GetComponentData<UnitIdentity>(u).UnitId == unitId);

        private static uint NextTick(CombatTestWorld game) =>
            game.Manager.GetComponentData<MatchState>(game.Match).Tick + 1;

        private static void Draw(CombatTestWorld game, AtlasBattlefieldAppearanceTests.View view,
            Entity[] units, AtlasTransportBayState bay, uint advance = 1, IntelMask sight = IntelMask.Optical)
        {
            var manager = game.Manager;
            var state = manager.GetComponentData<MatchState>(game.Match);
            state.Tick += advance;
            manager.SetComponentData(game.Match, state);
            foreach (var unit in units)
            {
                if (manager.HasComponent<AtlasTransportBayState>(unit))
                    manager.SetComponentData(unit, bay);
                var pose = manager.GetComponentData<UnitPose>(unit);
                manager.SetComponentData(unit, new TeamIntel
                {
                    Team1 = new IntelEcho { Mask = sight, Position = pose.Position }
                });
            }
            view.Draw();
        }

        private static float ChannelAmount(AtlasAircraftStudyAppearance model, AtlasAircraftStudyAppearance.Curve channel)
        {
            var gestures = model.Gestures.Where(g => g.Channel == channel).ToArray();
            Assert.That(gestures, Is.Not.Empty);
            float total = 0f;
            foreach (var g in gestures)
            {
                if (g.Offset.sqrMagnitude > 1e-6f)
                    total += Vector3.Dot(g.Part.localPosition - g.Rest, g.Offset) / g.Offset.sqrMagnitude;
                else
                    total += Quaternion.Angle(Quaternion.identity, g.Part.localRotation) / g.Rotation.magnitude;
            }
            return total / gestures.Length;
        }

        private static void AssertClosed(AtlasAircraftStudyAppearance model)
        {
            Assert.That(model.Motion.BayShutter, Is.EqualTo(0f));
            Assert.That(model.Motion.BayTransfer, Is.EqualTo(0f));
            Assert.That(model.Motion.BayLower, Is.EqualTo(0f));
            Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Shutter), Is.EqualTo(0f).Within(.001f));
            Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Transfer), Is.EqualTo(0f).Within(.001f));
            Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Lower), Is.EqualTo(0f).Within(.001f));
        }

        [TestCase(129)]
        [TestCase(133)]
        [TestCase(139)]
        public void MidrangeTransferHidesPassengerUntilUnloadAndClosesOnLanding(int type)
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, (ushort)type, 111),
                CombatTestWorld.Funded(4, 20, 3, 175)
            }, 24, 10);
            var manager = game.Manager;
            var plane = FindUnit(game, (ushort)type);
            var tank = FindUnit(game, 111);
            game.Place(plane, 24, 14);
            if (!manager.HasComponent<AtlasTransportBayState>(plane))
                manager.AddComponent<AtlasTransportBayState>(plane);
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 0);
            view.Attach(plane);
            view.Attach(tank);
            var publisher = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            void Frame(AtlasTransportBayState bay)
            {
                var state = game.State;
                state.Tick++;
                manager.SetComponentData(game.Match, state);
                manager.SetComponentData(plane, bay);
                publisher.Update();
                StrategicZoomController.PublishDetail(manager, plane, 128, true, false, true);
                if (!manager.HasComponent<EmbarkedState>(tank))
                    StrategicZoomController.PublishDetail(manager, tank, 128, true, false, true);
                view.Draw();
            }
            Frame(default);
            var model = (AtlasAircraftStudyAppearance)view.Model(plane);
            int total = model.Details.Length + view.Model(tank).Details.Length;
            Assert.AreEqual(total, visible.CalculateEntityCount());
            manager.AddComponentData(tank, new EmbarkedState
            {
                HostEntity = plane, HostKind = EmbarkHostKind.AirTransport,
                HostSimId = manager.GetComponentData<SimId>(plane).Value
            });
            publisher.Update();
            Assert.AreEqual(model.Details.Length, visible.CalculateEntityCount());
            for (int i = 0; i < 12; i++)
                Frame(new AtlasTransportBayState { DoorsOpen = true, Transferring = true });
            Assert.IsNull(view.Model(tank));
            Assert.IsTrue(model.Instanced);
            Assert.AreEqual(model.Details.Length, visible.CalculateEntityCount());
            Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Lower), Is.EqualTo(1).Within(.001f));
            manager.RemoveComponent<EmbarkedState>(tank);
            Frame(new AtlasTransportBayState { LandingProgress = 1 });
            AssertClosed(model);
            Assert.AreEqual(1, model.Landing);
            Assert.IsTrue(view.Model(tank).Instanced);
            Assert.AreEqual(total, visible.CalculateEntityCount());
        }

        [Test]
        public void TransportBayFollowsShutterTransferLowerInterlockAcrossAllThreeTiers()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 129, 133, 139, 140),
                CombatTestWorld.Funded(4, 20, 3)
            }, 24, 10);
            var transports = new[] { FindUnit(game, 129), FindUnit(game, 133), FindUnit(game, 139) };
            var gunship = FindUnit(game, 140);
            for (int i = 0; i < transports.Length; i++)
            {
                game.Place(transports[i], 14 + i * 10, 14);
                if (!game.Manager.HasComponent<AtlasTransportBayState>(transports[i]))
                    game.Manager.AddComponent<AtlasTransportBayState>(transports[i]);
            }
            game.Place(gunship, 48, 14);

            using var view = new AtlasBattlefieldAppearanceTests.View(game);
            foreach (var transport in transports) view.Attach(transport);
            view.Attach(gunship);

            Draw(game, view, transports, default);
            var gunshipModel = (AtlasAircraftStudyAppearance)view.Model(gunship);
            var podL = gunshipModel.MovingParts.Single(p => p.name == "PodL");
            var podR = gunshipModel.MovingParts.Single(p => p.name == "PodR");
            var podLRestPos = podL.localPosition;
            var podLRestRot = podL.localRotation;
            var podRRestPos = podR.localPosition;
            var podRRestRot = podR.localRotation;

            // 悬停时矢量喷口完全下偏，巡航移动时回正。
            foreach (var transport in transports)
            {
                var model = (AtlasAircraftStudyAppearance)view.Model(transport);
                AssertClosed(model);
                Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Vector),
                    Is.EqualTo(1f).Within(.001f));
            }
            for (int step = 1; step <= 2; step++)
            {
                for (int i = 0; i < transports.Length; i++)
                    game.Place(transports[i], 14 + i * 10 + step, 14);
                Draw(game, view, transports, default);
            }
            foreach (var transport in transports)
            {
                var model = (AtlasAircraftStudyAppearance)view.Model(transport);
                Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Vector),
                    Is.EqualTo(0f).Within(.001f));
            }
            for (int step = 0; step < 2; step++) Draw(game, view, transports, default);
            foreach (var transport in transports)
            {
                var model = (AtlasAircraftStudyAppearance)view.Model(transport);
                Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Vector),
                    Is.EqualTo(1f).Within(.001f));
            }

            // 开启顺序：先开舱门到 1，再伸转运导轨到 1，最后下放吊具。
            var active = new AtlasTransportBayState { DoorsOpen = true, Transferring = true };
            bool[] sawShutterOnly = new bool[transports.Length];
            bool[] sawTransferOnly = new bool[transports.Length];
            bool[] sawLowering = new bool[transports.Length];
            for (int tick = 0; tick < 12; tick++)
            {
                Draw(game, view, transports, active);
                for (int i = 0; i < transports.Length; i++)
                {
                    var model = (AtlasAircraftStudyAppearance)view.Model(transports[i]);
                    float shutter = ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Shutter);
                    float transfer = ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Transfer);
                    float lower = ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Lower);
                    if (transfer > .001f) Assert.That(shutter, Is.EqualTo(1f).Within(.001f));
                    if (lower > .001f)
                    {
                        Assert.That(shutter, Is.EqualTo(1f).Within(.001f));
                        Assert.That(transfer, Is.EqualTo(1f).Within(.001f));
                    }
                    if (shutter > .001f && shutter < .999f && transfer <= .001f && lower <= .001f)
                        sawShutterOnly[i] = true;
                    if (shutter >= .999f && transfer > .001f && transfer < .999f && lower <= .001f)
                        sawTransferOnly[i] = true;
                    if (shutter >= .999f && transfer >= .999f && lower > .001f)
                        sawLowering[i] = true;
                }
            }
            for (int i = 0; i < transports.Length; i++)
            {
                var model = (AtlasAircraftStudyAppearance)view.Model(transports[i]);
                Assert.That(sawShutterOnly[i], Is.True);
                Assert.That(sawTransferOnly[i], Is.True);
                Assert.That(sawLowering[i], Is.True);
                Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Shutter), Is.EqualTo(1f).Within(.001f));
                Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Transfer), Is.EqualTo(1f).Within(.001f));
                Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Lower), Is.EqualTo(1f).Within(.001f));
            }

            // 关闭顺序：先收回吊具到 0，再收回导轨到 0，最后关舱门。
            bool[] sawLowerRetracting = new bool[transports.Length];
            bool[] sawTransferRetracting = new bool[transports.Length];
            bool[] sawShutterClosing = new bool[transports.Length];
            for (int tick = 0; tick < 12; tick++)
            {
                Draw(game, view, transports, default);
                for (int i = 0; i < transports.Length; i++)
                {
                    var model = (AtlasAircraftStudyAppearance)view.Model(transports[i]);
                    float shutter = ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Shutter);
                    float transfer = ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Transfer);
                    float lower = ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Lower);
                    if (lower > .001f)
                    {
                        Assert.That(transfer, Is.EqualTo(1f).Within(.001f));
                        Assert.That(shutter, Is.EqualTo(1f).Within(.001f));
                    }
                    if (transfer > .001f) Assert.That(shutter, Is.EqualTo(1f).Within(.001f));
                    if (lower > .001f && lower < .999f && transfer >= .999f && shutter >= .999f)
                        sawLowerRetracting[i] = true;
                    if (lower <= .001f && transfer > .001f && transfer < .999f && shutter >= .999f)
                        sawTransferRetracting[i] = true;
                    if (lower <= .001f && transfer <= .001f && shutter > .001f && shutter < .999f)
                        sawShutterClosing[i] = true;
                }
            }
            for (int i = 0; i < transports.Length; i++)
            {
                var model = (AtlasAircraftStudyAppearance)view.Model(transports[i]);
                Assert.That(sawLowerRetracting[i], Is.True);
                Assert.That(sawTransferRetracting[i], Is.True);
                Assert.That(sawShutterClosing[i], Is.True);
                AssertClosed(model);
            }

            // 重型炮艇（140）没有转运导轨，装饰性火箭舱不得受运输机舱门通道影响。
            Assert.That(podL.localPosition, Is.EqualTo(podLRestPos));
            Assert.That(podL.localRotation, Is.EqualTo(podLRestRot));
            Assert.That(podR.localPosition, Is.EqualTo(podRRestPos));
            Assert.That(podR.localRotation, Is.EqualTo(podRRestRot));
            gunshipModel.Pose(new UnitMotion
            {
                Battlefield = true, Time = 2f, BayShutter = 1f, BayTransfer = 1f, BayLower = 1f
            });
            Assert.That(podL.localPosition, Is.EqualTo(podLRestPos));
            Assert.That(podL.localRotation, Is.EqualTo(podLRestRot));
            Assert.That(podR.localPosition, Is.EqualTo(podRRestPos));
            Assert.That(podR.localRotation, Is.EqualTo(podRRestRot));
        }

        [Test]
        public void GroundedTransportAlignsFeetToDryLandClosesBayAndShrinksShadowOffset()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 129, 133, 139),
                CombatTestWorld.Funded(4, 20, 3)
            }, 24, 10);
            var transports = new[] { FindUnit(game, 129), FindUnit(game, 133), FindUnit(game, 139) };
            for (int i = 0; i < transports.Length; i++)
            {
                game.Place(transports[i], 14 + i * 10, 14);
                if (!game.Manager.HasComponent<AtlasTransportBayState>(transports[i]))
                    game.Manager.AddComponent<AtlasTransportBayState>(transports[i]);
            }

            using var view = new AtlasBattlefieldAppearanceTests.View(game);
            foreach (var transport in transports) view.Attach(transport);

            var openBay = new AtlasTransportBayState { DoorsOpen = true, Transferring = true };
            for (int tick = 0; tick < 12; tick++) Draw(game, view, transports, openBay);

            float[] groundY = new float[transports.Length];
            float[] airborneKeelY = new float[transports.Length];
            float[] airborneShadowOffset = new float[transports.Length];
            float[] expectedGroundedShadowOffset = new float[transports.Length];

            for (int i = 0; i < transports.Length; i++)
            {
                var unit = transports[i];
                var pose = game.Manager.GetComponentData<UnitPose>(unit);
                Assert.That(MapQuery.TryGetSurfaceHeight(ref game.Map, pose.Position, out groundY[i]), Is.True);
                var model = (AtlasAircraftStudyAppearance)view.Model(unit);
                Assert.That(model.Center.position.y, Is.EqualTo(pose.Elevation).Within(.002f));
                Assert.That(model.Landing, Is.EqualTo(0f));
                Assert.That(model.Motion.BayLower, Is.EqualTo(1f));
                airborneKeelY[i] = model.Keel.position.y;
                Assert.That(airborneKeelY[i], Is.GreaterThan(groundY[i] + .5f));

                var shadowEntity = game.Manager.GetComponentData<UnitLayerLinks>(unit).ShadowEntity;
                var shadowPos = game.Manager.GetComponentData<LocalTransform>(shadowEntity).Position;
                airborneShadowOffset[i] = math.distance(shadowPos.xz, pose.Position);
                var def = game.Catalog.GetByIndex(game.Manager.GetComponentData<UnitIdentity>(unit).CatalogIndex);
                float visualScale = def.ChassisRadius * game.Manager.GetComponentData<UnitVisualState>(unit).VisualScale;
                Assert.That(airborneShadowOffset[i], Is.EqualTo(14f * .06f * visualScale * math.sqrt(2f)).Within(.002f));
                expectedGroundedShadowOffset[i] = 3f * .06f * visualScale * math.sqrt(2f);
            }

            // 下降过半时，即使舱门字段仍为开启，也必须立刻收回并开始压低机身与投影偏移。
            var descending = new AtlasTransportBayState
            {
                DoorsOpen = true, Transferring = true, LandingProgress = .5f
            };
            Draw(game, view, transports, descending);
            for (int i = 0; i < transports.Length; i++)
            {
                var unit = transports[i];
                var pose = game.Manager.GetComponentData<UnitPose>(unit);
                var model = (AtlasAircraftStudyAppearance)view.Model(unit);
                AssertClosed(model);
                Assert.That(model.Keel.position.y, Is.GreaterThan(groundY[i] + .1f));
                Assert.That(model.Keel.position.y, Is.LessThan(airborneKeelY[i] - .1f));
                var shadowEntity = game.Manager.GetComponentData<UnitLayerLinks>(unit).ShadowEntity;
                float midOffset = math.distance(game.Manager.GetComponentData<LocalTransform>(shadowEntity).Position.xz,
                    pose.Position);
                Assert.That(midOffset, Is.LessThan(airborneShadowOffset[i] - .05f));
                Assert.That(midOffset, Is.GreaterThan(expectedGroundedShadowOffset[i] + .05f));
            }

            // 完全落地后，龙骨与四只起落架脚掌贴合干地标高，阴影贴近机身。
            var landed = new AtlasTransportBayState
            {
                DoorsOpen = true, Transferring = true, LandingProgress = 1f
            };
            Draw(game, view, transports, landed);
            Draw(game, view, transports, landed);
            for (int i = 0; i < transports.Length; i++)
            {
                var unit = transports[i];
                var pose = game.Manager.GetComponentData<UnitPose>(unit);
                var model = (AtlasAircraftStudyAppearance)view.Model(unit);
                AssertClosed(model);
                Assert.That(model.Landing, Is.EqualTo(1f).Within(.001f));
                Assert.That(model.Keel.position.y, Is.EqualTo(groundY[i]).Within(.002f));
                Assert.That(model.Feet.Length, Is.EqualTo(4));
                foreach (var foot in model.Feet)
                    Assert.That(foot.position.y, Is.EqualTo(groundY[i]).Within(.002f));
                var shadowEntity = game.Manager.GetComponentData<UnitLayerLinks>(unit).ShadowEntity;
                float groundedOffset = math.distance(game.Manager.GetComponentData<LocalTransform>(shadowEntity).Position.xz,
                    pose.Position);
                Assert.That(groundedOffset, Is.EqualTo(expectedGroundedShadowOffset[i]).Within(.002f));
            }

            // 升空恢复低空基准与飞行阴影偏移。
            Draw(game, view, transports, default);
            for (int i = 0; i < transports.Length; i++)
            {
                var unit = transports[i];
                var pose = game.Manager.GetComponentData<UnitPose>(unit);
                var model = (AtlasAircraftStudyAppearance)view.Model(unit);
                Assert.That(model.Landing, Is.EqualTo(0f));
                Assert.That(model.Center.position.y, Is.EqualTo(pose.Elevation).Within(.002f));
                var shadowEntity = game.Manager.GetComponentData<UnitLayerLinks>(unit).ShadowEntity;
                float restoredOffset = math.distance(game.Manager.GetComponentData<LocalTransform>(shadowEntity).Position.xz,
                    pose.Position);
                Assert.That(restoredOffset, Is.EqualTo(airborneShadowOffset[i]).Within(.002f));
            }
        }

        [Test]
        public void EnemyOpticalViewSeesLiveBayMotionWithoutLeakingManifestAndNeverReplaysFogTransfers()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 133),
                CombatTestWorld.Funded(4, 20, 3)
            }, 24, 10);
            var unit = FindUnit(game, 133);
            var units = new[] { unit };
            game.Place(unit, 24, 14);
            if (!game.Manager.HasComponent<AtlasTransportBayState>(unit))
                game.Manager.AddComponent<AtlasTransportBayState>(unit);

            using var view = new AtlasBattlefieldAppearanceTests.View(game, 1);
            view.Attach(unit);

            // 敌方连续目视可看到正在进行的舱门与导轨动作，但无法读取舱单或运输任务队列。
            var live = new AtlasTransportBayState { DoorsOpen = true, Transferring = true };
            for (int tick = 0; tick < 5; tick++) Draw(game, view, units, live);
            var model = (AtlasAircraftStudyAppearance)view.Model(unit);
            Assert.That(model, Is.Not.Null);
            Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Shutter), Is.EqualTo(1f).Within(.001f));
            Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Transfer), Is.GreaterThan(.2f));
            Assert.That(AtlasIntelBoundary.TryInspectContainer(game.Manager, unit, 1, out _, out _), Is.False);
            Assert.That(AtlasIntelBoundary.TryInspectTransportState(game.Manager, unit, 1, out _), Is.False);
            Assert.That(AtlasIntelBoundary.TryInspectContainer(game.Manager, unit, 0, out int cap, out _), Is.True);
            Assert.That(cap, Is.EqualTo(AtlasContainerRules.CapacityOf(133)));

            // 失去目视退化为雷达后模型隐藏且清除动作历史；迷雾中发生的吊装恢复目视后不得补演。
            Draw(game, view, units, default, sight: IntelMask.Radar);
            Assert.That(view.Model(unit), Is.Null);
            var hidden = new AtlasTransportBayState { LastTransferTick = NextTick(game) };
            Draw(game, view, units, hidden, sight: IntelMask.Radar);
            Assert.That(view.Model(unit), Is.Null);
            Draw(game, view, units, hidden, sight: IntelMask.Optical);
            model = (AtlasAircraftStudyAppearance)view.Model(unit);
            Assert.That(model, Is.Not.Null);
            AssertClosed(model);

            // 连续目视期间当刻完成的吊装会触发短暂出舱脉冲；一旦失去目视即刻丢弃余下脉冲。
            var livePulse = new AtlasTransportBayState { LastTransferTick = NextTick(game) };
            Draw(game, view, units, livePulse, sight: IntelMask.Optical);
            Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Shutter), Is.GreaterThan(.2f));
            for (int tick = 0; tick < 4; tick++) Draw(game, view, units, livePulse, sight: IntelMask.Optical);
            Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Shutter), Is.EqualTo(1f).Within(.001f));
            Assert.That(ChannelAmount(model, AtlasAircraftStudyAppearance.Curve.Transfer), Is.GreaterThan(.2f));

            Draw(game, view, units, default, sight: IntelMask.Radar);
            Assert.That(view.Model(unit), Is.Null);
            Draw(game, view, units, new AtlasTransportBayState { LastTransferTick = NextTick(game) },
                sight: IntelMask.Optical);
            model = (AtlasAircraftStudyAppearance)view.Model(unit);
            Assert.That(model, Is.Not.Null);
            AssertClosed(model);
            Draw(game, view, units, default, sight: IntelMask.Optical);
            AssertClosed(model);
        }
    }
}

using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AircraftBatchTests
    {
        [Test]
        public void AllSixteenAircraftFollowFlightAndBayJointsAndRebuildAfterLastRelease()
        {
            var planes = UnitAppearance.LoadDefaults().OfType<AtlasAircraftStudyAppearance>().ToArray();
            CollectionAssert.AreEquivalent(new ushort[]
                { 105, 121, 128, 129, 130, 131, 132, 133, 134, 135, 136, 137, 138, 139, 140, 141 },
                planes.Select(p => p.UnitId));
            using var world = new World("Aircraft batches");
            var manager = world.EntityManager;
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            var drain = typeof(RenderMeshArray).GetMethod("ProcessPendingHostReleases",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(drain);
            foreach (var prefab in planes)
            {
                var batch = ArmyBatch.RegisterAircraft(prefab);
                Assert.NotNull(batch, prefab.ModelName);
                var model = Object.Instantiate(prefab);
                var first = batch.Create(manager);
                var second = batch.Create(manager);
                try
                {
                    model.SetInstanced(true);
                    model.SetDetail(UnitDetail.Lod1);
                    model.transform.SetPositionAndRotation(new Vector3(4, 8, 6), Quaternion.Euler(0, 71, 0));
                    var color = new float4(.1f, .2f, .3f, 1);
                    var visual = new float4(.58f, 0, UnitAppearanceSystem.OutlineWidth(1, .58f, false), .6f);
                    RenderMeshArray Draw(TankInstances parts, bool offline)
                    {
                        model.Pose(new UnitMotion { Battlefield = true, Time = .71f, Hit = .6f, Fire = .7f,
                            ShotNumber = 2, Speed = offline ? 1 : .3f, Turn = .2f, AimDegrees = 43,
                            BayShutter = 1, BayTransfer = 1, BayLower = .7f, Offline = offline });
                        parts.Draw(model, color, visual, 1.2f, true);
                        Assert.IsTrue(model.SeatRegions.All(r => r.forceRenderingOff && !r.HasPropertyBlock()));
                        using var entities = visible.ToEntityArray(Allocator.Temp);
                        var expected = model.Details.Where(d => !offline || !model.Indicator ||
                            d.Filter.transform != model.Indicator.transform).ToList();
                        Assert.AreEqual(expected.Count, entities.Length, prefab.ModelName);
                        foreach (var entity in entities)
                        {
                            var array = manager.GetSharedComponent<RenderMeshArray>(entity);
                            var info = manager.GetComponentData<MaterialMeshInfo>(entity);
                            Assert.AreSame(prefab.SeatRegions[0].sharedMaterial, array.GetMaterial(info));
                            var matrix = manager.GetComponentData<LocalToWorld>(entity).Value;
                            int index = expected.FindIndex(d => d.Simplified == array.GetMesh(info) &&
                                matrix.Equals((float4x4)d.Filter.transform.localToWorldMatrix));
                            Assert.GreaterOrEqual(index, 0, prefab.ModelName);
                            expected.RemoveAt(index);
                            Assert.AreEqual(new float4(0, 1, 0, 0), manager.GetComponentData<ArmyFlags>(entity).Value);
                            Assert.AreEqual(color, manager.GetComponentData<UnitSeatColor>(entity).Value);
                            Assert.AreEqual(visual, manager.GetComponentData<UnitVisualParams>(entity).Value);
                            Assert.AreEqual(new float4(.6f, 1.2f, 1, 0), manager.GetComponentData<TankLightState>(entity).Value);
                        }
                        return manager.GetSharedComponent<RenderMeshArray>(entities[0]);
                    }
                    var host = Draw(first, false);
                    Draw(first, true);
                    Draw(first, false);
                    first.Release();
                    drain.Invoke(null, null);
                    Assert.NotNull(host.MeshReferences);
                    Draw(second, true);
                    second.Hide();
                    Assert.Zero(visible.CalculateEntityCount());
                    second.Release();
                    drain.Invoke(null, null);
                    Assert.Null(host.MeshReferences);
                    second = batch.Create(manager);
                    Draw(second, false);
                }
                finally
                {
                    first.Release();
                    second.Release();
                    Object.DestroyImmediate(model.gameObject);
                }
            }
        }

        [Test]
        public void HeavyTransportRejectsExtraMaterialAndResetsPowerLandingAndShadowsInPool()
        {
            var prefab = UnitAppearance.LoadDefaults().OfType<AtlasAircraftStudyAppearance>().Single(p => p.UnitId == 139);
            var pool = new ArmyModelPool();
            var plane = (AtlasAircraftStudyAppearance)pool.Rent(prefab);
            try
            {
                var lamp = plane.Indicator;
                var material = lamp.sharedMaterial;
                lamp.sharedMaterials = new[] { material, material };
                Assert.Null(ArmyBatch.RegisterAircraft(plane));
                lamp.sharedMaterials = new[] { material };
                plane.SetDetail(UnitDetail.Lod1);
                plane.SetCasting(true);
                plane.SetColors(Vector4.one, Vector4.one, 1.2f);
                plane.Pose(new UnitMotion { Battlefield = true, Offline = true, TransportLanding = 1, Hit = .7f });
                Assert.IsFalse(lamp.enabled);
                var block = new MaterialPropertyBlock();
                lamp.GetPropertyBlock(block);
                Assert.AreEqual(.7f, block.GetVector("_Damage").x);
                Assert.AreEqual(1.2f, block.GetFloat("_RtsLampBoost"));
                Assert.AreEqual(new Vector4(0, 1, 0, 0), block.GetVector("_RtsArmyFlags"));
                pool.Return(prefab, plane);
                Assert.AreSame(plane, pool.Rent(prefab));
                Assert.IsTrue(plane.Powered && lamp.enabled);
                Assert.Zero(plane.Landing);
                Assert.AreEqual(default(UnitMotion), plane.Motion);
                Assert.IsTrue(plane.SeatRegions.All(r => !r.forceRenderingOff && !r.HasPropertyBlock() &&
                    r.shadowCastingMode == ShadowCastingMode.Off));
            }
            finally
            {
                pool.Clear();
                if (plane) Object.DestroyImmediate(plane.gameObject);
            }
        }

        [Test]
        public void ScoutLampFollowsOwnerPowerWithoutRevealingItToOpticalObservers()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 134), CombatTestWorld.Funded(4, 20, 3, 175)
            }, 24, 10);
            var manager = game.Manager;
            var unit = game.Units[1];
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 0);
            view.Attach(unit);
            if (!manager.HasComponent<EnergyConsumer>(unit)) manager.AddComponent<EnergyConsumer>(unit);
            manager.SetComponentData(unit, new EnergyConsumer { Paused = true });
            manager.SetComponentData(unit, new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Optical } });
            var motion = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            motion.Update();
            StrategicZoomController.PublishDetail(manager, unit, 128, true, false, true);
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            view.Draw();
            var plane = (AtlasAircraftStudyAppearance)view.Model(unit);
            Assert.IsFalse(plane.Indicator.enabled);
            Assert.AreEqual(plane.Details.Length - 1, visible.CalculateEntityCount());
            new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 1 }.ApplyObserverIntel(manager);
            view.Draw();
            Assert.IsTrue(((AtlasAircraftStudyAppearance)view.Model(unit)).Indicator.enabled);
            Assert.AreEqual(plane.Details.Length, visible.CalculateEntityCount());
            manager.SetComponentData(unit, new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Radar } });
            motion.Update();
            Assert.Zero(visible.CalculateEntityCount());
            Assert.IsNull(view.Model(unit));
            view.Draw();
            Assert.Zero(visible.CalculateEntityCount());
            Assert.Zero(manager.GetComponentData<UnitVisualParams>(
                manager.GetComponentData<UnitLayerLinks>(unit).ShadowEntity).Value.x);
        }

        [Test]
        public void MidrangeAircraftSwitchesShadowSourceAndImmediatelyDisappearsOnPausedTeamChange()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 140), CombatTestWorld.Funded(4, 20, 3, 175)
            }, 24, 10);
            var manager = game.Manager;
            var unit = game.Units[1];
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 0);
            view.Attach(unit);
            manager.World.GetOrCreateSystemManaged<UnitMotionSystem>().Update();
            var system = manager.World.GetExistingSystemManaged<UnitAppearanceSystem>();
            system.Moonlit = true;
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            foreach (bool cast in new[] { true, false })
            {
                StrategicZoomController.PublishDetail(manager, unit, 128, true, false, cast);
                view.Draw();
                var model = view.Model(unit);
                Assert.IsTrue(model.SeatRegions.All(r => r.forceRenderingOff && r.shadowCastingMode == ShadowCastingMode.Off));
                var shadow = manager.GetComponentData<UnitLayerLinks>(unit).ShadowEntity;
                Assert.AreEqual(cast ? 0 : 1, manager.GetComponentData<UnitVisualParams>(shadow).Value.x);
                using var parts = visible.ToEntityArray(Allocator.Temp);
                Assert.AreEqual(model.Details.Length, parts.Length);
                foreach (var part in parts)
                    Assert.AreEqual(new float4(0, .65f, cast ? 1 : 0, 0), manager.GetComponentData<TankLightState>(part).Value);
            }
            system.InstanceMidrangeTanks = false;
            StrategicZoomController.PublishDetail(manager, unit, 128, true, false, true);
            view.Draw();
            Assert.Zero(visible.CalculateEntityCount());
            Assert.IsTrue(view.Model(unit).SeatRegions.All(r => !r.forceRenderingOff && r.shadowCastingMode == ShadowCastingMode.On));
            system.InstanceMidrangeTanks = true;
            view.Draw();
            Assert.IsTrue(view.Model(unit).Instanced);
            new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 1 }.ApplyObserverIntel(manager);
            Assert.Zero(visible.CalculateEntityCount());
            Assert.IsNull(view.Model(unit));
        }
    }
}

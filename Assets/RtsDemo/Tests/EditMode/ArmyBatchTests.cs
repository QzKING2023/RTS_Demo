using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.EditMode
{
    public sealed class ArmyBatchTests
    {
        static readonly ushort[] Types = { 102, 106, 111, 113, 115, 116, 118, 123, 124, 125, 126, 127, 168, 169 };

        [Test]
        public void OnlyFourteenArmyPrefabsShareLightingAndKeepTheirOwnMeshes()
        {
            var prefabs = UnitAppearance.LoadDefaults().ToArray();
            var batches = prefabs.Select(p => (Prefab: p, Batch: ArmyBatch.Register(p)))
                .Where(pair => pair.Batch != null).ToArray();
            CollectionAssert.AreEquivalent(Types, batches.Select(pair => pair.Prefab.UnitId));
            using var world = new World("Army parts");
            var manager = world.EntityManager;
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            var block = new MaterialPropertyBlock();
            foreach (var (prefab, batch) in batches)
            {
                var model = Object.Instantiate(prefab);
                var instances = batch.Create(manager);
                try
                {
                    bool tank = prefab.UnitId == 111;
                    var flags = new float4(tank ? 1 : 0, 1, 0, 0);
                    model.SetDetail(UnitDetail.Lod1);
                    model.SetInstanced(true);
                    var motion = new UnitMotion { Battlefield = true, Hit = .6f, Fire = .8f };
                    model.Pose(motion);
                    var visual = new float4(.58f, 0, UnitAppearanceSystem.OutlineWidth(1, .58f, true), .6f);
                    instances.Draw(model, new float4(1), visual, 1.2f, false);
                    Assert.That(model.SeatRegions.All(r => r.forceRenderingOff && !r.HasPropertyBlock()));
                    using (var entities = visible.ToEntityArray(Allocator.Temp))
                    {
                        Assert.AreEqual(model.Details.Length, entities.Length);
                        foreach (var part in entities)
                        {
                            var array = manager.GetSharedComponent<RenderMeshArray>(part);
                            var info = manager.GetComponentData<MaterialMeshInfo>(part);
                            Assert.AreSame(prefab.SeatRegions[0].sharedMaterial, array.GetMaterial(info));
                            Assert.IsTrue(model.Details.Any(d => d.Simplified == array.GetMesh(info)));
                            Assert.AreEqual(flags, manager.GetComponentData<ArmyFlags>(part).Value);
                            Assert.AreEqual(visual, manager.GetComponentData<UnitVisualParams>(part).Value);
                            var state = manager.GetComponentData<TankLightState>(part).Value;
                            Assert.AreEqual(new float3(.6f, 1.2f, 0), state.xyz);
                            if (!tank) Assert.AreEqual(0f, state.w);
                        }
                    }
                    instances.Hide();
                    Assert.Zero(visible.CalculateEntityCount());
                    model.SetInstanced(false);
                    model.Pose(motion);
                    foreach (var renderer in model.SeatRegions)
                    {
                        Assert.IsFalse(renderer.forceRenderingOff);
                        renderer.GetPropertyBlock(block);
                        Assert.AreEqual((Vector4)flags, block.GetVector("_RtsArmyFlags"));
                        Assert.AreEqual(motion.Hit, block.GetVector("_Damage").x);
                    }
                }
                finally
                {
                    instances.Release();
                    Object.DestroyImmediate(model.gameObject);
                }
            }
        }

        [Test]
        public void RegistrationRejectsMixedMaterialsClippingAndMissingOrRepeatedParts()
        {
            var model = Object.Instantiate(Resources.Load<GameObject>("UnitAppearances/106")).GetComponent<UnitAppearance>();
            var first = model.SeatRegions[0];
            var original = first.sharedMaterial;
            var variant = new Material(original);
            try
            {
                Assert.NotNull(ArmyBatch.Register(model));
                first.sharedMaterials = new[] { original, original };
                Assert.Null(ArmyBatch.Register(model));
                first.sharedMaterials = new[] { variant };
                Assert.Null(ArmyBatch.Register(model));
                foreach (var part in model.SeatRegions) part.sharedMaterial = variant;
                variant.SetVector("_PassageMin", Vector4.one);
                Assert.Null(ArmyBatch.Register(model));
                variant.SetVector("_PassageMin", Vector4.zero);
                variant.SetVector("_RtsConstruction", Vector4.one);
                Assert.Null(ArmyBatch.Register(model));
                variant.SetVector("_RtsConstruction", Vector4.zero);
                Assert.NotNull(ArmyBatch.Register(model));
                var second = model.Details[1].Filter;
                model.Details[1].Filter = model.Details[0].Filter;
                Assert.Null(ArmyBatch.Register(model));
                model.Details[1].Filter = second;
                model.Details[0].Simplified = null;
                Assert.Null(ArmyBatch.Register(model));
            }
            finally
            {
                Object.DestroyImmediate(model.gameObject);
                Object.DestroyImmediate(variant);
            }
        }

        [Test]
        public void MixedArmySwitchesShadowsAndDropsBothModelsOnPausedTeamChange()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175),
                CombatTestWorld.Funded(4, 24, 6, 175, 106, 118)
            }, 32, 16);
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 1);
            var manager = game.Manager;
            var system = manager.World.GetOrCreateSystemManaged<UnitAppearanceSystem>();
            var units = game.Units.Skip(2).ToArray();
            foreach (var unit in units) view.Attach(unit);
            var motion = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            motion.Update();
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            void Draw(bool cast)
            {
                foreach (var unit in units)
                    StrategicZoomController.PublishDetail(manager, unit, 128, true, false, cast);
                view.Draw();
            }
            Draw(true);
            int total = units.Sum(u => view.Model(u).Details.Length);
            foreach (bool cast in new[] { true, false })
            {
                Draw(cast);
                using var parts = visible.ToEntityArray(Allocator.Temp);
                Assert.AreEqual(total, parts.Length);
                foreach (var part in parts)
                    Assert.AreEqual(cast ? 1 : 0, manager.GetComponentData<TankLightState>(part).Value.z);
                foreach (var unit in units)
                {
                    var shadow = manager.GetComponentData<UnitLayerLinks>(unit).ShadowEntity;
                    Assert.AreEqual(cast ? 0 : 1, manager.GetComponentData<UnitVisualParams>(shadow).Value.x);
                    Assert.IsTrue(view.Model(unit).SeatRegions.All(r =>
                        r.forceRenderingOff && r.shadowCastingMode == ShadowCastingMode.Off));
                }
            }
            system.InstanceMidrangeTanks = false;
            Draw(true);
            Assert.Zero(visible.CalculateEntityCount());
            Assert.IsTrue(units.All(u => view.Model(u).SeatRegions.All(r =>
                !r.forceRenderingOff && r.shadowCastingMode == ShadowCastingMode.On)));
            system.InstanceMidrangeTanks = true;
            manager.AddComponent<FactoryEgress>(units[0]);
            manager.AddComponentData(units[1], new AtlasBuilding { SiteOrderId = 1 });
            Draw(true);
            Assert.Zero(visible.CalculateEntityCount());
            manager.RemoveComponent<FactoryEgress>(units[0]);
            manager.RemoveComponent<AtlasBuilding>(units[1]);
            Draw(true);
            Assert.AreEqual(total, visible.CalculateEntityCount());
            foreach (var unit in units)
                manager.SetComponentData(unit, new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Radar } });
            new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 0 }.ApplyObserverIntel(manager);
            Assert.Zero(visible.CalculateEntityCount());
            Assert.IsTrue(units.All(u => view.Model(u) == null));
            view.Draw();
            Assert.Zero(visible.CalculateEntityCount());
        }

        [Test]
        public void InterruptedPartUpdateHidesTheWholeVehicleAndReleasesOnce()
        {
            using var world = new World("Interrupted army update");
            var manager = world.EntityManager;
            var prefab = Resources.Load<GameObject>("UnitAppearances/106").GetComponent<UnitAppearance>();
            var model = Object.Instantiate(prefab);
            var batch = ArmyBatch.Register(prefab);
            var instances = batch.Create(manager);
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            using var all = manager.CreateEntityQuery(typeof(ArmyFlags));
            try
            {
                instances.Draw(model, new float4(1), new float4(1), 0, true);
                Assert.AreEqual(model.Details.Length, visible.CalculateEntityCount());
                model.Details = model.Details.Take(1).ToArray();
                Assert.Throws<System.IndexOutOfRangeException>(() =>
                    instances.Draw(model, new float4(1), new float4(1), 0, true));
                Assert.Zero(visible.CalculateEntityCount());
                instances.Release();
                Assert.Zero(all.CalculateEntityCount());
            }
            finally
            {
                instances.Release();
                Object.DestroyImmediate(model.gameObject);
            }
        }

        [Test]
        public void LastVehicleReleasesOnlyItsOwnHostAndCanRebuild()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175, 106, 106, 111, 106),
                CombatTestWorld.Funded(4, 24, 6, 175)
            }, 32, 16);
            using var view = new AtlasBattlefieldAppearanceTests.View(game);
            var manager = game.Manager;
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            var release = typeof(RenderMeshArray).GetMethod("ProcessPendingHostReleases",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(release);
            void Attach(int i)
            {
                var unit = game.Units[i];
                view.Attach(unit);
                StrategicZoomController.PublishDetail(manager, unit, 128, true, false, true);
                view.Draw();
            }
            RenderMeshArray Host(int i)
            {
                var material = view.Model(game.Units[i]).SeatRegions[0].sharedMaterial;
                using var entities = visible.ToEntityArray(Allocator.Temp);
                foreach (var part in entities)
                {
                    var host = manager.GetSharedComponent<RenderMeshArray>(part);
                    if (host.GetMaterial(manager.GetComponentData<MaterialMeshInfo>(part)) == material) return host;
                }
                throw new System.InvalidOperationException("未找到该型号的可见部件");
            }
            Attach(1);
            Attach(2);
            Attach(3);
            var engineer = Host(1);
            var tank = Host(3);
            UnitPresentationSpawner.DestroyUnit(manager, game.Units[1]);
            view.Draw();
            release.Invoke(null, null);
            Assert.NotNull(engineer.MeshReferences);
            Assert.NotNull(tank.MeshReferences);
            UnitPresentationSpawner.DestroyUnit(manager, game.Units[2]);
            view.Draw();
            release.Invoke(null, null);
            Assert.Null(engineer.MeshReferences);
            Assert.NotNull(tank.MeshReferences);
            Attach(4);
            Assert.AreEqual(view.Model(game.Units[4]).Details.Length, Host(4).MeshReferences.Length);
            Assert.AreEqual(4, Host(3).MeshReferences.Length);
        }

        [Test]
        public void PoolResetsModelsRejectsDynamicMeshesAndExpiresWithinBothLimits()
        {
            var pool = new ArmyModelPool();
            var prefabs = UnitAppearance.LoadDefaults().ToDictionary(p => p.UnitId);
            var prefab = prefabs[106];
            try
            {
                var model = pool.Rent(prefab);
                model.SetDetail(UnitDetail.Lod1);
                model.SetColors(Vector4.one, Vector4.one, 2);
                model.Pose(new UnitMotion { Battlefield = true, Working = true, Hit = 1 });
                model.SetCasting(true);
                model.SetInstanced(true);
                pool.Return(prefab, model);
                Assert.IsFalse(model.gameObject.activeSelf);
                var reused = pool.Rent(prefab);
                Assert.AreSame(model, reused);
                Assert.AreEqual(UnitDetail.Legacy, reused.Detail);
                Assert.AreEqual(default(UnitMotion), reused.Motion);
                Assert.IsTrue(reused.SeatRegions.All(r => !r.HasPropertyBlock() && !r.forceRenderingOff &&
                    r.shadowCastingMode == ShadowCastingMode.Off));
                reused.Details[0].Filter.sharedMesh = reused.Details[0].Simplified;
                pool.Return(prefab, reused);
                Assert.Zero(pool.Count);
                var giant = (AtlasColossusStudyAppearance)pool.Rent(prefabs[122]);
                giant.Pose(new UnitMotion { Battlefield = true, Travel = 1 });
                Assert.IsTrue(giant.HasDynamicMeshes);
                pool.Return(prefabs[122], giant);
                Assert.Zero(pool.Count);
                foreach (var id in Types)
                {
                    var copies = Enumerable.Range(0, ArmyModelPool.PerType + 1)
                        .Select(_ => pool.Rent(prefabs[id])).ToArray();
                    foreach (var copy in copies) pool.Return(prefabs[id], copy);
                    if (id == Types[0]) Assert.AreEqual(ArmyModelPool.PerType, pool.Count);
                    if (pool.Count == ArmyModelPool.Limit) break;
                }
                Assert.AreEqual(ArmyModelPool.Limit, pool.Count);
                pool.Expire(ArmyModelPool.IdleSeconds);
                Assert.Zero(pool.Count);
            }
            finally { pool.Clear(); }
        }
    }
}

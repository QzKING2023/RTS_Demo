using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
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
    public sealed class StructureBatchTests
    {
        static readonly ushort[] Types =
        {
            107, 108, 109, 145, 146, 147, 148, 149, 150, 151, 152, 153, 154, 155, 156, 157, 158, 159,
            160, 161, 162, 163, 164, 165, 166, 167, 170, 171, 172, 173, 174, 175
        };

        [Test]
        public void EveryStructureAndStorageVariantUsesItsOwnMeshesExceptDualMaterialFactory()
        {
            var defaults = UnitAppearance.LoadDefaults().OfType<AtlasStructureAppearance>().ToArray();
            CollectionAssert.AreEquivalent(Types, defaults.Select(p => p.UnitId));
            var variants = Resources.LoadAll<GameObject>("AtlasVariants")
                .Select(p => p.GetComponent<AtlasStructureAppearance>()).Where(p => p).ToArray();
            CollectionAssert.AreEquivalent(new[] { "172-2", "172-3", "173-2", "173-3" }, variants.Select(p => p.name));
            using var world = new World("Structure parts");
            var manager = world.EntityManager;
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            var block = new MaterialPropertyBlock();
            foreach (var prefab in defaults.Concat(variants))
            {
                var batch = ArmyBatch.RegisterStructure(prefab);
                if (prefab.UnitId == 108)
                {
                    Assert.Null(batch);
                    Assert.AreEqual(2, prefab.SeatRegions.Select(r => r.sharedMaterial).Distinct().Count());
                    continue;
                }
                Assert.NotNull(batch, prefab.name);
                var model = Object.Instantiate(prefab);
                var instances = batch.Create(manager);
                try
                {
                    model.SetDetail(UnitDetail.Lod1);
                    var visual = new float4(1, 0, 1.3f, .5f);
                    model.SetColors(Vector4.one, visual, 1.2f);
                    model.Pose(new UnitMotion { Battlefield = true, Hit = .4f });
                    model.SetInstanced(true);
                    instances.Draw(model, new float4(1), visual, 1.2f, false);
                    using var parts = visible.ToEntityArray(Allocator.Temp);
                    Assert.AreEqual(model.Details.Length, parts.Length, prefab.name);
                    var meshes = model.Details.Select(p => p.Simplified).ToList();
                    foreach (var part in parts)
                    {
                        var host = manager.GetSharedComponent<RenderMeshArray>(part);
                        var info = manager.GetComponentData<MaterialMeshInfo>(part);
                        Assert.IsTrue(meshes.Remove(host.GetMesh(info)), prefab.name);
                        Assert.AreSame(prefab.SeatRegions[0].sharedMaterial, host.GetMaterial(info));
                        Assert.AreEqual(new float4(0, 1, 0, 0), manager.GetComponentData<ArmyFlags>(part).Value);
                        Assert.AreEqual(new float4(.4f, 1.2f, 0, 0), manager.GetComponentData<TankLightState>(part).Value);
                        Assert.AreEqual(visual, manager.GetComponentData<UnitVisualParams>(part).Value);
                    }
                    instances.Hide();
                    model.SetInstanced(false);
                    foreach (var region in model.SeatRegions)
                    {
                        region.GetPropertyBlock(block);
                        Assert.AreEqual(new Vector4(0, 1, 0, 0), block.GetVector("_RtsArmyFlags"));
                        Assert.AreEqual(1.2f, block.GetFloat("_RtsLampBoost"));
                        Assert.AreEqual(.4f, block.GetVector("_Damage").x);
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
        public void PowerAndRendererChangesHideIndividualPartsWithoutReopeningOthers()
        {
            using var world = new World("Structure visibility");
            var manager = world.EntityManager;
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            var prefab = Resources.Load<GameObject>("UnitArtStudies/154").GetComponent<AtlasDefenseAppearance>();
            var tower = Object.Instantiate(prefab);
            var parts = ArmyBatch.RegisterStructure(prefab).Create(manager);
            try
            {
                tower.SetInstanced(true);
                tower.SetDetail(UnitDetail.Lod1);
                var foundation = tower.Foundation.GetComponent<Renderer>();
                foreach (bool powered in new[] { true, false, true })
                {
                    tower.Powered = powered;
                    tower.Pose(default);
                    parts.Draw(tower, new float4(1), new float4(1), 0, true);
                    Assert.AreEqual(tower.Details.Length - (powered ? 0 : 1) - (foundation.enabled ? 0 : 1),
                        visible.CalculateEntityCount());
                    foundation.enabled = false;
                }
                parts.Hide();
                Assert.Zero(visible.CalculateEntityCount());
            }
            finally
            {
                parts.Release();
                Object.DestroyImmediate(tower.gameObject);
            }
        }

        [Test]
        public void MidrangeSwitchesShadowsAndHidesOnPausedObserverChange()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175),
                CombatTestWorld.Funded(4, 24, 6, 175, 109)
            }, 32, 16);
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 1);
            var unit = game.Units[2];
            var manager = game.Manager;
            view.Attach(unit);
            manager.World.GetOrCreateSystemManaged<UnitMotionSystem>().Update();
            var system = manager.World.GetExistingSystemManaged<UnitAppearanceSystem>();
            system.Moonlit = true;
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            void Draw(bool cast)
            {
                StrategicZoomController.PublishDetail(manager, unit, 128, true, false, cast);
                view.Draw();
            }
            foreach (bool cast in new[] { true, false })
            {
                Draw(cast);
                var model = view.Model(unit);
                Assert.IsTrue(model.SeatRegions.All(r => r.forceRenderingOff && r.shadowCastingMode == ShadowCastingMode.Off));
                var shadow = manager.GetComponentData<UnitLayerLinks>(unit).ShadowEntity;
                Assert.AreEqual(cast ? 0 : 1, manager.GetComponentData<UnitVisualParams>(shadow).Value.x);
                using var parts = visible.ToEntityArray(Allocator.Temp);
                Assert.AreEqual(model.Details.Length, parts.Length);
                foreach (var part in parts)
                {
                    var light = manager.GetComponentData<TankLightState>(part).Value;
                    Assert.AreEqual(cast ? 1 : 0, light.z);
                    Assert.AreEqual(SpectatorDaylight.LampBoost(true, true, 0), light.y);
                }
            }
            system.InstanceMidrangeTanks = false;
            Draw(true);
            Assert.Zero(visible.CalculateEntityCount());
            Assert.IsTrue(view.Model(unit).SeatRegions.All(r => !r.forceRenderingOff && r.shadowCastingMode == ShadowCastingMode.On));
            system.InstanceMidrangeTanks = true;
            Draw(true);
            Assert.Positive(visible.CalculateEntityCount());
            manager.SetComponentData(unit, new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Radar } });
            new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 0 }.ApplyObserverIntel(manager);
            Assert.Zero(visible.CalculateEntityCount());
            Assert.Null(view.Model(unit));
        }

        [Test]
        public void DepartureCutsAdjacentCoreOnlyWhileVehicleIsVisible()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108, 102), CombatTestWorld.Funded(4, 13, 3)
            });
            var manager = game.Manager;
            var core = game.Units[0];
            var vehicle = game.Units[2];
            var p = game.Pose(0).Position;
            game.Place(vehicle, p.x, p.y);
            manager.AddComponentData(vehicle, new FactoryEgress { ProducerId = manager.GetComponentData<SimId>(game.Units[1]).Value });
            var optical = new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Optical, Position = p } };
            manager.SetComponentData(core, optical);
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 1);
            view.Attach(core);
            view.Attach(vehicle);
            var motion = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            using var visible = manager.CreateEntityQuery(typeof(ArmyFlags), typeof(MaterialMeshInfo));
            var block = new MaterialPropertyBlock();
            foreach (bool seen in new[] { false, true, false })
            {
                manager.SetComponentData(vehicle, seen ? optical : default);
                motion.Update();
                StrategicZoomController.PublishDetail(manager, core, 128, true, false, true);
                view.Draw();
                var model = (CoreBaseAppearance)view.Model(core);
                Assert.AreEqual(seen ? 0 : model.Details.Length, visible.CalculateEntityCount());
                foreach (var part in model.SeatRegions)
                {
                    Assert.AreEqual(!seen, part.forceRenderingOff);
                    part.GetPropertyBlock(block);
                    Assert.AreEqual(seen ? 1 : 0, block.GetVector("_PassageMin").w);
                }
            }
        }

        [Test]
        public void StorageTierRebuildsOnlyItsOwnHostAndCoreRefitLeavesTheBatch()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175, 172), CombatTestWorld.Funded(4, 24, 6, 175)
            }, 32, 16);
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 0);
            var manager = game.Manager;
            var core = game.Units[0];
            var storage = game.Units[1];
            view.Attach(core);
            view.Attach(storage);
            manager.World.GetOrCreateSystemManaged<UnitMotionSystem>().Update();
            StrategicZoomController.PublishDetail(manager, core, 128, true, false, true);
            StrategicZoomController.PublishDetail(manager, storage, 128, true, false, true);
            using var all = manager.CreateEntityQuery(typeof(ArmyFlags));
            var release = typeof(RenderMeshArray).GetMethod("ProcessPendingHostReleases",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.NotNull(release);
            RenderMeshArray Host(Entity unit)
            {
                var model = view.Model(unit);
                Assert.IsTrue(model.Instanced);
                using var entities = all.ToEntityArray(Allocator.Temp);
                foreach (var part in entities)
                {
                    var host = manager.GetSharedComponent<RenderMeshArray>(part);
                    var info = manager.GetComponentData<MaterialMeshInfo>(part);
                    if (host.GetMaterial(info) == model.SeatRegions[0].sharedMaterial) return host;
                }
                throw new System.InvalidOperationException("未找到建筑当前等级的网格宿主");
            }
            view.Draw();
            var coreHost = Host(core);
            var previous = Host(storage);
            foreach (var tier in new[] { TechTier.T2, TechTier.T3, TechTier.T1 })
            {
                var identity = manager.GetComponentData<UnitIdentity>(storage);
                identity.Tier = tier;
                manager.SetComponentData(storage, identity);
                view.Draw();
                release.Invoke(null, null);
                Assert.Null(previous.MeshReferences);
                Assert.NotNull(coreHost.MeshReferences);
                previous = Host(storage);
                Assert.AreEqual(view.Model(storage).Details.Length, previous.MeshReferences.Length);
            }
            var building = manager.GetComponentData<AtlasBuilding>(core);
            building.CoreForm = AtlasCoreForm.Fortress;
            manager.SetComponentData(core, building);
            view.Draw();
            release.Invoke(null, null);
            Assert.Null(coreHost.MeshReferences);
            Assert.NotNull(previous.MeshReferences);
            Assert.IsFalse(view.Model(core).Instanced);
            Assert.AreEqual(view.Model(storage).Details.Length, all.CalculateEntityCount());
        }

        [Test]
        public void PoolSeparatesAssembliesAndClearsFactoryPassageAndConstruction()
        {
            var pool = new ArmyModelPool();
            var prefab = Resources.Load<GameObject>("UnitAppearances/108").GetComponent<UniversalFactoryAppearance>();
            AtlasBuildingStudy Rent(int tier) => pool.RentStructure(prefab, tier,
                AtlasBuildingStudy.CoreForm.Base, AtlasBuildingStudy.Site.Ground);
            try
            {
                var study = Rent(3);
                var factory = (UniversalFactoryAppearance)study.Model;
                factory.SetConfiguration(FactoryModuleKind.Naval, TechTier.T3);
                factory.Retooling = true;
                factory.SetDetail(UnitDetail.Lod1);
                factory.SetConstruction(Vector4.one);
                factory.Pose(new UnitMotion { Time = .5f, Hit = 1 });
                var opening = new Bounds(Vector3.zero, Vector3.one);
                factory.SetPassage(opening);
                pool.Return(prefab, factory, study);
                var basic = Rent(1);
                Assert.AreNotSame(study, basic);
                pool.Return(prefab, basic.Model, basic);
                var again = Rent(3);
                Assert.AreSame(study, again);
                Assert.IsFalse(factory.Retooling || factory.Slipway.gameObject.activeSelf || factory.DockSpine.gameObject.activeSelf);
                Assert.AreEqual(factory.Hoist.Rest, factory.Hoist.Part.localPosition);
                Assert.IsTrue(factory.SeatRegions.All(r => !r.HasPropertyBlock() && !r.forceRenderingOff));
                factory.Pose(default);
                factory.SetPassage(opening);
                var block = new MaterialPropertyBlock();
                foreach (var part in factory.SeatRegions)
                {
                    part.GetPropertyBlock(block);
                    Assert.AreEqual(1, block.GetFloat("_RtsFactory"));
                    Assert.AreEqual(Vector4.zero, block.GetVector("_RtsConstruction"));
                    Assert.AreEqual(part.transform == factory.Foundation ? 0 : 1, block.GetVector("_PassageMin").w);
                }
                pool.Return(prefab, factory, again);
                var copies = Enumerable.Range(0, ArmyModelPool.PerType + 1).Select(i => Rent(i % 3 + 1)).ToArray();
                foreach (var copy in copies) pool.Return(prefab, copy.Model, copy);
                Assert.AreEqual(ArmyModelPool.PerType, pool.Count);
                pool.Expire(ArmyModelPool.IdleSeconds);
                Assert.Zero(pool.Count);
            }
            finally { pool.Clear(); }
        }
    }
}

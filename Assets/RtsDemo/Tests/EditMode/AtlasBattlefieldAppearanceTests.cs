using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasBattlefieldAppearanceTests
    {
        // 从与观战相同的加载、实体绑定和显示入口读取可见结果，无需相机或取景。
        internal sealed class View : System.IDisposable
        {
            private readonly CombatTestWorld game;
            private readonly UnitAppearanceSystem appearances;
            private readonly Material material = new(Shader.Find(SpectatorBootstrap.UnitShaderName));
            private readonly UnitMeshLibrary meshes;
            private readonly EconomyVisualMeshLibrary economy;

            public View(CombatTestWorld world, int team = -1)
            {
                game = world;
                game.Manager.AddComponentData(game.Match, new IntelObserverSingleton { TeamIndex = team });
                meshes = new UnitMeshLibrary(material);
                economy = new EconomyVisualMeshLibrary(material);
                appearances = game.Manager.World.GetOrCreateSystemManaged<UnitAppearanceSystem>();
                appearances.Bind(UnitAppearance.LoadDefaults());
            }

            public void Attach(Entity unit)
            {
                var manager = game.Manager;
                var id = manager.GetComponentData<UnitIdentity>(unit);
                UnitPresentationSpawner.Attach(manager, unit, game.Catalog.GetByIndex(id.CatalogIndex), meshes, appearances);
                economy.Attach(manager, unit, id, id.IsUniversalFactory);
            }

            internal void AttachWreck(Entity unit)
            {
                using var catalog = game.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
                SpectatorBootstrap.AttachWreck(game.Manager, unit, catalog.GetSingleton<UnitCatalogSingleton>().Catalog, meshes);
            }

            public void Draw()
            {
                var world = game.Manager.World;
                world.GetOrCreateSystem(typeof(UnitVisualSystem)).Update(world.Unmanaged);
                game.UpdateVisuals();
                appearances.Update();
            }

            public UnitAppearance Model(Entity unit) =>
                appearances.VisibleModel(game.Manager.GetComponentData<SimId>(unit).Value);

            public void Dispose()
            {
                appearances.Bind(System.Array.Empty<UnitAppearance>());
                economy.Dispose();
                meshes.Dispose();
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void FactorySampleRestoresLightingAndHoistAfterOpenGateSilhouette()
        {
            var instance = Object.Instantiate(Resources.Load<GameObject>("UnitAppearances/108"));
            try
            {
                var factory = instance.GetComponent<UniversalFactoryAppearance>();
                var block = new MaterialPropertyBlock();
                var hit = new UnitMotion { Hit = 1, Battlefield = true };
                factory.SetConfiguration(FactoryModuleKind.Land, TechTier.T1);
                Phase2FactorySample.Apply(factory, UnitDetail.Lod0, 240, Daylight.Night, 0, hit,
                    silhouette: true, openGate: true);
                Assert.That(factory.Hoist.Part.localPosition.y, Is.GreaterThan(factory.Hoist.Rest.y));
                foreach (var part in factory.SeatRegions)
                {
                    part.GetPropertyBlock(block);
                    Assert.That(block.GetFloat("_RtsFactorySilhouette"), Is.EqualTo(1f));
                    Assert.That(block.GetVector("_PassageMin").w,
                        Is.EqualTo(part.transform == factory.Foundation ? 0f : 1f));
                    Assert.That(block.GetVector("_VisualParams"), Is.EqualTo(new Vector4(1, 0, 0, 0)));
                    Assert.That(block.GetFloat("_RtsLampBoost"), Is.Zero);
                    Assert.That(part.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.Off));
                }

                factory.SetConfiguration(FactoryModuleKind.Naval, TechTier.T3);
                foreach (var sky in new[] { Daylight.Dawn, Daylight.Noon, Daylight.Afternoon, Daylight.Dusk, Daylight.Night })
                for (byte seat = 0; seat < 8; ++seat)
                {
                    Phase2FactorySample.Apply(factory, UnitDetail.Lod0, 240, sky, seat, hit);
                    Assert.That(factory.Slipway.gameObject.activeSelf && factory.DockSpine.gameObject.activeSelf);
                    Assert.That(factory.Gantry.gameObject.activeSelf, Is.False);
                    Assert.That(factory.Hoist.Part.localPosition, Is.EqualTo(factory.Hoist.Rest));
                    foreach (var part in factory.SeatRegions)
                    {
                        part.GetPropertyBlock(block);
                        Assert.That(block.GetFloat("_RtsFactory"), Is.EqualTo(1f));
                        Assert.That(block.GetFloat("_RtsFactorySilhouette"), Is.Zero);
                        Assert.That(block.GetVector("_PassageMin").w, Is.Zero);
                        Assert.That(block.GetVector("_SeatColor"), Is.EqualTo((Vector4)UnitSeatColor.FromSeat(seat).Value));
                        Assert.That(block.GetFloat("_RtsLampBoost"),
                            Is.EqualTo(SpectatorDaylight.LampBoost(sky == Daylight.Night, true, 1)));
                        Assert.That(part.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.On));
                    }
                }
            }
            finally { Object.DestroyImmediate(instance); }
        }

        [Test]
        public void MidrangeTankUsesFourInstancedPartsAndDropsThemOnLostSight()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175),
                CombatTestWorld.Funded(4, 24, 6, 175, 111)
            }, width: 32, height: 16);
            using var view = new View(game, 1);
            var tank = game.Units[2];
            var manager = game.Manager;
            view.Attach(tank);
            var motion = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            motion.Update();
            using var parts = manager.CreateEntityQuery(typeof(TankLightState), typeof(MaterialMeshInfo));
            void Draw(float size)
            {
                StrategicZoomController.PublishDetail(manager, tank, size, true, false, true);
                view.Draw();
            }
            Draw(128);
            Assert.That(parts.CalculateEntityCount(), Is.EqualTo(4));
            var model = view.Model(tank);
            Assert.That(model.SeatRegions.All(r => r.forceRenderingOff && !r.HasPropertyBlock()), Is.True);
            using (var entities = parts.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                foreach (var entity in entities)
                {
                    var mesh = manager.GetComponentData<MaterialMeshInfo>(entity);
                    var array = manager.GetSharedComponent<RenderMeshArray>(entity);
                    Assert.That(model.Details.Any(p => p.Simplified == array.GetMesh(mesh)));
                    Assert.That(array.GetMaterial(mesh).renderQueue, Is.LessThan(2501));
                    Assert.That(manager.GetComponentData<UnitSeatColor>(entity).Value, Is.EqualTo(UnitSeatColor.FromSeat(4).Value));
                    Assert.That(manager.GetComponentData<TankLightState>(entity).Value.z, Is.EqualTo(1));
                    var filter = manager.GetSharedComponent<Unity.Entities.Graphics.RenderFilterSettings>(entity);
                    Assert.That(filter.ShadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.On));
                    Assert.That(filter.ReceiveShadows, Is.True);
                }
            }
            var variant = new Material(model.SeatRegions[0].sharedMaterial);
            try
            {
                variant.EnableKeyword("DOTS_INSTANCING_ON");
                foreach (var name in new[] { "SpectatorBody", "ShadowCaster", "SpectatorOutline" })
                {
                    int pass = variant.FindPass(name);
                    Assert.That(pass, Is.GreaterThanOrEqualTo(0));
                    ShaderUtil.CompilePass(variant, pass, true);
                    Assert.That(ShaderUtil.ShaderHasError(variant.shader), Is.False, name);
                    Assert.That(ShaderUtil.IsPassCompiled(variant, pass), Is.True, name);
                }
            }
            finally { Object.DestroyImmediate(variant); }
            Draw(240);
            Assert.That(parts.CalculateEntityCount(), Is.Zero);
            Assert.That(model.SeatRegions.All(r => !r.forceRenderingOff));
            Draw(128);
            Assert.That(parts.CalculateEntityCount(), Is.EqualTo(4));
            manager.SetComponentData(tank, new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Radar } });
            new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 0 }.ApplyObserverIntel(manager);
            Assert.That(parts.CalculateEntityCount(), Is.Zero);
            view.Draw();
            Assert.That(view.Model(tank), Is.Null);
        }

        [Test]
        public void MidrangeTankRebuildsAfterLastHostReleaseAndHidesOnLostSight()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175),
                CombatTestWorld.Funded(4, 24, 6, 175, 111, 111)
            }, width: 32, height: 16);
            using var view = new View(game, 1);
            var manager = game.Manager;
            var motion = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            using var allParts = manager.CreateEntityQuery(typeof(TankLightState));
            using var visible = manager.CreateEntityQuery(typeof(TankLightState), typeof(MaterialMeshInfo));

            RenderMeshArray AttachAtMidrange(Entity unit)
            {
                view.Attach(unit);
                motion.Update();
                StrategicZoomController.PublishDetail(manager, unit, 128, true, false, true);
                view.Draw();
                Assert.That(allParts.CalculateEntityCount(), Is.EqualTo(4));
                Assert.That(visible.CalculateEntityCount(), Is.EqualTo(4));
                Assert.That(view.Model(unit).SeatRegions.All(r => r.forceRenderingOff), Is.True);
                using var entities = visible.ToEntityArray(Unity.Collections.Allocator.Temp);
                return manager.GetSharedComponent<RenderMeshArray>(entities[0]);
            }

            var first = game.Units[2];
            var old = AttachAtMidrange(first);
            Assert.That(old.MaterialReferences, Is.Not.Null);
            Assert.That(old.MeshReferences, Has.Length.EqualTo(4));
            UnitPresentationSpawner.DestroyUnit(manager, first);
            view.Draw();
            Assert.That(allParts.CalculateEntityCount(), Is.Zero);

            // 测试世界没有运行 Entities Graphics，手动执行它在主线程处理宿主释放的步骤。
            var release = typeof(RenderMeshArray).GetMethod("ProcessPendingHostReleases",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.That(release, Is.Not.Null);
            release.Invoke(null, null);
            Assert.That(old.MaterialReferences, Is.Null);
            Assert.That(old.MeshReferences, Is.Null);

            var next = game.Units[3];
            var rebuilt = AttachAtMidrange(next);
            Assert.That(rebuilt.MaterialReferences, Is.Not.Empty);
            Assert.That(rebuilt.MeshReferences, Has.Length.EqualTo(4));
            manager.SetComponentData(next, new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Radar } });
            new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 0 }.ApplyObserverIntel(manager);
            Assert.That(visible.CalculateEntityCount(), Is.Zero);
            view.Draw();
            Assert.That(visible.CalculateEntityCount(), Is.Zero);
            Assert.That(view.Model(next), Is.Null);
        }

        [Test]
        public void TankModelRequiresCurrentSightOnlyWithAnEnabledPublisher()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175),
                CombatTestWorld.Funded(4, 24, 6, 175, 111)
            }, width: 32, height: 16);
            using var view = new View(game, 1);
            var tank = game.Units[2];
            var manager = game.Manager;
            view.Attach(tank);
            view.Draw();
            var state = game.State;
            state.Tick++;
            manager.SetComponentData(game.Match, state);
            view.Draw();
            Assert.That(view.Model(tank), Is.Not.Null, "无固定步系统时仍使用现有图层权限");

            var appearance = manager.World.GetExistingSystemManaged<UnitAppearanceSystem>();
            var motion = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            motion.Update();
            view.Draw();
            Assert.That(view.Model(tank), Is.Not.Null);
            state.Tick++;
            manager.SetComponentData(game.Match, state);
            view.Draw();
            Assert.That(view.Model(tank), Is.Null, "已有发布者但快照过期时应隐藏");
            appearance.UseObserverSnapshot = false;
            view.Draw();
            Assert.That(view.Model(tank), Is.Not.Null);

            appearance.UseObserverSnapshot = true;
            var playback = new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 0 };
            foreach (var mask in new[] { IntelMask.Radar, IntelMask.None, IntelMask.Optical })
            {
                manager.SetComponentData(tank, new TeamIntel { Team0 = new IntelEcho { Mask = mask } });
                playback.ApplyObserverIntel(manager);
                view.Draw();
                Assert.That(view.Model(tank) != null, Is.EqualTo(mask == IntelMask.Optical));
            }
        }

        [Test]
        public void DefaultModelsCoverEveryAtlasUnitAndBuildingOnce()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            using var fromAsset = UnitCatalogBlob.Create(catalog, Unity.Collections.Allocator.Persistent);
            using var generated = UnitCatalogAndVisualTests.BakeCatalog();
            var definitions = catalog.Definitions.Where(d => d.Faction == Faction.Atlas).ToArray();
            var models = UnitAppearance.LoadDefaults().Where(m => m.UnitId is >= 100 and < 200).ToArray();
            Assert.That(definitions.Count(d => d.Chassis.IsStructure), Is.EqualTo(32));
            Assert.That(definitions.Count(d => !d.Chassis.IsStructure), Is.EqualTo(39));
            CollectionAssert.AreEquivalent(definitions.Select(d => d.UnitId), models.Select(m => m.UnitId));
            foreach (var definition in definitions)
            {
                Assert.That(fromAsset.Value.TryGetById(definition.UnitId, out var loaded), Is.True, definition.name);
                Assert.That(generated.Value.TryGetById(definition.UnitId, out var expected), Is.True, definition.name);
                Assert.That(loaded, Is.EqualTo(expected), definition.name);
                if (loaded.Identity.IsCommandCore)
                {
                    Assert.That(fromAsset.Value.GetAdditionalWeapon(loaded, 1).Mode, Is.EqualTo(WeaponMode.None));
                    foreach (var tier in new[] { TechTier.T1, TechTier.T2, TechTier.T3 })
                    {
                        var identity = loaded.Identity;
                        identity.Tier = tier;
                        var fortress = new AtlasBuilding { CoreForm = AtlasCoreForm.Fortress };
                        fortress.Apply(ref loaded, identity);
                        fortress.Apply(ref expected, identity);
                        CheckMounts(loaded, expected);
                        Assert.That(fromAsset.Value.GetAdditionalWeapon(loaded, 1).Damage,
                            Is.EqualTo(tier == TechTier.T1 ? 36 : tier == TechTier.T2 ? 170 : 540));
                    }
                }
                else CheckMounts(loaded, expected);
                var model = models.Single(m => m.UnitId == definition.UnitId);
                Assert.That(model is AtlasStructureAppearance, Is.EqualTo(definition.Chassis.IsStructure), definition.name);
                Assert.That(model.SeatRegions, Is.Not.Empty, definition.name);
                Assert.That(model.SeatRegions.All(r => r && r.sharedMaterial), Is.True, definition.name);
                Assert.That(model.SeatRegions.All(r => r.sharedMaterial.HasProperty("_RtsConstruction") &&
                    r.sharedMaterial.FindPass("SpectatorBody") >= 0 && r.sharedMaterial.FindPass("SpectatorOutline") >= 0 &&
                    r.sharedMaterial.FindPass("ShadowCaster") >= 0), Is.True, definition.name);
                Assert.That(model.Details.Any(p => !p.OmitSilhouette), Is.True, definition.name);
                Assert.That(model.Details.All(p => p.Filter && p.Filter.sharedMesh && p.Simplified &&
                    (p.OmitSilhouette || p.Silhouette)), Is.True, definition.name);
            }
            Assert.That(models.Any(m => m.UnitId is 101 or 103 or 110 or 112), Is.False);
            Assert.That(models.OfType<AtlasColossusStudyAppearance>().Single().FinishVersion, Is.EqualTo("v03-p02"));

            void CheckMounts(UnitDefinitionBlob loaded, UnitDefinitionBlob expected)
            {
                for (int i = 1; i <= default(WeaponState).Additional.Capacity; i++)
                    Assert.That(fromAsset.Value.GetAdditionalWeapon(loaded, i),
                        Is.EqualTo(generated.Value.GetAdditionalWeapon(expected, i)), $"{loaded.DisplayName} 副炮位 {i}");
            }
        }

        [Test]
        public void CanalCompletionRestoresEveryPartOnTheSameModel()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 175, 106), CombatTestWorld.Funded(4, 14, 3)
            }, configure: unit => { if (unit.UnitId == 106) unit.Economy.BuildPower = 90; });
            var manager = game.Manager;
            manager.AddBuffer<ConstructionOutput>(game.Match);
            game.Place(game.Units[1], 18, 14);
            game.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.Construction, UnitId = 109, Position = new float2(22, 14)
            });
            manager.SetComponentData(game.Units[1], new WorkAssignment { OrderId = 1 });
            game.StepEconomy();
            var site = game.Find(game.Orders[0].SiteId);
            using var view = new View(game, 0);
            manager.World.GetExistingSystemManaged<UnitAppearanceSystem>().Construction = new CanalConstruction(null, null);
            var publisher = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            view.Attach(site);
            publisher.Update();
            StrategicZoomController.PublishDetail(manager, site, 128, true, false, true);
            view.Draw();
            var model = view.Model(site);
            Assert.IsFalse(model.Instanced);
            var block = new MaterialPropertyBlock();
            model.SeatRegions[0].GetPropertyBlock(block);
            Assert.That(block.GetVector("_RtsConstruction").z, Is.EqualTo(1));
            game.StepEconomy();
            publisher.Update();
            view.Draw();
            Assert.That(game.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(manager.GetBuffer<ConstructionOutput>(game.Match).Length, Is.Zero);
            Assert.That(view.Model(site), Is.SameAs(model));
            Assert.IsTrue(model.Instanced);
            foreach (var part in model.SeatRegions)
            {
                part.GetPropertyBlock(block);
                Assert.That(block.GetVector("_RtsConstruction"), Is.EqualTo(Vector4.zero));
            }
        }

        [TestCase(WorkStatus.Complete)]
        [TestCase(WorkStatus.Canceled)]
        public void CanalEngineerStopsWithRetainedConstructionAssignment(WorkStatus finalStatus)
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 175, 106), CombatTestWorld.Funded(4, 14, 3)
            }, configure: unit => { if (unit.UnitId == 106) unit.Economy.BuildPower = 90; });
            var manager = game.Manager;
            var engineer = game.Units[1];
            manager.AddBuffer<ConstructionOutput>(game.Match);
            game.Place(engineer, 18, 14);
            game.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.Construction, UnitId = 109, Position = new float2(22, 14)
            });
            manager.SetComponentData(engineer, new WorkAssignment { OrderId = 1 });
            using var view = new View(game, 0);
            manager.World.GetExistingSystemManaged<UnitAppearanceSystem>().Construction = new CanalConstruction(null, null);
            var publisher = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            view.Attach(engineer);
            game.StepEconomy();
            publisher.Update();
            view.Draw();
            Assert.That(view.Model(engineer).Motion.Working, Is.True);

            if (finalStatus == WorkStatus.Canceled) game.Orders.ElementAt(0).Status = WorkStatus.Canceled;
            game.StepEconomy();
            publisher.Update();
            view.Draw();
            Assert.That(game.Orders[0].Status, Is.EqualTo(finalStatus));
            Assert.That(manager.GetComponentData<WorkAssignment>(engineer).OrderId, Is.EqualTo(game.Orders[0].Id));
            Assert.That(view.Model(engineer).Motion.Working, Is.False);
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void CanalSiteUsesPaidPowerAndClearsPrivateChannelsOnSwitch(int observer)
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 106), CombatTestWorld.Funded(4, 13, 3)
            });
            var manager = game.Manager;
            var engineer = game.Units[1];
            game.Place(engineer, 18, 14);
            manager.AddBuffer<ConstructionOutput>(game.Match);
            game.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.Construction, UnitId = 108, Position = new float2(24, 14),
                InitialModule = FactoryModuleKind.Naval
            });
            manager.SetComponentData(engineer, new WorkAssignment { OrderId = 1 });
            game.StepEconomy();
            var site = game.Find(game.Orders[0].SiteId);
            uint source = manager.GetComponentData<SimId>(engineer).Value;
            using var view = new View(game, observer);
            var construction = new CanalConstruction(null, null);
            manager.World.GetExistingSystemManaged<UnitAppearanceSystem>().Construction = construction;
            var publisher = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            view.Attach(engineer);
            view.Attach(site);
            var block = new MaterialPropertyBlock();

            Vector4 Draw(int team, IntelMask mask = IntelMask.Optical)
            {
                manager.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = team });
                var intel = new TeamIntel { Team1 = new IntelEcho { Mask = mask } };
                manager.SetComponentData(site, intel);
                manager.SetComponentData(engineer, intel);
                publisher.Update();
                view.Draw();
                var model = (UniversalFactoryAppearance)view.Model(site);
                if (model == null) return default;
                Assert.That(model.Gantry.gameObject.activeSelf || model.Slipway.gameObject.activeSelf ||
                    model.AirDeck.gameObject.activeSelf, Is.False);
                model.SeatRegions[0].GetPropertyBlock(block);
                var plane = block.GetVector("_RtsConstruction");
                foreach (var part in model.SeatRegions)
                {
                    part.GetPropertyBlock(block);
                    Assert.That(block.GetVector("_RtsConstruction"), Is.EqualTo(plane));
                }
                return plane;
            }

            var first = Draw(observer);
            Assert.That(first.z, Is.EqualTo(1));
            Assert.That(construction.TryBeam(source, out _, out var end), Is.True);
            Assert.That(end.y, Is.EqualTo(first.x));
            var body = view.Model(site);
            float bottom = body.transform.TransformPoint(body.VisualBounds.min).y;
            Assert.That((first.x - bottom) * first.y, Is.EqualTo(game.Orders[0].Progress).Within(.00001f));

            // 切回本队也不能重放过期的光束，或把别队结算的出力借给当前订单。
            var settled = manager.GetBuffer<ConstructionOutput>(game.Match)[0];
            var invalid = settled;
            invalid.Tick--;
            manager.GetBuffer<ConstructionOutput>(game.Match).ElementAt(0) = invalid;
            Assert.That(Draw(observer), Is.EqualTo(first));
            Assert.That(construction.TryBeam(source, out _, out _), Is.False);
            invalid = settled;
            invalid.TeamIndex = 1;
            manager.GetBuffer<ConstructionOutput>(game.Match).ElementAt(0) = invalid;
            Draw(0);
            Assert.That(construction.TryBeam(source, out _, out _), Is.False);
            manager.GetBuffer<ConstructionOutput>(game.Match).ElementAt(0) = settled;
            Draw(observer);
            Assert.That(construction.TryBeam(source, out _, out _), Is.True);

            var shell = Draw(1);
            Assert.That(shell.z, Is.EqualTo(2));
            Assert.That(construction.TryBeam(source, out _, out _), Is.False);
            Assert.That(view.Model(engineer).Motion.Working, Is.False);
            game.StepEconomy();
            Assert.That(Draw(1), Is.EqualTo(shell));
            var advanced = Draw(observer);
            Assert.That(advanced.x, Is.GreaterThan(first.x));

            game.Economy.ElementAt(0).EnergyStored = 0;
            game.StepEconomy();
            Assert.That(Draw(observer), Is.EqualTo(advanced));
            Assert.That(manager.GetBuffer<ConstructionOutput>(game.Match).Length, Is.Zero);
            Assert.That(construction.TryBeam(source, out _, out _), Is.False);
            Assert.That(view.Model(engineer).Motion.Working, Is.False);
            Assert.That(Draw(1), Is.EqualTo(shell));
            Draw(1, IntelMask.Radar);
            Assert.That(view.Model(site), Is.Null);
            Assert.That(construction.TryBeam(source, out _, out _), Is.False);
        }

        [TestCase(111)]
        [TestCase(114)]
        [TestCase(105)]
        [TestCase(106)]
        public void CanalProductionUsesOnlyTheOccupiedLineAndClearsOnSwitch(int product)
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108), CombatTestWorld.Funded(4, 13, 3)
            });
            var manager = game.Manager;
            var core = product == 106;
            var unit = game.Units[core ? 0 : 1];
            uint producer = manager.GetComponentData<SimId>(unit).Value;
            manager.AddBuffer<ConstructionOutput>(game.Match);
            // 新指派的待产单不能挤掉已投入资源的暂停订单。
            game.Orders.Add(new WorkOrder { Id = 1, ProducerId = producer, Kind = WorkKind.Production, UnitId = 106 });
            game.Orders.Add(new WorkOrder
            {
                Id = 2, ProducerId = producer, Kind = WorkKind.Production, UnitId = (ushort)product,
                Status = WorkStatus.Paused, CompletedWork = 1, InvestedMass = 5, Progress = .375f
            });
            manager.SetComponentData(unit, new WorkAssignment { OrderId = 1 });
            if (!core)
            {
                var line = manager.GetComponentData<UniversalFactoryState>(unit);
                line.ActiveModule = product == 114 ? FactoryModuleKind.Naval :
                    product == 105 ? FactoryModuleKind.Air : FactoryModuleKind.Land;
                line.ActiveOrderId = 2;
                line.RetoolProgress = .375f;
                manager.SetComponentData(unit, line);
            }
            using var view = new View(game, 0);
            view.Attach(unit);
            var construction = new CanalConstruction(null, null);
            manager.World.GetExistingSystemManaged<UnitAppearanceSystem>().Construction = construction;
            var preview = construction.Production;
            var publisher = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            var initial = game.State;
            publisher.Update();
            StrategicZoomController.PublishDetail(manager, unit, 128, true, false, true);
            view.Draw();
            Assert.AreEqual(core, view.Model(unit).Instanced);
            Assert.That(preview.Count, Is.EqualTo(1));
            var held = preview.Preview(0);
            Assert.That(held.Order.Id, Is.EqualTo(2));
            Assert.That(held.Order.Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(held.Product.UnitId, Is.EqualTo(product));
            Assert.That(held.Product.Details.Any(p => p.Filter && p.Simplified), Is.True);
            view.Draw();
            Assert.That(preview.Preview(0).Order.Progress, Is.EqualTo(.375f));
            Assert.That(game.State.NextSimId, Is.EqualTo(initial.NextSimId));
            Assert.That(game.Orders.Length, Is.EqualTo(2));
            Assert.That(game.Orders[1].DeliveredSimId, Is.Zero);

            manager.SetComponentData(unit, new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Optical } });
            var playback = new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 1 };
            playback.ApplyObserverIntel(manager);
            Assert.That(preview.Count, Is.Zero);
            view.Draw();
            Assert.That(view.Model(unit), Is.Not.Null);
            Assert.That(preview.Count, Is.Zero);
            Assert.That(preview.TryOrder(producer, 0, 2, out _), Is.False);
            if (!core)
            {
                var layers = manager.GetComponentData<UniversalFactoryVisualLinks>(unit);
                foreach (var layer in new[] { layers.ProgressRing, layers.ProgressFill, layers.BadgeBg,
                    layers.DigitHundreds, layers.DigitTens, layers.DigitOnes, layers.PercentGlyph })
                    Assert.That(manager.GetComponentData<UnitVisualParams>(layer).Value.x, Is.Zero);
            }
            manager.SetComponentData(unit, new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Radar } });
            publisher.Update();
            view.Draw();
            Assert.That(preview.Count, Is.Zero);
            Assert.That(view.Model(unit), Is.Null);
            playback.ObserverTeamIndex = -1;
            playback.ApplyObserverIntel(manager);
            view.Draw();
            Assert.That(preview.Count, Is.EqualTo(1));
            var samples = manager.GetComponentData<UnitPoseSamples>(unit);
            samples.Detail = UnitDetail.Lod2;
            manager.SetComponentData(unit, samples);
            view.Draw();
            Assert.That(preview.Count, Is.EqualTo(1));
            Assert.That(preview.Preview(0).Product, Is.Null);
            samples.Sight = new ObserverSight(initial.Tick, 1, 0, default);
            manager.SetComponentData(unit, samples);
            view.Draw();
            Assert.That(preview.Count, Is.Zero);
            publisher.Update();
            game.Orders.ElementAt(1).SeatIndex = 4;
            game.Orders.ElementAt(0).Status = WorkStatus.Canceled;
            view.Draw();
            Assert.That(preview.Count, Is.Zero, "全知视角也不能把其他席位的订单挂到这条产线上");
            game.Orders.ElementAt(1).SeatIndex = 0;
            game.Orders.ElementAt(1).Status = WorkStatus.Canceled;
            view.Draw();
            Assert.That(preview.Count, Is.Zero);
        }

        [Test]
        public void CanalProductionKeepsPaidUnitUntilActualDelivery()
        {
            var shader = Resources.Load<Shader>("CanalProduction");
            Assert.That(shader, Is.Not.Null);
            Assert.That(ShaderUtil.ShaderHasError(shader), Is.False);
            Assert.That(shader.passCount, Is.EqualTo(1));
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108), CombatTestWorld.Funded(4, 13, 3)
            });
            var manager = game.Manager;
            var unit = game.Units[1];
            game.Place(unit, 22, 14);
            manager.AddBuffer<ConstructionOutput>(game.Match);
            manager.SetComponentData(unit, new WorkAssignment { OrderId = 1 });
            var line = manager.GetComponentData<UniversalFactoryState>(unit);
            line.ActiveModule = FactoryModuleKind.Land;
            line.ActiveOrderId = 1;
            manager.SetComponentData(unit, line);
            Assert.That(game.Catalog.TryGetById(111, out var tank), Is.True);
            game.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.Production, ProducerId = manager.GetComponentData<SimId>(unit).Value,
                CompletedWork = tank.Combat.BuildTime, InvestedMass = tank.Combat.MassCost, InvestedEnergy = tank.Combat.EnergyCost,
                UnitId = 111, Progress = 1, ExitBlocked = true, Position = new float2(34, 14)
            });
            using var view = new View(game);
            view.Attach(unit);
            var construction = new CanalConstruction(null, null);
            manager.World.GetExistingSystemManaged<UnitAppearanceSystem>().Construction = construction;
            var publisher = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            publisher.Update();
            view.Draw();
            var preview = construction.Production;
            Assert.That(preview.Count, Is.EqualTo(1));
            Assert.That(preview.Preview(0).Order.ExitBlocked, Is.True);
            Assert.That(preview.Preview(0).Order.Progress, Is.EqualTo(1));
            game.StepEconomy();
            Assert.That(game.Orders[0].DeliveredSimId, Is.Positive);
            Assert.That(manager.HasComponent<FactoryEgress>(game.Find(game.Orders[0].DeliveredSimId)), Is.True);
            publisher.Update();
            view.Draw();
            Assert.That(preview.Count, Is.Zero);
        }

        [Test]
        public void OpticalSightShowsInstalledFactoryModuleButRadarCannotRevealTheRefit()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108), CombatTestWorld.Funded(4, 13, 3)
            });
            var factory = game.Units[1];
            var manager = game.Manager;
            using var view = new View(game, 1);
            view.Attach(factory);
            var links = manager.GetComponentData<UnitLayerLinks>(factory);
            var equipment = manager.GetComponentData<UniversalFactoryVisualLinks>(factory);
            var original = manager.GetComponentData<UniversalFactoryState>(factory);
            original.ActiveModule = FactoryModuleKind.Land;
            original.PendingRetool = new FactoryRetoolCommand { TargetModule = FactoryModuleKind.Naval };
            original.RetoolTicksRemaining = 45;
            original.RetoolProgress = .5f;
            original.ActiveOrderId = 77;
            manager.SetComponentData(factory, original);

            StrategicZoomController.PublishDetail(manager, factory, 128, true, false, true);
            Observe(IntelMask.Optical);
            var seen = (UniversalFactoryAppearance)view.Model(factory);
            Assert.IsFalse(seen.Instanced);
            Assert.That(seen.Gantry.gameObject.activeInHierarchy, Is.True);
            Assert.That(seen.Slipway.gameObject.activeInHierarchy, Is.False);
            Assert.That(seen.Retooling, Is.True);
            var hoist = seen.Hoist.Part.localPosition;
            original.RetoolProgress = .95f;
            original.RetoolFlashTicks = 1;
            manager.SetComponentData(factory, original);
            view.Draw();
            Assert.That(seen.Hoist.Part.localPosition, Is.EqualTo(hoist));
            Assert.That(Alpha(equipment.ProgressRing), Is.Zero);
            Assert.That(Alpha(equipment.ProgressFill), Is.Zero);

            Observe(IntelMask.Radar);
            original.ActiveModule = FactoryModuleKind.Naval;
            original.RetoolTicksRemaining = 0;
            manager.SetComponentData(factory, original);
            view.Draw();
            Assert.That(view.Model(factory), Is.Null);
            Assert.That(Alpha(links.ShadowEntity), Is.Zero);
            Assert.That(Alpha(links.RadarSquare), Is.Positive);
            Assert.That(Alpha(equipment.GantryNaval), Is.Zero);

            Observe(IntelMask.Optical);
            var current = (UniversalFactoryAppearance)view.Model(factory);
            Assert.IsFalse(current.Retooling);
            Assert.That(current.Gantry.gameObject.activeInHierarchy, Is.False);
            Assert.That(current.Slipway.gameObject.activeInHierarchy, Is.True);
            Assert.That(Alpha(equipment.ProgressFill), Is.Zero);

            void Observe(IntelMask mask)
            {
                manager.SetComponentData(factory, new TeamIntel
                {
                    Team1 = new IntelEcho { Mask = mask, Position = game.Pose(1).Position }
                });
                view.Draw();
            }
            float Alpha(Entity layer) => manager.GetComponentData<UnitVisualParams>(layer).Value.x;
        }

        [Test]
        public void SameCoreSwapsItsFittingsAndStowsTheRadarForFlight()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
            });
            var core = game.Units[0];
            var manager = game.Manager;
            using var view = new View(game);
            view.Attach(core);
            view.Draw();
            var first = (CoreBaseAppearance)view.Model(core);
            Assert.That(first.WestDoor.Part.gameObject.activeInHierarchy, Is.True);

            var building = manager.GetComponentData<AtlasBuilding>(core);
            building.CoreForm = AtlasCoreForm.Fortress;
            manager.SetComponentData(core, building);
            view.Draw();
            var fortress = (CoreBaseAppearance)view.Model(core);
            Assert.That(fortress.Muzzle(0, 1), Is.SameAs(fortress.Upper.Find("Keep/Crest")));
            Assert.That(fortress.WestDoor.Part.gameObject.activeSelf, Is.False);

            building.CoreForm = AtlasCoreForm.Radar;
            var identity = manager.GetComponentData<UnitIdentity>(core);
            identity.Tier = TechTier.T2;
            manager.SetComponentData(core, identity);
            manager.SetComponentData(core, building);
            view.Draw();
            var radar = (CoreBaseAppearance)view.Model(core);
            Assert.That(radar.WestDoor.Part.gameObject.activeInHierarchy, Is.False);
            Assert.That(radar.Upper.Find("Scanner"), Is.Not.Null);
            Assert.That(radar.Upper.Find("BridgeWings"), Is.Not.Null);
            Assert.That(radar.Upper.Find("BridgeFins"), Is.Null);
            var seat = new MaterialPropertyBlock();
            radar.Upper.Find("Scanner").GetComponent<Renderer>().GetPropertyBlock(seat);
            Assert.That(seat.GetVector("_SeatColor"), Is.EqualTo((Vector4)UnitSeatColor.FromSeat(0).Value));

            building.FlightPhase = AtlasFlightPhase.Airborne;
            identity.Domain = CombatDomain.Air;
            manager.SetComponentData(core, identity);
            manager.SetComponentData(core, building);
            view.Draw();
            var flying = (CoreBaseAppearance)view.Model(core);
            Assert.That(flying.Upper.Find("Scanner"), Is.Null);
            Assert.That(flying.Upper.Find("Parked"), Is.Not.Null);
            Assert.That(flying.Upper.Find("CoreHull"), Is.Not.Null);
            Assert.That(flying.Foundation.GetComponent<Renderer>().enabled, Is.False);
            Assert.That(flying.transform.localScale.x, Is.EqualTo(1.4f).Within(.001f));

            building.FlightPhase = AtlasFlightPhase.Deployed;
            identity.Domain = CombatDomain.Land;
            manager.SetComponentData(core, identity);
            manager.SetComponentData(core, building);
            view.Draw();
            var landed = (CoreBaseAppearance)view.Model(core);
            Assert.That(landed.Upper.Find("Scanner"), Is.Not.Null);
            Assert.That(landed.Upper.Find("CoreHull"), Is.Null);
            Assert.That(landed.Foundation.GetComponent<Renderer>().enabled, Is.True);
        }

        [Test]
        public void VisibleShipKeelAircraftAndMechUseTheirOwnAuthoredDatums()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 114, 105, 118), CombatTestWorld.Funded(4, 20, 3)
            }, 24, 10, (x, z) => new RtsDemo.Map.MapCell(x >= 6 && x <= 13
                ? ElevationTier.Seabed : ElevationTier.Plains));
            game.Place(game.Units[1], 30, 14);
            game.Place(game.Units[2], 22, 14);
            game.Place(game.Units[3], 18, 14);
            using var view = new View(game);
            for (int i = 1; i <= 3; ++i) view.Attach(game.Units[i]);
            view.Draw();
            var ship = (AtlasVesselStudyAppearance)view.Model(game.Units[1]);
            var aircraft = (AtlasAircraftStudyAppearance)view.Model(game.Units[2]);
            var mech = (AtlasMobileStudyAppearance)view.Model(game.Units[3]);
            Assert.That(ship.Keel.position.y, Is.EqualTo(game.Map.WaterY - .148f).Within(.002f));
            Assert.That(aircraft.Center.position.y, Is.EqualTo(game.Pose(2).Elevation).Within(.002f));
            Assert.That(mech.Ground.position.y, Is.EqualTo(game.Pose(3).Elevation - 2).Within(.002f));
        }

        [Test]
        public void PausingOnlyShipRadarStopsTheOwnersScannerButDoesNotRevealTheSwitchToEnemies()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 117), CombatTestWorld.Funded(4, 20, 3)
            }, 24, 10, (x, z) => new RtsDemo.Map.MapCell(x >= 6 && x <= 13
                ? ElevationTier.Seabed : ElevationTier.Plains));
            var ship = game.Units[1];
            var manager = game.Manager;
            game.Place(ship, 30, 14);
            using var view = new View(game, 0);
            view.Attach(ship);
            manager.SetComponentData(ship, new EnergyConsumer { RadarPaused = true });
            var stopped = Scanner(5);
            Assert.That(Scanner(10), Is.EqualTo(stopped));
            Assert.That(view.Model(ship).Motion.Offline, Is.False);
            manager.SetComponentData(ship, new EnergyConsumer { SonarPaused = true });
            Assert.That(Scanner(15), Is.Not.EqualTo(stopped));

            manager.SetComponentData(game.Match, new IntelObserverSingleton { TeamIndex = 1 });
            manager.SetComponentData(ship, new TeamIntel { Team1 = new IntelEcho
                { Mask = IntelMask.Optical, Position = game.Pose(1).Position } });
            manager.SetComponentData(ship, new EnergyConsumer { RadarPaused = true });
            var seen = Scanner(20);
            Assert.That(Scanner(25), Is.Not.EqualTo(seen));

            Quaternion Scanner(uint tick)
            {
                var state = game.State;
                state.Tick = tick;
                manager.SetComponentData(game.Match, state);
                view.Draw();
                var model = (AtlasVesselStudyAppearance)view.Model(ship);
                return model.Gestures.Single(g => g.Part.name == "Radar").Part.localRotation;
            }
        }

        [Test]
        public void ArtilleryPlantsOnlyWhileStoppedAndRecoilsOnlyOnARecordedShot()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 115), CombatTestWorld.Funded(4, 13, 3)
            });
            var gun = game.Units[1];
            var manager = game.Manager;
            using var view = new View(game);
            view.Attach(gun);
            view.Draw();
            var model = (AtlasMobileStudyAppearance)view.Model(gun);
            var shoe = model.GetComponentsInChildren<Transform>().First(t => t.name.StartsWith("Shoe"));
            var stowed = shoe.localToWorldMatrix;
            var barrel = model.Points.Single().parent;
            var rest = barrel.localPosition;
            var weapon = new WeaponState { StillTicks = 30, NextFireTick = 100 };
            Set(1);
            Assert.That(shoe.position.y, Is.EqualTo(model.Ground.position.y).Within(.001f));
            Assert.That(barrel.localPosition, Is.EqualTo(rest), "冷却延后不能当作发射事件");

            weapon.ShotCount = 1;
            weapon.LastFireTick = 2;
            Set(2);
            Assert.That(barrel.localPosition.z, Is.LessThan(rest.z));
            Assert.That(shoe.position.y, Is.EqualTo(model.Ground.position.y).Within(.001f));
            var fired = barrel.localPosition;
            view.Draw();
            Assert.That(barrel.localPosition, Is.EqualTo(fired));

            weapon.StillTicks = 0;
            Set(3);
            Assert.That(shoe.localToWorldMatrix, Is.EqualTo(stowed));
            Assert.That(manager.GetComponentData<WeaponState>(gun).NextFireTick, Is.EqualTo(100));

            void Set(uint tick)
            {
                var state = game.State;
                state.Tick = tick;
                manager.SetComponentData(game.Match, state);
                manager.SetComponentData(gun, weapon);
                view.Draw();
            }
        }

        [Test]
        public void MixedFireUsesSeparatePodsAndBarrelsWithoutAdvancingOnRepaint()
        {
            var model = Object.Instantiate(UnitAppearance.LoadDefaults().OfType<AtlasMobileStudyAppearance>()
                .Single(m => m.UnitId == 127));
            try
            {
                var shot = new UnitMotion { Battlefield = true, Fire = 1, ShotNumber = 1, Tracking = true };
                model.Pose(shot);
                var first = model.EffectOrigin;
                Assert.That(first.name, Does.StartWith("Pulse"));
                shot.ShotNumber++;
                shot.MissileNumber++;
                shot.Missile = true;
                model.Pose(shot);
                var firstPod = model.EffectOrigin;
                Assert.That(firstPod.name, Does.StartWith("Rocket"));
                model.Pose(shot);
                Assert.That(model.EffectOrigin, Is.SameAs(firstPod));
                shot.ShotNumber++;
                shot.Missile = false;
                model.Pose(shot);
                Assert.That(model.EffectOrigin.name, Does.StartWith("Pulse"));
                Assert.That(model.EffectOrigin, Is.Not.SameAs(first));
                shot.ShotNumber++;
                shot.MissileNumber++;
                shot.Missile = true;
                model.Pose(shot);
                Assert.That(model.EffectOrigin.name, Does.StartWith("Rocket"));
                Assert.That(model.EffectOrigin.parent, Is.Not.SameAs(firstPod.parent));
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        [Test]
        public void ColossusSealsAtTheWaterlineAndHidesItsShadowOnlyWhenSubmerged()
        {
            using var game = AtlasBattlefieldTests.ColossusCoast();
            var manager = game.Manager;
            var unit = game.Units[1];
            using var view = new View(game);
            view.Attach(unit);
            var links = manager.GetComponentData<UnitLayerLinks>(unit);
            var camera = manager.CreateEntity(typeof(StrategicZoomSingleton));
            Check(62, true, true, 0);
            Check(82, true, true, 0);
            Check(82, true, true, 1);
            Check(42, false, false, 0);

            void Check(float x, bool sealedHull, bool submerged, float immersion)
            {
                game.Place(unit, x, 22);
                // 跳过相邻单刻插值，避免 EditMode 静止时钟下仍读取上一水深的缓存位姿。
                game.Step(2);
                // 给所有炮位保留跟踪角度，确认入水时模型主动收炮。
                var weapon = new WeaponState { TargetId = 3 };
                for (int i = 0; i < 5; i++)
                    weapon.Additional.Add(new WeaponMount { TargetId = 3, WorldYawRadians = .5f });
                manager.SetComponentData(unit, weapon);
                manager.SetComponentData(unit, new UnitTurretYaw { WorldYawRadians = .5f });
                manager.SetComponentData(camera, new StrategicZoomSingleton { World25DAlpha = 1, WaterImmersion = immersion });
                view.Draw();
                var model = (AtlasColossusStudyAppearance)view.Model(unit);
                Assert.That(model.Ground.position.y, Is.EqualTo(game.Pose(1).Elevation - ColossusMounts.BodyHeight * .5f).Within(.002f));
                Assert.That(model.Ramp.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(model.Hatch.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(model.LeafL.localPosition, Is.EqualTo(model.LeftClosed));
                Assert.That(model.LeafR.localPosition, Is.EqualTo(model.RightClosed));
                Assert.That(model.Crane.localPosition, Is.EqualTo(model.Parked));
                Assert.That(model.ToolL.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(model.ToolR.localRotation, Is.EqualTo(Quaternion.identity));
                var mounts = new[] { model.FrontLeft, model.FrontRight, model.RearLeft, model.RearRight, model.LeftAA, model.RightAA };
                for (int i = 0; i < mounts.Length; i++)
                {
                    var rest = Quaternion.AngleAxis(i is 2 or 3 ? 180 : 0, Vector3.up);
                    float angle = Quaternion.Angle(rest, mounts[i].Ring.localRotation);
                    Assert.That(angle < .01f, Is.EqualTo(sealedHull));
                }
                var identity = manager.GetComponentData<UnitIdentity>(unit);
                Assert.That(TacticalIconClassifier.Classify(identity.Domain, identity.Role, false),
                    Is.EqualTo(submerged ? TacticalIconShape.SubmergedKeel : TacticalIconShape.SurfaceHull));
                Assert.That(manager.GetComponentData<UnitVisualParams>(links.ShadowEntity).Value.x,
                    Is.EqualTo(submerged ? 0 : 1));
                Assert.That(manager.GetComponentData<UnitVisualParams>(links.ChassisEntity).Value.x,
                    Is.EqualTo(submerged ? math.lerp(.58f, 1, immersion) : 1).Within(.001f));
            }
        }

        [Test]
        public void ColossusAndDestroyerAimIndependentlyAndEmitFromTheFiringMount()
        {
            var defaults = UnitAppearance.LoadDefaults().ToArray();
            var colossus = Object.Instantiate(defaults.OfType<AtlasColossusStudyAppearance>().Single());
            var destroyer = Object.Instantiate(defaults.OfType<AtlasVesselStudyAppearance>().Single(m => m.UnitId == 114));
            try
            {
                var shot = new UnitMotion { Battlefield = true, Tick = 100, AimDegrees = 10, Tracking = true };
                shot.Additional.Add(new MountMotion { AimDegrees = -45, Tracking = true, Fire = 1, ShotTick = 100, ShotNumber = 1 });
                shot.Additional.Add(new MountMotion { AimDegrees = 75, Tracking = true });
                colossus.Pose(shot);
                Assert.That(colossus.FrontLeft.Slide.localPosition, Is.EqualTo(colossus.FrontLeft.Rest));
                Assert.That(colossus.FrontRight.Slide.localPosition.z, Is.LessThan(colossus.FrontRight.Rest.z));
                Assert.That(Quaternion.Angle(colossus.FrontLeft.Ring.rotation, colossus.FrontRight.Ring.rotation),
                    Is.EqualTo(55).Within(.01f));
                CollectionAssert.AreEquivalent(colossus.FrontRight.Muzzles,
                    new[] { colossus.Muzzle(1, 11), colossus.Muzzle(1, 12), colossus.Muzzle(1, 13) });
                Assert.That(colossus.Ramp.localRotation, Is.EqualTo(Quaternion.identity));

                destroyer.Pose(shot);
                Assert.That(destroyer.Muzzle(0, 1).name, Does.StartWith("Tube."));
                Assert.That(destroyer.Muzzle(1, 1).name, Is.EqualTo("Muzzle"));
                Assert.That(destroyer.Muzzle(2, 1).name, Does.StartWith("AA."));
                var aim = destroyer.Muzzle(1, 1).forward;
                Assert.That(Mathf.Rad2Deg * Mathf.Atan2(aim.x, aim.z), Is.EqualTo(-45).Within(.01f));
            }
            finally
            {
                Object.DestroyImmediate(colossus.gameObject);
                Object.DestroyImmediate(destroyer.gameObject);
            }
        }

        [Test]
        public void HeavyGunshipAlternatesItsTwoCannonsAndNeverFiresDecorativePods()
        {
            var aircraft = Object.Instantiate(UnitAppearance.LoadDefaults().OfType<AtlasAircraftStudyAppearance>()
                .Single(m => m.UnitId == 140));
            try
            {
                var gun = aircraft.Muzzles[0].parent;
                var second = aircraft.Muzzles[1].parent;
                var pod = aircraft.MovingParts.Single(p => p.name == "PodR");
                var rest = gun.localPosition;
                var other = second.localPosition;
                var at = pod.localRotation;
                var shot = new UnitMotion { Battlefield = true, Time = 3, AimDegrees = 38, Tracking = true };
                aircraft.Pose(shot);
                Assert.That(gun.localPosition, Is.EqualTo(rest));
                shot.Fire = 1;
                shot.ShotNumber = 1;
                aircraft.Pose(shot);
                Assert.That(aircraft.EffectOrigin, Is.SameAs(aircraft.Muzzles[0]));
                Assert.That(gun.localPosition.z, Is.LessThan(rest.z));
                Assert.That(second.localPosition, Is.EqualTo(other));
                shot.ShotNumber++;
                aircraft.Pose(shot);
                Assert.That(aircraft.EffectOrigin, Is.SameAs(aircraft.Muzzles[1]));
                Assert.That(gun.localPosition, Is.EqualTo(rest));
                Assert.That(second.localPosition.z, Is.LessThan(other.z));
                Assert.That(pod.localRotation, Is.EqualTo(at));
            }
            finally { Object.DestroyImmediate(aircraft.gameObject); }
        }

        [Test]
        public void ShieldsFollowTheCarrierOrFoundationAndVanishWithTheModel()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 139, 166), CombatTestWorld.Funded(4, 18, 3)
            }, 22, 10);
            using var view = new View(game);
            var manager = game.Manager;
            for (int i = 1; i <= 2; ++i)
            {
                var unit = game.Units[i];
                var shield = manager.GetComponentData<EnergyShield>(unit);
                shield.Mode = ShieldMode.Active;
                manager.SetComponentData(unit, shield);
                view.Attach(unit);
            }
            view.Draw();
            var bubble = manager.GetComponentData<EconomyVisualLinks>(game.Units[1]).Dome;
            var dome = manager.GetComponentData<EconomyVisualLinks>(game.Units[2]).Dome;
            Assert.That(manager.GetComponentData<Unity.Transforms.LocalTransform>(bubble).Position.y,
                Is.EqualTo(game.Pose(1).Elevation).Within(.001f));
            Assert.That(manager.GetComponentData<Unity.Transforms.LocalTransform>(dome).Position.y,
                Is.EqualTo(game.Pose(2).Elevation - 1.3f).Within(.001f));

            manager.AddComponentData(game.Match, new StrategicZoomSingleton
            {
                TacticalIconAlpha = 1, IconWorldScale = 1, CameraRight = new float3(1, 0, 0),
                CameraUp = new float3(0, 1, 0), CameraForward = new float3(0, 0, 1)
            });
            view.Draw();
            Assert.That(view.Model(game.Units[1]), Is.Null);
            Assert.That(manager.GetComponentData<UnitVisualParams>(bubble).Value.x, Is.Zero);
            Assert.That(manager.GetComponentData<UnitVisualParams>(dome).Value.x, Is.Zero);
            var icon = manager.GetComponentData<UnitLayerLinks>(game.Units[1]).IconEntity;
            Assert.That(manager.GetComponentData<UnitVisualParams>(icon).Value.x, Is.Positive);
        }

        [Test]
        public void AirborneFactoryUsesTheCurrentTierAndAirSymbolAtStrategicZoom()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108), CombatTestWorld.Funded(4, 13, 3)
            });
            var unit = game.Units[1];
            var manager = game.Manager;
            using var view = new View(game);
            view.Attach(unit);
            var current = manager.GetComponentData<UnitIdentity>(unit);
            current.Tier = TechTier.T3;
            current.Domain = CombatDomain.Air;
            manager.SetComponentData(unit, current);
            manager.AddComponentData(game.Match, new StrategicZoomSingleton
            {
                TacticalIconAlpha = 1, IconWorldScale = 1, CameraRight = new float3(1, 0, 0),
                CameraUp = new float3(0, 1, 0), CameraForward = new float3(0, 0, 1)
            });
            view.Draw();
            var icon = manager.GetComponentData<UnitLayerLinks>(unit).IconEntity;
            int index = UnitMeshLibrary.GetTacticalIconIndex(TacticalIconShape.AirChevron, TechTier.T3, Faction.Atlas);
            Assert.That(manager.GetComponentData<Unity.Rendering.MaterialMeshInfo>(icon).Mesh,
                Is.EqualTo(UnitMeshLibrary.GetMaterialMeshInfo(index).Mesh));
            Assert.That(manager.GetComponentData<UnitVisualParams>(icon).Value.x, Is.Positive);
            Assert.That(view.Model(unit), Is.Null);
        }

        [Test]
        public void LongRangeGunTracksTheCommittedYawAndSensorStopsWithoutPower()
        {
            var models = UnitAppearance.LoadDefaults().ToArray();
            var gun = Object.Instantiate(models.OfType<AtlasStrategicAppearance>().Single(m => m.UnitId == 160));
            var station = Object.Instantiate(models.OfType<AtlasDefenseAppearance>().Single(m => m.UnitId == 154));
            try
            {
                var motion = new UnitMotion { Battlefield = true, Tracking = true, Time = 1, AimDegrees = 73 };
                gun.Pose(motion);
                Assert.That(gun.Crown.localEulerAngles.y, Is.EqualTo(73).Within(.01f));
                var angle = gun.Spine.localRotation;
                motion.Fire = 1;
                gun.Pose(motion);
                Assert.That(gun.Spine.localRotation, Is.Not.EqualTo(angle));

                station.Powered = false;
                station.Pose(motion);
                var rest = station.Crown.localRotation;
                motion.Time += 1;
                station.Pose(motion);
                Assert.That(station.Crown.localRotation, Is.EqualTo(rest));
                station.Powered = true;
                station.Pose(motion);
                Assert.That(station.Crown.localRotation, Is.Not.EqualTo(rest));
            }
            finally
            {
                Object.DestroyImmediate(gun.gameObject);
                Object.DestroyImmediate(station.gameObject);
            }
        }

        [Test]
        public void MultiTubeTowersCycleOnlyThroughTheirOwnPhysicalSockets()
        {
            var models = UnitAppearance.LoadDefaults().OfType<AtlasDefenseAppearance>().ToArray();
            foreach (var (id, count) in new[] { (146, 2), (149, 2), (150, 4), (152, 2), (153, 3) })
            {
                var tower = Object.Instantiate(models.Single(m => m.UnitId == id));
                try
                {
                    var sockets = new System.Collections.Generic.HashSet<Transform>();
                    for (uint shot = 1; shot <= count; ++shot)
                    {
                        tower.Pose(new UnitMotion { Battlefield = true, Fire = 1, ShotNumber = shot });
                        var muzzle = tower.Muzzle(0, shot);
                        Assert.That(muzzle.IsChildOf(tower.Upper), Is.True);
                        sockets.Add(muzzle);
                    }
                    Assert.That(sockets, Has.Count.EqualTo(count), tower.name);
                }
                finally { Object.DestroyImmediate(tower.gameObject); }
            }
        }

        [Test]
        public void VisibleFactoryExitRetractsTheHoistWithoutShrinkingOrRevealingHiddenVehicles()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108, 102), CombatTestWorld.Funded(4, 13, 3)
            });
            var manager = game.Manager;
            var factory = game.Units[1];
            var tank = game.Units[2];
            var source = manager.GetComponentData<SimId>(factory).Value;
            var id = manager.GetComponentData<UnitIdentity>(tank);
            var definition = game.Catalog.GetByIndex(id.CatalogIndex);
            var p = game.Pose(1).Position;
            game.Place(tank, p.x, p.y);
            manager.AddComponentData(tank, new FactoryEgress { ProducerId = source });
            var optical = new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Optical, Position = p } };
            manager.SetComponentData(factory, optical);
            using var view = new View(game, 1);
            view.Attach(factory);
            view.Attach(tank);

            manager.SetComponentData(tank, default(TeamIntel));
            view.Draw();
            var model = (UniversalFactoryAppearance)view.Model(factory);
            var block = new MaterialPropertyBlock();
            Assert.That(model.Hoist.Part.localPosition, Is.EqualTo(model.Hoist.Rest));
            Assert.That(Passage(), Is.Zero);

            manager.SetComponentData(tank, optical);
            view.Draw();
            Assert.That(model.Hoist.Part.localPosition.y, Is.GreaterThan(model.Hoist.Rest.y));
            Assert.That(Passage(), Is.Positive);
            Assert.That(view.Model(tank).transform.localScale.x, Is.EqualTo(definition.ChassisRadius).Within(.001f));
            Assert.That(game.Pose(2).Position, Is.EqualTo(p));

            manager.SetComponentData(tank, default(TeamIntel));
            view.Draw();
            Assert.That(Passage(), Is.Zero);
            Assert.That(model.Hoist.Part.localPosition, Is.EqualTo(model.Hoist.Rest));
            Assert.That(view.Model(tank), Is.Null);

            manager.RemoveComponent<FactoryEgress>(tank);
            manager.SetComponentData(tank, optical);
            view.Draw();
            Assert.That(Passage(), Is.Zero);
            Assert.That(model.Hoist.Part.localPosition, Is.EqualTo(model.Hoist.Rest));

            float Passage()
            {
                model.Foundation.GetComponent<Renderer>().GetPropertyBlock(block);
                Assert.That(block.GetVector("_PassageMin").w, Is.Zero);
                model.Upper.GetComponent<Renderer>().GetPropertyBlock(block);
                return block.GetVector("_PassageMin").w;
            }
        }
    }
}

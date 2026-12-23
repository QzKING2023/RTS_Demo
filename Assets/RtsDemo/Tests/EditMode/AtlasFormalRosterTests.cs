using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class AtlasFormalRosterTests
    {
        const string CatalogPath = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";

        [Test]
        public void AtlasTransportsDoNotContributeToDirectCombatOrTierThreeCoverage()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            var plan = new StrategicPlan();
            foreach (ushort id in new ushort[] { 129, 133, 139 })
            {
                Assert.That(catalog.Value.TryGetById(id, out var transport), Is.True);
                Assert.That(transport.Identity.Role, Is.EqualTo(TacticalRole.TransportSupport));
                Assert.That(SeatBudget.IsCombat(transport), Is.False);
                Assert.That(DoctrinePlanning.Utility(plan, transport), Is.EqualTo(int.MinValue));
            }

            var roles = new HashSet<TacticalRole>();
            for (int i = 0; i < catalog.Value.Count; i++)
            {
                var unit = catalog.Value.GetByIndex(i);
                if (unit.Identity.Faction == Faction.Atlas && unit.Identity.Tier == TechTier.T3 && SeatBudget.IsCombat(unit))
                    roles.Add(unit.Identity.Role);
            }
            Assert.That(roles, Is.EquivalentTo(TacticalRoleRules.DirectCombatRoles));
        }

        [Test]
        public void TransportSupportDoesNotCreateCombatRequests()
        {
            const TacticalRole role = TacticalRole.TransportSupport;
            var context = new DoctrineContext { Observation = new StrategicObservation() };
            context.Observation.Budget = new AtlasFactionDoctrine.Budget(context);
            var plan = new StrategicPlan();
            plan.RequestCounter(role);
            var needs = new RoleNeeds(context.Observation);
            needs.Request(role);
            Assert.That(needs.Missing(role), Is.Zero);
            Assert.That(needs.Confirmed(role), Is.False);
            Assert.That(needs.Priority(role, 1), Is.Zero);
            Assert.That(needs.Any, Is.False);
        }

        [Test]
        public void DefaultCatalogAndFactoryAgreeOnAllAtlasProducts()
        {
            var authored = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(CatalogPath);
            Assert.That(authored, Is.Not.Null);
            using var saved = UnitCatalogBlob.Create(authored, Allocator.Persistent);
            using var generated = UnitCatalogAndVisualTests.BakeCatalog();
            var products = authored.Definitions.Where(d => d.Faction == Faction.Atlas).ToArray();
            Assert.That(products.Count(d => d.Chassis.IsStructure), Is.EqualTo(32));
            Assert.That(products.Count(d => !d.Chassis.IsStructure), Is.EqualTo(39));
            Assert.That(generated.Value.Count, Is.EqualTo(saved.Value.Count));
            for (int i = 0; i < generated.Value.Count; i++)
            {
                var fromCode = generated.Value.GetByIndex(i);
                var fromAsset = saved.Value.GetByIndex(i);
                Assert.That(fromCode.Identity, Is.EqualTo(fromAsset.Identity), $"Index {i}");
                if (fromCode.Identity.Faction == Faction.Atlas)
                    Assert.That(fromCode, Is.EqualTo(fromAsset), $"Unit {fromCode.Identity.UnitId}");
            }
            foreach (ushort retired in new ushort[] { 101, 103, 110, 112 })
                Assert.That(saved.Value.TryGetById(retired, out _), Is.False);

            Assert.That(saved.Value.TryGetCommandCore(Faction.Atlas, out var core), Is.True);
            Assert.That(core.Identity.UnitId, Is.EqualTo(175));
            Assert.That(core.Combat.MaxHealth, Is.EqualTo(4400));
            Assert.That(core.Combat.MoveSpeed, Is.Zero);
            Assert.That(core.Combat.DetonationDamage, Is.Zero);
            Assert.That(core.Combat.DetonationRadius, Is.Zero);
            Assert.That(core.Weapon.Mode, Is.EqualTo(WeaponMode.None));
            Assert.That(core.Economy.ExtractionRate, Is.Zero);
            Assert.That(core.Economy.EnergyGeneration, Is.Zero);
            Assert.That(core.Economy.BuildPower, Is.EqualTo(2));
            Assert.That(saved.Value.TryGetById(117, out var destroyer), Is.True);
            Assert.That(destroyer.Identity.Role, Is.EqualTo(TacticalRole.DirectFrontline));
            Assert.That(destroyer.Weapon.TargetDomains, Is.EqualTo(CombatDomainMask.Submerged));
            Assert.That(destroyer.Weapon.Waterborne, Is.True);
            Assert.That(destroyer.Weapon.Range, Is.EqualTo(20));
            Assert.That(destroyer.Weapon.Damage, Is.EqualTo(440));
            Assert.That(destroyer.Weapon.Speed, Is.EqualTo(30));
            Assert.That(destroyer.Weapon.ReloadTicks, Is.EqualTo(2 * MatchState.TickRate));
            foreach (var (id, power, health) in new[] { (106, 1, 140), (168, 3, 350), (169, 10, 840) })
            {
                Assert.That(saved.Value.TryGetById((ushort)id, out var engineer), Is.True);
                Assert.That(engineer.Identity.IsAmphibious, Is.True);
                Assert.That(engineer.Combat.MaxHealth, Is.EqualTo(health));
                Assert.That(engineer.Weapon.Mode, Is.EqualTo(WeaponMode.None));
                Assert.That(engineer.Economy.WorkRange, Is.EqualTo(8));
                Assert.That(engineer.Economy.BuildPower, Is.EqualTo(power));
            }

            // 分册列的是每件产品需要完成的工作量，不能以工厂生产秒数代替。
            Check(CombatDomain.Land, false,
                (111, 1, 120, 400, 20), (113, 1, 60, 200, 10), (123, 1, 150, 500, 25),
                (124, 1, 90, 300, 15), (102, 2, 600, 2160, 180), (115, 2, 750, 2700, 225),
                (116, 2, 450, 1620, 135), (118, 3, 2160, 7200, 1200), (125, 3, 2160, 7200, 1200),
                (126, 3, 2700, 9000, 1500), (127, 3, 1620, 5400, 900),
                (106, 1, 35, 120, 6), (168, 2, 200, 720, 60), (169, 3, 720, 2400, 400),
                (122, 4, 18000, 60000, 7200));
            Check(CombatDomain.Air, false,
                (105, 1, 120, 400, 20), (128, 1, 150, 500, 25), (129, 1, 150, 500, 25),
                (130, 1, 60, 200, 10), (131, 2, 600, 2160, 180), (132, 2, 750, 2700, 225),
                (133, 2, 900, 3240, 270), (134, 2, 300, 1080, 90), (135, 2, 750, 2700, 225),
                (136, 2, 750, 2700, 225), (137, 3, 2160, 7200, 1200), (138, 3, 2700, 9000, 1500),
                (139, 3, 3240, 10800, 1800), (121, 3, 1080, 3600, 600),
                (140, 3, 2700, 9000, 1500), (141, 3, 2700, 9000, 1500));
            Check(CombatDomain.SeaSurface, false,
                (114, 1, 180, 600, 30), (117, 2, 900, 3240, 270), (142, 3, 3240, 10800, 1800),
                (143, 2, 1350, 4860, 405), (144, 3, 4860, 16200, 2700), (119, 3, 6480, 21600, 3600));
            Check(CombatDomain.Submerged, false, (104, 2, 750, 2700, 225), (120, 3, 2700, 9000, 1500));
            Check(CombatDomain.Land, true,
                (107, 1, 36, 120, 6), (108, 1, 210, 700, 30), (109, 1, 35, 120, 6),
                (170, 2, 210, 720, 36), (171, 3, 720, 2430, 120), (172, 1, 30, 100, 5),
                (173, 1, 30, 100, 5), (174, 3, 480, 1620, 80), (175, 1, 360, 1200, 60),
                (145, 1, 180, 600, 30), (146, 2, 600, 2160, 90), (147, 3, 2160, 7200, 450),
                (148, 1, 90, 300, 15), (149, 2, 450, 1620, 75), (150, 3, 1620, 5400, 350),
                (151, 1, 120, 400, 20), (152, 2, 600, 2160, 90), (153, 3, 2160, 7200, 450),
                (154, 1, 60, 200, 10), (155, 2, 300, 1080, 45), (156, 3, 1080, 3600, 200),
                (157, 1, 60, 200, 10), (158, 2, 300, 1080, 45), (159, 3, 1080, 3600, 200),
                (160, 2, 1800, 6480, 270), (161, 3, 12960, 43200, 1800),
                (162, 2, 1200, 4320, 180), (163, 3, 15120, 50400, 2100),
                (164, 2, 900, 3240, 135), (165, 3, 4320, 14400, 900),
                (166, 2, 1200, 4320, 180), (167, 3, 4320, 14400, 900));

            void Check(CombatDomain domain, bool structure,
                params (ushort id, int tier, int mass, int energy, int work)[] rows)
            {
                foreach (var row in rows)
                {
                    string context = $"Unit {row.id}";
                    Assert.That(saved.Value.TryGetById(row.id, out var definition), Is.True, context);
                    var identity = definition.Identity;
                    var stats = definition.Combat;
                    Assert.That(identity.Faction, Is.EqualTo(Faction.Atlas), context);
                    Assert.That(identity.Domain, Is.EqualTo(domain), context);
                    Assert.That(identity.IsStructure, Is.EqualTo(structure), context);
                    Assert.That(identity.Tier, Is.EqualTo((TechTier)row.tier), context);
                    Assert.That(stats.MassCost, Is.EqualTo(row.mass), context);
                    Assert.That(stats.EnergyCost, Is.EqualTo(row.energy), context);
                    Assert.That(stats.BuildTime, Is.EqualTo(row.work), context);
                }
            }
        }

        [Test]
        public void BakingRejectsRetiredProductsInsteadOfReassigningTheirIds()
        {
            foreach (ushort retired in new ushort[] { 101, 103, 110, 112 })
            {
                Assert.That(() =>
                {
                    using var catalog = UnitCatalogAndVisualTests.BakeCatalog(unit =>
                    {
                        if (unit.UnitId == 111) unit.UnitId = retired;
                    });
                }, Throws.ArgumentException.With.Message.Contains(retired.ToString()));
            }
        }

        [Test]
        public void EditorSyncReplacesTheRetiredCoreAndItsOldFactoryDimensions()
        {
            string path = $"Assets/AtlasRoster-{Guid.NewGuid():N}.asset";
            try
            {
                Assert.That(AssetDatabase.CopyAsset(CatalogPath, path), Is.True);
                var copy = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(path);
                var legacy = copy.Definitions.Single(d => d.UnitId == 175);
                legacy.UnitId = 101;
                EditorUtility.SetDirty(legacy);
                var factory = copy.Definitions.Single(d => d.UnitId == 108);
                factory.Chassis.ChassisRadius = .6f;
                factory.Space.BodyHeight = 1.2f;
                factory.Combat.MassCost = 35;
                EditorUtility.SetDirty(factory);

                SpectatorSceneSetup.SyncDefaultCatalogAtPath(path);
                var synced = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(path);
                using var baked = UnitCatalogBlob.Create(synced, Allocator.Persistent);
                Assert.That(baked.Value.TryGetCommandCore(Faction.Atlas, out var core), Is.True);
                Assert.That(core.Identity.UnitId, Is.EqualTo(175));
                Assert.That(baked.Value.TryGetById(108, out var product), Is.True);
                Assert.That(product.ChassisRadius, Is.EqualTo(2));
                Assert.That(product.Space.BodyHeight, Is.EqualTo(4));
                Assert.That(product.Combat.MassCost, Is.EqualTo(210));
                Assert.That(AssetDatabase.LoadAllAssetsAtPath(path).OfType<UnitDefinitionAsset>()
                    .Any(d => d.UnitId == 101), Is.False);
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        [Test]
        public void IncompleteOpeningCatalogCannotSilentlyReceiveAnEngineer()
        {
            var authored = UnitRosterFactory.CreateDefaultCatalog();
            var definitions = authored.Definitions;
            try
            {
                authored.Definitions = definitions.Where(d => d.UnitId != 106).ToArray();
                Assert.That(() =>
                {
                    using var match = new SpectatorEntryFixture(MatchLaunchConfig.CreateAtlasDuel(17), authored);
                }, Throws.TypeOf<InvalidOperationException>().With.Message.Contains("106"));
            }
            finally
            {
                authored.Definitions = definitions;
                UnitVisualTestWorld.DestroyCatalog(authored);
            }
        }

        [Test]
        public void OrdinaryLaunchRejectsOldOpeningPolicies()
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(17);
            Assert.That(config.Validate(out var error), Is.True, error);
            foreach (AtlasOpeningVersion opening in Enum.GetValues(typeof(AtlasOpeningVersion)))
            {
                if (opening == AtlasOpeningVersion.Encounters) continue;
                config.AtlasOpening = opening;
                Assert.That(config.Validate(out _), Is.False, opening.ToString());
            }
        }

        [Test]
        public void OrdinaryLaunchGivesEachSeatOneCoreAndOneEngineer()
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(17);
            var map = config.BuildMap();
            var source = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(CatalogPath);
            using var game = new SpectatorEntryFixture(config, source);
            var manager = game.Manager;
            var record = new DuelMatchRecord(manager, game.Match, config);
            Assert.That(record.Seats.All(seat => seat.LiveCores == 1 && seat.Mined == 0), Is.True);
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            var setup = config.BuildMatchSetup(map, catalog);
            Assert.That(game.State.Seed, Is.EqualTo(config.Seed));
            Assert.That(setup.Seats.Length, Is.EqualTo(2));

            using var roots = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(UnitPose));
            using var spawned = roots.ToEntityArray(Allocator.Temp);
            var units = spawned.ToArray();
            var economies = manager.GetBuffer<SeatEconomy>(game.Match).AsNativeArray().ToArray();
            var seats = manager.GetBuffer<SeatState>(game.Match).AsNativeArray().ToArray();
            Assert.That(units.Length, Is.EqualTo(4));
            foreach (var seat in setup.Seats)
            {
                Assert.That(seat.MassStorageCap, Is.Zero);
                Assert.That(seat.EnergyStorageCap, Is.Zero);
                Assert.That(seats.Single(s => s.SeatIndex == seat.SeatIndex).LiveCores, Is.EqualTo(1));
                var economy = economies.Single(s => s.SeatIndex == seat.SeatIndex);
                Assert.That(economy.MassStored, Is.EqualTo(210));
                Assert.That(economy.MassStorageCap, Is.EqualTo(210));
                Assert.That(economy.EnergyStored, Is.EqualTo(720));
                Assert.That(economy.EnergyStorageCap, Is.EqualTo(720));

                var owned = units.Where(u => manager.GetComponentData<UnitSeatTeam>(u).SeatIndex == seat.SeatIndex).ToArray();
                Assert.That(owned.Length, Is.EqualTo(2));
                var core = owned.Single(u => manager.GetComponentData<UnitIdentity>(u).IsCommandCore);
                var engineer = owned.Single(u => manager.GetComponentData<UnitIdentity>(u).UnitId == 106);
                var baseId = manager.GetComponentData<UnitIdentity>(core);
                Assert.That(baseId.UnitId, Is.EqualTo(175));
                Assert.That(baseId.IsStructure, Is.True);
                Assert.That(baseId.Tier, Is.EqualTo(TechTier.T1));
                Assert.That(manager.GetComponentData<AtlasBuilding>(core).IsSite, Is.False);
                var worker = manager.GetComponentData<UnitIdentity>(engineer);
                Assert.That(worker.IsAmphibious, Is.True);
                Assert.That(worker.Tier, Is.EqualTo(TechTier.T1));
                Assert.That(manager.HasComponent<WorkAssignment>(engineer), Is.True);
                var position = manager.GetComponentData<UnitPose>(core).Position;
                var footprint = BuildingGrid.At(baseId.UnitId, position, map.CellSize);
                Assert.That(footprint.Side, Is.EqualTo(5));
                foreach (var deposit in map.MassDeposits)
                    Assert.That(footprint.Contains(deposit * 3 + 1), Is.False);
                var workerPosition = manager.GetComponentData<UnitPose>(engineer).Position;
                var radius = catalog.Value.GetByIndex(worker.CatalogIndex).ChassisRadius;
                Assert.That(footprint.Intersects(workerPosition, radius, map.CellSize), Is.False);
            }
        }
    }
}

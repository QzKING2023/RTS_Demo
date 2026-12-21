using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class AtlasFormalRosterTests
    {
        const string CatalogPath = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";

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

            // 分册列的是每件产品需要完成的工作量，不能以工厂生产秒数代替。
            Check(CombatDomain.Land, false,
                (111, 1, 120, 400, 20), (113, 1, 60, 200, 10), (123, 1, 150, 500, 25),
                (124, 1, 90, 300, 15), (102, 2, 600, 2160, 180), (115, 2, 750, 2700, 225),
                (116, 2, 450, 1620, 135), (118, 3, 2160, 7200, 1200), (125, 3, 2160, 7200, 1200),
                (126, 3, 2700, 9000, 1500), (127, 3, 1620, 5400, 900),
                (106, 1, 35, 120, 6), (168, 2, 200, 720, 60), (169, 3, 720, 2400, 400),
                (122, 4, 43200, 144000, 24000));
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
                (107, 1, 36, 120, 6), (108, 1, 90, 300, 15), (109, 1, 35, 120, 6),
                (170, 2, 210, 720, 36), (171, 3, 720, 2430, 120), (172, 1, 30, 100, 5),
                (173, 1, 30, 100, 5), (174, 3, 480, 1620, 80), (175, 1, 360, 1200, 60),
                (145, 1, 120, 400, 20), (146, 2, 600, 2160, 90), (147, 3, 2160, 7200, 450),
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
                }, Throws.InvalidOperationException.With.Message.Contains("106"));
            }
            finally
            {
                authored.Definitions = definitions;
                UnitVisualTestWorld.DestroyCatalog(authored);
            }
        }
    }
}

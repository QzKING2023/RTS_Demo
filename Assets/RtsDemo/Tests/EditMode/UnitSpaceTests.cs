using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class UnitSpaceTests
    {
        [Test]
        public void PublishedSpaceTableMatchesEveryBakedDefault()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            using var blob = UnitCatalogBlob.Create(catalog, Allocator.Persistent);
            Assert.That(blob.Value.Count, Is.EqualTo(98));
            var rows = new List<string>
            {
                "UnitId,DisplayName,Domain,Band,ChassisRadius,BodyHeight,ClearanceAbove,ClearanceBelow,ExcludedTargetBands"
            };
            foreach (var id in catalog.Definitions.Select(unit => unit.UnitId).OrderBy(id => id))
            {
                Assert.That(blob.Value.TryGetById(id, out var unit), Is.True, $"Unit {id}");
                var space = unit.Space;
                rows.Add(FormattableString.Invariant(
                    $"{id},{unit.DisplayName},{unit.Identity.Domain},{space.Band},{unit.ChassisRadius:R},{space.BodyHeight:R},{space.ClearanceAbove:R},{space.ClearanceBelow:R},{space.ExcludedTargetBands}"));
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllLines("Logs/unit-space.csv", rows);
            CollectionAssert.AreEqual(File.ReadAllLines("docs/unit-space-v2.csv"), rows);
        }

        [Test]
        public void DoublingPresentationScalePreservesOpeningPositionsDimensionsAndEvents()
        {
            var material = new Material(Shader.Find(SpectatorBootstrap.UnitShaderName));
            try
            {
                using var meshes = new UnitMeshLibrary(material);
                var normal = Play(1, out float original);
                var enlarged = Play(2, out float resized);
                Assert.That(original, Is.Positive);
                Assert.That(resized, Is.EqualTo(original * 2));
                Assert.That(TickDigest.FirstDifference(normal, enlarged), Is.Null);

                List<TickDigest> Play(float scale, out float displayScale)
                {
                    using var game = new SpectatorEntryFixture(MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42));
                    var manager = game.Manager;
                    using var query = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
                    var catalog = query.GetSingleton<UnitCatalogSingleton>().Catalog;
                    using var roots = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitPose));
                    using var units = roots.ToEntityArray(Allocator.Temp);
                    var unit = units[0];
                    var index = manager.GetComponentData<UnitIdentity>(unit).CatalogIndex;
                    var before = catalog.Value.GetByIndex(index);
                    UnitPresentationSpawner.Attach(manager, unit, before, meshes);
                    manager.SetComponentData(unit, new UnitVisualState { VisualScale = scale });
                    var world = manager.World;
                    world.CreateSystem(typeof(UnitVisualSystem)).Update(world.Unmanaged);
                    var layer = manager.GetComponentData<UnitLayerLinks>(unit).ChassisEntity;
                    displayScale = manager.GetComponentData<LocalTransform>(layer).Scale;
                    var trace = new List<TickDigest> { TickDigest.Capture(manager, game.Match) };
                    for (int i = 0; i < 90; i++)
                    {
                        game.Step();
                        trace.Add(TickDigest.Capture(manager, game.Match));
                    }
                    var after = catalog.Value.GetByIndex(index);
                    Assert.That(after.Space, Is.EqualTo(before.Space));
                    Assert.That(after.ChassisRadius, Is.EqualTo(before.ChassisRadius));
                    return trace;
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(material); }
        }

        [Test]
        public void RepeatedSyncPreservesAuthoredSpaceByIdAfterReload()
        {
            string path = $"Assets/UnitSpace-{Guid.NewGuid():N}.asset";
            try
            {
                SpectatorSceneSetup.SyncDefaultCatalogAtPath(path);
                var saved = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(path);
                var edited = saved.Definitions.Single(u => u.UnitId == 104);
                var space = new UnitSpace
                {
                    Band = HeightBand.Deep, BodyHeight = .72f, ClearanceAbove = .17f, ClearanceBelow = .24f,
                    ExcludedTargetBands = HeightBandMask.Deep | HeightBandMask.Shallow
                };
                edited.Chassis.ChassisRadius = .81f;
                edited.Space = space;
                EditorUtility.SetDirty(edited);
                Array.Reverse(saved.Definitions);
                EditorUtility.SetDirty(saved);
                AssetDatabase.SaveAssets();
                SpectatorSceneSetup.SyncDefaultCatalogAtPath(path);
                SpectatorSceneSetup.SyncDefaultCatalogAtPath(path);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                var loaded = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(path);
                using var blob = UnitCatalogBlob.Create(loaded, Allocator.Persistent);
                Assert.That(blob.Value.TryGetById(104, out var baked), Is.True);
                Assert.That(baked.ChassisRadius, Is.EqualTo(.81f));
                Assert.That(baked.Space, Is.EqualTo(space));
                AssertEntryParity(loaded);
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }

        static void AssertEntryParity(UnitCatalogAsset loaded)
        {
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42);
            var trace = new List<TickDigest>();
            using var spectator = new SpectatorEntryFixture(config, loaded);
            CheckSpace(spectator.Manager);
            for (int i = 0; i < 60; i++)
            {
                spectator.Step();
                trace.Add(TickDigest.Capture(spectator.Manager, spectator.Match));
            }
            using var batch = BatchMatchRunner.Start(new BatchMatchRequest(config, 1), $"Temp/{Guid.NewGuid():N}.json", loaded);
            var actual = new List<TickDigest>();
            batch.TickCompleted += (manager, match) =>
            {
                if (actual.Count == 0) CheckSpace(manager);
                actual.Add(TickDigest.Capture(manager, match));
            };
            batch.Advance(trace.Count);
            Assert.That(batch.Error, Is.Null);
            Assert.That(TickDigest.FirstDifference(trace, actual), Is.Null);

            void CheckSpace(EntityManager manager)
            {
                using var query = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
                var catalog = query.GetSingleton<UnitCatalogSingleton>().Catalog;
                Assert.That(catalog.Value.Count, Is.EqualTo(loaded.Definitions.Length));
                foreach (var unit in loaded.Definitions)
                {
                    Assert.That(catalog.Value.TryGetById(unit.UnitId, out var baked), Is.True);
                    Assert.That(baked.ChassisRadius, Is.EqualTo(unit.Chassis.ChassisRadius), $"Unit {unit.UnitId}");
                    Assert.That(baked.Space, Is.EqualTo(unit.Space), $"Unit {unit.UnitId}");
                }
            }
        }

        [TestCase("ClearanceAbove")]
        [TestCase("ClearanceBelow")]
        public void MissingClearanceIsDistinctFromExplicitZero(string field)
        {
            const string source = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";
            string path = $"Assets/UnitSpace-{Guid.NewGuid():N}.asset";
            try
            {
                File.WriteAllLines(path, File.ReadAllLines(source).Where(line => !line.Contains(field + ":")));
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var damaged = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(path);
                Assert.That(() =>
                {
                    using var unexpected = UnitCatalogBlob.Create(damaged, Allocator.Persistent);
                }, Throws.ArgumentException.With.Message.Contains("Unit 102").And.Message.Contains(field));
            }
            finally { AssetDatabase.DeleteAsset(path); }
        }


        [TestCase(104, "BodyHeight", 0f)]
        [TestCase(104, "BodyHeight", float.NaN)]
        [TestCase(201, "ChassisRadius", float.PositiveInfinity)]
        [TestCase(104, "ClearanceAbove", -1f)]
        [TestCase(309, "ClearanceAbove", float.NaN)]
        [TestCase(104, "ClearanceBelow", float.NegativeInfinity)]
        [TestCase(105, "ClearanceBelow", -.01f)]
        [TestCase(105, "Band", (float)HeightBand.Shallow)]
        [TestCase(104, "Band", (float)HeightBand.HighAir)]
        [TestCase(175, "Band", (float)HeightBand.SeaSurface)]
        [TestCase(114, "Band", (float)HeightBand.Ground)]
        [TestCase(108, "Band", (float)HeightBand.Unspecified)]
        [TestCase(105, "ExcludedTargetBands", 128f)]
        public void InvalidSpaceIdentifiesIdAndField(int id, string field, float value)
        {
            Assert.That(() =>
            {
                using var unexpected = UnitCatalogAndVisualTests.BakeCatalog(unit =>
                {
                    if (unit.UnitId != id) return;
                    switch (field)
                    {
                        case "ChassisRadius": unit.Chassis.ChassisRadius = value; break;
                        case "BodyHeight": unit.Space.BodyHeight = value; break;
                        case "ClearanceAbove": unit.Space.ClearanceAbove = value; break;
                        case "ClearanceBelow": unit.Space.ClearanceBelow = value; break;
                        case "Band": unit.Space.Band = (HeightBand)value; break;
                        case "ExcludedTargetBands": unit.Space.ExcludedTargetBands = (HeightBandMask)value; break;
                    }
                });
            }, Throws.ArgumentException.With.Message.Contains($"Unit {id}").And.Message.Contains(field));
        }

        [Test]
        public void EveryDefaultIdBakesItsBodyAndBand()
        {
            var roster = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                using var blob = UnitCatalogBlob.Create(roster, Allocator.Persistent);
                Assert.That(blob.Value.Count, Is.EqualTo(98));
                foreach (var unit in roster.Definitions)
                {
                    var expected = unit.UnitId switch
                    {
                        105 or 128 or 129 or 130 or 132 or 133 or 135 or 136 or 138 or 139 or 140 or 141 or 309 => HeightBand.LowAir,
                        121 or 131 or 134 or 137 or 205 or 305 => HeightBand.HighAir,
                        104 or 304 => HeightBand.Shallow,
                        120 or 204 or 310 => HeightBand.Deep,
                        _ => unit.Domain == CombatDomain.Land ? HeightBand.Ground : HeightBand.SeaSurface
                    };
                    Assert.That(blob.Value.TryGetById(unit.UnitId, out var baked), Is.True);
                    Assert.That(baked.Space.Band, Is.EqualTo(expected), $"Unit {unit.UnitId}");
                    Assert.That(baked.Space.HalfHeight, Is.Positive, $"Unit {unit.UnitId}");
                    Assert.That(baked.Space, Is.EqualTo(unit.Space), $"Unit {unit.UnitId}");
                }
                int[] Ids(CombatDomain domain) => roster.Definitions.Where(u => u.Domain == domain)
                    .Select(u => (int)u.UnitId).ToArray();
                CollectionAssert.AreEquivalent(new[] { 105, 121, 128, 129, 130, 131, 132, 133, 134, 135, 136,
                    137, 138, 139, 140, 141, 205, 305, 309 }, Ids(CombatDomain.Air));
                CollectionAssert.AreEquivalent(new[] { 104, 120, 204, 304, 310 }, Ids(CombatDomain.Submerged));
                int[] Sources(CombatDomainMask mask) => roster.Definitions.Where(u =>
                    u.Weapon.Mode != WeaponMode.None && (u.Weapon.TargetDomains & mask) != 0)
                    .Select(u => (int)u.UnitId).ToArray();
                CollectionAssert.AreEquivalent(new[] { 116, 105, 205, 309 }, Sources(CombatDomainMask.Air));
                CollectionAssert.AreEquivalent(new[] { 117, 104, 120, 204, 310 }, Sources(CombatDomainMask.Submerged));
            }
            finally { UnitVisualTestWorld.DestroyCatalog(roster); }
        }
    }
}

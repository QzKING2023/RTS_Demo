using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using static RtsDemo.Core.CombatDomain;
using static RtsDemo.Core.TacticalRole;
using static RtsDemo.Core.TechTier;

namespace RtsDemo.Tests
{
    public class AmalgamPresentationTests
    {
        [Test]
        public void RosterAndCatalogSyncMatchesExactMatrixAndBakesInIdOrder()
        {
            (ushort Id, string Name, CombatDomain Domain, TacticalRole Role, TechTier Tier)[] expected =
            {
                (301, "Mother-Mass", Land, DirectFrontline, Experimental),
                (302, "Burrower", Land, MobileRaid, T1),
                (303, "Breaker", SeaSurface, HeavyBreacher, T3),
                (304, "Feelers", Submerged, ReconSensor, T2),
                (305, "Sporewing", Air, IndirectArtillery, T3),
                (307, "Siphon Cyst", Land, DirectFrontline, T1),
                (309, "Skysnare", Air, AAInterceptor, T1),
                (310, "Deepmaw", Submerged, AntiSub, T2),
                (311, "Lobe Guard", Land, DirectFrontline, T1),
                (312, "Bloom Titan", Land, HeavyBreacher, Experimental)
            };
            var factory = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                var roster = factory.Definitions.Where(a => a.Faction == Faction.Amalgam).OrderBy(a => a.UnitId).ToArray();
                Assert.That(roster.Select(a => (a.UnitId, a.DisplayName, a.Domain, a.Role, a.Tier)), Is.EqualTo(expected));
                Assert.That(roster.Select(a => a.Domain).Distinct(), Is.EquivalentTo(Enum.GetValues(typeof(CombatDomain))));
                Assert.That(roster.Select(a => a.Role).Distinct(), Is.EquivalentTo(Enum.GetValues(typeof(TacticalRole))));
                Assert.That(roster.Select(a => a.Tier).Distinct(), Is.EquivalentTo(Enum.GetValues(typeof(TechTier))));
                Assert.That(roster.Single(a => a.UnitId == 312).Chassis.IsCommandCore, Is.False);

                foreach (var unit in roster)
                {
                    Assert.That(unit.Combat.EnergyCost, Is.Zero, unit.DisplayName);
                    Assert.That(unit.Economy.EnergyGeneration, Is.Zero, unit.DisplayName);
                    Assert.That(unit.Economy.EnergyStorage, Is.Zero, unit.DisplayName);
                    Assert.That(unit.Economy.EnergyUpkeep, Is.Zero, unit.DisplayName);
                    Assert.That(unit.Weapon.EnergyPerShot, Is.Zero, unit.DisplayName);
                    if (unit.Weapon.Mode == WeaponMode.None) continue;
                    if (unit.Role == AAInterceptor)
                    {
                        Assert.That(unit.Weapon.TargetDomains, Is.EqualTo(CombatDomainMask.Air));
                        Assert.That(unit.Weapon.Gravity, Is.Zero);
                    }
                    else if (unit.Role == AntiSub)
                    {
                        Assert.That(unit.Weapon.TargetDomains,
                            Is.EqualTo(CombatDomainMask.SeaSurface | CombatDomainMask.Submerged));
                        Assert.That(unit.Weapon.Waterborne, Is.True);
                        Assert.That(unit.Weapon.Gravity, Is.Zero);
                    }
                    else
                    {
                        Assert.That(unit.Weapon.TargetDomains,
                            Is.EqualTo(CombatDomainMask.Land | CombatDomainMask.SeaSurface));
                        Assert.That(unit.Weapon.Gravity, Is.GreaterThan(0), unit.DisplayName);
                    }
                }

                using var original = UnitCatalogBlob.Create(factory, Allocator.Persistent);
                Array.Reverse(factory.Definitions);
                using var reversed = UnitCatalogBlob.Create(factory, Allocator.Persistent);
                AssertCatalogsEqual(original, reversed);
            }
            finally { UnitVisualTestWorld.DestroyCatalog(factory); }
        }

        [Test]
        public void RosterAndCatalogSyncPreservesBytesAndSubassetIds()
        {
            const string path = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";
            SpectatorSceneSetup.SyncDefaultCatalog();
            byte[] bytes = File.ReadAllBytes(path);
            long[] ids = SubassetIds(path);
            SpectatorSceneSetup.SyncDefaultCatalog();
            Assert.That(File.ReadAllBytes(path), Is.EqualTo(bytes));
            Assert.That(SubassetIds(path), Is.EqualTo(ids));

            var loaded = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(path);
            var factory = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                using var disk = UnitCatalogBlob.Create(loaded, Allocator.Persistent);
                using var expected = UnitCatalogBlob.Create(factory, Allocator.Persistent);
                AssertCatalogsEqual(expected, disk);
            }
            finally { UnitVisualTestWorld.DestroyCatalog(factory); }
        }

        [Test]
        public void RosterAndCatalogSyncUsesOrganicChassisAndTurretMeshesWithNuclei()
        {
            using var fixture = new UnitVisualTestWorld();
            foreach (CombatDomain domain in Enum.GetValues(typeof(CombatDomain)))
            foreach (bool core in new[] { false, true })
                AssertOrganicMesh(UnitMeshLibrary.GetChassisIndex(Faction.Amalgam, domain, core), core);

            AssertOrganicMesh(UnitMeshLibrary.GetTurretIndex(Faction.Amalgam), false);

            void AssertOrganicMesh(int index, bool core)
            {
                var info = MaterialMeshInfo.FromRenderMeshArrayIndices(UnitMeshLibrary.MaterialIndex, index);
                var mesh = fixture.MeshLibrary.RenderMeshes.GetMesh(info);
                var colors = mesh.colors32;
                var vertices = mesh.vertices.Select(v => new Vector2(v.x, v.z)).ToArray();
                var triangles = mesh.triangles;
                var ink = Palette.GetColor(PaletteToken.UnitInkOutline);
                var nucleus = Palette.GetColor(PaletteToken.AmalgamNucleus);
                var template = UnitMeshLibrary.GetFactionSilhouetteContour(Faction.Amalgam, core);
                var outline = template.Select(OuterInkPoint).ToArray();
                float scale = outline[0].magnitude / template[0].magnitude;
                for (int i = 0; i < outline.Length; i++)
                {
                    var point = outline[i];
                    Assert.That(point.x, Is.EqualTo(template[i].x * scale).Within(.00001f), mesh.name);
                    Assert.That(point.y, Is.EqualTo(template[i].y * scale).Within(.00001f), mesh.name);
                    float angle = Vector2.Angle(outline[(i + outline.Length - 1) % outline.Length] - point,
                        outline[(i + 1) % outline.Length] - point);
                    Assert.That(angle, Is.GreaterThan(135f).And.LessThan(180f), mesh.name);
                }
                var nucleusVertices = vertices.Where((_, i) => colors[i].Equals(nucleus)).Distinct().ToArray();
                Assert.That(nucleusVertices.Length, Is.GreaterThanOrEqualTo(template.Length), mesh.name);
                Assert.That(nucleusVertices.Max(v => v.magnitude),
                    Is.LessThan(outline.Min(v => v.magnitude)), mesh.name);

                // The lobes are concave. Sample the farthest ink edge along each ray in
                // plan view, independent of shared vertices, side walls or triangle order.
                Vector2 OuterInkPoint(Vector2 ray)
                {
                    float farthest = 0;
                    for (int i = 0; i < triangles.Length; i += 3)
                    for (int j = 0; j < 3; j++)
                    {
                        int a = triangles[i + j], b = triangles[i + (j + 1) % 3];
                        if (!colors[a].Equals(ink) || !colors[b].Equals(ink)) continue;
                        Vector2 start = vertices[a], edge = vertices[b] - start;
                        float determinant = Cross(ray, edge);
                        if (Mathf.Abs(determinant) < 1e-7f) continue;
                        float t = Cross(start, ray) / determinant;
                        if (t >= -1e-5f && t <= 1.00001f)
                            farthest = Mathf.Max(farthest, Cross(start, edge) / determinant);
                    }
                    Assert.That(farthest, Is.Positive, mesh.name);
                    return farthest * ray;
                }

                static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
            }
        }

        [Test]
        public void AmalgamVisualsAndOverlayAuditChecksBreathingAndVisualSystemAllocations()
        {
            using var fixture = new UnitVisualTestWorld();
            var manager = fixture.Manager;
            var unit = fixture.Spawn(301, 0, default, 0);
            var mother = new MotherMassState { CurrentMass = 140, CurrentTier = T1, PeakTier = Experimental };
            manager.AddComponentData(unit, mother);
            var chassis = manager.GetComponentData<UnitLayerLinks>(unit).ChassisEntity;
            float stationary = fixture.GetDefinition(301).ChassisRadius * .5f;
            fixture.SetElapsedSeconds(0);
            fixture.Update();
            Assert.That(manager.GetComponentData<LocalTransform>(chassis).Scale, Is.EqualTo(stationary).Within(.00001f));
            fixture.SetElapsedSeconds(1d / (4 * 2.4));
            fixture.Update();
            Assert.That(manager.GetComponentData<LocalTransform>(chassis).Scale,
                Is.EqualTo(stationary * 1.03f).Within(.00001f));
            fixture.SetElapsedSeconds(3d / (4 * 2.4));
            fixture.Update();
            Assert.That(manager.GetComponentData<LocalTransform>(chassis).Scale,
                Is.EqualTo(stationary * .97f).Within(.00001f));

            for (int i = 0; i < 32; i++) fixture.Update();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 64; i++) fixture.Update();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.Zero);
        }

        [Test]
        public void AmalgamVisualsAndOverlayAuditChecksIntelZoomFeedingAndImmediateDeath()
        {
            using var fixture = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 2, 3, 301, troops: 0),
                CombatTestWorld.Seat(4, 13, 3, troops: 0)
            }, configure: asset => { asset.Combat.MoveSpeed = 0; asset.Weapon.Mode = WeaponMode.None; },
                deposits: new[] { new int2(5, 3) });
            var manager = fixture.Manager;
            var mother = fixture.Units[0];
            var zoom = manager.CreateEntity(typeof(StrategicZoomSingleton));
            var observer = manager.CreateEntity(typeof(IntelObserverSingleton));
            const uint motherId = 1;

            manager.GetBuffer<AmalgamFissionCommand>(fixture.Match).Add(new AmalgamFissionCommand
                { MotherSimId = motherId, Sequence = 1, UnitId = 307, SpawnCell = new int2(5, 3) });
            fixture.Step();
            uint cystId = fixture.State.NextSimId;
            var cyst = fixture.Find(cystId);
            Assert.That(manager.HasComponent<SiphonCystState>(cyst), Is.True);

            var wreck = manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(UnitIdentity), typeof(Wreckage));
            manager.SetComponentData(wreck, new SimId { Value = 500 });
            manager.SetComponentData(wreck, fixture.Pose(0));
            manager.SetComponentData(wreck, manager.GetComponentData<UnitIdentity>(mother));
            manager.SetComponentData(wreck, new Wreckage { MassValue = 20 });
            manager.SetComponentData(mother, new Health { Current = 300 });
            fixture.Step();
            Assert.That(manager.Exists(wreck), Is.False);
            var fed = manager.GetComponentData<MotherMassState>(mother);
            Assert.That(fed.LastFedTick, Is.EqualTo(fixture.State.Tick));
            Assert.That(fed.IsDegenerated, Is.True);

            var cameraObject = new GameObject("Amalgam overlay camera");
            var material = new Material(Shader.Find(SpectatorBootstrap.UnitShaderName));
            using var meshes = new EconomyVisualMeshLibrary(material);
            var overlay = manager.World.GetOrCreateSystemManaged<AmalgamOverlaySystem>();
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 20;
                overlay.Bind(fixture.Match, meshes, camera);

                manager.SetComponentData(observer, new IntelObserverSingleton { TeamIndex = 1 });
                SetZoom(.43f);
                overlay.Update();
                Assert.That(overlay.TryGetMotherVisual(motherId, out _), Is.False);
                Assert.That(overlay.TryGetBioVeinParent(cystId, out _), Is.False);

                Identify(mother);
                overlay.Update();
                Assert.That(overlay.TryGetMotherVisual(motherId, out var state), Is.True);
                Assert.That(state.FeedingParticlesVisible, Is.True);
                Assert.That(overlay.TryGetBioVeinParent(cystId, out _), Is.False);

                Identify(cyst);
                foreach (float percent in new[] { .41f, .42f, .43f })
                {
                    SetZoom(percent);
                    overlay.Update();
                    Assert.That(overlay.TryGetMotherVisual(motherId, out state), Is.True);
                    Assert.That(state.RimRadius, Is.EqualTo(MotherMassRules.Radius(fed.CurrentMass)).Within(.00001f));
                    Assert.That(state.BadgeVisible, Is.EqualTo(percent > .42f));
                    Assert.That(overlay.TryGetBioVeinParent(cystId, out uint parent), Is.True);
                    Assert.That(parent, Is.EqualTo(motherId));
                }

                for (int i = 0; i < 32; i++) overlay.Update();
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 64; i++) overlay.Update();
                long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.That(allocated, Is.Zero);

                manager.SetComponentData(observer, new IntelObserverSingleton { TeamIndex = 0 });
                fixture.Step(15);
                overlay.Update();
                Assert.That(overlay.TryGetMotherVisual(motherId, out state), Is.True);
                Assert.That(state.FeedingParticlesVisible, Is.True);
                fixture.Step();
                overlay.Update();
                Assert.That(overlay.TryGetMotherVisual(motherId, out state), Is.True);
                Assert.That(state.FeedingParticlesVisible, Is.False);

                fixture.Kill(0);
                overlay.Update();
                Assert.That(overlay.TryGetMotherVisual(motherId, out _), Is.False);
                Assert.That(overlay.TryGetBioVeinParent(cystId, out _), Is.False);
            }
            finally
            {
                overlay.Bind(Entity.Null, null, null);
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(material);
            }

            void Identify(Entity unit) => manager.SetComponentData(unit, new TeamIntel
                { Team1 = new IntelEcho { Mask = IntelMask.Optical } });

            void SetZoom(float percent) => manager.SetComponentData(zoom, new StrategicZoomSingleton
            {
                ZoomPercent = percent, OrthographicSize = 20,
                DiegeticBadgesVisible = StrategicZoomMath.ComputeWeights(percent).DiegeticBadgesVisible ? (byte)1 : (byte)0
            });
        }

        [Test]
        public void AmalgamVisualsAndOverlayAuditUsesPaletteDangerColorAndPassesBattlefieldAudit()
        {
            var danger = Palette.GetColor(PaletteToken.AlertDanger);
            Assert.That((danger.r, danger.g, danger.b, danger.a), Is.EqualTo(((byte)255, (byte)42, (byte)85, (byte)255)));
            Assert.That(BattlefieldAudit.Validate(), Is.Empty);
        }

        private static void AssertCatalogsEqual(BlobAssetReference<UnitCatalogBlob> expected,
            BlobAssetReference<UnitCatalogBlob> actual)
        {
            Assert.That(actual.Value.Count, Is.EqualTo(expected.Value.Count));
            for (int i = 0; i < expected.Value.Count; i++)
                Assert.That(actual.Value.GetByIndex(i), Is.EqualTo(expected.Value.GetByIndex(i)));
        }

        private static long[] SubassetIds(string path) =>
            AssetDatabase.LoadAllAssetsAtPath(path).OfType<UnitDefinitionAsset>().OrderBy(asset => asset.UnitId)
                .Select(asset =>
                {
                    Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(asset, out string _, out long local), Is.True);
                    return local;
                }).ToArray();
    }
}

using System;
using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests
{
    public class UnitCatalogAndVisualTests
    {
        internal static BlobAssetReference<UnitCatalogBlob> BakeCatalog(Action<UnitDefinitionAsset> configure = null)
        {
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                foreach (var definition in asset.Definitions) configure?.Invoke(definition);
                return UnitCatalogBlob.Create(asset, Allocator.Persistent);
            }
            finally { UnitVisualTestWorld.DestroyCatalog(asset); }
        }

        [Test]
        public void RoleIndicesFollowBakedMetadataAndReportAbsentRoles()
        {
            using var catalog = BakeCatalog(asset =>
            {
                if (asset.UnitId == 101) asset.Chassis.IsCommandCore = false;
                if (asset.UnitId == 301) asset.UnitId = 901;
                if (asset.UnitId == 211) asset.UnitId = 812;
            });
            Assert.That(catalog.Value.TryGetCommandCore(Faction.Atlas, out _), Is.False);
            Assert.That(catalog.Value.TryGetSubCore(Faction.Amalgam, out _), Is.False);
            Assert.That(catalog.Value.TryGetCommandCore(Faction.Amalgam, out var mother), Is.True);
            Assert.That(mother.Identity.IsMotherMass, Is.True);
            Assert.That(mother.Identity.UnitId, Is.EqualTo(901));
            Assert.That(catalog.Value.TryGetSubCore(Faction.Lattice, out var subCore), Is.True);
            Assert.That(subCore.Identity.UnitId, Is.EqualTo(812));
        }

        [Test]
        public void CatalogBakesUnmanagedDataInStableIdOrder()
        {
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                using var original = UnitCatalogBlob.Create(asset, Allocator.Persistent);
                Array.Reverse(asset.Definitions);
                var reversed = UnitCatalogBlob.Create(asset, Allocator.Persistent);
                try
                {
                    AssertUnmanaged<UnitCatalogBlob>();
                    AssertUnmanaged<UnitDefinitionBlob>();
                    ref var catalog = ref reversed.Value;
                    Assert.That(catalog.Count, Is.EqualTo(asset.Definitions.Length));
                    var factions = new HashSet<Faction>();
                    var domains = new HashSet<CombatDomain>();
                    var roles = new HashSet<TacticalRole>();
                    var tiers = new HashSet<TechTier>();
                    var cores = new Dictionary<Faction, string>();
                    for (int i = 0; i < catalog.Count; i++)
                    {
                        var definition = catalog.GetByIndex(i);
                        var identity = definition.Identity;
                        var authored = Array.Find(asset.Definitions, entry => entry.UnitId == identity.UnitId);
                        Assert.That(identity.CatalogIndex, Is.EqualTo(i));
                        Assert.That(original.Value.GetByIndex(i).Identity.UnitId, Is.EqualTo(identity.UnitId));
                        if (i > 0)
                            Assert.That(identity.UnitId, Is.GreaterThan(catalog.GetByIndex(i - 1).Identity.UnitId));
                        Assert.That(catalog.TryGetById(identity.UnitId, out var byId), Is.True);
                        Assert.That(byId.DisplayName.ToString(), Is.EqualTo(authored.DisplayName));
                        Assert.That(byId.ChassisRadius, Is.EqualTo(authored.Chassis.ChassisRadius));
                        Assert.That(byId.Combat, Is.EqualTo(authored.Combat));
                        Assert.That(identity.HasTurret, Is.EqualTo(authored.Turret.HasTurret));
                        Assert.That(identity.IsCommandCore, Is.EqualTo(authored.Chassis.IsCommandCore));
                        factions.Add(identity.Faction);
                        domains.Add(identity.Domain);
                        roles.Add(identity.Role);
                        tiers.Add(identity.Tier);
                        if (identity.IsCommandCore)
                            cores.Add(identity.Faction, definition.DisplayName.ToString());
                    }
                    Assert.That(catalog.TryGetById(ushort.MaxValue, out _), Is.False);
                    Assert.That(factions, Is.EquivalentTo(Enum.GetValues(typeof(Faction))));
                    Assert.That(domains, Is.EquivalentTo(Enum.GetValues(typeof(CombatDomain))));
                    Assert.That(roles, Is.EquivalentTo(Enum.GetValues(typeof(TacticalRole))));
                    Assert.That(tiers, Is.EquivalentTo(Enum.GetValues(typeof(TechTier))));
                    Assert.That(cores[Faction.Atlas], Is.EqualTo("Commander"));
                    Assert.That(cores[Faction.Lattice], Is.EqualTo("Prime Core"));
                    Assert.That(cores[Faction.Amalgam], Is.EqualTo("Mother-Mass"));
                }
                finally
                {
                    reversed.Dispose();
                }
                Assert.That(reversed.IsCreated, Is.False);
            }
            finally
            {
                UnitVisualTestWorld.DestroyCatalog(asset);
            }
        }

        [TestCase("duplicate", "Duplicate unit ID")]
        [TestCase("missing definition", "Missing unit definition")]
        [TestCase("missing name", "identity")]
        [TestCase("invalid tier", "identity")]
        [TestCase("invalid radius", "Unit 101 has invalid ChassisRadius")]
        [TestCase("invalid stats", "combat")]
        [TestCase("empty catalog", "contain definitions")]
        public void InvalidCatalogIsRejected(string invalidInput, string error)
        {
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            var definitions = (UnitDefinitionAsset[])asset.Definitions.Clone();
            try
            {
                switch (invalidInput)
                {
                    case "duplicate": definitions[1].UnitId = definitions[0].UnitId; break;
                    case "missing definition": asset.Definitions[0] = null; break;
                    case "missing name": definitions[0].DisplayName = ""; break;
                    case "invalid tier": definitions[0].Tier = default; break;
                    case "invalid radius": definitions[0].Chassis.ChassisRadius = 0f; break;
                    case "invalid stats": definitions[0].Combat.MaxHealth = float.NaN; break;
                    case "empty catalog": asset.Definitions = Array.Empty<UnitDefinitionAsset>(); break;
                }
                Assert.That(() =>
                {
                    using var unexpected = UnitCatalogBlob.Create(asset, Allocator.Persistent);
                }, Throws.ArgumentException.With.Message.Contains(error));
            }
            finally
            {
                asset.Definitions = definitions;
                UnitVisualTestWorld.DestroyCatalog(asset);
            }
        }

        [TestCase(102, CombatDomain.Land, 3, true)]
        [TestCase(103, CombatDomain.SeaSurface, 3, true)]
        [TestCase(104, CombatDomain.Submerged, 0, false)]
        [TestCase(120, CombatDomain.Submerged, 0, false)]
        [TestCase(205, CombatDomain.Air, 14, true)]
        public void SpawnAndUpdateApplyLayerMeshAndDomainRules(int id, CombatDomain domain, int offset, bool hasTurret)
        {
            using var fixture = new UnitVisualTestWorld();
            var manager = fixture.Manager;
            var pose = new UnitPose { Position = new float2(18, 12), Elevation = 3, HeadingRadians = .4f };
            var unit = fixture.Spawn((ushort)id, 3, pose, .9f);
            fixture.Update();

            var definition = fixture.GetDefinition((ushort)id);
            var identity = manager.GetComponentData<UnitIdentity>(unit);
            Assert.That(identity.Domain, Is.EqualTo(domain));
            var layers = manager.GetComponentData<UnitLayerLinks>(unit);
            AssertLayer(fixture, unit, layers.ShadowEntity, UnitLayerKind.Shadow, UnitMeshLibrary.GetShadowIndex(identity.Faction));
            var chassis = AssertLayer(fixture, unit, layers.ChassisEntity, UnitLayerKind.Chassis,
                UnitMeshLibrary.GetChassisIndex(identity.Faction, domain, identity.IsCommandCore));
            var shape = TacticalIconClassifier.Classify(domain, identity.Role, identity.IsCommandCore);
            AssertLayer(fixture, unit, layers.IconEntity, UnitLayerKind.TacticalIcon,
                UnitMeshLibrary.GetTacticalIconIndex(shape, identity.Tier, identity.Faction));
            Assert.That(chassis.colors32, Does.Contain(Palette.GetColor(PaletteToken.UnitInkOutline)));

            var shadow = manager.GetComponentData<LocalTransform>(layers.ShadowEntity);
            var body = manager.GetComponentData<LocalTransform>(layers.ChassisEntity);
            var icon = manager.GetComponentData<LocalTransform>(layers.IconEntity);
            bool submerged = domain == CombatDomain.Submerged;
            Assert.That(Alpha(manager, layers.ShadowEntity), Is.EqualTo(submerged ? 0f : .7f).Within(1e-6f));
            Assert.That(Alpha(manager, layers.ChassisEntity), Is.EqualTo(.7f * (submerged ? .58f : 1f)).Within(1e-6f));
            if (!submerged)
            {
                float shift = offset * .06f * definition.ChassisRadius;
                CheckFloat3(shadow.Position, new float3(pose.Position.x + shift, pose.BottomY(definition.Space) + .025f, pose.Position.y - shift));
            }
            CheckFloat3(body.Position, new float3(pose.Position.x, pose.Elevation + .06f, pose.Position.y));
            var rendered = manager.GetComponentData<LocalToWorld>(layers.ChassisEntity).Value;
            float contact = math.transform(rendered, new float3(0, chassis.bounds.min.y, 0)).y;
            Assert.That(contact, Is.EqualTo(pose.BottomY(definition.Space)).Within(1e-4f),
                "A fallback hull seen side-on must extend to its committed lower surface.");
            if (domain == CombatDomain.SeaSurface)
            {
                int wake = Array.IndexOf(chassis.colors32, Palette.GetColor(PaletteToken.SubmergedHydroRing));
                Assert.That(wake, Is.GreaterThanOrEqualTo(0));
                Assert.That(math.transform(rendered, chassis.vertices[wake]).y, Is.EqualTo(contact).Within(.001f),
                    "The stern wake belongs at the waterline.");
            }
            Assert.That(icon.Position.y, Is.GreaterThan(body.Position.y));
            Assert.That(icon.Scale, Is.EqualTo(.45f));
            Assert.That(Alpha(manager, layers.IconEntity), Is.EqualTo(.3f));
            CheckFloat3(math.rotate(icon.Rotation, new float3(1, 0, 0)), new float3(0, 0, -1));
            CheckFloat3(math.rotate(icon.Rotation, new float3(0, 1, 0)), new float3(0, 1, 0));

            if (hasTurret)
            {
                AssertLayer(fixture, unit, layers.TurretEntity, UnitLayerKind.Turret, UnitMeshLibrary.GetTurretIndex(identity.Faction));
                var turret = manager.GetComponentData<LocalTransform>(layers.TurretEntity);
                var expectedPosition = body.Position + math.rotate(body.Rotation, definition.TurretOffset * body.Scale);
                expectedPosition.y = math.max(body.Position.y, expectedPosition.y) + .035f * body.Scale;
                CheckFloat3(turret.Position, expectedPosition);
                Assert.That(Alpha(manager, layers.TurretEntity), Is.EqualTo(Alpha(manager, layers.ChassisEntity)));
            }
            else
                Assert.That(layers.TurretEntity, Is.EqualTo(Entity.Null));

            UnitPresentationSpawner.DestroyUnit(manager, unit);
            foreach (var entity in new[] { unit, layers.ShadowEntity, layers.ChassisEntity, layers.TurretEntity, layers.IconEntity })
                Assert.That(entity == Entity.Null || !manager.Exists(entity), Is.True);
        }

        [Test]
        public void TurretUsesFullWorldYawIndependentlyAndVisualUpdateAllocatesNothingAfterWarmup()
        {
            using var fixture = new UnitVisualTestWorld();
            var manager = fixture.Manager;
            var unit = fixture.Spawn(101, 0, default, 0);
            var links = manager.GetComponentData<UnitLayerLinks>(unit);
            var forward = new float3(0, 0, 1);
            foreach (int degrees in new[] { 0, 90, 180, 270, 359, 360, 361, -1 })
            {
                float heading = math.radians(37 + degrees * .31f);
                manager.SetComponentData(unit, new UnitPose { HeadingRadians = heading });
                manager.SetComponentData(unit, new UnitTurretYaw { WorldYawRadians = math.radians((float)degrees) });
                fixture.Update();
                var body = manager.GetComponentData<LocalTransform>(links.ChassisEntity);
                var turret = manager.GetComponentData<LocalTransform>(links.TurretEntity);
                CheckFloat3(math.rotate(body.Rotation, forward), new float3(math.sin(heading), 0, math.cos(heading)));
                float yaw = math.radians((float)(degrees % 360));
                CheckFloat3(math.rotate(turret.Rotation, forward), new float3(math.sin(yaw), 0, math.cos(yaw)));
            }

            for (int i = 0; i < 32; i++)
                fixture.Update();
            long start = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 32; i++)
                fixture.Update();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - start;
            Assert.That(allocated, Is.Zero);
        }

        private static void AssertUnmanaged<T>() where T : unmanaged { }

        private static float Alpha(EntityManager manager, Entity layer) =>
            manager.GetComponentData<UnitVisualParams>(layer).Value.x;

        private static void CheckFloat3(float3 actual, float3 expected) =>
            Assert.That(math.distance(actual, expected), Is.LessThan(1e-5f));

        private static Mesh AssertLayer(UnitVisualTestWorld fixture, Entity unit, Entity layer, UnitLayerKind kind, int meshIndex)
        {
            var manager = fixture.Manager;
            Assert.That(manager.Exists(layer), Is.True);
            var tag = manager.GetComponentData<UnitLayerTag>(layer);
            Assert.That(tag.OwnerUnit, Is.EqualTo(unit));
            Assert.That(tag.Kind, Is.EqualTo(kind));
            var info = manager.GetComponentData<MaterialMeshInfo>(layer);
            Assert.That(info, Is.EqualTo(UnitMeshLibrary.GetMaterialMeshInfo(meshIndex)));
            var array = manager.GetSharedComponent<RenderMeshArray>(layer);
            Assert.That(array.GetMaterial(info), Is.SameAs(fixture.Material));
            Assert.That(array.GetMesh(info), Is.SameAs(fixture.MeshLibrary.RenderMeshes.GetMesh(info)));
            Assert.That(manager.HasComponent<LocalTransform>(layer), Is.True);
            Assert.That(manager.HasComponent<LocalToWorld>(layer), Is.True);
            Assert.That(manager.HasComponent<UnitVisualParams>(layer), Is.True);
            Assert.That(manager.GetComponentData<UnitSeatColor>(layer).Value, Is.EqualTo(UnitSeatColor.FromSeat(3).Value));
            return array.GetMesh(info);
        }
    }

    internal sealed class UnitVisualTestWorld : IDisposable
    {
        private readonly World world;
        private readonly SystemHandle system;
        private BlobAssetReference<UnitCatalogBlob> blob;
        public Material Material { get; }
        public UnitMeshLibrary MeshLibrary { get; }
        public EntityManager Manager => world.EntityManager;

        public UnitVisualTestWorld()
        {
            var shader = Shader.Find(SpectatorBootstrap.UnitShaderName);
            Assert.That(shader, Is.Not.Null);
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                blob = UnitCatalogBlob.Create(asset, Allocator.Persistent);
            }
            finally
            {
                DestroyCatalog(asset);
            }
            try
            {
                world = new World("Unit visuals EditMode");
                Material = new Material(shader);
                MeshLibrary = new UnitMeshLibrary(Material);
                var catalogEntity = Manager.CreateEntity(typeof(UnitCatalogSingleton));
                Manager.SetComponentData(catalogEntity, new UnitCatalogSingleton { Catalog = blob });
                var zoomEntity = Manager.CreateEntity(typeof(StrategicZoomSingleton));
                Manager.SetComponentData(zoomEntity, new StrategicZoomSingleton
                {
                    World25DAlpha = .7f, TacticalIconAlpha = .3f, IconWorldScale = .45f,
                    CameraRight = new float3(0, 0, -1), CameraUp = new float3(0, 1, 0), CameraForward = new float3(1, 0, 0)
                });
                system = world.CreateSystem(typeof(UnitVisualSystem));
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        public Entity Spawn(ushort id, byte seat, UnitPose pose, float yaw) =>
            UnitPresentationSpawner.SpawnUnit(Manager, ref blob.Value, id, seat, pose, yaw, MeshLibrary);

        public UnitDefinitionBlob GetDefinition(ushort id)
        {
            Assert.That(blob.Value.TryGetById(id, out var definition), Is.True);
            return definition;
        }

        public void SetElapsedSeconds(double seconds) => world.SetTime(new Unity.Core.TimeData(seconds,1f/30));

        public void Update() => system.Update(world.Unmanaged);

        public void Dispose()
        {
            world?.Dispose();
            MeshLibrary?.Dispose();
            Object.DestroyImmediate(Material);
            blob.Dispose();
        }

        public static void DestroyCatalog(UnitCatalogAsset asset)
        {
            foreach (var definition in asset.Definitions)
                Object.DestroyImmediate(definition);
            Object.DestroyImmediate(asset);
        }
    }
}

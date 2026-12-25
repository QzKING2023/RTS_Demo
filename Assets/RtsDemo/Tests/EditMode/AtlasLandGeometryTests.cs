using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasLandGeometryTests
    {
        const float Epsilon = .00002f;

        [Test]
        public void AllAtlasLandDefinitionsMatchTheirRestingModels()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            int count = 0;
            for (int i = 0; i < catalog.Value.Count; i++)
            {
                var def = catalog.Value.GetByIndex(i);
                if (def.Identity.Faction != Faction.Atlas || def.Identity.IsStructure ||
                    def.Identity.Domain != CombatDomain.Land) continue;
                CheckModel(ref catalog.Value, def);
                count++;
            }
            Assert.AreEqual(15, count);
        }

        [TestCase(102)]
        [TestCase(106)]
        [TestCase(111)]
        [TestCase(113)]
        [TestCase(115)]
        [TestCase(116)]
        [TestCase(118)]
        [TestCase(122)]
        [TestCase(123)]
        [TestCase(124)]
        [TestCase(125)]
        [TestCase(126)]
        [TestCase(127)]
        [TestCase(168)]
        [TestCase(169)]
        public void CatalogMatchesRestingModel(int type)
        {
            ushort id = (ushort)type;
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            Assert.IsTrue(catalog.Value.TryGetById(id, out var def));
            CheckModel(ref catalog.Value, def);
        }

        static void CheckModel(ref UnitCatalogBlob catalog, UnitDefinitionBlob def)
        {
            ushort id = def.Identity.UnitId;
            Assert.IsTrue(UnitGeometryCatalog.TryGet(id, out var data));
            var model = Resources.Load<GameObject>($"UnitAppearances/{id}") ??
                Resources.Load<GameObject>($"UnitArtStudies/{id}");
            Assert.AreEqual(id, model.GetComponent<UnitAppearance>().UnitId);
            float scale = model.TryGetComponent<AtlasMobileStudyAppearance>(out var study)
                ? study.StudyRadius : def.ChassisRadius;
            var parts = model.GetComponentsInChildren<Transform>(true);
            Transform Part(string name) => parts.Single(t => t.name == name);
            float3 Point(Transform t) => ((float3)t.position + math.up()) * scale;
            float3 At(string name) => Point(Part(name));
            float3 Mean(string names, int count)
            {
                var group = parts.Where(t => names.Split(' ').Contains(t.name)).ToArray();
                Assert.AreEqual(count, group.Length);
                float3 sum = default;
                foreach (var t in group) sum += Point(t);
                return sum / count;
            }

            var shape = MovementFootprint.For(def);
            Assert.AreEqual(data.Radius, shape.Radius);
            Assert.AreEqual(data.HalfLength, shape.HalfLength);
            Assert.AreEqual(id == 122, CanalDestruction.Staged(id));
            Assert.AreEqual(id == 122 ? DestructionKind.Staged : DestructionKind.Brief, data.Destruction);
            int guns = def.Weapon.Mode == WeaponMode.None ? 0 : 1;
            while (guns > 0 && catalog.GetAdditionalWeapon(def, guns).Mode != WeaponMode.None) guns++;
            Assert.AreEqual(guns, data.MountCount);
            Assert.IsFalse(UnitGeometryCatalog.TryMount(id, guns, false, out _));
            Assert.IsFalse(UnitGeometryCatalog.TryMount(id, -1, false, out _));

            if (id == 122)
            {
                Assert.AreEqual(4, shape.Radius);
                Assert.AreEqual(6.9f, shape.HalfLength);
                Assert.AreEqual(At("Crown").y, data.ObservationY, Epsilon);
                Assert.AreEqual(At("Spire").y, data.TargetHeights.x, Epsilon);
                Assert.AreEqual(6, guns);
                for (int i = 0; i < guns; i++)
                {
                    Assert.IsTrue(UnitGeometryCatalog.TryMount(id, i, false, out var mount));
                    Assert.AreEqual(ColossusMounts.Get(i), mount);
                }
                CheckSupport(1.15f, .45f, new float4(.60f, .75f, .44f, .30f));
                return;
            }

            // 独立使用 Unity 导入的近景网格校验半宽、半长和底面，不把炮管算入履带。
            Bounds BoundsOf(string part)
            {
                var node = Part(part);
                var box = node.GetComponent<MeshFilter>().sharedMesh.bounds;
                box.center = node.TransformPoint(box.center) + Vector3.up;
                return box;
            }
            string[] chassis = id switch
            {
                111 => new[] { "Tracks" },
                113 => new[] { "Fore", "Aft" },
                124 => new[] { "Fore", "Middle", "Aft" },
                118 => new[] { "BootL", "BootR" },
                _ => new[] { "Frame" }
            };
            var footprint = BoundsOf(chassis[0]);
            foreach (var part in chassis) footprint.Encapsulate(BoundsOf(part));
            Assert.AreEqual(0, footprint.min.y, Epsilon);
            float width = Mathf.Max(def.ChassisRadius, scale * Mathf.Max(-footprint.min.x, footprint.max.x));
            float length = Mathf.Max(width, scale * Mathf.Max(-footprint.min.z, footprint.max.z));
            length = Mathf.Max(length, id switch { 102 => 1f, 115 => 1.2f, 125 => 1.25f, 126 => 1.75f, _ => 0f });
            if (id is 106 or 111 or 113 or 123 or 124) width = length = (width + length) / 2;
            Assert.AreEqual(width, shape.Radius, Epsilon);
            Assert.AreEqual(length, shape.HalfLength, Epsilon);

            var hull = BoundsOf(id == 118 ? "Body" : "Hull");
            float low = scale * hull.min.y, high = Mathf.Min(def.Space.BodyHeight, scale * hull.max.y);
            float middle = (low + high) / 2;
            if (def.Identity.IsAmphibious)
                CheckSupport(.375f, 0, new float4(.6f, .6f, .6f, 1));
            else if (id == 118)
            {
                CheckSupport(.464f, .232f, new float4(.65f, .8f, .4f, .45f));
                middle = At("Crown").y;
                low = BoundsOf("Frame").center.y * scale;
                high = 3.6f;
            }
            else CheckSupport(Mathf.Min(low, .32f * def.ChassisRadius), .16f * def.ChassisRadius,
                new float4(.55f, .70f, .32f, .35f));

            if (guns != 0)
            {
                float3 ring = At(id switch { 111 => "Turret", 123 => "Yoke", _ => "Crown" });
                float3 pivot = id switch
                {
                    102 => At("Spine"), 111 => At("Slide"), 115 or 126 => At("Cradle"),
                    116 => At("Flak"), 118 => At("Beam"), 123 => At("Pod"),
                    124 => Mean("Port Starboard", 2), 125 => Mean("East West", 2),
                    127 => Mean("PairL PairR", 2), _ => throw new ArgumentOutOfRangeException()
                };
                float3 outlet = id switch
                {
                    111 => At("EffectOrigin"), 124 => Mean("PortLight StarboardLight", 2),
                    116 or 125 => Mean("Pulse", 2), 127 => Mean("PulseHigh PulseLow", 4), _ => At("Pulse")
                };
                CheckMount(false, ring, pivot, outlet);
                if (id == 127) CheckMount(true, ring, Mean("PodL PodR", 2), Mean("RocketHigh RocketLow", 4));
                high = math.max(high, pivot.y);
            }
            Assert.AreEqual(id == 113 ? At("Eye").y : high, data.ObservationY, Epsilon);
            Assert.Less(math.distance(new float3(middle, high, low), data.TargetHeights), Epsilon);
            var pose = new UnitPose { Elevation = def.Space.HalfHeight + 4 };
            for (int i = 0; i < 3; i++)
                Assert.AreEqual(4 + data.TargetHeights[i], LandCombatSystem.StructureHeight(def, pose, i), Epsilon);

            void CheckSupport(float clearance, float travel, float4 limits)
            {
                var g = new MovementSupport.Geometry(def);
                Assert.AreEqual(clearance, g.Clearance, Epsilon);
                Assert.AreEqual(travel, g.Travel, Epsilon);
                Assert.AreEqual(limits, MovementSupport.Limits(id));
            }

            void CheckMount(bool missile, float3 ring, float3 pivot, float3 outlet)
            {
                Assert.IsTrue(UnitGeometryCatalog.TryMount(id, 0, missile, out var mount));
                Assert.Less(math.distance(ring, mount.Ring), Epsilon);
                Assert.Less(math.distance(pivot - ring, mount.TrunnionOffset), Epsilon);
                Assert.Less(math.distance(outlet, mount.LocalMuzzle(0, 0)), Epsilon);
                Assert.AreEqual(0, mount.LocalMuzzle(0, math.PI).z - pivot.z, Epsilon);
                Assert.AreEqual(math.max(0, pivot.y - math.distance(pivot, outlet)),
                    mount.LocalMuzzle(0, -math.PI).y, Epsilon);
            }
        }

        [TestCase(102, 111)]
        [TestCase(111, 113)]
        [TestCase(118, 111)]
        [TestCase(125, 111)]
        public void ContactDoesNotCreateMinimumRange(int shooter, int victim)
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            Assert.IsTrue(catalog.Value.TryGetById((ushort)shooter, out var gun));
            Assert.IsTrue(catalog.Value.TryGetById((ushort)victim, out var target));
            Assert.Zero(gun.Weapon.MinRange);
            var cells = new MapCell[16 * 16];
            Array.Fill(cells, new MapCell(ElevationTier.Plains));
            using var map = MapBlueprintBlob.Create(new MapBlueprint(new int2(16), 4, MapElevations.Default,
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: true), Allocator.Persistent);
            float distance = MovementFootprint.For(gun).Radius + MovementFootprint.For(target).Radius + .001f;
            var pose = new UnitPose { Position = new float2(16, 16), Elevation = 4 + gun.Space.HalfHeight };
            var to = new UnitPose { Position = pose.Position + new float2(0, distance),
                Elevation = 4 + target.Space.HalfHeight };
            Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref map.Value, gun, pose, target, to,
                IntelMask.Optical, 0, out var origin, out var velocity, out float time));
            Assert.Greater(time, 0);
            Assert.Less(origin.z, to.Position.y);
            Assert.Greater(velocity.z, 0);
            var hit = Ballistics.Position(origin, velocity, gun.Weapon.Gravity, time);
            Assert.Less(math.distance(hit.xz, to.Position), .0001f);
        }

        [TestCase(102, 16)]
        [TestCase(118, 24)]
        [TestCase(123, 16)]
        [TestCase(127, 24)]
        [TestCase(127, 25)]
        public void VisibleShotUsesMountedOrigin(int type, int distance)
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            Assert.IsTrue(catalog.Value.TryGetById((ushort)type, out var gun));
            Assert.IsTrue(catalog.Value.TryGetById((ushort)(type == 127 ? 105 : 111), out var target));
            var cells = new MapCell[16 * 16];
            Array.Fill(cells, new MapCell(ElevationTier.Plains));
            using var map = MapBlueprintBlob.Create(new MapBlueprint(new int2(16), 4, MapElevations.Default,
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: true), Allocator.Persistent);
            var pose = new UnitPose { Position = new float2(16, 16), Elevation = 4 + gun.Space.HalfHeight };
            var to = new UnitPose { Position = pose.Position + new float2(0, distance),
                Elevation = type == 127 ? 9 : 4 + target.Space.HalfHeight };
            Assert.IsTrue(UnitGeometryCatalog.TryMount((ushort)type, 0, distance > 24, out var mount));
            Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref map.Value, gun, pose, target, to,
                IntelMask.Optical, 0, out var origin, out var velocity, out float time));
            float yaw = math.atan2(velocity.x, velocity.z);
            float pitch = math.atan2(velocity.y, math.length(velocity.xz)) -
                math.atan2(mount.MuzzleOffset.y, mount.MuzzleOffset.z);
            float3 expected = new float3(16, 4, 16) + mount.LocalMuzzle(yaw, pitch);
            Assert.Less(math.distance(expected, origin), .001f);
            float3 hit = Ballistics.Position(origin, velocity, gun.Weapon.Gravity, time);
            Assert.Less(math.distance(hit.xz, to.Position), .0001f);
            Assert.AreEqual(LandCombatSystem.StructureHeight(target, to, 0), hit.y, .0001f);
            var eye = new IntelQuery.SurfaceSight(gun, pose.Center, false, false);
            Assert.IsTrue(UnitGeometryCatalog.TryGet((ushort)type, out var geometry));
            Assert.AreEqual(4 + geometry.ObservationY, eye.Observation(ref map.Value).y, Epsilon);
        }
    }
}

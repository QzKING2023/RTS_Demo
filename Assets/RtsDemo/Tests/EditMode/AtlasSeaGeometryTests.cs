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
    public class AtlasSeaGeometryTests
    {
        const float Epsilon = .00002f;

        [Test]
        public void AllAtlasVesselsMatchImportedHullsAndWeaponGroups()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            int ships = 0, slots = 0;
            for (int i = 0; i < catalog.Value.Count; i++)
            {
                var def = catalog.Value.GetByIndex(i);
                if (def.Identity.Faction != Faction.Atlas || def.Identity.IsStructure ||
                    def.Identity.Domain is not (CombatDomain.SeaSurface or CombatDomain.Submerged)) continue;
                int count = 1;
                while (catalog.Value.GetAdditionalWeapon(def, count).Mode != WeaponMode.None) count++;
                var weapons = new WeaponProfile[count];
                weapons[0] = def.Weapon;
                for (int j = 1; j < count; j++) weapons[j] = catalog.Value.GetAdditionalWeapon(def, j);
                CheckHull(def, weapons);
                ships++;
                slots += count;
            }
            Assert.AreEqual(8, ships);
            Assert.AreEqual(17, slots);
        }

        static void CheckHull(UnitDefinitionBlob def, WeaponProfile[] weapons)
        {
            ushort id = def.Identity.UnitId;
            var ship = Resources.Load<GameObject>($"UnitArtStudies/{id}").GetComponent<AtlasVesselStudyAppearance>();
            Assert.AreEqual(id, ship.UnitId);
            Assert.AreEqual(def.ChassisRadius, ship.StudyRadius);
            Assert.IsTrue(UnitGeometryCatalog.TryGet(id, out var data));
            Assert.AreEqual(weapons.Length, data.MountCount);
            Assert.IsFalse(UnitGeometryCatalog.TryLand(id, out _));
            bool sub = def.Identity.Domain == CombatDomain.Submerged;
            float draft = id switch { 114 => .4f, 117 => .6f, 119 => 1.1f, 142 => .8f, 143 => .7f, 144 => 1, _ => 0 };
            Assert.AreEqual(draft, UnitPlacement.Draft(id));
            Assert.AreEqual(sub ? .1f : .25f, def.Space.ClearanceAbove);
            Assert.AreEqual(sub ? .2f : .25f, def.Space.ClearanceBelow);
            float datum = sub ? def.Space.HalfHeight : draft;
            var parts = ship.GetComponentsInChildren<Transform>(true);
            Transform Part(string name) => parts.Single(t => t.name == name);
            float3 At(string name) => (float3)Part(name).position * ship.StudyRadius +
                math.up() * (datum - ship.Datum * ship.StudyRadius);
            void Same(float3 expected, float3 actual) =>
                Assert.Less(math.distance(expected, actual), Epsilon, id.ToString());
            Same(math.up() * datum, At(sub ? "Axis" : "Waterline"));
            var hull = Part("Hull");
            var box = hull.GetComponent<MeshFilter>().sharedMesh.bounds;
            float3 min = (float3)hull.TransformPoint(box.min) * ship.StudyRadius;
            float3 max = (float3)hull.TransformPoint(box.max) * ship.StudyRadius;
            float edge = math.max(ship.Beam / 2, math.max(-min.x, max.x));
            float reach = math.max(math.max(-min.z, max.z), math.max(-At("Stern").z, At("Bow").z));
            var shape = MovementFootprint.For(def);
            Assert.AreEqual(math.ceil((edge - .000005f) * 20) / 20, shape.Radius, Epsilon);
            Assert.AreEqual(math.ceil((reach - .000005f) * 20) / 20, shape.HalfLength, Epsilon);
            Assert.AreEqual(sub ? 0 : datum - ship.Draft, At("Keel").y, Epsilon);
            if (sub) Assert.AreEqual(def.Space.BodyHeight, max.y - min.y, Epsilon);
            float eye = At(sub ? "Lookout" : "BridgeEye").y;
            Assert.AreEqual(eye, data.ObservationY, Epsilon);
            Same(new float3(At("Center").y, eye, (At("Keel").y + datum) / 2), data.TargetHeights);
            bool staged = id is 119 or 142 or 143 or 144;
            Assert.AreEqual(staged, CanalDestruction.Staged(id));
            Assert.AreEqual(staged ? DestructionKind.Staged : DestructionKind.Brief, data.Destruction);
            if (id == 120) Same(At("Strategic"), UnitGeometryCatalog.NuclearHatch);

            int slot = 0;
            void Group(params string[] groups)
            {
                var gun = def;
                gun.Weapon = weapons[slot];
                Assert.AreNotEqual(WeaponMode.None, gun.Weapon.Mode);
                Assert.AreEqual(slot, LandCombatSystem.FirstMount(gun));
                Assert.IsTrue(UnitGeometryCatalog.TryMount(id, slot, false, out var first));
                Assert.AreEqual(UnitGeometryCatalog.SeaMount(id, slot, 0), first);
                Assert.AreEqual(groups.Length, UnitGeometryCatalog.SeaMountCount(id, slot));
                for (int j = 0; j < groups.Length; j++)
                {
                    var tokens = groups[j].Split(' ');
                    var mount = UnitGeometryCatalog.SeaMount(id, slot, j);
                    bool fixedPort = gun.Weapon.Waterborne || gun.Weapon.Mode == WeaponMode.Indirect;
                    var outlets = tokens.Skip(fixedPort ? 0 : 2).ToArray();
                    float3 end = default;
                    foreach (var name in outlets) end += At(name);
                    end /= outlets.Length;
                    Assert.AreEqual(gun.Weapon.Waterborne, end.y < datum);
                    if (fixedPort) Same(end, mount.LocalMuzzle(0, 0));
                    else
                    {
                        Same(At(tokens[0]), mount.Ring);
                        float yaw = end.z < mount.Ring.z ? math.PI : 0;
                        Same(At(tokens[1]), mount.Ring + math.rotate(quaternion.RotateY(yaw), mount.TrunnionOffset));
                        Same(end, mount.LocalMuzzle(yaw, 0));
                    }
                }
                slot++;
            }
            switch (id)
            {
                case 104: Group("Tube.L.1 Tube.L.2 Tube.R.1 Tube.R.2"); break;
                case 120: Group("Tube.L.1 Tube.L.2 Tube.L.3 Tube.R.1 Tube.R.2 Tube.R.3"); break;
                case 114:
                case 117:
                    Group("ASW.L", "ASW.R");
                    Group(id == 114 ? "Main Slide Muzzle" : "Main MainPitch Main.Muzzle.1 Main.Muzzle.2");
                    Group(id == 114 ? "AA AAElev AA.L AA.R" : "AA AAPitch AA.L AA.R");
                    break;
                case 119:
                    Group("MountA MountAPitch A.Muzzle.1 A.Muzzle.2 A.Muzzle.3",
                        "MountB MountBPitch B.Muzzle.1 B.Muzzle.2 B.Muzzle.3",
                        "MountY MountYPitch Y.Muzzle.1 Y.Muzzle.2 Y.Muzzle.3");
                    Group("GuardL GuardLPitch GuardL.L GuardL.R", "GuardR GuardRPitch GuardR.L GuardR.R");
                    break;
                case 142:
                    Group("ASW.L", "ASW.R");
                    Group("Fore ForePitch Fore.Muzzle.1 Fore.Muzzle.2", "Upper UpperPitch Upper.Muzzle.1 Upper.Muzzle.2");
                    Group("GuardL GuardLPitch GuardL.L GuardL.R", "GuardR GuardRPitch GuardR.L GuardR.R");
                    Group("VLS.L1 VLS.L2 VLS.L3", "VLS.R1 VLS.R2 VLS.R3");
                    break;
                case 143: Group("PointFore PointForePitch PointFore.L PointFore.R"); break;
                case 144:
                    Group("PointFore PointForePitch PointFore.L PointFore.R", "PointAft PointAftPitch PointAft.L PointAft.R");
                    Group("Support.-1.0 Support.-1.1 Support.-1.2", "Support.1.0 Support.1.1 Support.1.2");
                    break;
            }
            Assert.AreEqual(data.MountCount, slot);
            Assert.IsFalse(UnitGeometryCatalog.TryMount(id, slot, false, out _));
        }

        [Test]
        public void VisibleShotsKeepCenterRangeAndUseRotatedSeaMounts()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            var cells = new MapCell[48 * 48];
            Array.Fill(cells, new MapCell(ElevationTier.Seabed));
            using var map = MapBlueprintBlob.Create(new MapBlueprint(new int2(48), 4, MapElevations.Default,
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: true), Allocator.Persistent);
            float water = map.Value.WaterY;
            foreach (ushort id in new ushort[] { 104, 114, 117, 119, 120, 142, 143, 144 })
            {
                Assert.IsTrue(catalog.Value.TryGetById(id, out var def));
                bool sub = def.Identity.Domain == CombatDomain.Submerged;
                float bottom = water - (sub ? (id == 120 ? 9f : 2.5f) + def.Space.HalfHeight : UnitPlacement.Draft(id));
                var pose = new UnitPose { Position = new float2(80), HeadingRadians = math.PI / 2,
                    Elevation = bottom + def.Space.HalfHeight };
                Assert.IsTrue(UnitGeometryCatalog.TryGet(id, out var data));
                var sight = new IntelQuery.SurfaceSight(def, pose.Center, false, false);
                Assert.AreEqual(bottom + data.ObservationY, sight.Observation(ref map.Value).y, Epsilon);
                for (int slot = 0; slot < data.MountCount; slot++)
                {
                    var gun = def;
                    if (slot > 0) gun.Weapon = catalog.Value.GetAdditionalWeapon(def, slot);
                    var w = gun.Weapon;
                    bool aa = w.TargetDomains == CombatDomainMask.Air;
                    bool asw = w.Waterborne && !sub;
                    ushort victim = (ushort)(aa ? 105 : asw ? 104 : 114);
                    Assert.IsTrue(catalog.Value.TryGetById(victim, out var target));
                    var to = new UnitPose { Elevation = water + (aa ? 8 : asw ? -2.5f : target.Space.HalfHeight - .4f) };
                    foreach (float d in new[] { w.Range, w.Range + .125f, math.max(1, w.MinRange), w.MinRange - .125f })
                    {
                        if (d < 0) continue;
                        to.Position = pose.Position + new float2(d, 0);
                        bool fired = LandCombatSystem.TryGetVisibleShot(ref map.Value, gun, pose, target, to,
                            IntelMask.Optical, slot, out var origin, out var velocity, out float time);
                        Assert.AreEqual(d >= w.MinRange && d <= w.Range, fired, $"{id}/{slot}/{d}");
                        if (!fired) continue;
                        Assert.AreEqual(w.Waterborne, origin.y < water);
                        Assert.Greater(velocity.x, 0);
                        var hit = Ballistics.Position(origin, velocity, w.Gravity, time);
                        Assert.Less(math.distance(hit.xz, to.Position), .0001f);
                        if (d != w.Range) continue;
                        if (asw || w.Mode == WeaponMode.Indirect)
                        {
                            var rotation = quaternion.RotateY(pose.HeadingRadians);
                            var local = math.rotate(math.inverse(rotation), origin - new float3(80, bottom, 80));
                            float error = float.PositiveInfinity;
                            for (int j = 0; j < UnitGeometryCatalog.SeaMountCount(id, slot); j++)
                                error = math.min(error, math.distance(local, UnitGeometryCatalog.SeaMount(id, slot, j).Ring));
                            Assert.Less(error, Epsilon);
                        }
                        if (sub) Assert.AreEqual(water, hit.y, Epsilon);
                        if (sub || id == 114 && slot == 1 || id == 119 && slot == 0)
                        {
                            var mount = UnitGeometryCatalog.SeaMount(id, slot, 0);
                            float pitch = math.atan2(velocity.y, math.length(velocity.xz));
                            var expected = new float3(80, bottom, 80) + math.rotate(quaternion.RotateY(pose.HeadingRadians),
                                mount.LocalMuzzle(0, pitch));
                            Assert.Less(math.distance(expected, origin), Epsilon);
                        }
                    }
                }
            }
        }
    }
}

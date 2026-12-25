using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasAirGeometryTests
    {
        const float Epsilon = .00003f;

        static BlobAssetReference<MapBlueprintBlob> Flat(ElevationTier tier, bool continuous = true)
        {
            var cells = new MapCell[24 * 24];
            Array.Fill(cells, new MapCell(tier));
            return MapBlueprintBlob.Create(new MapBlueprint(new int2(24), 4, MapElevations.Default,
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: continuous), Allocator.Persistent);
        }

        static void Same(float3 expected, float3 actual, ushort id) =>
            Assert.Less(math.distance(expected, actual), Epsilon, id.ToString());

        [Test]
        public void AllAtlasAircraftMatchImportedHullsSocketsAndFlightProfiles()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            using var map = Flat(ElevationTier.Seabed);
            int aircraft = 0, armed = 0, outlets = 0, transports = 0;
            for (int i = 0; i < catalog.Value.Count; i++)
            {
                var def = catalog.Value.GetByIndex(i);
                if (def.Identity.Faction != Faction.Atlas || def.Identity.IsStructure ||
                    def.Identity.Domain != CombatDomain.Air) continue;
                aircraft++;
                ushort id = def.Identity.UnitId;
                var plane = Resources.Load<GameObject>($"UnitArtStudies/{id}").GetComponent<AtlasAircraftStudyAppearance>();
                Assert.AreEqual(id, plane.UnitId);
                Assert.AreEqual(def.Space.BodyHeight, plane.DesignHeight);
                Assert.AreEqual(def.Space.Band == HeightBand.HighAir, plane.High);
                Assert.AreEqual(def.ChassisRadius, plane.StudyRadius);
                Assert.IsTrue(UnitGeometryCatalog.TryGet(id, out var data));
                Assert.IsFalse(UnitGeometryCatalog.TryLand(id, out _));
                Assert.IsFalse(MovementSupport.Applies(ref map.Value, def.Identity));
                Assert.AreEqual(default(LandSupport), data.Support);
                Assert.AreEqual(DestructionKind.Brief, data.Destruction);
                Assert.IsFalse(CanalDestruction.Staged(id));
                Assert.Zero(UnitGeometryCatalog.SeaMountCount(id, 0));
                Assert.AreEqual(plane.StudyRadius, data.Radius);
                Assert.AreEqual(data.Radius, data.HalfLength);
                Assert.AreEqual(.25f, def.Space.ClearanceBelow);
                Assert.AreEqual(.25f, def.Space.ClearanceAbove);
                Assert.AreEqual(FlightProfile.Default, def.Flight);
                var site = UnitPlacement.At(ref map.Value, def, new float2(40));
                Assert.IsTrue(site.Allowed, id.ToString());
                Assert.AreEqual(data.Radius, site.Radius);
                Assert.AreEqual(plane.High ? def.Flight.HighY : map.Value.WaterY + def.Flight.LowOffset,
                    site.Center.y, Epsilon);

                var parts = plane.GetComponentsInChildren<Transform>(true);
                Transform Part(string name) => parts.Single(t => t.name == name);
                float3 At(Transform part) => (float3)(part.position - plane.Center.position) * plane.StudyRadius +
                    math.up() * def.Space.HalfHeight;
                var hull = Part("Hull");
                var box = hull.GetComponent<MeshFilter>().sharedMesh.bounds;
                float Y(Vector3 corner) => (hull.TransformPoint(corner).y - plane.Center.position.y) *
                    plane.StudyRadius + def.Space.HalfHeight;
                Same(new float3(def.Space.HalfHeight, math.min(def.Space.BodyHeight, Y(box.max)),
                    math.max(0, Y(box.min))), data.TargetHeights, id);
                var pose = new UnitPose { Position = site.Center.xz, Elevation = site.Center.y };
                for (int k = 0; k < 3; k++)
                    Assert.AreEqual(site.BottomY + data.TargetHeights[k],
                        LandCombatSystem.StructureHeight(def, pose, k), Epsilon);
                float eye = At(plane.Sight ? plane.Sight : plane.Center).y;
                Assert.AreEqual(eye, data.ObservationY, Epsilon);
                var sight = new IntelQuery.SurfaceSight(def, pose.Center, false, false);
                Assert.AreEqual(site.BottomY + eye, sight.Observation(ref map.Value).y, Epsilon);
                Assert.AreEqual(def.Combat.OpticalRange, sight.Range);
                Assert.AreEqual(sight.Range / 2, sight.RangeFor(CombatDomain.Submerged, HeightBand.Shallow));
                Assert.Zero(sight.RangeFor(CombatDomain.Submerged, HeightBand.Deep));
                Assert.AreEqual(-1, plane.Keel.position.y, Epsilon);
                if (AtlasContainerRules.IsAirTransport(id))
                {
                    transports++;
                    Assert.AreEqual(AtlasContainerRules.BatchLimitOf(id), plane.Transfers.Length);
                    Assert.AreEqual(plane.Transfers.Length, plane.Hooks.Length);
                    Assert.AreEqual(4, plane.Feet.Length);
                    foreach (var foot in plane.Feet) Assert.AreEqual(plane.Keel.position.y, foot.position.y, Epsilon);
                }

                int slots = def.Weapon.Mode == WeaponMode.None ? 0 : 1;
                Assert.AreEqual(slots, data.MountCount);
                Assert.AreEqual(WeaponMode.None, catalog.Value.GetAdditionalWeapon(def, 1).Mode);
                Assert.IsFalse(UnitGeometryCatalog.TryMount(id, slots, false, out _));
                var ends = plane.Muzzles.Concat(plane.Releases).ToArray();
                Assert.AreEqual(slots == 1, ends.Length != 0);
                Assert.AreEqual(def.Weapon.RequiresPass, plane.Releases.Length != 0);
                Assert.AreEqual(ends.Length, UnitGeometryCatalog.AirOutletCount(id));
                if (slots == 0) continue;
                armed++;
                Assert.IsTrue(UnitGeometryCatalog.TryMount(id, 0, false, out var first));
                Assert.AreEqual(UnitGeometryCatalog.AirOutlet(id, 0), first);
                for (int j = 0; j < ends.Length; j++)
                {
                    outlets++;
                    var mount = UnitGeometryCatalog.AirOutlet(id, j);
                    Same(At(ends[j]), mount.LocalMuzzle(0, 0), id);
                    if (!def.Identity.HasTurret) continue;
                    string side = ends[j].name.Substring("Muzzle".Length);
                    bool twin = id is 133 or 139;
                    Same(At(Part(twin ? "Mount" + side : "Crown")), mount.Ring, id);
                    Same(At(Part(twin ? "Gimbal" + side : "Pitch")), mount.Ring + mount.TrunnionOffset, id);
                }
            }
            Assert.AreEqual((16, 12, 17, 3), (aircraft, armed, outlets, transports));
        }

        [Test]
        public void GunsAndBombsKeepCenterRangeAndRotateWithAircraft()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            using var map = Flat(ElevationTier.Seabed);
            foreach (ushort id in new ushort[] { 105, 128, 131, 132, 133, 135, 137, 138, 139, 140 })
            {
                Assert.IsTrue(catalog.Value.TryGetById(id, out var def));
                var w = def.Weapon;
                bool aa = (w.TargetDomains & CombatDomainMask.Air) != 0;
                Assert.IsTrue(catalog.Value.TryGetById((ushort)(aa ? 129 : 114), out var target));
                var pose = new UnitPose { Position = new float2(32), Elevation = map.Value.WaterY + 8,
                    HeadingRadians = math.PI / 2 };
                var to = new UnitPose { Elevation = map.Value.WaterY + (aa ? 5 : target.Space.HalfHeight - .4f) };
                foreach (float d in new[] { w.Range, w.Range + .125f, w.MinRange, w.MinRange > 0 ? w.MinRange - .125f : .125f })
                {
                    to.Position = pose.Position + new float2(d, 0);
                    bool fired = LandCombatSystem.TryGetVisibleShot(ref map.Value, def, pose, target, to,
                        IntelMask.Optical, 0, out var origin, out var velocity, out float time);
                    Assert.AreEqual(d >= w.MinRange && d <= w.Range, fired, $"{id}/{d}");
                    if (!fired) continue;
                    var hit = Ballistics.Position(origin, velocity, w.Gravity, time);
                    Assert.Less(math.distance(hit.xz, to.Position), Epsilon);
                    if (d > 0) Assert.Greater(velocity.x, 0);
                    if (d != w.Range) continue;
                    var rotation = quaternion.RotateY(pose.HeadingRadians);
                    float3 bottom = pose.Center - math.up() * def.Space.HalfHeight;
                    float3 local = math.rotate(math.inverse(rotation), hit - bottom);
                    float error = float.PositiveInfinity;
                    for (int j = 0; j < UnitGeometryCatalog.AirOutletCount(id); j++)
                    {
                        var mount = UnitGeometryCatalog.AirOutlet(id, j);
                        float3 offset = local - mount.Ring;
                        float yaw = math.atan2(offset.x, offset.z);
                        float3 delta = offset - math.rotate(quaternion.RotateY(yaw), mount.TrunnionOffset);
                        float pitch = math.atan2(delta.y, math.length(delta.xz));
                        var expected = bottom + math.rotate(rotation, mount.LocalMuzzle(yaw, pitch));
                        error = math.min(error, math.distance(expected, origin));
                    }
                    Assert.Less(error, Epsilon, id.ToString());
                }
            }
        }

        [Test]
        public void TorpedoesDropVerticallyOnlyOverWaterAndKeepLegacyOrigin()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            using var sea = Flat(ElevationTier.Seabed);
            using var dry = Flat(ElevationTier.Plains);
            using var old = Flat(ElevationTier.Seabed, false);
            Assert.IsTrue(catalog.Value.TryGetById(114, out var target));
            foreach (ushort id in new ushort[] { 136, 141 })
            {
                Assert.IsTrue(catalog.Value.TryGetById(id, out var def));
                var pose = new UnitPose { Position = new float2(32), Elevation = sea.Value.WaterY + 6 };
                var to = new UnitPose { Elevation = sea.Value.WaterY + target.Space.HalfHeight - .4f };
                var release = UnitGeometryCatalog.AirOutlet(id, 0).Ring;
                float3 start = pose.Center - math.up() * def.Space.HalfHeight + release;
                var w = def.Weapon;
                foreach (float d in new[] { w.MinRange - .125f, w.MinRange, w.Range, w.Range + .125f })
                {
                    to.Position = pose.Position + new float2(0, d);
                    bool fired = LandCombatSystem.TryGetVisibleShot(ref sea.Value, def, pose, target, to,
                        IntelMask.Optical, 0, out var origin, out var velocity, out float time);
                    Assert.AreEqual(d >= w.MinRange && d <= w.Range, fired, $"{id}/{d}");
                    if (!fired) continue;
                    Same(new float3(start.x, sea.Value.WaterY, start.z), origin, id);
                    float drop = LandCombatSystem.DropDuration(def, pose, w, origin, true, out float launch);
                    Assert.AreEqual((start.y - sea.Value.WaterY) / w.Speed, drop, Epsilon);
                    var shot = new Projectile { Origin = origin, LaunchHeight = launch, DropSeconds = drop, Velocity = velocity };
                    Same(start, shot.PositionAt(0), id);
                    Same(origin, shot.PositionAt(drop), id);
                    Same(new float3(to.Position.x, sea.Value.WaterY, to.Position.y), shot.PositionAt(drop + time), id);
                }
                to.Position = pose.Position + new float2(0, 10);
                var echo = new IntelEcho { Position = to.Position, Domain = CombatDomain.Submerged,
                    Mask = IntelMask.Sonar, Velocity = new float2(0, 1) };
                Assert.IsTrue(LandCombatSystem.CanAimAtEcho(ref sea.Value, def, pose, echo));
                echo.Mask = IntelMask.Radar;
                Assert.IsFalse(LandCombatSystem.CanAimAtEcho(ref sea.Value, def, pose, echo));
                Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref sea.Value, def, pose, target, to,
                    IntelMask.Optical, 0, out var entry, out var v, out float t, echo.Velocity));
                float fall = (start.y - sea.Value.WaterY) / w.Speed;
                Assert.AreEqual(to.Position.y + fall + t, entry.z + v.z * t, Epsilon);
                Assert.IsFalse(LandCombatSystem.TryGetVisibleShot(ref dry.Value, def, pose, target, to,
                    IntelMask.Optical, 0, out _, out _, out _));
                Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref old.Value, def, pose, target, to,
                    IntelMask.Optical, 0, out var legacy, out _, out _));
                Same(new float3(pose.Position.x, old.Value.WaterY, pose.Position.y), legacy, id);
                LandCombatSystem.DropDuration(def, pose, w, legacy, false, out float oldHeight);
                Assert.AreEqual(pose.BottomY(def.Space), oldHeight);
            }
        }
    }
}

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
    public class AtlasBuildingGeometryTests
    {
        const float Epsilon = .00003f;

        static BlobAssetReference<MapBlueprintBlob> Flat(ElevationTier tier, bool continuous = true)
        {
            var cells = new MapCell[56 * 12];
            Array.Fill(cells, new MapCell(tier));
            return MapBlueprintBlob.Create(new MapBlueprint(new int2(56, 12), 4, MapElevations.Default,
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: continuous), Allocator.Persistent);
        }

        static void Same(float3 expected, float3 actual, ushort id) =>
            Assert.Less(math.distance(expected, actual), Epsilon, id.ToString());

        [Test]
        public void AllAtlasTypesResolveAndEveryBuildingMatchesImportedGeometry()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            using var map = Flat(ElevationTier.Plains);
            int atlas = 0, buildings = 0, models = 0, weapons = 0;
            Assert.AreEqual(1, UnitGeometryCatalog.Version);
            Assert.AreEqual(1f, UnitGeometryCatalog.FoundationRise);
            Assert.AreEqual(.6f, UnitGeometryCatalog.FoundationGrade);
            for (int i = 0; i < catalog.Value.Count; i++)
            {
                var def = catalog.Value.GetByIndex(i);
                if (def.Identity.Faction != Faction.Atlas) continue;
                ushort id = def.Identity.UnitId;
                atlas++;
                Assert.IsTrue(UnitGeometryCatalog.TryGet(id, out var basic), id.ToString());
                if (!def.Identity.IsStructure)
                {
                    Assert.Zero(UnitGeometryCatalog.BuildingSide(id));
                    continue;
                }
                buildings++;
                Assert.IsFalse(UnitGeometryCatalog.TryLand(id, out _));
                Assert.IsFalse(MovementSupport.Applies(ref map.Value, def.Identity));
                Assert.IsFalse(CanalDestruction.Staged(id));
                Assert.AreEqual(BuildingGrid.Side(id), UnitGeometryCatalog.BuildingSide(id));
                Assert.AreEqual(DestructionKind.Brief, basic.Destruction);
                Assert.AreEqual(default(LandSupport), basic.Support);
                Assert.AreEqual(def.ChassisRadius, MovementFootprint.For(def).Radius);
                bool armed = def.Weapon.Mode != WeaponMode.None;
                if (armed) weapons++;
                Assert.AreEqual(armed ? 1 : 0, basic.MountCount);
                Assert.IsFalse(UnitGeometryCatalog.TryMount(id, basic.MountCount, false, out _));

                int variants = id is 172 or 173 ? 3 : 1;
                for (int tier = 1; tier <= variants; tier++)
                {
                    models++;
                    if (variants > 1) def.Identity.Tier = (TechTier)tier;
                    string path = tier > 1 ? $"AtlasVariants/{id}-{tier}" :
                        id is 107 or 108 or 109 ? $"UnitAppearances/{id}" : $"UnitArtStudies/{id}";
                    var model = Resources.Load<GameObject>(path).GetComponent<AtlasStructureAppearance>();
                    Assert.AreEqual(id, model.UnitId);
                    Assert.AreEqual(BuildingGrid.Side(id), model.SiteCells);
                    Assert.AreEqual(model.StudyRadius, basic.Radius, Epsilon);
                    Assert.AreEqual(basic.Radius, basic.HalfLength);
                    var parts = model.GetComponentsInChildren<Transform>(true);
                    Transform Part(string name) => parts.Single(t => t.name == name);
                    float3 At(Transform t) => ((float3)t.position + math.up()) * model.StudyRadius;
                    Bounds Box(Transform t) => t.GetComponent<MeshFilter>().sharedMesh.bounds;
                    var foundation = Box(model.Foundation);
                    Assert.AreEqual(-1, model.Foundation.TransformPoint(foundation.min).y, Epsilon);
                    foreach (var corner in new[] { foundation.min, foundation.max })
                    {
                        float3 p = model.Foundation.TransformPoint(corner);
                        Assert.LessOrEqual(math.cmax(math.abs(p.xz)), 1 + Epsilon, path);
                    }
                    bool marine = AtlasDefenseAppearance.IsMarine(id);
                    BuildingGrid.SetDomain(ref def, marine ? HeightBand.SeaSurface : HeightBand.Ground);
                    Assert.IsTrue(UnitGeometryCatalog.TryGet(def, out var data));
                    float shift = marine ? -At(Part("Waterline")).y : 0;
                    var top = id == 175 ? Part("Bridge") : armed ? Part("Crown") : model.Upper;
                    float low = math.max(0, (1 + model.Upper.TransformPoint(Box(model.Upper).min).y) * model.StudyRadius + shift);
                    float high = math.min(def.Space.BodyHeight, (1 + top.TransformPoint(Box(top).max).y) * model.StudyRadius + shift);
                    Same(new float3((low + high) * .5f, high, low), data.TargetHeights, id);
                    var pose = new UnitPose { Elevation = 4 + def.Space.HalfHeight, Position = new float2(20) };
                    for (int k = 0; k < 3; k++)
                        Assert.AreEqual(4 + data.TargetHeights[k], LandCombatSystem.StructureHeight(def, pose, k), Epsilon);
                    var sight = new IntelQuery.SurfaceSight(def, pose.Center, false, true);
                    Assert.AreEqual(4 + high, sight.Observation(ref map.Value).y, Epsilon);
                    Assert.AreEqual(def.Combat.OpticalRange, sight.Range);
                    var site = new IntelQuery.SurfaceSight(def, pose.Center, true, false);
                    Assert.Zero(site.Range);
                    Assert.IsFalse(site.SeesUnit(ref map.Value, def, pose));
                    if (id is >= 162 and <= 165)
                        Same(At(Part("Crest")), UnitGeometryCatalog.StrategicPort(id), id);
                    Assert.AreEqual(armed, UnitGeometryCatalog.TryBuildingMount(def, 0, out var mount));
                    if (!armed) continue;
                    Assert.IsTrue(UnitGeometryCatalog.TryMount(id, 0, false, out var nominal));
                    Assert.AreEqual(nominal, mount);
                    Same(At(Part("Crown")), mount.Ring, id);
                    var pivot = marine ? Part("Crown") : Part(id < 151 ? "Leaf" : "Spine");
                    Same(At(pivot), mount.Ring + mount.TrunnionOffset, id);
                    string[] names = id switch
                    {
                        145 or 147 => new[] { "Accent" }, 146 => new[] { "Accent", "AccentR" },
                        148 or 149 => new[] { "West1", "East1" },
                        150 => new[] { "West1", "East1", "West2", "East2" },
                        151 => new[] { "Crest1" }, 152 => new[] { "Crest1", "Crest2" },
                        153 => new[] { "Crest1", "Crest2", "Crest3" }, _ => new[] { "Crest" }
                    };
                    float3 sum = default;
                    foreach (string name in names) sum += At(Part(name));
                    Same(sum / names.Length, mount.LocalMuzzle(0, 0), id);
                    float rest = math.degrees(math.atan2(mount.MuzzleOffset.y, mount.MuzzleOffset.z));
                    Assert.AreEqual(marine ? 0 : -90 - rest, mount.MinPitchDegrees, .0002f);
                    Assert.AreEqual(marine ? 0 : 90 - rest, mount.MaxPitchDegrees, .0002f);
                }
            }
            Assert.AreEqual(71, atlas);
            Assert.AreEqual(32, buildings);
            Assert.AreEqual(36, models);
            Assert.AreEqual(11, weapons);
        }

        [Test]
        public void OnlyDeployedFortressUsesRefitGunsAndFactoryKeepsFlightDimensions()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            var study = new AtlasBuildingStudy(175, form: AtlasBuildingStudy.CoreForm.Fortress);
            try
            {
                var model = study.Model;
                float3 At(Vector3 p) => ((float3)p + math.up()) * model.StudyRadius;
                var wall = model.Upper.Find("Bastion");
                var bounds = wall.GetComponent<MeshFilter>().sharedMesh.bounds;
                var cap = bounds.center;
                cap.y = bounds.max.y;
                foreach (var form in new[] { AtlasCoreForm.Ordinary, AtlasCoreForm.Radar, AtlasCoreForm.Fortress })
                {
                    Assert.IsTrue(catalog.Value.TryGetById(175, out var core));
                    new AtlasBuilding { CoreForm = form }.Apply(ref core, core.Identity);
                    bool armed = form == AtlasCoreForm.Fortress;
                    Assert.AreEqual(armed, UnitGeometryCatalog.TryBuildingMount(core, 0, out var main));
                    Assert.AreEqual(armed, UnitGeometryCatalog.TryBuildingMount(core, 1, out var aa));
                    Assert.IsFalse(UnitGeometryCatalog.TryBuildingMount(core, 2, out _));
                    if (!armed) continue;
                    Same(At(model.Upper.Find("Keep").position), main.Ring, 175);
                    Same(At(model.EffectOrigin.position), main.LocalMuzzle(0, 0), 175);
                    Same(At(wall.TransformPoint(cap)), aa.Ring, 175);
                    core.Weapon = catalog.Value.GetAdditionalWeapon(core, 1);
                    Assert.AreEqual(1, LandCombatSystem.FirstMount(core));
                }
                foreach (ushort id in new ushort[] { 108, 175 })
                {
                    Assert.IsTrue(catalog.Value.TryGetById(id, out var def));
                    Assert.IsTrue(UnitGeometryCatalog.TryGet(def, out var dry));
                    BuildingGrid.SetDomain(ref def, HeightBand.SeaSurface);
                    Assert.IsTrue(UnitGeometryCatalog.TryGet(def, out var afloat));
                    float lift = (.2965f - .087f) * dry.Radius;
                    Same(dry.TargetHeights + lift, afloat.TargetHeights, id);
                    Assert.AreEqual(dry.ObservationY + lift, afloat.ObservationY, Epsilon);
                    var flight = new AtlasBuilding { FlightPhase = AtlasFlightPhase.Airborne };
                    flight.Apply(ref def, def.Identity);
                    Assert.IsFalse(UnitGeometryCatalog.TryGet(def, out _));
                    Assert.AreEqual(id == 175 ? 1.4f : 1.1f, MovementFootprint.For(def).Radius);
                    Assert.IsFalse(UnitGeometryCatalog.TryBuildingMount(def, 0, out _));
                }
                Assert.IsTrue(catalog.Value.TryGetById(145, out var site));
                new AtlasBuilding { SiteOrderId = 1 }.Apply(ref site, site.Identity);
                Assert.IsTrue(UnitGeometryCatalog.TryGet(site, out var unfinished));
                Assert.Zero(unfinished.MountCount);
                Assert.IsFalse(UnitGeometryCatalog.TryBuildingMount(site, 0, out _));
                Assert.Zero(site.Combat.OpticalRange);
            }
            finally { UnityEngine.Object.DestroyImmediate(study.Model.gameObject); }
        }

        [Test]
        public void BuildingShotsKeepHorizontalLimitsAndPointBlankFire()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            using var land = Flat(ElevationTier.Plains);
            using var sea = Flat(ElevationTier.Seabed);
            using var old = Flat(ElevationTier.Plains, false);
            foreach (ushort id in new ushort[] { 145, 146, 147, 148, 149, 150, 151, 152, 153, 160, 161, 175 })
            {
                Assert.IsTrue(catalog.Value.TryGetById(id, out var source));
                bool torpedo = source.Weapon.Waterborne;
                var map = torpedo ? sea : land;
                if (torpedo) BuildingGrid.SetDomain(ref source, HeightBand.SeaSurface);
                if (id == 175) AtlasBuilding.ApplyTier(ref source, AtlasCoreForm.Fortress);
                float bottom = torpedo ? map.Value.WaterY : 4;
                var pose = new UnitPose { Position = new float2(20), Elevation = bottom + source.Space.HalfHeight,
                    HeadingRadians = math.PI / 2 };
                for (int index = 0; index < (id == 175 ? 2 : 1); index++)
                {
                    if (index > 0) source.Weapon = catalog.Value.GetAdditionalWeapon(source, index);
                    var weapon = source.Weapon;
                    bool air = weapon.TargetDomains == CombatDomainMask.Air;
                    Assert.IsTrue(catalog.Value.TryGetById((ushort)(torpedo ? 114 : air ? 105 : 111), out var target));
                    var to = new UnitPose { Elevation = air ? 9 : bottom + target.Space.HalfHeight };
                    Assert.IsTrue(UnitGeometryCatalog.TryBuildingMount(source, index, out var mount));
                    foreach (float d in new[] { weapon.Range, weapon.Range + .125f, weapon.MinRange,
                                 weapon.MinRange > 0 ? weapon.MinRange - .125f : .125f })
                    {
                        to.Position = pose.Position + new float2(d, 0);
                        bool fired = LandCombatSystem.TryGetVisibleShot(ref map.Value, source, pose, target, to,
                            IntelMask.Optical, index, out var origin, out var velocity, out float time);
                        Assert.AreEqual(d >= weapon.MinRange && d <= weapon.Range, fired, $"{id}/{index}/{d}");
                        if (!fired) continue;
                        var hit = Ballistics.Position(origin, velocity, weapon.Gravity, time);
                        Assert.Less(math.distance(hit.xz, to.Position), .0001f);
                        if (d > 0) Assert.Greater(velocity.x, 0);
                        if (torpedo) Assert.AreEqual(map.Value.WaterY - .15f, origin.y, Epsilon);
                        if (d != weapon.Range) continue;
                        float3 pivot = mount.Ring + mount.TrunnionOffset;
                        float3 point = new(origin.z - pose.Position.y, origin.y - bottom, origin.x - pose.Position.x);
                        if (torpedo) Assert.AreEqual(mount.LocalMuzzle(0, 0).z, point.z, Epsilon);
                        else Assert.AreEqual(math.length(mount.MuzzleOffset), math.distance(point, pivot), Epsilon);
                    }
                    if (torpedo) continue;
                    to.Position = pose.Position + new float2(weapon.Range, 0);
                    Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref old.Value, source, pose, target, to,
                        IntelMask.Optical, index, out var legacy, out _, out _));
                    Same(new float3(20, bottom + weapon.MuzzleHeight, 20), legacy, id);
                }
            }
        }
    }
}

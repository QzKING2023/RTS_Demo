using System;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class ContinuousFireTests
    {
        static BlobAssetReference<MapBlueprintBlob> Cliff(bool continuous = true)
        {
            var low = new MapCell(ElevationTier.Plains);
            var high = new MapCell(ElevationTier.Plateau);
            return MapBlueprintBlob.Create(new MapBlueprint(new int2(2), 4, MapElevations.Default,
                MapSymmetry.MirrorZ, new[] { low, high, low, high }, Array.Empty<int2>(),
                bakeCliffs: continuous), Allocator.Persistent);
        }

        static BlobAssetReference<MapBlueprintBlob> Sea(float waterY = 3)
        {
            var cells = new MapCell[12 * 12];
            Array.Fill(cells, new MapCell(ElevationTier.Shallows));
            return MapBlueprintBlob.Create(new MapBlueprint(new int2(12), 4, new MapElevations(-11, -3, waterY, 4, 6),
                MapSymmetry.MirrorZ, cells, Array.Empty<int2>(), bakeHeightField: true), Allocator.Persistent);
        }

        static UnitDefinitionBlob Gun() => new()
        {
            Space = new UnitSpace { BodyHeight = 2, Band = HeightBand.Ground },
            Weapon = new WeaponProfile { Range = 6, Speed = 20, Mode = WeaponMode.Direct,
                TargetDomains = CombatDomainMask.Land, MuzzleHeight = .25f }
        };

        static UnitPose At(float x, float y, float z = 2) =>
            new() { Position = new float2(x, z), Elevation = y };

        static MapBlueprint Channel(float bed)
        {
            var cells = new MapCell[24 * 12];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i % 24 is >= 8 and < 16 ? ElevationTier.Shallows : ElevationTier.Plains);
            return new MapBlueprint(new int2(24, 12), 4, new MapElevations(-11, bed, 3, 4, 6),
                MapSymmetry.MirrorZ, cells, Array.Empty<int2>(), bakeCliffs: true);
        }

        [Test]
        public void VectorBeamHitsSubmergedAndWadingColossus()
        {
            foreach (float bed in new[] { -3f, 0f })
            {
                var home = CombatTestWorld.Seat(0, 3, 5, 201, troops: 0);
                home.Loadout = new[] { new StartingUnit { UnitId = 201, Count = 1 },
                    new StartingUnit { UnitId = 204, Count = 1 } };
                home.StartingEnergy = home.EnergyStorageCap = 1000;
                var setup = new MatchSetup { Seats = new[] { home, CombatTestWorld.Funded(4, 20, 5, 175, 122) } };
                using var world = new CombatTestWorld(Channel(bed), setup, a =>
                {
                    a.Combat.MoveSpeed = 0;
                    a.Combat.OpticalRange = a.Combat.SonarRange = 60;
                    if (a.UnitId == 204)
                    {
                        // 合成水道最浅仅三米。只在夹具内设为浅潜，沿用原反潜光束和目标域。
                        CombatTestWorld.SetDomain(a, CombatDomain.Submerged);
                        a.Weapon.TurnRate = 1000;
                        a.Weapon.Damage = 7;
                    }
                    else a.Weapon = default;
                });
                // 岸上的友方核心可目视部分出水的车身，潜艇自身只需沿水下路径射击。
                world.Place(world.Units[0], 30, 22);
                world.Place(world.Units[1], 38, 22);
                world.Place(world.Units[3], 50, 22);
                var hull = world.Units[3];
                float hp = world.Manager.GetComponentData<Health>(hull).Current;
                world.Step();
                var beams = world.Manager.GetBuffer<LaserLance>(world.Match);
                Assert.AreEqual(1, beams.Length);
                Assert.AreEqual(world.Manager.GetComponentData<SimId>(hull).Value, beams[0].HitId);
                Assert.Less(beams[0].End.y, world.Map.WaterY);
                Assert.AreEqual(hp - 7, world.Manager.GetComponentData<Health>(hull).Current);
            }
        }

        [Test]
        public void RadarLandEchoOverSeaAimsAbovePublicWaterline()
        {
            foreach (float bed in new[] { 0f, -0.5f })
            {
                var setup = new MatchSetup { Seats = new[] {
                    CombatTestWorld.Funded(0, 3, 5, 175, 111), CombatTestWorld.Funded(4, 20, 5, 175, 118)
                } };
                using var world = new CombatTestWorld(Channel(bed), setup, a =>
                {
                    a.Combat.MoveSpeed = a.Combat.OpticalRange = 0;
                    if (a.UnitId != 111) { a.Weapon = default; return; }
                    a.Combat.RadarRange = 30;
                    a.Weapon.Range = 30;
                    a.Weapon.TurnRate = 1000;
                });
                world.Place(world.Units[1], 30, 22);
                world.Place(world.Units[3], 46, 22);
                world.Step();
                var shots = world.Manager.GetBuffer<Projectile>(world.Match);
                Assert.AreEqual(1, shots.Length);
                var shot = shots[0];
                Assert.IsTrue(shot.AnonymousAim);
                float t = (46 - shot.Origin.x) / shot.Velocity.x;
                Assert.That(Ballistics.Position(shot.Origin, shot.Velocity, shot.Gravity, t).y,
                    Is.EqualTo(3.6f).Within(.0001f));
            }
        }

        [Test]
        public void SurfaceShotSkipsSubmergedSiegeMechCenter()
        {
            using var blob = MapBlueprintBlob.Create(Channel(0), Allocator.Persistent);
            var mech = Gun();
            mech.Identity.UnitId = 118;
            mech.Space.BodyHeight = 4;
            var gun = Gun();
            gun.Weapon.Range = 20;
            gun.Weapon.MuzzleHeight = 1;
            foreach (var mode in new[] { WeaponMode.Direct, WeaponMode.Beam })
            {
                gun.Weapon.Mode = mode;
                Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref blob.Value, gun, At(30, 5, 22),
                    mech, At(46, 2, 22), IntelMask.Optical, 0, out var origin, out var velocity, out float t));
                Assert.That(Ballistics.Position(origin, velocity, 0, t).y, Is.EqualTo(3.6f).Within(.0001f));
            }
        }

        [Test]
        public void FullySubmergedColossusUsesUnderwaterDomainEvenWithCatalogIdentity()
        {
            using var blob = Sea();
            var hull = Gun();
            hull.Identity.UnitId = AtlasColossusFactory.UnitId;
            hull.Space.BodyHeight = ColossusMounts.BodyHeight;
            var to = At(7, -3 + hull.Space.HalfHeight);
            var gun = Gun();
            Assert.IsFalse(LandCombatSystem.CanAimAtVisibleTarget(ref blob.Value, gun, At(1, 5),
                hull, to, IntelMask.Optical));
            gun.Identity.Domain = CombatDomain.Submerged;
            gun.Weapon.TargetDomains = CombatDomainMask.Submerged;
            gun.Weapon.Waterborne = true;
            Assert.IsTrue(LandCombatSystem.CanAimAtVisibleTarget(ref blob.Value, gun, At(1, 1),
                hull, to, IntelMask.Optical));
        }

        [Test]
        public void SurfaceAndTorpedoHitsShareOneHullWithoutDoubleSplash()
        {
            var map = Channel(0);
            var setup = new MatchSetup { Seats = new[] {
                CombatTestWorld.Funded(0, 3, 5, 175), CombatTestWorld.Funded(4, 20, 5, 175, 122)
            } };
            using var world = new CombatTestWorld(map, setup, a => a.Weapon = default);
            var hull = world.Units[2];
            world.Place(hull, 48, 22);
            float hp = world.Manager.GetComponentData<Health>(hull).Current;
            var rounds = world.Manager.GetBuffer<Projectile>(world.Match);
            // 同时穿过水上、水下两段。反向配置的两发必须穿过，命中弹的溅射不能再伤本车。
            for (int i = 0; i < 4; i++)
            {
                bool torpedo = i >= 2;
                rounds.Add(new Projectile
                {
                    ShotId = (uint)i + 1, LaunchTick = world.State.Tick + 1, Lifetime = 1,
                    Origin = new float3(36, i % 2 == 0 ? 4 : 2, 22), Velocity = new float3(600, 0, 0),
                    Damage = torpedo ? 7 : 3, Waterborne = torpedo, SplashRadius = 6,
                    TargetDomains = torpedo ? CombatDomainMask.Submerged : CombatDomainMask.Land
                });
            }
            world.Step();
            Assert.AreEqual(hp - 10, world.Manager.GetComponentData<Health>(hull).Current);
            var remaining = world.Manager.GetBuffer<Projectile>(world.Match);
            Assert.AreEqual(2, remaining.Length);
            foreach (var shot in remaining) Assert.That(shot.ShotId, Is.EqualTo(2u).Or.EqualTo(3u));
        }

        [Test]
        public void BeamHitsFrontBodyDespiteVisibleCoreOrder()
        {
            var cells = new MapCell[16 * 8];
            Array.Fill(cells, new MapCell(ElevationTier.Plains));
            var map = new MapBlueprint(new int2(16, 8), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, Array.Empty<int2>(), bakeHeightField: true);
            var setup = new MatchSetup { Seats = new[] {
                CombatTestWorld.Funded(0, 2, 3, 175, 111), CombatTestWorld.Funded(4, 12, 3, 175, 118)
            } };
            using var world = new CombatTestWorld(map, setup, a =>
            {
                a.Weapon = default;
                a.Combat.MoveSpeed = 0;
                if (a.UnitId != 111) return;
                a.Combat.OpticalRange = 40;
                a.Weapon = new WeaponProfile { Mode = WeaponMode.Beam, Range = 30, TurnRate = 1000,
                    ReloadTicks = 10, MuzzleHeight = 1, Damage = 1, EnergyPerShot = 1 };
            });
            world.Place(world.Units[0], 8, 14);
            world.Place(world.Units[1], 18, 14);
            world.Place(world.Units[2], 42, 14);
            world.Place(world.Units[3], 26, 14);
            var manager = world.Manager;
            manager.SetComponentData(world.Units[1], new LandOrder
                { FocusVisibleCore = true, CorePosition = world.Pose(2).Position });
            float rear = manager.GetComponentData<Health>(world.Units[2]).Current;
            float front = manager.GetComponentData<Health>(world.Units[3]).Current;
            world.Step();
            Assert.AreEqual(manager.GetComponentData<SimId>(world.Units[2]).Value,
                manager.GetComponentData<WeaponState>(world.Units[1]).TargetId);
            Assert.AreEqual(rear, manager.GetComponentData<Health>(world.Units[2]).Current);
            Assert.AreEqual(front - 1, manager.GetComponentData<Health>(world.Units[3]).Current);
            var beams = manager.GetBuffer<LaserLance>(world.Match);
            Assert.AreEqual(1, beams.Length);
            Assert.AreEqual(manager.GetComponentData<SimId>(world.Units[3]).Value, beams[0].HitId);
        }

        [Test]
        public void CanalTorpedoHitsLandingSlopeAtKnownDepth()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            Assert.IsTrue(MapQuery.TryGetBallisticTerrainHit(ref blob.Value,
                new float3(176, -3.46875f, 114), new float3(-8, 0, 0), 0, 3, true, out float time));
            Assert.That(time, Is.EqualTo(2).Within(.00001f));
            Assert.IsFalse(MapQuery.TryGetBallisticTerrainHit(ref blob.Value,
                new float3(176, blob.Value.WaterY, 114), new float3(-8, 0, 0), 0, 3, true, out _));
        }

        [Test]
        public void LevelColossusMuzzleCannotFireAtWaterline()
        {
            var mount = ColossusMounts.Get(0);
            using var blob = Sea(mount.RestHeight);
            var gun = Gun();
            gun.Identity.UnitId = AtlasColossusFactory.UnitId;
            gun.Space.BodyHeight = ColossusMounts.BodyHeight;
            gun.Weapon.Range = 40;
            var target = Gun();
            target.Space.BodyHeight = 0;
            var to = At(8 + mount.Ring.x, mount.RestHeight, 40);
            Assert.IsFalse(LandCombatSystem.CanAimAtVisibleTarget(ref blob.Value, gun,
                At(8, gun.Space.HalfHeight, 8), target, to, IntelMask.Optical));
            to.Elevation += .25f;
            Assert.IsTrue(LandCombatSystem.CanAimAtVisibleTarget(ref blob.Value, gun,
                At(8, gun.Space.HalfHeight, 8), target, to, IntelMask.Optical));
        }

        [Test]
        public void DiagonalRidgeBlocksBetweenClearCellEdges()
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<MapBlueprintBlob>();
            root.Size = new int2(1);
            root.CellSize = 4;
            root.HeightField.Size = new int2(4);
            var heights = builder.Allocate(ref root.HeightField.Heights, 25);
            heights[0] = heights[6] = 256;
            var macros = builder.Allocate(ref root.HeightField.Macros, 1);
            macros[0] = new TerrainMacroCell { MaxY = 2 };
            using var blob = builder.CreateBlobAssetReference<MapBlueprintBlob>(Allocator.Persistent);
            // (0,1) 到 (1,0) 的两端都在谷底，中间越过高 2 米的对角脊线。
            Assert.IsTrue(MapQuery.TryGetBallisticTerrainHit(ref blob.Value, new float3(0, 1, 1),
                new float3(1, 0, -1), 0, 1, out float t));
            Assert.That(t, Is.EqualTo(.25f).Within(.00001f));
        }

        [Test]
        public void CoplanarCliffAndParabolaUseFirstIntersection()
        {
            using var blob = Cliff();
            Assert.IsTrue(MapQuery.TryGetBallisticTerrainHit(ref blob.Value, new float3(4, 8, 2),
                float3.zero, 4, 2, out float time));
            Assert.That(time, Is.EqualTo(1).Within(.00001f));
            Assert.IsTrue(MapQuery.TryGetBallisticTerrainHit(ref blob.Value, new float3(1, 5, 2),
                new float3(6, 0, 0), 0, 1, out time));
            Assert.That(time, Is.EqualTo(.5f).Within(.00001f));
        }

        [Test]
        public void OpticalSelectsUpperStructureAtHorizontalRangeLimit()
        {
            using var blob = Cliff();
            var gun = Gun();
            var from = At(1, 5);
            var to = At(7, 7);
            Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref blob.Value, gun, from, gun, to,
                IntelMask.Optical, 0, out var origin, out var velocity, out float duration));
            Assert.That(Ballistics.Position(origin, velocity, 0, duration).y, Is.EqualTo(7.8f).Within(.0001f));
            Assert.IsFalse(LandCombatSystem.CanAimAtVisibleTarget(ref blob.Value, gun, from, gun, to, IntelMask.Radar));
            Assert.IsFalse(LandCombatSystem.CanAimAtVisibleTarget(ref blob.Value, gun, from, gun,
                At(7.01f, 7), IntelMask.Optical));
            using var legacy = Cliff(false);
            Assert.IsFalse(LandCombatSystem.CanAimAtVisibleTarget(ref legacy.Value, gun, from, gun, to, IntelMask.Optical));
        }

        [Test]
        public void BlockedLowArcNeverSwitchesToHighArc()
        {
            using var blob = Cliff();
            var gun = Gun();
            gun.Weapon.Gravity = 10;
            var target = Gun();
            target.Space.BodyHeight = .1f;
            var from = At(1, 5);
            var to = At(7, 6.1f);
            Assert.IsFalse(LandCombatSystem.CanAimAtVisibleTarget(ref blob.Value, gun, from, target, to, IntelMask.Optical));
            gun.Weapon.Mode = WeaponMode.Indirect;
            Assert.IsTrue(LandCombatSystem.CanAimAtVisibleTarget(ref blob.Value, gun, from, target, to, IntelMask.Optical));
        }

        [Test]
        public void ColossusUsesMountOriginAndRejectsExcessPitch()
        {
            using var blob = Sea();
            var gun = Gun();
            gun.Identity.UnitId = AtlasColossusFactory.UnitId;
            gun.Space.BodyHeight = ColossusMounts.BodyHeight;
            gun.Weapon.Range = 40;
            var from = At(8, gun.Space.HalfHeight, 8);
            var mount = ColossusMounts.Get(0);
            var to = At(8 + mount.Ring.x, mount.RestHeight, 40);
            Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref blob.Value, gun, from, Gun(), to,
                IntelMask.Optical, 0, out var origin, out _, out _));
            Assert.That(math.distance(origin, new float3(8, 0, 8) + mount.LocalMuzzle(0, 0)), Is.LessThan(.0001f));
            to.Elevation = 25;
            Assert.IsFalse(LandCombatSystem.CanAimAtVisibleTarget(ref blob.Value, gun, from, Gun(), to, IntelMask.Optical));
        }

        [Test]
        public void PartlySubmergedHullOffersSeparateAimHeights()
        {
            using var blob = Sea();
            var target = Gun();
            target.Identity.UnitId = AtlasColossusFactory.UnitId;
            target.Space.BodyHeight = ColossusMounts.BodyHeight;
            var gun = Gun();
            var to = At(7, 3);
            Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref blob.Value, gun, At(1, 5), target, to,
                IntelMask.Optical, 0, out var start, out var v, out float time));
            Assert.Greater(Ballistics.Position(start, v, 0, time).y, blob.Value.WaterY);
            gun.Identity.Domain = CombatDomain.Submerged;
            gun.Weapon.TargetDomains = CombatDomainMask.Submerged;
            gun.Weapon.Waterborne = true;
            Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref blob.Value, gun, At(1, 1), target, to,
                IntelMask.Optical, 0, out start, out v, out time));
            Assert.Less(Ballistics.Position(start, v, 0, time).y, blob.Value.WaterY);
            Assert.IsFalse(LandCombatSystem.CanAimAtVisibleTarget(ref blob.Value, gun, At(1, 1), target,
                At(7, 6), IntelMask.Optical));
        }
    }
}

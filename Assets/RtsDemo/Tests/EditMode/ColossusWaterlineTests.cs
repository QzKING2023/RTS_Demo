using System;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class ColossusWaterlineTests
    {
        // 两岸之间的海床沿 +Z 升高，车头朝 +Z。两个固定目标分别在右岸和水道上空。
        static CombatTestWorld Channel(bool armed, bool radar = false)
        {
            var cells = new MapCell[36 * 24];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i % 36 is < 10 or >= 26 ? ElevationTier.Plains :
                    i / 36 < 8 ? ElevationTier.Seabed : ElevationTier.Shallows);
            var map = new MapBlueprint(new int2(36, 24), 4, new MapElevations(-1.2f, .6f, 3, 4, 6),
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: true);
            var setup = new MatchSetup { Seats = new[] {
                CombatTestWorld.Funded(0, 4, 18, 175, 122),
                CombatTestWorld.Funded(4, 31, 18, 175, 111, 131)
            } };
            var world = new CombatTestWorld(map, setup, a =>
            {
                a.Combat.MoveSpeed = 0;
                a.Combat.OpticalRange = 0;
                if (!armed || a.UnitId != 122) { a.Weapon = default; return; }
                a.Combat.OpticalRange = radar ? 0 : 40;
                a.Combat.RadarRange = 40;
                // 只消除转炮等待，保留六个炮位各自的仰俯角、射程、弹速与齐射数。
                a.Weapon.TurnRate = 1000;
                for (int i = 0; i < a.AdditionalWeapons.Length; i++)
                    a.AdditionalWeapons[i].TurnRate = 1000;
            });
            world.Place(world.Units[1], 72, 32);
            world.Place(world.Units[3], 106, 37);
            world.Place(world.Units[4], 88, 32);
            if (radar)
            {
                // 让真实高度刻意偏离公开名义高度，防止误读目标姿态仍碰巧通过。
                var tank = world.Pose(3);
                tank.Elevation = 8;
                world.Manager.SetComponentData(world.Units[3], tank);
                var plane = world.Pose(4);
                plane.Elevation = 14;
                world.Manager.SetComponentData(world.Units[4], plane);
            }
            return world;
        }

        [Test]
        public void EachMuzzleRequiresStrictlyPositiveWaterClearance()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            Assert.IsTrue(catalog.Value.TryGetById(122, out var def));
            var cells = new MapCell[12 * 12];
            Array.Fill(cells, new MapCell(ElevationTier.Shallows));
            var pose = new UnitPose { Position = new float2(24, 12), Elevation = def.Space.HalfHeight };
            for (int i = 0; i < ColossusMounts.Count; i++)
            {
                var gun = def;
                if (i > 0) gun.Weapon = catalog.Value.GetAdditionalWeapon(def, i);
                var mount = ColossusMounts.Get(i);
                var map = new MapBlueprint(new int2(12), 4, new MapElevations(-11, 0, mount.RestHeight, 4, 6),
                    MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeHeightField: true);
                using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
                var target = new UnitDefinitionBlob
                {
                    Identity = new UnitIdentity { Domain = i < 4 ? CombatDomain.Land : CombatDomain.Air },
                    Space = new UnitSpace { Band = i < 4 ? HeightBand.Ground : HeightBand.HighAir }
                };
                var to = new UnitPose { Position = new float2(24 + mount.Ring.x, 40), Elevation = map.WaterY };
                Assert.IsFalse(LandCombatSystem.TryGetVisibleShot(ref blob.Value, gun, pose, target, to,
                    IntelMask.Optical, i, out var level, out _, out _));
                Assert.AreEqual(map.WaterY, level.y);
                to.Elevation += .25f;
                Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref blob.Value, gun, pose, target, to,
                    IntelMask.Optical, i, out var raised, out _, out _));
                Assert.Greater(raised.y, map.WaterY);
            }
        }

        [Test]
        public void SealedBayLeavesExposedTurretsTracking()
        {
            using var world = Channel(true);
            var unit = world.Units[1];
            using var view = new EditMode.AtlasBattlefieldAppearanceTests.View(world);
            view.Attach(unit);
            world.Step(2);
            view.Draw();
            var model = (AtlasColossusStudyAppearance)view.Model(unit);
            Assert.IsTrue(model.Motion.TransportPose);
            Assert.IsTrue(model.Motion.ColossusMountsIndependent);
            Assert.AreEqual(UnityEngine.Quaternion.identity, model.Ramp.localRotation);
            Assert.AreEqual(model.LeftClosed, model.LeafL.localPosition);
            Assert.Greater(UnityEngine.Quaternion.Angle(UnityEngine.Quaternion.identity,
                model.FrontLeft.Ring.localRotation), 45);
            Assert.Greater(UnityEngine.Quaternion.Angle(UnityEngine.Quaternion.identity,
                model.LeftAA.Ring.localRotation), 45);
            Assert.IsFalse(model.Motion.Mount(2).Tracking);
        }

        [Test]
        public void UphillMountsFireIndependentlyAndStopOnReverse() => CheckMounts(false);

        [Test]
        public void RadarUsesTheSameTiltedMuzzlesWithoutHiddenHeight() => CheckMounts(true);

        static void CheckMounts(bool radar)
        {
            using var world = Channel(true, radar);
            Assert.IsTrue(world.Catalog.TryGetById(122, out var def));
            var pose = world.Pose(1);
            Assert.IsTrue(MovementSupport.TryGet(ref world.Map, def, pose, out var support));
            Assert.IsTrue(support.Allowed);
            Assert.Less(support.Normal.z, -.15f);
            Assert.IsTrue(AtlasColossusFactory.IsWading(ref world.Map, def, pose));
            var rotation = MovementSupport.Rotation(pose.HeadingRadians, support.Normal);
            float3 chassis = new(pose.Position.x, pose.BottomY(def.Space), pose.Position.y);
            world.Step();
            var fired = new int[6];
            foreach (var shot in world.Manager.GetBuffer<Projectile>(world.Match))
            {
                Assert.AreEqual(radar, shot.AnonymousAim);
                Assert.AreEqual(world.State.Tick, shot.LaunchTick);
                int i = shot.MountIndex;
                fired[i]++;
                float3 v = math.rotate(math.inverse(rotation), shot.Velocity);
                float yaw = math.atan2(v.x, v.z);
                float pitch = math.atan2(v.y, math.length(v.xz));
                var mount = ColossusMounts.Get(i);
                Assert.That(math.degrees(pitch), Is.InRange(mount.MinPitchDegrees, mount.MaxPitchDegrees));
                float3 expected = chassis + math.rotate(rotation, mount.LocalMuzzle(yaw, pitch));
                Assert.Less(math.distance(expected, shot.Origin), .0001f);
                Assert.Greater(shot.Origin.y, world.Map.WaterY);
                if (radar)
                    Assert.AreEqual(i < 4 ? 4.6f : def.Flight.HighY, shot.PositionAt(shot.AimDuration).y, .0001f);
            }
            // 此姿态前炮和两座防空炮出水，后炮仍没入水中。顺序只适用于这组目标和坡度。
            CollectionAssert.AreEqual(new[] { 3, 3, 0, 0, 1, 1 }, fired);
            var unit = world.Units[1];
            var state = world.Manager.GetComponentData<WeaponState>(unit);
            Assert.AreEqual(0, state.Additional[1].TargetId);
            Assert.AreEqual(0, state.Additional[2].TargetId);

            // 沿原朝向倒退，逐段校验整车支撑。清空冷却，让下一刻的停火只能由射界决定。
            float2 back = new(72, 22);
            var site = DomainMovement.Sweep(ref world.Map, def, pose, back, pose.HeadingRadians);
            Assert.IsTrue(site.Allowed, $"{site.Reason} {site.BlockedAt}");
            pose.Position = back;
            pose.Elevation = site.Center.y;
            Assert.Greater(pose.TopY(def.Space), world.Map.WaterY);
            world.Manager.SetComponentData(unit, pose);
            state.NextFireTick = 0;
            for (int i = 0; i < state.Additional.Length; i++)
            {
                var mount = state.Additional[i];
                mount.NextFireTick = 0;
                state.Additional[i] = mount;
            }
            world.Manager.SetComponentData(unit, state);
            uint before = world.State.NextShotId;
            world.Step();
            foreach (int index in new[] { 3, 4 })
            {
                var echo = world.Manager.GetComponentData<TeamIntel>(world.Units[index]).Team0;
                Assert.AreNotEqual(IntelMask.None, echo.Mask & (radar ? IntelMask.Radar : IntelMask.Optical));
            }
            Assert.AreEqual(before, world.State.NextShotId);
            state = world.Manager.GetComponentData<WeaponState>(unit);
            Assert.AreEqual(0, state.TargetId);
            foreach (var mount in state.Additional) Assert.AreEqual(0, mount.TargetId);
        }

        [Test]
        public void SurfaceAndUnderwaterStructureShotsDamageOneHullOnceEach()
        {
            using var world = Channel(false);
            Assert.IsTrue(world.Catalog.TryGetById(122, out var hull));
            var target = world.Units[1];
            float hp = world.Manager.GetComponentData<Health>(target).Current;
            world.Manager.AddBuffer<ProjectileEvidence>(world.Match);
            var shots = world.Manager.GetBuffer<Projectile>(world.Match);
            for (int i = 0; i < 2; i++)
            {
                bool torpedo = i == 1;
                var gun = new UnitDefinitionBlob
                {
                    Identity = new UnitIdentity { Domain = torpedo ? CombatDomain.Submerged : CombatDomain.Land },
                    Weapon = new WeaponProfile { Mode = WeaponMode.Direct, Speed = 600, Range = 24,
                        Waterborne = torpedo, TargetDomains = torpedo ? CombatDomainMask.Submerged : CombatDomainMask.Land }
                };
                var from = new UnitPose { Position = new float2(60, 32), Elevation = torpedo ? 1 : 5 };
                Assert.IsTrue(LandCombatSystem.TryGetVisibleShot(ref world.Map, gun, from, hull, world.Pose(1),
                    IntelMask.Optical, 0, out var origin, out var velocity, out float time));
                float aimY = Ballistics.Position(origin, velocity, 0, time).y;
                Assert.AreEqual(LandCombatSystem.StructureHeight(hull, world.Pose(1), torpedo ? 0 : 1), aimY, .0001f);
                Assert.IsTrue(torpedo ? aimY < world.Map.WaterY : aimY > world.Map.WaterY);
                shots.Add(new Projectile { ShotId = (uint)i + 1, Team = 1, LaunchTick = world.State.Tick + 1,
                    Origin = origin, Velocity = velocity, Lifetime = 1, Damage = torpedo ? 7 : 3,
                    SplashRadius = 8, Waterborne = torpedo, TargetDomains = gun.Weapon.TargetDomains });
            }
            world.Step();
            var hits = world.Manager.GetBuffer<ProjectileEvidence>(world.Match);
            Assert.AreEqual(2, hits.Length);
            Assert.AreNotEqual(hits[0].Shot, hits[1].Shot);
            foreach (var hit in hits)
            {
                Assert.AreEqual(ProjectileEvent.Hit, hit.Kind);
                Assert.AreEqual(world.Manager.GetComponentData<SimId>(target).Value, hit.Target);
                Assert.IsFalse(hit.Splash);
                Assert.AreEqual(hit.Shot == 1 ? 3 : 7, hit.Damage);
                Assert.IsTrue(hit.Shot == 1 ? hit.Point.y > world.Map.WaterY : hit.Point.y < world.Map.WaterY);
            }
            Assert.AreEqual(hp - 10, world.Manager.GetComponentData<Health>(target).Current);
        }
    }
}

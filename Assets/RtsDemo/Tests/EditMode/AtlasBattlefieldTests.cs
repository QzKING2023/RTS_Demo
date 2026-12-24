using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasBattlefieldTests
    {
        [Test]
        public void HullsRespectTheKeelAndDiversShareOnlyTheDeepChannel()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2), CombatTestWorld.Funded(4, 12, 3)
            });
            var cells = new MapCell[12 * 6];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i % 12 < 6 ? ElevationTier.Shallows : ElevationTier.Seabed);
            var shape = new int2(12, 6);
            using var sea = MapBlueprintBlob.Create(new MapBlueprint(shape, 4, MapElevations.Default,
                MapSymmetry.MirrorX, cells, System.Array.Empty<int2>()), Allocator.Persistent);
            using var inlet = MapBlueprintBlob.Create(new MapBlueprint(shape, 4, new MapElevations(-11, 1.8f, 3, 4, 6),
                MapSymmetry.MirrorX, cells, System.Array.Empty<int2>()), Allocator.Persistent);
            var shallow = new float2(10, 10);
            var deep = new float2(34, 10);
            Assert.That(world.Catalog.TryGetById(142, out var destroyer));
            Assert.That(world.Catalog.TryGetById(119, out var battleship));
            Assert.That(world.Catalog.TryGetById(104, out var submarine));
            Assert.That(world.Catalog.TryGetById(120, out var nuclear));
            Assert.That(world.Catalog.TryGetById(118, out var mech));
            Assert.That(world.Catalog.TryGetById(111, out var tank));
            Assert.That(UnitPlacement.At(ref inlet.Value, destroyer, shallow).Allowed);
            Assert.That(UnitPlacement.At(ref inlet.Value, battleship, shallow).Allowed, Is.False);
            var surface = UnitPlacement.At(ref sea.Value, battleship, deep);
            Assert.That(surface.BottomY, Is.EqualTo(1.9f).Within(.0001f));
            Assert.That(UnitPlacement.At(ref sea.Value, submarine, shallow).Allowed);
            Assert.That(UnitPlacement.At(ref sea.Value, nuclear, shallow).Allowed, Is.False);
            var submerged = UnitPlacement.At(ref sea.Value, nuclear, deep);
            Assert.That(submerged.Center.y, Is.EqualTo(-6));
            Assert.That(submerged.Allowed);
            Assert.That(UnitPlacement.At(ref sea.Value, tank, shallow).Allowed, Is.False);
            var walker = UnitPlacement.At(ref sea.Value, mech, shallow);
            Assert.That(walker.Space.Band, Is.EqualTo(HeightBand.Shallow));
            Assert.That(walker.BottomY, Is.EqualTo(-3));
            var crossing = new UnitOccupancy(mech, walker);
            Assert.That(crossing.Conflicts(new UnitOccupancy(submarine, UnitPlacement.At(ref sea.Value, submarine, shallow))));
            Assert.That(crossing.Conflicts(new UnitOccupancy(battleship, UnitPlacement.At(ref sea.Value, battleship, shallow))), Is.False);
            Assert.That(UnitPlacement.Sweep(ref sea.Value, mech, shallow, deep).Allowed, Is.False,
                "浅滩和海床之间没有连续坡面时，机甲不能跨过断崖。");
        }

        [Test]
        public void AdditionalMountsRejectInvalidProfilesAndFireTheAuthoredRounds()
        {
            Assert.That(() =>
            {
                using var invalid = UnitCatalogAndVisualTests.BakeCatalog(unit =>
                {
                    if (unit.UnitId == 122) unit.AdditionalWeapons[0].Speed = float.NaN;
                });
            }, Throws.ArgumentException.With.Message.Contains("weapon"));
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 122),
                CombatTestWorld.Funded(4, 19, 19)
            }, 24, 24, configure: unit =>
            {
                if (unit.UnitId == 122) unit.AdditionalWeapons[0].Damage = 1234;
            });
            world.Place(world.Units[1], 42, 22);
            world.Place(world.Units[2], 42, 50);
            world.Step();
            int rounds = 0;
            foreach (var shot in world.Manager.GetBuffer<Projectile>(world.Match))
            {
                if (shot.MountIndex != 1) continue;
                Assert.That(shot.Damage, Is.EqualTo(1234));
                rounds++;
            }
            Assert.That(rounds, Is.EqualTo(3));
        }

        internal static CombatTestWorld ColossusCoast(float shallows = -3, ushort walker = 122, ushort target = 129,
            bool radarOnly = false)
        {
            var cells = new MapCell[28 * 24];
            for (int z = 0; z < 24; z++)
            for (int x = 0; x < 28; x++)
                cells[z * 28 + x] = new MapCell(z >= 8 || x < 13 ? ElevationTier.Plains :
                    x < 18 ? ElevationTier.Shallows : ElevationTier.Seabed);
            var map = new MapBlueprint(new int2(28, 24), 4,
                new MapElevations(-11, shallows, 3, 4, 6), MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>());
            var world = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, walker),
                CombatTestWorld.Funded(4, 23, 19, 175, target)
            } }, unit =>
            {
                if (unit.UnitId == 129 || radarOnly && unit.UnitId == target) unit.Combat.MoveSpeed = 0;
                if (radarOnly && unit.UnitId == 122)
                {
                    unit.Combat.OpticalRange = 0;
                    unit.Combat.RadarRange = 32;
                }
            });
            var seats = world.Manager.AddBuffer<AiControlledSeat>(world.Match);
            seats.Add(new AiControlledSeat { SeatIndex = 0 });
            seats.Add(new AiControlledSeat { SeatIndex = 4 });
            return world;
        }

        [Test]
        public void ColossusIsFullySubmergedInSixMetresAndFiresAgainOnLand()
        {
            using var world = ColossusCoast();
            var unit = world.Units[1];
            Assert.That(world.Catalog.TryGetById(122, out var def));
            Assert.That(def.Identity.WalksOnSeabed);
            Assert.That(def.Combat.MaxHealth, Is.EqualTo(110000));
            var pose = world.Pose(1);
            pose.HeadingRadians = math.PI;
            world.Manager.SetComponentData(unit, pose);

            Assert.That(def.Space.BodyHeight, Is.EqualTo(5.72f));
            var shallow = UnitPlacement.At(ref world.Map, def, new float2(62, 22));
            Assert.That(shallow.BottomY, Is.EqualTo(-3).Within(.0001f));
            Assert.That(shallow.TopY, Is.EqualTo(world.Map.WaterY - .28f).Within(.0001f));
            Check(62, CombatDomain.Submerged, HeightBand.Shallow, false);
            Check(82, CombatDomain.Submerged, HeightBand.Shallow, false);
            Check(42, CombatDomain.Land, HeightBand.Ground, true);

            void Check(float x, CombatDomain domain, HeightBand band, bool fires)
            {
                // 保持敌方核心和飞机在炮口正前方，车体背对目标。
                world.Place(unit, x, 22);
                world.Place(world.Units[2], x, 50);
                world.Place(world.Units[3], x, 40);
                var site = UnitPlacement.At(ref world.Map, def, world.Pose(1).Position);
                Assert.That(site.Allowed);
                Assert.That(site.Space.Band, Is.EqualTo(band));
                world.Step();
                Assert.That(world.Manager.GetComponentData<UnitIdentity>(unit).Domain, Is.EqualTo(domain));
                Assert.That(world.Pose(1).HeadingRadians, Is.EqualTo(math.PI));
                var state = world.Manager.GetComponentData<WeaponState>(unit);
                Assert.That(state.ShotCount, Is.EqualTo(fires ? 1 : 0));
                Assert.That(state.Additional.Length, Is.EqualTo(5));
                foreach (var mount in state.Additional)
                    Assert.That(mount.ShotCount, Is.EqualTo(fires ? 1 : 0));
            }
        }

        [Test]
        public void SubmergedColossusAdvancesWithoutLockingOrTurningAnyMount()
        {
            using var world = ColossusCoast();
            var manager = world.Manager;
            var unit = world.Units[1];
            // 让巨像自主追击。友方核心提供目视，敌方核心固定在同一片浅滩上方，
            // 排除岸壁挡弹或无路可走造成的假阳性。
            manager.GetBuffer<AiControlledSeat>(world.Match).RemoveAt(0);
            world.Place(world.Units[0], 46, 6);
            world.Place(unit, 62, 22);
            world.Place(world.Units[2], 62, 6);
            world.Place(world.Units[3], 62, 14);
            manager.SetComponentData(unit, new LandOrder { FocusVisibleCore = true, CorePosition = world.Pose(2).Position });
            manager.SetComponentData(unit, new UnitTurretYaw { WorldYawRadians = .5f });
            var initial = new WeaponState { TargetId = 3 };
            for (int i = 0; i < 5; i++)
                initial.Additional.Add(new WeaponMount { TargetId = 3, WorldYawRadians = .5f });
            manager.SetComponentData(unit, initial);
            world.Step();
            var contact = manager.GetComponentData<TeamIntel>(world.Units[2]).Team0;
            Assert.That(contact.Mask & IntelMask.Optical, Is.EqualTo(IntelMask.Optical));
            Assert.That(world.Pose(1).Position.y, Is.LessThan(22f));
            var weapons = manager.GetComponentData<WeaponState>(unit);
            Assert.That(weapons.TargetId, Is.Zero);
            Assert.That(weapons.ShotCount, Is.Zero);
            Assert.That(manager.GetComponentData<UnitTurretYaw>(unit).WorldYawRadians, Is.EqualTo(.5f));
            Assert.That(weapons.Additional.Length, Is.EqualTo(5));
            foreach (var mount in weapons.Additional)
            {
                Assert.That(mount.TargetId, Is.Zero);
                Assert.That(mount.ShotCount, Is.Zero);
                Assert.That(mount.WorldYawRadians, Is.EqualTo(.5f));
            }
        }

        [Test]
        public void WadingColossusSkipsLowNearTargetAndFiresAtHigherDistantCore()
        {
            using var world = ColossusCoast(-1, target: 106);
            var unit = world.Units[1];
            world.Place(unit, 62, 22);
            world.Place(world.Units[2], 62, 42);
            world.Place(world.Units[3], 62, 10);
            // 近处两栖工程兵与远处核心均在视野内。瞄向工程兵时主炮仍没入水中。
            Assert.That(world.Catalog.TryGetById(122, out var def));
            var muzzle = ColossusMounts.Get(0);
            var pose = world.Pose(1);
            float bottom = pose.BottomY(def.Space);
            float Pitch(int index) => math.atan2(world.Pose(index).Elevation - bottom - muzzle.RestHeight,
                math.distance(world.Pose(index).Position, pose.Position));
            Assert.That(muzzle.ClearsWater(bottom, world.Map.WaterY, math.PI, Pitch(3)), Is.False);
            Assert.That(muzzle.ClearsWater(bottom, world.Map.WaterY, 0, Pitch(2)), Is.True);
            world.Step();
            foreach (int i in new[] { 2, 3 })
                Assert.That(world.Manager.GetComponentData<TeamIntel>(world.Units[i]).Team0.Mask & IntelMask.Optical,
                    Is.EqualTo(IntelMask.Optical));
            var weapons = world.Manager.GetComponentData<WeaponState>(unit);
            Assert.That(weapons.TargetId, Is.EqualTo(3));
            Assert.That(weapons.ShotCount, Is.EqualTo(1));
            for (int i = 0; i < 3; i++)
            {
                Assert.That(weapons.Additional[i].TargetId, Is.EqualTo(3));
                Assert.That(weapons.Additional[i].ShotCount, Is.EqualTo(1));
            }
        }

        [Test]
        public void ColossusRadarAimsAtNominalTankHeightOnDryGround()
        {
            CheckColossusRadarTrajectory(111, 0, 4.6f, 6.5f);
        }

        [Test]
        public void ColossusRadarAimsAtNominalAirHeightOnDryGround()
        {
            CheckColossusRadarTrajectory(131, 4, 9, 5.5f);
        }

        static void CheckColossusRadarTrajectory(ushort target, int mount, float expectedY, float hiddenY)
        {
            var normal = Fire(expectedY);
            var changed = Fire(hiddenY);
            Assert.That(changed.Origin, Is.EqualTo(normal.Origin));
            Assert.That(changed.Velocity, Is.EqualTo(normal.Velocity));
            Assert.That(changed.AimDuration, Is.EqualTo(normal.AimDuration));
            var end = normal.PositionAt(normal.AimDuration);
            Assert.That(math.distance(end.xz, normal.AimPosition), Is.LessThan(.0001f));
            Assert.That(end.y, Is.EqualTo(expectedY).Within(.0001f));

            Projectile Fire(float elevation)
            {
                using var world = ColossusCoast(target: target, radarOnly: true);
                world.Place(world.Units[1], 42, 22);
                world.Place(world.Units[3], 42, 46);
                var pose = world.Pose(3);
                pose.Elevation = elevation;
                world.Manager.SetComponentData(world.Units[3], pose);
                world.Step();
                Assert.That(world.Manager.GetComponentData<TeamIntel>(world.Units[3]).Team0.Mask, Is.EqualTo(IntelMask.Radar));
                foreach (var shot in world.Manager.GetBuffer<Projectile>(world.Match))
                {
                    if (shot.SourceId != 2 || shot.MountIndex != mount) continue;
                    Assert.That(shot.AnonymousAim, Is.True);
                    Assert.That(shot.AimPosition, Is.EqualTo(pose.Position));
                    return shot;
                }
                Assert.Fail("实验级巨像未向雷达回波开火。");
                return default;
            }
        }

        [Test]
        public void ColossusRadarUsesPublicPitchForBothAirGunsAtWaterline()
        {
            // 同一水平回波下改变真实高度。两座防空炮只按公开名义仰角判断出水。
            foreach (float bed in new[] { -.65f, -1f })
            foreach (float hiddenY in new[] { 4.5f, 14f })
            {
                using var world = ColossusCoast(bed, radarOnly: true);
                world.Place(world.Units[1], 62, 10);
                world.Place(world.Units[3], 62, 22);
                var pose = world.Pose(3);
                pose.Elevation = hiddenY;
                world.Manager.SetComponentData(world.Units[3], pose);
                world.Step();
                var manager = world.Manager;
                Assert.That(manager.GetComponentData<TeamIntel>(world.Units[3]).Team0.Mask, Is.EqualTo(IntelMask.Radar));
                var weapons = manager.GetComponentData<WeaponState>(world.Units[1]);
                bool fires = bed > -1f;
                for (int i = 3; i < 5; i++)
                {
                    Assert.That(weapons.Additional[i].TargetId, Is.EqualTo(fires ? 4 : 0));
                    Assert.That(weapons.Additional[i].ShotCount, Is.EqualTo(fires ? 1 : 0));
                }
            }
        }

        [Test]
        public void ColossusMountsMatchCatalogAndRequirePositiveWaterClearance()
        {
            using var world = ColossusCoast();
            Assert.That(world.Catalog.TryGetById(122, out var def));
            Assert.That(ColossusMounts.Observation.y, Is.EqualTo(def.Space.BodyHeight));
            Assert.That(ColossusMounts.HullTarget.y, Is.InRange(0f, def.Space.BodyHeight));
            for (int i = 0; i < ColossusMounts.Count; i++)
            {
                var mount = ColossusMounts.Get(i);
                var weapon = i == 0 ? def.Weapon : world.Catalog.GetAdditionalWeapon(def, i);
                Assert.That(mount.RestHeight, Is.EqualTo(weapon.MuzzleHeight));
                Assert.That(mount.RestHeight, Is.EqualTo(i < 4 ? 3.78f : 3.163221f).Within(.00001f));
                Assert.That(mount.ClearsWater(0, mount.RestHeight, 0, 0), Is.False);
                Assert.That(mount.ClearsWater(0, mount.RestHeight, 0, math.radians(1)), Is.True);
                Assert.That(mount.ClearsWater(-3, 3, math.PI, math.PI / 2), Is.False);
            }
        }

        [Test]
        public void ColossusCanFireWhileItsProductionLineIsUnderWater()
        {
            using var world = ColossusCoast(1);
            world.Place(world.Units[1], 62, 22);
            world.Place(world.Units[2], 62, 50);
            world.Place(world.Units[3], 62, 40);
            Assert.That(world.Catalog.TryGetById(122, out var def));
            Assert.That(AtlasColossusFactory.IsWading(ref world.Map, def, world.Pose(1)));
            world.Step();
            var weapons = world.Manager.GetComponentData<WeaponState>(world.Units[1]);
            Assert.That(weapons.ShotCount, Is.EqualTo(1));
            Assert.That(weapons.Additional.Length, Is.EqualTo(5));
            foreach (var mount in weapons.Additional) Assert.That(mount.ShotCount, Is.EqualTo(1));
        }

        [Test]
        public void WadingSiegeMechCannotSettleEvenWithItsTopExposed()
        {
            using var world = ColossusCoast(1, 118);
            var mech = world.Units[1];
            world.Place(mech, 62, 22);
            world.Place(world.Units[2], 62, 42);
            world.Step();
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(mech).Domain, Is.EqualTo(CombatDomain.Land));
            Assert.That(world.Manager.GetComponentData<WeaponState>(mech).StillTicks, Is.Zero);
            world.Place(mech, 42, 22);
            world.Step(2);
            Assert.That(world.Manager.GetComponentData<WeaponState>(mech).StillTicks, Is.Positive);
        }

        [Test]
        public void FourTurretsLaunchTwelveIndependentRoundsWhileBothAirGunsFire()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 122),
                CombatTestWorld.Funded(4, 19, 19, 175, 122, 129)
            }, 24, 24);
            var manager = world.Manager;
            var seats = manager.AddBuffer<AiControlledSeat>(world.Match);
            seats.Add(new AiControlledSeat { SeatIndex = 0 });
            seats.Add(new AiControlledSeat { SeatIndex = 4 });
            world.Place(world.Units[1], 42, 22);
            world.Place(world.Units[3], 42, 50);
            world.Place(world.Units[4], 42, 40);
            world.Step();
            var rounds = new int[6];
            foreach (var shot in manager.GetBuffer<Projectile>(world.Match))
            {
                if (shot.SourceId != 2) continue;
                rounds[shot.MountIndex]++;
                Assert.That(shot.Damage, Is.EqualTo(shot.MountIndex < 4 ? 1800 : 240));
            }
            Assert.That(rounds, Is.EqualTo(new[] { 3, 3, 3, 3, 1, 1 }));
            world.Step(16);
            Assert.That(manager.GetComponentData<Health>(world.Units[3]).Current, Is.EqualTo(88400));
            Assert.That(manager.HasComponent<Health>(world.Units[4]), Is.False);
        }

        [Test]
        public void ABlindArtilleryOrderUsesThePublicTerrainAndNeverLocksTheHiddenUnit()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 160),
                CombatTestWorld.Funded(4, 18, 17)
            }, 24, 24);
            var manager = world.Manager;
            var gun = world.Units[1];
            manager.AddBuffer<ProjectileEvidence>(world.Match);
            world.Place(gun, 22, 18);
            world.Place(world.Units[2], 22, 62);
            world.Step();
            Assert.That(world.State.NextShotId, Is.Zero);
            manager.SetComponentData(gun, new LandOrder { AttackGround = true, GroundPosition = new float2(22, 62) });
            world.Step();
            Assert.That(world.State.NextShotId, Is.EqualTo(1));
            Assert.That(manager.GetComponentData<WeaponState>(gun).TargetId, Is.Zero);
            var shot = manager.GetBuffer<Projectile>(world.Match)[0];
            var launch = manager.GetBuffer<ProjectileEvidence>(world.Match)[0];
            Assert.That(launch.Kind, Is.EqualTo(ProjectileEvent.Launch));
            Assert.That(launch.Target, Is.Zero);
            Assert.That(launch.Position, Is.EqualTo(new float2(22, 62)));
            Assert.That(launch.Contact, Is.EqualTo(IntelMask.None));
            Assert.That(launch.Destroyed, Is.False);
            Assert.That(shot.AimDuration, Is.EqualTo(2).Within(.001));
            Assert.That(shot.PositionAt(2).y, Is.EqualTo(world.Pose(2).Elevation - 3.3f).Within(.001));
            bool hit = false;
            for (int step = 0; step < 61 && !hit; step++)
            {
                world.Step();
                foreach (var record in manager.GetBuffer<ProjectileEvidence>(world.Match))
                {
                    if (record.Kind != ProjectileEvent.Hit || record.Shot != launch.Shot) continue;
                    Assert.That(record.Target, Is.EqualTo(manager.GetComponentData<SimId>(world.Units[2]).Value));
                    Assert.That(record.Destroyed, Is.False);
                    hit = true;
                }
            }
            Assert.That(hit, Is.True);
            Assert.That(manager.GetComponentData<Health>(world.Units[2]).Current, Is.EqualTo(3050));
            Assert.That(manager.GetComponentData<TeamIntel>(world.Units[2]).Team0.Mask, Is.EqualTo(IntelMask.None));
        }

        [Test]
        public void DeliveredTankAcquiresAVisibleCoreAndItsFirstRoundDealsDamage()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 12, 3)
            });
            var manager = world.Manager;
            var target = world.Units[2];
            world.Place(world.Units[0], 10, 14);
            world.Place(world.Units[1], 22, 14);
            world.Place(target, 46, 14);
            manager.AddBuffer<ProductionDelivery>(world.Match);
            manager.AddBuffer<ProjectileEvidence>(world.Match);
            manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetUnitId = 111, NewOrderId = 1, ExitPosition = new float2(34, 14)
            });
            world.StepEconomy(300);
            var delivery = manager.GetBuffer<ProductionDelivery>(world.Match);
            Assert.That(delivery.Length, Is.EqualTo(1));
            var tank = delivery[0].Unit;
            uint id = delivery[0].SimId;
            Assert.That(manager.GetComponentData<UnitIdentity>(tank).UnitId, Is.EqualTo(111));
            Assert.That(manager.HasComponent<FactoryEgress>(tank), Is.True);
            Assert.That(manager.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(manager.GetComponentData<WeaponState>(tank).ShotCount, Is.Zero);
            using var view = new EditMode.AtlasBattlefieldAppearanceTests.View(world, 0);
            view.Attach(world.Units[1]);
            view.Attach(tank);
            view.Draw();
            var firstModel = view.Model(tank);
            Assert.That(firstModel, Is.Not.Null);
            Assert.That(firstModel.UnitId, Is.EqualTo(111));
            float exitX = firstModel.transform.position.x;
            uint shot = 0, contact = 0;
            for (int i = 0; i < 150; i++)
            {
                world.StepEconomy();
                if (contact == 0 && (manager.GetComponentData<TeamIntel>(target).Team0.Mask & IntelMask.Optical) != 0)
                    contact = world.State.Tick;
                if (shot == 0 && manager.GetComponentData<WeaponState>(tank).ShotCount > 0)
                {
                    view.Draw();
                    var firing = view.Model(tank);
                    Assert.That(firing, Is.SameAs(firstModel));
                    Assert.That(firing.transform.position.x, Is.GreaterThan(exitX));
                    Assert.That(firing.transform.position.x,
                        Is.EqualTo(manager.GetComponentData<UnitPose>(tank).Position.x).Within(.001f));
                }
                foreach (var record in manager.GetBuffer<ProjectileEvidence>(world.Match))
                {
                    if (record.Source != id) continue;
                    Assert.That(record.Target, Is.EqualTo(manager.GetComponentData<SimId>(target).Value));
                    if (record.Kind == ProjectileEvent.Launch)
                    {
                        Assert.That(contact, Is.Positive);
                        Assert.That(world.Orders[0].DepartedTick, Is.Positive);
                        Assert.That(manager.HasComponent<FactoryEgress>(tank), Is.False);
                        Assert.That(record.Origin.x, Is.GreaterThanOrEqualTo(30));
                        Assert.That(manager.GetComponentData<WeaponState>(tank).LastFireTick, Is.EqualTo(record.Tick));
                        shot = record.Shot;
                    }
                    if (record.Kind != ProjectileEvent.Hit) continue;
                    Assert.That(shot, Is.Positive);
                    Assert.That(record.Shot, Is.EqualTo(shot));
                    Assert.That(record.Damage, Is.EqualTo(40));
                    Assert.That(manager.GetComponentData<Health>(target).Current, Is.EqualTo(4360));
                    Assert.That(manager.GetComponentData<WeaponState>(tank).ShotCount, Is.EqualTo(1));
                    return;
                }
            }
            Assert.Fail("出厂的轻型坦克未在限定步数内命中敌方核心。");
        }
    }
}

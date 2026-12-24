using System;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class ContinuousIntelTests
    {
        [Test]
        public void OnlyContinuousMapsHashEchoDomainsInBothReaders()
        {
            var cells = new MapCell[16 * 8];
            Array.Fill(cells, new MapCell(ElevationTier.Plains));
            var history = new TickDigest.BattleHistory();
            int column = Array.IndexOf(TickDigest.CsvHeader.Split(','), "Intel");
            foreach (bool continuous in new[] { false, true })
            {
                var map = new MapBlueprint(new int2(16, 8), 4, MapElevations.Default, MapSymmetry.MirrorX,
                    cells, Array.Empty<int2>(), bakeHeightField: continuous);
                using var world = new CombatTestWorld(map, new MatchSetup { Seats = new[] {
                    CombatTestWorld.Funded(0, 2, 3, 175), CombatTestWorld.Funded(4, 13, 3, 175)
                } });
                var manager = world.Manager;
                var intel = new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = IntelMask.Radar, Position = new float2(1, 2), Velocity = new float2(3, 4) },
                    Team1 = new IntelEcho { Mask = IntelMask.Sonar, Position = new float2(5, 6), Velocity = new float2(7, 8) }
                };
                manager.RemoveComponent<TeamIntel>(world.Units[1]);
                string Snapshot()
                {
                    manager.SetComponentData(world.Units[0], intel);
                    string row = TickDigest.Capture(manager, world.Match).CsvRow();
                    Assert.AreEqual(row, TickDigest.Capture(manager, world.Match, history).CsvRow());
                    return row.Split(',')[column];
                }

                var initial = Snapshot();
                if (!continuous)
                {
                    // 独立重建历史顺序，连默认陆域多混入一次零也会改变结果。
                    ulong hash = 14695981039346656037UL;
                    void Mix(ulong value) => hash = unchecked((hash ^ value) * 1099511628211UL);
                    Mix(1);
                    Mix((byte)IntelMask.Radar);
                    for (int i = 1; i <= 4; i++) Mix((ulong)BitConverter.SingleToInt32Bits(i));
                    Mix((byte)IntelMask.Sonar);
                    for (int i = 5; i <= 8; i++) Mix((ulong)BitConverter.SingleToInt32Bits(i));
                    Mix(0);
                    Assert.AreEqual(hash.ToString("X16"), initial);
                }
                intel.Team0.Domain = CombatDomain.Air;
                var changed = Snapshot();
                Assert.AreEqual(continuous, initial != changed);
                intel.Team1.Domain = CombatDomain.Submerged;
                Assert.AreEqual(continuous, changed != Snapshot());
            }
        }

        [Test]
        public void ExposedUpperHullCountsAtFullRangeButAttachmentsDoNot()
        {
            var low = new MapCell(ElevationTier.Plains);
            var high = new MapCell(ElevationTier.Plateau);
            var unit = new UnitDefinitionBlob { Space = new UnitSpace { BodyHeight = 2, Band = HeightBand.Ground } };
            unit.Combat.OpticalRange = 6;
            var target = new UnitPose { Position = new float2(7, 2), Elevation = 7 };
            foreach (bool continuous in new[] { true, false })
            {
                using var map = MapBlueprintBlob.Create(new MapBlueprint(new int2(2), 4, MapElevations.Default,
                    MapSymmetry.MirrorZ, new[] { low, high, low, high }, Array.Empty<int2>(),
                    bakeCliffs: continuous), Allocator.Persistent);
                // 崖顶高六米。到中心的视线被挡，上部结构点的视线越过崖顶。
                var sight = new IntelQuery.SurfaceSight(unit, new float3(1, 4.25f, 2), false, false);
                Assert.IsFalse(IntelQuery.OpticalVisible(ref map.Value, sight.Origin, target.Center, 6));
                Assert.AreEqual(continuous, sight.SeesUnit(ref map.Value, unit, target));
                if (!continuous) continue;
                var outside = target;
                outside.Position.x += .01f;
                Assert.IsFalse(sight.SeesUnit(ref map.Value, unit, outside));
                // 只有高于车体的假想附件可见。
                var lower = new IntelQuery.SurfaceSight(unit, new float3(1, 4.1f, 2), false, false);
                Assert.IsTrue(IntelQuery.OpticalVisible(ref map.Value, lower.Origin, new float3(7, 9, 2), 6));
                Assert.IsFalse(lower.SeesUnit(ref map.Value, unit, target));
            }
        }

        static CombatTestWorld Channel(ElevationTier ridge, ushort target = 104, HeightBand band = HeightBand.Shallow)
        {
            var cells = new MapCell[24 * 24];
            for (int z = 0; z < 24; z++)
            for (int x = 0; x < 24; x++)
                cells[z * 24 + x] = new MapCell(x < 3 || x >= 21 ? ElevationTier.Plains :
                    z == 9 ? ridge : ElevationTier.Seabed);
            var map = new MapBlueprint(new int2(24), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, Array.Empty<int2>(), bakeCliffs: true);
            var world = new CombatTestWorld(map, new MatchSetup { Seats = new[] {
                CombatTestWorld.Funded(0, 1, 2, 175, 117), CombatTestWorld.Funded(4, 22, 20, 175, target)
            } }, unit =>
            {
                unit.Combat.OpticalRange = 0;
                if (unit.UnitId == 117) unit.Weapon.TurnRate = 1000;
                if (unit.UnitId == 104)
                {
                    unit.Space.Band = band;
                    unit.Weapon = default;
                }
            });
            world.Place(world.Units[1], 30, 30);
            world.Place(world.Units[3], 30, 45);
            return world;
        }

        [Test]
        public void RadarCrossesDryRidgeWhileSonarRequiresContinuousWater()
        {
            foreach (var ridge in new[] { ElevationTier.Shallows, ElevationTier.Plateau })
            {
                using var world = Channel(ridge, 114);
                world.StepEconomy();
                var contact = world.Manager.GetComponentData<TeamIntel>(world.Units[3]).Team0;
                Assert.AreEqual(CombatDomain.SeaSurface, contact.Domain);
                Assert.AreEqual(ridge == ElevationTier.Shallows ? IntelMask.Radar | IntelMask.Sonar : IntelMask.Radar,
                    contact.Mask);
            }
        }

        [Test]
        public void LosingSonarClearsTheLockEvenWithRadar()
        {
            using var world = Channel(ElevationTier.Shallows);
            var ship = world.Units[1];
            var sub = world.Units[3];
            world.StepEconomy();
            Assert.AreNotEqual(0u, world.Manager.GetComponentData<WeaponState>(ship).TargetId);
            world.Manager.SetComponentData(ship, new EnergyConsumer { SonarPaused = true });
            world.StepEconomy();
            Assert.AreEqual(IntelMask.None, world.Manager.GetComponentData<TeamIntel>(sub).Team0.Mask);
            Assert.AreEqual(0u, world.Manager.GetComponentData<WeaponState>(ship).TargetId);
        }

        [Test]
        public void GroundOrderKeepsItsPointBesideHiddenCore()
        {
            var cells = new MapCell[24 * 24];
            Array.Fill(cells, new MapCell(ElevationTier.Plains));
            var map = new MapBlueprint(new int2(24), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, Array.Empty<int2>(), bakeHeightField: true);
            using var world = new CombatTestWorld(map, new MatchSetup { Seats = new[] {
                CombatTestWorld.Funded(0, 2, 2, 175, 160), CombatTestWorld.Funded(4, 18, 17)
            } });
            var gun = world.Units[1];
            var point = new float2(22, 62);
            world.Place(gun, 22, 18);
            world.Place(world.Units[2], 23, 62);
            world.Manager.SetComponentData(gun, new LandOrder { AttackGround = true, GroundPosition = point });
            world.Step();
            Assert.AreEqual(IntelMask.None, world.Manager.GetComponentData<TeamIntel>(world.Units[2]).Team0.Mask);
            Assert.AreEqual(0u, world.Manager.GetComponentData<WeaponState>(gun).TargetId);
            var shots = world.Manager.GetBuffer<Projectile>(world.Match);
            Assert.AreEqual(1, shots.Length);
            Assert.AreEqual(point, shots[0].AimPosition);
            Assert.Less(math.distance(point, shots[0].PositionAt(shots[0].AimDuration).xz), .0001f);
        }

        [Test]
        public void AnonymousRadarIgnoresHiddenShipModel()
        {
            static (IntelEcho echo, WeaponMount command, Projectile shot) Fire(ushort model)
            {
                using var world = Channel(ElevationTier.Seabed, model);
                var ship = world.Units[1];
                world.Manager.SetComponentData(ship, new EnergyConsumer { SonarPaused = true });
                world.StepEconomy();
                var echo = world.Manager.GetComponentData<TeamIntel>(world.Units[3]).Team0;
                Assert.AreEqual(IntelMask.Radar, echo.Mask);
                Assert.AreEqual(CombatDomain.SeaSurface, echo.Domain);
                var command = world.Manager.GetComponentData<WeaponState>(ship).Additional[0];
                Assert.AreEqual(1u, command.ShotCount);
                var source = world.Manager.GetComponentData<SimId>(ship).Value;
                foreach (var shot in world.Manager.GetBuffer<Projectile>(world.Match))
                {
                    if (shot.SourceId != source || shot.MountIndex != 1) continue;
                    Assert.IsTrue(shot.AnonymousAim);
                    Assert.That(shot.PositionAt(shot.AimDuration).y,
                        Is.EqualTo(world.Map.WaterY + .3f).Within(.0001f));
                    return (echo, command, shot);
                }
                throw new AssertionException("未找到雷达引导的舰炮弹。");
            }

            var destroyer = Fire(114);
            var carrier = Fire(143);
            Assert.AreEqual(destroyer.echo, carrier.echo);
            Assert.AreEqual(destroyer.command, carrier.command);
            Assert.AreEqual(destroyer.shot, carrier.shot);
        }

        [Test]
        public void HiddenDepthCannotChangeAnonymousCommandOrTrajectory()
        {
            Compare(false);
        }

        [Test]
        public void MovingSonarLeadIgnoresHiddenDiveBand()
        {
            Compare(true);
        }

        static void Compare(bool moving)
        {
            var a = Launch(false, moving);
            var b = Launch(true, moving);
            Assert.AreNotEqual(a.height, b.height);
            Assert.AreEqual(a.echo, b.echo);
            Assert.AreEqual(a.yaw, b.yaw);
            Assert.AreEqual(a.target, b.target);
            Assert.AreEqual(a.shot, b.shot);
            for (int i = 0; i <= 8; i++)
            {
                float t = a.shot.AimDuration * i / 8;
                Assert.AreEqual(a.shot.PositionAt(t), b.shot.PositionAt(t));
            }
        }

        static (float height, IntelEcho echo, float yaw, uint target, Projectile shot) Launch(bool deep, bool moving)
        {
            using var world = Channel(ElevationTier.Seabed, 104, moving && deep ? HeightBand.Deep : HeightBand.Shallow);
            var ship = world.Units[1];
            var sub = world.Units[3];
            var pose = world.Pose(3);
            if (moving)
            {
                pose.HeadingRadians = math.PI / 2;
                world.Manager.SetComponentData(sub, new LandOrder { HasGoal = true, GoalCell = new int2(8, 11),
                    HasDestination = true, Destination = new float2(34, 45) });
            }
            else pose.Elevation = world.Map.WaterY - (deep ? 5.75f : 1.75f);
            world.Manager.SetComponentData(sub, pose);
            if (!moving)
            {
                world.Manager.AddBuffer<ProjectileEvidence>(world.Match);
                world.Manager.AddBuffer<ProjectileEnd>(world.Match);
            }
            world.StepEconomy();
            var echo = world.Manager.GetComponentData<TeamIntel>(sub).Team0;
            Assert.AreEqual(IntelMask.Sonar, echo.Mask);
            Assert.AreEqual(CombatDomain.Submerged, echo.Domain);
            Assert.AreEqual(moving, echo.Velocity.x > 0);
            var shots = world.Manager.GetBuffer<Projectile>(world.Match);
            Assert.AreEqual(1, shots.Length);
            var shot = shots[0];
            Assert.IsTrue(shot.AnonymousAim && shot.Waterborne);
            Assert.AreEqual(world.Manager.GetComponentData<SimId>(ship).Value, shot.SourceId);
            Assert.That(shot.PositionAt(shot.AimDuration).y, Is.EqualTo(world.Map.WaterY - 1.75f).Within(.0001f));
            var launch = (world.Pose(3).Elevation, echo, world.Manager.GetComponentData<UnitTurretYaw>(ship).WorldYawRadians,
                world.Manager.GetComponentData<WeaponState>(ship).TargetId, shot);
            if (!moving)
            {
                float hp = world.Manager.GetComponentData<Health>(sub).Current;
                int remaining = (int)math.ceil(shot.Lifetime * MatchState.TickRate) + 1;
                while (remaining-- > 0 && world.Manager.GetBuffer<Projectile>(world.Match).Length > 0)
                    world.Step();
                Assert.AreEqual(0, world.Manager.GetBuffer<Projectile>(world.Match).Length);
                Assert.AreEqual(hp - (deep ? 0 : shot.Damage), world.Manager.GetComponentData<Health>(sub).Current);
                if (deep)
                {
                    var ends = world.Manager.GetBuffer<ProjectileEnd>(world.Match);
                    Assert.AreEqual(1, ends.Length);
                    Assert.AreEqual(shot.ShotId, ends[0].Shot);
                    Assert.AreEqual(ProjectileImpact.Expired, ends[0].Impact);
                }
                else
                {
                    var hits = world.Manager.GetBuffer<ProjectileEvidence>(world.Match);
                    Assert.AreEqual(1, hits.Length);
                    Assert.AreEqual(shot.ShotId, hits[0].Shot);
                    Assert.AreEqual(ProjectileImpact.Body, hits[0].Impact);
                    Assert.AreEqual(world.Manager.GetComponentData<SimId>(sub).Value, hits[0].Target);
                }
            }
            return launch;
        }
    }
}

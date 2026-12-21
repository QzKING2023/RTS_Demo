using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSeaAirCombatTests
    {
        static CombatTestWorld Waterway(int side, bool peninsula, params SeatSetup[] seats) =>
            new(WaterwayMap(side, peninsula), new MatchSetup { Seats = seats });

        static MapBlueprint WaterwayMap(int side, bool peninsula)
        {
            var cells = new MapCell[side * side];
            for (int z = 0; z < side; z++)
            for (int x = 0; x < side; x++)
                cells[z * side + x] = new MapCell(x < 3 || x >= side - 3 || peninsula && x == 10 && z <= 8
                    ? ElevationTier.Plains : ElevationTier.Seabed);
            return new MapBlueprint(new int2(side), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>());
        }

        [Test]
        public void DestroyerFiresThreeWeaponsAndLosesOnlyTheSubmergedContact()
        {
            // 正前方是开放水道，右侧同样距离的水道被半岛截断。
            using var world = Waterway(20, true,
                CombatTestWorld.Funded(0, 1, 2, 175, 117),
                CombatTestWorld.Funded(4, 18, 17, 175, 143, 133, 104));
            var manager = world.Manager;
            var destroyer = world.Units[1];
            var carrier = world.Units[3];
            var transport = world.Units[4];
            var submarine = world.Units[5];
            world.Place(destroyer, 30, 18);
            world.Place(carrier, 30, 32);
            world.Place(transport, 30, 25);
            world.Place(submarine, 30, 35);

            world.StepEconomy();
            Assert.That(manager.GetComponentData<TeamIntel>(submarine).Team0.Mask, Is.EqualTo(IntelMask.Sonar));
            var rounds = manager.GetBuffer<Projectile>(world.Match);
            Assert.That(rounds.Length, Is.EqualTo(3));
            foreach (var round in rounds)
            {
                Assert.That(round.SourceId, Is.EqualTo(manager.GetComponentData<SimId>(destroyer).Value));
                if (round.Waterborne)
                {
                    Assert.That(round.AnonymousAim, Is.True);
                    Assert.That(round.Origin.y, Is.LessThan(world.Map.WaterY));
                }
            }

            // 关停探测器后，舰炮和防空仍能靠目视交战，已发射的反潜鱼雷继续飞行。
            manager.SetComponentData(destroyer, new EnergyConsumer { Paused = true });
            world.Step(2 * MatchState.TickRate);
            Assert.That(manager.GetComponentData<TeamIntel>(submarine).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(manager.GetComponentData<Health>(submarine).Current, Is.EqualTo(1060));
            Assert.That(manager.GetComponentData<Health>(carrier).Current, Is.EqualTo(2720));
            Assert.That(manager.GetComponentData<Health>(transport).Current, Is.LessThan(1140));
            var ledger = manager.GetBuffer<SeatLedger>(world.Match)[0];
            Assert.That(ledger.TotalDamageDealt - ledger.ObservedByTeam().TotalDamageDealt, Is.EqualTo(440));
            var fire = manager.GetComponentData<WeaponState>(destroyer);
            Assert.That(fire.ShotCount, Is.EqualTo(1));
            Assert.That(fire.Additional[0].ShotCount, Is.EqualTo(3));
            Assert.That(fire.Additional[1].ShotCount, Is.EqualTo(9));

            world.Place(submarine, 47, 18);
            manager.SetComponentData(destroyer, new EnergyConsumer());
            world.StepEconomy();
            Assert.That(manager.GetComponentData<TeamIntel>(submarine).Team0.Mask, Is.EqualTo(IntelMask.None));
            world.Place(submarine, 30, 35);
            world.StepEconomy();
            Assert.That(manager.GetComponentData<TeamIntel>(submarine).Team0.Mask, Is.EqualTo(IntelMask.Sonar));
            Assert.That(manager.GetComponentData<WeaponState>(destroyer).ShotCount, Is.EqualTo(2));
        }

        [Test]
        public void SonarLeadAndBreakawayPointIgnoreDepthButTheTorpedoDivesToTheTarget()
        {
            static (float2 point, float yaw, float dive) Launch(HeightBand band)
            {
                using var world = new CombatTestWorld(WaterwayMap(24, false), new MatchSetup { Seats = new[]
                {
                    CombatTestWorld.Funded(0, 1, 2, 175, 136),
                    CombatTestWorld.Funded(1, 1, 20, 175, 117),
                    CombatTestWorld.Funded(4, 22, 20, 175, 104),
                    CombatTestWorld.Funded(5, 22, 2, 175)
                } }, unit => { if (unit.UnitId == 104) unit.Space.Band = band; });
                var manager = world.Manager;
                var bomber = world.Units[1];
                var sub = world.Units[5];
                world.Place(bomber, 30, 30);
                world.Place(world.Units[3], 55, 45);
                world.Place(sub, 30, 45);
                var pose = world.Pose(5);
                pose.HeadingRadians = math.PI / 2;
                manager.SetComponentData(sub, pose);
                manager.SetComponentData(sub, new WeaponState
                {
                    HasPreviousPose = true, PreviousPosition = new float2(29.9f, 45)
                });
                manager.SetComponentData(sub, new LandOrder
                {
                    HasGoal = true, GoalCell = new int2(8, 11), HasDestination = true, Destination = new float2(34, 45)
                });
                world.StepEconomy();
                var echo = manager.GetComponentData<TeamIntel>(sub).Team0;
                Assert.That(echo.Mask, Is.EqualTo(IntelMask.Sonar));
                Assert.That(echo.Velocity.x, Is.Positive);
                var shot = manager.GetBuffer<Projectile>(world.Match)[0];
                Assert.That(shot.SourceId, Is.EqualTo(manager.GetComponentData<SimId>(bomber).Value));
                var pass = manager.GetComponentData<WeaponState>(bomber).PassOrigin;
                float lead = (pass.x - echo.Position.x) / echo.Velocity.x;
                Assert.That(lead, Is.EqualTo(shot.DropSeconds + math.distance(shot.Origin.xz, pass) / 32).Within(.0001f));
                return (pass, manager.GetComponentData<UnitTurretYaw>(bomber).WorldYawRadians, shot.Velocity.y);
            }
            var shallow = Launch(HeightBand.Shallow);
            var deep = Launch(HeightBand.Deep);
            Assert.That(deep.point, Is.EqualTo(shallow.point));
            Assert.That(deep.yaw, Is.EqualTo(shallow.yaw));
            Assert.That(deep.dive, Is.LessThan(shallow.dive));
        }

        [Test]
        public void TorpedoBomberUsesAlliedSonarAndCompletesItsPassAfterContactLoss()
        {
            using var world = Waterway(24, false,
                CombatTestWorld.Funded(0, 1, 2, 175, 136),
                CombatTestWorld.Funded(1, 1, 20, 175, 117),
                CombatTestWorld.Funded(4, 22, 20, 175, 120),
                CombatTestWorld.Funded(5, 22, 2, 175));
            var manager = world.Manager;
            var bomber = world.Units[1];
            var escort = world.Units[3];
            var enemy = world.Units[5];
            world.Place(bomber, 30, 30);
            world.Place(escort, 55, 45);
            world.Place(enemy, 30, 45);

            // 友舰超出自己的反潜射程，能用声呐为另一席的飞机指示深潜目标。
            manager.SetComponentData(escort, new EnergyConsumer { SonarPaused = true });
            world.StepEconomy();
            Assert.That(manager.GetComponentData<TeamIntel>(enemy).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(manager.GetBuffer<Projectile>(world.Match).Length, Is.Zero);
            manager.SetComponentData(escort, new EnergyConsumer());
            world.StepEconomy();
            Assert.That(manager.GetComponentData<TeamIntel>(enemy).Team0.Mask, Is.EqualTo(IntelMask.Sonar));
            var torpedo = manager.GetBuffer<Projectile>(world.Match)[0];
            Assert.That(torpedo.SourceId, Is.EqualTo(manager.GetComponentData<SimId>(bomber).Value));
            Assert.That(torpedo.AnonymousAim, Is.True);
            Assert.That(torpedo.DropSeconds, Is.Positive);
            Assert.That(torpedo.LaunchHeight, Is.GreaterThan(world.Map.WaterY));

            // 撤掉友舰声呐，再把轰炸机调向身后。投雷后仍须先飞出投放点的射程圈。
            manager.SetComponentData(escort, new EnergyConsumer { Paused = true });
            manager.SetComponentData(bomber, new LandOrder { HasGoal = true, GoalCell = new int2(7, 2) });
            world.Step(45);
            Assert.That(manager.GetComponentData<TeamIntel>(enemy).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(manager.GetComponentData<Health>(enemy).Current, Is.EqualTo(5680));
            var ledger = manager.GetBuffer<SeatLedger>(world.Match)[0];
            Assert.That(ledger.TotalDamageDealt, Is.EqualTo(920));
            Assert.That(ledger.ObservedByTeam().TotalDamageDealt, Is.Zero);
            Assert.That(world.Pose(1).Position.y, Is.GreaterThan(45));
            Assert.That(world.Pose(1).Position.x, Is.EqualTo(30).Within(.01f));
            var pass = manager.GetComponentData<WeaponState>(bomber);
            Assert.That(pass.BreakingAway, Is.True);
            Assert.That(pass.ShotCount, Is.EqualTo(1));
            world.Step(40);
            Assert.That(world.Pose(1).Position.y, Is.GreaterThan(63));
            Assert.That(manager.GetComponentData<WeaponState>(bomber).BreakingAway, Is.False);
        }

        [Test]
        public void HighAircraftClearTanksButCannotCrossTheColossusOrItsWorksite()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2), CombatTestWorld.Funded(4, 13, 5)
            });
            Assert.That(world.Catalog.TryGetById(132, out var aircraft), Is.True);
            Assert.That(world.Catalog.TryGetById(125, out var tank), Is.True);
            Assert.That(world.Catalog.TryGetById(122, out var colossus), Is.True);
            var center = new float2(30, 14);
            var overhead = new UnitOccupancy(aircraft, UnitPlacement.At(ref world.Map, aircraft, center));
            var ground = new UnitOccupancy(tank, UnitPlacement.At(ref world.Map, tank, center));
            Assert.That(overhead.Conflicts(ground), Is.False);
            Assert.That(ground.Conflicts(overhead), Is.False);

            var before = center - new float2(8, 0);
            var after = center + new float2(8, 0);
            var flight = new UnitOccupancy(aircraft, UnitPlacement.At(ref world.Map, aircraft, before));
            var start = UnitPlacement.At(ref world.Map, colossus, before);
            var site = UnitPlacement.At(ref world.Map, colossus, center);
            Assert.That(new UnitOccupancy(colossus, start).Sweep(ref world.Map, after, overhead, out _), Is.True);
            foreach (bool building in new[] { true, false })
            {
                var shape = colossus;
                if (building) shape.Identity.Flags |= UnitIdentity.StructureFlag;
                var obstacle = new UnitOccupancy(shape, site);
                Assert.That(obstacle.Conflicts(overhead), Is.True);
                Assert.That(overhead.Conflicts(obstacle), Is.True);
                Assert.That(flight.Sweep(ref world.Map, after, obstacle, out _), Is.True);
            }
        }

        [TestCase(105, 129, 10, 150, 9)]
        [TestCase(131, 133, 12, 1035, 9)]
        [TestCase(137, 133, 16, 520, 9)]
        [TestCase(128, 125, 5, 6280, 15)]
        [TestCase(132, 125, 18, 5740, 24)]
        [TestCase(138, 125, 21, 3760, 24)]
        public void FixedWingAircraftStrikeOnTheApproach(int source, int victim, int separation,
            int remainingHealth, int ticks)
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, (ushort)source),
                CombatTestWorld.Funded(4, 17, 17, 175, (ushort)victim)
            }, 20, 20);
            var manager = world.Manager;
            manager.AddBuffer<AiControlledSeat>(world.Match).Add(new AiControlledSeat { SeatIndex = 4 });
            world.Place(world.Units[1], 34, 22);
            world.Place(world.Units[3], 34, 22 + separation);
            world.Step(ticks);
            Assert.That(manager.GetComponentData<Health>(world.Units[3]).Current, Is.EqualTo(remainingHealth));
            Assert.That(manager.GetComponentData<WeaponState>(world.Units[1]).ShotCount, Is.EqualTo(1));
        }

        [Test]
        public void HeavyGunshipUsesOneTwinCannonWhileTransportAndScoutStayUnarmed()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 140, 129, 121),
                CombatTestWorld.Funded(4, 17, 17, 175, 125)
            }, 20, 20);
            var manager = world.Manager;
            manager.AddBuffer<AiControlledSeat>(world.Match).Add(new AiControlledSeat { SeatIndex = 4 });
            world.Place(world.Units[1], 34, 22);
            world.Place(world.Units[2], 39, 31);
            world.Place(world.Units[3], 30, 27);
            world.Place(world.Units[5], 34, 36);
            world.StepEconomy(18);
            Assert.That(manager.GetComponentData<Health>(world.Units[5]).Current, Is.EqualTo(5500));
            Assert.That(manager.GetComponentData<WeaponState>(world.Units[1]).ShotCount, Is.EqualTo(2));
            Assert.That(manager.GetComponentData<WeaponState>(world.Units[2]).ShotCount, Is.Zero);
            Assert.That(manager.GetComponentData<WeaponState>(world.Units[3]).ShotCount, Is.Zero);
            Assert.That(world.Pose(1).Position, Is.EqualTo(new float2(34, 22)));
            Assert.That(world.Pose(2).Position, Is.EqualTo(new float2(39, 31)));
            Assert.That(world.Pose(3).Position.y, Is.GreaterThanOrEqualTo(33));
        }

        [Test]
        public void ArmedTransportKeepsDefendingItselfWhenTheShieldLosesPower()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 139),
                CombatTestWorld.Funded(4, 17, 17, 175, 125, 129)
            }, 20, 20);
            var manager = world.Manager;
            manager.AddBuffer<AiControlledSeat>(world.Match).Add(new AiControlledSeat { SeatIndex = 4 });
            var plane = world.Units[1];
            world.Place(plane, 34, 22);
            world.Place(world.Units[3], 34, 30);
            world.Place(world.Units[4], 34, 33);
            world.StepEconomy();
            Assert.That(manager.GetComponentData<EnergyShield>(plane).Current, Is.EqualTo(2400));
            manager.SetComponentData(plane, new EnergyConsumer { Paused = true });
            world.StepEconomy(17);
            Assert.That(manager.GetComponentData<EnergyShield>(plane).PoweredSeconds, Is.Zero);
            Assert.That(manager.GetComponentData<Health>(world.Units[3]).Current, Is.EqualTo(6250));
            Assert.That(manager.GetComponentData<Health>(world.Units[4]).Current, Is.EqualTo(180));
            Assert.That(manager.GetComponentData<WeaponState>(plane).ShotCount, Is.EqualTo(2));
        }

        [TestCase(104, 7, 30)]
        [TestCase(120, 7.5f, 45)]
        [TestCase(117, 5.5f, 30)]
        [TestCase(119, 3, 60)]
        [TestCase(135, 8, 30)]
        public void ShipsAndHoverAircraftAccelerateAndBrakeOverTheirOwnRun(int unit, float speed, int duration)
        {
            using var world = Waterway(24, false,
                CombatTestWorld.Funded(0, 1, 2, 175, (ushort)unit), CombatTestWorld.Funded(4, 22, 20));
            var mover = world.Units[1];
            world.Place(mover, 30, 18);
            world.Manager.SetComponentData(mover, new LandOrder { HasGoal = true, GoalCell = new int2(7, 19) });
            world.Step();
            Assert.That(world.Pose(1).Position.y - 18, Is.EqualTo(speed / duration / 30).Within(.0001f));
            world.Step(duration - 1);
            var stop = world.Pose(1).Position;
            Assert.That(stop.y - 18, Is.EqualTo(speed * (duration + 1) / 60f).Within(.01f));
            world.Manager.SetComponentData(mover, new LandOrder());
            world.Step(duration);
            Assert.That(world.Pose(1).Position.y - stop.y, Is.EqualTo(speed * (duration - 1) / 60f).Within(.01f));
            var rest = world.Pose(1).Position;
            world.Step();
            Assert.That(math.distance(world.Pose(1).Position, rest), Is.LessThan(.001f));
        }

        [Test]
        public void ASubmarineMustTurnItsBowBeforeTorpedoingAFloatingEngineer()
        {
            using var world = Waterway(22, false,
                CombatTestWorld.Funded(0, 1, 2, 175, 104), CombatTestWorld.Funded(4, 20, 18, 175, 106));
            world.Place(world.Units[1], 30, 30);
            world.Place(world.Units[3], 42, 30);
            world.StepEconomy(10);
            Assert.That(world.Pose(1).HeadingRadians, Is.EqualTo(math.radians(25f)).Within(.001f));
            Assert.That(world.Manager.GetBuffer<Projectile>(world.Match).Length, Is.Zero);
            world.StepEconomy(6);
            Assert.That(world.Manager.GetComponentData<WeaponState>(world.Units[1]).ShotCount, Is.EqualTo(1));
            world.StepEconomy(15);
            Assert.That(world.Manager.HasComponent<Health>(world.Units[3]), Is.False);
            Assert.That(world.Pose(1).Position, Is.EqualTo(new float2(30, 30)));
        }

        [Test]
        public void OnlyConventionalBombersTurnAndReleaseAtABlindMapPoint()
        {
            using var world = Waterway(24, false,
                CombatTestWorld.Funded(0, 1, 2, 175, 132, 136), CombatTestWorld.Funded(4, 22, 20));
            var bomber = world.Units[1];
            var torpedoBomber = world.Units[2];
            world.Place(bomber, 30, 30);
            world.Place(torpedoBomber, 48, 30);
            var order = new LandOrder { AttackGround = true, GroundPosition = new float2(48, 45) };
            world.Manager.SetComponentData(bomber, order);
            world.Manager.SetComponentData(torpedoBomber, order);
            world.Step();
            Assert.That(world.Manager.GetBuffer<Projectile>(world.Match).Length, Is.Zero);
            world.Step(23);
            var pass = world.Manager.GetComponentData<WeaponState>(bomber);
            Assert.That(pass.ShotCount, Is.EqualTo(1));
            Assert.That(math.distance(pass.PassOrigin, order.GroundPosition), Is.LessThan(.01f));
            Assert.That(world.Manager.GetComponentData<WeaponState>(torpedoBomber).ShotCount, Is.Zero);
        }

        [Test]
        public void ReturningBomberSearchesItsLastAimPointWithoutTrackingAHiddenUnit()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 132), CombatTestWorld.Funded(4, 29, 29, 175, 125)
            }, 32, 32);
            var manager = world.Manager;
            manager.AddBuffer<AiControlledSeat>(world.Match).Add(new AiControlledSeat { SeatIndex = 4 });
            world.Place(world.Units[1], 42, 26);
            world.Place(world.Units[3], 42, 44);
            world.Step(30);
            Assert.That(manager.GetComponentData<WeaponState>(world.Units[1]).ShotCount, Is.EqualTo(1));
            world.Place(world.Units[3], 106, 106);
            world.Step(180);
            Assert.That(manager.GetComponentData<TeamIntel>(world.Units[3]).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(manager.GetComponentData<WeaponState>(world.Units[1]).ShotCount, Is.EqualTo(1));
            Assert.That(math.cos(world.Pose(1).HeadingRadians), Is.LessThan(-.5f));
            Assert.That(world.Pose(1).Position.y, Is.LessThan(68));
        }

        [Test]
        public void FixedWingScoutTurnsBeforeTheColossusWithoutHoveringOrClippingThroughIt()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 130, 122),
                CombatTestWorld.Funded(4, 22, 21)
            }, 24, 24);
            var manager = world.Manager;
            manager.AddBuffer<AiControlledSeat>(world.Match).Add(new AiControlledSeat { SeatIndex = 0 });
            world.Place(world.Units[1], 42, 20);
            world.Place(world.Units[2], 42, 34);
            manager.SetComponentData(world.Units[1], new LandOrder { HasGoal = true, GoalCell = new int2(10, 18) });
            for (int i = 0; i < 90; i++)
            {
                var start = world.Pose(1);
                world.Step();
                var end = world.Pose(1);
                Assert.That(math.distance(start.Position, end.Position), Is.InRange(.2499f, .5001f));
                Assert.That(math.distance(end.Position, world.Pose(2).Position), Is.GreaterThanOrEqualTo(4.45f));
                float turn = end.HeadingRadians - start.HeadingRadians;
                Assert.That(math.abs(math.atan2(math.sin(turn), math.cos(turn))), Is.LessThanOrEqualTo(math.radians(6.01f)));
            }
            Assert.That(world.Pose(1).Position.y, Is.GreaterThan(39));
        }

        [Test]
        public void FixedWingAircraftCrossAnExactRallyPointAtCruisingSpeed()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, 175, 130), CombatTestWorld.Funded(4, 17, 17)
            }, 20, 20);
            var scout = world.Units[1];
            world.Place(scout, 30, 18);
            var rally = new float2(30, 24.1f);
            world.Manager.SetComponentData(scout, new LandOrder
            {
                HasGoal = true, GoalCell = new int2(7, 6), HasDestination = true, Destination = rally
            });
            for (int i = 0; i < 13; i++)
            {
                var from = world.Pose(1).Position;
                world.Step();
                Assert.That(math.distance(from, world.Pose(1).Position), Is.InRange(.2499f, .5001f));
            }
            Assert.That(math.distance(world.Pose(1).Position, rally), Is.LessThan(.00001f));
            world.Step();
            Assert.That(world.Pose(1).Position.y, Is.GreaterThan(rally.y + .24f));
        }

        [Test]
        public void ShallowIdentificationEndsAtHalfOpticalRangeAndRadarCannotReplaceSonar()
        {
            using var world = Waterway(22, false,
                CombatTestWorld.Funded(0, 1, 2, 175, 117), CombatTestWorld.Funded(4, 20, 18, 175, 104, 120));
            var manager = world.Manager;
            var ship = world.Units[1];
            var shallow = world.Units[3];
            var deep = world.Units[4];
            world.Place(ship, 30, 18);
            world.Place(shallow, 30, 30);
            world.Place(deep, 34, 24);
            manager.SetComponentData(ship, new EnergyConsumer { Paused = true });
            world.StepEconomy();
            Assert.That(manager.GetComponentData<TeamIntel>(shallow).Team0.Mask, Is.EqualTo(IntelMask.Optical));
            Assert.That(manager.GetComponentData<TeamIntel>(deep).Team0.Mask, Is.EqualTo(IntelMask.None));

            world.Place(shallow, 30, 30.01f);
            manager.SetComponentData(ship, new EnergyConsumer { SonarPaused = true });
            world.StepEconomy();
            Assert.That(manager.GetComponentData<TeamIntel>(shallow).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(manager.GetComponentData<TeamIntel>(deep).Team0.Mask, Is.EqualTo(IntelMask.None));
            manager.SetComponentData(ship, new EnergyConsumer { RadarPaused = true });
            world.StepEconomy();
            Assert.That(manager.GetComponentData<TeamIntel>(shallow).Team0.Mask, Is.EqualTo(IntelMask.Sonar));
            Assert.That(manager.GetComponentData<TeamIntel>(deep).Team0.Mask, Is.EqualTo(IntelMask.Sonar));
        }

        [TestCase(142, 3)]
        [TestCase(144, 1)]
        public void OnlyTheShipboardIndirectWeaponLaunchesAtABlindPoint(int vessel, int missileMount)
        {
            using var world = Waterway(24, false,
                CombatTestWorld.Funded(0, 1, 2, 175, (ushort)vessel), CombatTestWorld.Funded(4, 22, 20));
            var ship = world.Units[1];
            world.Place(ship, 30, 18);
            world.Manager.SetComponentData(ship, new LandOrder
            {
                AttackGround = true, GroundPosition = new float2(30, 56)
            });
            world.StepEconomy();
            var rounds = world.Manager.GetBuffer<Projectile>(world.Match);
            Assert.That(rounds.Length, Is.EqualTo(1));
            Assert.That(rounds[0].MountIndex, Is.EqualTo(missileMount));
            Assert.That(rounds[0].Damage, Is.EqualTo(1600));
            Assert.That(rounds[0].SplashRadius, Is.EqualTo(2.5f));
            Assert.That(rounds[0].Gravity, Is.Positive);
        }
    }
}

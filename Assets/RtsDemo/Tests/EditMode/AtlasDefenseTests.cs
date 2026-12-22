using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasDefenseTests
    {
        static void Build(CombatTestWorld world, ushort id, float2 position, int engineer = 1)
        {
            uint order = (uint)world.Orders.Length + 1;
            world.Orders.Add(new WorkOrder
            {
                Id = order, Kind = WorkKind.Construction, UnitId = id, Position = position
            });
            Assign(world, engineer, order);
        }

        static void Assign(CombatTestWorld world, int engineer, uint order) =>
            world.Manager.SetComponentData(world.Units[engineer], new WorkAssignment { OrderId = order });

        // 受控工地只放大仓容和施工速度，仍按正式总价结算每笔投入。
        static CombatTestWorld FieldScenario(float workMultiplier, params ushort[] roster)
        {
            var owner = CombatTestWorld.Funded(0, 1, 3, roster);
            owner.StartingMass = 50000;
            owner.StartingEnergy = 150000;
            return new CombatTestWorld(new[] { owner, CombatTestWorld.Funded(4, 22, 3) },
                width: 24, height: 12, configure: unit =>
                {
                    if (unit.UnitId == 175)
                    {
                        unit.Economy.MassStorage = owner.StartingMass;
                        unit.Economy.EnergyStorage = owner.StartingEnergy;
                    }
                    if (unit.UnitId is 169 or 106) unit.Economy.BuildPower *= workMultiplier;
                });
        }

        [Test]
        public void DeliveredDestroyerScansOnlyAfterPayingForSonar()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 175, 108), CombatTestWorld.Funded(4, 22, 3, 175, 106)
            }, width: 24, terrain: (x, z) => new MapCell(ElevationTier.Seabed));
            world.Place(world.Units[1], 26, 14);
            var target = world.Units[3];
            world.Place(target, 50, 14);
            world.Manager.SetComponentData(world.Units[1], new UniversalFactoryState
            {
                BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Naval, ActiveOrderId = 1
            });
            world.Orders.Add(new WorkOrder
            {
                Id = 1, ProducerId = 2, UnitId = 114, Kind = WorkKind.Production, Position = new float2(42, 14),
                CompletedWork = 30, Progress = 1, InvestedMass = 180, InvestedEnergy = 600
            });
            Assign(world, 1, 1);
            world.StepEconomy();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.None));
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(2).Within(.001));
            Assert.That(world.Manager.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.Sonar));
        }

        [Test]
        public void AShipCanPayForRadarOrSonarIndependently()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 175, 117), CombatTestWorld.Funded(4, 26, 3, 175, 106)
            }, width: 28, terrain: (x, z) => new MapCell(x < 5 ? ElevationTier.Plains : ElevationTier.Seabed));
            var ship = world.Units[1];
            var target = world.Units[3];
            world.Place(ship, 28, 16);
            world.Place(target, 58, 16);
            void Check(bool radarOff, bool sonarOff, float demand, IntelMask mask)
            {
                world.Manager.SetComponentData(ship, new EnergyConsumer { RadarPaused = radarOff, SonarPaused = sonarOff });
                world.StepEconomy();
                Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(demand).Within(.001));
                Assert.That(world.Manager.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(mask));
            }
            Check(false, false, 10, IntelMask.Radar | IntelMask.Sonar);
            Check(false, true, 6, IntelMask.Radar);
            Check(true, false, 4, IntelMask.Sonar);
            Check(true, true, 0, IntelMask.None);
        }

        [Test]
        public void TwoOverlappingColossusClaimsReserveOnlyOneChassis()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 175, 169, 169), CombatTestWorld.Funded(4, 14, 3)
            });
            world.Place(world.Units[1], 16, 16);
            world.Place(world.Units[2], 38, 16);
            Build(world, 122, new float2(24, 16));
            Build(world, 122, new float2(31.99f, 16), engineer: 2);
            world.StepEconomy();
            Assert.That(world.Orders[0].SiteId, Is.Positive);
            Assert.That(world.Orders[1].SiteId, Is.Zero);
            Assert.That(world.Orders[1].ExitBlocked, Is.True);
            Assert.That(world.Economy[0].MassSpent, Is.EqualTo(5f / 6f).Within(.0001));
            world.Orders.ElementAt(1).Position = new float2(32, 16);
            world.StepEconomy();
            Assert.That(world.Orders[1].SiteId, Is.Positive);
        }

        [Test]
        public void ColossusSiteNeedsTheWholeDryChassisAndClearAirspace()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 175, 169), CombatTestWorld.Funded(4, 22, 3, 175, 130)
            }, width: 24, terrain: (x, z) => new MapCell(x < 5 ? ElevationTier.Shallows : ElevationTier.Plains),
                deposits: new[] { new int2(7, 3) });
            world.Place(world.Units[1], 29, 16);
            Build(world, 122, new float2(22, 16));
            void Blocked()
            {
                world.StepEconomy();
                Assert.That(world.Orders[0].ExitBlocked, Is.True);
                Assert.That(world.Orders[0].SiteId, Is.Zero);
                Assert.That(world.Orders[0].InvestedMass, Is.Zero);
            }
            Blocked();
            world.Place(world.Units[1], 34, 16);
            world.Orders.ElementAt(0).Position = new float2(28.5f, 16);
            Blocked();
            world.Place(world.Units[1], 36, 10);
            world.Place(world.Units[3], 40, 16);
            world.Orders.ElementAt(0).Position = new float2(38, 16);
            Blocked();
            world.Place(world.Units[3], 43, 16);
            world.StepEconomy();
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(5f / 6f).Within(.0001));
            Assert.That(world.Orders[0].InvestedEnergy, Is.EqualTo(25f / 9f).Within(.0001));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LosingAnUnfinishedColossusOnlyCostsPaidMassAndLeavesOneWreck(bool cancel)
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 175, 169), CombatTestWorld.Funded(4, 14, 3, 175, 145)
            });
            world.Place(world.Units[1], 24, 24);
            world.Place(world.Units[3], 24, 6);
            Build(world, 122, new float2(24, 16));
            world.StepEconomy();
            var site = world.Find(world.Orders[0].SiteId);
            world.Orders.ElementAt(0).Status = cancel ? WorkStatus.Canceled : WorkStatus.Paused;
            world.StepEconomy(15);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Manager.GetComponentData<Wreckage>(site).MassValue, Is.EqualTo(5f / 12f).Within(.0001));
            var ledger = world.Manager.GetBuffer<SeatLedger>(world.Match);
            Assert.That(ledger[0].MassLost, Is.EqualTo(5f / 6f).Within(.0001));
            Assert.That(ledger[0].Lost, Is.Zero);
            Assert.That(ledger[0].Experimental.Built, Is.Zero);
            Assert.That(ledger[1].Killed, Is.Zero);
        }

        [Test]
        public void JuniorEngineerFinishesOneDamagedColossusInPlaceAndFourTurretsVolley()
        {
            using var world = FieldScenario(10800, 175, 169, 106);
            world.Manager.AddBuffer<DoctrineOutcome>(world.Match);
            world.Manager.AddBuffer<ProductionDelivery>(world.Match);
            float2 position = new(24.125f, 16.25f);
            world.Place(world.Units[1], position.x - 8, position.y);
            world.Place(world.Units[2], position.x, position.y - 8);
            world.Place(world.Units[3], position.x, position.y + 24);
            Build(world, 122, position, engineer: 2);
            world.StepEconomy();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[0].SiteId, Is.Zero);
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            Assign(world, 2, 0);
            Assign(world, 1, 1);
            world.StepEconomy();
            uint siteId = world.Orders[0].SiteId;
            var site = world.Find(siteId);
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(site).IsSite, Is.True);
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(site).IsStructure, Is.True);
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(site).WalksOnSeabed, Is.False);
            Assert.That(world.Manager.GetComponentData<Health>(site).Current, Is.EqualTo(55000));
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(9000));
            Assert.That(world.Manager.GetBuffer<ProductionDelivery>(world.Match).Length, Is.Zero);
            world.Orders.ElementAt(0).Position = new float2(44, 14);
            world.Manager.SetComponentData(site, new LandOrder { HasGoal = true, GoalCell = new int2(11, 3) });
            world.Manager.SetComponentData(site, new Health { Current = 54900 });
            world.Kill(1);
            world.StepEconomy();
            Assert.That(world.Orders[0].InvestedEnergy, Is.EqualTo(30000));
            Assign(world, 2, 1);
            world.StepEconomy(9);
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match)[0].Experimental.Built, Is.Zero);
            Assert.That(world.Manager.GetComponentData<UnitPose>(site).Position, Is.EqualTo(position));
            Assert.That(world.State.NextShotId, Is.Zero);
            world.StepEconomy();
            var order = world.Orders[0];
            Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(order.DeliveredSimId, Is.EqualTo(siteId));
            Assert.That(order.DeliveredTick, Is.EqualTo(world.State.Tick));
            Assert.That(order.Position, Is.EqualTo(position));
            var deliveries = world.Manager.GetBuffer<ProductionDelivery>(world.Match);
            Assert.That(deliveries.Length, Is.EqualTo(1));
            Assert.That(deliveries[0].Unit, Is.EqualTo(site));
            Assert.That(order.InvestedMass, Is.EqualTo(18000));
            Assert.That(order.InvestedEnergy, Is.EqualTo(60000));
            Assert.That(world.Manager.HasComponent<AtlasBuilding>(site), Is.False);
            Assert.That(world.Manager.HasComponent<FactoryEgress>(site), Is.False);
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(site).IsStructure, Is.False);
            Assert.That(world.Manager.GetComponentData<UnitPose>(site).Position, Is.EqualTo(position));
            Assert.That(world.Manager.GetComponentData<Health>(site).Current, Is.EqualTo(109900));
            world.StepEconomy(5);
            Assert.That(world.Manager.GetComponentData<UnitPose>(site).Position, Is.EqualTo(position));
            Assert.That(world.Manager.GetBuffer<ProductionDelivery>(world.Match).Length, Is.Zero);
            var ledger = world.Manager.GetBuffer<SeatLedger>(world.Match)[0];
            Assert.That(ledger.Land.Built, Is.EqualTo(1));
            Assert.That(ledger.Experimental.Built, Is.EqualTo(1));
            Assert.That(world.Manager.GetBuffer<DoctrineOutcome>(world.Match).Length, Is.EqualTo(1));
            Assert.That(world.Manager.GetBuffer<DoctrineOutcome>(world.Match)[0].Kind,
                Is.EqualTo(DoctrineOutcomeKind.ExperimentalCompleted));
            Assert.That(world.State.NextSimId, Is.EqualTo(siteId));
            Assert.That(world.State.NextShotId, Is.EqualTo(12));
            world.StepEconomy(12);
            Assert.That(world.State.Finished, Is.True);
            Assert.That(world.State.WinningTeam, Is.Zero);
        }

        [Test]
        public void NewDomeChargesFromZeroAndItsLastPointStopsOneWholeImpact()
        {
            using var world = FieldScenario(270, 175, 169);
            world.Place(world.Units[1], 18, 16);
            Build(world, 166, new float2(24, 16));
            world.StepEconomy();
            var generator = world.Find(world.Orders[0].SiteId);
            Assert.That(world.Manager.HasComponent<EnergyShield>(generator), Is.False);
            world.StepEconomy();
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(1200));
            Assert.That(world.Orders[0].InvestedEnergy, Is.EqualTo(4320));
            Assert.That(world.Manager.GetComponentData<EnergyShield>(generator).Current, Is.Zero);

            // 首次供电充出 4 点，先耗掉 3 点。即使按逆序放入，仍按弹体序号逐发判定。
            var center = world.Manager.GetComponentData<UnitPose>(generator).Center;
            void Shoot(uint id, float damage) => world.Manager.GetBuffer<Projectile>(world.Match).Add(new Projectile
            {
                ShotId = id, LaunchTick = world.State.Tick + 1, Team = 1, SourceSeat = 4, SourceId = 3,
                Origin = center + new float3(18, 0, 0), Velocity = new float3(-600, 0, 0),
                TargetDomains = CombatDomainMask.Land, Damage = damage, Lifetime = 1
            });
            Shoot(3, 10);
            Shoot(2, 5400);
            Shoot(1, 3);
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(36).Within(.001));
            Assert.That(world.Economy[0].ShieldDamageIntercepted, Is.EqualTo(4).Within(.001));
            Assert.That(world.Manager.GetComponentData<Health>(generator).Current, Is.EqualTo(1190));
            Assert.That(world.Manager.GetComponentData<EnergyShield>(generator).Mode, Is.EqualTo(ShieldMode.Collapsed));
            world.Manager.SetComponentData(generator, new EnergyConsumer { Paused = true });
            world.StepEconomy(12);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            world.Manager.SetComponentData(generator, new EnergyConsumer());
            world.StepEconomy(239);
            Assert.That(world.Manager.GetComponentData<EnergyShield>(generator).Current, Is.Zero);
            world.StepEconomy();
            Assert.That(world.Manager.GetComponentData<EnergyShield>(generator).Current, Is.EqualTo(4).Within(.001));
        }

        [Test]
        public void ArtilleryUsesInclusiveMinimumRangeAndReloadsOnlyWithPower()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 175, 160, 154), CombatTestWorld.Funded(4, 5, 17)
            }, height: 20);
            var gun = world.Units[1];
            var target = world.Units[3];
            world.Place(gun, 22, 22);
            world.Place(world.Units[2], 14, 14);
            world.Place(target, 22, 45.99f);
            world.StepEconomy(30);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.Radar));
            Assert.That(world.State.NextShotId, Is.Zero);
            world.Place(target, 22, 46);
            world.StepEconomy(60);
            Assert.That(world.State.NextShotId, Is.EqualTo(1));
            Assert.That(world.Manager.GetComponentData<Health>(target).Current, Is.EqualTo(3050));
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(27).Within(.001));

            world.Manager.SetComponentData(gun, new EnergyConsumer { Paused = true });
            world.StepEconomy(181);
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(3).Within(.001));
            world.Manager.SetComponentData(gun, new EnergyConsumer());
            world.StepEconomy(110);
            Assert.That(world.State.NextShotId, Is.EqualTo(1));
            world.StepEconomy(30);
            Assert.That(world.State.NextShotId, Is.EqualTo(2));
        }

        [Test]
        public void FortressNeedsCompletedSpecializationAndPowerForBothGuns()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3, 175, 133)
            });
            var core = world.Units[0];
            world.Place(core, 10, 14);
            world.Place(world.Units[1], 26, 14);
            world.Place(world.Units[2], 10, 26);
            world.Orders.Add(new WorkOrder
            {
                Id = 1, ProducerId = 1, Kind = WorkKind.CoreSpecialization, UnitId = 175,
                Specialization = AtlasCoreForm.Fortress,
                CompletedWork = 59.8, Progress = 59.8f / 60, InvestedMass = 239.2f, InvestedEnergy = 797.3333f
            });
            Assign(world, 0, 1);
            world.StepEconomy(3);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.State.NextShotId, Is.Zero);
            world.StepEconomy(70);
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(12).Within(.001));
            Assert.That(world.Manager.GetComponentData<Health>(world.Units[1]).Current, Is.EqualTo(4220));
            Assert.That(world.Manager.GetComponentData<Health>(world.Units[2]).Current, Is.LessThan(900));

            uint shots = world.State.NextShotId;
            world.Manager.SetComponentData(core, new EnergyConsumer { Paused = true });
            world.StepEconomy(80);
            Assert.That(world.State.NextShotId, Is.EqualTo(shots));
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            world.Manager.SetComponentData(core, new EnergyConsumer());
            world.Manager.GetBuffer<AtlasRelocationCommand>(world.Match).Add(new AtlasRelocationCommand
            {
                BuildingId = 1, Action = AtlasFlightAction.TakeOff
            });
            world.StepEconomy(80);
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(core).FlightPhase, Is.EqualTo(AtlasFlightPhase.TakingOff));
            Assert.That(world.State.NextShotId, Is.EqualTo(shots));
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
        }

        [Test]
        public void CoastalDefensesRequireContinuousWaterAndAirDefenseRejectsLandTargets()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 175, 169, 148), CombatTestWorld.Funded(4, 22, 3, 175, 106, 130)
            }, width: 24, terrain: (x, z) => new MapCell(x < 8 ? ElevationTier.Plains : ElevationTier.Shallows));
            var aa = world.Units[2];
            var scout = world.Units[5];
            var boat = world.Units[4];
            world.Place(aa, 24, 10);
            world.Place(boat, 26, 16);
            world.Place(world.Units[1], 30, 16);
            Build(world, 151, new float2(24, 16));
            world.StepEconomy();
            Assert.That(world.Orders[0].ExitBlocked, Is.True);
            Assert.That(world.Orders[0].InvestedMass, Is.Zero);
            Assert.That(world.State.NextShotId, Is.Zero);
            world.Orders.ElementAt(0).Position = new float2(32, 16);
            world.StepEconomy();
            Assert.That(world.Orders[0].ExitBlocked, Is.True);
            Assert.That(world.Orders[0].SiteId, Is.Zero);

            world.Place(boat, 58, 16);
            world.Place(scout, 24, 22);
            world.Place(world.Units[1], 36, 16);
            world.Orders.ElementAt(0).Position = new float2(40, 16);
            world.StepEconomy(60);
            var tower = world.Find(world.Orders[0].SiteId);
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(tower).Domain, Is.EqualTo(CombatDomain.SeaSurface));
            Assert.That(world.Manager.GetComponentData<WeaponState>(aa).ShotCount, Is.Positive);
            Assert.That(world.Manager.GetComponentData<WeaponState>(tower).ShotCount, Is.Zero);

            Build(world, 157, new float2(36, 20));
            world.StepEconomy(30);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(boat).Team0.Mask, Is.EqualTo(IntelMask.None));
            world.StepEconomy(70);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(boat).Team0.Mask, Is.EqualTo(IntelMask.Sonar));
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(2).Within(.001));
            Assert.That(world.Manager.GetComponentData<Health>(boat).Current, Is.EqualTo(60));
        }

        [Test]
        public void CompletedTowerLosesRadarButCanStillFireOnSightDuringBlackout()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 3, 175, 169, 155), CombatTestWorld.Funded(4, 13, 3)
            });
            var enemy = world.Units[3];
            world.Place(world.Units[1], 18, 16);
            world.Place(world.Units[2], 12, 16);
            world.Place(enemy, 44, 16);
            Build(world, 145, new float2(24, 16));
            world.StepEconomy(89);
            var tower = world.Find(world.Orders[0].SiteId);
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(tower).IsSite, Is.True);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(enemy).Team0.Mask, Is.EqualTo(IntelMask.Radar));
            Assert.That(world.State.NextShotId, Is.Zero);

            world.StepEconomy();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            world.StepEconomy(59);
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(12).Within(.001));
            Assert.That(world.Manager.GetComponentData<Health>(enemy).Current, Is.LessThan(4400));
            uint shots = world.State.NextShotId;
            world.Economy.ElementAt(0).EnergyStored = 0;
            world.StepEconomy(40);
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(enemy).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(world.State.NextShotId, Is.EqualTo(shots));

            world.Place(enemy, 40, 16);
            world.StepEconomy(35);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(enemy).Team0.Mask & IntelMask.Optical,
                Is.EqualTo(IntelMask.Optical));
            Assert.That(world.State.NextShotId, Is.GreaterThan(shots));
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
        }
    }
}

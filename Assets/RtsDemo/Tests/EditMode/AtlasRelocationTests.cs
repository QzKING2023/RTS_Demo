using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasRelocationTests
    {
        static void Fly(CombatTestWorld world, uint building, AtlasFlightAction action, float x = 0, float z = 14,
            byte seat = 0) =>
            world.Manager.GetBuffer<AtlasRelocationCommand>(world.Match).Add(
                new AtlasRelocationCommand { BuildingId = building, SeatIndex = seat,
                    Action = action, Target = new float2(x, z) });

        [Test]
        public void PaidBuildingChangesAndRetoolingBlockTakeoffUntilReleased()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108, 108),
                CombatTestWorld.Funded(4, 13, 3) });
            var manager = world.Manager;
            manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            world.Orders.Add(new WorkOrder { Id = 1, ProducerId = 1, UnitId = 175, Kind = WorkKind.CoreSpecialization,
                Specialization = AtlasCoreForm.Radar, Status = WorkStatus.Paused, Progress = .25f,
                CompletedWork = 10, InvestedMass = 30, InvestedEnergy = 100 });
            world.Orders.Add(new WorkOrder { Id = 2, ProducerId = 2, UnitId = 108, Kind = WorkKind.FactoryUpgrade,
                UpgradeTier = TechTier.T2, Status = WorkStatus.Paused, Progress = .125f,
                CompletedWork = 10, InvestedMass = 100, InvestedEnergy = 360 });
            manager.SetComponentData(world.Units[0], new WorkAssignment { OrderId = 1 });
            manager.SetComponentData(world.Units[1], new WorkAssignment { OrderId = 2 });
            void Retool(FactoryModuleKind module) => manager.GetBuffer<FactoryRetoolCommand>(world.Match)
                .Add(new FactoryRetoolCommand { FactorySimId = 3, TargetModule = module });
            void LaunchAll()
            {
                for (uint i = 1; i <= 3; i++) Fly(world, i, AtlasFlightAction.TakeOff);
            }

            Retool(FactoryModuleKind.Air);
            world.StepEconomy(89);
            LaunchAll();
            world.StepEconomy();
            for (int i = 0; i < 3; i++)
                Assert.That(manager.GetComponentData<AtlasBuilding>(world.Units[i]).IsDeployed, Is.True);
            Assert.That(manager.GetComponentData<UniversalFactoryState>(world.Units[2]).ActiveModule,
                Is.EqualTo(FactoryModuleKind.Air));
            world.Orders.ElementAt(0).Status = WorkStatus.Canceled;
            world.Orders.ElementAt(1).Status = WorkStatus.Canceled;
            LaunchAll();
            Retool(FactoryModuleKind.Land);
            world.StepEconomy();
            for (int i = 0; i < 3; i++)
                Assert.That(manager.GetComponentData<AtlasBuilding>(world.Units[i]).FlightPhase,
                    Is.EqualTo(AtlasFlightPhase.TakingOff));
            Assert.That(manager.GetBuffer<FactoryRetoolReceipt>(world.Match)[0].Rejection,
                Is.EqualTo(FactoryRetoolRejection.FactoryUnavailable));
        }

        [Test]
        public void AStarvedOrderStillNeedsPowerOrManualRestartAtTheNewSite()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 25, 3) }, width: 30);
            var factory = world.Units[1];
            world.Place(factory, 54, 14);
            world.Orders.Add(new WorkOrder { Id = 1, ProducerId = 2, UnitId = 111, Kind = WorkKind.Production });
            world.Manager.SetComponentData(factory, new WorkAssignment { OrderId = 1 });
            world.StepEconomy(30);
            world.Economy.ElementAt(0).EnergyStored = 0;
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            var paid = world.Orders[0];
            Fly(world, 2, AtlasFlightAction.TakeOff);
            world.StepEconomy(180);
            Fly(world, 2, AtlasFlightAction.Land, 62);
            world.StepEconomy(119);
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(factory).IsAirborne, Is.True);
            world.StepEconomy();
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(factory).FlightPhase,
                Is.EqualTo(AtlasFlightPhase.Landing));
            world.StepEconomy(180);
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(factory).IsDeployed, Is.True);
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyStored, Is.GreaterThan(60));
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            Assert.That(world.Orders[0].CompletedWork, Is.EqualTo(paid.CompletedWork));
            world.Orders.ElementAt(0).ResumeRequested = true;
            world.StepEconomy();
            Assert.That(world.Orders[0].CompletedWork, Is.GreaterThan(paid.CompletedWork));
        }

        [Test]
        public void LandingCannotCoverAPublicDeposit()
        {
            foreach (bool onDeposit in new[] { false, true })
            {
                using var w = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108),
                    CombatTestWorld.Funded(4, 18, 3) }, 22, 9,
                    deposits: new[] { new int2(onDeposit ? 9 : 12, 3) });
                w.Place(w.Units[1], 38, 14);
                Fly(w, 2, AtlasFlightAction.TakeOff);
                w.StepEconomy(180);
                Fly(w, 2, AtlasFlightAction.Land, 38);
                w.StepEconomy();
                var factory = w.Manager.GetComponentData<AtlasBuilding>(w.Units[1]);
                Assert.That(factory.LandingBlocked, Is.EqualTo(onDeposit));
                Assert.That(factory.FlightPhase == AtlasFlightPhase.Landing, Is.EqualTo(!onDeposit));
            }
        }

        [Test]
        public void LandingAndConstructionUseTheSameSeatDraw()
        {
            // 固定对局、地块和时刻，交换两席的申请类型。无论抽到哪席，都应分别观察到一次降落和一次开工。
            byte Contest(byte flyingSeat)
            {
                using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108, 106),
                    CombatTestWorld.Funded(4, 18, 3, 175, 108, 106) }, 22, 9);
                var manager = world.Manager;
                var controlled = manager.AddBuffer<AiControlledSeat>(world.Match);
                controlled.Add(new AiControlledSeat { SeatIndex = 0 });
                controlled.Add(new AiControlledSeat { SeatIndex = 4 });
                int factory = flyingSeat == 0 ? 1 : 4;
                int worker = flyingSeat == 0 ? 5 : 2;
                byte builderSeat = (byte)(4 - flyingSeat);
                world.Place(world.Units[factory], 38, 14);
                world.Place(world.Units[worker], 44, 14);
                Fly(world, (uint)factory + 1, AtlasFlightAction.TakeOff, seat: flyingSeat);
                world.StepEconomy(180);
                Fly(world, (uint)factory + 1, AtlasFlightAction.Land, 38, seat: flyingSeat);
                world.Orders.Add(new WorkOrder { Id = 1, SeatIndex = builderSeat, UnitId = 108,
                    Kind = WorkKind.Construction, Position = new float2(38, 14), InitialModule = FactoryModuleKind.Land });
                manager.SetComponentData(world.Units[worker], new WorkAssignment { OrderId = 1 });
                world.StepEconomy();
                var building = manager.GetComponentData<AtlasBuilding>(world.Units[factory]);
                var order = world.Orders[0];
                if (building.FlightPhase == AtlasFlightPhase.Landing)
                {
                    Assert.That(order.SiteId, Is.Zero);
                    Assert.That(order.Status, Is.EqualTo(WorkStatus.Canceled));
                    Assert.That(order.InvestedMass + order.InvestedEnergy, Is.Zero);
                    world.StepEconomy(178);
                    Assert.That(manager.GetComponentData<AtlasBuilding>(world.Units[factory]).InVerticalTransit, Is.True);
                    world.StepEconomy();
                    Assert.That(manager.GetComponentData<AtlasBuilding>(world.Units[factory]).IsDeployed, Is.True);
                    return flyingSeat;
                }
                Assert.That(building.IsAirborne && building.LandingBlocked, Is.True);
                Assert.That(order.SiteId, Is.Not.Zero);
                Assert.That(order.InvestedMass, Is.Positive);
                Assert.That(order.InvestedEnergy, Is.Positive);
                return builderSeat;
            }

            Assert.That(Contest(0), Is.EqualTo(Contest(4)));
        }

        [Test]
        public void SimultaneousLandingsCompeteOnlyWhenBothDescentColumnsAreClear()
        {
            int CountLandings(bool cores, float spacing)
            {
                using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108),
                    CombatTestWorld.Funded(4, 18, 3, 175, 108) }, 22, 9);
                int first = cores ? 0 : 1, second = first + 2;
                world.Place(world.Units[first], 30, 14);
                world.Place(world.Units[second], 38, 14);
                Fly(world, (uint)first + 1, AtlasFlightAction.TakeOff);
                Fly(world, (uint)second + 1, AtlasFlightAction.TakeOff, seat: 4);
                world.StepEconomy(300);
                float x = 30 + spacing;
                Fly(world, (uint)second + 1, AtlasFlightAction.Move, x, seat: 4);
                world.StepEconomy(90);
                Assert.That(world.Pose(second).Position.x, Is.EqualTo(x).Within(.001f));
                Fly(world, (uint)first + 1, AtlasFlightAction.Land, 30);
                Fly(world, (uint)second + 1, AtlasFlightAction.Land, x, seat: 4);
                world.StepEconomy();
                int landing = 0;
                foreach (int index in new[] { first, second })
                {
                    var building = world.Manager.GetComponentData<AtlasBuilding>(world.Units[index]);
                    if (building.FlightPhase == AtlasFlightPhase.Landing) landing++;
                    else Assert.That(building.IsAirborne && building.LandingBlocked, Is.True);
                }
                return landing;
            }

            // 两组都只重叠一列建筑格。母厂收拢后仍侵入对方的降落通道，核心基地则有足够的净空。
            Assert.That(CountLandings(false, 8f / 3), Is.Zero);
            Assert.That(CountLandings(true, 16f / 3), Is.EqualTo(1));
        }

        [Test]
        public void AnIneligibleLandingStillOccupiesTheNearbyCoresDescentColumn()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 13, 3) }, deposits: new[] { new int2(5, 3) });
            world.Place(world.Units[0], 30, 14);
            world.Place(world.Units[1], 18, 14);
            Fly(world, 1, AtlasFlightAction.TakeOff);
            Fly(world, 2, AtlasFlightAction.TakeOff);
            world.StepEconomy(300);
            Fly(world, 1, AtlasFlightAction.Move, 26);
            Fly(world, 2, AtlasFlightAction.Move, 22);
            world.StepEconomy(120);
            // 母厂压住矿心，不能参加争地。仍悬停在此的母厂占着核心基地降落通道的边缘。
            Fly(world, 1, AtlasFlightAction.Land, 26);
            Fly(world, 2, AtlasFlightAction.Land, 22);
            world.StepEconomy();
            for (int i = 0; i < 2; i++)
            {
                var building = world.Manager.GetComponentData<AtlasBuilding>(world.Units[i]);
                Assert.That(building.IsAirborne && building.LandingBlocked, Is.True);
            }
            Fly(world, 2, AtlasFlightAction.Move, 18);
            world.StepEconomy(60);
            Fly(world, 1, AtlasFlightAction.Land, 26);
            world.StepEconomy();
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(world.Units[0]).FlightPhase,
                Is.EqualTo(AtlasFlightPhase.Landing));
        }

        [Test]
        public void OnlyTheFactoryCanStraddleTheCoastAndTheCoreCanRedirectToOpenWater()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 18, 3) }, 22, 9,
                (x, z) => new MapCell(x >= 6 && x <= 13 ? ElevationTier.Seabed : ElevationTier.Plains));
            var manager = world.Manager;
            world.Place(world.Units[0], 18, 10);
            world.Place(world.Units[1], 18, 22);
            AtlasBuilding Core() => manager.GetComponentData<AtlasBuilding>(world.Units[0]);
            CombatDomain Domain(int index) => manager.GetComponentData<UnitIdentity>(world.Units[index]).Domain;
            Fly(world, 1, AtlasFlightAction.TakeOff);
            Fly(world, 2, AtlasFlightAction.TakeOff);
            world.StepEconomy(300);
            Fly(world, 1, AtlasFlightAction.Land, 24.5f, 10);
            Fly(world, 2, AtlasFlightAction.Land, 24.5f, 22);
            world.StepEconomy(210);
            Assert.That(Core().IsAirborne && Core().LandingBlocked, Is.True);
            Assert.That(Domain(0), Is.EqualTo(CombatDomain.Air));
            Assert.That(Domain(1), Is.EqualTo(CombatDomain.SeaSurface));
            Assert.That(manager.GetComponentData<AtlasBuilding>(world.Units[1]).FlightPhase,
                Is.EqualTo(AtlasFlightPhase.Landing));

            Fly(world, 1, AtlasFlightAction.Land, 30, 10);
            for (int i = 0; i < 170 && Core().IsAirborne; i++) world.StepEconomy();
            Assert.That(Core().FlightPhase, Is.EqualTo(AtlasFlightPhase.Landing));
            Assert.That(Domain(0), Is.EqualTo(CombatDomain.SeaSurface));
            world.StepEconomy(299);
            Assert.That(Core().FlightPhase, Is.EqualTo(AtlasFlightPhase.Landing));
            Assert.That(world.Economy[0].TotalCoreMass, Is.Zero);
            world.StepEconomy();
            Assert.That(Core().IsDeployed, Is.True);
            world.StepEconomy();
            Assert.That(world.Economy[0].CoreMassGeneration, Is.EqualTo(1));
        }

        [Test]
        public void OffshoreDeploymentCancelsPausedTankButKeepsPaidTankUntilReturn()
        {
            // 两座母厂各有一辆轻型坦克，分别已付 84 / 280 和 120 / 400。库存为两笔扣款后的余额。
            var owner = CombatTestWorld.Funded(0, 2, 3, 175, 108, 108);
            owner.StartingMass = 6;
            owner.StartingEnergy = 40;
            using var world = new CombatTestWorld(new[] { owner, CombatTestWorld.Funded(4, 19, 3) }, 24, 10,
                (x, z) => new MapCell(x >= 6 && x <= 13 ? ElevationTier.Seabed : ElevationTier.Plains));
            var manager = world.Manager;
            manager.AddBuffer<ProductionDelivery>(world.Match);
            manager.AddBuffer<AiControlledSeat>(world.Match).Add(new AiControlledSeat { SeatIndex = 0 });
            world.Place(world.Units[0], 6, 6);
            world.Place(world.Units[1], 22, 10);
            world.Place(world.Units[2], 22, 22);
            AtlasBuilding Building(int index) => manager.GetComponentData<AtlasBuilding>(world.Units[index]);
            UniversalFactoryState Line(int index) =>
                manager.GetComponentData<UniversalFactoryState>(world.Units[index]);
            world.Orders.Add(new WorkOrder { Id = 1, ProducerId = 2, UnitId = 111, Kind = WorkKind.Production,
                Status = WorkStatus.Paused, Progress = .7f, CompletedWork = 14, InvestedMass = 84, InvestedEnergy = 280 });
            world.Orders.Add(new WorkOrder { Id = 2, ProducerId = 3, UnitId = 111, Kind = WorkKind.Production,
                Progress = 1, CompletedWork = 20, InvestedMass = 120, InvestedEnergy = 400, ExitBlocked = true });
            manager.SetComponentData(world.Units[1], new WorkAssignment { OrderId = 1 });
            manager.SetComponentData(world.Units[2], new WorkAssignment { OrderId = 2 });

            Fly(world, 2, AtlasFlightAction.TakeOff);
            Fly(world, 3, AtlasFlightAction.TakeOff);
            world.StepEconomy(180);
            Fly(world, 2, AtlasFlightAction.Land, 38, 10);
            Fly(world, 3, AtlasFlightAction.Land, 38, 22);
            for (int i = 0; i < 250 && Building(2).IsAirborne; i++) world.StepEconomy();
            Assert.That(Building(1).FlightPhase, Is.EqualTo(AtlasFlightPhase.Landing));
            Assert.That(Building(2).FlightPhase, Is.EqualTo(AtlasFlightPhase.Landing));
            Assert.That(manager.GetComponentData<UnitIdentity>(world.Units[1]).Domain, Is.EqualTo(CombatDomain.SeaSurface));
            world.StepEconomy(179);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(world.Orders[0].Progress, Is.EqualTo(.7f));
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Active));
            world.StepEconomy();
            Assert.That(Building(1).IsDeployed && Building(2).IsDeployed, Is.True);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(Line(1).ActiveOrderId, Is.Zero);
            Assert.That(Line(2).ActiveOrderId, Is.EqualTo(2));
            Assert.That(world.Orders[1].Progress, Is.EqualTo(1));
            Assert.That(world.Orders[1].ExitBlocked, Is.True);
            Assert.That(manager.GetBuffer<SeatLedger>(world.Match)[0].UnitsBuilt, Is.Zero);

            Fly(world, 3, AtlasFlightAction.TakeOff);
            world.StepEconomy(180);
            Fly(world, 3, AtlasFlightAction.Land, 22, 22);
            for (int i = 0; i < 250 && Building(2).IsAirborne; i++) world.StepEconomy();
            world.StepEconomy(180);
            Assert.That(Building(2).IsDeployed, Is.True);
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
            var deliveries = manager.GetBuffer<ProductionDelivery>(world.Match);
            Assert.That(deliveries.Length, Is.EqualTo(1));
            Assert.That(deliveries[0].OrderId, Is.EqualTo(2));
            world.StepEconomy();
            Assert.That(manager.GetBuffer<ProductionDelivery>(world.Match).Length, Is.Zero);
            Assert.That(manager.GetBuffer<SeatLedger>(world.Match)[0].Land.Built, Is.EqualTo(1));
            var seat = world.Economy[0];
            Assert.That(seat.MassStored, Is.EqualTo(6 + seat.TotalMassGenerated).Within(.03));
            Assert.That(seat.EnergyStored, Is.EqualTo(40 + seat.TotalEnergyGenerated).Within(.03));
        }

        [Test]
        public void LastCoreCanFlyAndHoldWithoutPowerUntilDestroyed()
        {
            var owner = CombatTestWorld.Funded(0, 2, 3);
            owner.StartingMass = owner.StartingEnergy = 0;
            using var world = new CombatTestWorld(new[] { owner, CombatTestWorld.Funded(4, 13, 3) });
            var core = world.Units[0];
            var manager = world.Manager;
            world.Place(core, 10, 14);
            manager.SetComponentData(core, new Health { Current = 32 });
            AtlasBuilding Building() => manager.GetComponentData<AtlasBuilding>(core);
            SeatState Seat() => manager.GetBuffer<SeatState>(world.Match)[0];

            Fly(world, 1, AtlasFlightAction.TakeOff);
            world.StepEconomy(299);
            Assert.That(Building().FlightPhase, Is.EqualTo(AtlasFlightPhase.TakingOff));
            Assert.That(manager.GetComponentData<UnitIdentity>(core).Domain, Is.EqualTo(CombatDomain.Land));
            Assert.That(world.Economy[0].CoreMassGeneration + world.Economy[0].CoreEnergyGeneration, Is.Zero);
            world.StepEconomy();
            Assert.That(Building().IsAirborne, Is.True);
            Assert.That(manager.GetComponentData<UnitIdentity>(core).Domain, Is.EqualTo(CombatDomain.Air));
            Fly(world, 1, AtlasFlightAction.Move, 30);
            world.StepEconomy(90);
            Assert.That(world.Pose(0).Position.x, Is.EqualTo(13).Within(.001));
            Fly(world, 1, AtlasFlightAction.Hold);
            world.StepEconomy(30);
            Assert.That(world.Pose(0).Position.x, Is.EqualTo(13).Within(.001));
            Assert.That(manager.GetComponentData<Health>(core).Current, Is.EqualTo(32));
            Assert.That(world.Economy[0].EnergyStored + world.Economy[0].MassStored, Is.Zero);
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(210));
            Assert.That(world.Economy[0].EnergyStorageCap, Is.EqualTo(720));
            Assert.That(Seat().LiveCores, Is.EqualTo(1));
            Assert.That(world.State.Finished, Is.False);

            world.Kill(0);
            world.Step();
            Assert.That(Seat().LiveCores, Is.Zero);
            Assert.That(Seat().EliminationTick, Is.EqualTo(world.State.Tick));
            Assert.That(world.Economy[0].MassStorageCap, Is.Zero);
            Assert.That(world.State.WinningTeam, Is.EqualTo(1));
        }
    }
}

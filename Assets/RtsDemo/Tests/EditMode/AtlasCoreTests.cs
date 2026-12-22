using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasCoreTests
    {
        static void Assign(CombatTestWorld world, int unit, uint id) =>
            world.Manager.SetComponentData(world.Units[unit], new WorkAssignment { OrderId = id });

        [Test]
        public void OnlyTheLastCompletedCoreEliminatesASeatEvenWithANearlyFinishedSite()
        {
            var owner = CombatTestWorld.Funded(0, 2, 3, 175, 175, 106, 169);
            owner.StartingMass = 420;
            owner.StartingEnergy = 1440;
            using var world = new CombatTestWorld(new[] { owner, CombatTestWorld.Funded(4, 13, 3) });
            world.Place(world.Units[0], 6, 6);
            world.Place(world.Units[1], 6, 22);
            world.Place(world.Units[2], 24, 14);
            world.Place(world.Units[3], 36, 14);
            world.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.Construction, UnitId = 175, Position = new float2(30, 14)
            });
            Assign(world, 2, 1);
            Assign(world, 3, 1);

            // 两名工程兵每秒合建 11 工作量，5.4 秒恰好完成 60 工作量的 99%。
            world.StepEconomy(162);
            var construction = world.Orders[0];
            Assert.That(construction.Progress, Is.EqualTo(.99f).Within(.00001f));
            var site = world.Find(construction.SiteId);
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(site).IsSite, Is.True);
            Assert.That(world.Manager.GetBuffer<SeatState>(world.Match)[0].LiveCores, Is.EqualTo(2));
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(420));
            Assert.That(world.Economy[0].CoreMassGeneration, Is.EqualTo(2));

            world.Kill(0);
            world.Step();
            var seat = world.Manager.GetBuffer<SeatState>(world.Match)[0];
            Assert.That(seat.LiveCores, Is.EqualTo(1));
            Assert.That(seat.EliminationTick, Is.Zero);
            Assert.That(world.State.Finished, Is.False);
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(210));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));

            var before = world.Economy[0];
            Assert.That(before.MassSpent, Is.Positive);
            Assert.That(before.TotalCoreMass, Is.Positive);
            world.Kill(1);
            world.Step();
            seat = world.Manager.GetBuffer<SeatState>(world.Match)[0];
            Assert.That(seat.LiveCores, Is.Zero);
            Assert.That(seat.EliminationTick, Is.EqualTo(world.State.Tick));
            Assert.That(seat.LastCoreId, Is.EqualTo(world.Manager.GetComponentData<SimId>(world.Units[1]).Value));
            Assert.That(world.State.WinningTeam, Is.EqualTo(1));
            Assert.That(world.State.Finished, Is.True);
            Assert.That(world.Economy[0].MassStorageCap, Is.Zero);
            var eliminated = world.Economy[0];
            Assert.That(eliminated.TotalCoreMass, Is.EqualTo(before.TotalCoreMass));
            Assert.That(eliminated.TotalMassOverflowLoss, Is.EqualTo(before.TotalMassOverflowLoss + before.MassStored).Within(.00001));
            Assert.That(eliminated.MassSpent, Is.Zero);
            Assert.That(eliminated.EnergySpent, Is.Zero);
            Assert.That(eliminated.MassDemand, Is.Zero);
            Assert.That(eliminated.PendingRecoveryEnergyDemand, Is.Zero);
            Assert.That(eliminated.MassStalled || eliminated.EnergyStalled, Is.False);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Manager.GetComponentData<Wreckage>(site).MassValue, Is.EqualTo(178.2f).Within(.001f));
            Assert.That(world.Manager.HasComponent<Health>(world.Units[2]), Is.False);
            world.StepEconomy();
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match)[0].Lost, Is.EqualTo(5));
        }

        static void Fire(CombatTestWorld world, uint shot, int source, int target)
        {
            var owner = world.Manager.GetComponentData<UnitSeatTeam>(world.Units[source]);
            world.Manager.GetBuffer<Projectile>(world.Match).Add(new Projectile
            {
                ShotId = shot, LaunchTick = 1, SourceSeat = owner.SeatIndex, Team = owner.TeamIndex,
                SourceId = world.Manager.GetComponentData<SimId>(world.Units[source]).Value,
                Origin = world.Pose(target).Center, Damage = 9999, Lifetime = 1
            });
        }

        [Test]
        public void IndependentShotsSurviveTheirSeatButStopAtTheDecidingHit()
        {
            var seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 1, 175, 111), CombatTestWorld.Funded(1, 2, 6),
                CombatTestWorld.Funded(4, 13, 1), CombatTestWorld.Funded(5, 13, 6)
            };
            using var world = new CombatTestWorld(seats, reverseAllocation: true, configure: unit =>
            {
                // 清场不应触发本来只有被击毁时才发生的连锁爆炸。
                if (unit.UnitId != 111) return;
                unit.Weapon = default;
                unit.Combat.MoveSpeed = 0;
                unit.Combat.DetonationDamage = 9999;
                unit.Combat.DetonationRadius = 80;
            });
            // 逆序登记同一时刻的命中。先出局的席位仍可反杀，最后一击结束对局。
            Fire(world, 4, 2, 4);
            Fire(world, 3, 4, 2);
            Fire(world, 2, 0, 3);
            Fire(world, 1, 3, 0);
            world.Step();

            Assert.That(world.State.Finished, Is.True);
            Assert.That(world.State.WinningTeam, Is.EqualTo(1));
            Assert.That(world.Manager.GetComponentData<Health>(world.Units[4]).Current, Is.EqualTo(4400));
            var ledger = world.Manager.GetBuffer<SeatLedger>(world.Match);
            Assert.That(ledger[0].Lost, Is.EqualTo(2));
            Assert.That(ledger[0].Killed, Is.EqualTo(1));
            Assert.That(ledger[0].ObservedByTeam().Killed, Is.Zero);
            Assert.That(ledger[1].Killed, Is.Zero);
            Assert.That(ledger[2].Killed, Is.EqualTo(1));
            Assert.That(ledger[3].Killed, Is.EqualTo(1));
        }

        [Test]
        public void ABlastStopsAsSoonAsATeamLosesItsLastCore()
        {
            var seats = new[] { CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3, 175, 111) };
            using var world = new CombatTestWorld(seats, configure: unit =>
            {
                if (unit.UnitId != 111) return;
                unit.Combat.DetonationDamage = 9999;
                unit.Combat.DetonationRadius = 80;
            });
            world.Kill(2);
            world.Step();
            Assert.That(world.State.WinningTeam, Is.EqualTo(1));
            Assert.That(world.Manager.GetComponentData<Health>(world.Units[1]).Current, Is.EqualTo(4400));
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match)[1].Lost, Is.EqualTo(1));
        }

        [Test]
        public void ABlockedCorePaysForOneEngineerAndDeliversOnceWhenTheExitClears()
        {
            var seats = new[] { CombatTestWorld.Funded(0, 2, 3, 175, 169, 106), CombatTestWorld.Funded(4, 13, 3) };
            using var world = new CombatTestWorld(seats);
            world.Manager.AddBuffer<ProductionDelivery>(world.Match);
            world.Place(world.Units[0], 10, 14);
            world.Place(world.Units[1], 10, 6);
            world.Place(world.Units[2], 16, 14);
            world.Orders.Add(new WorkOrder
            {
                Id = 1, ProducerId = 1, Kind = WorkKind.Production, UnitId = 106, Position = new float2(16, 14)
            });
            Assign(world, 0, 1);
            Assign(world, 1, 1);

            // T3 工程兵距基地正好 8，距出口更远。T1 基地最多接受每秒 2 工作量的协助。
            world.StepEconomy(30);
            Assert.That(world.Orders[0].CompletedWork, Is.EqualTo(4).Within(.00001));
            world.StepEconomy(15);
            Assert.That(world.Orders[0].Progress, Is.EqualTo(1));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[0].ExitBlocked, Is.True);
            Assert.That(world.State.NextSimId, Is.EqualTo(4));
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(35).Within(.0001));
            Assert.That(world.Orders[0].InvestedEnergy, Is.EqualTo(120).Within(.0001));

            world.StepEconomy();
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            world.Place(world.Units[2], 24, 14);
            world.StepEconomy();
            var delivery = world.Manager.GetBuffer<ProductionDelivery>(world.Match)[0];
            Assert.That(delivery.OrderId, Is.EqualTo(1));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(delivery.Unit).UnitId, Is.EqualTo(106));
            Assert.That(world.Orders[0].ExitBlocked, Is.False);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            world.StepEconomy();
            Assert.That(world.State.NextSimId, Is.EqualTo(5));
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match)[0].UnitsBuilt, Is.EqualTo(1));
            Assert.That(world.Manager.GetBuffer<ProductionDelivery>(world.Match).Length, Is.Zero);
        }

        [Test]
        public void OnlyAnEligibleLineCanProduceWithinItsOwnExitRange()
        {
            var seats = new[] { CombatTestWorld.Funded(0, 2, 3, 175, 106, 108), CombatTestWorld.Funded(4, 13, 3) };
            using var world = new CombatTestWorld(seats);
            world.Place(world.Units[0], 10, 14);
            world.Place(world.Units[1], 10, 6);
            world.Place(world.Units[2], 26, 14);
            var invalid = new (int source, ushort product, float distance)[]
            {
                (0, 111, 6), (0, 168, 6), (0, 169, 6), (0, 106, 8.1f), (1, 106, 6),
                (2, 122, 6), (2, 202, 6), (2, 175, 6), (3, 106, 6)
            };
            foreach (var attempt in invalid)
            {
                uint id = (uint)world.Orders.Length + 1;
                world.Orders.Add(new WorkOrder
                {
                    Id = id, ProducerId = world.Manager.GetComponentData<SimId>(world.Units[attempt.source]).Value,
                    Kind = WorkKind.Production, UnitId = attempt.product,
                    Position = world.Pose(attempt.source).Position + new float2(attempt.distance, 0)
                });
                Assign(world, attempt.source, id);
                world.StepEconomy();
                Assert.That(world.Orders[(int)id - 1].Status, Is.EqualTo(WorkStatus.Canceled));
                Assert.That(world.Economy[0].MassSpent, Is.Zero);
                Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            }

            world.Orders.Add(new WorkOrder
            {
                Id = 10, ProducerId = 3, Kind = WorkKind.Production, UnitId = 106, Position = new float2(34, 14)
            });
            world.StepEconomy();
            Assert.That(world.Orders[9].InvestedMass, Is.Zero);
            Assign(world, 2, 10);
            world.StepEconomy();
            Assert.That(world.Orders[9].InvestedMass, Is.GreaterThan(0));
        }

        [Test]
        public void APausedUpgradeKeepsTheCoreAndItsLineUntilCanceled()
        {
            var seats = new[] { CombatTestWorld.Funded(0, 2, 3, 175, 169), CombatTestWorld.Funded(4, 13, 3) };
            using var world = new CombatTestWorld(seats);
            world.Place(world.Units[0], 10, 14);
            world.Place(world.Units[1], 10, 6);
            world.Orders.Add(new WorkOrder
            {
                Id = 9, ProducerId = 1, Kind = WorkKind.BuildingUpgrade, UnitId = 175, UpgradeTier = TechTier.T2
            });
            Assign(world, 0, 9);
            Assign(world, 1, 9);
            world.StepEconomy(30);
            var paid = world.Orders[0];
            Assert.That(paid.CompletedWork, Is.EqualTo(4).Within(.00001));
            Assert.That(paid.InvestedEnergy, Is.EqualTo(60).Within(.0001));
            Assert.That(world.Economy[0].TotalCoreMass, Is.Zero);
            Assert.That(world.Economy[0].TotalCoreEnergy, Is.Zero);
            Assert.That(world.Economy[0].EnergyStorageCap, Is.EqualTo(720));

            // 先付费的升级即使暂停，也不能通过改指派或插入编号更小的新单来绕过。
            world.Orders.ElementAt(0).Status = WorkStatus.Paused;
            world.Orders.Add(new WorkOrder
            {
                Id = 5, ProducerId = 1, Kind = WorkKind.Production, UnitId = 106, Position = new float2(16, 14)
            });
            Assign(world, 0, 5);
            world.StepEconomy();
            Assert.That(world.Orders[0].InvestedMass, Is.Zero);
            Assert.That(world.Orders[1].Progress, Is.EqualTo(paid.Progress));
            Assert.That(world.Manager.GetBuffer<SeatState>(world.Match)[0].LiveCores, Is.EqualTo(1));
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(world.Units[0]).UpgradeMass,
                Is.EqualTo(paid.InvestedMass));
            Assert.That(world.Economy[0].CoreMassGeneration, Is.Zero);

            world.Orders.ElementAt(1).Status = WorkStatus.Canceled;
            Assign(world, 0, 5);
            world.StepEconomy(30);
            Assert.That(world.Economy[0].CoreMassGeneration, Is.EqualTo(1));
            Assert.That(world.Economy[0].CoreEnergyGeneration, Is.EqualTo(4));
            Assert.That(world.Orders[0].CompletedWork, Is.EqualTo(2).Within(.00001));
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(world.Units[0]).UpgradeMass, Is.Zero);
            Assert.That(world.Economy[0].EnergyStored, Is.EqualTo(624).Within(.01));
            world.Kill(0);
            world.Step();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Manager.GetComponentData<Wreckage>(world.Units[0]).MassValue, Is.EqualTo(180));
        }

        [Test]
        public void CompletingCoreUpgradesPreservesDamageAndUnlocksEachEngineerTier()
        {
            var seats = new[] { CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3) };
            using var world = new CombatTestWorld(seats);
            var core = world.Units[0];
            world.Manager.SetComponentData(core, new Health { Current = 2200 });
            // 从已付 31/32 的存档继续，余款 20 物质、67.5 能量，尚需 4.5 工作量。
            world.Orders.Add(new WorkOrder
            {
                Id = 1, ProducerId = 1, Kind = WorkKind.BuildingUpgrade, UnitId = 175, UpgradeTier = TechTier.T2,
                CompletedWork = 139.5, Progress = .96875f, InvestedMass = 620, InvestedEnergy = 2092.5f
            });
            Assign(world, 0, 1);
            world.StepEconomy(67);
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(core).Tier, Is.EqualTo(TechTier.T1));
            Assert.That(world.Manager.GetComponentData<Health>(core).Current, Is.EqualTo(2200));
            world.StepEconomy();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(core).Tier, Is.EqualTo(TechTier.T2));
            Assert.That(world.Manager.GetComponentData<Health>(core).Current, Is.EqualTo(4000));
            var building = world.Manager.GetComponentData<AtlasBuilding>(core);
            Assert.That(building.Mass, Is.EqualTo(1000));
            Assert.That(building.Energy, Is.EqualTo(3360));
            Assert.That(building.Work, Is.EqualTo(204));
            Assert.That(building.UpgradeMass, Is.Zero);

            world.Orders.Add(new WorkOrder
            {
                Id = 2, ProducerId = 1, Kind = WorkKind.Production, UnitId = 168, Position = new float2(16, 14)
            });
            Assign(world, 0, 2);
            world.StepEconomy(300);
            Assert.That(world.Economy[0].CoreMassGeneration, Is.EqualTo(2.5f));
            Assert.That(world.Economy[0].CoreEnergyGeneration, Is.EqualTo(10));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(world.Find(3)).UnitId, Is.EqualTo(168));

            // 仅补足本次升级的最后 1.8 工作量，检查第二次升阶不会覆盖前两笔投入。
            world.Orders.Add(new WorkOrder
            {
                Id = 3, ProducerId = 1, Kind = WorkKind.BuildingUpgrade, UnitId = 175, UpgradeTier = TechTier.T3,
                CompletedWork = 718.2, Progress = .9975f, InvestedMass = 1396.5f, InvestedEnergy = 4788
            });
            Assign(world, 0, 3);
            world.StepEconomy(9);
            Assert.That(world.Manager.GetComponentData<Health>(core).Current, Is.EqualTo(9600));
            building = world.Manager.GetComponentData<AtlasBuilding>(core);
            Assert.That(building.Mass, Is.EqualTo(2400));
            Assert.That(building.Energy, Is.EqualTo(8160));
            Assert.That(building.Work, Is.EqualTo(924));
            world.Orders.Add(new WorkOrder
            {
                Id = 4, ProducerId = 1, Kind = WorkKind.Production, UnitId = 169, Position = new float2(10, 20),
                CompletedWork = 398, Progress = .995f, InvestedMass = 716.4f, InvestedEnergy = 2388
            });
            Assign(world, 0, 4);
            world.StepEconomy(3);
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(world.Find(4)).UnitId, Is.EqualTo(169));
            Assert.That(world.Economy[0].CoreMassGeneration, Is.EqualTo(6));
            Assert.That(world.Economy[0].CoreEnergyGeneration, Is.EqualTo(24));
            Assert.That(world.Manager.GetBuffer<SeatState>(world.Match)[0].LiveCores, Is.EqualTo(1));
        }

        [Test]
        public void LosingASiteOrAPausedFactoryEndsOnlyItsOwnOrder()
        {
            var seats = new[] { CombatTestWorld.Funded(0, 2, 3, 175, 106, 108), CombatTestWorld.Funded(4, 13, 3) };
            using var world = new CombatTestWorld(seats);
            world.Place(world.Units[1], 18, 14);
            world.Place(world.Units[2], 34, 14);
            world.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.Construction, UnitId = 109, Position = new float2(22, 14)
            });
            Assign(world, 1, 1);
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                NewOrderId = 2, FactorySimId = 3, UpgradeBaseTier = TechTier.T2
            });
            world.StepEconomy(90);
            var site = world.Find(world.Orders[0].SiteId);
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(17.5f).Within(.0001f));
            Assert.That(world.Orders[1].InvestedMass, Is.EqualTo(60).Within(.0001f));
            world.Orders.ElementAt(1).Status = WorkStatus.Paused;
            world.Manager.SetComponentData(site, new Health());
            world.Step();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Manager.GetComponentData<Wreckage>(site).MassValue, Is.EqualTo(8.75f).Within(.0001f));
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Paused));

            world.StepEconomy();
            world.Kill(2);
            world.Step();
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Manager.GetComponentData<Wreckage>(world.Units[2]).MassValue, Is.EqualTo(135).Within(.0001f));
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match)[0].Lost, Is.EqualTo(2));
            Assert.That(world.State.Finished, Is.False);
        }

        [Test]
        public void TwoFloatingCoresCannotDeliverIntoTheSameSpaceAtOnce()
        {
            var seats = new[] { CombatTestWorld.Funded(0, 2, 3, 175, 175), CombatTestWorld.Funded(4, 13, 3) };
            using var world = new CombatTestWorld(seats, terrain: (x, z) => new MapCell(ElevationTier.Shallows));
            world.Place(world.Units[0], 10, 14);
            world.Place(world.Units[1], 22, 14);
            for (int i = 1; i >= 0; i--)
            {
                uint id = (uint)i + 1;
                world.Orders.Add(new WorkOrder
                {
                    Id = id, ProducerId = id, Kind = WorkKind.Production, UnitId = 106, Position = new float2(16, 14)
                });
                Assign(world, i, id);
            }
            world.StepEconomy(90);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Orders[1].ExitBlocked, Is.True);
            Assert.That(world.State.NextSimId, Is.EqualTo(4));
            var first = world.Find(4);
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(first).Domain, Is.EqualTo(CombatDomain.SeaSurface));
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match)[0].SeaSurface.Built, Is.EqualTo(1));
            world.Place(first, 16, 6);
            world.StepEconomy();
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match)[0].SeaSurface.Built, Is.EqualTo(2));
        }

        [Test]
        public void RetoolingCarriesPaidWorkOnlyAndCannotDeliverAnUnfundedOrder()
        {
            var seats = new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108), CombatTestWorld.Funded(4, 13, 3) };
            using var world = new CombatTestWorld(seats);
            world.Place(world.Units[1], 22, 14);
            var exit = new float2(28, 14);
            world.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.Production, ProducerId = 2, UnitId = 111, Position = exit, Progress = .5f
            });
            Assign(world, 1, 1);
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = 2, TargetUnitId = 113, ExitPosition = exit
            });
            world.StepEconomy();
            Assert.That(world.Orders[1].CompletedWork, Is.EqualTo(2d / 30).Within(.00001));
            Assert.That(world.Orders[1].InvestedMass, Is.EqualTo(.4).Within(.00001));
            Assert.That(world.Orders[1].InvestedEnergy, Is.EqualTo(4d / 3).Within(.00001));
            Assert.That(world.State.NextSimId, Is.EqualTo(3));

            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = 3, TargetUnitId = 111, ExitPosition = exit
            });
            world.StepEconomy();
            Assert.That(world.Orders[2].CompletedWork, Is.EqualTo(4d / 30).Within(.00001));
            Assert.That(world.Orders[2].InvestedMass, Is.EqualTo(.8).Within(.00001));
            Assert.That(world.Orders[2].InvestedEnergy, Is.EqualTo(8d / 3).Within(.00001));
            world.Orders.Add(new WorkOrder
            {
                Id = 4, Kind = WorkKind.Production, ProducerId = 1, UnitId = 106,
                Position = world.Pose(0).Position + new float2(0, 6), Progress = 1
            });
            Assign(world, 0, 4);
            world.StepEconomy();
            Assert.That(world.Orders[3].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.State.NextSimId, Is.EqualTo(3));
        }

        [Test]
        public void FactoryTierAndDurabilityChangeTogetherAfterTheLastPayment()
        {
            var seats = new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108), CombatTestWorld.Funded(4, 13, 3) };
            using var world = new CombatTestWorld(seats);
            var factory = world.Units[1];
            world.Manager.SetComponentData(factory, new Health { Current = 250 });
            world.Orders.Add(new WorkOrder
            {
                Id = 1, ProducerId = 2, Kind = WorkKind.FactoryUpgrade, UnitId = 108, UpgradeTier = TechTier.T3
            });
            Assign(world, 1, 1);
            world.StepEconomy();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);

            world.Orders.Add(new WorkOrder
            {
                Id = 2, ProducerId = 2, Kind = WorkKind.FactoryUpgrade, UnitId = 108, UpgradeTier = TechTier.T2,
                CompletedWork = 78, Progress = .975f, InvestedMass = 780, InvestedEnergy = 2808
            });
            Assign(world, 1, 2);
            world.StepEconomy(29);
            Assert.That(world.Manager.GetComponentData<UniversalFactoryState>(factory).BaseTier, Is.EqualTo(TechTier.T1));
            world.StepEconomy();
            Assert.That(world.Manager.GetComponentData<UniversalFactoryState>(factory).BaseTier, Is.EqualTo(TechTier.T2));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(factory).Tier, Is.EqualTo(TechTier.T2));
            Assert.That(world.Manager.GetComponentData<Health>(factory).Current, Is.EqualTo(750));
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(factory).Work, Is.EqualTo(110));
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match)[0].UnitsBuilt, Is.Zero);
        }
    }
}

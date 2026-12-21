using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasResourcesTests
    {
        [Test]
        public void StorageAdjacencyAndDestructionChangeOnlyOwnedIncomeAndCapacity()
        {
            var seats = new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 107, 172, 172, 172, 172),
                CombatTestWorld.Funded(2, 2, 9, 175, 172),
                CombatTestWorld.Funded(4, 13, 3, 175),
                CombatTestWorld.Funded(7, 13, 9, 175)
            };
            using var world = new CombatTestWorld(seats, height: 12,
                deposits: new[] { new int2(6, 3) }, reverseAllocation: true);
            world.Manager.AddBuffer<DepositSettlement>(world.Match);
            float edge = world.Map.CellSize / 3;
            world.Place(world.Units[2], 26 + edge, 14 + edge);
            world.Place(world.Units[7], 26, 14 + edge);
            world.StepEconomy();
            Assert.That(world.Economy[0].MiningRate, Is.EqualTo(4), "对角与队友的储仓均不增产");
            Assert.That(world.Economy[0].CoreMassGeneration, Is.EqualTo(1));
            Assert.That(world.Economy[0].CoreEnergyGeneration, Is.EqualTo(4));
            Assert.That(world.Economy[1].MiningRate, Is.Zero);
            Assert.That(world.Economy[0].TotalEnergyOverflowLoss, Is.EqualTo(4d / 30).Within(1e-6));

            world.Place(world.Units[2], 26 + edge, 14);
            world.StepEconomy();
            var seat = world.Economy[0];
            Assert.That(seat.ActiveExtractors, Is.EqualTo(1));
            Assert.That(seat.MiningRate, Is.EqualTo(4.3125f));
            Assert.That(seat.MassGeneration, Is.EqualTo(5.3125f));
            Assert.That(seat.TotalMassMined, Is.EqualTo(8.3125 / 30).Within(1e-6));
            Assert.That(seat.TotalCoreMass, Is.EqualTo(2d / 30).Within(1e-6));
            Assert.That(seat.TotalMassGenerated, Is.EqualTo(10.3125 / 30).Within(1e-6));
            var settlements = world.Manager.GetBuffer<DepositSettlement>(world.Match);
            Assert.That(settlements.Length, Is.EqualTo(1));
            Assert.That(settlements[0].SeatIndex, Is.Zero);
            Assert.That(settlements[0].Mass, Is.EqualTo(4.3125 / 30).Within(1e-6));

            world.Place(world.Units[7], 14, 38);
            world.Place(world.Units[3], 26 - edge, 14);
            world.Place(world.Units[4], 26, 14 + edge);
            world.Place(world.Units[5], 26, 14 - edge);
            world.StepEconomy();
            Assert.That(world.Economy[0].MiningRate, Is.EqualTo(6));
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(1510));

            world.Economy.ElementAt(0).MassStored = 1500;
            world.Kill(2);
            world.Step();
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(1210));
            Assert.That(world.Economy[0].MassStored, Is.EqualTo(1210));
            Assert.That(world.Economy[0].TotalMassOverflowLoss, Is.EqualTo(290));
            Assert.That(world.Economy[1].MassStorageCap, Is.EqualTo(510));
            world.StepEconomy();
            Assert.That(world.Economy[0].MiningRate, Is.EqualTo(5.6875f));
            Assert.That(world.Economy[0].TotalMassOverflowLoss, Is.EqualTo(290 + 6.6875 / 30).Within(1e-6));
        }

        [Test]
        public void GeneratorsBenefitFromMatchingStorageAndFabricatorsRequirePaidPower()
        {
            var home = CombatTestWorld.Funded(0, 2, 3, 175, 109, 170, 171, 173, 174);
            home.StartingMass = home.StartingEnergy = 0;
            using var world = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 13, 3) });
            world.Place(world.Units[1], 22, 14);
            world.Place(world.Units[2], 32, 16);
            world.Place(world.Units[3], 42, 14);
            world.Place(world.Units[4], 22 + 4f / 3, 14);
            world.StepEconomy();
            var first = world.Economy[0];
            Assert.That(first.EnergyGeneration, Is.EqualTo(331.9375f));
            Assert.That(first.EnergyStorageCap, Is.EqualTo(2760));
            Assert.That(first.EnergySpent, Is.EqualTo(8.1).Within(1e-5));
            Assert.That(first.FabricationRate, Is.EqualTo(4));
            Assert.That(first.MiningRate, Is.Zero);
            Assert.That(first.MassStored, Is.EqualTo(5d / 30).Within(1e-6));

            var fabricator = world.Units[5];
            world.Manager.SetComponentData(fabricator, new EnergyConsumer { Paused = true });
            // T1 能量储仓只为 T2 发电厂提供半格有效共边。
            world.Place(world.Units[4], 34, 16 + 2f / 3);
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyGeneration, Is.EqualTo(331.404296875).Within(1e-4));
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(world.Economy[0].FabricationRate, Is.Zero);

            world.Manager.SetComponentData(fabricator, new EnergyConsumer());
            world.Economy.ElementAt(0).EnergyStored = 0;
            world.Kill(3);
            world.StepEconomy(5);
            var stalled = world.Economy[0];
            Assert.That(stalled.EnergyStalled, Is.True);
            Assert.That(stalled.EnergyStored, Is.GreaterThan(8.1f), "恢复少量库存不会自动开启制造器");
            Assert.That(stalled.EnergySpent, Is.Zero);
            Assert.That(stalled.FabricationRate, Is.Zero);
            Assert.That(stalled.TotalMassFabricated, Is.EqualTo(4d / 30).Within(1e-6));
            Assert.That(world.Manager.GetComponentData<EnergyConsumer>(fabricator).Stalled, Is.True);
        }

        [Test]
        public void TwoRequestsForTheSameBuildingCellsOnlyNeedOneFirstPaymentToRestart()
        {
            var home = CombatTestWorld.Funded(0, 2, 3, 175, 106, 106, 107, 107, 109, 109);
            home.StartingMass = home.StartingEnergy = 0;
            using var world = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 13, 3) },
                deposits: new[] { new int2(8, 2), new int2(8, 5) });
            world.Place(world.Units[5], 38, 10);
            world.Place(world.Units[6], 38, 22);
            BuildStorage(world, 2, 18);
            BuildStorage(world, 1, 10);
            world.Orders.ElementAt(0).Position = new float2(18, 10);
            world.Place(world.Units[2], 22, 10);
            world.Economy.ElementAt(0).MassStalled = true;
            world.Economy.ElementAt(0).EnergyStalled = true;
            world.StepEconomy();

            var seat = world.Economy[0];
            Assert.That(seat.MassGeneration, Is.EqualTo(9));
            Assert.That(seat.EnergyGeneration, Is.EqualTo(28));
            Assert.That(seat.MassDemand, Is.EqualTo(6).Within(.00001));
            Assert.That(seat.PendingRecoveryEnergyDemand, Is.EqualTo(20).Within(.00001));
            Assert.That(seat.MassStalled || seat.EnergyStalled, Is.False);
            Assert.That(world.Orders[0].Id, Is.EqualTo(1));
            Assert.That(world.Orders[0].SiteId, Is.Not.Zero);
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(.2).Within(.00001));
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[1].ExitBlocked, Is.True);
            Assert.That(world.Orders[1].InvestedMass, Is.Zero);
            Assert.That(world.Orders[1].InvestedEnergy, Is.Zero);
        }

        [Test]
        public void DualCostsFreezeTogetherUntilExplicitOrSustainableRecovery()
        {
            var home = CombatTestWorld.Funded(0, 2, 3, 175, 106, 106, 107, 107, 109, 109);
            home.StartingMass = .05f;
            using var world = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 13, 3) },
                deposits: new[] { new int2(8, 2), new int2(8, 5) });
            world.Place(world.Units[5], 38, 10);
            world.Place(world.Units[6], 38, 22);
            BuildStorage(world, 1, 10);
            BuildStorage(world, 2, 18);

            // 两名工程兵每秒合计使用 12 物质、40 能量，本席每秒仅收入 9 物质、28 能量。
            // 开局物质库存只够补半步差额，两处工地应同时停工。
            world.StepEconomy();
            Assert.That(world.Economy[0].MassStalled, Is.True);
            Assert.That(world.Economy[0].EnergyStalled, Is.False);
            Assert.That(world.Economy[0].MassSpent, Is.EqualTo(.2f).Within(1e-5));
            Assert.That(world.Economy[0].EnergySpent, Is.EqualTo(2d / 3).Within(1e-5));
            float paid = world.Orders[0].InvestedMass;
            Assert.That(paid, Is.EqualTo(.1f).Within(1e-5));
            Assert.That(world.Orders[1].InvestedMass, Is.EqualTo(paid));
            Assert.That(world.Orders[0].SiteId, Is.Not.Zero);
            Assert.That(world.Orders[1].SiteId, Is.Not.Zero);

            world.StepEconomy(3);
            Assert.That(world.Economy[0].MassStored, Is.GreaterThan(1));
            Assert.That(world.Economy[0].MassStallTicks, Is.EqualTo(4));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(paid));
            Assert.That(world.Orders[1].InvestedMass, Is.EqualTo(paid));
            world.Orders.ElementAt(0).ResumeRequested = true;
            world.Orders.ElementAt(1).ResumeRequested = true;
            world.StepEconomy();
            Assert.That(world.Economy[0].MassStalled, Is.False);
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(.3f).Within(1e-5));
            Assert.That(world.Orders[1].InvestedMass, Is.EqualTo(.3f).Within(1e-5));

            world.Economy.ElementAt(0).EnergyStored = 0;
            world.StepEconomy(3);
            Assert.That(world.Economy[0].PendingRecoveryEnergyDemand, Is.EqualTo(40).Within(1e-5));
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            world.Orders.ElementAt(1).Status = WorkStatus.Paused;
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyStalled, Is.False);
            Assert.That(world.Economy[0].AnyStallTicks, Is.EqualTo(7));
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(.5f).Within(1e-5));
            Assert.That(world.Orders[1].InvestedMass, Is.EqualTo(.3f).Within(1e-5));
        }

        private static void BuildStorage(CombatTestWorld world, int engineer, float z)
        {
            world.Place(world.Units[engineer], 14, z);
            world.Orders.Add(new WorkOrder
            {
                Id = (uint)engineer, Kind = WorkKind.Construction, UnitId = 172,
                ProducerId = (uint)engineer + 1, Position = new float2(18, z)
            });
            world.Manager.SetComponentData(world.Units[engineer], new WorkAssignment { OrderId = (uint)engineer });
        }

        [Test]
        public void CoreAndMineSuspendOnlyAfterTheFirstUpgradePayment()
        {
            var home = CombatTestWorld.Funded(0, 2, 3, 175, 107);
            home.StartingMass = home.StartingEnergy = 0;
            using var world = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 13, 3) },
                deposits: new[] { new int2(6, 3) });
            world.Manager.AddBuffer<DepositSettlement>(world.Match);
            for (int i = 0; i < 2; i++)
            {
                uint id = (uint)i + 1;
                world.Orders.Add(new WorkOrder
                {
                    Id = id, Kind = WorkKind.BuildingUpgrade, UnitId = i == 0 ? (ushort)175 : (ushort)107,
                    ProducerId = id, UpgradeTier = TechTier.T2
                });
                world.Manager.SetComponentData(world.Units[i], new WorkAssignment { OrderId = id });
            }
            world.StepEconomy();
            Assert.That(world.Economy[0].MassGeneration, Is.EqualTo(5));
            Assert.That(world.Economy[0].EnergyGeneration, Is.EqualTo(4));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            Assert.That(world.Manager.GetBuffer<DepositSettlement>(world.Match).Length, Is.EqualTo(1));

            world.Economy.ElementAt(0).MassStored = 100;
            world.Economy.ElementAt(0).EnergyStored = 300;
            world.Orders.ElementAt(0).ResumeRequested = true;
            world.Orders.ElementAt(1).ResumeRequested = true;
            world.StepEconomy();
            Assert.That(world.Economy[0].MassGeneration, Is.Zero);
            Assert.That(world.Economy[0].EnergyGeneration, Is.Zero);
            Assert.That(world.Economy[0].EnergySpent, Is.EqualTo(1.8).Within(1e-5));
            Assert.That(world.Economy[0].ActiveExtractors, Is.Zero);
            Assert.That(world.Manager.GetBuffer<DepositSettlement>(world.Match).Length, Is.Zero);

            world.Orders.ElementAt(0).Status = WorkStatus.Paused;
            world.Orders.ElementAt(1).Status = WorkStatus.Paused;
            world.StepEconomy();
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(310));
            Assert.That(world.Economy[0].MassGeneration, Is.Zero);
            Assert.That(world.Economy[0].EnergyGeneration, Is.Zero);
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            world.Orders.ElementAt(0).Status = WorkStatus.Canceled;
            world.Orders.ElementAt(1).Status = WorkStatus.Canceled;
            world.StepEconomy();
            Assert.That(world.Economy[0].MassGeneration, Is.EqualTo(5));
            Assert.That(world.Economy[0].EnergyGeneration, Is.EqualTo(4));
        }

        [Test]
        public void PowerCanRestartFabricationWithoutStartingAnUnfundedSite()
        {
            var home = CombatTestWorld.Funded(0, 2, 3, 175, 106, 171, 174);
            home.StartingMass = home.StartingEnergy = 0;
            using var world = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 13, 3) });
            world.Place(world.Units[2], 34, 14);
            world.Place(world.Units[3], 26, 14);
            BuildStorage(world, 1, 10);

            var plant = world.Units[2];
            var health = world.Manager.GetComponentData<Health>(plant);
            world.Manager.RemoveComponent<Health>(plant);
            world.StepEconomy();
            Assert.That(world.Economy[0].MassStalled, Is.True);
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            Assert.That(world.Orders[0].SiteId, Is.Zero);

            // 恢复的电力够制造器运转，仍不足以让它和施工同时持续运行。
            world.Manager.AddComponentData(plant, health);
            world.StepEconomy(5);
            Assert.That(world.Economy[0].FabricationRate, Is.EqualTo(4));
            Assert.That(world.Economy[0].EnergySpent, Is.EqualTo(8.1).Within(1e-5));
            Assert.That(world.Economy[0].EnergyStalled, Is.False);
            Assert.That(world.Economy[0].MassStalled, Is.True);
            Assert.That(world.Orders[0].SiteId, Is.Zero);
            Assert.That(world.Orders[0].InvestedMass, Is.Zero);
            Assert.That(world.Orders[0].InvestedEnergy, Is.Zero);

            world.Orders.ElementAt(0).ResumeRequested = true;
            world.StepEconomy();
            Assert.That(world.Orders[0].SiteId, Is.Not.Zero);
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(.2f).Within(1e-5));
            Assert.That(world.Economy[0].MassStalled, Is.False);
        }

        [Test]
        public void FactoryUpgradeUsesTheSharedLengthUntilTheGeneratorIsDestroyed()
        {
            var home = CombatTestWorld.Funded(0, 2, 3, 175, 108, 171);
            using var world = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 13, 3) });
            world.Place(world.Units[1], 22, 14);
            world.Place(world.Units[2], 26, 14);
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, UpgradeBaseTier = TechTier.T2, NewOrderId = 1
            });
            world.StepEconomy();
            // 两座 3×3 建筑共用一整条边，占母厂周长的四分之一。
            Assert.That(world.Economy[0].MassDemand, Is.EqualTo(21.5625f).Within(1e-5));
            Assert.That(world.Economy[0].PendingRecoveryEnergyDemand, Is.EqualTo(77.625f).Within(1e-5));
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(.71875f).Within(1e-5));
            double start = world.Orders[0].CompletedWork;
            Assert.That(start, Is.EqualTo(.071875).Within(1e-6));

            world.Kill(2);
            world.StepEconomy();
            Assert.That(world.Economy[0].MassDemand, Is.EqualTo(20).Within(1e-5));
            Assert.That(world.Economy[0].PendingRecoveryEnergyDemand, Is.EqualTo(72).Within(1e-5));
            Assert.That(world.Economy[0].MassSpent, Is.EqualTo(2d / 3).Within(1e-5));
            Assert.That(world.Orders[0].CompletedWork - start, Is.EqualTo(1d / 15).Within(1e-6));
        }
    }
}

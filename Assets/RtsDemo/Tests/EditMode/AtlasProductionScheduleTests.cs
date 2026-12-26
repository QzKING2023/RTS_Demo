using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasProductionScheduleTests
    {
        const ushort Tank = 111, Engineer = 106;

        static CombatTestWorld Start(bool expensive = false, bool heavyUpkeep = false)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175, 108, 108, 109),
                CombatTestWorld.Funded(4, 38, 6, 175, 108, 106, 109)
            }, width: 44, height: 16, configure: unit =>
            {
                if (heavyUpkeep && unit.UnitId == 108) unit.Economy.EnergyUpkeep = 100;
                if (!expensive || unit.UnitId != Tank) return;
                unit.Combat.MassCost = 600;
                unit.Combat.EnergyCost = 1800;
                unit.Combat.BuildTime = 120;
            });
            world.Place(world.Units[1], 30, 14);
            world.Place(world.Units[2], 30, 38);
            world.Place(world.Units[5], 146, 14);
            world.EnableAi(17, 0);
            world.Manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            return world;
        }

        static float2 Cost(CombatTestWorld world, ushort id)
        {
            Assert.That(world.Catalog.TryGetById(id, out var product), Is.True);
            return new float2(product.Combat.MassCost, product.Combat.EnergyCost);
        }

        static void Stock(CombatTestWorld world, float2 stock)
        {
            var economies = world.Economy;
            var economy = economies[0];
            economy.MassStored = stock.x;
            economy.EnergyStored = stock.y;
            economies[0] = economy;
        }

        static void CheckCommand(CombatTestWorld world, int index, uint factory, ushort product)
        {
            var command = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match)[index];
            var result = world.Ai.LastProductionSchedule(0)[index];
            Assert.That(command.FactorySimId, Is.EqualTo(factory));
            Assert.That(command.TargetUnitId, Is.EqualTo(product));
            Assert.That(command.NewOrderId, Is.Positive);
            Assert.That(result.OrderId, Is.EqualTo(command.NewOrderId));
            Assert.That(result.Status, Is.EqualTo(AtlasProductionStatus.Submitted));
            Assert.That(result.Reserved, Is.EqualTo(Cost(world, product)));
        }

        static void CheckSettlement(CombatTestWorld world)
        {
            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).AsNativeArray().ToArray();
            world.StepEconomy();
            var receipts = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match);
            Assert.That(receipts.Length, Is.EqualTo(commands.Length));
            for (int i = 0; i < commands.Length; i++)
            {
                var receipt = receipts[i];
                Assert.That(receipt.Command, Is.EqualTo(commands[i]));
                Assert.That(receipt.Rejection, Is.EqualTo(FactoryRetoolRejection.None));
                Assert.That(receipt.Order.Id, Is.EqualTo(commands[i].NewOrderId));
                Assert.That(receipt.Order.ProducerId, Is.EqualTo(commands[i].FactorySimId));
                Assert.That(receipt.Order.UnitId, Is.EqualTo(commands[i].TargetUnitId));
            }
        }

        [TestCase(2)]
        [TestCase(3)]
        public void OneOrderFollowsPriority(int first)
        {
            CheckPriority(first, limitMass: true);
            CheckPriority(first, limitMass: false);
        }

        static void CheckPriority(int first, bool limitMass)
        {
            using var world = Start();
            world.StepEconomy(15);
            Assert.That(world.Economy[0].MassGeneration, Is.Positive);
            Assert.That(world.Economy[0].EnergyGeneration, Is.Positive);
            var cost = Cost(world, Tank);
            var stock = cost * (limitMass ? new float2(1, 2) : new float2(2, 1));
            Stock(world, stock);
            world.Ai.SetProductionSchedule(0, (lines, available) =>
            {
                foreach (var line in lines) Assert.That(line.Products.Candidates, Does.Contain(Tank));
                Assert.That(available, Is.EqualTo(lines.Count == 2 ? stock : stock - cost));
                return (lines.Count == 2 ? (uint)first : lines[0].FactoryId, Tank);
            });

            world.Ai.Update();

            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.EqualTo(1));
            CheckCommand(world, 0, (uint)first, Tank);
            var results = world.Ai.LastProductionSchedule(0);
            Assert.That(results.Count, Is.EqualTo(2));
            Assert.That(results[1].FactoryId, Is.EqualTo(5 - first));
            Assert.That(results[1].Status, Is.EqualTo(AtlasProductionStatus.Rejected));
            Assert.That(results[1].OrderId, Is.Zero);
            Assert.That(results[1].Reserved, Is.EqualTo(float2.zero));
            CheckSettlement(world);
        }

        [Test]
        public void StoredEnergyFundsFirstStepDespiteNetDrain()
        {
            using var world = Start(heavyUpkeep: true);
            world.StepEconomy(15);
            var economy = world.Economy[0];
            var stock = new float2(100, 180);
            Assert.That(economy.EnergyDemand - economy.EnergyGeneration, Is.GreaterThan(stock.y / 3f));
            Stock(world, stock);
            world.Ai.SetProductionSchedule(0, (lines, available) =>
            {
                if (lines.Count == 1) return default;
                Assert.That(available, Is.EqualTo(stock));
                return (2u, Tank);
            });

            world.Ai.Update();

            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.EqualTo(1));
            CheckCommand(world, 0, 2, Tank);
            CheckSettlement(world);
        }

        [Test]
        public void EngineerAndTankShareStockInOrder()
        {
            using var world = Start();
            var tank = Cost(world, Tank);
            var stock = Cost(world, Engineer) + tank;
            Stock(world, stock);
            world.Ai.SetProductionSchedule(0, (lines, available) =>
            {
                Assert.That(available, Is.EqualTo(lines.Count == 2 ? stock : tank));
                return lines.Count == 2 ? (3u, Engineer) : (2u, Tank);
            });

            world.Ai.Update();

            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.EqualTo(2));
            CheckCommand(world, 0, 3, Engineer);
            CheckCommand(world, 1, 2, Tank);
            var results = world.Ai.LastProductionSchedule(0);
            Assert.That(results[0].OrderId, Is.Not.EqualTo(results[1].OrderId));
            Assert.That(results[0].Reserved + results[1].Reserved, Is.EqualTo(stock));
            CheckSettlement(world);
        }

        [Test]
        public void ExpensiveOrderStartsBeforeFullCostIsStored()
        {
            using var world = Start(expensive: true);
            var cost = Cost(world, Tank);
            var stock = new float2(210, 720);
            Stock(world, stock);
            world.Ai.SetProductionSchedule(0, (lines, available) =>
            {
                Assert.That(available, Is.EqualTo(lines.Count == 2 ? stock : stock - cost));
                return (lines[0].FactoryId, Tank);
            });

            world.Ai.Update();

            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.EqualTo(1));
            var results = world.Ai.LastProductionSchedule(0);
            CheckCommand(world, 0, results[0].FactoryId, Tank);
            Assert.That(results[1].Status, Is.EqualTo(AtlasProductionStatus.Rejected));
            Assert.That(results[1].Reserved, Is.EqualTo(float2.zero));
            CheckSettlement(world);
        }

        [Test]
        public void CoreReplacesMissingEngineerWithoutFactory()
        {
            CheckCoreRecovery(underAttack: false);
            CheckCoreRecovery(underAttack: true);
        }

        static void CheckCoreRecovery(bool underAttack)
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 6, 6, 175),
                underAttack ? CombatTestWorld.Funded(4, 38, 6, 175, Tank) : CombatTestWorld.Funded(4, 38, 6, 175)
            }, width: 44, height: 16);
            world.EnableAi(17, 0);
            if (underAttack)
            {
                var core = world.Manager.GetComponentData<Health>(world.Units[0]);
                core.Current *= .5f;
                world.Manager.SetComponentData(world.Units[0], core);
                var position = world.Pose(0).Position + new float2(16, 0);
                world.Place(world.Units[2], position.x, position.y);
                world.Manager.SetComponentData(world.Units[2], new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = position }
                });
            }
            int calls = 0;
            world.Ai.SetProductionSchedule(0, (lines, available) => { calls++; return default; });

            world.Ai.Update();

            Assert.That(calls, Is.Zero);
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            var order = world.Orders[0];
            Assert.That(order.Kind, Is.EqualTo(WorkKind.Production));
            Assert.That(order.ProducerId, Is.EqualTo(1));
            Assert.That(order.UnitId, Is.EqualTo(Engineer));
            Assert.That(order.SeatIndex, Is.Zero);
        }

        [Test]
        public void BusyFactoryKeepsCommandAndInvalidFactoryLeavesOthersUndecided()
        {
            using var world = Start();
            var prior = new FactoryRetoolCommand { FactorySimId = 2, NewOrderId = 81,
                TargetModule = FactoryModuleKind.Land, TargetUnitId = Tank, ExitPosition = new float2(30, 14) };
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(prior);
            world.Ai.SetProductionSchedule(0, (lines, available) =>
            {
                Assert.That(lines.Count, Is.EqualTo(1));
                Assert.That(lines[0].FactoryId, Is.EqualTo(3));
                return (99u, Tank);
            });

            world.Ai.Update();

            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            Assert.That(commands.Length, Is.EqualTo(1));
            Assert.That(commands[0], Is.EqualTo(prior));
            var results = world.Ai.LastProductionSchedule(0);
            Assert.That(results.Count, Is.EqualTo(3));
            Assert.That(results[0].FactoryId, Is.EqualTo(2));
            Assert.That(results[0].Status, Is.EqualTo(AtlasProductionStatus.UpstreamBusy));
            Assert.That(results[1].FactoryId, Is.EqualTo(99));
            Assert.That(results[1].Status, Is.EqualTo(AtlasProductionStatus.Rejected));
            Assert.That(results[2].FactoryId, Is.EqualTo(3));
            Assert.That(results[2].Status, Is.EqualTo(AtlasProductionStatus.OutsideScope));
            Assert.That(results[2].HadOpportunity, Is.False);
            foreach (var result in results) Assert.That(result.Reserved, Is.EqualTo(float2.zero));
            Assert.That(world.Orders.Length, Is.Zero);
        }

        [Test]
        public void UnbindingRestoresCoreAndFactoryDecisions()
        {
            using var baseline = Start();
            using var bound = Start();
            int calls = 0;
            bound.Ai.SetProductionSchedule(0, (lines, available) => { calls++; return default; });
            bound.Ai.Update();
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(bound.Orders.Length, Is.Zero);
            Assert.That(bound.Manager.GetBuffer<FactoryRetoolCommand>(bound.Match).Length, Is.Zero);
            bound.Ai.SetProductionSchedule(0, null);
            baseline.StepEconomy(15);
            bound.StepEconomy(15);
            baseline.Ai.Update();
            bound.Ai.Update();

            Assert.That(calls, Is.EqualTo(1));
            Assert.That(bound.Ai.LastProductionSchedule(0), Is.Empty);
            Assert.That(baseline.Orders[0].UnitId, Is.EqualTo(Engineer));
            Assert.That(bound.Orders[0], Is.EqualTo(baseline.Orders[0]));
            var expected = baseline.Manager.GetBuffer<FactoryRetoolCommand>(baseline.Match).AsNativeArray().ToArray();
            Assert.That(expected.Length, Is.EqualTo(2));
            CollectionAssert.AreEqual(expected,
                bound.Manager.GetBuffer<FactoryRetoolCommand>(bound.Match).AsNativeArray().ToArray());
        }

        [Test]
        public void WaitingLeavesStockForNextFactory()
        {
            using var world = Start();
            var stock = Cost(world, Engineer);
            Stock(world, stock);
            world.Ai.SetProductionSchedule(0, (lines, available) =>
            {
                Assert.That(available, Is.EqualTo(stock));
                return lines.Count == 2 ? (2u, (ushort)0) : (3u, Engineer);
            });

            world.Ai.Update();

            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            Assert.That(commands.Length, Is.EqualTo(1));
            var results = world.Ai.LastProductionSchedule(0);
            Assert.That(results[0].Status, Is.EqualTo(AtlasProductionStatus.Waiting));
            Assert.That(results[0].Reserved, Is.EqualTo(float2.zero));
            Assert.That(commands[0].FactorySimId, Is.EqualTo(3));
            Assert.That(commands[0].TargetUnitId, Is.EqualTo(Engineer));
            Assert.That(results[1].OrderId, Is.EqualTo(commands[0].NewOrderId));
            Assert.That(results[1].Reserved, Is.EqualTo(stock));
        }

        [Test]
        public void WaitingAndInvalidProductDoNotTriggerAutomaticRecruitment()
        {
            using var world = Start();
            world.Ai.SetProductionSchedule(0, (lines, available) =>
                lines.Count == 2 ? (2u, (ushort)0) : (3u, ushort.MaxValue));

            world.Ai.Update();

            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
            Assert.That(world.Orders.Length, Is.Zero);
            var results = world.Ai.LastProductionSchedule(0);
            Assert.That(results[0].Status, Is.EqualTo(AtlasProductionStatus.Waiting));
            Assert.That(results[1].Status, Is.EqualTo(AtlasProductionStatus.Rejected));
            foreach (var result in results) Assert.That(result.Reserved, Is.EqualTo(float2.zero));
        }
    }
}

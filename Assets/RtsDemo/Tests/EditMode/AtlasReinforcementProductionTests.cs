using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasReinforcementProductionTests
    {
        static string OptionName(AtlasFactoryOption option) => option.Action switch
        {
            AtlasFactoryAction.Wait => "主动等待",
            AtlasFactoryAction.Upgrade => $"升到 {option.Tier}",
            _ => option.Product switch
            {
                105 => "T1 轻型战斗机（105）",
                106 => "工程兵（106）",
                111 => "T1 轻型坦克（111）",
                112 => "T1 轮式突袭车（112）",
                113 => "T1 地面侦察车（113）",
                _ => $"产品编号 {option.Product}"
            }
        };

        [Test]
        public void AQueuedOrderReservesResourcesAndAnExitWithoutRemovingTheProductFromAnotherFactory()
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 101, 108, 108, 106, 109);
            using var game = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10,
                terrain: (x, y) => new MapCell(x >= 10 && x <= 21 && !(x == 16 && y == 4)
                    ? ElevationTier.Seabed : ElevationTier.Plains));
            game.Place(game.Units[1], 62, 18);
            game.Place(game.Units[2], 70, 18);
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            var site = new float2(66, 18);
            game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
                { FactorySimId = 2, NewOrderId = 70, TargetUnitId = 111, TargetModule = FactoryModuleKind.Land, ExitPosition = site });
            game.StepAiFull();
            observer.Observe(game.Manager, game.Match);
            var decisions = observer.Seats[0].Decisions;
            var first = decisions.Single(d => d.Decision.Factory == 2);
            Assert.That(first.Decision.Task, Is.EqualTo(AtlasFactoryTask.Queued));
            Assert.That(first.Candidates, Is.Empty);
            Assert.That(first.Decision.CommandIndex, Is.EqualTo(-1));
            var next = decisions.Single(d => d.Decision.Factory == 3);
            Assert.That(next.Decision.Committed.x, Is.GreaterThanOrEqualTo(35));
            Assert.That(next.Decision.Committed.y, Is.GreaterThanOrEqualTo(120));
            var tank = next.Candidates.Single(o => o.Product == 111);
            Assert.That(tank.Position, Is.EqualTo(site));
            Assert.That(tank.Risk.HasFlag(AtlasFactoryRisk.BlockedExit), Is.True);
            Assert.That(tank.Exclusion, Is.EqualTo(AtlasFactoryExclusion.None));
        }

        [Test]
        public void AnUpgradeKeepsTheProductionAlternativesAndOccupiesTheLineUntilItCompletes()
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 101, 108, 106, 107, 107, 107, 109, 109, 109, 109, 111, 113);
            using var game = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4, 101, 102) }, 32, 10,
                deposits: new[] { new int2(4, 6), new int2(4, 2), new int2(2, 4) });
            game.Place(game.Units[1], 22, 18);
            game.Place(game.Units[3], 18, 26);
            game.Place(game.Units[4], 18, 10);
            game.Place(game.Units[5], 10, 18);
            game.Manager.SetComponentData(game.Units.Last(), new TeamIntel
                { Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = game.Pose(game.Units.Length - 1).Position } });
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            for (int i = 0; i < 180; i++)
            {
                game.StepAiFull();
                observer.Observe(game.Manager, game.Match);
            }
            var records = observer.Seats[0].Decisions;
            var first = records.First();
            Assert.That(first.Decision.Choice.Action, Is.EqualTo(AtlasFactoryAction.Upgrade));
            Assert.That(first.Candidates.Any(x => x.Action == AtlasFactoryAction.Produce && x.Product == 111), Is.True);
            Assert.That(first.Decision.Command.UpgradeBaseTier, Is.EqualTo(TechTier.T2));
            Assert.That(first.Outcome.UpgradeTick, Is.EqualTo(180));
            Assert.That(first.Outcome.Order.InvestedMass, Is.EqualTo(140).Within(.001));
            Assert.That(first.Outcome.Order.InvestedEnergy, Is.EqualTo(480).Within(.001));
            Assert.That(records.Count, Is.GreaterThan(1));
            foreach (var next in records.Skip(1))
            {
                Assert.That(next.Decision.Task, Is.EqualTo(AtlasFactoryTask.Occupied));
                Assert.That(next.Candidates, Is.Empty);
                Assert.That(next.Decision.Choice.Action, Is.EqualTo(AtlasFactoryAction.None));
                Assert.That(next.Receipt.HasValue, Is.False);
            }
        }

        [Test]
        public void AnOccupiedFactoryRemainsBusyWhileItsAssignmentIsMissing()
        {
            using var game = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 4, 4, 101, 108, 106, 109),
                CombatTestWorld.Funded(4, 28, 4) }, 32, 10);
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            game.Orders.Add(new WorkOrder { Id = 1, ProducerId = 2, Kind = WorkKind.FactoryUpgrade,
                UnitId = 108, UpgradeTier = TechTier.T2 });
            game.Manager.SetComponentData(game.Units[1], new UniversalFactoryState { BaseTier = TechTier.T1, ActiveOrderId = 1 });
            game.Manager.AddBuffer<AtlasFactoryDecision>(game.Match);
            game.Manager.AddBuffer<AtlasFactoryOption>(game.Match);
            game.Ai.Update();
            var decision = game.Manager.GetBuffer<AtlasFactoryDecision>(game.Match)[0];
            Assert.That(decision.Task, Is.EqualTo(AtlasFactoryTask.Occupied));
            Assert.That(decision.CurrentOrder, Is.EqualTo(1));
            Assert.That(decision.CandidateCount, Is.Zero);
            Assert.That(game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match).Length, Is.Zero);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheChosenOrderKeepsItsCommandAndEitherItsRejectionOrItsActualDelivery(bool lostBeforeSettlement)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111, 113);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) },
                40, 15, deposits: new[] { new int2(2, 5) });
            world.Place(world.Units[2], 10, 22);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            world.Ai.Update();
            var command = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).AsNativeArray().ToArray().Single();
            if (lostBeforeSettlement) world.Kill(3);
            world.StepFull();
            observer.Observe(world.Manager, world.Match);
            var row = observer.Seats[0];
            Assert.That(row.Decisions, Has.Count.EqualTo(1));
            var first = row.Decisions.Single();
            var decision = first.Decision;
            Assert.That(decision.Choice.Action, Is.EqualTo(AtlasFactoryAction.Produce));
            Assert.That(decision.Choice, Is.EqualTo(first.Candidates.First()));
            Assert.That(decision.Command, Is.EqualTo(command));
            Assert.That(decision.Choice.Product, Is.EqualTo(command.TargetUnitId));
            Assert.That(decision.Choice.Position, Is.EqualTo(command.ExitPosition));
            Assert.That(first.Receipt.Value.Command, Is.EqualTo(command));
            var result = first.Receipt.Value.Rejection == FactoryRetoolRejection.FactoryUnavailable
                ? "结算前工厂被毁，仿真拒绝指令" : "仿真已受理";
            TestContext.WriteLine($"第 {decision.Tick} 刻，席位 {decision.Seat} 的通用母厂（108，实体 {command.FactorySimId}）" +
                $"选择生产{OptionName(decision.Choice)}。订单 {command.NewOrderId} 的指令与选择一致，{result}。");
            if (lostBeforeSettlement)
            {
                Assert.That(first.Receipt.Value.Rejection, Is.EqualTo(FactoryRetoolRejection.FactoryUnavailable));
                Assert.That(observer.RejectedCommands.Single(), Is.EqualTo(first.Receipt.Value));
                Assert.That(first.Outcome, Is.Null);
                Assert.That(row.Orders, Is.Empty);
                return;
            }
            Assert.That(first.Receipt.Value.Rejection, Is.EqualTo(FactoryRetoolRejection.None));
            Assert.That(first.Outcome, Is.SameAs(row.Orders.Single()));
            Assert.That(first.Outcome.Order.Id, Is.EqualTo(command.NewOrderId));
            for (int i = 0; i < 89; i++)
            {
                world.StepAiFull();
                observer.Observe(world.Manager, world.Match);
            }
            Assert.That(first.Outcome.DeliveryTick, Is.EqualTo(90));
            Assert.That(first.Outcome.UnitSimId, Is.Positive);
            Assert.That(first.Outcome.Payments.Sum(p => p.Mass), Is.EqualTo(35).Within(.001));
            TestContext.WriteLine($"原订单 {command.NewOrderId} 在第 {first.Outcome.DeliveryTick} 刻生成实体 {first.Outcome.UnitSimId}，" +
                $"实付 {first.Outcome.Payments.Sum(p => p.Mass):F3} 物质和 {first.Outcome.Payments.Sum(p => p.Energy):F3} 能量。");
            Assert.That(row.Decisions.Count, Is.GreaterThan(1));
            foreach (var record in row.Decisions.Skip(1))
            {
                Assert.That(record.Decision.CurrentOrder, Is.EqualTo(command.NewOrderId));
                Assert.That(record.Decision.Choice.Action, Is.EqualTo(AtlasFactoryAction.Keep));
                Assert.That(record.Receipt.HasValue, Is.False);
            }
        }

        [Test]
        public void EmptyStockPreservesEveryLegalProductionAndUpgradeBeforeChoosingToWait()
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111, 113);
            seat.StartingMass = 0;
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5) });
            world.Place(world.Units[2], 10, 22);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            world.Manager.AddBuffer<AtlasFactoryDecision>(world.Match);
            world.Manager.AddBuffer<AtlasFactoryOption>(world.Match);
            world.Ai.Update();
            var decisions = world.Manager.GetBuffer<AtlasFactoryDecision>(world.Match);
            Assert.That(decisions.Length, Is.EqualTo(1));
            var decision = decisions[0];
            var all = world.Manager.GetBuffer<AtlasFactoryOption>(world.Match).AsNativeArray().ToArray();
            var offered = all.Skip(decision.Start).Take(decision.CandidateCount).ToArray();
            Assert.That(offered.All(x => x.Exclusion == AtlasFactoryExclusion.None), Is.True);
            var products = offered.Where(x => x.Action == AtlasFactoryAction.Produce).ToArray();
            CollectionAssert.AreEquivalent(new ushort[] { 105, 106, 111, 112, 113 }, products.Select(x => x.Product));
            Assert.That(products.All(x => x.Risk.HasFlag(AtlasFactoryRisk.Budget)), Is.True);
            var upgrade = offered.Single(x => x.Action == AtlasFactoryAction.Upgrade);
            Assert.That(upgrade.Tier, Is.EqualTo(TechTier.T2));
            Assert.That(upgrade.Cost, Is.EqualTo(new float2(140, 480)));
            Assert.That(upgrade.Risk.HasFlag(AtlasFactoryRisk.Budget), Is.True);
            var excluded = all.Skip(decision.Start + decision.CandidateCount).Take(decision.ExcludedCount).ToArray();
            Assert.That(excluded.Single(x => x.Product == 114).Exclusion, Is.EqualTo(AtlasFactoryExclusion.Terrain));
            Assert.That(excluded.Single(x => x.Product == 115).Exclusion, Is.EqualTo(AtlasFactoryExclusion.Tier));
            Assert.That(decision.Choice, Is.EqualTo(offered.First()));
            Assert.That(decision.Choice.Action, Is.EqualTo(AtlasFactoryAction.Wait));
            TestContext.WriteLine("物质库存为零时，通用母厂（108）选择主动等待。生产和升阶资金不足，仍保留以下候选，按优先级排列为" +
                string.Join("、", offered.Select(OptionName)) + "。");
            Assert.That(decision.CommandIndex, Is.EqualTo(-1));
            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
        }

        [TestCase(false, false)]
        [TestCase(true, false)]
        [TestCase(false, true)]
        public void OnlyALegalMineCanBeWaitingForFunds(bool occupied, bool cutOff)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 109, 111);
            seat.StartingMass = 34;
            var site = new int2(9, 5);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                terrain: (x, _) => new MapCell(cutOff && x >= 5 && x <= 7 ? ElevationTier.Seabed : ElevationTier.Plains),
                deposits: new[] { site });
            world.Place(world.Units[1], 14, 26);
            world.Place(world.Units[2], 38, 26);
            if (occupied) world.Place(world.Units[3], 38, 22);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            world.StepAiFull();

            var events = world.Events;
            Assert.That(events.Any(e => e.EventKind == AiEventKind.DepositDiscovered && e.TargetCell.Equals(site)), Is.True);
            Assert.That(world.Orders.Length, Is.Zero);
            Assert.That(world.Economy[0].MassStored, Is.EqualTo(34));
            bool legal = !occupied && !cutOff;
            Assert.That(events.Any(e => e.EventKind == AiEventKind.MineAwaitingFunds), Is.EqualTo(legal));
            Assert.That(events.Any(e => e.ActorSimId == 2 && e.EventKind == AiEventKind.ObjectiveAssigned &&
                e.Objective == AiObjectiveKind.Scout), Is.EqualTo(!legal));
        }

        [Test]
        public void ANewlyOccupiedMineReleasesTravelFundsAndTheEngineerReturnsWhenItClears()
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111, 113);
            seat.StartingMass = 35;
            var target = new int2(3, 9);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5), target });
            world.Place(world.Units[1], 14, 26);
            world.Place(world.Units[2], 10, 22);
            world.Place(world.Units[4], 10, 38);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            var row = observer.Seats[0];
            void Run(int ticks)
            {
                for (int i = 0; i < ticks; i++)
                {
                    world.StepAiFull();
                    observer.Observe(world.Manager, world.Match);
                }
            }

            Run(1);
            Assert.That(world.Manager.GetComponentData<LandOrder>(world.Units[1]).HasDestination, Is.True);
            Assert.That(row.Orders, Is.Empty);
            Assert.That(world.Events.Any(e => e.EventKind == AiEventKind.FactoryAwaitingFunds), Is.True);
            world.Place(world.Units[4], 14, 38);
            Run(120);
            var combat = row.CombatDeliveries.Single();
            Assert.That(combat.AcceptedTick, Is.InRange(2u, 31u));
            Assert.That(world.Orders.AsNativeArray().ToArray().Any(o => o.UnitId == 107), Is.False);

            world.Place(world.Units[4], 10, 38);
            Run(600);
            Assert.That(row.SecondIncomeTick, Is.InRange(122u, 721u));
            Assert.That(row.SecondMine.Cell, Is.EqualTo(target));
            Assert.That(row.SecondMine.Mass, Is.Positive);
        }

        [Test]
        public void TheIdleCheckDetectsAFullyFundedLineEvenWhenItEventuallyRestarts()
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5) });
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            using var activity = new AtlasFactoryActivity(world.Manager, world.Match);
            for (int i = 0; i < 450; i++)
            {
                world.StepFull();
                activity.Observe();
            }
            Assert.That(world.Orders.Length, Is.Zero);
            Assert.That(activity.LongestUnexplained(0), Is.EqualTo(450));
            world.StepAiFull();
            activity.Observe();
            Assert.That(activity.Restarts(0), Is.EqualTo(1));
            Assert.That(activity.LongestUnexplained(0), Is.EqualTo(450));
        }

        [Test]
        public void AnEmptyStockDefersALegalProductAndMiningPaysForItWithoutASecondPrompt()
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111, 113);
            seat.StartingMass = 0;
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5) });
            world.Place(world.Units[2], 10, 22);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            var row = observer.Seats[0];
            for (int i = 0; i < 360; i++)
            {
                world.StepAiFull();
                observer.Observe(world.Manager, world.Match);
                if (row.CombatDeliveries.Count != 0) break;
            }
            var wait = world.Events.FirstOrDefault(e => e.EventKind == AiEventKind.FactoryAwaitingFunds);
            Assert.That(wait.Tick, Is.InRange(1u, 15u));
            Assert.That(wait.OrderId, Is.Zero);
            Assert.That(wait.ValidFields.HasFlag(AiEventFields.PrivatePlan), Is.True);
            Assert.That(world.Catalog.TryGetById(wait.UnitId, out var product), Is.True);
            var cost = product.Combat.MassCost;
            Assert.That(cost, Is.GreaterThan(0));
            var funded = row.Ticks.First(t => t.OpeningMass + 3 * row.End.MassGeneration >= cost);
            var delivery = row.CombatDeliveries.Single();
            Assert.That(delivery.AcceptedTick, Is.InRange(funded.Tick, funded.Tick + 30), "重新有能力付款后应恢复生产");
            Assert.That(delivery.Order.ProducerId, Is.EqualTo(wait.ActorSimId));
            Assert.That(delivery.Order.UnitId, Is.EqualTo(wait.UnitId));
            Assert.That(delivery.Payments.Sum(p => p.Mass), Is.EqualTo(cost).Within(.001));
            Assert.That(row.End.TotalMassGenerated, Is.GreaterThanOrEqualTo(cost));
            Assert.That(row.End.TotalMassReclaimed, Is.Zero);
        }

        [Test]
        public void AnExistingScoutLetsTheFactoryReinforceTheFightingForce()
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111, 113);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5) });
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            for (int i = 0; i < 120; i++)
            {
                world.StepAiFull();
                observer.Observe(world.Manager, world.Match);
            }
            var row = observer.Seats[0];
            Assert.That(row.Orders, Is.Not.Empty);
            Assert.That(row.CombatDeliveries, Does.Contain(row.Orders.First()));
        }
    }
}

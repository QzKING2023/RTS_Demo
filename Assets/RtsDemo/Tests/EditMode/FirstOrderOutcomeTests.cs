using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class FirstOrderOutcomeTests
    {
        static AtlasFirstOrders Start(CombatTestWorld world, FirstOrderPolicy policy)
        {
            var run = AtlasFirstOrders.Attach(world.Manager, world.Match, "controlled", policy, 1, 0, 2);
            world.StepAiFull();
            return run;
        }

        static void Continue(CombatTestWorld world, int count)
        {
            var outcomes = world.Manager.World.GetOrCreateSystemManaged<DoctrineOutcomeSystem>();
            for (int i = 0; i < count; i++)
            {
                world.StepFull();
                outcomes.Update();
            }
        }

        static void FollowUp(CombatTestWorld world, ushort product)
        {
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = world.Orders.AsNativeArray().ToArray().Max(o => o.Id) + 1,
                UpgradeBaseTier = product == 0 ? TechTier.T2 : default, TargetUnitId = product,
                ExitPosition = new float2(30, 26)
            });
        }

        static void HoldAtHome(CombatTestWorld world)
        {
            // Seats without a strategic AI automatically advance on the enemy
            // core when idle. Give both armies an explicit local hold goal.
            foreach (var unit in world.Units)
            {
                if (!world.Manager.HasComponent<LandOrder>(unit)) continue;
                var position = world.Manager.GetComponentData<UnitPose>(unit).Position;
                world.Manager.SetComponentData(unit, new LandOrder
                {
                    HasGoal = true, GoalCell = (int2)math.floor(position / world.Map.CellSize)
                });
            }
        }

        [TestCase(FirstOrderPolicy.Produce111, 210, 720, 450, 0)]
        [TestCase(FirstOrderPolicy.UpgradeT2, 210, 720, 360, 0)]
        [TestCase(FirstOrderPolicy.Produce111, 90, 360, 563, 232)]
        [TestCase(FirstOrderPolicy.UpgradeT2, 90, 360, 475, 236)]
        public void UpgradingBeforeTheSameHammerFollowUpSavesOneProductionCycle(
            FirstOrderPolicy policy, int mass, int energy, int delivery, int massStall)
        {
            using var world = AtlasFirstOrderScenario.Create(mass, energy);
            var run = Start(world, policy);
            var report = run.Report;
            if (policy == FirstOrderPolicy.Produce111)
            {
                Continue(world, 89);
                FollowUp(world, 0);
                Continue(world, 180);
            }
            else
            {
                Continue(world, 179);
                Assert.That(world.Economy[0].MassStored, Is.EqualTo(mass - 68).Within(.01));
                Assert.That(world.Economy[0].EnergyStored, Is.EqualTo(energy - 192).Within(.05));
            }
            var upgrade = report.Orders.Single(o => o.Order.Kind == WorkKind.FactoryUpgrade);
            Assert.That(upgrade.UpgradeTick, Is.EqualTo(policy == FirstOrderPolicy.Produce111 ? 270 : 180));
            Assert.That(upgrade.DeliveryTick, Is.Zero);
            Assert.That(report.FirstT2DeliveryTick, Is.Zero);
            FollowUp(world, 115);
            Continue(world, delivery - (int)world.State.Tick);
            var hammer = report.Orders.Single(o => o.Order.UnitId == 115);
            Assert.That(report.FirstT2DeliveryTick, Is.EqualTo(delivery));
            Assert.That(hammer.DeliveryTick, Is.EqualTo(delivery));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(world.Find(hammer.UnitSimId)).UnitId, Is.EqualTo(115));
            Assert.That(report.Latest.MassStallTicks, Is.EqualTo(massStall));
            Assert.That(report.Latest.EnergyStallTicks, Is.Zero);
        }

        [Test]
        public void APausedAndStarvedOrderResumesButDoesNotDeliverThroughABlockedExit()
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = Start(world, FirstOrderPolicy.Produce111);
            var first = run.Report.Orders.Single();
            var orderIndex = world.Orders.AsNativeArray().ToArray().ToList().FindIndex(o => o.Id == first.Order.Id);
            world.Orders.ElementAt(orderIndex).Status = WorkStatus.Paused;
            Continue(world, 1);
            world.Orders.ElementAt(orderIndex).Status = WorkStatus.Active;
            Continue(world, 1);

            var generator = world.Units[4];
            var hp = world.Manager.GetComponentData<Health>(generator);
            world.Manager.RemoveComponent<Health>(generator);
            world.Economy.ElementAt(0).EnergyStored = 0;
            Continue(world, 2);
            Assert.That(first.Payments.Select(p => p.Tick), Is.EqualTo(new uint[] { 1, 3 }));
            Assert.That(run.Report.Latest.EnergyStallTicks, Is.EqualTo(2));
            world.Manager.AddComponentData(generator, hp);
            world.Place(generator, first.Order.Position.x, first.Order.Position.y);
            Continue(world, 88);
            Assert.That(first.PaidTick, Is.EqualTo(93));
            Assert.That(first.DeliveryTick, Is.Zero);
            Assert.That(first.Order.ExitBlocked, Is.True);
            world.Place(generator, 12, 30);
            Continue(world, 1);
            Assert.That(first.DeliveryTick, Is.EqualTo(94));
            Assert.That(first.Payments.Count, Is.EqualTo(90));
            Assert.That(first.Events.Select(e => (e.Tick, e.Kind)), Is.EqualTo(new[]
            {
                (1u, OrderEventKind.Accepted), (2u, OrderEventKind.Paused), (3u, OrderEventKind.Resumed),
                (4u, OrderEventKind.Stalled), (6u, OrderEventKind.Resumed), (93u, OrderEventKind.AwaitingDelivery),
                (94u, OrderEventKind.Delivered)
            }));
        }

        [TestCase(FirstOrderPolicy.UpgradeT2, false, WorkStatus.Canceled, OrderEventKind.Canceled)]
        [TestCase(FirstOrderPolicy.UpgradeT2, true, WorkStatus.Canceled, OrderEventKind.Canceled)]
        [TestCase(FirstOrderPolicy.Produce111, false, WorkStatus.Active, OrderEventKind.Orphaned)]
        [TestCase(FirstOrderPolicy.Produce111, true, WorkStatus.Active, OrderEventKind.Orphaned)]
        public void LosingTheFactoryOrSeatKeepsBothTheFailureAndTheActualWorkBufferState(
            FirstOrderPolicy policy, bool eliminate, WorkStatus expected, OrderEventKind failure)
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = Start(world, policy);
            Continue(world, 8);
            world.Kill(eliminate ? 0 : 1);
            Continue(world, 1);

            var report = JsonUtility.FromJson<FirstOrderReport>(JsonUtility.ToJson(run.Report));
            Assert.That(report.FactoryLostTick, Is.EqualTo(10));
            Assert.That(report.SeatEliminatedTick, Is.EqualTo(eliminate ? 10 : 0));
            var first = report.Orders.Single();
            Assert.That(first.Order.Status, Is.EqualTo(expected));
            Assert.That(first.Order.InvestedMass, Is.Positive);
            Assert.That(first.Events.Last().Kind, Is.EqualTo(failure));
            Assert.That(first.Events.Last().Tick, Is.EqualTo(10));
            Assert.That(first.UnitSimId, Is.Zero);
            Assert.That(report.Issue, Is.EqualTo(FirstOrderIssue.None));
        }

        [TestCase("MissingOrder")]
        [TestCase("MissingFactory")]
        [TestCase("MissingDelivery")]
        [TestCase("MissingTick")]
        [TestCase("MissingLedger")]
        public void LostEvidenceIsDistinguishedFromARealFailure(string problem)
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = Start(world, FirstOrderPolicy.Produce111);
            if (problem == "MissingOrder") world.Orders.Clear();
            if (problem == "MissingFactory") world.Manager.DestroyEntity(world.Units[1]);
            if (problem == "MissingTick") world.StepFull();
            if (problem == "MissingDelivery") Continue(world, 88);
            world.StepFull();
            if (problem == "MissingDelivery") world.Manager.GetBuffer<ProductionDelivery>(world.Match).Clear();
            if (problem == "MissingLedger") world.Manager.GetBuffer<SeatLedger>(world.Match).RemoveAt(1);
            world.Manager.World.GetOrCreateSystemManaged<DoctrineOutcomeSystem>().Update();
            Assert.That(run.Report.Issue.ToString(), Is.EqualTo(problem));
            Assert.That(run.Report.FactoryLostTick, Is.Zero);
            Assert.That(run.Report.Orders.Single().UnitSimId, Is.Zero);
            Assert.That(run.Target.Status, Is.EqualTo(FirstOrderStatus.Accepted));
        }

        [Test]
        public void ASecondLinebackerCanArriveFirstWithoutCountingAnotherFactoryWithTheSameDeliveryTick()
        {
            using var world = AtlasFirstOrderScenario.Create();
            var manager = world.Manager;
            var other = manager.Instantiate(world.Units[1]);
            var state = world.State;
            uint otherId = ++state.NextSimId;
            manager.SetComponentData(world.Match, state);
            manager.SetComponentData(other, new SimId { Value = otherId });
            world.Place(other, 42, 18);
            manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = otherId, NewOrderId = 900, TargetUnitId = 111, ExitPosition = new float2(50, 18)
            });
            var defense = new FirstOrderDefenseArea(new float2(48, 16), new float2(52, 20));
            var run = AtlasFirstOrders.Attach(manager, world.Match, "two producers",
                FirstOrderPolicy.Produce111, 1, 0, 2, defense);
            world.StepAiFull();
            Continue(world, 89);
            var report = run.Report;
            var first = report.Orders.Single();
            Assert.That(world.Orders.AsNativeArray().ToArray().Count(o => o.UnitId == 111 &&
                o.Status == WorkStatus.Complete), Is.EqualTo(2));
            Assert.That(manager.GetComponentData<UnitPose>(world.Find(first.UnitSimId)).Position,
                Is.EqualTo(run.Target.Order.Position));
            Assert.That(report.FirstArrivalTick, Is.Zero);
            FollowUp(world, 111);
            Continue(world, 90);
            var later = report.Orders.Last();
            world.Place(world.Find(later.UnitSimId), 48, 16);
            world.Kill(1);
            Continue(world, 1);
            Assert.That(report.FirstArrivalTick, Is.EqualTo(181));
            Assert.That(report.FirstArrivalOrderId, Is.EqualTo(later.Order.Id));
            Assert.That(report.FirstOrderArrivalTick, Is.Zero);
            world.Place(world.Find(first.UnitSimId), 52, 20);
            Continue(world, 1);
            Assert.That(report.FirstOrderArrivalTick, Is.EqualTo(182));
            Assert.That(first.ArrivalTick, Is.EqualTo(182));
            Assert.That(later.ArrivalTick, Is.EqualTo(181));
            Assert.That(report.FactoryLostTick, Is.EqualTo(181));
        }

        [TestCase(55.99f, false, 91u)]
        [TestCase(50f, false, 0u)]
        [TestCase(56f, true, 0u)]
        public void ArrivalUsesTheFinalPositionOfThisTicksCasualtyOnly(float start, bool cleanup, uint arrival)
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = Start(world, FirstOrderPolicy.Produce111);
            HoldAtHome(world);
            Continue(world, 89);
            var order = run.Report.Orders.Single();
            var unit = world.Find(order.UnitSimId);
            var manager = world.Manager;
            world.Place(unit, start, 18);
            if (cleanup) world.Kill(0);
            else
            {
                manager.SetComponentData(unit, new LandOrder { HasGoal = true, GoalCell = new int2(16, 4) });
                manager.GetBuffer<Projectile>(world.Match).Add(new Projectile
                {
                    ShotId = 1, Team = 1, LaunchTick = 91, Lifetime = 1, Damage = 9999,
                    Origin = manager.GetComponentData<UnitPose>(unit).Center
                });
            }
            Continue(world, 1);
            Assert.That(manager.HasComponent<Wreckage>(unit), Is.True);
            if (arrival != 0) Assert.That(manager.GetComponentData<UnitPose>(unit).Position.x, Is.GreaterThanOrEqualTo(56));
            if (!cleanup && arrival == 0)
            {
                world.Place(unit, 56, 18); // Moving old wreckage cannot create a new arrival.
                Continue(world, 1);
            }
            Assert.That(order.ArrivalTick, Is.EqualTo(arrival));
            Assert.That(run.Report.FirstOrderArrivalTick, Is.EqualTo(arrival));
            Assert.That(run.Report.FirstArrivalTick, Is.EqualTo(arrival));
            Assert.That(run.Report.FirstArrivalOrderId, Is.EqualTo(arrival == 0 ? 0 : order.Order.Id));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheSpawnSideFixesTheArrivalLineAndOnlyRealDeathsInsideTheFrontCount(bool reverse)
        {
            var home = CombatTestWorld.Funded(0, reverse ? 28 : 4, 4, 101, 108, 106, 107, 109, 111, 113);
            var enemy = CombatTestWorld.Funded(4, reverse ? 4 : 28, 4, 101, 102, 111);
            using var world = new CombatTestWorld(new[] { home, enemy }, 32, 10,
                deposits: new[] { new int2(home.Anchor.x, 6) });
            world.EnableAi(42, 0);
            world.Place(world.Units[3], home.Anchor.x * 4 + 2, 26);
            world.Manager.SetComponentData(world.Units[1], new UniversalFactoryState
                { BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land });
            var run = Start(world, FirstOrderPolicy.Produce111);
            Continue(world, 89);
            var first = run.Report.Orders.Single();
            var unit = world.Find(first.UnitSimId);
            world.Place(unit, reverse ? 72.01f : 55.99f, 18);
            Continue(world, 1);
            Assert.That(run.Report.FirstOrderArrivalTick, Is.Zero);
            world.Place(unit, reverse ? 72 : 56, 18);
            Continue(world, 1);
            Assert.That(run.Report.FirstOrderArrivalTick, Is.EqualTo(92));

            // A real casualty at each boundary. One just outside. A live 111
            // inside the band will be removed only by elimination on this tick.
            world.Place(world.Units[5], 56, 10);
            world.Place(world.Units[6], 55.99f, 26);
            world.Place(world.Units[8], 72, 10);
            world.Place(world.Units[9], 64, 26);
            world.Kill(5);
            world.Kill(6);
            world.Kill(8);
            world.Kill(7);
            Continue(world, 1);
            var result = run.Report.Latest;
            Assert.That(result.FriendlyFrontLoss, Is.EqualTo(35));
            Assert.That(result.EnemyFrontLoss, Is.EqualTo(140));
            Assert.That(result.FriendlyLoss, Is.EqualTo(70));
            Assert.That(result.EnemyLoss, Is.GreaterThan(result.EnemyFrontLoss));
            Assert.That(world.State.Finished, Is.True);
        }

        [TestCase(17, true)]
        [TestCase(1800, false)]
        [TestCase(1801, true)]
        [TestCase(3601, false)]
        public void DecisionIsStepOneAndOfficialVictoryFreezesOnlyUnfinishedWindows(int end, bool win)
        {
            using var world = AtlasFirstOrderScenario.Create();
            world.Manager.GetBuffer<SeatLedger>(world.Match).ElementAt(0).MassLost = 420;
            world.Economy.ElementAt(0).EnergyStallTicks = 57;
            world.Kill(5); // the first step adds exactly one Linebacker to the preexisting loss
            var run = Start(world, FirstOrderPolicy.UpgradeT2);
            HoldAtHome(world);
            Continue(world, end - 2);
            if (end <= 1800) Assert.That(run.Report.At60.Result, Is.EqualTo(FirstOrderResult.Unobserved));
            world.Kill(win ? 7 : 0);
            Continue(world, 1);

            var report = run.Report;
            var terminal = win ? FirstOrderResult.Victory : FirstOrderResult.Defeat;
            Assert.That(report.At30.Tick, Is.EqualTo(System.Math.Min(end, 900)));
            Assert.That(report.At60.ElapsedTicks, Is.EqualTo(System.Math.Min(end, 1800)));
            Assert.That(report.At120.Tick, Is.EqualTo(System.Math.Min(end, 3600)));
            Assert.That(report.At30.Result, Is.EqualTo(end <= 900 ? terminal : FirstOrderResult.Fighting));
            Assert.That(report.At60.Result, Is.EqualTo(end <= 1800 ? terminal : FirstOrderResult.Fighting));
            Assert.That(report.At120.Result, Is.EqualTo(end <= 3600 ? terminal : FirstOrderResult.Fighting));
            Assert.That(report.At30.FriendlyLoss, Is.EqualTo(35));
            Assert.That(report.At30.EnergyStallTicks, Is.Zero);
            Assert.That(report.Latest.Tick, Is.EqualTo(end));
            Assert.That(report.Latest.Result, Is.EqualTo(terminal));
            Assert.That(report.End, Is.EqualTo(FirstOrderEnd.Official));
            Assert.That(report.WinningTeam, Is.EqualTo(win ? 0 : 1));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyOfficialVictoryAtOrBeforeTheLimitAssignsAWinner(bool finish)
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = Start(world, FirstOrderPolicy.Produce111);
            HoldAtHome(world);
            Continue(world, 35998);
            Assert.That(run.Report.End, Is.EqualTo(FirstOrderEnd.Running));
            if (finish) world.Kill(7);
            Continue(world, 1);
            Assert.That(run.Report.Latest.Tick, Is.EqualTo(36000));
            Assert.That(run.Report.At60.Result, Is.EqualTo(FirstOrderResult.Fighting));
            Assert.That(run.Report.End, Is.EqualTo(finish ? FirstOrderEnd.Official : FirstOrderEnd.TickLimit));
            Assert.That(run.Report.Latest.Result, Is.EqualTo(finish ? FirstOrderResult.Victory : FirstOrderResult.Unresolved));
            Assert.That(run.Report.WinningTeam, Is.EqualTo(finish ? 0 : -1));
            Assert.That(world.State.Finished, Is.EqualTo(finish));
            if (finish) return;
            Continue(world, 1); // observation limit must not stop the simulation
            Assert.That(world.State.Tick, Is.EqualTo(36001));
            Assert.That(run.Report.Latest.Tick, Is.EqualTo(36000));
        }

        static AtlasFirstOrders Branch(FirstOrderPolicy policy, double lost, double enemyLost, int end = 0)
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = Start(world, policy);
            HoldAtHome(world);
            Continue(world, end == 0 ? 1798 : System.Math.Abs(end) - 2);
            // Fixed boundary ledger values isolate the threshold from balance.
            var ledger = world.Manager.GetBuffer<SeatLedger>(world.Match);
            ledger.ElementAt(0).MassLost = lost;
            ledger.ElementAt(1).MassLost = enemyLost;
            if (end != 0) world.Kill(end > 0 ? 7 : 0);
            Continue(world, 1);
            return run;
        }

        [TestCase(70, 105, 0, 0, FirstOrderPreference.Produce111)]
        [TestCase(35, 70, 35, 105, FirstOrderPreference.UpgradeT2)]
        [TestCase(35, 70, 35, 104.99, FirstOrderPreference.None)]
        [TestCase(100, 65.01, 35, 35, FirstOrderPreference.None)]
        [TestCase(0, 0, 0, 0, FirstOrderPreference.None)]
        public void TwoActiveBranchesRequireAtLeast35MoreNetEnemyMassLost(
            double ownA, double enemyA, double ownB, double enemyB, FirstOrderPreference expected)
        {
            var produce = Branch(FirstOrderPolicy.Produce111, ownA, enemyA);
            var upgrade = Branch(FirstOrderPolicy.UpgradeT2, ownB, enemyB);
            var pair = FirstOrderPair.Compare(produce.Trace, produce.Report, upgrade.Trace, upgrade.Report);
            Assert.That(pair.Preference, Is.EqualTo(expected));
            Assert.That(pair.Issue, Is.EqualTo(FirstOrderPairIssue.None));
        }

        [TestCase(-1, 0)]
        [TestCase(0, -1)]
        [TestCase(double.PositiveInfinity, 0)]
        [TestCase(0, double.PositiveInfinity)]
        [TestCase(double.NaN, 0)]
        [TestCase(0, double.NaN)]
        public void InvalidLossDeltasCannotTurnAnIndifferentPairIntoALabel(double friendly, double enemy)
        {
            var produce = Branch(FirstOrderPolicy.Produce111, 34, 0);
            var upgrade = Branch(FirstOrderPolicy.UpgradeT2, 0, 0);
            upgrade.Report.At60.FriendlyLoss = friendly;
            upgrade.Report.At60.EnemyLoss = enemy;
            var pair = FirstOrderPair.Compare(produce.Trace, produce.Report, upgrade.Trace, upgrade.Report);
            Assert.That(pair.Preference, Is.EqualTo(FirstOrderPreference.Invalid));
            Assert.That(pair.Issue, Is.EqualTo(FirstOrderPairIssue.MissingWindow));
        }

        [TestCase(17, 0, FirstOrderPreference.Produce111)]
        [TestCase(0, 1800, FirstOrderPreference.UpgradeT2)]
        [TestCase(0, -17, FirstOrderPreference.Produce111)]
        [TestCase(-1800, 0, FirstOrderPreference.UpgradeT2)]
        [TestCase(17, -1800, FirstOrderPreference.Produce111)]
        [TestCase(17, 1800, FirstOrderPreference.None)]
        [TestCase(-1800, -17, FirstOrderPreference.None)]
        public void VictoryOutranksFightingWhichOutranksDefeatEvenWithOppositeLosses(
            int endA, int endB, FirstOrderPreference expected)
        {
            var produce = Branch(FirstOrderPolicy.Produce111, 1000, 0, endA);
            var upgrade = Branch(FirstOrderPolicy.UpgradeT2, 0, 1000, endB);
            var pair = FirstOrderPair.Compare(produce.Trace, produce.Report, upgrade.Trace, upgrade.Report);
            Assert.That(pair.Preference, Is.EqualTo(expected));
            if (endA == 17)
            {
                var early = produce.Report.Orders.Single();
                Assert.That(early.Order.Status, Is.EqualTo(WorkStatus.Active));
                Assert.That(early.DeliveryTick, Is.Zero);
                Assert.That(early.Events.Last().Kind, Is.EqualTo(OrderEventKind.Unfinished));
            }
        }

        [TestCase("Source")]
        [TestCase("foreign report", "Source")]
        [TestCase("impossible winner", "MissingWindow")]
        [TestCase("wrong module", "Command")]
        [TestCase("wrong event position", "Command")]
        [TestCase("wrong factory", "MissingOutcome")]
        [TestCase("MissingTarget")]
        [TestCase("Inputs")]
        [TestCase("line", "Inputs")]
        [TestCase("equal authority", "Inputs")]
        [TestCase("recovery", "History")]
        [TestCase("extra intervention", "History")]
        [TestCase("History")]
        [TestCase("RuleFallback")]
        [TestCase("Unaccepted")]
        [TestCase("Command")]
        [TestCase("Order")]
        [TestCase("MissingOutcome")]
        [TestCase("MissingWindow")]
        [TestCase("ObserverError")]
        public void InvalidExportsKeepTheReasonAndReceiveNoPreferenceLabel(string changed, string expected = null)
        {
            var left = Branch(FirstOrderPolicy.Produce111, 0, 0, 17);
            var right = Branch(FirstOrderPolicy.UpgradeT2, 0, 0, -17);
            var trace = JsonUtility.FromJson<FirstOrderTrace>(JsonUtility.ToJson(right.Trace));
            var report = JsonUtility.FromJson<FirstOrderReport>(JsonUtility.ToJson(right.Report));
            var target = trace.Decisions[trace.TargetIndex];
            switch (changed)
            {
                case "Source": trace.Seed++; break;
                case "foreign report":
                    using (var world = AtlasFirstOrderScenario.Create())
                    {
                        var foreign = AtlasFirstOrders.Attach(world.Manager, world.Match, "another opening",
                            FirstOrderPolicy.UpgradeT2, 1, 0, 2);
                        world.StepAiFull();
                        world.Kill(0);
                        Continue(world, 1);
                        report = foreign.Report;
                    }
                    break;
                case "impossible winner": report.WinningTeam = 0; break;
                case "wrong module": target.Command.TargetModule = FactoryModuleKind.Naval; break;
                case "wrong event position":
                    var command = trace.Commands[target.CommandIndex];
                    command.Event.Position.x++;
                    trace.Commands[target.CommandIndex] = command;
                    break;
                case "wrong factory": report.Orders[0].Order.ProducerId++; break;
                case "MissingTarget": trace.TargetIndex = -1; break;
                case "Inputs": target.Input.Committed.x++; break;
                case "line": target.Line.AssignmentId++; break;
                case "equal authority": target.EqualAuthorityChoice = FirstOrderChoice.None; break;
                case "recovery":
                    trace.RecoveryChanges.Add(new FirstOrderRecoveryChange
                        { Tick = 1, Seat = 0, Previous = FirstOrderRecoveryReason.PowerDeficit });
                    break;
                case "extra intervention": trace.Decisions.Add(target); break;
                case "History": target.CommandCountBefore++; break;
                case "RuleFallback": target.Actual = FirstOrderPolicy.C0; break;
                case "Unaccepted": target.Status = FirstOrderStatus.Rejected; break;
                case "Command": target.Command.NewOrderId++; break;
                case "Order": target.Order.ProducerId++; break;
                case "MissingOutcome": report.Orders.Clear(); break;
                case "MissingWindow": report.At60 = default; break;
                case "ObserverError": report.Issue = FirstOrderIssue.MissingTick; break;
            }
            var pair = FirstOrderPair.Compare(left.Trace, left.Report, trace, report);
            Assert.That(pair.Preference, Is.EqualTo(FirstOrderPreference.Invalid));
            Assert.That(pair.Issue.ToString(), Is.EqualTo(expected ?? changed));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AcceptedFailureRemainsScorableUnlessTheEvidenceIsLost(bool destroy)
        {
            var produce = Branch(FirstOrderPolicy.Produce111, 0, 0);
            using var world = AtlasFirstOrderScenario.Create();
            var upgrade = Start(world, FirstOrderPolicy.UpgradeT2);
            HoldAtHome(world);
            if (destroy) world.Kill(1);
            else world.Economy.ElementAt(0).EnergyStored = 0;
            Continue(world, 1799);

            var report = JsonUtility.FromJson<FirstOrderReport>(JsonUtility.ToJson(upgrade.Report));
            var trace = JsonUtility.FromJson<FirstOrderTrace>(JsonUtility.ToJson(upgrade.Trace));
            var failed = report.Orders.Single();
            Assert.That(failed.Events.Last().Kind, Is.EqualTo(destroy ? OrderEventKind.Canceled : OrderEventKind.Stalled));
            FirstOrderPair Evaluate() => FirstOrderPair.Compare(produce.Trace, produce.Report, trace, report);
            var valid = Evaluate();
            Assert.That(valid.Preference, Is.EqualTo(destroy ? FirstOrderPreference.Produce111 : FirstOrderPreference.None));
            failed.Events.RemoveAt(failed.Events.Count - 1);
            Assert.That(Evaluate().Issue, Is.EqualTo(FirstOrderPairIssue.MissingOutcome));
        }

        [TestCase(FirstOrderPolicy.UpgradeT2, -17, OrderEventKind.Canceled)]
        [TestCase(FirstOrderPolicy.Produce111, -17, OrderEventKind.Orphaned)]
        [TestCase(FirstOrderPolicy.Produce111, 17, OrderEventKind.Unfinished)]
        public void TheTerminalEventMustBeRecordedWithinTheObservedMatch(
            FirstOrderPolicy policy, int end, OrderEventKind terminal)
        {
            var produce = Branch(FirstOrderPolicy.Produce111, 0, 0, end);
            var upgrade = Branch(FirstOrderPolicy.UpgradeT2, 0, 0, end);
            var report = policy == FirstOrderPolicy.Produce111 ? produce.Report : upgrade.Report;
            var outcome = report.Orders.Single();
            Assert.That(outcome.LastEvent, Is.EqualTo(terminal));
            FirstOrderPair Evaluate() => FirstOrderPair.Compare(produce.Trace, produce.Report, upgrade.Trace, upgrade.Report);
            Assert.That(Evaluate().Preference, Is.EqualTo(FirstOrderPreference.None));

            outcome.Events[^1] = new OrderEvent { Tick = report.Latest.Tick + 1, Kind = terminal };
            var late = Evaluate();
            outcome.Events.RemoveAt(outcome.Events.Count - 1);
            outcome.LastEvent = outcome.Events.Last().Kind;
            var missing = Evaluate();
            Assert.That(new[] { late.Issue, missing.Issue }, Is.All.EqualTo(FirstOrderPairIssue.MissingOutcome));
        }

        [TestCase("lost payment")]
        [TestCase("reordered payments")]
        [TestCase("missing unit")]
        [TestCase("premature delivery")]
        public void ExportedPaymentsAndDeliveryMustAgreeWithTheActualOrder(string problem)
        {
            var produce = Branch(FirstOrderPolicy.Produce111, 0, 0);
            var upgrade = Branch(FirstOrderPolicy.UpgradeT2, 0, 0);
            var report = JsonUtility.FromJson<FirstOrderReport>(JsonUtility.ToJson(produce.Report));
            var delivered = report.Orders.Single();
            switch (problem)
            {
                case "lost payment": delivered.Payments.RemoveAt(21); break;
                case "reordered payments": delivered.Payments.Reverse(); break;
                case "missing unit": delivered.UnitSimId = 0; break;
                case "premature delivery": delivered.DeliveryTick--; break;
            }
            var pair = FirstOrderPair.Compare(produce.Trace, report, upgrade.Trace, upgrade.Report);
            Assert.That(pair.Issue, Is.EqualTo(FirstOrderPairIssue.MissingOutcome));
        }

        [TestCase(FirstOrderPolicy.C0, FirstOrderStatus.NoCommand, 0)]
        [TestCase(FirstOrderPolicy.EqualAuthority, FirstOrderStatus.Accepted, 1)]
        public void TargetedBaselinesStillReportBattleResultsWithOrWithoutAnOrder(
            FirstOrderPolicy policy, FirstOrderStatus status, int units)
        {
            bool c0 = policy == FirstOrderPolicy.C0;
            using var world = c0 ? AtlasFirstOrderScenario.Create(0, 0) : AtlasFirstOrderScenario.Create(90, 360);
            if (c0) world.Kill(4);
            var run = Start(world, policy);
            HoldAtHome(world);
            Continue(world, 1799);
            var report = run.Report;
            Assert.That(run.Target.Status, Is.EqualTo(status));
            Assert.That(report.At60.Result, Is.EqualTo(FirstOrderResult.Fighting));
            Assert.That(report.At60.Deliveries, Is.EqualTo(units));
            Assert.That(report.Orders.Count, Is.EqualTo(units));
            Assert.That(report.DecisionTick, Is.EqualTo(1));
            Assert.That(report.FirstOrderId, Is.EqualTo(run.Target.Order.Id));
            Assert.That(report.FactoryId, Is.EqualTo(2));
            Assert.That(report.Branch, Is.EqualTo(policy));
            Assert.That(report.Issue, Is.EqualTo(FirstOrderIssue.None));
        }

        [Test]
        public void AnExceptionAfterTheWindowPreservesItsCauseAndPreventsPairing()
        {
            var produce = Branch(FirstOrderPolicy.Produce111, 0, 35);
            var upgrade = Branch(FirstOrderPolicy.UpgradeT2, 0, 0);
            upgrade.Report.MarkException(1801, "observer failed to capture the tick");
            var saved = JsonUtility.FromJson<FirstOrderReport>(JsonUtility.ToJson(upgrade.Report));
            Assert.That(saved.At60.Result, Is.EqualTo(FirstOrderResult.Fighting));
            Assert.That(saved.End, Is.EqualTo(FirstOrderEnd.Exception));
            Assert.That(saved.IssueTick, Is.EqualTo(1801));
            Assert.That(saved.Error, Is.EqualTo("observer failed to capture the tick"));
            var pair = FirstOrderPair.Compare(produce.Trace, produce.Report, upgrade.Trace, saved);
            Assert.That(pair.Preference, Is.EqualTo(FirstOrderPreference.Invalid));
            Assert.That(pair.Issue, Is.EqualTo(FirstOrderPairIssue.ObserverError));
        }

        [Test]
        public void AReplacementKeepsTheCanceledOrderAndSeparatesTransferredInvestmentFromPayments()
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = Start(world, FirstOrderPolicy.Produce111);
            Continue(world, 44);
            FollowUp(world, 112);
            Continue(world, 45);

            var canceled = run.Report.Orders.First();
            var next = run.Report.Orders.Last();
            Assert.That(canceled.LastEvent, Is.EqualTo(OrderEventKind.Canceled));
            Assert.That(canceled.Events.Last().Tick, Is.EqualTo(46));
            Assert.That(canceled.UnitSimId, Is.Zero);
            Assert.That(canceled.Order.InvestedMass, Is.EqualTo(17.5).Within(.01));
            Assert.That(run.Report.FactoryLostTick, Is.Zero);
            Assert.That(next.Order.UnitId, Is.EqualTo(112));
            Assert.That(next.TransferredMass, Is.EqualTo(17.5).Within(.01));
            Assert.That(next.TransferredEnergy, Is.EqualTo(60).Within(.01));
            Assert.That(next.Payments.Sum(p => p.Mass), Is.EqualTo(17.5).Within(.01));
            Assert.That(next.DeliveryTick, Is.EqualTo(90));
        }

        [Test]
        public void ArrivalClaimsMustLinkToTheDeliveredUnitEvenOnADirectFollowUp()
        {
            using var world = AtlasFirstOrderScenario.Create();
            var produce = Start(world, FirstOrderPolicy.Produce111);
            HoldAtHome(world);
            Continue(world, 44);
            FollowUp(world, 112);
            Continue(world, 45);
            var report = produce.Report;
            var next = report.Orders.Last();
            world.Place(world.Find(next.UnitSimId), 56, 18);
            Continue(world, 1710);
            Assert.That((report.FirstArrivalTick, report.FirstArrivalOrderId), Is.EqualTo((91u, next.Order.Id)));
            Assert.That(report.FirstOrderArrivalTick, Is.Zero);

            var upgrade = Branch(FirstOrderPolicy.UpgradeT2, 0, 0);
            FirstOrderPair Evaluate() => FirstOrderPair.Compare(produce.Trace, report, upgrade.Trace, upgrade.Report);
            Assert.That(Evaluate().Issue, Is.EqualTo(FirstOrderPairIssue.None));
            report.FirstArrivalOrderId = report.FirstOrderId;
            var canceled = Evaluate();
            report.FirstArrivalOrderId = next.Order.Id;
            report.FirstOrderArrivalTick = next.ArrivalTick;
            var first = Evaluate();
            report.FirstOrderArrivalTick = 0;
            next.ArrivalTick = 0;
            var missing = Evaluate();
            Assert.That(new[] { canceled.Issue, first.Issue, missing.Issue },
                Is.All.EqualTo(FirstOrderPairIssue.MissingOutcome));
        }

        [Test]
        public void EachPaymentAndTheActualLinebackerAreLinkedToTheAcceptedFirstOrder()
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = Start(world, FirstOrderPolicy.Produce111);
            Continue(world, 89);

            var report = JsonUtility.FromJson<FirstOrderReport>(JsonUtility.ToJson(run.Report));
            var first = report.Orders.Single();
            Assert.That(first.Order.Id, Is.EqualTo(run.Target.Order.Id));
            Assert.That(first.Order.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(first.Payments.Select(p => p.Tick), Is.EqualTo(Enumerable.Range(1, 90)));
            Assert.That(first.Payments.Sum(p => p.Mass), Is.EqualTo(35).Within(.001));
            Assert.That(first.Payments.Sum(p => p.Energy), Is.EqualTo(120).Within(.001));
            Assert.That(first.PaidTick, Is.EqualTo(90));
            Assert.That(first.DeliveryTick, Is.EqualTo(90));
            Assert.That(first.UnitSimId, Is.GreaterThan((uint)world.Units.Length));
            var entity = world.Find(first.UnitSimId);
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(entity).UnitId, Is.EqualTo(111));
        }
    }
}

using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasOpportunityTests
    {
        static AtlasFirstOrders Observe(CombatTestWorld world, FirstOrderPolicy policy = FirstOrderPolicy.EqualAuthority) =>
            AtlasFirstOrders.Attach(world.Manager, world.Match, "controlled", policy, 1, 0, 2);

        [TestCase(true, FirstOrderStatus.Rejected), TestCase(false, FirstOrderStatus.MissingReceipt)]
        public void SubmittedOrdersWithoutAcceptanceKeepTheirDispositionAndNeverRetry(bool lost, FirstOrderStatus status)
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = Observe(world);
            world.Ai.Update();
            Assert.That(run.Target.Status, Is.EqualTo(FirstOrderStatus.Submitted));
            if (lost) world.Kill(1);
            else world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Clear();
            world.StepFull();
            world.Manager.World.GetOrCreateSystemManaged<DoctrineOutcomeSystem>().Update();
            var trace = JsonUtility.FromJson<FirstOrderTrace>(JsonUtility.ToJson(run.Trace));
            var outcome = FirstOrderOpportunities.Summarize(trace).Total.Dispositions.Single();
            Assert.That(outcome.InPairs, Is.EqualTo(1));
            Assert.That(outcome.Status, Is.EqualTo(status));
            Assert.That(outcome.Choice, Is.EqualTo(FirstOrderChoice.UpgradeT2));
            Assert.That(trace.Commands.Count(c => c.Event.ActorSimId == 2), Is.EqualTo(1));
            Assert.That(trace.Decisions.Single().Order.Id, Is.Zero);
        }

        [TestCase(TechTier.T1, FactoryModuleKind.None, FirstOrderExclusion.NoModule)]
        [TestCase(TechTier.T1, FactoryModuleKind.Air, FirstOrderExclusion.OtherModule)]
        [TestCase(TechTier.T1, FactoryModuleKind.Naval, FirstOrderExclusion.OtherModule)]
        [TestCase(TechTier.T2, FactoryModuleKind.Land, FirstOrderExclusion.Tier)]
        public void TheExperimentOnlyRequestsFromAnEquippedLandFactoryAtT1(
            TechTier tier, FactoryModuleKind module, FirstOrderExclusion reason)
        {
            using var world = AtlasFirstOrderScenario.Create();
            world.Manager.SetComponentData(world.Units[1], new UniversalFactoryState
                { BaseTier = tier, ActiveModule = module });
            var run = Observe(world);
            world.StepAiFull();
            var turn = run.Target;
            Assert.That(turn.Input.Excluded.Select(o => o.Exclusion), Is.EqualTo(new[] { reason, reason }));
            Assert.That(turn.Input.Candidates, Is.Empty);
            Assert.That(turn.EqualAuthorityChoice, Is.EqualTo(FirstOrderChoice.None));
            Assert.That(turn.Status, Is.EqualTo(FirstOrderStatus.NoCommand));
            Assert.That(turn.NoCommandReason, Is.EqualTo(FirstOrderNoCommand.CandidateUnavailable));
            var report = FirstOrderOpportunities.Summarize(run.Trace);
            Assert.That(report.FirstPairIndex, Is.EqualTo(-1));
            Assert.That(report.Total.Zero, Is.EqualTo(1));
            Assert.That(report.Total.NoModule + report.Total.OtherModule + report.Total.OtherTier, Is.EqualTo(1));
            Assert.That(report.Total.Dispositions.Single().Status, Is.EqualTo(FirstOrderStatus.NoCommand));
        }

        [Test]
        public void RestoringPowerRecordsTheLoadBeforeSheddingAndReleasesTheWholeSeat()
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 101, 108, 109, 110, 110);
            seat.StartingEnergy = 0;
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10);
            world.EnableAi(42, 0);
            world.Manager.SetComponentData(world.Units[1], new UniversalFactoryState
                { BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land });
            var run = AtlasFirstOrders.Attach(world.Manager, world.Match, "power", FirstOrderPolicy.UpgradeT2, 2, 0, 2);
            world.StepFull();
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            world.StepAiFull(); // first stall interrupts the normal fifteen-tick cadence
            var recovery = run.Target.Input.Recovery;
            Assert.That(run.Target.Input.Excluded.Select(o => o.Exclusion), Is.All.EqualTo(FirstOrderExclusion.Recovery));
            Assert.That(run.Target.Status, Is.EqualTo(FirstOrderStatus.NoCommand));
            Assert.That(recovery.EnergyStalled, Is.True);
            Assert.That((recovery.ActiveDemand, recovery.Generation.y), Is.EqualTo((20f, 12f)));
            Assert.That(recovery.Reasons, Is.EqualTo(FirstOrderRecoveryReason.PowerDeficit));
            for (int i = 0; i < 900 && run.Trace.RecoveryChanges.Last().Current.Reasons != 0; i++)
                world.StepAiFull();
            var transitions = run.Trace.RecoveryChanges;
            Assert.That(transitions.All(t => t.Seat == 0), Is.True);
            Assert.That(transitions.Any(t => (t.Current.Reasons &
                FirstOrderRecoveryReason.GeneratorWithPausedConsumer) != 0), Is.True);
            Assert.That(transitions.Last().Current.Reasons, Is.EqualTo(FirstOrderRecoveryReason.None));
            Assert.That(transitions.Last().Current.Generation.y, Is.GreaterThan(12));
        }

        [TestCase(false), TestCase(true)]
        public void RebuildingLostIncomeIsReservedForRulesButStartupIsNot(bool lostIncome)
        {
            using var world = AtlasFirstOrderScenario.Create();
            uint tick = lostIncome ? 16u : 1u;
            var run = AtlasFirstOrders.Attach(world.Manager, world.Match, "income", FirstOrderPolicy.Produce111,
                tick, 0, 2);
            if (lostIncome) world.StepFull(15);
            world.Kill(3);
            world.StepAiFull();
            var turn = run.Target;
            Assert.That(turn.Input.Generation.x, Is.Zero);
            Assert.That(turn.Input.Recovery.HadIncome, Is.EqualTo(lostIncome));
            Assert.That(turn.Input.Recovery.IncomePending, Is.True);
            Assert.That(world.Orders.AsNativeArray().ToArray().Any(o => o.UnitId == 107), Is.True);
            if (!lostIncome)
            {
                Assert.That(run.Trace.RecoveryChanges, Is.Empty);
                Assert.That(turn.Input.Candidates, Has.Count.EqualTo(2));
                Assert.That(turn.Status, Is.EqualTo(FirstOrderStatus.Accepted));
                return;
            }
            Assert.That(turn.Input.Candidates, Is.Empty);
            Assert.That(turn.Input.Excluded.Select(o => o.Exclusion), Is.All.EqualTo(FirstOrderExclusion.Recovery));
            Assert.That(turn.Status, Is.EqualTo(FirstOrderStatus.NoCommand));
            var started = run.Trace.RecoveryChanges.Single();
            Assert.That((started.Seat, started.Tick), Is.EqualTo(((byte)0, tick)));
            Assert.That(started.Current.Reasons, Is.EqualTo(FirstOrderRecoveryReason.RebuildingIncome));
            Assert.That(started.CommandCountBefore, Is.EqualTo(turn.CommandCountBefore));
            for (int i = 0; i < 180 && run.Trace.RecoveryChanges.Count == 1; i++) world.StepAiFull();
            var released = run.Trace.RecoveryChanges.Last();
            Assert.That(released.Tick, Is.GreaterThan(tick));
            Assert.That(released.Previous, Is.EqualTo(FirstOrderRecoveryReason.RebuildingIncome));
            Assert.That(released.Current.Reasons, Is.EqualTo(FirstOrderRecoveryReason.None));
            Assert.That(released.Current.Generation.x, Is.Positive);
        }

        static CombatTestWorld Offshore(bool landExit, bool twoFactories = false)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, twoFactories
                ? new ushort[] { 101, 108, 108, 106, 109 } : new ushort[] { 101, 108, 106, 109 });
            seat.StartingMass = 90;
            var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4, 101, 109) },
                32, 10, terrain: (x, y) => new MapCell(x >= 10 && x <= 21 && !(landExit && x == 16 && y == 4)
                    ? ElevationTier.Seabed : ElevationTier.Plains));
            world.Place(world.Units[1], 62, 18);
            world.Manager.SetComponentData(world.Units[1], new UniversalFactoryState
                { BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land });
            if (twoFactories)
            {
                world.Place(world.Units[2], 70, 18);
                world.Manager.SetComponentData(world.Units[2], new UniversalFactoryState
                    { BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land });
            }
            world.EnableAi(42, 0);
            return world;
        }

        [TestCase(false), TestCase(true)]
        public void TheSecondFactorySeesTheFirstRequestAndItsOnlyExitReservation(bool alreadyQueued)
        {
            using var world = Offshore(true, twoFactories: true);
            if (alreadyQueued)
                world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = 2, NewOrderId = 70, TargetModule = FactoryModuleKind.Land, TargetUnitId = 111,
                    ExitPosition = new float2(66, 18)
                });
            var run = Observe(world, FirstOrderPolicy.Produce111);
            world.StepAiFull();
            var turns = run.Trace.Decisions;
            Assert.That(turns.Select(t => t.FactoryId), Is.EqualTo(new uint[] { 2, 3 }));
            var first = turns[0];
            var second = turns[1];
            Assert.That(first.Line.Queued, Is.EqualTo(alreadyQueued));
            if (alreadyQueued)
            {
                Assert.That(first.Line.QueuedOrderId, Is.EqualTo(70));
                Assert.That(first.Input.Excluded.Select(o => o.Exclusion), Is.All.EqualTo(FirstOrderExclusion.Queued));
                Assert.That(first.Status, Is.EqualTo(FirstOrderStatus.NoCommand));
                Assert.That(first.Input.Committed.x, Is.GreaterThanOrEqualTo(35));
                Assert.That(second.Input.Committed, Is.EqualTo(first.Input.Committed));
            }
            else
            {
                Assert.That(first.Status, Is.EqualTo(FirstOrderStatus.Accepted));
                Assert.That(first.Command.ExitPosition, Is.EqualTo(new float2(66, 18)));
                Assert.That(second.Input.Committed, Is.EqualTo(first.Input.Committed + new float2(35, 120)));
                Assert.That(second.CommandCountBefore, Is.GreaterThan(first.CommandIndex));
            }
            Assert.That(second.Input.Candidates.Single().Choice, Is.EqualTo(FirstOrderChoice.UpgradeT2));
            Assert.That(second.Input.Excluded.Single().Exclusion, Is.EqualTo(FirstOrderExclusion.TemporarilyBlocked));
            Assert.That(world.Orders.AsNativeArray().ToArray().Count(o => o.ProducerId == 2), Is.EqualTo(1));
        }

        [Test]
        public void AnUnseenObstacleCanStopDeliveryButCannotRemoveTheExitBeforeChoosing()
        {
            using var open = Offshore(true);
            using var blocked = Offshore(true);
            blocked.Place(blocked.Units.Last(), 66, 18);
            var a = Observe(open);
            var b = Observe(blocked);
            open.StepAiFull();
            blocked.StepAiFull();
            Assert.That(JsonUtility.ToJson(a.Target.Input), Is.EqualTo(JsonUtility.ToJson(b.Target.Input)));
            Assert.That(b.Target.Input.Contacts, Is.Empty);
            Assert.That(b.Target.Choice, Is.EqualTo(FirstOrderChoice.Produce111));
            Assert.That(b.Target.Status, Is.EqualTo(FirstOrderStatus.Accepted));
            Assert.That(b.Target.Command.ExitPosition, Is.EqualTo(new float2(66, 18)));
            open.StepFull(89);
            blocked.StepFull(89);
            Assert.That(open.Orders.AsNativeArray().ToArray().Single(o => o.Id == a.Target.Order.Id).Status,
                Is.EqualTo(WorkStatus.Complete));
            var waiting = blocked.Orders.AsNativeArray().ToArray().Single(o => o.Id == b.Target.Order.Id);
            Assert.That(waiting.ExitBlocked, Is.True);
            Assert.That(waiting.Progress, Is.EqualTo(1));
            blocked.Manager.SetComponentData(blocked.Units.Last(), new TeamIntel());
            blocked.StepAiFull();
            var next = b.Trace.Decisions.Last();
            Assert.That(next.Line.AwaitingDelivery && next.Line.ExitBlocked, Is.True);
            Assert.That(next.Input.Contacts, Is.Empty);
            Assert.That(next.Input.Candidates, Is.Empty);
            Assert.That(FirstOrderOpportunities.Summarize(b.Trace).Total.FailedSpawns, Is.EqualTo(1));
        }

        [TestCase(false, FirstOrderPolicy.EqualAuthority, FirstOrderExclusion.Terrain)]
        [TestCase(true, FirstOrderPolicy.EqualAuthority, FirstOrderExclusion.TemporarilyBlocked)]
        [TestCase(false, FirstOrderPolicy.Produce111, FirstOrderExclusion.Terrain)]
        public void AnUnavailableExitLeavesOnlyTheUpgradeWithoutSubstitutingAnExplicitRequest(
            bool blocked, FirstOrderPolicy policy, FirstOrderExclusion exclusion)
        {
            using var world = Offshore(blocked);
            if (blocked) world.Place(world.Units[3], 66, 18);
            var run = Observe(world, policy);
            world.StepAiFull();
            var turn = run.Target;
            Assert.That(turn.Input.Excluded.Single().Exclusion, Is.EqualTo(exclusion));
            Assert.That(turn.Input.Candidates.Single().Choice, Is.EqualTo(FirstOrderChoice.UpgradeT2));
            Assert.That(turn.Input.Candidates.Single().Funded, Is.False);
            if (policy == FirstOrderPolicy.Produce111)
            {
                Assert.That(turn.Status, Is.EqualTo(FirstOrderStatus.NoCommand));
                Assert.That(turn.NoCommandReason, Is.EqualTo(FirstOrderNoCommand.CandidateUnavailable));
                Assert.That(world.Orders.AsNativeArray().ToArray().Any(o => o.ProducerId == 2), Is.False);
                return;
            }
            Assert.That(turn.Status, Is.EqualTo(FirstOrderStatus.Accepted));
            Assert.That(turn.Order.Kind, Is.EqualTo(WorkKind.FactoryUpgrade));
            world.StepFull(14);
            world.StepAiFull();
            var next = run.Trace.Decisions.Last();
            Assert.That(next.Line.OccupyingOrderId, Is.EqualTo(turn.Order.Id));
            Assert.That(next.Input.Candidates, Is.Empty);
        }

        [TestCase(WorkStatus.Active, false, .25f)]
        [TestCase(WorkStatus.Paused, false, .25f)]
        [TestCase(WorkStatus.Active, true, 1f)]
        [TestCase(WorkStatus.Complete, true, 1f)]
        public void FactoryAndAssignmentReferencesOccupyTheLineOnlyForUnfinishedOrders(
            WorkStatus status, bool assigned, float progress)
        {
            using var world = AtlasFirstOrderScenario.Create();
            world.Orders.Add(new WorkOrder
            {
                Id = 70, ProducerId = 2, SeatIndex = 0, UnitId = 111, Kind = WorkKind.Production,
                Position = new float2(26, 18), Status = status, Progress = progress, ExitBlocked = progress == 1 &&
                    status == WorkStatus.Active
            });
            if (assigned)
                world.Manager.SetComponentData(world.Units[1], new WorkAssignment { OrderId = 70 });
            else
                world.Manager.SetComponentData(world.Units[1], new UniversalFactoryState
                    { BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land, ActiveOrderId = 70 });
            var run = Observe(world);
            world.StepAiFull();
            var turn = run.Target;
            Assert.That(turn.Line.FactoryOrderId, Is.EqualTo(assigned ? 0 : 70));
            Assert.That(turn.Line.AssignmentId, Is.EqualTo(assigned ? 70 : 0));
            if (status == WorkStatus.Complete)
            {
                Assert.That(turn.Line.CompletedAssignment, Is.True);
                Assert.That(turn.Line.Occupied, Is.False);
                Assert.That(turn.Input.Candidates.Count, Is.EqualTo(2));
                Assert.That(turn.Status, Is.EqualTo(FirstOrderStatus.Accepted));
                return;
            }
            Assert.That(turn.Input.Candidates, Is.Empty);
            Assert.That(turn.Line.OccupyingOrderId, Is.EqualTo(70));
            Assert.That(turn.Line.Status, Is.EqualTo(status));
            Assert.That(turn.Line.AwaitingDelivery, Is.EqualTo(progress == 1));
            Assert.That(turn.Line.ExitBlocked, Is.EqualTo(progress == 1));
            Assert.That(turn.Input.Excluded.Select(o => o.Exclusion), Is.All.EqualTo(FirstOrderExclusion.Busy));
            Assert.That(turn.Status, Is.EqualTo(FirstOrderStatus.NoCommand));
            Assert.That(turn.Actual, Is.EqualTo(FirstOrderPolicy.None));
            Assert.That(turn.Choice, Is.EqualTo(FirstOrderChoice.None));
        }

        [TestCase(IntelMask.Radar), TestCase(IntelMask.None)]
        public void LosingOpticalContactStopsThePreviousThreatFromVetoingAnUpgrade(IntelMask now)
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = AtlasFirstOrders.Attach(world.Manager, world.Match, "lost optical",
                FirstOrderPolicy.EqualAuthority, 16, 0, 2);
            // Finish an earlier delivery before asking for the next first order.
            world.Orders.Add(new WorkOrder
            {
                Id = 70, ProducerId = 2, SeatIndex = 0, UnitId = 111, Kind = WorkKind.Production,
                Position = new float2(26, 18), Status = WorkStatus.Active, Progress = 1
            });
            world.Manager.SetComponentData(world.Units[1], new WorkAssignment { OrderId = 70 });
            var echo = new IntelEcho { Mask = IntelMask.Optical, Position = world.Pose(0).Position + new float2(8, 0) };
            world.Manager.SetComponentData(world.Units.Last(), new TeamIntel { Team0 = echo });
            world.StepAiFull();
            Assert.That(run.Trace.Decisions.Single().Input.Contacts.Single().Combat, Is.True);
            world.StepFull(14);
            echo.Mask = now;
            world.Manager.SetComponentData(world.Units.Last(), new TeamIntel { Team0 = echo });
            world.StepAiFull();
            Assert.That(run.Target.Input.Contacts.Any(c => c.Identified), Is.False);
            Assert.That(run.Target.Choice, Is.EqualTo(FirstOrderChoice.UpgradeT2));
            Assert.That(run.Target.Status, Is.EqualTo(FirstOrderStatus.Accepted));
        }

        [TestCase(15.5f, IntelMask.Optical, FirstOrderChoice.Produce111)]
        [TestCase(16, IntelMask.Optical, FirstOrderChoice.Produce111)]
        [TestCase(16.5f, IntelMask.Optical, FirstOrderChoice.UpgradeT2)]
        [TestCase(15.5f, IntelMask.Radar, FirstOrderChoice.UpgradeT2)]
        [TestCase(15.5f, IntelMask.None, FirstOrderChoice.UpgradeT2)]
        public void OnlyCurrentOpticalCombatWithinFourCellsOfTheCoreChangesTheChoice(
            float distance, IntelMask mask, FirstOrderChoice expected)
        {
            FirstOrderDecision Decide(bool hiddenWork)
            {
                using var world = AtlasFirstOrderScenario.Create();
                world.Place(world.Units[0], 17, 18); // off the cell centre
                world.Manager.SetComponentData(world.Units.Last(), new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = mask, Position = new float2(17 + distance, 18) }
                });
                if (hiddenWork)
                {
                    var accounts = world.Economy;
                    accounts.ElementAt(1).MassStored = 0;
                    accounts.ElementAt(1).EnergyStored = 0;
                    world.Orders.Add(new WorkOrder
                    {
                        Id = 70, ProducerId = 8, SeatIndex = 4, UnitId = 108,
                        Kind = WorkKind.Construction, Position = new float2(110, 18)
                    });
                    world.Manager.SetComponentData(world.Units[7], new WorkAssignment { OrderId = 70 });
                }
                var run = Observe(world);
                world.StepAiFull();
                return run.Target;
            }

            var a = Decide(false);
            var b = Decide(true);
            Assert.That(JsonUtility.ToJson(b.Input), Is.EqualTo(JsonUtility.ToJson(a.Input)));
            Assert.That(a.Input.CorePositions.Single(), Is.EqualTo(new float2(17, 18)));
            Assert.That(a.Choice, Is.EqualTo(expected));
            Assert.That(b.Choice, Is.EqualTo(expected));
            Assert.That(a.EqualAuthorityChoice, Is.EqualTo(expected));
            Assert.That(b.Status, Is.EqualTo(FirstOrderStatus.Accepted));
            if (mask == IntelMask.None) Assert.That(a.Input.Contacts, Is.Empty);
            if (mask == IntelMask.Radar)
            {
                var echo = a.Input.Contacts.Single();
                Assert.That(echo.Identified, Is.False);
                Assert.That(echo.Mask, Is.EqualTo(IntelMask.Radar));
                Assert.That(echo.Combat, Is.False);
                Assert.That(echo.Health, Is.Zero);
            }
        }

        [TestCase(104, 336, FirstOrderChoice.UpgradeT2)]
        [TestCase(103, 336, FirstOrderChoice.Produce111)]
        [TestCase(104, 335, FirstOrderChoice.Produce111)]
        [TestCase(103.999985f, 336, FirstOrderChoice.UpgradeT2)]
        [TestCase(103.99995f, 336, FirstOrderChoice.Produce111)]
        [TestCase(104, 335.99997f, FirstOrderChoice.UpgradeT2)]
        [TestCase(104, 335.99994f, FirstOrderChoice.Produce111)]
        public void EqualAuthorityUsesBothResourcesAtThreeSeconds(float mass, float energy, FirstOrderChoice expected)
        {
            using var world = AtlasFirstOrderScenario.Create(mass, energy);
            var run = Observe(world);
            world.StepAiFull();
            var turn = run.Target;
            Assert.That(turn.Input.Candidates.Select(o => o.Choice),
                Is.EqualTo(new[] { FirstOrderChoice.Produce111, FirstOrderChoice.UpgradeT2 }));
            Assert.That(turn.Input.Available, Is.EqualTo(new float2(mass + 36, energy + 144)));
            Assert.That(turn.Input.Candidates[1].Funded, Is.EqualTo(expected == FirstOrderChoice.UpgradeT2));
            Assert.That(turn.Actual, Is.EqualTo(FirstOrderPolicy.EqualAuthority));
            Assert.That(turn.Choice, Is.EqualTo(expected));
            Assert.That(turn.Status, Is.EqualTo(FirstOrderStatus.Accepted));
            Assert.That(turn.Order.Kind, Is.EqualTo(expected == FirstOrderChoice.UpgradeT2
                ? WorkKind.FactoryUpgrade : WorkKind.Production));
        }
    }
}

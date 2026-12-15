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
    // AI-02·1 controlled opening. Keep the generated roster and ordinary AI turn
    // so the same fixture can continue with either C0 or a fixed follow-up order.
    internal static class AtlasFirstOrderScenario
    {
        internal static CombatTestWorld Create(float mass = 210, float energy = 720)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 101, 108, 106, 107, 109, 111, 113);
            seat.StartingMass = mass;
            seat.StartingEnergy = energy;
            var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4, 101, 102) },
                32, 10, deposits: new[] { new int2(4, 6) }, configure: unit =>
                {
                    if (unit.UnitId == 107) unit.Economy.ExtractionRate = 12;
                    if (unit.UnitId == 109) unit.Economy.EnergyGeneration = 48;
                });
            world.Place(world.Units[1], 22, 18);
            world.Place(world.Units[3], 18, 26);
            world.Manager.SetComponentData(world.Units[1], new UniversalFactoryState
                { BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land });
            world.Manager.SetComponentData(world.Units.Last(), new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = world.Pose(world.Units.Length - 1).Position }
            });
            world.EnableAi(42, 0);
            return world;
        }
    }

    public class AtlasFirstOrderTests
    {
        // Exercise the original submission boundary independently of C0 ranking.
        sealed class UpgradeRequest : IFactionDoctrine
        {
            public Faction Faction => Faction.Atlas;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                var engineer = context.Allies.Single(u => u.Definition.Identity.UnitId == 106);
                context.Commands.Move(engineer, new int2(5, 5), AiObjectiveKind.Contest, new float2(22.5f, 21));
                var factory = context.Allies.Single(u => u.Definition.Identity.IsUniversalFactory);
                context.Commands.Retool(factory, default, factory.Pose.Position, TechTier.T2);
            }
        }

        [TestCase(90, 360, false), TestCase(210, 720, true)]
        public void ObservedC0CommandsPreserveExactDestinationsAndTheOriginalFundingCheck(int mass, int energy, bool issued)
        {
            using var world = AtlasFirstOrderScenario.Create(mass, energy);
            world.Ai.Registry.Register(new UpgradeRequest());
            var run = AtlasFirstOrders.Attach(world.Manager, world.Match, "direct");
            world.Ai.Update();
            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.EqualTo(issued ? 1 : 0));
            Assert.That(world.Events.Any(e => e.EventKind == AiEventKind.TierRequested), Is.EqualTo(issued));
            var trace = JsonUtility.FromJson<FirstOrderTrace>(JsonUtility.ToJson(run.Trace));
            Assert.That(trace.Commands.Select(c => c.Event), Is.EqualTo(world.Events));
            var movement = world.Manager.GetComponentData<LandOrder>(world.Units[2]);
            Assert.That(trace.Commands[0].HasDestination, Is.True);
            Assert.That(trace.Commands[0].Destination, Is.EqualTo(movement.Destination));
            world.StepFull();
            Assert.That(world.Orders.Length, Is.EqualTo(issued ? 1 : 0));
        }

        [TestCase(1u, 0u), TestCase(0u, 2u)]
        public void AnIncompleteTargetCannotSilentlyBecomeUntargetedObservation(uint tick, uint factory)
        {
            using var world = AtlasFirstOrderScenario.Create();
            Assert.Throws<System.ArgumentException>(() => AtlasFirstOrders.Attach(
                world.Manager, world.Match, "partial", FirstOrderPolicy.C0, tick, 0, factory));
            var observation = AtlasFirstOrders.Attach(world.Manager, world.Match, "untargeted");
            world.StepAiFull();
            Assert.That(observation.Trace.Decisions, Is.Not.Empty);
            Assert.That(observation.Target, Is.Null);
        }

        [TestCase(1, 0, 2, true), TestCase(2, 0, 2, false)]
        [TestCase(1, 4, 2, false), TestCase(1, 0, 3, false)]
        public void OnlyOneMatchingTurnMayReplaceC0(int tick, int seat, int factory, bool matched)
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = AtlasFirstOrders.Attach(world.Manager, world.Match, "controlled", FirstOrderPolicy.Produce111,
                (uint)tick, (byte)seat, (uint)factory);
            world.StepAiFull();
            world.StepFull(14);
            world.StepAiFull();
            var trace = JsonUtility.FromJson<FirstOrderTrace>(JsonUtility.ToJson(run.Trace));
            Assert.That(trace.TargetIndex, Is.EqualTo(matched ? 0 : -1));
            Assert.That(run.Target != null, Is.EqualTo(matched));
            Assert.That(trace.Decisions.Select(d => d.Tick), Is.EqualTo(new uint[] { 1, 16 }));
            var first = trace.Decisions[0];
            Assert.That(first.Actual, Is.EqualTo(matched ? FirstOrderPolicy.Produce111 : FirstOrderPolicy.C0));
            Assert.That(first.Order.Kind, Is.EqualTo(matched ? WorkKind.Production : WorkKind.FactoryUpgrade));
            var next = trace.Decisions[1];
            Assert.That(next.Intended, Is.EqualTo(FirstOrderPolicy.C0));
            Assert.That(next.Actual, Is.EqualTo(FirstOrderPolicy.C0));
            Assert.That(next.Input.Candidates, Is.Empty);
            Assert.That(next.Input.Excluded.Count, Is.EqualTo(2));
            Assert.That(next.Status, Is.EqualTo(FirstOrderStatus.NoCommand));
            Assert.That(world.Orders.AsNativeArray().ToArray().Count(o => o.ProducerId == 2), Is.EqualTo(1));
        }

        [Test]
        public void ObservingAnUnfundedTurnPreservesC0AndRecordsNoCommand()
        {
            using var baseline = AtlasFirstOrderScenario.Create(0, 0);
            using var observed = AtlasFirstOrderScenario.Create(0, 0);
            baseline.Kill(4);
            observed.Kill(4);
            var run = AtlasFirstOrders.Attach(observed.Manager, observed.Match, "empty");
            for (int tick = 0; tick <= 16; tick++)
            {
                Assert.That(TickDigest.FirstDifference(new[] { TickDigest.Capture(baseline.Manager, baseline.Match) },
                    new[] { TickDigest.Capture(observed.Manager, observed.Match) }), Is.Null);
                if (tick == 16) break;
                baseline.StepAiFull();
                observed.StepAiFull();
            }
            var first = run.Trace.Decisions.First();
            Assert.That(first.Tick, Is.EqualTo(1));
            Assert.That(first.Input.Candidates, Has.Count.EqualTo(2));
            Assert.That(first.Input.Candidates.All(option => !option.Funded), Is.True);
            Assert.That(first.Actual, Is.EqualTo(FirstOrderPolicy.C0));
            Assert.That(first.Status, Is.EqualTo(FirstOrderStatus.NoCommand));
            Assert.That(first.Choice, Is.EqualTo(FirstOrderChoice.None));
            Assert.That(first.CommandIndex, Is.EqualTo(-1));
            Assert.That(first.Order.Id, Is.Zero);
            Assert.That(first.NoCommandReason, Is.EqualTo(FirstOrderNoCommand.C0DidNotIssue));
            Assert.That(observed.Events.Any(e => e.ActorSimId == 2 && e.OrderId != 0), Is.False);
        }

        [TestCase(true, FactoryRetoolRejection.FactoryUnavailable)]
        [TestCase(false, FactoryRetoolRejection.DuplicateOrder)]
        public void RejectionKeepsTheRequestWithoutTryingAnotherCandidate(bool lost, FactoryRetoolRejection reason)
        {
            using var world = AtlasFirstOrderScenario.Create(90, 360);
            var run = AtlasFirstOrders.Attach(world.Manager, world.Match, "lean", FirstOrderPolicy.UpgradeT2, 1, 0, 2);
            world.Ai.Update();
            var request = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).AsNativeArray().ToArray().Single();
            Assert.That(run.Target.Status, Is.EqualTo(FirstOrderStatus.Submitted));
            Assert.That(run.Target.Command, Is.EqualTo(request));
            if (lost) world.Kill(1);
            else
            {
                // A matching row that predates settlement must not count as a new acceptance.
                world.Orders.Add(new WorkOrder
                {
                    Id = request.NewOrderId, SeatIndex = 0, ProducerId = 2, UnitId = 108,
                    Kind = WorkKind.FactoryUpgrade, UpgradeTier = TechTier.T2, Status = WorkStatus.Canceled
                });
            }
            world.StepFull();
            world.Manager.World.GetOrCreateSystemManaged<DoctrineOutcomeSystem>().Update();
            Assert.That(world.Orders.Length, Is.EqualTo(lost ? 0 : 1));
            Assert.That(run.Target.Status, Is.EqualTo(FirstOrderStatus.Rejected));
            Assert.That(run.Target.Rejection, Is.EqualTo(reason));
            Assert.That(run.Target.Order.Id, Is.Zero);
            Assert.That(run.Target.Choice, Is.EqualTo(FirstOrderChoice.UpgradeT2));
            Assert.That(world.Events.Count(e => e.ActorSimId == 2 && e.OrderId != 0), Is.EqualTo(1));
        }

        [TestCase(FirstOrderPolicy.C0, FirstOrderChoice.UpgradeT2)]
        [TestCase(FirstOrderPolicy.Produce111, FirstOrderChoice.Produce111)]
        [TestCase(FirstOrderPolicy.UpgradeT2, FirstOrderChoice.UpgradeT2)]
        public void FirstOrderTraceLinksAnOrderedCommandToTheNewOrder(FirstOrderPolicy policy, FirstOrderChoice choice)
        {
            using var world = AtlasFirstOrderScenario.Create();
            var run = AtlasFirstOrders.Attach(world.Manager, world.Match, "controlled", policy, 1, 0, 2);
            world.StepAiFull();
            var trace = JsonUtility.FromJson<FirstOrderTrace>(JsonUtility.ToJson(run.Trace));
            var decision = trace.Decisions.Single();
            var order = world.Orders.AsNativeArray().ToArray().Single(o => o.ProducerId == 2);
            Assert.That(decision.Choice, Is.EqualTo(choice));
            Assert.That(decision.Status, Is.EqualTo(FirstOrderStatus.Accepted));
            Assert.That(decision.Command.FactorySimId, Is.EqualTo(2));
            Assert.That(decision.Command.NewOrderId, Is.EqualTo(order.Id));
            Assert.That(decision.Command.TargetUnitId, Is.EqualTo(choice == FirstOrderChoice.Produce111 ? 111 : 0));
            Assert.That(decision.Command.UpgradeBaseTier, Is.EqualTo(order.UpgradeTier));
            Assert.That(decision.Command.ExitPosition, Is.EqualTo(order.Position));
            Assert.That(decision.CommandCountBefore, Is.EqualTo(decision.CommandIndex));
            Assert.That(trace.Commands.Select(c => c.Event), Is.EqualTo(world.Events));
            Assert.That(trace.Commands[decision.CommandIndex].Event.OrderId, Is.EqualTo(order.Id));
            Assert.That(decision.Order.Id, Is.EqualTo(order.Id));
            Assert.That(decision.Order.SeatIndex, Is.EqualTo(0));
            Assert.That(decision.Order.ProducerId, Is.EqualTo(2));
            Assert.That(decision.Order.Kind, Is.EqualTo(order.Kind));
            Assert.That(decision.Order.UnitId, Is.EqualTo(order.UnitId));
            Assert.That(decision.Order.UpgradeTier, Is.EqualTo(order.UpgradeTier));
        }

        [Test]
        public void BranchesExportIdenticalTeamInputsBeforeChoosingRegardlessOfFunding()
        {
            FirstOrderTrace Decide(FirstOrderPolicy policy)
            {
                using var world = AtlasFirstOrderScenario.Create(90, 360);
                var run = AtlasFirstOrders.Attach(world.Manager, world.Match, "lean", policy, 1, 0, 2);
                world.StepAiFull();
                return JsonUtility.FromJson<FirstOrderTrace>(JsonUtility.ToJson(run.Trace));
            }

            var build = Decide(FirstOrderPolicy.Produce111);
            var upgrade = Decide(FirstOrderPolicy.UpgradeT2);
            Assert.That(upgrade.Version, Is.EqualTo(1));
            Assert.That(upgrade.Rules, Is.EqualTo("C0-93ffd10"));
            Assert.That(upgrade.Opening, Is.EqualTo("lean"));
            Assert.That(upgrade.Seed, Is.EqualTo(42));
            Assert.That(upgrade.Branch, Is.EqualTo(FirstOrderPolicy.UpgradeT2));
            var first = build.Decisions.Single();
            var second = upgrade.Decisions.Single();
            Assert.That((second.Tick, second.Seat, second.FactoryId), Is.EqualTo((1u, (byte)0, 2u)));
            Assert.That(first.Intended, Is.EqualTo(FirstOrderPolicy.Produce111));
            Assert.That(first.Actual, Is.EqualTo(first.Intended));
            Assert.That(second.Intended, Is.EqualTo(FirstOrderPolicy.UpgradeT2));
            Assert.That(second.Actual, Is.EqualTo(second.Intended));
            Assert.That(first.Choice, Is.EqualTo(FirstOrderChoice.Produce111));
            Assert.That(second.Choice, Is.EqualTo(FirstOrderChoice.UpgradeT2));
            var input = first.Input;
            Assert.That(JsonUtility.ToJson(second.Input), Is.EqualTo(JsonUtility.ToJson(input)));
            Assert.That(input.Stock, Is.EqualTo(new float2(90, 360)));
            Assert.That(input.Generation, Is.EqualTo(new float2(12, 48)));
            Assert.That(input.Committed, Is.EqualTo(float2.zero));
            Assert.That(input.Available, Is.EqualTo(new float2(126, 504)));
            Assert.That(input.Module, Is.EqualTo(FactoryModuleKind.Land));
            Assert.That(input.Tier, Is.EqualTo(TechTier.T1));
            Assert.That(input.Contacts.Single().Mask, Is.EqualTo(IntelMask.Optical));
            Assert.That(input.Contacts.Single().Role, Is.EqualTo(TacticalRole.HeavyBreacher));
            Assert.That(input.Candidates.Select(o => o.Choice),
                Is.EqualTo(new[] { FirstOrderChoice.Produce111, FirstOrderChoice.UpgradeT2 }));
            Assert.That(input.Candidates[0].Cost, Is.EqualTo(new float2(35, 120)));
            Assert.That(input.Candidates[1].Cost, Is.EqualTo(new float2(140, 480)));
            Assert.That(input.Candidates[0].Funded, Is.True);
            Assert.That(input.Candidates[1].Funded, Is.False);
            Assert.That(input.Excluded, Is.Empty);
        }

        [TestCase(90, 360), TestCase(210, 720)]
        public void EitherFirstOrderIsAcceptedFromTheSameOpening(int mass, int energy)
        {
            using var build = AtlasFirstOrderScenario.Create(mass, energy);
            using var upgrade = AtlasFirstOrderScenario.Create(mass, energy);
            string opening = $"controlled-{mass}-{energy}";
            AtlasFirstOrders.Attach(build.Manager, build.Match, opening, FirstOrderPolicy.Produce111, 1, 0, 2);
            AtlasFirstOrders.Attach(upgrade.Manager, upgrade.Match, opening, FirstOrderPolicy.UpgradeT2, 1, 0, 2);
            Assert.That(TickDigest.FirstDifference(new[] { TickDigest.Capture(build.Manager, build.Match) },
                new[] { TickDigest.Capture(upgrade.Manager, upgrade.Match) }), Is.Null);

            build.StepAiFull();
            upgrade.StepAiFull();
            var troop = build.Orders.AsNativeArray().ToArray().Single(o => o.ProducerId == 2);
            var tier = upgrade.Orders.AsNativeArray().ToArray().Single(o => o.ProducerId == 2);
            Assert.That(troop.Kind, Is.EqualTo(WorkKind.Production));
            Assert.That(troop.UnitId, Is.EqualTo(111));
            Assert.That(tier.Kind, Is.EqualTo(WorkKind.FactoryUpgrade));
            Assert.That(tier.UpgradeTier, Is.EqualTo(TechTier.T2));
            Assert.That(troop.Progress, Is.Positive);
            Assert.That(tier.Progress, Is.Positive);
            Assert.That(tier.Id, Is.EqualTo(troop.Id));
            Assert.That(build.Events.Single(e => e.ActorSimId == 2).OrderId, Is.EqualTo(troop.Id));
            Assert.That(upgrade.Events.Single(e => e.ActorSimId == 2).OrderId, Is.EqualTo(tier.Id));
        }
    }
}

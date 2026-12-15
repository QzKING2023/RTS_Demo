using System;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Entities;

namespace RtsDemo.AI
{
    // Association only. The all-zero value means observe C0 without targeting a turn.
    public readonly struct FirstOrderTarget
    {
        public readonly uint Tick, FactoryId;
        public readonly byte Seat;
        public bool Specified => Tick != 0;

        public FirstOrderTarget(uint tick, byte seat, uint factoryId)
        {
            if (tick == 0 ? seat != 0 || factoryId != 0 : factoryId == 0)
                throw new ArgumentException("Specify both a decision tick and a factory, or leave the target empty.");
            Tick = tick;
            Seat = seat;
            FactoryId = factoryId;
        }
    }

    public sealed class AtlasFirstOrders
    {
        public FirstOrderTrace Trace { get; }
        public FirstOrderReport Report { get; }
        public FirstOrderDecision Target { get; private set; }
        internal Entity Match { get; }
        readonly FirstOrderPolicy policy;
        readonly FirstOrderTarget target;
        readonly FirstOrderRecoveryReason[] recovery = new FirstOrderRecoveryReason[8];
        int settled;

        AtlasFirstOrders(Entity match, string opening, uint seed, FirstOrderPolicy policy, FirstOrderTarget target)
        {
            Match = match;
            this.policy = policy;
            this.target = target;
            Trace = new FirstOrderTrace
            {
                Opening = opening, Seed = seed, Branch = policy,
                TargetTick = target.Tick, TargetSeat = target.Seat, TargetFactoryId = target.FactoryId
            };
            Report = new FirstOrderReport
            {
                Opening = opening, Seed = seed, Branch = policy, Seat = target.Seat, FactoryId = target.FactoryId
            };
        }

        public static AtlasFirstOrders Attach(EntityManager manager, Entity match, string opening,
            FirstOrderPolicy policy = FirstOrderPolicy.C0, uint tick = 0, byte seat = 0, uint factoryId = 0,
            FirstOrderDefenseArea? defense = null) =>
            Attach(manager, match, opening, policy, new FirstOrderTarget(tick, seat, factoryId), defense);

        public static AtlasFirstOrders Attach(EntityManager manager, Entity match, string opening,
            FirstOrderPolicy policy, FirstOrderTarget target, FirstOrderDefenseArea? defense = null)
        {
            if (string.IsNullOrWhiteSpace(opening)) throw new ArgumentException(nameof(opening));
            if (!Enum.IsDefined(typeof(FirstOrderPolicy), policy) || policy == FirstOrderPolicy.None ||
                policy != FirstOrderPolicy.C0 && !target.Specified)
                throw new ArgumentException("Specify a first order, decision tick and factory.");
            var ai = manager.World.GetOrCreateSystemManaged<StrategicAiSystem>();
            if (!manager.HasComponent<StrategicAiSeed>(match) || manager.HasComponent<LargeMatchMacroConfig>(match) ||
                manager.GetComponentData<MatchState>(match).Tick != 0 || ai.FirstOrders?.Match == match)
                throw new InvalidOperationException("Attach once at the start of an ordinary AI match.");
            var seats = manager.GetBuffer<SeatState>(match, true);
            if (seats.Length != 2 || seats[0].TeamIndex == seats[1].TeamIndex)
                throw new InvalidOperationException("A first-order experiment requires one seat on each team.");
            var outcomes = manager.World.GetOrCreateSystemManaged<DoctrineOutcomeSystem>();
            var run = new AtlasFirstOrders(match, opening,
                manager.GetComponentData<StrategicAiSeed>(match).Value, policy, target);
            if (target.Specified)
            {
                run.Report.Area = defense ?? FirstOrderDefenseArea.Midfield(manager, target.Seat);
                manager.AddBuffer<ProductionDelivery>(match);
                manager.AddBuffer<BattlefieldLoss>(match);
            }
            manager.AddBuffer<FactoryRetoolReceipt>(match);
            return ai.FirstOrders = outcomes.FirstOrders = run;
        }

        internal FirstOrderRecovery TrackRecovery(DoctrineContext c, FirstOrderRecovery facts, bool restoringPower)
        {
            if (restoringPower) facts.Reasons |= FirstOrderRecoveryReason.GeneratorWithPausedConsumer;
            // A builder earlier in this very turn can commit to the replacement extractor.
            facts.IncomePending = c.Budget.IncomePending;
            if (facts.HadIncome && facts.Generation.x == 0 && facts.IncomePending)
                facts.Reasons |= FirstOrderRecoveryReason.RebuildingIncome;
            byte index = c.Seat.SeatIndex;
            if (recovery[index] != facts.Reasons)
            {
                Trace.RecoveryChanges.Add(new FirstOrderRecoveryChange
                {
                    Tick = c.Tick, Seat = index, CommandCountBefore = Trace.Commands.Count,
                    Previous = recovery[index], Current = facts
                });
                recovery[index] = facts.Reasons;
            }
            return facts;
        }

        internal FirstOrderDecision Begin(DoctrineContext c, FriendlyUnit actor, FirstOrderInput input)
        {
            bool targeted = Target == null && target.Tick == c.Tick && target.Seat == actor.Seat &&
                target.FactoryId == actor.Id;
            var decision = new FirstOrderDecision
            {
                Tick = c.Tick, Seat = actor.Seat, FactoryId = actor.Id, Input = input,
                Intended = targeted ? policy : FirstOrderPolicy.C0, CommandCountBefore = Trace.Commands.Count
            };
            if (targeted)
            {
                Trace.TargetIndex = Trace.Decisions.Count;
                Target = decision;
                Report.Begin(c, actor.Entity);
            }
            Trace.Decisions.Add(decision);
            return decision;
        }

        internal void Submitted(FirstOrderDecision decision, int index, FactoryRetoolCommand command)
        {
            decision.CommandIndex = Trace.Commands.Count - 1;
            decision.FactoryCommandIndex = index;
            decision.Command = command;
            decision.Status = FirstOrderStatus.Submitted;
            if (decision.Actual != FirstOrderPolicy.C0) return;
            decision.Choice = command.UpgradeBaseTier == TechTier.T2 ? FirstOrderChoice.UpgradeT2 :
                command.TargetUnitId == 111 ? FirstOrderChoice.Produce111 : FirstOrderChoice.Other;
        }

        internal void Settle(EntityManager manager, uint completedTick)
        {
            if (settled == Trace.Decisions.Count && Target == null) return;
            var receipts = manager.GetBuffer<FactoryRetoolReceipt>(Match, true);
            while (settled < Trace.Decisions.Count)
            {
                var decision = Trace.Decisions[settled++];
                if (decision.Status != FirstOrderStatus.Submitted) continue;
                int index = decision.FactoryCommandIndex;
                if (decision.Tick != completedTick || index >= receipts.Length ||
                    receipts[index].Tick != completedTick || !receipts[index].Command.Equals(decision.Command))
                {
                    decision.Status = FirstOrderStatus.MissingReceipt;
                    continue;
                }
                decision.Rejection = receipts[index].Rejection;
                var order = receipts[index].Order;
                var command = decision.Command;
                bool accepted = order.Id != 0 && order.Id == command.NewOrderId &&
                    order.SeatIndex == decision.Seat && order.ProducerId == decision.FactoryId &&
                    (command.UpgradeBaseTier != 0
                        ? order.Kind == WorkKind.FactoryUpgrade && order.UpgradeTier == command.UpgradeBaseTier
                        : order.Kind == WorkKind.Production && order.UnitId == command.TargetUnitId);
                decision.Status = accepted ? FirstOrderStatus.Accepted :
                    decision.Rejection != FactoryRetoolRejection.None ? FirstOrderStatus.Rejected : FirstOrderStatus.MissingReceipt;
                if (accepted) decision.Order = order;
            }
            if (Target != null)
                Report.Record(manager, Match, Target, completedTick);
        }
    }
}

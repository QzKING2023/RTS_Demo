using System;
using System.Collections.Generic;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Simulation;
using UnityEngine;

namespace RtsDemo.AI
{
    public enum FirstOrderPreference : byte { Invalid, None, Produce111, UpgradeT2 }
    public enum FirstOrderPairIssue : byte
    {
        None, Source, MissingTarget, Inputs, History, RuleFallback, Unaccepted, Command, Order,
        MissingOutcome, MissingWindow, ObserverError
    }

    [Serializable]
    public sealed class FirstOrderPair
    {
        public FirstOrderPreference Preference;
        public FirstOrderPairIssue Issue;

        public static FirstOrderPair Compare(FirstOrderTrace produce, FirstOrderReport produceReport,
            FirstOrderTrace upgrade, FirstOrderReport upgradeReport)
        {
            var issue = ValidatePair(produce, produceReport, upgrade, upgradeReport);
            if (issue != FirstOrderPairIssue.None) return new FirstOrderPair { Issue = issue };
            var first = produceReport.At60;
            var second = upgradeReport.At60;
            int rank = Rank(first.Result) - Rank(second.Result);
            double difference = first.Result == FirstOrderResult.Fighting && second.Result == FirstOrderResult.Fighting
                ? first.NetLossAdvantage - second.NetLossAdvantage : 0;
            return new FirstOrderPair
            {
                Preference = rank > 0 || difference >= 35 ? FirstOrderPreference.Produce111 :
                    rank < 0 || difference <= -35 ? FirstOrderPreference.UpgradeT2 : FirstOrderPreference.None
            };
        }

        static FirstOrderPairIssue ValidatePair(FirstOrderTrace a, FirstOrderReport left,
            FirstOrderTrace b, FirstOrderReport right)
        {
            if (a == null || b == null || a.Branch != FirstOrderPolicy.Produce111 ||
                b.Branch != FirstOrderPolicy.UpgradeT2 || a.Seed != b.Seed || a.Version != b.Version ||
                a.Rules != b.Rules || string.IsNullOrWhiteSpace(a.Opening) || a.Opening != b.Opening ||
                a.TargetTick != b.TargetTick || a.TargetSeat != b.TargetSeat || a.TargetFactoryId != b.TargetFactoryId)
                return FirstOrderPairIssue.Source;
            var first = Target(a);
            var second = Target(b);
            if (first == null || second == null) return FirstOrderPairIssue.MissingTarget;
            if (first.Input?.Candidates?.Count != 2 ||
                first.Input.Candidates[0].Choice != FirstOrderChoice.Produce111 ||
                first.Input.Candidates[1].Choice != FirstOrderChoice.UpgradeT2 ||
                first.Line.Occupied || !first.Line.Equals(second.Line) ||
                first.EqualAuthorityChoice != second.EqualAuthorityChoice ||
                JsonUtility.ToJson(first.Input) != JsonUtility.ToJson(second.Input))
                return FirstOrderPairIssue.Inputs;
            int prefix = first.CommandCountBefore;
            if (prefix < 0 || prefix != second.CommandCountBefore || a.TargetIndex != b.TargetIndex ||
                a.Commands == null || b.Commands == null || a.Commands.Count < prefix || b.Commands.Count < prefix ||
                a.RecoveryChanges == null || b.RecoveryChanges == null ||
                !a.PriorRecovery(prefix).SequenceEqual(b.PriorRecovery(prefix)) ||
                !SingleIntervention(a) || !SingleIntervention(b))
                return FirstOrderPairIssue.History;
            for (int i = 0; i < prefix; i++)
                if (!a.Commands[i].Equals(b.Commands[i])) return FirstOrderPairIssue.History;
            for (int i = 0; i < a.TargetIndex; i++)
                if (JsonUtility.ToJson(a.Decisions[i]) != JsonUtility.ToJson(b.Decisions[i]))
                    return FirstOrderPairIssue.History;
            var issue = ValidateBranch(a, first, left);
            if (issue != FirstOrderPairIssue.None) return issue;
            issue = ValidateBranch(b, second, right);
            if (issue != FirstOrderPairIssue.None) return issue;
            return left.Team != right.Team || !left.Area.Equals(right.Area)
                ? FirstOrderPairIssue.Source : FirstOrderPairIssue.None;
        }

        static bool SingleIntervention(FirstOrderTrace trace)
        {
            for (int i = 0; i < trace.Decisions.Count; i++)
            {
                if (i == trace.TargetIndex) continue;
                var turn = trace.Decisions[i];
                if (turn == null || turn.Intended != FirstOrderPolicy.C0 || turn.Actual != FirstOrderPolicy.C0 ||
                    turn.Status is FirstOrderStatus.MissingReceipt or FirstOrderStatus.Submitted) return false;
            }
            return true;
        }

        static FirstOrderDecision Target(FirstOrderTrace trace)
        {
            if (trace.Decisions == null || trace.TargetIndex < 0 || trace.TargetIndex >= trace.Decisions.Count)
                return null;
            var turn = trace.Decisions[trace.TargetIndex];
            return turn != null && turn.Tick == trace.TargetTick && turn.Seat == trace.TargetSeat &&
                turn.FactoryId == trace.TargetFactoryId ? turn : null;
        }

        static FirstOrderPairIssue ValidateBranch(FirstOrderTrace trace, FirstOrderDecision turn, FirstOrderReport report)
        {
            if (turn.Intended != trace.Branch) return FirstOrderPairIssue.Source;
            if (turn.Actual != turn.Intended && turn.Actual != FirstOrderPolicy.None)
                return FirstOrderPairIssue.RuleFallback;
            if (turn.Status != FirstOrderStatus.Accepted || turn.Actual == FirstOrderPolicy.None ||
                turn.Rejection != FactoryRetoolRejection.None) return FirstOrderPairIssue.Unaccepted;
            bool build = trace.Branch == FirstOrderPolicy.Produce111;
            var candidate = turn.Input.Candidates[build ? 0 : 1];
            var command = turn.Command;
            if (turn.Choice != candidate.Choice || turn.CommandIndex != turn.CommandCountBefore ||
                turn.CommandIndex >= trace.Commands.Count || command.FactorySimId != turn.FactoryId ||
                command.NewOrderId == 0 || !command.ExitPosition.Equals(candidate.Position) ||
                command.TargetModule != (build ? FactoryModuleKind.Land : FactoryModuleKind.None) ||
                command.TargetUnitId != (build ? 111 : 0) || command.UpgradeBaseTier != (build ? 0 : TechTier.T2))
                return FirstOrderPairIssue.Command;
            var issued = trace.Commands[turn.CommandIndex].Event;
            if (issued.OrderId != command.NewOrderId || issued.ActorSimId != turn.FactoryId ||
                issued.Tick != turn.Tick || issued.SeatIndex != turn.Seat || issued.UnitId != command.TargetUnitId ||
                issued.FactoryModule != command.TargetModule || !issued.Position.Equals(command.ExitPosition) ||
                issued.TechTier != (build ? TechTier.T1 : TechTier.T2) ||
                issued.EventKind != (build ? AiEventKind.ProductionOrdered : AiEventKind.TierRequested))
                return FirstOrderPairIssue.Command;
            var created = turn.Order;
            if (created.Id != command.NewOrderId || created.ProducerId != turn.FactoryId ||
                created.SeatIndex != turn.Seat || created.Kind != (build ? WorkKind.Production : WorkKind.FactoryUpgrade) ||
                created.UnitId != (build ? 111 : 108) || created.UpgradeTier != command.UpgradeBaseTier ||
                !created.Position.Equals(command.ExitPosition)) return FirstOrderPairIssue.Order;
            if (report == null || report.Issue != FirstOrderIssue.None) return FirstOrderPairIssue.ObserverError;
            if (report.Opening != trace.Opening || report.Seed != trace.Seed || report.Team != issued.TeamIndex ||
                report.Branch != turn.Intended || report.Seat != turn.Seat || report.FactoryId != turn.FactoryId ||
                report.DecisionTick != turn.Tick || report.FirstOrderId != created.Id) return FirstOrderPairIssue.Source;
            if (!HasOrderEvidence(trace, report)) return FirstOrderPairIssue.MissingOutcome;
            return ValidWindow(report) ? FirstOrderPairIssue.None : FirstOrderPairIssue.MissingWindow;
        }

        // Controlled follow-ups can go directly to the simulation. Every AI receipt
        // must have an outcome, but the observer may also have seen other orders.
        public static bool HasOrderEvidence(FirstOrderTrace trace, FirstOrderReport report)
        {
            if (report.Orders == null || trace.TargetIndex < 0 || trace.TargetIndex >= trace.Decisions.Count)
                return false;
            var orders = new Dictionary<uint, FactoryOrderOutcome>();
            FactoryOrderOutcome earliest = null;
            foreach (var row in report.Orders)
            {
                if (row == null || row.Order.Id == 0 || !orders.TryAdd(row.Order.Id, row) ||
                    row.Order.ProducerId != report.FactoryId || row.Order.SeatIndex != report.Seat ||
                    row.AcceptedTick < report.DecisionTick || !Reconciles(row, report)) return false;
                if (row.ArrivalTick == 0) continue;
                if (row.UnitSimId == 0 || row.ArrivalTick < row.DeliveryTick ||
                    row.ArrivalTick > report.Latest.Tick) return false;
                if (earliest == null || row.ArrivalTick < earliest.ArrivalTick) earliest = row;
            }
            for (int i = trace.TargetIndex; i < trace.Decisions.Count; i++)
            {
                var turn = trace.Decisions[i];
                if (turn.Seat != report.Seat || turn.FactoryId != report.FactoryId ||
                    turn.Status != FirstOrderStatus.Accepted) continue;
                var created = turn.Order;
                if (!orders.TryGetValue(created.Id, out var row) || row.AcceptedTick != turn.Tick ||
                    row.Order.Kind != created.Kind || row.Order.ProducerId != created.ProducerId ||
                    row.Order.SeatIndex != created.SeatIndex || row.Order.UnitId != created.UnitId ||
                    row.Order.UpgradeTier != created.UpgradeTier || row.TransferredMass != created.InvestedMass ||
                    row.TransferredEnergy != created.InvestedEnergy) return false;
            }
            orders.TryGetValue(report.FirstOrderId, out var first);
            return report.FirstOrderArrivalTick == (first?.ArrivalTick ?? 0) &&
                report.FirstArrivalTick == (earliest?.ArrivalTick ?? 0) &&
                report.FirstArrivalOrderId == (earliest?.Order.Id ?? 0);
        }

        static bool ValidWindow(FirstOrderReport report)
        {
            const int steps = 60 * MatchState.TickRate;
            var window = report.At60;
            if (!window.HasValidLosses || Rank(window.Result) < 0 ||
                window.Tick < report.DecisionTick || window.Tick > report.Latest.Tick ||
                window.ElapsedTicks != window.Tick - report.DecisionTick + 1 || window.ElapsedTicks > steps)
                return false;
            if (report.End == FirstOrderEnd.Official)
            {
                var result = report.WinningTeam == report.Team ? FirstOrderResult.Victory : FirstOrderResult.Defeat;
                if (report.WinningTeam is < 0 or > 1 || report.Latest.Result != result) return false;
                if (window.Tick == report.Latest.Tick) return window.Result == result;
            }
            return window.Result == FirstOrderResult.Fighting && window.ElapsedTicks == steps;
        }

        static bool Reconciles(FactoryOrderOutcome outcome, FirstOrderReport report)
        {
            if (outcome.Payments == null || outcome.Events == null || outcome.Events.Count == 0 ||
                outcome.Events[0].Kind != OrderEventKind.Accepted || outcome.Events[0].Tick != outcome.AcceptedTick ||
                outcome.Events[^1].Kind != outcome.LastEvent) return false;
            uint through = report.Latest.Tick;
            uint priorEvent = outcome.AcceptedTick;
            foreach (var item in outcome.Events)
            {
                if (item.Tick < priorEvent || item.Tick > through) return false;
                priorEvent = item.Tick;
            }
            float mass = outcome.TransferredMass, energy = outcome.TransferredEnergy;
            uint previous = outcome.AcceptedTick - 1;
            foreach (var payment in outcome.Payments)
            {
                if (payment.Tick <= previous || payment.Tick > through || payment.Mass < 0 || payment.Energy < 0)
                    return false;
                previous = payment.Tick;
                mass += payment.Mass;
                energy += payment.Energy;
            }
            if (mass != outcome.Order.InvestedMass || energy != outcome.Order.InvestedEnergy) return false;
            // An exit rebooking can carry full payment into acceptance with no new debit.
            uint paid = outcome.Payments.Count == 0 ? outcome.AcceptedTick : previous;
            if (outcome.PaidTick != (outcome.Order.Progress >= 1 ? paid : 0)) return false;
            if (outcome.Order.Status != WorkStatus.Complete) return ValidPendingOrCanceled(outcome, report);
            if (outcome.PaidTick == 0) return false;
            return outcome.Order.Kind == WorkKind.FactoryUpgrade
                ? outcome.LastEvent == OrderEventKind.Upgraded && outcome.UpgradeTick == outcome.PaidTick &&
                    outcome.UpgradeTick == outcome.Events[^1].Tick &&
                    outcome.DeliveryTick == 0 && outcome.UnitSimId == 0
                : outcome.LastEvent == OrderEventKind.Delivered && outcome.DeliveryTick == outcome.Events[^1].Tick &&
                    outcome.DeliveryTick >= outcome.PaidTick && outcome.UnitSimId != 0;
        }

        static bool ValidPendingOrCanceled(FactoryOrderOutcome outcome, FirstOrderReport report)
        {
            if (outcome.DeliveryTick != 0 || outcome.UpgradeTick != 0 || outcome.UnitSimId != 0) return false;
            var last = outcome.Events[^1];
            if (outcome.Order.Status == WorkStatus.Canceled) return last.Kind == OrderEventKind.Canceled;
            if (outcome.Order.Status is not (WorkStatus.Active or WorkStatus.Paused)) return false;
            if (report.FactoryLostTick != 0)
                return last.Kind == OrderEventKind.Orphaned && last.Tick == report.FactoryLostTick;
            if (report.End is FirstOrderEnd.Official or FirstOrderEnd.TickLimit)
                return last.Kind == OrderEventKind.Unfinished && last.Tick == report.Latest.Tick;
            if (outcome.Order.Status == WorkStatus.Paused) return last.Kind == OrderEventKind.Paused;
            return last.Kind is OrderEventKind.Accepted or OrderEventKind.Stalled or
                OrderEventKind.Resumed or OrderEventKind.AwaitingDelivery;
        }

        static int Rank(FirstOrderResult result) => result switch
        {
            FirstOrderResult.Victory => 2,
            FirstOrderResult.Fighting => 1,
            FirstOrderResult.Defeat => 0,
            _ => -1
        };
    }
}

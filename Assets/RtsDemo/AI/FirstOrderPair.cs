using System;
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
                JsonUtility.ToJson(first.Input) != JsonUtility.ToJson(second.Input))
                return FirstOrderPairIssue.Inputs;
            int prefix = first.CommandCountBefore;
            if (prefix < 0 || prefix != second.CommandCountBefore || a.TargetIndex != b.TargetIndex ||
                a.Commands == null || b.Commands == null || a.Commands.Count < prefix || b.Commands.Count < prefix)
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
                command.TargetUnitId != (build ? 111 : 0) || command.UpgradeBaseTier != (build ? 0 : TechTier.T2))
                return FirstOrderPairIssue.Command;
            var issued = trace.Commands[turn.CommandIndex].Event;
            if (issued.OrderId != command.NewOrderId || issued.ActorSimId != turn.FactoryId ||
                issued.Tick != turn.Tick || issued.SeatIndex != turn.Seat || issued.UnitId != command.TargetUnitId ||
                issued.EventKind != (build ? AiEventKind.ProductionOrdered : AiEventKind.TierRequested))
                return FirstOrderPairIssue.Command;
            var created = turn.Order;
            if (created.Id != command.NewOrderId || created.ProducerId != turn.FactoryId ||
                created.SeatIndex != turn.Seat || created.Kind != (build ? WorkKind.Production : WorkKind.FactoryUpgrade) ||
                created.UnitId != (build ? 111 : 108) || created.UpgradeTier != command.UpgradeBaseTier ||
                !created.Position.Equals(command.ExitPosition)) return FirstOrderPairIssue.Order;
            if (report == null || report.Issue != FirstOrderIssue.None) return FirstOrderPairIssue.ObserverError;
            var first = report.Orders?.Find(record => record != null && record.Order.Id == created.Id);
            if (first == null || first.AcceptedTick != turn.Tick || first.Order.Kind != created.Kind ||
                first.Order.ProducerId != created.ProducerId || first.Order.SeatIndex != created.SeatIndex ||
                first.Order.UnitId != created.UnitId || first.Order.UpgradeTier != created.UpgradeTier ||
                first.Events == null || first.Events.Count == 0 || first.Events[0].Kind != OrderEventKind.Accepted ||
                first.Events[^1].Kind != first.LastEvent || !Reconciles(first, created, report.Latest.Tick))
                return FirstOrderPairIssue.MissingOutcome;
            var window = report.At60;
            if (Rank(window.Result) < 0 || window.Tick < turn.Tick || window.ElapsedTicks != window.Tick - turn.Tick + 1 ||
                window.ElapsedTicks > 1800 || report.Latest.Tick < window.Tick ||
                (window.Result == FirstOrderResult.Fighting ? window.ElapsedTicks != 1800 :
                    report.End != FirstOrderEnd.Official || window.Tick != report.Latest.Tick ||
                    window.Result != report.Latest.Result))
                return FirstOrderPairIssue.MissingWindow;
            return FirstOrderPairIssue.None;
        }

        static bool Reconciles(FactoryOrderOutcome outcome, WorkOrder created, uint through)
        {
            if (outcome.Payments == null || outcome.Events[0].Tick != outcome.AcceptedTick) return false;
            float mass = created.InvestedMass, energy = created.InvestedEnergy;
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
            if (outcome.Order.Status != WorkStatus.Complete)
                return outcome.DeliveryTick == 0 && outcome.UpgradeTick == 0 && outcome.UnitSimId == 0;
            if (outcome.PaidTick != previous || outcome.Events[^1].Tick > through) return false;
            return created.Kind == WorkKind.FactoryUpgrade
                ? outcome.LastEvent == OrderEventKind.Upgraded && outcome.UpgradeTick == outcome.PaidTick &&
                    outcome.DeliveryTick == 0 && outcome.UnitSimId == 0
                : outcome.LastEvent == OrderEventKind.Delivered && outcome.DeliveryTick == outcome.Events[^1].Tick &&
                    outcome.DeliveryTick >= outcome.PaidTick && outcome.UnitSimId != 0;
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

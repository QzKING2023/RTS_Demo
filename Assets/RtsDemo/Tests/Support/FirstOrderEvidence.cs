using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using RtsDemo.AI;
using RtsDemo.Simulation;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Tests
{
    [Serializable]
    public sealed class FirstOrderDifference
    {
        public uint Tick;
        public string Item, Left, Right;

        internal FirstOrderDifference(uint tick, string item, object left, object right)
        {
            Tick = tick;
            Item = item;
            Left = Value(left);
            Right = Value(right);
        }

        static string Value(object value) => value switch
        {
            null => "(missing)",
            double number => number.ToString("R", CultureInfo.InvariantCulture),
            float number => number.ToString("R", CultureInfo.InvariantCulture),
            _ => value.ToString()
        };

        public override string ToString() => $"Tick {Tick} {Item}: {Left} != {Right}";

        // The live rows are the authority. Descend only when two serialized rows differ,
        // giving a reviewer the precise field instead of two entire observations.
        internal static FirstOrderDifference Field(uint tick, string path, object left, object right)
        {
            if (Equals(left, right)) return null;
            if (left == null || right == null || left is string || left.GetType().IsPrimitive || left.GetType().IsEnum)
                return new FirstOrderDifference(tick, path, left, right);
            if (left is IList a && right is IList b)
            {
                for (int i = 0; i < Math.Min(a.Count, b.Count); i++)
                    if (Field(tick, $"{path}[{i}]", a[i], b[i]) is { } item) return item;
                return Field(tick, path + ".Count", a.Count, b.Count);
            }
            foreach (var field in left.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public))
                if (Field(tick, path + "." + field.Name, field.GetValue(left), field.GetValue(right)) is { } diff)
                    return diff;
            return null;
        }
    }

    // All indices are simulation ticks. The first capture is made before either entry steps.
    public sealed class FirstOrderEvidence
    {
        readonly AtlasFirstOrders run;
        readonly List<TickDigest> ticks = new();
        readonly List<FirstOrderWindow> windows = new();
        public FirstOrderTrace Trace => run.Trace;
        public FirstOrderReport Report => run.Report;
        public MatchState Last { get; private set; }
        public int Snapshots => ticks.Count;
        internal string DigestCsv() => TickDigest.Csv(ticks);

        public FirstOrderEvidence(AtlasFirstOrders run) => this.run = run;

        public void Observe(EntityManager manager, Entity match)
        {
            Last = manager.GetComponentData<MatchState>(match);
            uint tick = Last.Tick;
            if (tick != ticks.Count) throw new InvalidOperationException($"Expected Tick {ticks.Count}, got {tick}.");
            ticks.Add(TickDigest.Capture(manager, match));
            windows.Add(Report.Latest);
        }

        public FirstOrderPairIssue Check(FirstOrderPolicy expected)
        {
            if (Report.Issue != FirstOrderIssue.None || Report.End == FirstOrderEnd.Exception)
                return FirstOrderPairIssue.ObserverError;
            var turn = run.Target;
            if (turn == null || Trace.TargetIndex < 0 || Trace.TargetIndex >= Trace.Decisions.Count ||
                Trace.Decisions[Trace.TargetIndex] != turn) return FirstOrderPairIssue.MissingTarget;
            if (Trace.Branch != expected || turn.Intended != expected || turn.Tick != Trace.TargetTick ||
                turn.Seat != Trace.TargetSeat || turn.FactoryId != Trace.TargetFactoryId ||
                Report.Branch != expected || Report.Seed != Trace.Seed || Report.Opening != Trace.Opening ||
                Report.DecisionTick != turn.Tick || Report.Seat != turn.Seat || Report.FactoryId != turn.FactoryId)
                return FirstOrderPairIssue.Source;
            if (turn.Input.Candidates.Count != 2 || turn.Line.Occupied) return FirstOrderPairIssue.Inputs;
            if (Trace.Decisions.Any(d => d != turn &&
                (d.Actual != FirstOrderPolicy.C0 || d.Intended != FirstOrderPolicy.C0)))
                return FirstOrderPairIssue.History;
            if (Trace.Decisions.Any(d => d.Status is FirstOrderStatus.Submitted or FirstOrderStatus.MissingReceipt))
                return FirstOrderPairIssue.ObserverError;
            if (expected != FirstOrderPolicy.C0 && (turn.Status != FirstOrderStatus.Accepted || turn.Actual != expected))
                return FirstOrderPairIssue.Unaccepted;
            if (expected == FirstOrderPolicy.EqualAuthority && turn.Choice != turn.EqualAuthorityChoice)
                return FirstOrderPairIssue.Command;
            if (Report.FirstOrderId != turn.Order.Id || !FirstOrderPair.HasOrderEvidence(Trace, Report))
                return FirstOrderPairIssue.MissingOutcome;
            if (Last.Tick + 1 != Snapshots || Last.Tick > FirstOrderReport.TickLimit ||
                Report.Latest.Tick != Last.Tick || Report.WinningTeam != Last.WinningTeam ||
                (Last.Finished
                    ? Last.WinningTeam is not (0 or 1) || Report.End != FirstOrderEnd.Official
                    : Last.Tick != FirstOrderReport.TickLimit || Report.End != FirstOrderEnd.TickLimit ||
                      Last.WinningTeam != -1 || Report.Latest.Result != FirstOrderResult.Unresolved))
                return FirstOrderPairIssue.MissingOutcome;
            return Report.At60.Result == FirstOrderResult.Unobserved || !Report.At60.HasValidLosses
                ? FirstOrderPairIssue.MissingWindow : FirstOrderPairIssue.None;
        }

        public FirstOrderDifference SimulationDifference(FirstOrderEvidence other, uint until = uint.MaxValue)
        {
            for (int i = 0; i < until && i < Math.Max(ticks.Count, other.ticks.Count); i++)
            {
                if (i >= ticks.Count || i >= other.ticks.Count)
                    return new FirstOrderDifference((uint)i, "Simulation.Tick", i < ticks.Count ? i : null,
                        i < other.ticks.Count ? i : null);
                if (ticks[i].FirstCategoryDifference(other.ticks[i]) is { } diff)
                    return new FirstOrderDifference((uint)i, "Simulation." + diff.Item, diff.Left, diff.Right);
            }
            return null;
        }

        static FirstOrderDifference Earliest(params FirstOrderDifference[] differences) =>
            differences.Where(d => d != null).OrderBy(d => d.Tick).FirstOrDefault();

        static FirstOrderDifference Rows<T>(string path, IReadOnlyList<T> a, IReadOnlyList<T> b, Func<T, uint> at)
        {
            for (int i = 0; i < Math.Max(a.Count, b.Count); i++)
            {
                if (i >= a.Count || i >= b.Count)
                    return new FirstOrderDifference(at(i < a.Count ? a[i] : b[i]), $"{path}[{i}]",
                        i < a.Count ? JsonUtility.ToJson(a[i]) : null, i < b.Count ? JsonUtility.ToJson(b[i]) : null);
                if (JsonUtility.ToJson(a[i]) != JsonUtility.ToJson(b[i]))
                    return FirstOrderDifference.Field(Math.Min(at(a[i]), at(b[i])), $"{path}[{i}]", a[i], b[i]);
            }
            return null;
        }

        FirstOrderDifference Source(FirstOrderEvidence other) =>
            FirstOrderDifference.Field(0, "Trace.Version", Trace.Version, other.Trace.Version) ??
            FirstOrderDifference.Field(0, "Trace.Rules", Trace.Rules, other.Trace.Rules) ??
            FirstOrderDifference.Field(0, "Trace.Seed", Trace.Seed, other.Trace.Seed) ??
            FirstOrderDifference.Field(0, "Trace.Opening", Trace.Opening, other.Trace.Opening) ??
            FirstOrderDifference.Field(0, "Trace.TargetTick", Trace.TargetTick, other.Trace.TargetTick) ??
            FirstOrderDifference.Field(0, "Trace.TargetSeat", Trace.TargetSeat, other.Trace.TargetSeat) ??
            FirstOrderDifference.Field(0, "Trace.TargetFactoryId", Trace.TargetFactoryId, other.Trace.TargetFactoryId) ??
            FirstOrderDifference.Field(0, "Report.Area", Report.Area, other.Report.Area);

        public FirstOrderDifference FirstDifference(FirstOrderEvidence other) => Earliest(
            Source(other),
            FirstOrderDifference.Field(0, "Trace.Branch", Trace.Branch, other.Trace.Branch),
            FirstOrderDifference.Field(Trace.TargetTick, "Trace.TargetIndex", Trace.TargetIndex, other.Trace.TargetIndex),
            SimulationDifference(other),
            Rows("Decisions", Trace.Decisions, other.Trace.Decisions, d => d.Tick),
            Rows("Commands", Trace.Commands, other.Trace.Commands, c => c.Event.Tick),
            Rows("RecoveryChanges", Trace.RecoveryChanges, other.Trace.RecoveryChanges, c => c.Tick),
            OutcomeDifference(other));

        FirstOrderDifference OutcomeDifference(FirstOrderEvidence other)
        {
            FirstOrderDifference result = null;
            for (int i = 0; i < Math.Min(windows.Count, other.windows.Count); i++)
            {
                if (!windows[i].Equals(other.windows[i]))
                {
                    result = FirstOrderDifference.Field((uint)i, "Report.Latest", windows[i], other.windows[i]);
                    break;
                }
            }
            var b = other.Report;
            if (JsonUtility.ToJson(Report) == JsonUtility.ToJson(b)) return result;

            // A zero stamp means the event was not observed. If one side is missing
            // the event, use the other side's tick, never the end of the replay.
            uint At(uint x, uint y) => x == 0 ? y : y == 0 ? x : Math.Min(x, y);
            FirstOrderDifference Stamp(string name, uint x, uint y) =>
                FirstOrderDifference.Field(At(x, y), name, x, y);
            FirstOrderDifference Window(string name, FirstOrderWindow x, FirstOrderWindow y) =>
                FirstOrderDifference.Field(At(x.Tick, y.Tick), name, x, y);
            result = Earliest(result,
                Window("Report.At30", Report.At30, b.At30), Window("Report.At60", Report.At60, b.At60),
                Window("Report.At120", Report.At120, b.At120),
                FirstOrderDifference.Field(At(Report.IssueTick, b.IssueTick), "Report.Issue", Report.Issue, b.Issue),
                Stamp("Report.FirstT2DeliveryTick", Report.FirstT2DeliveryTick, b.FirstT2DeliveryTick),
                Stamp("Report.FactoryLostTick", Report.FactoryLostTick, b.FactoryLostTick),
                Stamp("Report.SeatEliminatedTick", Report.SeatEliminatedTick, b.SeatEliminatedTick),
                Stamp("Report.FirstOrderArrivalTick", Report.FirstOrderArrivalTick, b.FirstOrderArrivalTick),
                Stamp("Report.FirstArrivalTick", Report.FirstArrivalTick, b.FirstArrivalTick),
                FirstOrderDifference.Field(At(Report.FirstArrivalTick, b.FirstArrivalTick), "Report.FirstArrivalOrderId",
                    Report.FirstArrivalOrderId, b.FirstArrivalOrderId));
            for (int i = 0; i < Math.Max(Report.Orders.Count, b.Orders.Count); i++)
            {
                string path = $"Report.Orders[{i}]";
                var left = i < Report.Orders.Count ? Report.Orders[i] : null;
                var right = i < b.Orders.Count ? b.Orders[i] : null;
                uint accepted = At(left?.AcceptedTick ?? 0, right?.AcceptedTick ?? 0);
                if (left == null || right == null || left.Order.Id != right.Order.Id)
                    return Earliest(result, new FirstOrderDifference(accepted, path + ".Order.Id", left?.Order.Id, right?.Order.Id));
                uint birth = At(left.DeliveryTick, right.DeliveryTick);
                result = Earliest(result,
                    FirstOrderDifference.Field(accepted, path + ".TransferredMass", left.TransferredMass, right.TransferredMass),
                    FirstOrderDifference.Field(accepted, path + ".TransferredEnergy", left.TransferredEnergy, right.TransferredEnergy),
                    Rows(path + ".Events", left.Events, right.Events, e => e.Tick),
                    Rows(path + ".Payments", left.Payments, right.Payments, p => p.Tick),
                    Stamp(path + ".AcceptedTick", left.AcceptedTick, right.AcceptedTick),
                    Stamp(path + ".PaidTick", left.PaidTick, right.PaidTick),
                    Stamp(path + ".DeliveryTick", left.DeliveryTick, right.DeliveryTick),
                    Stamp(path + ".UpgradeTick", left.UpgradeTick, right.UpgradeTick),
                    Stamp(path + ".ArrivalTick", left.ArrivalTick, right.ArrivalTick),
                    FirstOrderDifference.Field(birth, path + ".UnitSimId", left.UnitSimId, right.UnitSimId),
                    FirstOrderDifference.Field(birth, path + ".ProductTier", left.ProductTier, right.ProductTier));
            }
            return result ?? FirstOrderDifference.Field(At(Report.Latest.Tick, b.Latest.Tick), "Report", Report, b);
        }

        public FirstOrderDifference BeforeChoice(FirstOrderEvidence other)
        {
            var a = run.Target;
            var b = other.run.Target;
            if (a == null || b == null)
                return new FirstOrderDifference(Trace.TargetTick, "Target", a?.Tick, b?.Tick);
            uint tick = Math.Min(a.Tick, b.Tick);
            return Earliest(
                Source(other),
                SimulationDifference(other, tick),
                Rows("Decisions", Trace.Decisions.Take(Trace.TargetIndex).ToArray(),
                    other.Trace.Decisions.Take(other.Trace.TargetIndex).ToArray(), d => d.Tick),
                Rows("Commands", Trace.Commands.Take(a.CommandCountBefore).ToArray(),
                    other.Trace.Commands.Take(b.CommandCountBefore).ToArray(), c => c.Event.Tick),
                Rows("RecoveryChanges", Trace.PriorRecovery(a.CommandCountBefore),
                    other.Trace.PriorRecovery(b.CommandCountBefore), c => c.Tick),
                FirstOrderDifference.Field(tick, "Target.Tick", a.Tick, b.Tick),
                FirstOrderDifference.Field(tick, "Target.Seat", a.Seat, b.Seat),
                FirstOrderDifference.Field(tick, "Target.FactoryId", a.FactoryId, b.FactoryId),
                FirstOrderDifference.Field(tick, "Target.CommandCountBefore", a.CommandCountBefore, b.CommandCountBefore),
                FirstOrderDifference.Field(tick, "Target.Line", a.Line, b.Line),
                FirstOrderDifference.Field(tick, "Target.Input", a.Input, b.Input),
                FirstOrderDifference.Field(tick, "Target.EqualAuthorityChoice", a.EqualAuthorityChoice, b.EqualAuthorityChoice));
        }
    }
}

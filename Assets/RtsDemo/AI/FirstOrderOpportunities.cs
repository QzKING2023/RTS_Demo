using System;
using System.Collections.Generic;
using RtsDemo.Simulation;

namespace RtsDemo.AI
{
    [Serializable]
    public sealed class FirstOrderOpportunities
    {
        public int FirstPairIndex = -1;
        public FirstOrderCounts Total = new();
        public List<FirstOrderCounts> Seats = new();

        public static FirstOrderOpportunities Summarize(FirstOrderTrace trace)
        {
            var report = new FirstOrderOpportunities();
            var idle = new HashSet<(byte seat, uint factory)>();
            var paired = new HashSet<(byte seat, uint factory)>();
            for (int index = 0; index < trace.Decisions.Count; index++)
            {
                var turn = trace.Decisions[index];
                var seat = report.Seats.Find(s => s.Seat == turn.Seat);
                if (seat == null)
                {
                    seat = new FirstOrderCounts { Seat = turn.Seat };
                    report.Seats.Add(seat);
                }

                // AI-02 counts the first pair between observations of an occupied line.
                // A bare turn, a recovery or a failed exit search does not start another period.
                var key = (turn.Seat, turn.FactoryId);
                if (turn.Line.Occupied)
                {
                    idle.Remove(key);
                    paired.Remove(key);
                }
                bool newIdle = !turn.Line.Occupied && idle.Add(key);
                bool firstPair = turn.Input.Candidates.Count == 2 && paired.Add(key);
                if (firstPair && report.FirstPairIndex < 0) report.FirstPairIndex = index;
                seat.Add(turn, index, newIdle, firstPair);
                report.Total.Add(turn, index, newIdle, firstPair);
            }
            return report;
        }
    }

    [Serializable]
    public sealed class FirstOrderCounts
    {
        public int Seat = -1;
        public int FirstPairIndex = -1;
        public int Visits, Busy, Idle, IdlePeriods;
        // A completed stale assignment can coexist with a queued request. Failed spawns
        // count observations of actual settlement feedback, not distinct failed orders.
        public int Active, Paused, AwaitingDelivery, FailedSpawns, Queued, CompletedAssignments;
        public int NoModule, OtherModule, OtherTier, Recovery, Terrain, TemporarilyBlocked, MissingProduct;
        public int Zero, Single, Pairs, PairPeriods, RepeatedPairs, Funded111, FundedUpgrade;
        public List<FirstOrderDisposition> Dispositions = new();

        internal void Add(FirstOrderDecision turn, int index, bool newIdle, bool firstPair)
        {
            Visits++;
            var line = turn.Line;
            if (line.Occupied) Busy++;
            else Idle++;
            if (newIdle) IdlePeriods++;
            if (line.Queued) Queued++;
            if (line.CompletedAssignment) CompletedAssignments++;
            if (line.ExitBlocked) FailedSpawns++;
            if (line.AwaitingDelivery) AwaitingDelivery++;
            else if (line.OccupyingOrderId != 0)
            {
                if (line.Status == WorkStatus.Paused) Paused++;
                else Active++;
            }
            var input = turn.Input;
            if (input.Candidates.Count == 2)
            {
                Pairs++;
                if (FirstPairIndex < 0) FirstPairIndex = index;
                if (firstPair) PairPeriods++;
                else RepeatedPairs++;
                if (input.Candidates[0].Funded) Funded111++;
                if (input.Candidates[1].Funded) FundedUpgrade++;
            }
            else
            {
                if (input.Candidates.Count == 1) Single++;
                else Zero++;
                // The two actions share the line restrictions. Count a visit only once.
                switch (input.Excluded[0].Exclusion)
                {
                    case FirstOrderExclusion.NoModule: NoModule++; break;
                    case FirstOrderExclusion.OtherModule: OtherModule++; break;
                    case FirstOrderExclusion.Tier: OtherTier++; break;
                    case FirstOrderExclusion.Recovery: Recovery++; break;
                    case FirstOrderExclusion.Terrain: Terrain++; break;
                    case FirstOrderExclusion.TemporarilyBlocked: TemporarilyBlocked++; break;
                    case FirstOrderExclusion.MissingProduct: MissingProduct++; break;
                }
            }

            var result = Dispositions.Find(d => d.Actual == turn.Actual && d.Choice == turn.Choice &&
                d.UnitId == turn.Command.TargetUnitId && d.Status == turn.Status &&
                d.NoCommandReason == turn.NoCommandReason && d.Rejection == turn.Rejection);
            if (result == null)
            {
                result = new FirstOrderDisposition
                {
                    Actual = turn.Actual, Choice = turn.Choice, UnitId = turn.Command.TargetUnitId,
                    Status = turn.Status, NoCommandReason = turn.NoCommandReason, Rejection = turn.Rejection
                };
                Dispositions.Add(result);
            }
            result.Count++;
            if (input.Candidates.Count == 2) result.InPairs++;
        }
    }

    [Serializable]
    public sealed class FirstOrderDisposition
    {
        public FirstOrderPolicy Actual;
        public FirstOrderChoice Choice;
        public ushort UnitId;
        public FirstOrderStatus Status;
        public FirstOrderNoCommand NoCommandReason;
        public FactoryRetoolRejection Rejection;
        public int Count, InPairs;
    }
}

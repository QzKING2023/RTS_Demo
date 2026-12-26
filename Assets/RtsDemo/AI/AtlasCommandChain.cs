using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 兵力随行军权统计，兼任能力不增加人数。
    public readonly struct AtlasTheaterSummary
    {
        public readonly byte Seat;
        public readonly uint Tick;
        public readonly int Squads, Strength, Damaged, SecondaryAirDefense, Moving;
        public readonly float SupportSeconds;

        internal AtlasTheaterSummary(AtlasSquadSnapshot snapshot, List<AtlasCommandSummary> reports) : this()
        {
            Seat = snapshot.Seat;
            Tick = snapshot.Tick;
            Squads = reports.Count;
            foreach (var report in reports)
            {
                Strength += report.Strength;
                Damaged += report.Damaged;
                SecondaryAirDefense += report.SecondaryAirDefense;
                Moving += report.Moving;
                SupportSeconds = math.max(SupportSeconds, report.SupportSeconds);
            }
        }
    }

    public readonly struct AtlasCommandSummary
    {
        public readonly (byte Seat, uint Leader, ulong Version) Key;
        public readonly TacticalRole Role;
        public readonly float2 Anchor;
        public readonly int Strength, Damaged, SecondaryAirDefense, Moving;
        public readonly float SupportSeconds;
        public readonly int2? Goal;
        public readonly (uint Commander, ulong Version)? Authority;

        internal AtlasCommandSummary(AtlasSquad squad, (uint, ulong)? authority)
        {
            Key = squad.Key;
            Role = squad.Primary;
            Anchor = squad.Anchor;
            Strength = squad.Members.Count;
            Damaged = squad.Damaged;
            SecondaryAirDefense = squad.SecondaryAirDefense;
            Moving = squad.MovingToGoal;
            SupportSeconds = squad.SupportSeconds;
            Goal = squad.Order.HasGoal ? squad.Order.GoalCell : (int2?)null;
            Authority = authority;
        }
    }

    public enum AtlasCommandLevel { Headquarters, Theater, Local }
    public enum AtlasCommandAction { Keep, Change, Cancel }
    public enum AtlasCommandResult
    {
        Kept, Changed, Cancelled, SkippedLevel, Stale, Duplicate, InvalidTarget,
        Unavailable, NoMission, Unchanged, ExecutionRejected, Partial
    }

    public readonly struct AtlasMarchAuthority
    {
        public readonly uint Tick;
        public readonly (byte Seat, uint Leader, ulong Version) Squad;
        public readonly (uint Commander, ulong Version) Owner;

        public AtlasMarchAuthority(uint tick, (byte, uint, ulong) squad, (uint, ulong) owner)
        {
            Tick = tick;
            Squad = squad;
            Owner = owner;
        }
    }

    public readonly struct AtlasMarchOrder
    {
        public readonly AtlasCommandLevel Source;
        public readonly AtlasMarchAuthority Authority;
        public readonly AtlasCommandAction Action;
        public readonly int2? Target;
        public readonly AiObjectiveKind? Objective;

        public AtlasMarchOrder(AtlasMarchAuthority authority, AtlasCommandAction action,
            int2? target = null, AiObjectiveKind? objective = null, AtlasCommandLevel source = AtlasCommandLevel.Local)
        {
            Source = source;
            Authority = authority;
            Action = action;
            Target = target;
            Objective = objective;
        }
    }

    public interface IAtlasCommandPolicy
    {
        int2 Headquarters(AtlasTheaterSummary theater);
        (uint Commander, int2 Target) Theater(int2 intent, IReadOnlyList<AtlasCommandSummary> reports,
            AtlasCommandSummary recipient);
        IReadOnlyList<AtlasMarchOrder> Local(int2 assignment, AtlasMarchAuthority authority, AtlasSquad squad);
    }

    public readonly struct AtlasCommandReceipt
    {
        public readonly int2 HeadquartersTarget, TheaterTarget;
        public readonly AtlasMarchAuthority Granted;
        public readonly (uint Commander, ulong Version)? PreviousOwner;
        public readonly AtlasMarchOrder Request;
        public readonly AtlasCommandResult Result;
        public bool Accepted => IsAccepted(Result);

        internal static bool IsAccepted(AtlasCommandResult result) =>
            result is AtlasCommandResult.Kept or AtlasCommandResult.Changed
                or AtlasCommandResult.Cancelled or AtlasCommandResult.Partial;

        public readonly IReadOnlyList<(uint Member, LandOrder Before, LandOrder After)> Execution;

        internal AtlasCommandReceipt(int2 intent, int2 target, AtlasMarchAuthority granted,
            (uint, ulong)? previous, AtlasMarchOrder request, AtlasCommandResult result,
            List<(uint, LandOrder, LandOrder)> execution)
        {
            HeadquartersTarget = intent;
            TheaterTarget = target;
            Granted = granted;
            PreviousOwner = previous;
            Request = request;
            Result = result;
            Execution = execution.AsReadOnly();
        }
    }

    internal interface IAtlasMarchObserver
    {
        void Observe(AtlasCommandReceipt receipt, IReadOnlyList<uint> applied);
    }

    // 每局每席保留一个实例，和 AtlasSquadBuilder 共用连续快照。
    public sealed class AtlasCommandChain
    {
        AtlasSquadSnapshot previous;
        Dictionary<uint, (uint Commander, ulong Version)> owners = new();

        public IReadOnlyList<AtlasCommandReceipt> Decide(DoctrineContext context,
            AtlasSquadSnapshot squads, IAtlasCommandPolicy policy)
            => Decide(context, squads, policy, null);

        internal IReadOnlyList<AtlasCommandReceipt> Decide(DoctrineContext context,
            AtlasSquadSnapshot squads, IAtlasCommandPolicy policy, IAtlasMarchObserver observer)
        {
            if (squads.Seat != context.Seat.SeatIndex || squads.Tick != context.Tick ||
                previous != null && (previous.Seat != squads.Seat || previous.Tick >= squads.Tick ||
                    squads.Revision != previous.Revision + 1))
                throw new InvalidOperationException("军令需要本席当前决策刻的连续分队快照。");

            var units = new Dictionary<uint, FriendlyUnit>();
            foreach (var unit in context.Allies)
                if (unit.Seat == squads.Seat) units.Add(unit.Id, unit);

            var groups = new List<AtlasSquad>(squads.Squads);
            foreach (var group in squads.Independent)
                if (!context.DirectColossus(group.Members[0].UnitId)) groups.Add(group);
            var reports = new List<AtlasCommandSummary>(groups.Count);
            foreach (var group in groups)
                reports.Add(new AtlasCommandSummary(group, PreviousOwner(group)));

            var intent = policy.Headquarters(new AtlasTheaterSummary(squads, reports));
            var view = reports.AsReadOnly();
            var assignments = new (uint Commander, int2 Target)[groups.Count];
            for (int i = 0; i < groups.Count; i++)
                assignments[i] = policy.Theater(intent, view, reports[i]);

            var next = new Dictionary<uint, (uint, ulong)>();
            var receipts = new List<AtlasCommandReceipt>();
            for (int i = 0; i < groups.Count; i++)
            {
                var squad = groups[i];
                var old = reports[i].Authority;
                var assignment = assignments[i];
                var owner = old.HasValue && old.Value.Commander == assignment.Commander
                    ? old.Value : (assignment.Commander, squads.Revision);
                next.Add(squad.Key.Leader, owner);
                var granted = new AtlasMarchAuthority(squads.Tick, squad.Key, owner);
                bool decided = false;
                foreach (var request in policy.Local(assignment.Target, granted, squad))
                {
                    var execution = new List<(uint, LandOrder, LandOrder)>();
                    var applied = observer != null && request.Action == AtlasCommandAction.Change
                        ? new List<uint>() : null;
                    AtlasCommandResult result;
                    if (request.Source != AtlasCommandLevel.Local)
                        result = AtlasCommandResult.SkippedLevel;
                    else if (request.Authority.Tick != granted.Tick || request.Authority.Squad != granted.Squad ||
                        request.Authority.Owner != granted.Owner)
                        result = AtlasCommandResult.Stale;
                    else if (decided)
                        result = AtlasCommandResult.Duplicate;
                    else
                    {
                        result = Execute(context, squads, units, squad, request, execution, applied);
                        decided = AtlasCommandReceipt.IsAccepted(result);
                    }
                    receipts.Add(new AtlasCommandReceipt(intent, assignment.Target, granted,
                        old, request, result, execution));
                    observer?.Observe(receipts[receipts.Count - 1], applied);
                }
            }
            previous = squads;
            owners = next;
            return receipts.AsReadOnly();
        }

        // 改令也会更新编组版本。同一批成员延续指挥权，拆并后的分队重新授权。
        internal (uint Commander, ulong Version)? PreviousOwner(AtlasSquad squad)
        {
            if (!owners.TryGetValue(squad.Key.Leader, out var owner)) return null;
            var prior = previous.ByMember[squad.Key.Leader];
            if (prior.Members.Count != squad.Members.Count) return null;
            for (int i = 0; i < squad.Members.Count; i++)
                if (squad.Members[i].Id != prior.Members[i].Id) return null;
            return owner;
        }

        static AtlasCommandResult Execute(DoctrineContext c, AtlasSquadSnapshot snapshot,
            Dictionary<uint, FriendlyUnit> units, AtlasSquad squad, AtlasMarchOrder request,
            List<(uint, LandOrder, LandOrder)> execution, List<uint> appliedMembers)
        {
            var action = request.Action;
            bool change = action == AtlasCommandAction.Change;
            var goal = request.Target.GetValueOrDefault();
            if (change != request.Target.HasValue || change != request.Objective.HasValue ||
                change && (math.any(goal < 0) || math.any(goal >= c.Map.Value.Size) ||
                    (byte)request.Objective.Value > (byte)AiObjectiveKind.Assault) ||
                !change && action != AtlasCommandAction.Keep && action != AtlasCommandAction.Cancel)
                return AtlasCommandResult.InvalidTarget;

            // 全队先核对资格，不能让排在前面的成员抢先收到一条无效命令。
            bool different = false;
            foreach (var member in squad.Members)
            {
                if (!units.TryGetValue(member.Id, out var actor) ||
                    actor.Health <= 0 || member.Work.OrderId != 0 || member.Work.WreckId != 0 ||
                    c.Manager.HasComponent<EmbarkedState>(actor.Entity) ||
                    c.Manager.HasComponent<FactoryEgress>(actor.Entity))
                    return AtlasCommandResult.Unavailable;
                var current = c.Manager.GetComponentData<LandOrder>(actor.Entity);
                if (!current.Equals(member.Order)) return AtlasCommandResult.Stale;
                if (!change && !current.HasGoal) return AtlasCommandResult.NoMission;
                bool legal = !change || c.Routes.SquadTravel(c, actor, goal, float.PositiveInfinity, out _);
                if (!snapshot.CanReceive(request.Authority.Squad, member.Id, legal))
                    return AtlasCommandResult.InvalidTarget;
                different |= !current.HasGoal || current.HasDestination || math.any(current.GoalCell != goal)
                    || current.FocusVisibleCore;
            }
            if (change && !different) return AtlasCommandResult.Unchanged;

            int applied = 0;
            foreach (var member in squad.Members)
            {
                var actor = units[member.Id];
                var before = member.Order;
                if (change)
                {
                    bool moved = c.Commands.MoveIfChanged(actor, goal, request.Objective.Value, null);
                    // MoveIfChanged 重建行军订单，不能顺带撤销另一位指挥者的地点攻击。
                    if (moved && before.AttackGround)
                    {
                        var updated = c.Manager.GetComponentData<LandOrder>(actor.Entity);
                        updated.AttackGround = true;
                        updated.GroundPosition = before.GroundPosition;
                        c.Manager.SetComponentData(actor.Entity, updated);
                    }
                    if (moved ||
                        before.HasGoal && !before.HasDestination && !before.FocusVisibleCore &&
                        math.all(before.GoalCell == goal))
                    {
                        applied++;
                        appliedMembers?.Add(actor.Id);
                    }
                }
                else if (action == AtlasCommandAction.Cancel)
                {
                    // DoctrineCommands 没有撤销入口。只撤销行军和相应的绕行记录。
                    var stopped = before;
                    stopped.HasGoal = stopped.HasDestination = stopped.FocusVisibleCore = false;
                    stopped.GoalCell = default;
                    stopped.Destination = stopped.CorePosition = default;
                    c.Manager.SetComponentData(actor.Entity, stopped);
                    c.Movement.Remove(actor.Id);
                }
                execution.Add((actor.Id, before, c.Manager.GetComponentData<LandOrder>(actor.Entity)));
            }
            if (!change) return action == AtlasCommandAction.Keep
                ? AtlasCommandResult.Kept : AtlasCommandResult.Cancelled;
            if (applied == 0) return AtlasCommandResult.ExecutionRejected;
            return applied == squad.Members.Count ? AtlasCommandResult.Changed : AtlasCommandResult.Partial;
        }
    }
}

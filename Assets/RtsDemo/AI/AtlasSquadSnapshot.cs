using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 在本席 IndexObservation 之后调用。距离使用世界单位，时间使用仿真秒。
    public readonly struct AtlasSquadInput
    {
        public readonly DoctrineContext Context;
        public readonly float MaxDiameter, MaxSeconds;

        public AtlasSquadInput(DoctrineContext context, float maxDiameter, float maxSeconds)
        {
            Context = context;
            MaxDiameter = maxDiameter;
            MaxSeconds = maxSeconds;
        }
    }

    public enum AtlasSquadExclusion
    {
        Destroyed, Construction, Embarked, LeavingFactory, Core, Factory, Structure, Immobile, Missing
    }

    public readonly struct AtlasSquadMember
    {
        public readonly uint Id;
        public readonly ushort UnitId;
        public readonly TacticalRole Primary;
        public readonly CombatDomain Domain;
        public readonly bool SecondaryAirDefense;
        public readonly float2 Position, Direction;
        public readonly float HealthFraction, SupportSeconds;
        public readonly LandOrder Order;
        public readonly WorkAssignment Work;

        internal AtlasSquadMember(FriendlyUnit unit, bool airDefense, float2 direction,
            float seconds, LandOrder order, WorkAssignment work)
        {
            Id = unit.Id;
            var identity = unit.Definition.Identity;
            UnitId = identity.UnitId;
            Primary = identity.Role;
            Domain = identity.Domain;
            SecondaryAirDefense = airDefense;
            Position = unit.Pose.Position;
            Direction = direction;
            HealthFraction = unit.Health / unit.Definition.Combat.MaxHealth;
            SupportSeconds = seconds;
            Order = order;
            Work = work;
        }

        internal bool SameTask(in AtlasSquadMember other)
        {
            var b = other.Order;
            return Work.OrderId == other.Work.OrderId && Work.WreckId == other.Work.WreckId &&
                Order.HasGoal == b.HasGoal && (!Order.HasGoal ||
                    Order.HasDestination == b.HasDestination && (Order.HasDestination
                        ? math.all(Order.Destination == b.Destination) : math.all(Order.GoalCell == b.GoalCell))) &&
                Order.AttackGround == b.AttackGround && (!Order.AttackGround ||
                    math.all(Order.GroundPosition == b.GroundPosition)) &&
                Order.FocusVisibleCore == b.FocusVisibleCore && (!Order.FocusVisibleCore ||
                    math.all(Order.CorePosition == b.CorePosition));
        }
    }

    public sealed class AtlasSquad
    {
        public readonly (byte Seat, uint Leader, ulong Version) Key;
        public readonly IReadOnlyList<AtlasSquadMember> Members;
        public readonly float2 Anchor, Direction;
        public readonly float Radius, SupportSeconds;
        public readonly int Damaged, SecondaryAirDefense, MovingToGoal;
        public TacticalRole Primary => Members[0].Primary;
        public LandOrder Order => Members[0].Order;
        public WorkAssignment Work => Members[0].Work;

        internal AtlasSquad(byte seat, ulong version, float2 anchor, List<AtlasSquadMember> members)
        {
            Key = (seat, members[0].Id, version);
            Anchor = anchor;
            Members = members.AsReadOnly();
            float2 movement = default;
            foreach (var member in members)
            {
                Radius = math.max(Radius, math.distance(anchor, member.Position));
                SupportSeconds = math.max(SupportSeconds, member.SupportSeconds);
                movement += member.Direction;
                if (member.HealthFraction < 1) Damaged++;
                if (member.SecondaryAirDefense) SecondaryAirDefense++;
                if (member.Order.HasGoal) MovingToGoal++;
            }
            Direction = math.normalizesafe(movement);
        }
    }

    public sealed class AtlasSquadSnapshot
    {
        public readonly byte Seat;
        public readonly uint Tick;
        public readonly ulong Revision;
        public readonly IReadOnlyList<AtlasSquad> Squads, Independent;
        public readonly IReadOnlyList<(uint Id, AtlasSquadExclusion Reason)> Excluded;
        public readonly IReadOnlyList<(uint OrderId, ushort UnitId, WorkStatus Status, bool ExitBlocked)> Production;
        // 每名成员一行，空的一端表示加入或离开。只保留相邻两次的编号和版本。
        public readonly IReadOnlyList<(uint Id, (uint Leader, ulong Version)? Before,
            (uint Leader, ulong Version)? After)> Changes;
        internal readonly SortedDictionary<uint, AtlasSquad> ByMember = new();

        internal AtlasSquadSnapshot(DoctrineContext c, ulong revision, List<AtlasSquad> squads,
            List<AtlasSquad> independent, SortedDictionary<uint, AtlasSquadExclusion> excluded,
            AtlasSquadSnapshot previous)
        {
            Seat = c.Seat.SeatIndex;
            Tick = c.Tick;
            Revision = revision;
            Squads = squads.AsReadOnly();
            Independent = independent.AsReadOnly();
            foreach (var squad in squads) Index(squad);
            foreach (var squad in independent) Index(squad);

            var changes = new List<(uint, (uint, ulong)?, (uint, ulong)?)>();
            var ids = new SortedSet<uint>(ByMember.Keys);
            if (previous != null) ids.UnionWith(previous.ByMember.Keys);
            foreach (var id in ids)
            {
                var before = previous?.Membership(id);
                var after = Membership(id);
                if (before != after) changes.Add((id, before, after));
                if (after == null && !excluded.ContainsKey(id)) excluded.Add(id, AtlasSquadExclusion.Missing);
            }
            Changes = changes.AsReadOnly();
            var unavailable = new List<(uint, AtlasSquadExclusion)>();
            foreach (var item in excluded) unavailable.Add((item.Key, item.Value));
            Excluded = unavailable.AsReadOnly();

            var production = new List<(uint, ushort, WorkStatus, bool)>();
            foreach (var order in c.Manager.GetBuffer<WorkOrder>(c.Match, true))
                if (order.SeatIndex == Seat && order.Kind == WorkKind.Production &&
                    order.Status is WorkStatus.Active or WorkStatus.Paused && order.DeliveredSimId == 0)
                    production.Add((order.Id, order.UnitId, order.Status, order.ExitBlocked));
            production.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            Production = production.AsReadOnly();
        }

        void Index(AtlasSquad squad)
        {
            foreach (var member in squad.Members) ByMember.Add(member.Id, squad);
        }

        (uint, ulong)? Membership(uint id) => ByMember.TryGetValue(id, out var squad)
            ? (squad.Key.Leader, squad.Key.Version) : null;

        // 调令方在当前席位的最新快照上调用，目标资格由本刻合法观察重新判定。
        public bool CanReceive((byte Seat, uint Leader, ulong Version) key, uint id, bool targetStillValid) =>
            targetStillValid && ByMember.TryGetValue(id, out var current) && current.Key == key;
    }
}

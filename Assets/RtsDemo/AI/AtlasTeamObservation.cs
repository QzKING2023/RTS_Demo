using System;
using System.Collections.Generic;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 每次决策复制本席可知的值。调用方按对局和席位保存上一帧，不跨局沿用。
    public sealed class AtlasTeamObservation : IEquatable<AtlasTeamObservation>
    {
        public enum ContactKind : byte { Padding, Anonymous, Optical, History }

        public readonly struct ContactRow
        {
            public readonly ContactKind Kind;
            public readonly uint ObservedTick;
            public readonly IntelMask Mask;
            public readonly float2 Position, Velocity;
            public readonly CombatDomain? Domain;
            public readonly (ushort UnitId, TacticalRole Role, TechTier Tier, float Health,
                float Elevation, bool Structure, bool Core, bool Shield)? Visual;

            internal ContactRow(Contact contact, uint tick)
            {
                var echo = contact.Echo;
                Mask = echo.Mask;
                Position = echo.Position;
                Velocity = echo.Velocity;
                ObservedTick = tick;
                if ((Mask & IntelMask.Optical) != 0)
                {
                    Kind = ContactKind.Optical;
                    Domain = contact.Domain;
                    Visual = (contact.Optical.Identity.UnitId, contact.Role, contact.Tier, contact.Health,
                        contact.Elevation, contact.Structure, contact.Core, contact.Shield);
                }
                else
                {
                    Kind = ContactKind.Anonymous;
                    // IntelQuery.Merge 在产生雷达或声呐信号时明确写入作战域。
                    Domain = echo.Domain;
                    Visual = null;
                }
            }

            internal static int Compare(ContactRow a, ContactRow b) =>
                (a.Position.x, a.Position.y, a.Mask, a.Velocity.x, a.Velocity.y, a.Domain, a.Visual)
                    .CompareTo((b.Position.x, b.Position.y, b.Mask, b.Velocity.x, b.Velocity.y, b.Domain, b.Visual));

            // 同一地点的同类观测优先保留最新一条。匿名信号不关联到别处的目标。
            internal (float2, CombatDomain?, ushort?) ObservationKey => (Position, Domain, Visual?.UnitId);

            internal ContactRow(ContactRow sample)
            {
                this = sample;
                Kind = ContactKind.History;
            }
        }

        public readonly uint Tick;
        public readonly byte Seat, Team;
        public readonly (float Mass, float Energy, float MassIncome, float EnergyIncome,
            float MassDemand, float EnergyDemand, bool EnergyStalled) Economy;
        public readonly int CombatCount;
        public readonly IReadOnlyList<int> RoleCounts;
        public readonly TechTier FactoryTier;
        public readonly float CellSize;
        public readonly IReadOnlyList<ContactRow> Contacts;
        public readonly int CurrentCount;
        // 矿点是公开地图的一部分，不占接触名额。null 为未知，false 为当刻确认空闲。
        public readonly IReadOnlyList<(int2 Cell, bool? Occupied)> Deposits;

        public static AtlasTeamObservation Capture(DoctrineContext context, int capacity,
            AtlasTeamObservation previous = null) => new(context, capacity, previous);

        static bool Covers(int2 cell, float cellSize, ushort type, UnitOccupancy body)
        {
            if (body.Domain == CombatDomain.Air) return false;
            var box = BuildingGrid.At(type, body.Pose.Position, cellSize);
            if (box.Side != 0) return box.Contains(cell * 3 + 1);
            var center = ((float2)cell + .5f) * cellSize;
            return math.distancesq(center, body.Pose.Position) <= body.Radius * body.Radius;
        }

        static bool? Occupancy(DoctrineContext context, int2 cell)
        {
            var observation = context.Observation;
            // 工地已实际占地，尚未开工的预留订单不算。目视到建筑时矿心本身可能仍在视野外。
            foreach (var unit in context.Allies)
            {
                var identity = unit.Definition.Identity;
                if (identity.IsStructure && Covers(cell, observation.CellSize, identity.UnitId,
                    new UnitOccupancy(unit.Definition, unit.Pose))) return true;
            }
            foreach (var contact in observation.Contacts)
                if ((contact.Echo.Mask & IntelMask.Optical) != 0 && contact.Structure &&
                    Covers(cell, observation.CellSize, contact.Optical.Identity.UnitId, contact.Occupancy)) return true;
            return observation.Influence.Visible(cell, context.Tick) ? false : (bool?)null;
        }

        AtlasTeamObservation(DoctrineContext context, int capacity, AtlasTeamObservation previous)
        {
            if (capacity < 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            Tick = context.Tick;
            Seat = context.Seat.SeatIndex;
            Team = context.Seat.TeamIndex;
            var observation = context.Observation;
            var economy = observation.Economy;
            Economy = (economy.MassStored, economy.EnergyStored, economy.MassGeneration,
                economy.EnergyGeneration, economy.MassDemand, economy.EnergyDemand, economy.EnergyStalled);
            CombatCount = observation.CombatCount;
            RoleCounts = Array.AsReadOnly((int[])observation.RoleCounts.Clone());
            FactoryTier = observation.FactoryTier;
            CellSize = observation.CellSize;

            var influence = observation.Influence;
            var deposits = new List<(int2, bool?)>();
            foreach (var cell in influence.KnownDeposits.OrderBy(p => p.y).ThenBy(p => p.x))
                deposits.Add((cell, Occupancy(context, cell)));
            Deposits = deposits.AsReadOnly();

            // 先投影再排序，截取时也只依据合法字段，避免实体遍历顺序影响输入。
            var rows = new ContactRow[capacity];
            var current = observation.Contacts.ConvertAll(contact => new ContactRow(contact, Tick));
            current.Sort(ContactRow.Compare);
            CurrentCount = current.Count;
            int count = Math.Min(capacity, CurrentCount);
            current.CopyTo(0, rows, 0, count);
            // 保留最近的观测样本，不推断匿名目标身份，也不外推位置。
            if (count < capacity && previous != null && previous.Seat == Seat && previous.Team == Team && previous.Tick < Tick)
            {
                var covered = new HashSet<(float2, CombatDomain?, ushort?)>(current.Select(row => row.ObservationKey));
                foreach (var sample in previous.Contacts)
                {
                    if (count == capacity || sample.Kind == ContactKind.Padding) break;
                    if (!covered.Add(sample.ObservationKey)) continue;
                    rows[count++] = new ContactRow(sample);
                }
            }
            Contacts = Array.AsReadOnly(rows);
        }

        public bool Equals(AtlasTeamObservation other) =>
            other != null && Tick == other.Tick && Seat == other.Seat && Team == other.Team &&
            Economy.Equals(other.Economy) && CombatCount == other.CombatCount && FactoryTier == other.FactoryTier &&
            CellSize.Equals(other.CellSize) && CurrentCount == other.CurrentCount &&
            RoleCounts.SequenceEqual(other.RoleCounts) && Deposits.SequenceEqual(other.Deposits) &&
            Contacts.SequenceEqual(other.Contacts);

        public override bool Equals(object obj) => Equals(obj as AtlasTeamObservation);
        public override int GetHashCode() => (Seat, Team, Tick, CurrentCount, Economy).GetHashCode();
    }
}

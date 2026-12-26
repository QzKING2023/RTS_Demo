using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public static class AtlasSquadBuilder
    {
        // 同一对局、同一席位连续传回上次结果。首次传 null。
        public static AtlasSquadSnapshot Build(in AtlasSquadInput input, AtlasSquadSnapshot previous)
        {
            var c = input.Context;
            byte seat = c.Seat.SeatIndex;
            if (previous?.Seat != seat) previous = null;
            ulong revision = (previous?.Revision ?? 0) + 1;
            var excluded = new SortedDictionary<uint, AtlasSquadExclusion>();
            var actors = new List<FriendlyUnit>();
            var passengers = new List<uint>();
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != seat) continue;
                if (AtlasIntelBoundary.TryInspectContainer(c.Manager, unit.Entity, c.Seat.TeamIndex,
                    out _, out _, passengers))
                    foreach (uint id in passengers) excluded[id] = AtlasSquadExclusion.Embarked;
                var reason = Exclusion(c, unit);
                if (reason.HasValue) excluded[unit.Id] = reason.Value;
                else actors.Add(unit);
            }
            actors.Sort((a, b) => a.Id.CompareTo(b.Id));

            var ordinary = new List<AtlasSquad>();
            var independent = new List<AtlasSquad>();
            var groups = new List<(int Profile, int2 Cell, List<AtlasSquadMember> Members)>();
            float diameterSquared = input.MaxDiameter * input.MaxDiameter;
            foreach (var unit in actors)
            {
                var def = unit.Definition;
                var order = c.Manager.GetComponentData<LandOrder>(unit.Entity);
                var work = c.Manager.HasComponent<WorkAssignment>(unit.Entity) ? c.Assignment(unit) : default;
                var direction = Movement(previous, unit);
                bool secondary = HasAirDefense(c, def);
                AtlasSquadMember Member(float seconds) => new(unit, secondary, direction, seconds, order, work);
                var candidate = Member(0);
                if (def.Identity.Tier == TechTier.Experimental)
                {
                    independent.Add(Finish(seat, revision, unit.Pose.Position, new() { candidate }, previous));
                    continue;
                }

                int profile = c.Profiles[def.Identity.CatalogIndex].ForPose(unit.Pose);
                bool joined = false;
                foreach (var group in groups)
                {
                    var leader = group.Members[0];
                    if (group.Profile != profile || leader.Domain != candidate.Domain ||
                        leader.Primary != candidate.Primary || !leader.SameTask(candidate) ||
                        !WithinDiameter(group.Members, candidate.Position, diameterSquared)) continue;
                    if (!c.Routes.SquadTravel(c, unit, group.Cell, input.MaxSeconds, out float seconds)) continue;
                    group.Members.Add(Member(seconds));
                    joined = true;
                    break;
                }
                if (joined) continue;

                // 格心不可达时保留原地单车，不让其他成员向不可用的格心集合。
                int2 cell = c.Cell(candidate.Position);
                if (c.Routes.SquadTravel(c, unit, cell, input.MaxSeconds, out float arrival))
                    groups.Add((profile, cell, new List<AtlasSquadMember> { Member(arrival) }));
                else ordinary.Add(Finish(seat, revision, candidate.Position, new() { candidate }, previous));
            }
            foreach (var group in groups)
                ordinary.Add(Finish(seat, revision, c.Center(group.Cell), group.Members, previous));
            ordinary.Sort((a, b) => a.Key.Leader.CompareTo(b.Key.Leader));
            return new AtlasSquadSnapshot(c, revision, ordinary, independent, excluded, previous);
        }

        static AtlasSquadExclusion? Exclusion(DoctrineContext c, FriendlyUnit unit)
        {
            if (unit.Health <= 0) return AtlasSquadExclusion.Destroyed;
            if (unit.IsSite) return AtlasSquadExclusion.Construction;
            var id = unit.Definition.Identity;
            if (id.IsCommandCore) return AtlasSquadExclusion.Core;
            if (id.IsUniversalFactory) return AtlasSquadExclusion.Factory;
            if (id.IsStructure) return AtlasSquadExclusion.Structure;
            if (c.Manager.HasComponent<EmbarkedState>(unit.Entity)) return AtlasSquadExclusion.Embarked;
            if (c.Manager.HasComponent<FactoryEgress>(unit.Entity)) return AtlasSquadExclusion.LeavingFactory;
            if (unit.Definition.Combat.MoveSpeed <= 0) return AtlasSquadExclusion.Immobile;
            return null;
        }

        static bool WithinDiameter(List<AtlasSquadMember> members, float2 position, float limitSquared)
        {
            foreach (var member in members)
                if (math.distancesq(member.Position, position) > limitSquared) return false;
            return true;
        }

        // 仅记独立对空炮位的能力，不把它加到兵力总数，也不把主炮自卫算作兼任。
        static bool HasAirDefense(DoctrineContext c, UnitDefinitionBlob def)
        {
            if (def.Identity.Role == TacticalRole.AAInterceptor) return false;
            for (int i = 1; ; i++)
            {
                var mount = c.Catalog.Value.GetAdditionalWeapon(def, i);
                if (mount.Mode == WeaponMode.None) return false;
                if ((mount.TargetDomains & CombatDomainMask.Air) != 0) return true;
            }
        }

        static float2 Movement(AtlasSquadSnapshot previous, FriendlyUnit unit)
        {
            if (previous != null && previous.ByMember.TryGetValue(unit.Id, out var squad))
                foreach (var member in squad.Members)
                    if (member.Id == unit.Id) return math.normalizesafe(unit.Pose.Position - member.Position);
            return default;
        }

        static AtlasSquad Finish(byte seat, ulong revision, float2 anchor, List<AtlasSquadMember> members,
            AtlasSquadSnapshot previous)
        {
            if (previous != null && previous.ByMember.TryGetValue(members[0].Id, out var old) &&
                old.Members.Count == members.Count)
            {
                bool same = true;
                for (int i = 0; i < members.Count; i++)
                {
                    var a = old.Members[i];
                    var b = members[i];
                    if (a.Id == b.Id && a.UnitId == b.UnitId && a.Domain == b.Domain && a.SameTask(b)) continue;
                    same = false;
                    break;
                }
                if (same) revision = old.Key.Version;
            }
            return new AtlasSquad(seat, revision, anchor, members);
        }
    }

    internal sealed partial class TerrainRoutes
    {
        // 复用正式通行图和逐边代价。连通分量只作预筛，实际路径还要避开本席已知建筑。
        internal bool SquadTravel(DoctrineContext c, FriendlyUnit actor, int2 goal, float limit, out float seconds)
        {
            seconds = 0;
            var def = actor.Definition;
            if (!CanReach(c, actor, goal) || !c.Free(def, c.Center(goal), structuresOnly: true)) return false;
            var start = c.Cell(actor.Pose.Position);
            int profile = c.Profiles[def.Identity.CatalogIndex].ForPose(actor.Pose);
            var departure = Departure(c, actor, profile, Index(start));
            float distance = 0;
            if (departure.Allowed)
            {
                var center = c.Center(start);
                if (!DomainMovement.Sweep(ref map.Value, def, actor.Pose, center,
                    actor.Pose.HeadingRadians).Allowed) return false;
                distance = math.distance(actor.Pose.Position, center);
            }
            if (math.any(start != goal))
            {
                if (!Travel(c, actor, (cell, _) => math.all(cell == goal), out _, null,
                    (from, to) => def.Identity.Domain == CombatDomain.Air || c.CanCross(def, from, to)))
                    return false;
                distance += distances[Index(goal)] * map.Value.CellSize /
                    (departure.Timed ? TraversalCell.FlatCost : 1);
            }
            else if (!departure.Allowed) return false;
            seconds = distance / def.Combat.MoveSpeed;
            return seconds <= limit;
        }
    }
}

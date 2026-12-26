using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 锚点和半径都用地图格表示，战区取各圆的并集。编号 0 留给总指挥直属力量。
    public sealed class AtlasTheaterRegion
    {
        public readonly uint Id;
        public readonly int2 Target;
        public readonly IReadOnlyList<(int2 Cell, float Radius)> Anchors;

        public AtlasTheaterRegion(uint id, int2 target, params (int2 Cell, float Radius)[] anchors)
        {
            Id = id;
            Target = target;
            Anchors = Array.AsReadOnly(anchors.ToArray());
        }

        public bool Covers(int2 cell) => Anchors.Any(a =>
            math.distancesq((float2)a.Cell, (float2)cell) <= a.Radius * a.Radius);
    }

    public sealed class AtlasTheaterView
    {
        public readonly ulong Version;
        public readonly int2 Intent;
        public readonly IReadOnlyList<(AtlasTheaterRegion Region, AtlasTheaterSummary Forces)> Regions;
        public readonly AtlasTheaterSummary Reserve;
        public readonly IReadOnlyDictionary<uint, int> FireSquads;

        internal AtlasTheaterView(ulong version, int2 intent, AtlasSquadSnapshot squads,
            IReadOnlyList<AtlasTheaterRegion> regions, Dictionary<uint, List<AtlasCommandSummary>> groups,
            IEnumerable<AtlasSupportOffer> fire)
        {
            Version = version;
            Intent = intent;
            Regions = Array.AsReadOnly(regions.Select(r =>
                (r, new AtlasTheaterSummary(squads, groups[r.Id]))).ToArray());
            Reserve = new AtlasTheaterSummary(squads, groups[0]);
            var counts = groups.Keys.ToDictionary(id => id, _ => 0);
            foreach (var grant in fire) counts[grant.Owner.Commander]++;
            FireSquads = new System.Collections.ObjectModel.ReadOnlyDictionary<uint, int>(counts);
        }
    }

    // Regions 为 null 时沿用范围，空列表表示全部撤销。范围和总指挥意图共用版本。
    public readonly struct AtlasTheaterPlan
    {
        public readonly ulong ExpectedVersion;
        public readonly int2 Intent;
        public readonly IReadOnlyList<AtlasTheaterRegion> Regions;

        public AtlasTheaterPlan(ulong expectedVersion, int2 intent,
            IReadOnlyList<AtlasTheaterRegion> regions = null)
        {
            ExpectedVersion = expectedVersion;
            Intent = intent;
            Regions = regions;
        }
    }

    public interface IAtlasTheaterPolicy
    {
        AtlasTheaterPlan Headquarters(AtlasTeamObservation team, AtlasTheaterView before);

        // 仅直属预备队和撤销战区的原属分队选择去向。拆分时由原战区逐队指定继任者。
        uint Continue(uint source, AtlasCommandSummary recipient, IReadOnlyList<AtlasTheaterRegion> regions);
        int2 Theater(AtlasTheaterRegion region, IReadOnlyList<AtlasCommandSummary> reports,
            AtlasCommandSummary recipient);
        IReadOnlyList<AtlasMarchOrder> Local(int2 assignment, AtlasMarchAuthority authority, AtlasSquad squad);
    }

    public sealed class AtlasTheaterFrame
    {
        public readonly AtlasTeamObservation Team;
        public readonly AtlasTheaterView Before, After;
        public readonly AtlasTheaterPlan Request;
        public readonly AtlasCommandResult Result;
        public readonly IReadOnlyList<AtlasCommandReceipt> Receipts;
        public readonly AtlasReinforcementFrame Reinforcement;
        public readonly IReadOnlyList<(AtlasCommandSummary Before, AtlasMarchAuthority Granted)> Assignments;

        internal AtlasTheaterFrame(AtlasTeamObservation team, AtlasTheaterView before, AtlasTheaterView after,
            AtlasTheaterPlan request, AtlasCommandResult result, IReadOnlyList<AtlasCommandReceipt> receipts,
            List<(AtlasCommandSummary, AtlasMarchAuthority)> assignments, AtlasReinforcement reinforcement)
        {
            Team = team;
            Before = before;
            After = after;
            Request = request;
            Result = result;
            Receipts = receipts;
            Assignments = assignments.AsReadOnly();
            Reinforcement = new AtlasReinforcementFrame(reinforcement);
        }
    }

    // 每席一份，战区版本与行军权版本独立。改界不重签行军权。
    public sealed class AtlasTheaterMap
    {
        readonly AtlasCommandChain chain = new();
        readonly HashSet<uint> retired = new();
        IReadOnlyList<AtlasTheaterRegion> regions = Array.Empty<AtlasTheaterRegion>();
        Dictionary<uint, AtlasSupportOffer> fire = new();
        AtlasTeamObservation previousTeam;
        ulong version;
        int2 intent;

        public AtlasTheaterFrame Decide(DoctrineContext context, AtlasSquadSnapshot squads, IAtlasTheaterPolicy policy)
            => Decide(context, squads, policy, null);

        public AtlasTheaterFrame Decide(DoctrineContext context, AtlasSquadSnapshot squads,
            IAtlasTheaterPolicy policy, IAtlasReinforcementPolicy reinforcement)
        {
            var support = new AtlasReinforcement(context, squads, reinforcement);
            var turn = new Turn(this, context, squads, policy, support);
            var receipts = chain.Decide(context, squads, turn, policy as IAtlasMarchObserver);
            if (!turn.Rejected) support.ExecuteFire(receipts);
            foreach (var region in regions)
                if (!turn.Groups.ContainsKey(region.Id)) retired.Add(region.Id);
            regions = turn.Regions;
            version = turn.After.Version;
            intent = turn.Intent;
            previousTeam = turn.Team;
            fire = support.Fire;
            return new AtlasTheaterFrame(turn.Team, turn.Before, turn.After, turn.Request, turn.Result,
                receipts, turn.Assignments, support);
        }

        sealed class Turn : IAtlasCommandPolicy
        {
            readonly AtlasTheaterMap map;
            readonly DoctrineContext context;
            readonly AtlasSquadSnapshot squads;
            readonly IAtlasTheaterPolicy policy;
            readonly AtlasReinforcement support;
            readonly Dictionary<uint, uint> destinations = new();
            readonly Dictionary<uint, AtlasCommandSummary> originals = new();
            public readonly List<(AtlasCommandSummary Before, AtlasMarchAuthority Granted)> Assignments = new();
            public Dictionary<uint, List<AtlasCommandSummary>> Groups;
            public IReadOnlyList<AtlasTheaterRegion> Regions;
            public AtlasTeamObservation Team;
            public AtlasTheaterView Before, After;
            public AtlasTheaterPlan Request;
            public AtlasCommandResult Result;
            public int2 Intent;
            public bool Rejected => Result == AtlasCommandResult.Stale || Result == AtlasCommandResult.InvalidTarget;

            public Turn(AtlasTheaterMap map, DoctrineContext context, AtlasSquadSnapshot squads,
                IAtlasTheaterPolicy policy, AtlasReinforcement support)
            {
                this.map = map;
                this.context = context;
                this.squads = squads;
                this.policy = policy;
                this.support = support;
            }

            static Dictionary<uint, List<AtlasCommandSummary>> EmptyGroups(IEnumerable<AtlasTheaterRegion> regions)
            {
                var groups = regions.ToDictionary(r => r.Id, _ => new List<AtlasCommandSummary>());
                groups.Add(0, new List<AtlasCommandSummary>());
                return groups;
            }

            AtlasCommandResult Validate()
            {
                if (Request.ExpectedVersion != map.version) return AtlasCommandResult.Stale;
                bool Outside(int2 cell) => math.any(cell < 0) || math.any(cell >= context.Map.Value.Size);
                if (Outside(Request.Intent)) return AtlasCommandResult.InvalidTarget;
                if (Request.Regions == null)
                    return math.all(Request.Intent == map.intent) ? AtlasCommandResult.Kept : AtlasCommandResult.Changed;
                var ids = new HashSet<uint> { 0 };
                foreach (var region in Request.Regions)
                {
                    if (region == null) return AtlasCommandResult.InvalidTarget;
                    if (map.retired.Contains(region.Id)) return AtlasCommandResult.Stale;
                    if (!ids.Add(region.Id) || Outside(region.Target) || region.Anchors.Count == 0 ||
                        region.Anchors.Any(a => Outside(a.Cell) || !math.isfinite(a.Radius) || a.Radius <= 0))
                        return AtlasCommandResult.InvalidTarget;
                }
                return AtlasCommandResult.Changed;
            }

            public int2 Headquarters(AtlasTheaterSummary total)
            {
                // 当前接触优先，沿用本席已见的最大容量，空位只从上次合法观察补入历史。
                int capacity = Math.Max(context.Observation.Contacts.Count, map.previousTeam?.Contacts.Count ?? 0);
                Team = AtlasTeamObservation.Capture(context, capacity, map.previousTeam);
                var reports = squads.Squads.Concat(squads.Independent)
                    .Where(s => !context.DirectColossus(s.Members[0].UnitId))
                    .Select(s => new AtlasCommandSummary(s, map.chain.PreviousOwner(s))).ToArray();
                var prior = EmptyGroups(map.regions);
                foreach (var report in reports) prior[report.Authority?.Commander ?? 0].Add(report);
                var retained = reports.Where(r => r.Authority.HasValue && map.fire.ContainsKey(r.Key.Leader))
                    .Select(r => map.fire[r.Key.Leader]);
                Before = new AtlasTheaterView(map.version, map.intent, squads, map.regions, prior, retained);
                var plan = policy.Headquarters(Team, Before);
                Request = new AtlasTheaterPlan(plan.ExpectedVersion, plan.Intent,
                    plan.Regions == null ? null : Array.AsReadOnly(plan.Regions.ToArray()));
                Result = Validate();
                if (!Rejected)
                {
                    Regions = Request.Regions ?? map.regions;
                    Groups = EmptyGroups(Regions);
                    foreach (var report in reports)
                    {
                        uint source = report.Authority?.Commander ?? 0;
                        uint next = source != 0 && Groups.ContainsKey(source)
                            ? source : policy.Continue(source, report, Regions);
                        if (!Groups.TryGetValue(next, out var group))
                        {
                            Result = AtlasCommandResult.InvalidTarget;
                            break;
                        }
                        destinations.Add(report.Key.Leader, next);
                        group.Add(report);
                    }
                }
                if (Rejected)
                {
                    Regions = map.regions;
                    Groups = prior;
                    foreach (var report in reports) destinations[report.Key.Leader] = report.Authority?.Commander ?? 0;
                    support.AssignFire(reports, map.fire, destinations, Groups);
                    After = Before;
                    return Intent = map.intent;
                }
                support.AssignFire(reports, map.fire, destinations, Groups);
                AtlasTheaterView Current() => new(Result == AtlasCommandResult.Changed ? squads.Revision : map.version,
                    Request.Intent, squads, Regions, Groups, support.Fire.Values);
                var initial = Current();
                support.Allocate(initial, destinations, Groups);
                After = support.Decisions.Count == 0 ? initial : Current();
                return Intent = Request.Intent;
            }

            public (uint Commander, int2 Target) Theater(int2 intent, IReadOnlyList<AtlasCommandSummary> reports,
                AtlasCommandSummary recipient)
            {
                originals.Add(recipient.Key.Leader, recipient);
                uint id = Rejected ? (recipient.Authority?.Commander ?? 0) : destinations[recipient.Key.Leader];
                if (Rejected) return (id, recipient.Goal ?? intent);
                if (id == 0) return (id, intent);
                var region = Regions.First(r => r.Id == id);
                return (id, policy.Theater(region, Groups[id].AsReadOnly(), recipient));
            }

            public IReadOnlyList<AtlasMarchOrder> Local(int2 assignment, AtlasMarchAuthority authority, AtlasSquad squad)
            {
                Assignments.Add((originals[authority.Squad.Leader], authority));
                if (!Rejected)
                    return policy.Local(assignment, authority, squad);
                return squad.Order.HasGoal
                    ? new[] { new AtlasMarchOrder(authority, AtlasCommandAction.Keep) }
                    : Array.Empty<AtlasMarchOrder>();
            }
        }
    }
}

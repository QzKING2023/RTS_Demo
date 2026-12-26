using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using RtsDemo.Simulation;
using Unity.Mathematics;
using MissionTable = System.Collections.Generic.Dictionary<uint,
    System.Collections.Generic.Dictionary<uint, (ulong Version, Unity.Mathematics.int2 Goal)>>;

namespace RtsDemo.AI
{
    // 每局每席一份。战区完成调配后才询问基层，全部行军仍由同一条军令链受理。
    public sealed class AtlasTaskForce
    {
        readonly AtlasTheaterMap map = new();
        Dictionary<uint, AtlasTaskForceLeg> active = new();
        MissionTable missions = new();

        public AtlasTaskForceFrame Decide(DoctrineContext context, AtlasSquadSnapshot squads,
            IAtlasTaskForcePolicy policy, IAtlasReinforcementPolicy reinforcement)
        {
            // 先剔除阵亡和已另领行军令的成员，再向基层展示仍有人执行的任务。
            var prior = new Dictionary<uint, AtlasTaskForceLeg>();
            foreach (var squad in squads.Squads.Concat(squads.Independent))
                foreach (var member in squad.Members)
                    if (active.TryGetValue(member.Id, out var leg) && member.Order.HasGoal &&
                        math.all(member.Order.GoalCell == leg.ExecutedGoal))
                        prior.Add(member.Id, leg);
            // 同刻先处理战损，再受理改令。两次目标变化各用一个版本。
            ulong revision = squads.Revision * 2;
            var live = Summarize(prior.Values, missions, revision - 1);
            var turn = new Turn(policy, context.Map.Value.Size, prior, live);
            var theater = map.Decide(context, squads, turn, reinforcement);
            var marches = theater.Receipts.ToDictionary(r => r.Granted.Squad.Leader);
            var next = new Dictionary<uint, AtlasTaskForceLeg>();
            var legs = new List<AtlasTaskForceReceipt>();
            foreach (var (_, granted) in theater.Assignments)
            {
                uint leader = granted.Squad.Leader;
                var squad = squads.ByMember[leader];
                var before = Shared(squad, granted, prior);
                turn.Plans.TryGetValue(leader, out var plan);
                AtlasCommandReceipt? march = marches.TryGetValue(leader, out var receipt) ? receipt : null;
                var result = turn.Rejections.TryGetValue(leader, out var failure)
                    ? failure : march?.Result ?? AtlasCommandResult.NoMission;
                var members = new List<(uint, AtlasTaskForceLeg, AtlasTaskForceLeg, LandOrder)>();
                foreach (var member in squad.Members)
                {
                    prior.TryGetValue(member.Id, out var old);
                    var after = old != null && old.Intent.Authority.Owner == granted.Owner ? old : null;
                    if (!turn.Actual.TryGetValue(member.Id, out var actual)) actual = member.Order;
                    if (result == AtlasCommandResult.Cancelled) after = null;
                    // Unchanged 已经通过整队权限、成员状态和通行检查，行军链不会重复写入。
                    if (result == AtlasCommandResult.Unchanged || turn.Applied.Contains(member.Id))
                    {
                        var accepted = plan.Value;
                        bool joining = after == null || after.Id != accepted.Id;
                        ulong version = (joining || result == AtlasCommandResult.Unchanged) &&
                            live.TryGetValue(granted.Owner.Commander, out var group) &&
                            group.TryGetValue(accepted.Id, out var mission) && math.all(mission.Goal == accepted.Goal)
                            ? mission.Version : revision;
                        after = new AtlasTaskForceLeg(accepted, version, member.Domain, actual.GoalCell);
                    }
                    if (after != null) next.Add(member.Id, after);
                    members.Add((member.Id, old, after, actual));
                }
                legs.Add(new AtlasTaskForceReceipt(granted, plan, result, march, before,
                    Shared(squad, granted, next), members));
            }
            active = next;
            missions = Summarize(next.Values, live, revision);
            return new AtlasTaskForceFrame(theater, legs);
        }

        // 只有全队在本次授权下执行同一任务，才提供整队的摘要。混合结果逐员查阅。
        static AtlasTaskForceLeg Shared(AtlasSquad squad, AtlasMarchAuthority granted,
            Dictionary<uint, AtlasTaskForceLeg> records)
        {
            AtlasTaskForceLeg common = null;
            foreach (var member in squad.Members)
            {
                if (!records.TryGetValue(member.Id, out var leg) || leg.Intent.Authority.Owner != granted.Owner ||
                    common != null && (common.Id != leg.Id || common.Version != leg.Version ||
                        math.any(common.ExecutedGoal != leg.ExecutedGoal))) return null;
                common = leg;
            }
            return common;
        }

        static MissionTable Summarize(IEnumerable<AtlasTaskForceLeg> records, MissionTable previous, ulong revision)
        {
            var current = new MissionTable();
            foreach (var leg in records)
            {
                uint commander = leg.Intent.Authority.Owner.Commander;
                if (!current.TryGetValue(commander, out var group))
                    current.Add(commander, group = new Dictionary<uint, (ulong, int2)>());
                if (!group.TryGetValue(leg.Id, out var latest) || leg.Version > latest.Version)
                    group[leg.Id] = (leg.Version, leg.Goal);
            }
            // 最新一队撤销或阵亡，余队的真实目标接续为新版，不能复活已过期的版本。
            foreach (var pair in previous)
                if (current.TryGetValue(pair.Key, out var group))
                    foreach (var entry in pair.Value)
                        if (group.TryGetValue(entry.Key, out var live) && live.Version < entry.Value.Version)
                            group[entry.Key] = (math.all(live.Goal == entry.Value.Goal)
                                ? entry.Value.Version : revision, live.Goal);
            return current;
        }

        sealed class Turn : IAtlasTheaterPolicy, IAtlasMarchObserver
        {
            readonly IAtlasTaskForcePolicy policy;
            readonly int2 size;
            readonly Dictionary<uint, AtlasTaskForceLeg> prior;
            readonly MissionTable live;
            readonly Dictionary<(uint Commander, uint Id), int2> goals = new();
            readonly Dictionary<uint, IReadOnlyDictionary<uint, (ulong Version, int2 Goal)>> views = new();
            public readonly Dictionary<uint, AtlasTaskForcePlan?> Plans = new();
            public readonly Dictionary<uint, AtlasCommandResult> Rejections = new();
            public readonly HashSet<uint> Applied = new();
            public readonly Dictionary<uint, LandOrder> Actual = new();

            public Turn(IAtlasTaskForcePolicy policy, int2 size, Dictionary<uint, AtlasTaskForceLeg> prior,
                MissionTable live)
            {
                this.policy = policy;
                this.size = size;
                this.prior = prior;
                this.live = live;
            }

            public AtlasTheaterPlan Headquarters(AtlasTeamObservation team, AtlasTheaterView before) =>
                policy.Headquarters(team, before);

            public uint Continue(uint source, AtlasCommandSummary recipient, IReadOnlyList<AtlasTheaterRegion> regions)
                => policy.Continue(source, recipient, regions);

            public int2 Theater(AtlasTheaterRegion region, IReadOnlyList<AtlasCommandSummary> direct,
                AtlasCommandSummary recipient) => policy.Theater(region, direct, recipient);

            public void Observe(AtlasCommandReceipt receipt, IReadOnlyList<uint> applied)
            {
                foreach (var execution in receipt.Execution) Actual.Add(execution.Member, execution.After);
                if (receipt.Result is not (AtlasCommandResult.Changed or AtlasCommandResult.Partial
                    or AtlasCommandResult.Unchanged)) return;
                var plan = Plans[receipt.Granted.Squad.Leader].Value;
                goals[(receipt.Granted.Owner.Commander, plan.Id)] = plan.Goal;
                Applied.UnionWith(applied);
            }

            public IReadOnlyList<AtlasMarchOrder> Local(int2 assignment, AtlasMarchAuthority authority, AtlasSquad squad)
            {
                uint commander = authority.Owner.Commander;
                uint leader = authority.Squad.Leader;
                var before = Shared(squad, authority, prior);
                if (!views.TryGetValue(commander, out var view))
                {
                    live.TryGetValue(commander, out var group);
                    view = new ReadOnlyDictionary<uint, (ulong, int2)>(group ?? new Dictionary<uint, (ulong, int2)>());
                    views.Add(commander, view);
                }

                var request = policy.Local(assignment, authority, squad, before, view);
                if (!request.HasValue)
                    return squad.Order.HasGoal
                        ? new[] { new AtlasMarchOrder(authority, AtlasCommandAction.Keep) }
                        : Array.Empty<AtlasMarchOrder>();

                Plans.Add(leader, request);
                var plan = request.Value;
                view.TryGetValue(plan.Id, out var mission);
                if (plan.ExpectedVersion != mission.Version)
                    Rejections.Add(leader, AtlasCommandResult.Stale);
                else if (plan.Order.Action != AtlasCommandAction.Change)
                {
                    if (before == null || before.Id != plan.Id ||
                        math.any(before.Goal != plan.Goal) && !(plan.Order.Action == AtlasCommandAction.Cancel &&
                            math.all(mission.Goal == plan.Goal)))
                        Rejections.Add(leader, AtlasCommandResult.NoMission);
                }
                else if (math.any(plan.Goal < 0) || math.any(plan.Goal >= size) ||
                    goals.TryGetValue((commander, plan.Id), out var goal) && math.any(goal != plan.Goal))
                    Rejections.Add(leader, AtlasCommandResult.InvalidTarget);
                return Rejections.ContainsKey(leader) ? Array.Empty<AtlasMarchOrder>() : new[] { plan.Order };
            }
        }
    }
}

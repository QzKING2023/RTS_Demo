using System.Collections.Generic;
using System.Linq;
using RtsDemo.Simulation;
using Unity.Mathematics;
using static RtsDemo.AI.AtlasTransportResult;
using static RtsDemo.Simulation.AtlasContainerRules;

namespace RtsDemo.AI
{
    // 每局每席一个实例。行军由集群受理，装卸由仿真裁定。
    public sealed class AtlasTransportMission
    {
        readonly AtlasTaskForce force = new();
        readonly SortedDictionary<uint, AtlasTransportProgress> active = new();

        sealed class Flight
        {
            public FriendlyUnit Unit;
            public AtlasTransportState State;
            public readonly List<uint> Cabin = new(), Queue = new();
            public int Free;
        }

        public AtlasTransportMissionFrame Decide(DoctrineContext context, AtlasSquadSnapshot squads,
            IAtlasTransportMissionPolicy policy)
        {
            var frame = force.Decide(context, squads, policy, policy as IAtlasReinforcementPolicy);
            var units = context.Allies.Where(u => u.Seat == squads.Seat && u.Health > 0).ToDictionary(u => u.Id);
            var flights = new Dictionary<uint, Flight>();
            var claimed = new HashSet<uint>();
            var busy = new HashSet<uint>();
            foreach (var command in context.Manager.GetBuffer<AtlasTransportCommand>(context.Match, true))
            {
                if (command.SeatIndex != squads.Seat) continue;
                busy.Add(command.TransportSimId);
                if (command.Kind == AtlasTransportCommandKind.Load) claimed.Add(command.PassengerSimId);
            }
            foreach (var unit in units.Values)
            {
                if (!IsAirTransport(unit.Definition.Identity.UnitId)) continue;
                var flight = new Flight { Unit = unit };
                byte team = context.Seat.TeamIndex;
                if (!AtlasIntelBoundary.TryInspectContainer(context.Manager, unit.Entity, team,
                        out int capacity, out int used, flight.Cabin) ||
                    !AtlasIntelBoundary.TryInspectTransportState(context.Manager, unit.Entity, team,
                        out flight.State, flight.Queue)) continue;
                flight.Free = capacity - used;
                flights.Add(unit.Id, flight);
                claimed.UnionWith(flight.Cabin);
                if (flight.State.Mode == AtlasTransportMode.Load) claimed.UnionWith(flight.Queue);
            }

            var rejected = new List<(AtlasTransportPlan, AtlasCommandResult)>();
            var observed = new List<AtlasTransportProgress>(active.Count);
            foreach (var prior in active.Values)
            {
                flights.TryGetValue(prior.Transport, out var host);
                observed.Add(Observe(prior, host, squads));
            }

            // 本轮可立即重新指派已落地或预约失败的乘员，原任务的结果留在观察记录里。
            active.Clear();
            foreach (var item in observed)
                if (item.Aboard || item.Result == Accepted)
                    active.Add(item.Passenger, item);
            if (frame.Theater.Result is AtlasCommandResult.Kept or AtlasCommandResult.Changed)
                Issue(context, squads, policy, frame, units, flights, busy, claimed, observed, rejected);

            var result = active.Values.Concat(observed.Where(p => !active.ContainsKey(p.Passenger)))
                .OrderBy(p => p.Passenger).ToList();
            return new AtlasTransportMissionFrame(frame, observed.AsReadOnly(), result, rejected);
        }

        void Issue(DoctrineContext context, AtlasSquadSnapshot squads, IAtlasTransportMissionPolicy policy,
            AtlasTaskForceFrame frame, Dictionary<uint, FriendlyUnit> units, Dictionary<uint, Flight> flights,
            HashSet<uint> busy, HashSet<uint> claimed, IReadOnlyList<AtlasTransportProgress> observed,
            List<(AtlasTransportPlan, AtlasCommandResult)> rejected)
        {
            var legs = frame.Legs.ToDictionary(l => l.Granted.Squad.Leader);
            foreach (var group in frame.Legs.GroupBy(l => l.Granted.Owner.Commander))
            {
                var direct = group.Select(l => (l.Granted, squads.ByMember[l.Granted.Squad.Leader])).ToList().AsReadOnly();
                foreach (var (grant, squad) in direct)
                {
                    if (!IsAirTransport(squad.Members[0].UnitId)) continue;
                    var hosts = squad.Members.Select(m => m.Id).ToHashSet();
                    var progress = observed.Where(p => hosts.Contains(p.Transport)).ToList().AsReadOnly();
                    var request = policy.Transport(grant, squad, direct, progress);
                    if (!request.HasValue) continue;
                    var plan = request.Value;
                    if (!plan.Flight.Equals(grant))
                    {
                        rejected.Add((plan, AtlasCommandResult.Stale));
                        continue;
                    }
                    if (!math.all(math.isfinite(plan.Target)) || math.any(plan.Target < 0) ||
                        math.any(plan.Target >= (float2)context.Map.Value.Size * context.Map.Value.CellSize))
                    {
                        rejected.Add((plan, AtlasCommandResult.InvalidTarget));
                        continue;
                    }
                    var leg = legs[grant.Squad.Leader];
                    if (leg.Request.HasValue)
                    {
                        rejected.Add((plan, AtlasCommandResult.Duplicate));
                        continue;
                    }
                    var available = squad.Members.Where(m => flights.ContainsKey(m.Id) && !busy.Contains(m.Id))
                        .Select(m => flights[m.Id]).ToList();
                    if (plan.Pickup.HasValue)
                    {
                        var pickup = plan.Pickup.Value;
                        if (!legs.TryGetValue(pickup.Squad.Leader, out var source) ||
                            !pickup.Equals(source.Granted) || pickup.Owner.Commander != group.Key)
                            rejected.Add((plan, AtlasCommandResult.Stale));
                        else if (source.Request.HasValue)
                            rejected.Add((plan, AtlasCommandResult.Duplicate));
                        else if (!Load(context, plan, source, available, units, claimed))
                            rejected.Add((plan, AtlasCommandResult.Unavailable));
                    }
                    else if (!Unload(context, plan, available))
                        rejected.Add((plan, AtlasCommandResult.NoMission));
                }
            }
        }

        static AtlasTransportProgress Observe(AtlasTransportProgress prior, Flight host, AtlasSquadSnapshot squads)
        {
            var order = prior.Current;
            // 两次决策之间可能已经走完卸载。只有重新进入本席可编组名单才算存活落地。
            bool aboard = host != null && host.Cabin.Contains(prior.Passenger);
            if (!order.Pickup.HasValue && prior.Aboard && !aboard &&
                prior.Result is Submitted or Accepted or Blocked && squads.ByMember.ContainsKey(prior.Passenger))
                return prior.Update(order, Landed, false);
            if (host == null) return prior.Update(order, Interrupted, false);
            bool loading = order.Pickup.HasValue;
            var mode = loading ? AtlasTransportMode.Load : AtlasTransportMode.Unload;
            // 仿真将全零装载点解释为运输机当前位置，卸载点始终按实际坐标处理。
            bool queued = host.State.Mode == mode && host.Queue.Contains(prior.Passenger) &&
                (loading && math.all(order.Target == 0) ||
                    math.distancesq(host.State.TargetPosition, order.Target) <= 1e-6f);
            AtlasTransportResult result;
            if (loading && aboard)
                result = Embarked;
            else if (queued && loading != aboard)
                result = !loading && host.State.BlockedUnloadTicks > 0 ? Blocked : Accepted;
            else
                result = prior.Result == Submitted ? Rejected : Interrupted;
            return prior.Update(order, result, aboard);
        }

        // 与仿真的 OrderPoint 和 MovingAway 一致，交接圈以运输机当前位置为准。
        static bool MovingAway(DoctrineContext context, LandOrder order, float2 position, FriendlyUnit plane)
        {
            if (!order.HasGoal) return false;
            var goal = order.HasDestination && math.all(context.Cell(order.Destination) == order.GoalCell)
                ? order.Destination : context.Center(order.GoalCell);
            float radius = HandoverRadiusOf(plane.Definition.Identity.UnitId);
            return math.distancesq(goal, position) > 1e-6f &&
                math.distancesq(goal, plane.Pose.Position) > radius * radius;
        }

        bool Load(DoctrineContext context, AtlasTransportPlan plan, AtlasTaskForceReceipt source,
            List<Flight> available, Dictionary<uint, FriendlyUnit> units, HashSet<uint> claimed)
        {
            var started = new HashSet<uint>();
            foreach (var member in source.Members)
            {
                if (claimed.Contains(member.Member) || active.ContainsKey(member.Member) ||
                    !units.TryGetValue(member.Member, out var unit)) continue;
                int weight = SlotWeightOf(unit.Definition.Identity.Tier);
                foreach (var host in available)
                {
                    var plane = host.Unit;
                    // 当前分队已经筛掉出厂中和在舱成员。这里只分配完整且装得下的乘员。
                    if (host.State.Mode != AtlasTransportMode.Idle || host.Free < weight ||
                        MovingAway(context, member.Actual, unit.Pose.Position, plane) ||
                        !CanEmbarkTransport(plane.Definition.Identity, plane.Seat, unit.Definition.Identity,
                            unit.Seat, unit.Health > 0, unit.IsSite, false, false)) continue;
                    bool append = started.Contains(plane.Id);
                    if (!Submit(context, plane, plan, unit.Id, append)) continue;
                    started.Add(plane.Id);
                    claimed.Add(unit.Id);
                    host.Free -= weight;
                    active.Add(unit.Id, new AtlasTransportProgress(plane.Id, unit.Id, plan, plan,
                        member.After, Submitted, false));
                    break;
                }
            }
            return started.Count != 0;
        }

        bool Unload(DoctrineContext context, AtlasTransportPlan plan, List<Flight> available)
        {
            bool submitted = false;
            foreach (var host in available)
            {
                // 原地维持同一批卸载，不重开舱门计时。
                if (host.State.Mode == AtlasTransportMode.Unload &&
                    math.distancesq(host.State.TargetPosition, plan.Target) <= 1e-6f &&
                    host.Queue.Any(id => active.TryGetValue(id, out var prior) &&
                        prior.Load.Mission == plan.Mission && prior.Result is Accepted or Blocked))
                {
                    submitted = true;
                    continue;
                }
                bool append = false;
                foreach (uint id in host.Cabin)
                {
                    if (!active.TryGetValue(id, out var cargo) || cargo.Transport != host.Unit.Id ||
                        cargo.Load.Mission != plan.Mission) continue;
                    if (!Submit(context, host.Unit, plan, id, append)) continue;
                    active[id] = cargo.Update(plan, Submitted, true);
                    append = submitted = true;
                }
            }
            return submitted;
        }

        static bool Submit(DoctrineContext context, FriendlyUnit plane, AtlasTransportPlan plan,
            uint passenger, bool append)
        {
            int before = context.Manager.GetBuffer<AtlasTransportCommand>(context.Match, true).Length;
            context.Commands.RequestTransport(plane,
                plan.Pickup.HasValue ? AtlasTransportCommandKind.Load : AtlasTransportCommandKind.Unload,
                plan.Target, passenger, allowRelocate: false, append: append);
            return context.Manager.GetBuffer<AtlasTransportCommand>(context.Match, true).Length > before;
        }
    }
}

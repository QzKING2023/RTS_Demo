using System.Collections.Generic;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum AtlasCarrierMissionStage
    {
        Submitted, Queued, Landing, Docked, AwaitingLaunch, Launching, Released, Interrupted, Rejected
    }

    public interface IAtlasCarrierMissionPolicy : IAtlasTaskForcePolicy
    {
        IReadOnlyList<(uint Aircraft, uint Carrier)> RequestDock(
            IReadOnlyList<AtlasSquadMember> aircraft,
            IReadOnlyList<(uint Carrier, float2 Position, int Capacity, int Occupied, int Reserved)> decks,
            IReadOnlyList<(uint Aircraft, uint Carrier, AtlasCarrierMissionStage Stage)> observed);
    }

    public sealed class AtlasCarrierMissionFrame
    {
        public readonly AtlasTaskForceFrame TaskForce;
        // 先列本刻观测，再逐条列策略申请的结果。拒绝重复申请不会撤销已经受理的进场。
        public readonly IReadOnlyList<(uint Aircraft, uint Carrier, AtlasCarrierMissionStage Stage)> Returns;

        internal AtlasCarrierMissionFrame(AtlasTaskForceFrame taskForce,
            List<(uint, uint, AtlasCarrierMissionStage)> returns)
        {
            TaskForce = taskForce;
            Returns = returns.AsReadOnly();
        }
    }

    // 每局每席一份。只跟踪两次决策之间的交接，泊位和维修由仿真独占管理。
    public sealed class AtlasCarrierMission
    {
        readonly AtlasTaskForce force = new();
        Dictionary<uint, (uint Carrier, AtlasCarrierMissionStage Stage)> previous = new();
        AtlasSquadSnapshot marching;

        public AtlasCarrierMissionFrame Decide(DoctrineContext context, AtlasSquadSnapshot squads,
            IAtlasCarrierMissionPolicy policy)
        {
            var manager = context.Manager;
            byte seat = context.Seat.SeatIndex, team = context.Seat.TeamIndex;
            var own = context.Allies.Where(u => u.Seat == seat).ToDictionary(u => u.Id);
            var carriers = new Dictionary<uint, FriendlyUnit>();
            var decks = new List<(uint, float2, int, int, int)>();
            var queue = new List<uint>();
            var launches = new List<uint>();
            var manifest = new List<uint>();
            var current = new Dictionary<uint, (uint Carrier, AtlasCarrierMissionStage Stage)>();
            foreach (var host in own.Values.Where(u => AtlasContainerRules.IsAircraftCarrier(u.Definition.Identity.UnitId))
                         .OrderBy(u => u.Id))
            {
                if (host.Health <= 0 || host.IsSite || manager.HasComponent<FactoryEgress>(host.Entity) ||
                    !AtlasIntelBoundary.TryInspectCarrierState(manager, host.Entity, team, out var state, queue, launches) ||
                    !AtlasIntelBoundary.TryInspectContainer(manager, host.Entity, team, out int capacity,
                        out int occupied, manifest)) continue;

                carriers.Add(host.Id, host);
                decks.Add((host.Id, host.Pose.Position, capacity, occupied, state.ReservedWeight));
                foreach (uint id in queue)
                    current.Add(id, (host.Id, state.Phase == AtlasCarrierPhase.Landing &&
                        state.ActiveAircraftSimId == id ? AtlasCarrierMissionStage.Landing : AtlasCarrierMissionStage.Queued));
                foreach (uint id in manifest)
                    current.Add(id, (host.Id, state.Phase == AtlasCarrierPhase.Launching && state.ActiveAircraftSimId == id
                        ? AtlasCarrierMissionStage.Launching : launches.Contains(id)
                            ? AtlasCarrierMissionStage.AwaitingLaunch : AtlasCarrierMissionStage.Docked));
            }

            var returns = new List<(uint Aircraft, uint Carrier, AtlasCarrierMissionStage Stage)>();
            foreach (var (id, mission) in current)
                returns.Add((id, mission.Carrier, mission.Stage));
            foreach (var (id, prior) in previous)
            {
                if (current.ContainsKey(id)) continue;
                bool aboard = prior.Stage is AtlasCarrierMissionStage.Docked or AtlasCarrierMissionStage.AwaitingLaunch
                    or AtlasCarrierMissionStage.Launching;
                var result = aboard && squads.ByMember.ContainsKey(id) ? AtlasCarrierMissionStage.Released :
                    prior.Stage == AtlasCarrierMissionStage.Submitted ? AtlasCarrierMissionStage.Rejected :
                    AtlasCarrierMissionStage.Interrupted;
                returns.Add((id, prior.Carrier, result));
            }

            // 已受理的飞机退出普通指挥链。刚提交的申请尚不能证明队列或泊位已发生变化。
            var available = MarchingSquads(context, squads, current.Keys.ToHashSet());
            var aircraft = available.Squads.Concat(available.Independent).SelectMany(s => s.Members)
                .Where(m => m.Domain == CombatDomain.Air && m.HealthFraction < 1 &&
                    !AtlasContainerRules.IsAirTransport(m.UnitId)).ToList();
            var requests = policy.RequestDock(aircraft.AsReadOnly(), decks.AsReadOnly(), returns.ToArray()).ToArray();
            var frame = force.Decide(context, available, policy, policy as IAtlasReinforcementPolicy);
            var pending = new HashSet<uint>();
            foreach (var command in manager.GetBuffer<AtlasCarrierCommand>(context.Match, true))
                if (command.SeatIndex == seat && command.Kind == AtlasCarrierCommandKind.RequestDock)
                    pending.Add(command.AircraftSimId);

            foreach (var (id, carrier) in requests)
            {
                if (!available.ByMember.ContainsKey(id) || !own.TryGetValue(id, out var plane) ||
                    !carriers.TryGetValue(carrier, out var host) ||
                    !AtlasContainerRules.CanDockCarrier(host.Definition.Identity, host.Seat, plane.Definition.Identity,
                        plane.Seat, plane.Health > 0, plane.IsSite, manager.HasComponent<FactoryEgress>(plane.Entity),
                        manager.HasComponent<EmbarkedState>(plane.Entity), true, plane.Health, plane.Definition.Combat.MaxHealth) ||
                    !pending.Add(id))
                {
                    returns.Add((id, carrier, AtlasCarrierMissionStage.Rejected));
                    continue;
                }
                context.Commands.RequestCarrierDock(host, id);
                current.Add(id, (carrier, AtlasCarrierMissionStage.Submitted));
                returns.Add((id, carrier, AtlasCarrierMissionStage.Submitted));
            }
            previous = current;
            marching = available;
            return new AtlasCarrierMissionFrame(frame, returns);
        }

        AtlasSquadSnapshot MarchingSquads(DoctrineContext context, AtlasSquadSnapshot squads, HashSet<uint> busy)
        {
            if (!busy.Any(squads.ByMember.ContainsKey)) return squads;
            List<AtlasSquad> Filter(IReadOnlyList<AtlasSquad> source)
            {
                var result = new List<AtlasSquad>();
                foreach (var squad in source)
                {
                    var members = squad.Members.Where(m => !busy.Contains(m.Id)).ToList();
                    if (members.Count == 0) continue;
                    // 保留原集结点，成员的支援时间仍相对于该点。拆队后重新授予指挥权。
                    result.Add(members.Count == squad.Members.Count ? squad :
                        new AtlasSquad(squads.Seat, squads.Revision, squad.Anchor, members));
                }
                return result;
            }

            var excluded = new SortedDictionary<uint, AtlasSquadExclusion>();
            foreach (var (id, reason) in squads.Excluded) excluded.Add(id, reason);
            return new AtlasSquadSnapshot(context, squads.Revision, Filter(squads.Squads),
                Filter(squads.Independent), excluded, marching);
        }
    }
}

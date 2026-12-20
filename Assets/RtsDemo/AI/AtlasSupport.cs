using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 每队每局一份。队友只收到明确发布的请求，不向其他席位传递预算、生产计划或命令队列。
    internal sealed partial class AtlasSupport
    {
        internal const int Version = 1;
        readonly List<AtlasDispatch> pending = new();
        readonly List<Request> requests = new();
        int nextId;

        sealed class Request
        {
            internal AtlasSupportEvent Call;
            internal AtlasTacticalObservation Threat;
            internal uint SiteId;
            internal readonly AtlasSupportRoutes Routes = new();
            internal readonly Dictionary<byte, AtlasTacticalReason> Replies = new();
            internal AtlasTacticalReason End;
            internal readonly List<Commitment> Members = new();
        }

        sealed class Commitment
        {
            internal AtlasSupportEvent Accepted;
            internal bool Left, Present;
        }

        internal void Publish(AtlasDispatch d)
        {
            pending.Add(d);
            var c = d.Context;
            foreach (var site in c.Allies)
            {
                if (site.Seat != c.Seat.SeatIndex || !site.Definition.Identity.IsCommandCore) continue;
                foreach (var target in d.Contacts)
                {
                    if ((target.Mask & IntelMask.Optical) == 0 || target.Health <= 0 ||
                        !c.Catalog.Value.TryGetById(target.UnitId, out var enemy) ||
                        !LandCombatSystem.IsCandidate(enemy, site.Definition, 0, target.Mask) ||
                        math.distance(target.Position, site.Pose.Position) > enemy.Weapon.Range + 5 * enemy.Combat.MoveSpeed)
                        continue;
                    var current = requests.Find(r => r.SiteId == site.Id);
                    if (current != null)
                    {
                        current.Threat = target;
                        current.Call.ObservedTick = target.ObservedTick;
                        break;
                    }
                    var call = new AtlasSupportEvent
                    {
                        Team = c.Seat.TeamIndex, Requester = site.Seat, Seat = site.Seat, RequestId = ++nextId,
                        Tick = c.Tick, OpenedTick = c.Tick, ObservedTick = target.ObservedTick, PositionTick = c.Tick - 1,
                        ExpiresTick = c.Tick + 45 * MatchState.TickRate, Needed = 1, Ordinal = -1,
                        Kind = AtlasSupportKind.Core, Phase = AtlasSupportPhase.Requested,
                        Reason = AtlasTacticalReason.HomeThreat, Role = TacticalRole.DirectFrontline,
                        Site = site.Pose.Position, Position = site.Pose.Position, Goal = c.Cell(site.Pose.Position)
                    };
                    requests.Add(new Request { Call = call, Threat = target, SiteId = site.Id });
                    Record(c, call, target);
                    break;
                }
            }
        }

        internal void Resolve()
        {
            if (pending.Count == 0) return;
            var c = pending[0].Context;
            foreach (var request in requests)
            {
                var issuer = pending.Find(d => d.Context.Seat.SeatIndex == request.Call.Requester);
                if (issuer != null && request.Threat.Tick != c.Tick) request.End = AtlasTacticalReason.NoThreat;
                foreach (var member in request.Members)
                {
                    var owner = pending.Find(d => d.Context.Seat.SeatIndex == member.Accepted.Seat);
                    if (owner != null) Continue(owner, request, member);
                }
                if (request.End == AtlasTacticalReason.None) continue;
                var end = request.Call;
                end.Phase = AtlasSupportPhase.Closed;
                end.Reason = request.End;
                end.Tick = c.Tick;
                Record(issuer.Context, end, default);
            }
            requests.RemoveAll(r => r.End != AtlasTacticalReason.None);
            foreach (var d in pending)
            {
                foreach (var request in requests)
                    if (request.Call.Requester != d.Context.Seat.SeatIndex &&
                        request.Members.Count < request.Call.Needed) Assign(d, request);
                AtlasDispatch.Complete(d);
            }
            pending.Clear();
        }

        static bool AtSite(DoctrineContext c, AtlasSupportEvent row) =>
            math.distance(row.Position, row.Site) <= AtlasSupportRoutes.Radius * c.Map.Value.CellSize;

        static void Continue(AtlasDispatch d, Request request, Commitment member)
        {
            var c = d.Context;
            var row = member.Accepted;
            var unit = d.Members.Find(u => u.Id == row.Actor);
            if (unit.Id == 0) return;
            row.Tick = c.Tick;
            row.ObservedTick = request.Call.ObservedTick;
            row.Position = unit.Pose.Position;
            row.PositionTick = c.Tick - 1;
            row.Ordinal = -1;
            if (!member.Present)
            {
                bool there = AtSite(c, row);
                if (!member.Left && (there || math.distance(row.Position, row.Origin) >= c.Map.Value.CellSize))
                {
                    member.Left = true;
                    row.Phase = AtlasSupportPhase.Departed;
                    Record(c, row, default);
                }
                if (there)
                {
                    member.Present = true;
                    row.Phase = AtlasSupportPhase.Arrived;
                    Record(c, row, default);
                }
            }
            if (request.End != AtlasTacticalReason.None)
            {
                row.Phase = AtlasSupportPhase.Released;
                row.Reason = request.End;
                Record(c, row, default);
                return;
            }
            if (!request.Routes.Estimate(c, unit, row.Site, out var goal, out float seconds)) return;
            if (AtSite(c, row) && math.distance(unit.Pose.Position, request.Threat.Position) > unit.Definition.Weapon.Range)
                goal = DoctrinePlanning.ReachableGoal(c, unit, request.Call.Goal);
            d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Support, AtlasTacticalReason.Ready, goal,
                request.Threat, destination: c.Center(goal), wave: row.RequestId, travelSeconds: seconds));
        }

        static void Assign(AtlasDispatch d, Request request)
        {
            var c = d.Context;
            var call = request.Call;
            if (!c.Catalog.Value.TryGetById(request.Threat.UnitId, out var enemy)) return;
            call.Tick = c.Tick;
            call.PositionTick = c.Tick - 1;
            call.Seat = c.Seat.SeatIndex;
            var candidates = d.Members.FindAll(d.Available);
            call.Retained = math.min(1, candidates.Count);
            call.Available = candidates.Count - call.Retained;
            var choices = new List<(FriendlyUnit Unit, AtlasTacticalOption Option)>();
            var refusal = candidates.Count == 0 ? AtlasTacticalReason.InsufficientSupport : AtlasTacticalReason.Incompatible;
            foreach (var unit in candidates)
            {
                var goal = c.Cell(unit.Pose.Position);
                float seconds = 0;
                var reason = !LandCombatSystem.IsCandidate(unit.Definition, enemy, 0, request.Threat.Mask)
                    ? AtlasTacticalReason.Incompatible
                    : call.Available == 0 ? AtlasTacticalReason.InsufficientSupport
                    : !request.Routes.Estimate(c, unit, call.Site, out goal, out seconds) ? AtlasTacticalReason.Unreachable
                    : c.Tick + math.ceil(seconds * MatchState.TickRate) >= call.ExpiresTick ? AtlasTacticalReason.TooLate
                    : AtlasTacticalReason.Ready;
                var choice = d.Offer(unit, AtlasTacticalTask.Support, reason, goal, request.Threat,
                    destination: c.Center(goal), eligible: reason == AtlasTacticalReason.Ready, wave: call.RequestId,
                    travelSeconds: seconds);
                if (choice.Eligible) choices.Add((unit, choice));
                else if (refusal == AtlasTacticalReason.Incompatible || reason == AtlasTacticalReason.TooLate)
                    refusal = reason;
            }
            if (choices.Count == 0)
            {
                if (!request.Replies.TryGetValue(call.Seat, out var previous) || previous != refusal)
                {
                    request.Replies[call.Seat] = call.Reason = refusal;
                    call.Phase = AtlasSupportPhase.Declined;
                    Record(c, call, request.Threat);
                }
                return;
            }
            choices.Sort((a, b) => (a.Option.TravelSeconds, a.Unit.Id).CompareTo((b.Option.TravelSeconds, b.Unit.Id)));
            var (actor, option) = choices[0];
            if (!d.Assign(actor, option)) return;
            request.Replies.Remove(call.Seat);
            call.Actor = actor.Id;
            call.Phase = AtlasSupportPhase.Accepted;
            call.Reason = option.Reason;
            call.Ordinal = option.Ordinal;
            call.Goal = option.Goal;
            call.Origin = call.Position = actor.Pose.Position;
            call.TravelSeconds = option.TravelSeconds;
            call.EstimatedTick = c.Tick + (uint)math.ceil(call.TravelSeconds * MatchState.TickRate);
            Record(c, call, request.Threat);
            bool present = AtSite(c, call);
            request.Members.Add(new Commitment { Accepted = call, Present = present });
            if (present)
            {
                call.Phase = AtlasSupportPhase.OnSite;
                Record(c, call, request.Threat);
            }
        }

        static void Record(DoctrineContext c, AtlasSupportEvent row, AtlasTacticalObservation threat)
        {
            if (c.Manager.HasBuffer<AtlasSupportEvent>(c.Match))
                c.Manager.GetBuffer<AtlasSupportEvent>(c.Match).Add(row);
            c.Commands.Emit(AiEventKind.Support, row.Actor, pos: row.Position, task: new AtlasTacticalOption
            {
                Task = AtlasTacticalTask.Support, Reason = row.Reason, Observation = threat,
                Route = (int)row.Phase, Wave = row.RequestId
            });
        }
    }
}

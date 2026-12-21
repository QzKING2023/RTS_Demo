using System.Collections.Generic;
using System.IO;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    internal sealed partial class AlliedReplay
    {
        sealed class Member
        {
            public AtlasSupportEvent Accepted;
            public uint Departed, Arrived, OnSite, Ordered;
            public uint PositionTick;
            public float2 Position;
        }

        readonly Dictionary<(byte Team, int Id), AtlasSupportEvent> open = new();
        readonly Dictionary<(byte Team, int Id), AtlasSupportEvent> closed = new();
        readonly Dictionary<uint, Member> serving = new();
        readonly Dictionary<uint, AtlasTacticalDecision> duty = new();
        readonly Dictionary<(byte Seat, int Number), AtlasTacticalOption> offers = new();
        readonly Dictionary<(byte Seat, int Number), int> offerPositions = new();
        readonly int[] retainedBySeat = new int[byte.MaxValue + 1];
        bool countedRetained;
        readonly Dictionary<(byte Seat, int Request), int> availableByRequest = new();
        readonly HashSet<uint> ordered = new();
        readonly HashSet<uint> assaultMembers = new();
        readonly int[] nextRequest = new int[2];
        readonly Dictionary<uint, AiDoctrineEvent> movement = new();
        StreamWriter support, options, routes, intel, positions;

        void OpenTactics()
        {
            support = files.Table("support", "tick,team,requester,seat,id,parent,kind,phase,reason,role,needed,available,retained,n,opened,seen,expires,est,actor,pt,sx,sy,x,y,ox,oy,gx,gy,seconds,previous_owner");
            options = files.Table("options", "tick,seat,n,actor,task,reason,eligible,wave,route,seconds,gx,gy,precise,dx,dy,observed,mask,history,ix,iy,vx,vy,unit,hp,height,mine,mx,my,focus");
            routes = files.Table("routes", "tick,seat,actor,wave,task,reason,x,y,gx,gy,ux,uy,observed,ix,iy,seconds,route,written,eligible,n,goal,precise,dx,dy,old,ox,oy,oldPrecise,odx,ody,focus,fx,fy,oldFocus,ofx,ofy");
            intel = files.Table("intel", "tick,seat,when,mask,unit,x,y,vx,vy,hp");
            positions = files.Table("supportPositions", "tick,team,id,seat,actor,accepted,x,y,fromOrigin,fromSite,inside,alive");
        }

        static bool RecordManeuver(AtlasTacticalReason reason) => reason is
            AtlasTacticalReason.DivertTraffic or AtlasTacticalReason.ReinforceFront or AtlasTacticalReason.SearchSurvivors or
            AtlasTacticalReason.PatrolCore or AtlasTacticalReason.CoreInRange or
            AtlasTacticalReason.PursueStronghold or AtlasTacticalReason.LastSeen or
            AtlasTacticalReason.ColossusAdvance or AtlasTacticalReason.EscortColossus or AtlasTacticalReason.AwaitEscort;

        bool OnAssault(in AtlasTacticalOption choice) =>
            choice.FocusVisibleCore ||
            choice.Reason is (AtlasTacticalReason.EscortColossus or AtlasTacticalReason.PursueStronghold) ||
            choice.Wave > 0 && choice.Task is (AtlasTacticalTask.Advance or AtlasTacticalTask.Regroup) ||
            choice.Task == AtlasTacticalTask.Investigate && choice.Observation.UnitId != 0 &&
                catalog.Value.TryGetById(choice.Observation.UnitId, out var target) && target.Identity.IsCommandCore;

        void Tactics(uint tick)
        {
            foreach (var a in Rows<AtlasTacticalObservation>())
                if (!a.History && (a.Mask & IntelMask.Optical) != 0)
                    intel.WriteLine(Csv($"{tick},{a.Seat},{a.ObservedTick},{(byte)a.Mask},{a.UnitId},{a.Position.x:R},{a.Position.y:R},{a.Velocity.x:R},{a.Velocity.y:R},{a.Health:R}"));
            if (reference) offers.Clear();
            else offerPositions.Clear();
            availableByRequest.Clear();
            ordered.Clear();
            // 先按实际领令者圈定范围，再保存这些人当刻的全部候选。上一轮的成员
            // 首次改派也要留痕，才能对照失联、回防或解除集火前后的指令。
            var decisions = Rows<AtlasTacticalDecision>();
            assaultMembers.Clear();
            foreach (var d in decisions)
            {
                if (OnAssault(d.Choice) || d.Previous.FocusVisibleCore ||
                    duty.TryGetValue(d.Actor, out var previous) && OnAssault(previous.Choice) ||
                    roster.TryGetValue(d.Actor, out var actor) && actor.Type.UnitId == AtlasColossusRoute.Product)
                    assaultMembers.Add(d.Actor);
            }
            // 序号只在席位内唯一，也不必等于存储下标。只在本次只读采样期间按下标取回完整候选。
            var candidates = Rows<AtlasTacticalOption>();
            int position = 0;
            foreach (var o in candidates)
            {
                if (o.Tick != tick || !(reference ? offers.TryAdd((o.Seat, o.Ordinal), o)
                                                 : offerPositions.TryAdd((o.Seat, o.Ordinal), position)))
                    throw new InvalidDataException($"第 {tick} 刻席位 {o.Seat} 的候选序号 {o.Ordinal} 重复或时间错误。");
                position++;
                // 在处理本轮撤回和改派之前计数。同一成员续派旧任务，不能算作给旧防区增派的人选。
                if (o.Task == AtlasTacticalTask.Support && o.Eligible &&
                    (!serving.TryGetValue(o.Actor, out var current) || current.Accepted.RequestId != o.Wave))
                {
                    var key = (o.Seat, o.Wave);
                    availableByRequest.TryGetValue(key, out int available);
                    availableByRequest[key] = available + 1;
                }
                // 全部候选参与逐刻比较。分流、接应和残局搜索也能按序号查回当时的选择。
                if (o.Task != AtlasTacticalTask.Support && o.Task != AtlasTacticalTask.ScoutRoute &&
                    !RecordManeuver(o.Reason) && !o.FocusVisibleCore && !assaultMembers.Contains(o.Actor)) continue;
                var a = o.Observation;
                options.WriteLine(Csv($"{tick},{o.Seat},{o.Ordinal},{o.Actor},{o.Task},{o.Reason},{o.Eligible},{o.Wave},{o.Route},{o.TravelSeconds:R},{o.Goal.x},{o.Goal.y},{o.HasDestination},{o.Destination.x:R},{o.Destination.y:R},{a.ObservedTick},{(byte)a.Mask},{a.History},{a.Position.x:R},{a.Position.y:R},{a.Velocity.x:R},{a.Velocity.y:R},{a.UnitId},{a.Health:R},{a.Elevation:R},{o.HasMine},{o.Mine.x},{o.Mine.y},{o.FocusVisibleCore}"));
            }
            var calls = Rows<AtlasSupportEvent>();
            countedRetained = false;
            foreach (var e in calls)
                if (e.Reason != AtlasTacticalReason.MatchFinished) Support(tick, e);
            var feed = Rows<AiDoctrineEvent>();
            movement.Clear();
            int count = 0;
            for (int i = emitted; i < feed.Length; i++)
            {
                var e = feed[i];
                if (e.EventKind == AiEventKind.ObjectiveAssigned && e.Task == AtlasTacticalTask.Support)
                    movement.Add(e.ActorSimId, e);
                if (e.EventKind != AiEventKind.Support) continue;
                if (count >= calls.Length) throw new InvalidDataException($"第 {tick} 刻出现了没有对应请求记录的观战事件。");
                var call = calls[count++];
                var summary = e.Support;
                if (e.Tick != tick || e.SeatIndex != call.Seat || e.TeamIndex != call.Team ||
                    e.Wave != call.RequestId || e.Route != (int)call.Phase || e.ActorSimId != call.Actor ||
                    summary.Kind != call.Kind || summary.PreviousOwner != call.PreviousOwner ||
                    summary.ParentId != call.ParentId || summary.Needed != call.Needed ||
                    summary.Available != call.Available || summary.Retained != call.Retained ||
                    summary.ExpiresTick != call.ExpiresTick || summary.EstimatedTick != call.EstimatedTick ||
                    e.Reason != call.Reason || e.Role != call.Role || !e.Position.Equals(call.Position) ||
                    !e.TargetCell.Equals((int2)math.floor(call.Site / size)) || e.ObservedTick != call.ObservedTick)
                    throw new InvalidDataException($"第 {tick} 刻队伍 {call.Team} 请求 {call.RequestId} 的观战事件与支援记录不符。");
            }
            if (count != calls.Length) throw new InvalidDataException($"第 {tick} 刻缺少支援观战事件。");
            foreach (var d in decisions)
            {
                var c = d.Choice;
                if (d.Tick != tick || !ordered.Add(d.Actor) || !TryOffer(d.Seat, c.Ordinal, out var o) ||
                    !o.Eligible || o.Actor != d.Actor || !o.Equals(c) || !roster.TryGetValue(d.Actor, out var unit) ||
                    unit.Seat != d.Seat || d.Written == d.Previous.Equals(d.Command) ||
                    manager.HasComponent<LandOrder>(unit.Entity) && !manager.GetComponentData<LandOrder>(unit.Entity).Equals(d.Command))
                    throw new InvalidDataException($"第 {tick} 刻成员 {d.Actor} 的命令与席位 {d.Seat} 的候选 {c.Ordinal} 或实际下令不符。");

                if (d.Reason == AtlasTacticalReason.PursueStronghold &&
                    (d.Task != AtlasTacticalTask.Advance || c.Observation.History ||
                     c.Observation.Seat != d.Seat || c.Observation.ObservedTick != tick - 1 ||
                     (c.Observation.Mask & IntelMask.Optical) == 0 || c.Observation.Health <= 0 ||
                     math.lengthsq(c.Observation.Velocity) > .0001f ||
                     !catalog.Value.TryGetById(c.Observation.UnitId, out var site) ||
                     !(site.Identity.IsCommandCore || site.Identity.IsUniversalFactory)))
                    throw new InvalidDataException($"第 {tick} 刻成员 {d.Actor} 追击的据点没有当前目视依据。");
                if (d.Command.FocusVisibleCore != c.FocusVisibleCore ||
                    d.Reason == AtlasTacticalReason.PatrolCore && !c.FocusVisibleCore ||
                    d.Command.FocusVisibleCore && (d.Task != AtlasTacticalTask.Advance ||
                        c.Observation.History || c.Observation.ObservedTick != tick - 1 || c.Observation.Seat != d.Seat ||
                        !catalog.Value.TryGetById(c.Observation.UnitId, out var core) || !core.Identity.IsCommandCore ||
                        (c.Observation.Mask & IntelMask.Optical) == 0 || !d.Command.CorePosition.Equals(c.Observation.Position)))
                    throw new InvalidDataException($"第 {tick} 刻成员 {d.Actor} 的集火命令与当前目视不符。");
                bool assigned = serving.TryGetValue(d.Actor, out var member);
                if (assigned != (d.Task == AtlasTacticalTask.Support) ||
                    assigned && (c.Wave != member.Accepted.RequestId || d.Seat != member.Accepted.Seat))
                    throw new InvalidDataException($"第 {tick} 刻成员 {d.Actor} 的支援命令与承诺不符。");
                if (assigned)
                {
                    var e = member.Accepted;
                    bool submitted = movement.TryGetValue(d.Actor, out var command);
                    if (d.Written != submitted || submitted && (command.SeatIndex != d.Seat ||
                        command.TeamIndex != e.Team || command.Wave != c.Wave || !command.TargetCell.Equals(d.Command.GoalCell)))
                        throw new InvalidDataException($"第 {tick} 刻成员 {d.Actor} 的观战移动指令与实际目标格不符。");
                    movement.Remove(d.Actor);
                    if (e.Tick == tick && (e.Ordinal != c.Ordinal || !e.Position.Equals(d.Position) ||
                        !e.Goal.Equals(c.Goal) || e.TravelSeconds != c.TravelSeconds))
                        throw new InvalidDataException($"第 {tick} 刻成员 {d.Actor} 的支援候选与承诺不符。");
                    member.Ordered = tick;
                }
                duty[d.Actor] = d;
                activityBySeat[d.Seat].Assign(d);
                var goal = d.Command.GoalCell;
                candidate.WriteLine(Csv($"order,{tick},{d.Seat},{d.Actor},{d.Task},{d.Reason},{c.Wave},{d.Position.x:R},{d.Position.y:R},{goal.x},{goal.y}"));
                if (!assaultMembers.Contains(d.Actor) &&
                    (d.Task == AtlasTacticalTask.Hold || d.Task == AtlasTacticalTask.Patrol && !RecordManeuver(d.Reason))) continue;
                var old = d.Previous;
                routes.WriteLine(Csv($"{tick},{d.Seat},{d.Actor},{c.Wave},{d.Task},{d.Reason},{d.Position.x:R},{d.Position.y:R},{goal.x},{goal.y},{c.Goal.x},{c.Goal.y},{c.Observation.ObservedTick},{c.Observation.Position.x:R},{c.Observation.Position.y:R},{c.TravelSeconds:R},{c.Route},{d.Written},{c.Eligible},{c.Ordinal},{d.Command.HasGoal},{d.Command.HasDestination},{d.Command.Destination.x:R},{d.Command.Destination.y:R},{old.HasGoal},{old.GoalCell.x},{old.GoalCell.y},{old.HasDestination},{old.Destination.x:R},{old.Destination.y:R},{d.Command.FocusVisibleCore},{d.Command.CorePosition.x:R},{d.Command.CorePosition.y:R},{old.FocusVisibleCore},{old.CorePosition.x:R},{old.CorePosition.y:R}"));
            }
            if (movement.Count != 0) throw new InvalidDataException($"第 {tick} 刻有未被战术选择认领的支援指令。");
            foreach (var m in serving.Values)
            {
                var e = m.Accepted;
                if (m.Ordered == 0)
                    throw new InvalidDataException($"第 {tick} 刻成员 {m.Accepted.Actor} 接受支援后没有对应指令。");
                if (tick == e.Tick && (m.OnSite > 0) != (math.distance(e.Origin, e.Site) <= 3 * size))
                    throw new InvalidDataException($"第 {tick} 刻成员 {e.Actor} 的受领地点与现场标记不符。");
                var entity = roster[e.Actor].Entity;
                if (!manager.HasComponent<UnitPose>(entity)) continue;
                m.Position = manager.GetComponentData<UnitPose>(entity).Position;
                m.PositionTick = tick;
                float distance = math.distance(m.Position, e.Site);
                positions.WriteLine(Csv($"{tick},{e.Team},{e.RequestId},{e.Seat},{e.Actor},{e.Tick},{m.Position.x:R},{m.Position.y:R},{math.distance(m.Position, e.Origin):R},{distance:R},{distance <= 3 * size},{manager.HasComponent<Health>(entity)}"));
            }

            bool TryOffer(byte seat, int ordinal, out AtlasTacticalOption candidate)
            {
                if (reference) return offers.TryGetValue((seat, ordinal), out candidate);
                bool found = offerPositions.TryGetValue((seat, ordinal), out int index);
                candidate = found ? candidates[index] : default;
                return found;
            }
        }

        int AssignedTo(AtlasSupportEvent e)
        {
            int assigned = 0;
            foreach (var m in serving.Values)
                if (m.Accepted.Team == e.Team && m.Accepted.RequestId == e.RequestId) assigned++;
            return assigned;
        }

        void CheckReply(AtlasSupportEvent e)
        {
            availableByRequest.TryGetValue((e.Seat, e.RequestId), out int available);
            if (available != e.Available)
                throw new InvalidDataException($"第 {e.Tick} 刻席位 {e.Seat} 的请求 {e.RequestId} 可选人数与候选不符。");
            int retained = 0;
            if (reference)
            {
                foreach (var d in Rows<AtlasTacticalDecision>())
                    if (d.Seat == e.Seat && (d.Task == AtlasTacticalTask.Defend || d.Reason == AtlasTacticalReason.HomeGuard))
                        retained++;
            }
            else
            {
                if (!countedRetained)
                {
                    System.Array.Clear(retainedBySeat, 0, retainedBySeat.Length);
                    foreach (var d in Rows<AtlasTacticalDecision>())
                        if (d.Task == AtlasTacticalTask.Defend || d.Reason == AtlasTacticalReason.HomeGuard)
                            retainedBySeat[d.Seat]++;
                    countedRetained = true;
                }
                retained = retainedBySeat[e.Seat];
            }
            if (retained != e.Retained || e.Phase == AtlasSupportPhase.Accepted && retained == 0)
                throw new InvalidDataException($"第 {e.Tick} 刻席位 {e.Seat} 的请求 {e.RequestId} 留守人数与实际任务不符。");
        }

        bool KnownSector(AtlasSupportEvent e)
        {
            if (e.Kind != AtlasSupportKind.Takeover) return e.PreviousOwner == e.Requester && e.ParentId == 0;
            if (e.PreviousOwner == e.Requester || !settlement.Seats.TryGetValue(e.PreviousOwner, out var previous) ||
                previous.TeamIndex != e.Team || previous.EliminationTick == 0 || previous.EliminationTick >= e.Tick)
                return false;
            // 未发过求援的原核心也可接替。其他地点须能追溯到已关闭的同队公开请求。
            if (e.ParentId == 0) return coreSites[e.PreviousOwner].Equals(e.Site);
            return closed.TryGetValue((e.Team, e.ParentId), out var prior) &&
                prior.Requester == e.PreviousOwner && prior.Site.Equals(e.Site);
        }

        void Support(uint tick, AtlasSupportEvent e)
        {
            support.WriteLine(Csv($"{e.Tick},{e.Team},{e.Requester},{e.Seat},{e.RequestId},{e.ParentId},{e.Kind},{e.Phase},{e.Reason},{e.Role},{e.Needed},{e.Available},{e.Retained},{e.Ordinal},{e.OpenedTick},{e.ObservedTick},{e.ExpiresTick},{e.EstimatedTick},{e.Actor},{e.PositionTick},{e.Site.x:R},{e.Site.y:R},{e.Position.x:R},{e.Position.y:R},{e.Origin.x:R},{e.Origin.y:R},{e.Goal.x},{e.Goal.y},{e.TravelSeconds:R},{e.PreviousOwner}"));
            var key = (e.Team, e.RequestId);
            InvalidDataException Error() => new($"第 {tick} 刻队伍 {e.Team} 的请求 {e.RequestId} 阶段 {e.Phase} 与成员 {e.Actor} 的记录不符。");
            if (e.Tick != tick || e.ObservedTick > tick || e.PositionTick > tick || e.Needed <= 0 ||
                e.Available < 0 || e.Retained < 0 || settlement.Seats[e.Seat].TeamIndex != e.Team ||
                settlement.Seats[e.Requester].TeamIndex != e.Team) throw Error();
            if (e.Phase == AtlasSupportPhase.Requested)
            {
                if (e.RequestId != ++nextRequest[e.Team] || e.OpenedTick != tick || e.ExpiresTick <= tick ||
                    e.Seat != e.Requester || e.Actor != 0 || !KnownSector(e) || !open.TryAdd(key, e)) throw Error();
                return;
            }
            if (!open.TryGetValue(key, out var request) || request.Kind != e.Kind || request.Requester != e.Requester ||
                request.PreviousOwner != e.PreviousOwner || !request.Site.Equals(e.Site) ||
                request.OpenedTick != e.OpenedTick || request.ExpiresTick != e.ExpiresTick || request.ParentId != e.ParentId)
                throw Error();
            if (e.Phase == AtlasSupportPhase.Updated)
            {
                // 原请求随威胁人数调整。接替已失去视野的防区时，职责能在侦察和接战之间切换。
                bool changed = e.Kind == AtlasSupportKind.Takeover
                    ? request.Role != e.Role && request.Needed == e.Needed
                    : request.Needed != e.Needed;
                if (e.Seat != e.Requester || e.Actor != 0 || e.Ordinal != -1 || !changed ||
                    e.Tick >= e.ExpiresTick || AssignedTo(e) > e.Needed) throw Error();
                open[key] = e;
                return;
            }
            if (request.Needed != e.Needed) throw Error();
            if (e.Phase is AtlasSupportPhase.Accepted or AtlasSupportPhase.Declined) CheckReply(e);
            if (e.Phase == AtlasSupportPhase.Declined) return;
            if (e.Phase == AtlasSupportPhase.Closed)
            {
                if (AssignedTo(e) != 0) throw Error();
                open.Remove(key);
                closed.Add(key, e);
                return;
            }

            bool here = math.distance(e.Position, e.Site) <= 3 * size;
            if (e.Phase == AtlasSupportPhase.Accepted)
            {
                if (e.Kind != AtlasSupportKind.Takeover && e.Requester == e.Seat || tick >= e.ExpiresTick ||
                    e.Available < 1 || AssignedTo(e) >= e.Needed ||
                    e.EstimatedTick != tick + (uint)math.ceil(e.TravelSeconds * MatchState.TickRate) ||
                    e.EstimatedTick >= e.ExpiresTick || e.PositionTick + 1 != tick || !e.Position.Equals(e.Origin) ||
                    !serving.TryAdd(e.Actor, new Member { Accepted = e, Position = e.Position, PositionTick = e.PositionTick })) throw Error();
                return;
            }
            if (!serving.TryGetValue(e.Actor, out var member) || member.Accepted.Seat != e.Seat ||
                member.Accepted.RequestId != e.RequestId || !member.Accepted.Origin.Equals(e.Origin)) throw Error();
            // 先核对决策前一刻实际位置。成员阵亡或整席出局后只能沿用上次已知位置。
            bool missing = e.Phase == AtlasSupportPhase.Withdrawn && e.Reason is
                AtlasTacticalReason.Intercepted or AtlasTacticalReason.ResponderEliminated;
            if (e.Reason == AtlasTacticalReason.MatchFinished)
            {
                var entity = roster[e.Actor].Entity;
                bool present = manager.HasComponent<Health>(entity) && manager.HasComponent<UnitPose>(entity);
                if (e.PositionTick != (present ? tick : member.Ordered - 1) ||
                    !e.Position.Equals(present ? member.Position : duty[e.Actor].Position)) throw Error();
            }
            else if (!missing && (e.PositionTick + 1 != tick || e.PositionTick != member.PositionTick ||
                !e.Position.Equals(member.Position))) throw Error();
            switch (e.Phase)
            {
                case AtlasSupportPhase.OnSite:
                    if (!here || member.Accepted.Tick != tick || member.OnSite != 0) throw Error();
                    member.OnSite = tick;
                    break;
                case AtlasSupportPhase.Departed:
                    if (member.Departed != 0 || member.OnSite != 0 || member.Accepted.Tick >= tick ||
                        !here && math.distance(e.Position, e.Origin) < size) throw Error();
                    member.Departed = tick;
                    break;
                case AtlasSupportPhase.Arrived:
                    if (!here || member.Departed == 0 || member.Arrived != 0 || e.PositionTick + 1 != tick)
                        throw Error();
                    member.Arrived = tick;
                    break;
                case AtlasSupportPhase.Released:
                case AtlasSupportPhase.Withdrawn:
                    serving.Remove(e.Actor);
                    break;
                default: throw Error();
            }
        }
    }
}

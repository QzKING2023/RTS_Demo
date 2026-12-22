using System.Collections.Generic;
using System.IO;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;

namespace RtsDemo.Tests
{
    internal sealed partial class AlliedReplay
    {
        readonly Dictionary<uint, AtlasTacticalDecision> duty = new();
        readonly Dictionary<(byte Seat, int Number), AtlasTacticalOption> offers = new();
        readonly Dictionary<(byte Seat, int Number), int> offerPositions = new();
        readonly HashSet<uint> ordered = new();
        StreamWriter options, routes, intel;

        void OpenTactics()
        {
            // 旧格式读取器仍会打开两份支援表。新版仅保留表头。
            files.Table("support", "tick,team,requester,seat,id,parent,kind,phase,reason,role,needed,available,retained,n,opened,seen,expires,est,actor,pt,sx,sy,x,y,ox,oy,gx,gy,seconds,previous_owner");
            options = files.Table("options", "tick,seat,n,actor,task,reason,eligible,wave,route,seconds,gx,gy,precise,dx,dy,observed,mask,history,ix,iy,vx,vy,unit,hp,height,mine,mx,my,focus");
            routes = files.Table("routes", "tick,seat,actor,wave,task,reason,x,y,gx,gy,ux,uy,observed,ix,iy,seconds,route,written,eligible,n,goal,precise,dx,dy,old,ox,oy,oldPrecise,odx,ody,focus,fx,fy,oldFocus,ofx,ofy");
            intel = files.Table("intel", "tick,seat,when,mask,unit,x,y,vx,vy,hp");
            files.Table("supportPositions", "tick,team,id,seat,actor,accepted,x,y,fromOrigin,fromSite,inside,alive");
        }

        void Tactics(uint tick)
        {
            foreach (var a in Rows<AtlasTacticalObservation>())
                if (!a.History && (a.Mask & IntelMask.Optical) != 0)
                    intel.WriteLine(Csv($"{tick},{a.Seat},{a.ObservedTick},{(byte)a.Mask},{a.UnitId},{a.Position.x:R},{a.Position.y:R},{a.Velocity.x:R},{a.Velocity.y:R},{a.Health:R}"));
            if (reference) offers.Clear();
            else offerPositions.Clear();
            ordered.Clear();
            var decisions = Rows<AtlasTacticalDecision>();
            var candidates = Rows<AtlasTacticalOption>();
            if (candidates.Length != decisions.Length)
                throw new InvalidDataException($"第 {tick} 刻的实际选择与单位决策数量不符。");
            int position = 0;
            foreach (var o in candidates)
            {
                if (o.Tick != tick || !(reference ? offers.TryAdd((o.Seat, o.Ordinal), o)
                                                 : offerPositions.TryAdd((o.Seat, o.Ordinal), position)))
                    throw new InvalidDataException($"第 {tick} 刻席位 {o.Seat} 的候选序号 {o.Ordinal} 重复或时间错误。");
                position++;
                if (o.Task == AtlasTacticalTask.Support || o.Wave != 0)
                    throw new InvalidDataException($"第 {tick} 刻成员 {o.Actor} 收到了旧版支援或波次任务。");
                var a = o.Observation;
                options.WriteLine(Csv($"{tick},{o.Seat},{o.Ordinal},{o.Actor},{o.Task},{o.Reason},{o.Eligible},{o.Wave},{o.Route},{o.TravelSeconds:R},{o.Goal.x},{o.Goal.y},{o.HasDestination},{o.Destination.x:R},{o.Destination.y:R},{a.ObservedTick},{(byte)a.Mask},{a.History},{a.Position.x:R},{a.Position.y:R},{a.Velocity.x:R},{a.Velocity.y:R},{a.UnitId},{a.Health:R},{a.Elevation:R},{o.HasMine},{o.Mine.x},{o.Mine.y},{o.FocusVisibleCore}"));
            }
            if (Rows<AtlasSupportEvent>().Length != 0)
                throw new InvalidDataException($"第 {tick} 刻出现了跨席支援请求。");
            var feed = Rows<AiDoctrineEvent>();
            for (int i = emitted; i < feed.Length; i++)
            {
                var e = feed[i];
                if (e.EventKind == AiEventKind.Support || e.Task == AtlasTacticalTask.Support ||
                    e.EventKind == AiEventKind.ObjectiveAssigned &&
                    (!roster.TryGetValue(e.ActorSimId, out var actor) || actor.Seat != e.SeatIndex))
                    throw new InvalidDataException($"第 {tick} 刻席位 {e.SeatIndex} 对成员 {e.ActorSimId} 发出了跨席指令。");
            }
            foreach (var d in decisions)
            {
                var c = d.Choice;
                if (d.Tick != tick || !ordered.Add(d.Actor) || !TryOffer(d.Seat, c.Ordinal, out var o) ||
                    !o.Eligible || o.Actor != d.Actor || !o.Equals(c) || !roster.TryGetValue(d.Actor, out var unit) ||
                    unit.Seat != d.Seat || d.Written == d.Previous.Equals(d.Command) ||
                    manager.HasComponent<LandOrder>(unit.Entity) && !manager.GetComponentData<LandOrder>(unit.Entity).Equals(d.Command))
                    throw new InvalidDataException($"第 {tick} 刻成员 {d.Actor} 的命令与席位 {d.Seat} 的候选 {c.Ordinal} 或实际下令不符。");

                if (d.Command.FocusVisibleCore != c.FocusVisibleCore ||
                    d.Command.FocusVisibleCore && (d.Task is not (AtlasTacticalTask.Advance or AtlasTacticalTask.Defend) ||
                        c.Observation.History || c.Observation.ObservedTick != tick - 1 || c.Observation.Seat != d.Seat ||
                        !catalog.Value.TryGetById(c.Observation.UnitId, out var core) || !core.Identity.IsCommandCore ||
                        (c.Observation.Mask & IntelMask.Optical) == 0 || !d.Command.CorePosition.Equals(c.Observation.Position)))
                    throw new InvalidDataException($"第 {tick} 刻成员 {d.Actor} 的集火命令与当前目视不符。");
                duty[d.Actor] = d;
                activityBySeat[d.Seat].Assign(d);
                var goal = d.Command.GoalCell;
                candidate.WriteLine(Csv($"order,{tick},{d.Seat},{d.Actor},{d.Task},{d.Reason},{c.Wave},{d.Position.x:R},{d.Position.y:R},{goal.x},{goal.y}"));
                var old = d.Previous;
                routes.WriteLine(Csv($"{tick},{d.Seat},{d.Actor},{c.Wave},{d.Task},{d.Reason},{d.Position.x:R},{d.Position.y:R},{goal.x},{goal.y},{c.Goal.x},{c.Goal.y},{c.Observation.ObservedTick},{c.Observation.Position.x:R},{c.Observation.Position.y:R},{c.TravelSeconds:R},{c.Route},{d.Written},{c.Eligible},{c.Ordinal},{d.Command.HasGoal},{d.Command.HasDestination},{d.Command.Destination.x:R},{d.Command.Destination.y:R},{old.HasGoal},{old.GoalCell.x},{old.GoalCell.y},{old.HasDestination},{old.Destination.x:R},{old.Destination.y:R},{d.Command.FocusVisibleCore},{d.Command.CorePosition.x:R},{d.Command.CorePosition.y:R},{old.FocusVisibleCore},{old.CorePosition.x:R},{old.CorePosition.y:R}"));
            }
            bool TryOffer(byte seat, int ordinal, out AtlasTacticalOption candidate)
            {
                if (reference) return offers.TryGetValue((seat, ordinal), out candidate);
                bool found = offerPositions.TryGetValue((seat, ordinal), out int index);
                candidate = found ? candidates[index] : default;
                return found;
            }
        }
    }
}

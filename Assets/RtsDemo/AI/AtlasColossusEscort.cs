using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal List<AtlasColossusEscort> Colossi;
        internal (float2 position, uint observed)? ColossusObjective;
    }

    internal sealed class AtlasColossusEscort
    {
        internal const uint MaxWaitSeconds = 3;
        readonly AtlasSupportRoutes meeting = new();
        readonly uint actor, waitUntil;
        uint guard;
        bool departed;
        AtlasTacticalObservation? last;

        AtlasColossusEscort(uint id, uint tick)
        {
            actor = id;
            waitUntil = tick + MaxWaitSeconds * MatchState.TickRate;
        }

        internal static void Assign(AtlasDispatch d, List<FriendlyUnit> heavy)
        {
            if (heavy == null)
            {
                d.Memory.Colossi = null;
                return;
            }
            var teams = d.Memory.Colossi ??= new List<AtlasColossusEscort>();
            teams.RemoveAll(team => !d.Members.Exists(u => u.Id == team.actor));
            foreach (var unit in heavy)
            {
                var team = teams.Find(t => t.actor == unit.Id);
                if (team == null)
                {
                    teams.Add(team = new AtlasColossusEscort(unit.Id, d.Context.Tick));
                    // 本席同时只订一台。交付时只接收上次下单的方向，射击仍须重新确认目视和射界。
                    if (d.Memory.ColossusObjective is { } objective)
                    {
                        team.last = new AtlasTacticalObservation
                        {
                            Seat = unit.Seat, History = true, Mask = IntelMask.Optical,
                            Position = objective.position, ObservedTick = objective.observed
                        };
                        d.Memory.ColossusObjective = null;
                    }
                }
                team.Direct(d, unit);
            }
        }

        void Direct(AtlasDispatch d, FriendlyUnit unit)
        {
            var c = d.Context;
            var here = c.Cell(unit.Pose.Position);
            if (d.HomeAtRisk || d.RecalledHome)
            {
                guard = 0;
                AtlasColossusRoute.NextStep(c, unit, null, out var back, out float travel);
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Regroup, AtlasTacticalReason.HomeThreat, back,
                    destination: math.all(here == back) ? unit.Pose.Position : c.Center(back), travelSeconds: travel));
                return;
            }

            var advance = ChooseTarget(d, unit, out var blocked);
            if (!advance.Eligible)
            {
                if (blocked is { } obstacle)
                {
                    Watch(d, obstacle);
                    d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, AtlasTacticalReason.RouteBlocked, here,
                        obstacle, destination: unit.Pose.Position));
                    return;
                }
                // 失联只派人回查最后目视处，绝不拿匿名回波续接原来的集火。
                bool lost = last.HasValue;
                if (last is { } point)
                {
                    if (c.Tick - point.ObservedTick > 15 * MatchState.TickRate ||
                        c.Observation.Influence.Visible(c.Cell(point.Position), c.Tick)) last = null;
                    else
                    {
                        point.Tick = c.Tick;
                        Watch(d, point);
                    }
                }
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold,
                    lost ? AtlasTacticalReason.LostContact : AtlasTacticalReason.NoContact, here,
                    destination: unit.Pose.Position));
                return;
            }

            var target = advance.Observation;
            last = new AtlasTacticalObservation
            {
                Seat = target.Seat, History = true, ObservedTick = target.ObservedTick,
                Position = target.Position, Mask = target.Mask
            };
            Watch(d, target);
            bool covered = Escort(d, unit, advance);
            // 从交付后首次可调度起最多等三秒。护卫换人或失去目视都不能重启计时。
            if (!departed && !covered && !advance.FocusVisibleCore && c.Tick < waitUntil)
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, AtlasTacticalReason.AwaitEscort,
                    here, target, destination: unit.Pose.Position));
            else if (d.Assign(unit, advance)) departed = true;
        }

        AtlasTacticalOption ChooseTarget(AtlasDispatch d, FriendlyUnit unit, out AtlasTacticalObservation? blocked)
        {
            var c = d.Context;
            blocked = null;
            AtlasTacticalOption chosen = default;
            (bool, bool, float) best = default;
            foreach (var target in d.Contacts)
            {
                if (!target.StationaryCore(c)) continue;
                bool focus = target.CanFocus(c, unit);
                int2 next = c.Cell(unit.Pose.Position);
                float seconds = 0;
                if (!focus && !AtlasColossusRoute.NextStep(c, unit, target, out next, out seconds))
                {
                    blocked ??= target;
                    d.Offer(unit, AtlasTacticalTask.Advance, AtlasTacticalReason.RouteBlocked,
                        c.Cell(target.Position), target, eligible: false);
                    continue;
                }
                var option = d.Offer(unit, AtlasTacticalTask.Advance, AtlasTacticalReason.ColossusAdvance, next,
                    target, destination: focus ? unit.Pose.Position : c.Center(next),
                    travelSeconds: seconds, focusVisibleCore: focus);
                // 仍目视且有路可走时先支援原来的攻势。其余依次看射界、行军时间和观测次序。
                var score = (last is not { } point || math.any(point.Position != target.Position), !focus, seconds);
                if (chosen.Eligible && best.CompareTo(score) <= 0) continue;
                best = score;
                chosen = option;
            }
            return chosen;
        }

        static bool Spare(AtlasDispatch d, FriendlyUnit unit)
        {
            if (!d.Available(unit) || unit.Definition.Identity.UnitId == AtlasColossusRoute.Product ||
                d.Memory.Front.Posts.ContainsKey(unit.Id) || d.Memory.Front.Active?.Actors.Contains(unit.Id) == true ||
                d.Memory.Front.Retreats.Exists(r => r.Actor == unit.Id)) return false;
            var c = d.Context;
            if (!c.Movement.TryGetValue(unit.Id, out var move)) return true;
            // 例行查探可以改派。矿区有威胁、正在守矿或已出发接应前锋的成员仍执行原任务。
            if (move.Task == AtlasTacticalTask.Patrol)
                return move.Reason == AtlasTacticalReason.Search ||
                    move.Reason == AtlasTacticalReason.WatchMine && move.Mine is { } mine &&
                    !d.Memory.MineGuards.ContainsValue(mine) &&
                    !d.Contacts.Exists(t => AtlasWave.SameFront(c.Cell(t.Position), mine));
            return move.Reason == AtlasTacticalReason.EscortColossus ||
                move.Task == AtlasTacticalTask.Investigate && move.Reason == AtlasTacticalReason.ConfirmSight ||
                move.Task is (AtlasTacticalTask.Hold or AtlasTacticalTask.None) &&
                    move.Reason is not (AtlasTacticalReason.HomeGuard or AtlasTacticalReason.WatchMine);
        }

        // 前哨仍看得见核心时维持原任务。缺少目视才派一名空闲侦察兵或原护卫补查。
        void Watch(AtlasDispatch d, AtlasTacticalObservation target)
        {
            var c = d.Context;
            var point = target.Position;
            var site = c.Cell(point);
            FriendlyUnit observer = default;
            (bool, float, uint) best = default;
            foreach (var member in d.Members)
            {
                bool scout = member.Definition.Identity.Role == TacticalRole.ReconSensor;
                if (!scout && (!target.History || member.Id != guard)) continue;
                if (!d.Available(member))
                {
                    if (!target.History && IntelQuery.OpticalVisible(ref c.Map.Value, member.Pose.Center,
                        new float3(point.x, target.Elevation, point.y), member.Definition.Combat.OpticalRange)) return;
                    if (target.History && c.Movement.TryGetValue(member.Id, out var move) &&
                        move.Task == AtlasTacticalTask.Investigate &&
                        math.all(c.Manager.GetComponentData<LandOrder>(member.Entity).GoalCell == site)) return;
                    continue;
                }
                bool returning = target.History && c.Movement.TryGetValue(member.Id, out var prior) &&
                    prior.Task == AtlasTacticalTask.Investigate && prior.Reason == AtlasTacticalReason.LastSeen;
                if (!returning && !Spare(d, member)) continue;
                var score = (!scout, math.distancesq(member.Pose.Position, point), member.Id);
                if (observer.Id != 0 && best.CompareTo(score) <= 0) continue;
                best = score;
                observer = member;
            }
            if (observer.Id == 0) return;
            var goal = DoctrinePlanning.ReachableGoal(c, observer, site);
            bool stay = !target.History && IntelQuery.OpticalVisible(ref c.Map.Value, observer.Pose.Center,
                new float3(point.x, target.Elevation, point.y), observer.Definition.Combat.OpticalRange);
            if (stay) goal = c.Cell(observer.Pose.Position);
            else if (!target.History)
                goal = AtlasSupportRoutes.ObservationPost(c, observer, point, observer.Pose.Position, goal);
            d.Assign(observer, d.Offer(observer, AtlasTacticalTask.Investigate,
                target.History ? AtlasTacticalReason.LastSeen : AtlasTacticalReason.ConfirmSight,
                goal, target, destination: stay ? observer.Pose.Position : null));
        }

        bool Escort(AtlasDispatch d, FriendlyUnit leader, AtlasTacticalOption advance)
        {
            var c = d.Context;
            var target = advance.Observation;
            var next = c.Center(advance.Goal);
            var front = d.Memory.Front.Active;
            bool covered = false;
            FriendlyUnit escort = default;
            AtlasTacticalOption chosen = default;
            (bool, float, float, uint) best = default;
            foreach (var member in d.Members)
            {
                if (!AtlasSiege.LandFighter(c, member)) continue;
                float distance = math.distance(leader.Pose.Position, member.Pose.Position);
                if (front != null && front.Actors.Contains(member.Id) && !front.Removed.Contains(member.Id) &&
                    front.Covers(c.Cell(target.Position)) && distance <= 3 * c.Map.Value.CellSize)
                    covered = true;
                if (math.distance(member.Pose.Position, next) >
                        AtlasSupportRoutes.Radius * c.Map.Value.CellSize + 6 * member.Definition.Combat.MoveSpeed ||
                    !Spare(d, member) ||
                    !meeting.Estimate(c, member, next, out var goal, out float seconds) || seconds > 6) continue;
                bool focus = target.CanFocus(c, member);
                if (focus) goal = c.Cell(member.Pose.Position);
                // 不把护卫调进巨像的下一格，也不让前方人员为会合而折返。
                if (math.all(goal == advance.Goal) || math.all(goal == c.Cell(leader.Pose.Position)) ||
                    seconds > 0 && !focus && math.distancesq(c.Center(goal), target.Position) >
                        math.distancesq(member.Pose.Position, target.Position)) continue;
                var score = (member.Id != guard, seconds, distance, member.Id);
                var order = d.Offer(member, AtlasTacticalTask.Advance, AtlasTacticalReason.EscortColossus,
                    goal, target, destination: focus || seconds == 0 ? member.Pose.Position : c.Center(goal),
                    travelSeconds: focus ? 0 : seconds, focusVisibleCore: focus);
                if (chosen.Eligible && best.CompareTo(score) <= 0) continue;
                escort = member;
                chosen = order;
                best = score;
            }
            guard = escort.Id;
            if (chosen.Eligible && d.Assign(escort, chosen) &&
                math.distance(leader.Pose.Position, escort.Pose.Position) <= 3 * c.Map.Value.CellSize)
                covered = true;
            return covered;
        }
    }
}

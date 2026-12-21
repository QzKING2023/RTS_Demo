using System.Collections.Generic;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal int ReinforcedWave;
        internal AtlasSupportRoutes ReinforcementRoutes;
        internal int2? PursuedSite;
        internal AtlasPursuitProgress PursuitProgress;
    }

    // 与巡逻队就地集火采用相同的等待时间。只看前方还要走多远、目视生命值是否降低。
    internal sealed class AtlasPursuitProgress
    {
        uint progress, retry;
        int2 stalled;
        float distance, health;

        internal bool Paused(int2 cell, uint tick) => tick < retry && math.all(stalled == cell);

        internal bool Continue(DoctrineContext c, int2? previous, AtlasTacticalObservation target, float remaining)
        {
            var cell = c.Cell(target.Position);
            if (!previous.HasValue || math.any(previous.Value != cell))
            {
                progress = c.Tick;
                distance = remaining;
                health = target.Health;
            }
            if (math.isfinite(remaining) && (remaining + c.Map.Value.CellSize <= distance ||
                remaining == 0 && distance > 0))
            {
                progress = c.Tick;
                distance = remaining;
            }
            if (target.Health < health)
            {
                progress = c.Tick;
                health = target.Health;
            }
            if (c.Tick - progress < 6 * MatchState.TickRate) return true;
            stalled = cell;
            retry = c.Tick + 3 * MatchState.TickRate;
            return false;
        }
    }

    internal static class AtlasFrontReserve
    {
        internal const int HomeGuard = 4;
        const int Maximum = 8;

        internal static void ReturnHome(AtlasDispatch d)
        {
            var c = d.Context;
            foreach (var unit in d.Members)
            {
                if (!d.Available(unit) || !c.Movement.TryGetValue(unit.Id, out var prior) ||
                    prior.Reason != AtlasTacticalReason.PursueStronghold &&
                    !(prior.Task == AtlasTacticalTask.Regroup && prior.Wave == 0 &&
                        prior.Reason == AtlasTacticalReason.HomeThreat)) continue;
                var routes = d.Memory.ReinforcementRoutes ??= new AtlasSupportRoutes();
                if (!routes.Estimate(c, unit, c.Center(c.Observation.Home), out var goal, out var seconds)) continue;
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Regroup, AtlasTacticalReason.HomeThreat,
                    goal, destination: c.Center(goal), travelSeconds: seconds));
            }
        }

        internal static bool Pursue(AtlasDispatch d)
        {
            var c = d.Context;
            var previous = d.Memory.PursuedSite;
            d.Memory.PursuedSite = null;
            if (d.HomeAtRisk || d.RecalledHome || d.Memory.Assault.Paused != null) return false;
            var sites = d.Contacts.FindAll(t => !t.History && t.ObservedTick == c.Tick - 1 &&
                t.Seat == c.Seat.SeatIndex && (t.Mask & IntelMask.Optical) != 0 && t.Health > 0 &&
                math.lengthsq(t.Velocity) <= .0001f && !d.Memory.GuardedTargets.Contains(c.Cell(t.Position)) &&
                c.Catalog.Value.TryGetById(t.UnitId, out var enemy) &&
                (enemy.Identity.IsCommandCore || enemy.Identity.IsUniversalFactory));
            if (sites.Count == 0) return false;
            // 优先打核心。同类目标先看仍在目视的原地点，再按各席自己的位置就近选取。
            var home = c.Center(c.Observation.Home);
            (bool, bool, float, float, float) Priority(AtlasTacticalObservation t) =>
                (!t.StationaryCore(c), !previous.HasValue || math.any(previous.Value != c.Cell(t.Position)),
                    math.distancesq(home, t.Position), t.Position.x, t.Position.y);
            sites.Sort((a, b) => Priority(a).CompareTo(Priority(b)));

            var guard = AtlasMineWatch.IncomeGuard(d, out _);
            var reserve = new List<FriendlyUnit>();
            int attached = 0;
            foreach (var unit in d.Members)
            {
                c.Movement.TryGetValue(unit.Id, out var move);
                if (!d.Available(unit))
                {
                    if (move.Reason == AtlasTacticalReason.ReinforceFront) attached++;
                    continue;
                }
                if (unit.Id != guard.Id && move.Reason != AtlasTacticalReason.WatchMine &&
                    AtlasSiege.LandFighter(c, unit)) reserve.Add(unit);
            }
            int limit = math.min(Maximum - attached, reserve.Count - HomeGuard);
            if (limit <= 0) return false;
            var routes = d.Memory.ReinforcementRoutes ??= new AtlasSupportRoutes();
            var progress = d.Memory.PursuitProgress ??= new AtlasPursuitProgress();
            bool Continuing(FriendlyUnit u) => c.Movement.TryGetValue(u.Id, out var prior) &&
                prior.Reason == AtlasTacticalReason.PursueStronghold;
            foreach (var target in sites)
            {
                var site = c.Cell(target.Position);
                if (progress.Paused(site, c.Tick) ||
                    !c.Catalog.Value.TryGetById(target.UnitId, out var enemy)) continue;
                var candidates = new List<(FriendlyUnit member, int2 goal, float seconds, bool inRange)>();
                foreach (var unit in reserve)
                {
                    // 地形已把整片阵地隔开时，不必反复为它重建通行图。已在射程内仍按当前位置判断。
                    float range = unit.Definition.Weapon.Range;
                    if (math.distancesq(unit.Pose.Position, target.Position) > range * range &&
                        math.distancesq((float2)DoctrinePlanning.ReachableGoal(c, unit, site), site) >
                            AtlasSupportRoutes.Radius * AtlasSupportRoutes.Radius) continue;
                    if (!Approach(c, unit, target, enemy, routes, out var goal, out var seconds, out var inRange))
                        continue;
                    candidates.Add((unit, goal, seconds, inRange));
                }

                // 后到的同伴只补空位。射手能就地开火时不必移动，其他人优先留在基地附近。
                (bool, bool, bool, float, uint) Rank(FriendlyUnit u, float seconds) =>
                    (!Continuing(u), seconds > 0, AtlasSiege.AtHomeOnStandby(c, u), seconds, u.Id);
                candidates.Sort((a, b) => Rank(a.member, a.seconds).CompareTo(Rank(b.member, b.seconds)));
                var selected = new List<(FriendlyUnit unit, int2 next, float seconds, bool inRange)>(limit);
                bool same = previous.HasValue && math.all(previous.Value == site);
                float nearest = float.PositiveInfinity;
                foreach (var (unit, goal, seconds, inRange) in candidates)
                {
                    var here = c.Cell(unit.Pose.Position);
                    var next = inRange ? here : DoctrinePlanning.Waypoint(c, unit, goal);
                    if (!inRange && math.all(here == next)) continue;
                    selected.Add((unit, next, seconds, inRange));
                    if (!same || Continuing(unit))
                        nearest = math.min(nearest, seconds * unit.Definition.Combat.MoveSpeed);
                    if (selected.Count == limit) break;
                }
                // 新队伍至少结伴出发。仍在赶路或开火的老成员不必等补员。
                if (selected.Count == 0 || selected.Count == 1 && !(same && Continuing(selected[0].unit)) ||
                    !progress.Continue(c, previous, target, nearest)) continue;
                foreach (var (unit, next, seconds, inRange) in selected)
                {
                    if (d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Advance, AtlasTacticalReason.PursueStronghold,
                        next, target, destination: inRange ? unit.Pose.Position : c.Center(next),
                        travelSeconds: seconds, focusVisibleCore: inRange && enemy.Identity.IsCommandCore)))
                    {
                        d.Memory.Front.Posts.Remove(unit.Id);
                        d.Memory.PursuedSite = site;
                    }
                }
                if (d.Memory.PursuedSite.HasValue) return true;
            }
            return false;
        }

        static bool Approach(DoctrineContext c, FriendlyUnit unit, AtlasTacticalObservation target,
            UnitDefinitionBlob enemy, AtlasSupportRoutes routes, out int2 goal, out float seconds, out bool inRange)
        {
            var observed = new UnitPose { Position = target.Position, Elevation = target.Elevation };
            goal = c.Cell(unit.Pose.Position);
            seconds = 0;
            inRange = LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, unit.Definition, unit.Pose,
                enemy, observed, target.Mask);
            if (inRange) return true;
            if (!LandCombatSystem.IsCandidate(unit.Definition, enemy, 0, target.Mask)) return false;
            // 复用绕开已知建筑的通行图，只去能对目视目标开火的阵地。
            if (!routes.Estimate(c, unit, c.Center(c.Cell(target.Position)), out goal, out seconds)) return false;
            var post = new UnitPose { Position = c.Center(goal) };
            return UnitPlacement.TryPlace(ref c.Map.Value, unit.Definition, post.Position, out post.Elevation) &&
                LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, unit.Definition, post, enemy, observed, target.Mask);
        }

        internal static void Assign(AtlasDispatch d, AtlasTacticalObservation target)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            if (d.HomeAtRisk || front.Active is not { } wave || wave.Started == c.Tick ||
                (target.Mask & IntelMask.Optical) == 0 || target.Health <= 0 ||
                !c.Catalog.Value.TryGetById(target.UnitId, out var enemy)) return;
            bool departing = d.Memory.ReinforcedWave != wave.Number;
            if (departing && !wave.Engaged && (wave.Progress < c.Map.Value.CellSize ||
                c.Tick - wave.LastProgress >= 2 * MatchState.TickRate)) return;

            // 新派接应时，防守、援助和巡矿先选人。另留四名能对地作战的后备，每轮只抽调一次。
            var reserve = d.Members.FindAll(u => d.Available(u) && !wave.Actors.Contains(u.Id) &&
                AtlasSiege.LandFighter(c, u));
            int limit = math.min(Maximum, reserve.Count - HomeGuard);
            if (limit < (departing ? 2 : 1)) return;

            // 只给本轮前锋留出通行空间。有人停下绕行时，再空出他背后一格。
            var passage = new HashSet<int2>();
            float nearest = float.PositiveInfinity;
            foreach (var member in d.Members)
            {
                if (!wave.Actors.Contains(member.Id) || wave.Removed.Contains(member.Id)) continue;
                var cell = c.Cell(member.Pose.Position);
                nearest = math.min(nearest, math.distance(member.Pose.Position, target.Position));
                passage.Add(cell);
                if (c.Movement.TryGetValue(member.Id, out var prior) &&
                    (prior.Detour || prior.Reason == AtlasTacticalReason.DivertTraffic))
                    passage.Add(cell + (int2)math.round(math.normalizesafe(member.Pose.Position - target.Position)));
            }

            var routes = d.Memory.ReinforcementRoutes ??= new AtlasSupportRoutes();
            var candidates = new List<(FriendlyUnit member, int2 goal, float seconds, bool inRange)>();
            foreach (var unit in reserve)
            {
                // 后援不加入原前锋名单。改派后不再补入这一轮，也不计入前锋损失。
                if (departing)
                {
                    if (!front.Reserve.ContainsKey(unit.Id) ||
                        math.distance(unit.Pose.Position, target.Position) <= nearest) continue;
                }
                else if (!c.Movement.TryGetValue(unit.Id, out var move) ||
                    move.Reason != AtlasTacticalReason.ReinforceFront || move.Wave != wave.Number) continue;
                if (Approach(c, unit, target, enemy, routes, out var goal, out var seconds, out var inRange) &&
                    (!departing || !inRange)) candidates.Add((unit, goal, seconds, inRange));
            }
            candidates.Sort((a, b) => (a.seconds, a.member.Id).CompareTo((b.seconds, b.member.Id)));
            var selected = new List<(FriendlyUnit member, AtlasTacticalOption order)>();
            var mine = AtlasVanguard.NearbyMine(c, target.Position);
            foreach (var (unit, goal, seconds, inRange) in candidates)
            {
                var here = c.Cell(unit.Pose.Position);
                var next = inRange ? here : DoctrinePlanning.Waypoint(c, unit, goal);
                var step = here + (int2)math.round(math.normalizesafe((float2)(next - here)));
                if (passage.Contains(next) || passage.Contains(step)) next = here;
                bool stay = math.all(next == here);
                if (departing && stay) continue;
                var order = d.Offer(unit, AtlasTacticalTask.Advance, AtlasTacticalReason.ReinforceFront, next,
                    target, mine, stay ? unit.Pose.Position : c.Center(next), wave: wave.Number, travelSeconds: seconds,
                    focusVisibleCore: inRange && target.StationaryCore(c));
                selected.Add((unit, order));
                if (selected.Count == limit) break;
            }
            if (departing && selected.Count < 2) return;
            foreach (var (unit, order) in selected)
                if (d.Assign(unit, order)) d.Memory.ReinforcedWave = wave.Number;
        }
    }
}

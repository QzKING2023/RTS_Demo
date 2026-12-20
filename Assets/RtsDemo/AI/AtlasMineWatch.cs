using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // Posted after the guards, scout and main force. Do not send a lone
    // replacement to a mine, and never infer a deposit from terrain data.
    internal static class AtlasMineWatch
    {
        // 侦察力量折损、无法出击时，让一名待命成员守住唯一收入来源。
        // 预备阵地在矿旁已探明的空地上，不能占矿、占出口或补进正在执行的任务。
        internal static void CoverIncome(AtlasDispatch d, HashSet<int2> lanes, List<FriendlyUnit> factories)
        {
            var c = d.Context;
            if (d.Memory.Front.Patrol == null || d.Memory.Assault.Paused != null ||
                d.Members.Exists(x => x.Definition.Identity.Role == TacticalRole.ReconSensor) ||
                c.Observation.Economy.MassGeneration <= 0 || d.Memory.MineGuards.Count != 0) return;
            var sites = c.Allies.FindAll(u => u.Seat == c.Seat.SeatIndex && u.Definition.Economy.ExtractionRate > 0);
            if (sites.Count != 1) return;
            var site = c.Cell(sites[0].Pose.Position);
            if (!c.Observation.Influence.KnownDeposits.Contains(site)) return;
            var unit = d.Members.Find(u => d.Available(u) && u.Definition.Identity.Domain == CombatDomain.Land &&
                (u.Definition.Weapon.TargetDomains & CombatDomainMask.Land) != 0);
            if (unit.Id == 0) return;
            float best = float.PositiveInfinity;
            int2 goal = default;
            for (int y = -2; y <= 2; y++)
            for (int x = -2; x <= 2; x++)
            {
                var cell = site + new int2(x, y);
                if (math.any(cell < 0) || math.any(cell >= c.Map.Value.Size) || lanes.Contains(cell) ||
                    !c.Observation.Influence.Explored(cell) || c.Observation.Influence.KnownDeposits.Contains(cell) ||
                    factories.Exists(f => math.cmax(math.abs(cell - c.Cell(f.Pose.Position))) <= 1)) continue;
                float distance = math.distance(c.Center(cell), unit.Pose.Position);
                if (distance >= best || !c.Free(unit.Definition, c.Center(cell), ignoreActor: unit.Id) ||
                    math.any(DoctrinePlanning.ReachableGoal(c, unit, cell) != cell)) continue;
                best = distance;
                goal = cell;
            }
            if (math.isfinite(best))
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, AtlasTacticalReason.WatchMine, goal, mine: site));
        }

        internal static void Assign(AtlasDispatch d)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            // Losing a scout cancels a frontal charge, not local security.
            // Suspend detached patrols when we need to find a safer route.
            if (front.Patrol == null || d.Memory.Assault.Paused != null) return;
            var reserves = d.Members.FindAll(u => d.Available(u) && u.Definition.Identity.Domain == CombatDomain.Land &&
                u.Definition.Identity.Role != TacticalRole.ReconSensor);
            const int homeGuard = 4;
            // 上次出击受挫的记录可能早于这一轮集结。已有集结队时，先留出
            // 十五秒等侦察车补充。本席仍在应对基地或矿区的威胁时保留后备。
            bool needsPair = reserves.Count >= 2 && front.Last != null && front.Scout == 0 &&
                d.Memory.GuardedTargets.Count == 0 &&
                (front.Posts.Count == 0 || c.Tick - front.LastScoutTick >= 15 * MatchState.TickRate) &&
                !d.Members.Exists(u => u.Definition.Identity.Role == TacticalRole.ReconSensor) &&
                AtlasManeuver.Allied(c);
            if (reserves.Count < homeGuard + 2 && !needsPair) return;
            var mines = new List<int2>(c.Observation.Influence.KnownDeposits);
            var home = c.Observation.Home;
            (float, int, int) Key(int2 site) => (-math.distancesq((float2)home, site), site.y, site.x);
            mines.Sort((a, b) => Key(a).CompareTo(Key(b)));
            var taken = new HashSet<int2>(front.Posts.Values);
            foreach (var mine in mines)
            {
                if (reserves.Count < homeGuard + 2) break;
                var site = c.Center(mine);
                if (math.distancesq((float2)home, mine) <= 9 ||
                    d.Contacts.Exists(a => math.distance(a.Position, site) <= 5 * c.Map.Value.CellSize)) continue;
                (bool, float, uint) Rank(FriendlyUnit u) =>
                    (!c.Movement.TryGetValue(u.Id, out var order) || order.Task != AtlasTacticalTask.Patrol ||
                     !order.Mine.HasValue || math.any(order.Mine.Value != mine),
                     math.distancesq(u.Pose.Position, site), u.Id);
                reserves.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
                if (!Post(reserves[0], out var left)) continue;
                taken.Add(left);
                if (!Post(reserves[1], out var right)) { taken.Remove(left); continue; }
                taken.Add(right);
                d.Assign(reserves[0], d.Offer(reserves[0], AtlasTacticalTask.Patrol,
                    AtlasTacticalReason.WatchMine, left, mine: mine));
                d.Assign(reserves[1], d.Offer(reserves[1], AtlasTacticalTask.Patrol,
                    AtlasTacticalReason.WatchMine, right, mine: mine));
                reserves.RemoveRange(0, 2);

                bool Post(FriendlyUnit unit, out int2 post)
                {
                    post = default;
                    float best = float.PositiveInfinity;
                    for (int y = -2; y <= 2; y++)
                    for (int x = -2; x <= 2; x++)
                    {
                        int2 cell = mine + new int2(x, y);
                        float distance = math.distancesq(c.Center(cell), unit.Pose.Position) +
                            math.lengthsq(new float2(x,y)) * c.Map.Value.CellSize * c.Map.Value.CellSize;
                        if (distance >= best || math.any(cell < 0) || math.any(cell >= c.Map.Value.Size) ||
                            taken.Contains(cell) || c.Observation.Influence.KnownDeposits.Contains(cell) ||
                            !c.Observation.Influence.Explored(cell) || front.Patrol?.Passage.Contains(cell) == true ||
                            !c.Free(unit.Definition, c.Center(cell), ignoreActor: unit.Id) ||
                            math.any(DoctrinePlanning.ReachableGoal(c, unit, cell) != cell)) continue;
                        post = cell;
                        best = distance;
                    }
                    return math.isfinite(best);
                }
            }
            // Use mobile pairs for scouting after posting the home guard.
            // Their destination is a search area, never an unseen enemy.
            // An unexplored area warrants at most two pairs. Keep larger
            // groups available for the next confirmed sighting and rally.
            int observers = math.min(4, (reserves.Count - homeGuard) / 2 * 2);
            if (needsPair && reserves.Count >= (c.Observation.Economy.MassGeneration > 0 ? 3 : 2))
                observers = math.max(2, observers);
            if (observers <= 0) return;
            var search = c.Observation.Search;
            (bool, float, uint) Priority(FriendlyUnit u) =>
                (!c.Movement.TryGetValue(u.Id, out var order) || order.Task != AtlasTacticalTask.Patrol,
                    math.distancesq(u.Pose.Position, c.Center(search)), u.Id);
            reserves.Sort((a, b) => Priority(a).CompareTo(Priority(b)));
            for (int i = 0; i < observers; i++)
            {
                var unit = reserves[i];
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Patrol, AtlasTacticalReason.Search,
                    c.Routes.Explore(c, unit, search)));
            }
        }
    }
}

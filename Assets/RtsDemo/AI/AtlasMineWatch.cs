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
                c.AlliedOperations;
            if (reserves.Count < homeGuard + 2 && !needsPair) return;
            var search = c.Observation.Search;
            bool sameSearch = c.AlliedOperations && front.PreviousSearch is { } prior && math.all(prior == search);
            front.PreviousSearch = null;
            bool Continuing(FriendlyUnit unit) => sameSearch && c.Movement.TryGetValue(unit.Id, out var order) &&
                order.Task == AtlasTacticalTask.Patrol && order.Reason == AtlasTacticalReason.Search;
            int searching = 0;
            if (sameSearch)
                foreach (var unit in reserves)
                    if (Continuing(unit)) searching++;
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
                // 查探地点未变且后备充足时，先用其他成员巡矿。替补凑不齐两个可达的站位，
                // 或者需要缩减查探队时，仍允许按原来的距离顺序调人。
                int first = 0, second = 1;
                if (searching > 0 && reserves.Count >= homeGuard + searching + 2)
                {
                    while (Continuing(reserves[first])) first++;
                    second = first + 1;
                    while (Continuing(reserves[second])) second++;
                }
                if (!TryPostPair(first, second) && second != 1) TryPostPair(0, 1);

                bool TryPostPair(int a, int b)
                {
                    var one = reserves[a];
                    var two = reserves[b];
                    if (!Post(one, out var left)) return false;
                    taken.Add(left);
                    if (!Post(two, out var right)) { taken.Remove(left); return false; }
                    taken.Add(right);
                    if (Continuing(one)) searching--;
                    if (Continuing(two)) searching--;
                    d.Assign(one, d.Offer(one, AtlasTacticalTask.Patrol, AtlasTacticalReason.WatchMine, left, mine: mine));
                    d.Assign(two, d.Offer(two, AtlasTacticalTask.Patrol, AtlasTacticalReason.WatchMine, right, mine: mine));
                    reserves.RemoveAt(b);
                    reserves.RemoveAt(a);
                    return true;
                }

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
            // 通常只派两对成员协助查探。主力集结途中反复损兵时，再从剩下的
            // 机动兵力中抽至多一半接应原来的搜索队，人数不超过一队主力。
            int observers = math.min(4, (reserves.Count - homeGuard) / 2 * 2);
            if (front.SupportedSearch.HasValue && !d.HomeAtRisk)
            {
                int pairs = math.min(6, (reserves.Count - homeGuard - observers) / 4);
                // 远矿已有守军时，只保留仍在执行同一次查探的接应成员，不再增派。
                if (d.Memory.GuardedTargets.Count != 0)
                    pairs = OnlyGuardingDistantMines() ? math.min(pairs, math.max(0, searching - observers) / 2) : 0;
                observers += 2 * pairs;
            }
            if (needsPair && reserves.Count >= (c.Observation.Economy.MassGeneration > 0 ? 3 : 2))
                observers = math.max(2, observers);
            if (observers <= 0) return;
            if (c.AlliedOperations) front.PreviousSearch = search;
            // 刚结束巡矿的成员可以填补空缺，不能仅因离查探地点更近就挤掉正在赶路的成员。
            (bool, bool, float, uint) Priority(FriendlyUnit u) =>
                (!Continuing(u), !c.Movement.TryGetValue(u.Id, out var order) || order.Task != AtlasTacticalTask.Patrol,
                    math.distancesq(u.Pose.Position, c.Center(search)), u.Id);
            reserves.Sort((a, b) => Priority(a).CompareTo(Priority(b)));
            for (int i = 0; i < observers; i++)
            {
                var unit = reserves[i];
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Patrol, AtlasTacticalReason.Search,
                    c.Routes.Explore(c, unit, search)));
            }

            bool OnlyGuardingDistantMines()
            {
                if (d.Memory.MineGuards.Count == 0) return false;
                foreach (var target in d.Memory.GuardedTargets)
                    if (StrategicCommander.NearHome(target, home)) return false;
                foreach (var site in d.Memory.MineGuards.Values)
                    if (StrategicCommander.NearHome(site, home)) return false;
                return true;
            }
        }
    }
}

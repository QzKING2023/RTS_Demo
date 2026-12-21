using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal AtlasSurvivorSearch Survivors;
    }

    // 每席只保留自己的查探地点。队友经过也算核实，不借队友的命令推断其去向。
    internal sealed class AtlasSurvivorSearch
    {
        readonly AtlasRouteSearch paths;
        // 每三秒才会判定一次受阻。只记最近四处，十二秒后允许原来的侦察者再试。
        readonly (uint actor, int2 cell, uint tick)[] blocked = new (uint, int2, uint)[4];
        int cursor;
        int2 goal, lastCell;
        int live, route;
        uint actor, started, moved, assigned;

        AtlasSurvivorSearch(int area) => paths = new AtlasRouteSearch(area);

        internal int2? CurrentGoal(uint tick) => assigned == tick ? goal : null;
        internal int Route => route;

        internal static int AssignLeader(AtlasDispatch d, List<FriendlyUnit> reserves)
        {
            var c = d.Context;
            var search = d.Memory.Survivors ??= new AtlasSurvivorSearch(c.Map.Value.Cells.Length);
            int previous = reserves.FindIndex(unit => unit.Id == search.actor);
            bool[] skip = null;
            // 先试原领队，再按本席的成员顺序查找。小岛上看遍了，别处的车仍可带队。
            for (int i = -1; i < reserves.Count; i++)
            {
                if (i == previous) continue;
                int index = i < 0 ? previous : i;
                if (skip?[index] == true) continue;
                var unit = reserves[index];
                if (search.Choose(d, unit, out bool exhausted))
                {
                    if (search.Dispatch(d, unit, null)) return index;
                    continue;
                }
                // 只有整片区域都已看过，才能复用失败结论。个别成员的受阻记录不影响同伴。
                if (!exhausted) continue;
                skip ??= new bool[reserves.Count];
                int offset = c.Profiles[unit.Definition.Identity.CatalogIndex].Offset;
                for (int j = i + 1; j < reserves.Count; j++)
                {
                    var other = reserves[j];
                    if (c.Profiles[other.Definition.Identity.CatalogIndex].Offset == offset &&
                        search.paths.Parent[c.Observation.Influence.Index(c.Cell(other.Pose.Position))] >= 0)
                        skip[j] = true;
                }
            }
            return -1;
        }

        internal static bool Assign(AtlasDispatch d, FriendlyUnit unit, AtlasPatrol patrol)
        {
            var search = d.Memory.Survivors ??= new AtlasSurvivorSearch(d.Context.Map.Value.Cells.Length);
            return search.Choose(d, unit, out _) && search.Dispatch(d, unit, patrol);
        }

        bool Dispatch(AtlasDispatch d, FriendlyUnit unit, AtlasPatrol patrol)
        {
            var c = d.Context;
            var task = patrol == null ? AtlasTacticalTask.Patrol : AtlasTacticalTask.Scout;
            AtlasTacticalOption Offer(int2 cell) =>
                d.Offer(unit, task, AtlasTacticalReason.SearchSurvivors, cell, route: route);
            var destination = Offer(goal);
            var turn = patrol?.Search(c, unit, goal) ?? goal;
            if (!d.Assign(unit, math.all(turn == goal) ? destination : Offer(turn))) return false;
            assigned = c.Tick;
            return true;
        }

        bool Choose(AtlasDispatch d, FriendlyUnit unit, out bool exhausted)
        {
            exhausted = false;
            var c = d.Context;
            var seen = c.Observation.Influence;
            var here = c.Cell(unit.Pose.Position);
            bool continuing = actor == unit.Id && live == d.LiveAllyMask &&
                c.Movement.TryGetValue(unit.Id, out var order) && order.Reason == AtlasTacticalReason.SearchSurvivors;
            if (!continuing || math.any(here != lastCell))
            {
                lastCell = here;
                moved = c.Tick;
            }
            var structures = unit.Definition.Identity.Domain == CombatDomain.Air ? null : c.Structures;
            if (continuing && math.any(here != goal) && seen.LastSeen(goal) < started &&
                structures?.Contains(goal) != true)
            {
                if (c.Tick - moved < 3 * MatchState.TickRate) return true;
                blocked[cursor] = (actor, goal, c.Tick);
                cursor = (cursor + 1) % blocked.Length;
            }

            // 未探索的地格时刻为零，优先查本区。都走过时先查最久没看过的地方，
            // 目视时刻相同再按分区和路程选择。
            int count = math.countbits((uint)d.LiveAllyMask);
            int rank = math.countbits((uint)(d.LiveAllyMask & ((1 << c.Seat.SeatIndex) - 1)));
            int axis = c.Map.Value.Symmetry == MapSymmetry.MirrorZ ? 0 : 1;
            var size = c.Map.Value.Size;
            int offset = c.Profiles[unit.Definition.Identity.CatalogIndex].Offset;
            paths.Begin(size.x, seen.Index(here));
            (uint tick, int band) best = (uint.MaxValue, int.MaxValue);
            int2 next = here;
            bool skippedBlocked = false;
            for (int head = 0; head < paths.Count; head++)
            {
                int index = paths.Queue[head];
                paths.Expand(index, c.Terrain[offset + index], structures);
                var cell = new int2(index % size.x, index / size.x);
                if (head == 0) continue;
                uint tick = seen.LastSeen(cell);
                if (tick != 0 && c.Tick - tick < 15 * MatchState.TickRate) continue;
                int band = (cell[axis] * count / size[axis] - rank + count) % count;
                var score = (tick, band);
                if (score.CompareTo(best) >= 0) continue;
                if (RecentlyBlocked(unit.Id, cell, c.Tick))
                {
                    skippedBlocked = true;
                    continue;
                }
                best = score;
                next = cell;
                if (band == 0 && tick == 0) break;
            }
            if (math.all(next == here))
            {
                exhausted = !skippedBlocked;
                actor = 0;
                return false;
            }
            goal = next;
            actor = unit.Id;
            live = d.LiveAllyMask;
            started = moved = c.Tick;
            route++;
            return true;
        }

        bool RecentlyBlocked(uint id, int2 cell, uint tick)
        {
            foreach (var entry in blocked)
                if (entry.actor == id && tick - entry.tick < 12 * MatchState.TickRate &&
                    math.all(entry.cell == cell)) return true;
            return false;
        }
    }
}

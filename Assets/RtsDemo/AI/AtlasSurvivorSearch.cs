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
        int2 goal, lastCell;
        int live, route;
        uint actor, started, moved, assigned;

        AtlasSurvivorSearch(int area) => paths = new AtlasRouteSearch(area);

        internal static bool Enabled(AtlasDispatch d) => d.FourPerTeam && d.OpponentEliminated;
        internal int2? CurrentGoal(uint tick) => assigned == tick ? goal : null;

        internal static bool Assign(AtlasDispatch d, FriendlyUnit unit, AtlasPatrol patrol = null)
        {
            var c = d.Context;
            var search = d.Memory.Survivors ??= new AtlasSurvivorSearch(c.Map.Value.Cells.Length);
            if (!search.Choose(d, unit)) return false;

            var task = patrol == null ? AtlasTacticalTask.Patrol : AtlasTacticalTask.Scout;
            AtlasTacticalOption Offer(int2 cell) =>
                d.Offer(unit, task, AtlasTacticalReason.SearchSurvivors, cell, route: search.route);
            var destination = Offer(search.goal);
            var turn = patrol?.Search(c, unit, search.goal) ?? search.goal;
            if (!d.Assign(unit, math.all(turn == search.goal) ? destination : Offer(turn))) return false;
            search.assigned = c.Tick;
            return true;
        }

        bool Choose(AtlasDispatch d, FriendlyUnit unit)
        {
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
            bool stalled = c.Tick - moved >= 3 * MatchState.TickRate;
            var structures = unit.Definition.Identity.Domain == CombatDomain.Air ? null : c.Structures;
            if (continuing && !stalled && math.any(here != goal) && seen.LastSeen(goal) < started &&
                structures?.Contains(goal) != true) return true;

            // 按存活席位的顺序分带。先查本区未知地格，再接着查其他区域。
            // 都走过时才复查至少十五秒没有目视的地方。同等条件选路程最短的地格。
            int count = math.countbits((uint)d.LiveAllyMask);
            int rank = math.countbits((uint)(d.LiveAllyMask & ((1 << c.Seat.SeatIndex) - 1)));
            int axis = c.Map.Value.Symmetry == MapSymmetry.MirrorZ ? 0 : 1;
            var size = c.Map.Value.Size;
            int offset = c.Profiles[unit.Definition.Identity.CatalogIndex].Offset;
            paths.Begin(size.x, seen.Index(here));
            (bool known, int band, uint tick) best = (true, int.MaxValue, uint.MaxValue);
            int2 next = here;
            for (int head = 0; head < paths.Count; head++)
            {
                int index = paths.Queue[head];
                paths.Expand(index, c.Terrain[offset + index], structures);
                var cell = new int2(index % size.x, index / size.x);
                if (head == 0 || stalled && math.all(cell == goal)) continue;
                uint tick = seen.LastSeen(cell);
                if (tick != 0 && c.Tick - tick < 15 * MatchState.TickRate) continue;
                int band = (cell[axis] * count / size[axis] - rank + count) % count;
                var score = (tick != 0, band, tick);
                if (score.CompareTo(best) >= 0) continue;
                best = score;
                next = cell;
                if (band == 0 && tick == 0) break;
            }
            if (math.all(next == here)) return false;
            goal = next;
            actor = unit.Id;
            live = d.LiveAllyMask;
            started = moved = c.Tick;
            route++;
            return true;
        }
    }
}

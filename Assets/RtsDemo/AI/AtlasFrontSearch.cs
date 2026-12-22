using System;
using System.Collections.Generic;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed class AtlasFrontSearch
    {
        readonly int2 home, opposite;
        readonly List<(int2 cell, uint tick)> cores = new();
        readonly List<int2> starts = new();
        readonly List<(int type, int2 cell)> sweeps = new();

        AtlasFrontSearch(DoctrineContext c)
        {
            ref var map = ref c.Map.Value;
            home = c.Observation.Home;
            opposite = MapSymmetryTransform.Apply(map.Symmetry, map.Size, home);
            for (int i = 0; i < map.PossibleStarts.Length; i++)
            {
                var region = map.PossibleStarts[i];
                var center = (region.Min + region.Max) / 2;
                if (!EnemyHalf(center)) continue;
                starts.Add(center);
                for (int y = region.Min.y; y <= region.Max.y; y++)
                for (int x = region.Min.x; x <= region.Max.x; x++)
                {
                    var cell = new int2(x, y);
                    if (math.any(cell != center)) starts.Add(cell);
                }
            }
        }

        bool EnemyHalf(int2 cell) => math.distancesq((float2)cell, opposite) < math.distancesq((float2)cell, home);

        internal static void Observe(DoctrineContext c)
        {
            var seen = c.Observation.Influence;
            var search = seen.FrontSearch ??= new AtlasFrontSearch(c);
            search.sweeps.Clear();
            var first = c.Observation.Search;
            if (!seen.Explored(first)) search.sweeps.Add((-1, first));
            // 先清除本轮能看清的旧址，再补回目视确认的核心。移动回波不能与旧址关联。
            for (int i = search.cores.Count - 1; i >= 0; i--)
                if (seen.Visible(search.cores[i].cell, c.Tick)) search.cores.RemoveAt(i);
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) == 0 || !contact.Core || contact.Health <= 0) continue;
                var cell = c.Cell(contact.Echo.Position);
                for (int i = search.cores.Count - 1; i >= 0; i--)
                    if (math.all(search.cores[i].cell == cell)) search.cores.RemoveAt(i);
                search.cores.Add((cell, c.Tick - 1));
            }
        }

        internal static bool TryLastSeen(DoctrineContext c, FriendlyUnit unit, Func<int2, bool> reachable, out int2 goal, out uint observedTick)
        {
            observedTick = 0;
            var seen = c.Observation.Influence;
            var search = seen.FrontSearch;
            for (int i = search.cores.Count - 1; i >= 0; i--)
            {
                (goal, observedTick) = search.cores[i];
                if (!seen.Visible(goal, c.Tick) && math.any(goal != c.Cell(unit.Pose.Position)) && reachable(goal)) return true;
            }
            goal = default;
            return false;
        }

        internal static bool TryGoal(DoctrineContext c, FriendlyUnit unit, Func<int2, bool> reachable, out int2 goal)
        {
            var seen = c.Observation.Influence;
            var search = seen.FrontSearch;
            foreach (var cell in search.starts)
                if (!seen.Explored(cell) && reachable(cell))
                {
                    goal = cell;
                    return true;
                }
            foreach (var cell in c.Observation.Deposits)
                if (!seen.Explored(cell) && search.EnemyHalf(cell) && reachable(cell))
                {
                    goal = cell;
                    return true;
                }

            // 未探明格可供所有能抵达的单位复用。其余结果限同型单位在同一连通区域内复用。
            int type = unit.Definition.Identity.CatalogIndex;
            foreach (var (owner, cell) in search.sweeps)
                if ((owner == -1 || owner == type) && reachable(cell))
                {
                    goal = cell;
                    return true;
                }

            var size = c.Map.Value.Size;
            var here = c.Cell(unit.Pose.Position);
            uint oldest = c.Tick;
            float bestDistance = float.PositiveInfinity;
            goal = default;
            for (int y = 0; y < size.y; y++)
            for (int x = 0; x < size.x; x++)
            {
                var cell = new int2(x, y);
                uint tick = seen.LastSeen(cell);
                if (tick >= c.Tick || tick > oldest || math.all(cell == here)) continue;
                float distance = math.distancesq((float2)cell, search.opposite);
                if (tick == oldest && distance >= bestDistance || !reachable(cell)) continue;
                oldest = tick;
                bestDistance = distance;
                goal = cell;
            }
            if (oldest < c.Tick) search.sweeps.Add((oldest == 0 ? -1 : type, goal));
            return oldest < c.Tick;
        }
    }
}

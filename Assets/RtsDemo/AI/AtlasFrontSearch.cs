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
        readonly List<int2> deposits = new();
        readonly List<int2> candidates = new();
        readonly uint seed;
        readonly List<(int type, int2 cell)> sweeps = new();

        AtlasFrontSearch(DoctrineContext c)
        {
            ref var map = ref c.Map.Value;
            seed = c.AtlasProfile.SearchOrderSeed;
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
            if (seed != 0) starts.Sort(CompareCells);
        }

        int CompareCells(int2 a, int2 b)
        {
            uint Hash(int2 cell) => math.hash(new uint3(seed, (uint)cell.x, (uint)cell.y));
            int order = Hash(a).CompareTo(Hash(b));
            return order != 0 ? order : a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x);
        }

        bool EnemyHalf(int2 cell) => math.distancesq((float2)cell, opposite) < math.distancesq((float2)cell, home);

        internal static void Observe(DoctrineContext c)
        {
            var seen = c.Observation.Influence;
            var search = seen.FrontSearch ??= new AtlasFrontSearch(c);
            search.deposits.Clear();
            foreach (var cell in c.Observation.Deposits)
                if (search.EnemyHalf(cell)) search.deposits.Add(cell);
            if (search.seed != 0) search.deposits.Sort(search.CompareCells);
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
            using var decision = DecisionProbe.Measure(DecisionModule.FrontSearch);
            var stats = decision.counter;
            var seen = c.Observation.Influence;
            var search = seen.FrontSearch;
            if (Pick(search.starts, out goal) || Pick(search.deposits, out goal)) return true;

            bool Pick(List<int2> tier, out int2 selected)
            {
                var candidates = search.candidates;
                candidates.Clear();
                foreach (var cell in tier)
                {
                    stats?.Candidate();
                    if (seen.Explored(cell)) { stats?.Reject(DecisionReject.Explored); continue; }
                    if (!reachable(cell)) { stats?.Reject(DecisionReject.Unreachable); continue; }
                    candidates.Add(cell);
                    if (search.seed == 0 || c.AtlasProfile.LaneSplitRatio <= 0f) break;
                }
                int index = 0;
                if (candidates.Count > 1)
                {
                    uint hash = math.hash(new uint2(search.seed, unit.Id));
                    if ((hash >> 8) / 16777216f < c.AtlasProfile.LaneSplitRatio)
                        index = 1 + (int)(hash % (uint)(candidates.Count - 1));
                }
                selected = candidates.Count == 0 ? default : candidates[index];
                return candidates.Count != 0;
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
                stats?.Candidate();
                if (tick >= c.Tick || tick > oldest) { stats?.Reject(DecisionReject.Recent); continue; }
                if (math.all(cell == here)) { stats?.Reject(DecisionReject.Stationary); continue; }
                float distance = math.distancesq((float2)cell, search.opposite);
                if (tick == oldest && distance >= bestDistance) { stats?.Reject(DecisionReject.Rank); continue; }
                if (!reachable(cell)) { stats?.Reject(DecisionReject.Unreachable); continue; }
                oldest = tick;
                bestDistance = distance;
                goal = cell;
            }
            if (oldest < c.Tick) search.sweeps.Add((oldest == 0 ? -1 : type, goal));
            return oldest < c.Tick;
        }
    }
}

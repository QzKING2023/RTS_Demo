using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 每席复用搜索空间。沿共享通行图寻找保卫矿区的站位，估计这条路上首次进入射程的时间。
    internal sealed class AtlasInterception
    {
        readonly int[] parent, queue;

        internal AtlasInterception(int area)
        {
            parent = new int[area];
            queue = new int[area];
        }

        internal bool Approach(DoctrineContext c, FriendlyUnit unit, int2 mine, float2 target, float reach, float deadline,
            out int2 goal, out float seconds)
        {
            int width = c.Map.Value.Size.x;
            int Index(int2 cell) => cell.y * width + cell.x;
            int2 Cell(int index) => new(index % width, index / width);
            var start = c.Cell(unit.Pose.Position);
            goal = start;
            seconds = 0;
            if (math.any(start < 0) || math.any(start >= c.Map.Value.Size)) return false;

            var def = unit.Definition;
            int source = Index(start), profile = c.Profiles[def.Identity.CatalogIndex].Offset;
            var departure = c.Terrain[profile + source];
            if (!departure.Allowed && def.Identity.Domain is CombatDomain.Air or CombatDomain.Submerged)
                departure = TraversalCell.Departure(ref c.Map.Value, def, unit.Pose.Position);
            float2 Point(int index) => index == source ? unit.Pose.Position : c.Center(Cell(index));
            bool InRange(int index) => math.distancesq(Point(index), target) <= reach * reach;

            // 优先在矿区近旁拦截。若岸线或断崖挡住近路，仍可从能开火的一侧支援。
            float radius = 2.5f * c.Map.Value.CellSize;
            var center = c.Center(mine);
            System.Array.Fill(parent, -1);
            parent[source] = source;
            queue[0] = source;
            int first = -1, best = -1, tail = 1;
            for (int head = 0; head < tail; head++)
            {
                int current = queue[head];
                var cell = Cell(current);
                if (InRange(current) && (current == source || !c.Observation.Influence.KnownDeposits.Contains(cell) &&
                    c.Free(def, Point(current), ignoreActor: unit.Id)))
                {
                    if (first < 0) first = current;
                    if (math.distancesq(Point(current), center) <= radius * radius)
                    {
                        best = current;
                        break;
                    }
                }
                var edges = current == source ? departure : c.Terrain[profile + current];
                for (int i = 0; i < 4; i++)
                {
                    if (!edges.CanCross(i)) continue;
                    var next = cell + TraversalCell.Direction(i);
                    int index = Index(next);
                    if (parent[index] != -1 ||
                        def.Identity.Domain != CombatDomain.Air && c.Structures.Contains(next)) continue;
                    parent[index] = current;
                    queue[tail++] = index;
                }
            }
            if (first < 0) return false;
            if (best < 0) best = first;
            seconds = TravelTime(best);
            // 朝矿心行军可能绕过更早能开火的位置。来不及时改去最先能拦截的地方。
            if (seconds > deadline && first != best)
            {
                best = first;
                seconds = TravelTime(first);
            }
            goal = Cell(best);
            return true;

            float TravelTime(int end)
            {
                if (InRange(source)) return 0;
                float length = 0;
                for (int i = end; i != source; i = parent[i])
                {
                    if (InRange(i)) length = 0;
                    length += math.distance(Point(parent[i]), Point(i));
                }
                return length / def.Combat.MoveSpeed;
            }
        }
    }
}

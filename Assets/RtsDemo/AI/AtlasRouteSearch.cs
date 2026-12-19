using System.Collections.Generic;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 各种任务各自决定何时结束搜索及如何使用路径。共用四邻次序和访问记录。
    internal sealed class AtlasRouteSearch
    {
        internal readonly int[] Parent, Queue;
        internal int Count { get; private set; }
        int width;

        internal AtlasRouteSearch(int area)
        {
            Parent = new int[area];
            Queue = new int[area];
        }

        internal void Begin(int rowWidth, int source)
        {
            width = rowWidth;
            System.Array.Fill(Parent, -1);
            Parent[source] = Queue[0] = source;
            Count = 1;
        }

        internal void Expand(int current, TraversalCell edges, HashSet<int2> structures,
            int occupiedGoal = -1, System.Predicate<int2> allow = null)
        {
            var cell = new int2(current % width, current / width);
            for (int direction = 0; direction < 4; direction++)
            {
                if (!edges.CanCross(direction)) continue;
                var next = cell + TraversalCell.Direction(direction);
                int index = next.y * width + next.x;
                if (Parent[index] != -1 || index != occupiedGoal && structures != null && structures.Contains(next) ||
                    allow != null && !allow(next)) continue;
                Parent[index] = current;
                Queue[Count++] = index;
            }
        }
    }
}

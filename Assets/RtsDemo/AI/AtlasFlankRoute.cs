using System.Collections.Generic;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 以上一次集结点到待查区域的方向为准。在中段分别尝试从两侧绕行，
    // 同时避开上轮真实接敌的位置。这里看的是公开地形和已知占位。
    internal sealed class AtlasFlankRoute
    {
        internal readonly int Number;
        internal readonly List<int2> Path = new();
        internal readonly int2 Turn, Check, Search;
        internal int Risk;
        internal bool Open => Path.Count > 0;

        internal AtlasFlankRoute(DoctrineContext c, FriendlyUnit scout, int2 home, int2 obstacle, int2 search, int side)
        {
            Number = side;
            Search = search;
            // 基地四邻可能已建满生产设施，不能从指挥官脚下判定全军无路可走。
            float2 axis = (float2)(Search - home);
            float half = math.length(axis) * .5f;
            axis = math.normalizesafe(axis);
            float2 outward = new float2(-axis.y, axis.x) * (side == 1 ? 1 : -1);
            // 刚出发就受阻时，原接敌点可能就是出发处。避让范围不能封死本队所有出口。
            float radius = math.clamp(math.distance((float2)home, obstacle) - 2, 0, 10);
            Turn = Check = math.clamp(home + (int2)math.round(axis * half + outward * 8), int2.zero, c.Map.Value.Size - 1);
            if (half < 5) return;

            int width = c.Map.Value.Size.x;
            int Index(int2 p) => p.y * width + p.x;
            int2 Cell(int i) => new(i % width, i / width);
            int count = c.Map.Value.Cells.Length;
            var parent = new int[count];
            System.Array.Fill(parent, -1);
            var queue = new int[count];
            int start = Index(home), end = Index(Search);
            int profile = c.Profiles[scout.Definition.Identity.CatalogIndex].Offset;
            parent[start] = queue[0] = start;
            int tail = 1;
            for (int head = 0; head < tail && parent[end] == -1; head++)
            {
                int current = queue[head];
                var edges = c.Terrain[profile + current];
                for (int direction = 0; direction < 4; direction++)
                {
                    if (!edges.CanCross(direction)) continue;
                    int2 next = Cell(current) + TraversalCell.Direction(direction);
                    int index = Index(next);
                    if (parent[index] != -1 || c.Structures.Contains(next) ||
                        math.distancesq((float2)next, obstacle) <= radius * radius) continue;
                    float2 step = (float2)(next - home);
                    if (math.abs(math.dot(step, axis) - half) <= 1 && math.dot(step, outward) < 8) continue;
                    parent[index] = current;
                    queue[tail++] = index;
                }
            }
            if (parent[end] < 0)
            {
                // 终点本身有建筑时，只能从已绕过中段且能靠近观察的空地查探。
                // 终点在原交战区内时，仍须在同一侧与原路保持足够距离。
                bool occupied = c.Structures.Contains(Search);
                bool avoided = math.distancesq((float2)Search, obstacle) <= radius * radius;
                if (!occupied && !avoided) return;
                float nearest = math.distancesq((float2)home, Search);
                float sight = scout.Definition.Combat.OpticalRange / c.Map.Value.CellSize;
                for (int i = 1; i < tail; i++)
                {
                    int2 point = Cell(queue[i]);
                    float2 offset = point - home;
                    if (math.dot(offset, axis) <= half + 1 || avoided && math.dot(offset, outward) < 8) continue;
                    float distance = math.distancesq((float2)point, Search);
                    if (distance >= nearest || occupied && distance > sight * sight) continue;
                    nearest = distance;
                    end = queue[i];
                }
                if (parent[end] < 0) return;
                Search = Cell(end);
            }
            for (int i = end; i != start; i = parent[i]) Path.Add(Cell(i));
            Path.Add(home);
            Path.Reverse();
            int turn = Path.FindIndex(p => math.dot((float2)(p - home), axis) >= half);
            Turn = Path[turn];
            Check = Path[math.max(turn, (Path.Count - 1) * 3 / 4)];
        }

        internal bool SamePath(AtlasFlankRoute other)
        {
            if (Path.Count != other.Path.Count) return false;
            for (int i = 0; i < Path.Count; i++)
                if (math.any(Path[i] != other.Path[i])) return false;
            return true;
        }

        internal void Assess(AtlasDispatch d, FriendlyUnit scout)
        {
            var c = d.Context;
            Risk = 0;
            if (!Open) return;
            foreach (var contact in d.Contacts)
            {
                float radius = 5 * c.Map.Value.CellSize;
                if ((contact.Mask & IntelMask.Optical) != 0)
                {
                    if (!c.Catalog.Value.TryGetById(contact.UnitId, out var enemy) ||
                        !LandCombatSystem.IsCandidate(enemy, scout.Definition, 0, contact.Mask)) continue;
                    radius = enemy.Weapon.Range + c.Map.Value.CellSize;
                }
                foreach (var point in Path)
                {
                    if (math.distancesq(contact.Position, c.Center(point)) > radius * radius) continue;
                    Risk++;
                    break;
                }
            }
        }
    }
}

using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 同一防区、同一通行图只从防区反向搜索一次。已知建筑变化后重建，
    // 不读取工地计划或隐藏单位。移动中的同伴仍由原有的局部避让处理。
    internal sealed class AtlasSupportRoutes
    {
        internal const int Radius = 3;
        readonly Dictionary<int, Field> fields = new();
        readonly HashSet<int2> structures = new();
        int[] queue;
        float2 site;
        int width;
        uint checkedTick;

        sealed class Field
        {
            internal readonly int[] Cost, Goal;

            internal Field(int size)
            {
                Cost = new int[size];
                Goal = new int[size];
            }
        }

        int Index(int2 cell) => cell.y * width + cell.x;
        int2 Cell(int index) => new(index % width, index / width);

        // 普通守军从防区内回查上次目视处。只看固定障碍，短暂绕过同伴不改变目的地。
        internal static int2 ObservationPost(DoctrineContext c, FriendlyUnit unit, float2 site, float2 lastSeen,
            int2 fallback)
        {
            var origin = c.Cell(site);
            float best = float.PositiveInfinity;
            for (int y = -Radius; y <= Radius; y++)
            for (int x = -Radius; x <= Radius; x++)
            {
                var cell = origin + new int2(x, y);
                if (math.any(cell < 0) || math.any(cell >= c.Map.Value.Size)) continue;
                var center = c.Center(cell);
                float distance = math.distancesq(center, lastSeen);
                if (distance >= best || math.distance(center, site) > Radius * c.Map.Value.CellSize ||
                    !c.Free(unit.Definition, center, structuresOnly: true) ||
                    math.any(DoctrinePlanning.ReachableGoal(c, unit, cell) != cell)) continue;
                fallback = cell;
                best = distance;
            }
            return fallback;
        }

        internal bool Estimate(DoctrineContext c, FriendlyUnit unit, float2 center, out int2 goal, out float seconds)
        {
            var position = unit.Pose.Position;
            var start = c.Cell(position);
            seconds = 0;
            goal = start;
            if (math.any(start < 0) || math.any(start >= c.Map.Value.Size)) return false;
            float step = c.Map.Value.CellSize;
            if (math.distance(position, center) <= Radius * step) return true;
            // 同一轮可能先评估一座无法接近的核心，再改看另一座据点。
            if (checkedTick != c.Tick || math.any(center != site))
            {
                checkedTick = c.Tick;
                if (math.any(center != site) || !structures.SetEquals(c.Structures))
                {
                    site = center;
                    structures.Clear();
                    structures.UnionWith(c.Structures);
                    fields.Clear();
                }
            }

            var def = unit.Definition;
            int profile = c.Profiles[def.Identity.CatalogIndex].Offset;
            if (!fields.TryGetValue(profile, out var field))
            {
                width = c.Map.Value.Size.x;
                queue ??= new int[c.Map.Value.Cells.Length];
                field = new Field(queue.Length);
                Fill(c, field, profile, def.Identity.Domain == CombatDomain.Air);
                fields.Add(profile, field);
            }
            int source = Index(start);
            var departure = c.Terrain[profile + source];
            if (!departure.Allowed && def.Identity.Domain is CombatDomain.Air or CombatDomain.Submerged)
                departure = TraversalCell.Departure(ref c.Map.Value, def, position);

            // 从实际位置走到下一个格心。若所在格的中心已在圈内，仍须走到那里才算到达。
            float length = field.Cost[source] == 0 ? math.distance(position, c.Center(start)) : float.PositiveInfinity;
            for (int direction = 0; direction < 4; direction++)
            {
                if (!departure.CanCross(direction)) continue;
                var next = start + TraversalCell.Direction(direction);
                int i = Index(next);
                if (field.Cost[i] < 0) continue;
                float distance = math.distance(position, c.Center(next)) + step * field.Cost[i];
                if (distance >= length) continue;
                length = distance;
                goal = Cell(field.Goal[i]);
            }
            if (!math.isfinite(length)) return false;
            seconds = length / def.Combat.MoveSpeed;
            return true;
        }

        void Fill(DoctrineContext c, Field field, int profile, bool air)
        {
            int count = 0;
            System.Array.Fill(field.Cost, -1);
            if (!air)
                foreach (var obstacle in structures)
                    field.Cost[Index(obstacle)] = -2;
            var origin = c.Cell(site);
            for (int y = -Radius; y <= Radius; y++)
            for (int x = -Radius; x <= Radius; x++)
            {
                var cell = origin + new int2(x, y);
                if (math.any(cell < 0) || math.any(cell >= c.Map.Value.Size) ||
                    math.distance(c.Center(cell), site) > Radius * c.Map.Value.CellSize) continue;
                int i = Index(cell);
                if (field.Cost[i] != -1 || !c.Terrain[profile + i].Allowed) continue;
                field.Cost[i] = 0;
                field.Goal[i] = i;
                queue[count++] = i;
            }
            for (int head = 0; head < count; head++)
            {
                int i = queue[head];
                var cell = Cell(i);
                for (int d = 0; d < 4; d++)
                {
                    var previous = cell + TraversalCell.Direction(d);
                    if (math.any(previous < 0) || math.any(previous >= c.Map.Value.Size)) continue;
                    int j = Index(previous);
                    if (field.Cost[j] != -1 || !c.Terrain[profile + j].CanCross((d + 2) % 4)) continue;
                    field.Cost[j] = field.Cost[i] + 1;
                    field.Goal[j] = field.Goal[i];
                    queue[count++] = j;
                }
            }
        }
    }
}

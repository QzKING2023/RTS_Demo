using System.Collections.Generic;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal AtlasColossusRoute ColossusRoute;
    }

    public enum AtlasColossusPassage : byte { NoExit, NoRoute, Open }

    // 选厂时从射击阵地回查距离，交付后从实际位置找下一步。
    // 两次搜索只复用数组，不跨决策保留障碍或敌情。
    public sealed class AtlasColossusRoute
    {
        public const ushort Product = 122;
        readonly int[] labels, queue;
        readonly int width;
        int count, generation;

        AtlasColossusRoute(int2 size)
        {
            width = size.x;
            labels = new int[size.x * size.y];
            queue = new int[labels.Length];
        }

        static AtlasColossusRoute Begin(DoctrineContext c)
        {
            var memory = c.Observation.Influence.Tactics;
            var search = memory?.ColossusRoute ?? new AtlasColossusRoute(c.Map.Value.Size);
            if (memory != null) memory.ColossusRoute = search;
            System.Array.Fill(search.labels, -1);
            search.count = 0;
            search.generation++;
            return search;
        }

        int Index(int2 cell) => cell.y * width + cell.x;
        int2 Cell(int index) => new(index % width, index / width);

        public static AtlasColossusPassage CheckExit(DoctrineContext c, FriendlyUnit factory,
            AtlasTacticalObservation target, out float2 exit, out float seconds, uint ignoreOrder = 0) =>
            new Approach(c, target).Exit(factory, out exit, out seconds, ignoreOrder);

        // 每个目标仅在本轮生产决策中使用。只扩展到能比较当前母厂所有最近出口的那一层，
        // 较远的母厂从这里接着查，不重复走过已知路段。目标为空时查回防通路。
        internal sealed class Approach
        {
            readonly DoctrineContext c;
            readonly AtlasTacticalObservation? sight;
            readonly List<int> exits = new();
            AtlasColossusRoute map;
            List<UnitOccupancy> obstacles;
            int head, generation;

            internal Approach(DoctrineContext context, AtlasTacticalObservation? target)
            {
                c = context;
                sight = target;
            }

            internal AtlasColossusPassage Exit(FriendlyUnit factory, out float2 exit, out float seconds,
                uint ignoreOrder = 0, float2? blocked = null)
            {
                exit = default;
                seconds = 0;
                if (factory.Seat != c.Seat.SeatIndex || !factory.Definition.Identity.IsUniversalFactory ||
                    !c.Catalog.Value.TryGetById(Product, out var def)) return AtlasColossusPassage.NoExit;
                // 结算只告知出口受阻。即使本席看不清阻挡者，也不要选回同一处。
                if (blocked is null && ignoreOrder != 0 && c.Active(ignoreOrder, out var order) && order.ExitBlocked)
                    blocked = order.Position;
                float reach = factory.Definition.Economy.WorkRange;
                int radius = (int)math.ceil(reach / c.Map.Value.CellSize);
                var origin = c.Cell(factory.Pose.Position);
                exits.Clear();
                bool free = false;
                for (int y = -radius; y <= radius; y++)
                for (int x = -radius; x <= radius; x++)
                {
                    var cell = origin + new int2(x, y);
                    var point = c.Center(cell);
                    if (math.distancesq(point, factory.Pose.Position) > reach * reach ||
                        blocked is { } old && math.all(point == old) || !c.Free(def, point, ignoreOrder)) continue;
                    free = true;
                    if (c.Observation.Influence.Explored(cell)) exits.Add(c.Observation.Influence.Index(cell));
                }
                if (!free) return AtlasColossusPassage.NoExit;
                if (exits.Count == 0 || sight is { } target && !target.StationaryCore(c))
                    return AtlasColossusPassage.NoRoute;
                // 若中间为另一处目标临时借用了数组，就不能把它的结果当作本方向的距离。
                if (map == null || generation != map.generation) Seed(def);
                int best = int.MaxValue;
                while (true)
                {
                    foreach (int index in exits)
                    {
                        int steps = map.labels[index];
                        if (steps < 0 || steps >= best) continue;
                        best = steps;
                        exit = c.Center(map.Cell(index));
                    }
                    if (best != int.MaxValue) break;
                    if (head == map.count) return AtlasColossusPassage.NoRoute;
                    Expand(def);
                }
                seconds = best * c.Map.Value.CellSize / def.Combat.MoveSpeed;
                return AtlasColossusPassage.Open;
            }

            void Seed(UnitDefinitionBlob def)
            {
                map = Begin(c);
                generation = map.generation;
                head = 0;
                obstacles = Obstacles(c);
                var goal = sight?.Position ?? c.Center(c.Observation.Home);
                float reach = sight.HasValue ? def.Weapon.Range : 3 * c.Map.Value.CellSize;
                int radius = (int)math.ceil(reach / c.Map.Value.CellSize);
                var origin = c.Cell(goal);
                for (int y = -radius; y <= radius; y++)
                for (int x = -radius; x <= radius; x++)
                {
                    var cell = origin + new int2(x, y);
                    var point = c.Center(cell);
                    if (math.any(cell < 0) || math.any(cell >= c.Map.Value.Size) ||
                        math.distancesq(point, goal) > reach * reach || !c.Observation.Influence.Explored(cell) ||
                        !c.Free(def, point, structuresOnly: true) ||
                        sight is { } target && !CanAim(c, def, point, target)) continue;
                    int index = map.Index(cell);
                    map.labels[index] = 0;
                    map.queue[map.count++] = index;
                }
            }

            void Expand(UnitDefinitionBlob def)
            {
                int offset = c.Profiles[def.Identity.CatalogIndex].Offset;
                int end = map.count;
                for (; head < end; head++)
                {
                    int i = map.queue[head];
                    var cell = map.Cell(i);
                    for (int d = 0; d < 4; d++)
                    {
                        var previous = cell - TraversalCell.Direction(d);
                        if (math.any(previous < 0) || math.any(previous >= c.Map.Value.Size)) continue;
                        int j = map.Index(previous);
                        // 反向搜索仍按从出口到阵地的方向检查地形边和整段占地。
                        if (map.labels[j] >= 0 || !c.Terrain[offset + j].CanCross(d) ||
                            !c.Observation.Influence.Explored(previous) ||
                            !Clear(c, def, c.Center(previous), c.Center(cell), obstacles, requireFreeStart: true)) continue;
                        map.labels[j] = map.labels[i] + 1;
                        map.queue[map.count++] = j;
                    }
                }
            }
        }

        // 实际行军只下达下一步。进入下一格后，重新从真实位置检查转弯、道路和射界。
        // 目标为空时是本土遇袭，回到己方核心附近，不沿用原来的集火坐标。
        internal static bool NextStep(DoctrineContext c, FriendlyUnit unit, AtlasTacticalObservation? sight,
            out int2 next, out float seconds)
        {
            var position = unit.Pose.Position;
            next = c.Cell(position);
            seconds = 0;
            if (math.any(next < 0) || math.any(next >= c.Map.Value.Size) ||
                sight.HasValue && !sight.Value.StationaryCore(c)) return false;
            var search = Begin(c);
            int start = search.Index(next);
            search.labels[start] = search.queue[search.count++] = start;
            int end = search.Find(c, unit.Definition, sight, unit);
            if (end < 0) return false;
            int steps = 0;
            while (search.labels[end] != start)
            {
                steps++;
                end = search.labels[end];
            }
            next = search.Cell(end);
            seconds = (math.distance(position, c.Center(next)) + steps * c.Map.Value.CellSize) /
                unit.Definition.Combat.MoveSpeed;
            return true;
        }

        static List<UnitOccupancy> Obstacles(DoctrineContext c, FriendlyUnit unit = default)
        {
            // 投资前只看固定障碍，交付后还要绕开近处正在通行的车辆。
            float nearby = 3 * c.Map.Value.CellSize;
            bool Traffic(float2 point) => unit.Id != 0 && math.distancesq(unit.Pose.Position, point) <= nearby * nearby;
            var obstacles = new List<UnitOccupancy>();
            foreach (var ally in c.Allies)
                if (ally.Id != unit.Id && (ally.Definition.Identity.IsStructure || Traffic(ally.Pose.Position)))
                    obstacles.Add(new UnitOccupancy(ally.Definition, ally.Pose));
            foreach (var contact in c.Observation.Contacts)
                if ((contact.Echo.Mask & IntelMask.Optical) != 0 &&
                    (contact.Structure || Traffic(contact.Echo.Position)))
                    obstacles.Add(contact.Occupancy);
            return obstacles;
        }

        static bool CanAim(DoctrineContext c, UnitDefinitionBlob def, float2 point, AtlasTacticalObservation target) =>
            UnitPlacement.TryPlace(ref c.Map.Value, def, point, out float elevation) &&
            target.CanFocus(c, new FriendlyUnit
            {
                Definition = def, Pose = new UnitPose { Position = point, Elevation = elevation }
            });

        int Find(DoctrineContext c, UnitDefinitionBlob def, AtlasTacticalObservation? sight, FriendlyUnit unit)
        {
            var obstacles = Obstacles(c, unit);
            int offset = c.Profiles[def.Identity.CatalogIndex].Offset;
            var goal = sight?.Position ?? c.Center(c.Observation.Home);
            float reach = sight.HasValue ? def.Weapon.Range : 3 * c.Map.Value.CellSize;
            int fallback = -1;
            float nearest = math.distancesq(unit.Pose.Position, goal);
            for (int head = 0; head < count; head++)
            {
                int current = queue[head];
                var cell = Cell(current);
                var center = c.Center(cell);
                var from = head == 0 ? unit.Pose.Position : center;
                float remaining = math.distancesq(center, goal);
                // 敌方核心必须有完整通路。回防时若道路还没全部探明，先向本席基地靠拢。
                if (!sight.HasValue && head > 0 && remaining < nearest)
                {
                    fallback = current;
                    nearest = remaining;
                }
                if (remaining <= reach * reach &&
                    (math.all(from == center) || Clear(c, def, from, center, obstacles)) &&
                    (!sight.HasValue || CanAim(c, def, center, sight.Value)))
                    return current;

                var edges = c.Terrain[offset + current];
                for (int direction = 0; direction < 4; direction++)
                {
                    if (!edges.CanCross(direction)) continue;
                    var next = cell + TraversalCell.Direction(direction);
                    int index = Index(next);
                    if (labels[index] != -1 || !c.Observation.Influence.Explored(next) ||
                        !Clear(c, def, from, c.Center(next), obstacles)) continue;
                    labels[index] = current;
                    queue[count++] = index;
                }
            }
            return fallback;
        }

        static bool Clear(DoctrineContext c, UnitDefinitionBlob def, float2 from, float2 to,
            List<UnitOccupancy> obstacles, bool requireFreeStart = false)
        {
            // 陆军共享的通行图只检查格心。宽底盘还要核实整段途中跨到的相邻坡道和岸线。
            if (!UnitPlacement.Sweep(ref c.Map.Value, def, from, to).Allowed) return false;
            var body = new UnitOccupancy(def, new UnitPose { Position = from });
            // 实际行军时允许从重叠处挪开。反查路线时不应假定巨像能站在建筑里。
            foreach (var obstacle in obstacles)
                if (requireFreeStart && body.Conflicts(obstacle) || body.Sweep(ref c.Map.Value, to, obstacle, out _))
                    return false;
            return true;
        }
    }
}

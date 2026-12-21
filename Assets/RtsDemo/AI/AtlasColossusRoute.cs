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

    // 从所有可用出口同时出发，按最少步数选择能开火的阵地。
    // 每席只复用搜索用的数组，不跨决策保留障碍、敌军身份或高度。
    public sealed class AtlasColossusRoute
    {
        internal const ushort Product = 122;
        readonly int[] parent, queue;
        readonly int width;
        int count;

        AtlasColossusRoute(int2 size)
        {
            width = size.x;
            parent = new int[size.x * size.y];
            queue = new int[parent.Length];
        }

        static AtlasColossusRoute Begin(DoctrineContext c)
        {
            var memory = c.Observation.Influence.Tactics;
            var search = memory?.ColossusRoute ?? new AtlasColossusRoute(c.Map.Value.Size);
            if (memory != null) memory.ColossusRoute = search;
            System.Array.Fill(search.parent, -1);
            search.count = 0;
            return search;
        }

        int Index(int2 cell) => cell.y * width + cell.x;
        int2 Cell(int index) => new(index % width, index / width);

        void Start(int2 cell)
        {
            int index = Index(cell);
            parent[index] = queue[count++] = index;
        }

        internal static bool TryExit(DoctrineContext c, FriendlyUnit factory, AtlasTacticalObservation target,
            out float2 exit, out float seconds, uint ignoreOrder = 0) =>
            CheckExit(c, factory, target, out exit, out seconds, ignoreOrder) == AtlasColossusPassage.Open;

        public static AtlasColossusPassage CheckExit(DoctrineContext c, FriendlyUnit factory,
            AtlasTacticalObservation target, out float2 exit, out float seconds, uint ignoreOrder = 0)
        {
            exit = default;
            seconds = 0;
            if (factory.Seat != c.Seat.SeatIndex || !factory.Definition.Identity.IsUniversalFactory ||
                !c.Catalog.Value.TryGetById(Product, out var def)) return AtlasColossusPassage.NoExit;

            // 结算只告知出口受阻。即使本席看不清阻挡者，也不要选回同一处。
            float2? blocked = null;
            if (ignoreOrder != 0 && c.Active(ignoreOrder, out var order) && order.ExitBlocked)
                blocked = order.Position;
            var search = Begin(c);
            float reach = factory.Definition.Economy.WorkRange;
            int radius = (int)math.ceil(reach / c.Map.Value.CellSize);
            var origin = c.Cell(factory.Pose.Position);
            bool free = false;
            for (int y = -radius; y <= radius; y++)
            for (int x = -radius; x <= radius; x++)
            {
                var cell = origin + new int2(x, y);
                var point = c.Center(cell);
                if (math.distancesq(point, factory.Pose.Position) > reach * reach ||
                    blocked is { } old && math.all(point == old) || !c.Free(def, point, ignoreOrder)) continue;
                free = true;
                if (c.Observation.Influence.Explored(cell)) search.Start(cell);
            }
            if (!free) return AtlasColossusPassage.NoExit;
            if (search.count == 0 || !target.StationaryCore(c)) return AtlasColossusPassage.NoRoute;
            int end = search.Find(c, def, target);
            if (end < 0) return AtlasColossusPassage.NoRoute;
            int steps = 0;
            for (; search.parent[end] != end; end = search.parent[end]) steps++;
            exit = c.Center(search.Cell(end));
            seconds = steps * c.Map.Value.CellSize / def.Combat.MoveSpeed;
            return AtlasColossusPassage.Open;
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
            search.Start(next);
            int end = search.Find(c, unit.Definition, sight, unit);
            if (end < 0) return false;
            int steps = 0;
            while (search.parent[end] != search.queue[0])
            {
                steps++;
                end = search.parent[end];
            }
            next = search.Cell(end);
            seconds = (math.distance(position, c.Center(next)) + steps * c.Map.Value.CellSize) /
                unit.Definition.Combat.MoveSpeed;
            return true;
        }

        int Find(DoctrineContext c, UnitDefinitionBlob def, AtlasTacticalObservation? sight, FriendlyUnit unit = default)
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
            int offset = c.Profiles[def.Identity.CatalogIndex].Offset;
            var target = sight.GetValueOrDefault();
            UnitDefinitionBlob core = default;
            if (sight.HasValue && !c.Catalog.Value.TryGetById(target.UnitId, out core)) return -1;
            var observed = new UnitPose { Position = target.Position, Elevation = target.Elevation };
            var goal = sight.HasValue ? target.Position : c.Center(c.Observation.Home);
            float reach = sight.HasValue ? def.Weapon.Range : nearby;
            int fallback = -1;
            float nearest = math.distancesq(unit.Pose.Position, goal);
            for (int head = 0; head < count; head++)
            {
                int current = queue[head];
                var cell = Cell(current);
                var center = c.Center(cell);
                var from = head == 0 && unit.Id != 0 ? unit.Pose.Position : center;
                float remaining = math.distancesq(center, goal);
                // 敌方核心必须有完整通路。回防时若道路还没全部探明，先向本席基地靠拢。
                if (!sight.HasValue && head > 0 && remaining < nearest)
                {
                    fallback = current;
                    nearest = remaining;
                }
                if (remaining <= reach * reach &&
                    (math.all(from == center) || Clear(c, def, from, center, obstacles)) &&
                    (!sight.HasValue || UnitPlacement.TryPlace(ref c.Map.Value, def, center, out float elevation) &&
                        LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, def,
                            new UnitPose { Position = center, Elevation = elevation }, core, observed, target.Mask)))
                    return current;

                var edges = c.Terrain[offset + current];
                for (int direction = 0; direction < 4; direction++)
                {
                    if (!edges.CanCross(direction)) continue;
                    var next = cell + TraversalCell.Direction(direction);
                    int index = Index(next);
                    if (parent[index] != -1 || !c.Observation.Influence.Explored(next) ||
                        !Clear(c, def, from, c.Center(next), obstacles)) continue;
                    parent[index] = current;
                    queue[count++] = index;
                }
            }
            return fallback;
        }

        static bool Clear(DoctrineContext c, UnitDefinitionBlob def, float2 from, float2 to,
            List<UnitOccupancy> obstacles)
        {
            // 陆军共享的通行图只检查格心。宽底盘还要核实整段途中跨到的相邻坡道和岸线。
            if (!UnitPlacement.Sweep(ref c.Map.Value, def, from, to).Allowed) return false;
            var body = new UnitOccupancy(def, new UnitPose { Position = from });
            foreach (var obstacle in obstacles)
                if (body.Sweep(ref c.Map.Value, to, obstacle, out _)) return false;
            return true;
        }
    }
}

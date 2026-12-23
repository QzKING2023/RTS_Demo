using System.Collections.Generic;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum AtlasColossusPassage : byte { NoExit, NoRoute, Open }

    // 从射击阵地反查巨像能否通过已探明的道路离开母厂。
    public sealed class AtlasColossusRoute
    {
        public const ushort Product = 122;
        readonly int[] labels, queue;
        readonly int width;
        int count;

        AtlasColossusRoute(int2 size)
        {
            width = size.x;
            labels = new int[size.x * size.y];
            queue = new int[labels.Length];
        }

        static AtlasColossusRoute Begin(DoctrineContext c)
        {
            var search = new AtlasColossusRoute(c.Map.Value.Size);
            System.Array.Fill(search.labels, -1);
            search.count = 0;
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
            int head;

            internal Approach(DoctrineContext context, AtlasTacticalObservation? target)
            {
                c = context;
                sight = target;
            }

            internal AtlasColossusPassage Exit(FriendlyUnit factory, out float2 exit, out float seconds,
                uint ignoreOrder = 0, float2? blocked = null)
            {
#if UNITY_EDITOR
                using var profileScope = HeadlessDiagnostics.Measure(ManagedStage.AtlasColossusRoute);
#endif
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
                    // 完工后才能潜渡，开工时整个底盘仍须落在干地上。
                    if (!BuildingGrid.FitsColossus(ref c.Map.Value, UnitPlacement.At(ref c.Map.Value, def, point))) continue;
                    free = true;
                    if (c.Observation.Influence.Explored(cell)) exits.Add(c.Observation.Influence.Index(cell));
                }
                if (!free) return AtlasColossusPassage.NoExit;
                if (exits.Count == 0 || sight is { } target && !target.StationaryCore(c))
                    return AtlasColossusPassage.NoRoute;
                if (map == null) Seed(def);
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
                            !Clear(c, def, c.Center(previous), c.Center(cell), obstacles)) continue;
                        map.labels[j] = map.labels[i] + 1;
                        map.queue[map.count++] = j;
                    }
                }
            }
        }

        static List<UnitOccupancy> Obstacles(DoctrineContext c)
        {
            var obstacles = new List<UnitOccupancy>();
            foreach (var ally in c.Allies)
                if (ally.Definition.Identity.IsStructure)
                    obstacles.Add(new UnitOccupancy(ally.Definition, ally.Pose));
            foreach (var contact in c.Observation.Contacts)
                if ((contact.Echo.Mask & IntelMask.Optical) != 0 && contact.Structure)
                    obstacles.Add(contact.Occupancy);
            return obstacles;
        }

        static bool CanAim(DoctrineContext c, UnitDefinitionBlob def, float2 point, AtlasTacticalObservation target) =>
            UnitPlacement.TryPlace(ref c.Map.Value, def, point, out float elevation) &&
            elevation - def.Space.HalfHeight >= c.Map.Value.WaterY &&
            target.CanFocus(c, new FriendlyUnit
            {
                Definition = def, Pose = new UnitPose { Position = point, Elevation = elevation }
            });

        static bool Clear(DoctrineContext c, UnitDefinitionBlob def, float2 from, float2 to,
            List<UnitOccupancy> obstacles)
        {
            // 陆军共享的通行图只检查格心。宽底盘还要核实整段途中跨到的相邻坡道和岸线。
            if (!UnitPlacement.Sweep(ref c.Map.Value, def, from, to).Allowed) return false;
            var body = new UnitOccupancy(def, new UnitPose { Position = from });
            foreach (var obstacle in obstacles)
                if (body.Conflicts(obstacle) || body.Sweep(ref c.Map.Value, to, obstacle, out _))
                    return false;
            return true;
        }
    }
}

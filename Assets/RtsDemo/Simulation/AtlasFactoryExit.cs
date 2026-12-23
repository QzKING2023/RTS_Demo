using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // 只存在于已经交付、底盘还没驶出厂区的单位上。离厂目标独立于普通调度指令。
    public struct FactoryEgress : IComponentData
    {
        public uint OrderId, ProducerId;
        public float2 Waypoint, Rally;
    }

    // 离厂后仅追踪集结任务的实际到达时间，不限制调度或战斗。
    public struct FactoryRally : IComponentData
    {
        public uint OrderId;
        public float2 Destination;
    }

    // 报价只查不可变的地形。交付使用同一套起步位和扫掠，再叠加当前实体与同刻预留位置。
    public static class AtlasFactoryExit
    {
        public struct Obstacle
        {
            public UnitOccupancy Body;
            public BuildingFootprint Box;
            public byte Seat;
            public ushort Type;
            public bool IsStructure;
            public int Group;
            public uint Id;

            public Obstacle(uint id, byte seat, in UnitDefinitionBlob def, in UnitPose pose, float cellSize)
            {
                Id = id;
                Type = def.Identity.UnitId;
                IsStructure = def.Identity.IsStructure;
                Seat = seat;
                Body = new UnitOccupancy(def, pose);
                Group = 0;
                Box = def.Identity.IsStructure && def.Identity.Faction == Faction.Atlas &&
                      def.Identity.Domain != CombatDomain.Air
                    ? BuildingGrid.At(def.Identity.UnitId, pose.Position, cellSize) : default;
            }
        }

        // 只给同席、正交相连的那一片地面建筑编号。集团号仅在当前快照内使用。
        internal static int Connect(NativeList<Obstacle> obstacles, int seed)
        {
            var first = obstacles[seed];
            if (first.Group != 0) return first.Group;
            int group = seed + 1;
            obstacles.ElementAt(seed).Group = group;
            using var pending = new NativeList<int>(Allocator.Temp);
            pending.Add(seed);
            for (int head = 0; head < pending.Length; head++)
            {
                var source = obstacles[pending[head]].Box;
                for (int i = 0; i < obstacles.Length; i++)
                {
                    ref var candidate = ref obstacles.ElementAt(i);
                    if (candidate.Group != 0 || candidate.Seat != first.Seat || candidate.Box.Side == 0 ||
                        source.SharedEdges(candidate.Box) <= 0) continue;
                    candidate.Group = group;
                    pending.Add(i);
                }
            }
            return group;
        }

        // 空的障碍列表只用于开工和部署复查，不能从报价猜出迷雾里的单位。
        public static bool CanStart(ref MapBlueprintBlob map, ushort producerType, float2 center,
            in UnitDefinitionBlob product)
        {
            var box = BuildingGrid.At(producerType, center, map.CellSize);
            return TryLaunch(ref map, box, center, product, default, 0, out _, out _);
        }

        // Planning supplies only known buildings. Group labels are scratch data and
        // must be recomputed after each hypothetical placement.
        public static bool HasBuildingExit(ref MapBlueprintBlob map, NativeList<Obstacle> buildings,
            int source, in UnitDefinitionBlob product)
        {
            for (int i = 0; i < buildings.Length; i++) buildings.ElementAt(i).Group = 0;
            int group = Connect(buildings, source);
            var box = buildings[source].Box;
            return TryLaunch(ref map, box, box.Center(map.CellSize), product, buildings, group, out _, out _);
        }

        internal static bool TryLaunch(ref MapBlueprintBlob map, BuildingFootprint factory, float2 rally,
            in UnitDefinitionBlob product, NativeList<Obstacle> obstacles, int group,
            out UnitPose pose, out float2 waypoint)
        {
            pose = default;
            waypoint = default;
            float scale = map.CellSize / 3f;
            float2 center = factory.Center(map.CellSize);
            int edge = factory.Side / 2;
            bool naval = product.Identity.Domain is CombatDomain.SeaSurface or CombatDomain.Submerged;
            // 大型船体可以在紧邻厂边的水面下水，不能越过一条陆地去找另一片水。
            int last = naval ? edge + (int)math.ceil(product.ChassisRadius / scale + .5f) : edge;
            for (int ring = 0; ring <= last; ring++)
            for (int z = -ring; z <= ring; z++)
            for (int x = -ring; x <= ring; x++)
            {
                if (math.max(math.abs(x), math.abs(z)) != ring) continue;
                if (ring > edge && math.min(math.abs(x), math.abs(z)) > edge) continue;
                float2 start = center + new float2(x, z) * scale;
                if (ring > edge)
                {
                    float2 normal = math.normalizesafe(new float2(math.abs(x) > edge ? x : 0, math.abs(z) > edge ? z : 0));
                    float2 shore = start - normal * ((ring - edge - .5f) * scale - .001f);
                    if (!MapQuery.TryGetSurfaceHeight(ref map, shore, out float bed) || bed >= map.WaterY ||
                        !DomainMovement.Clear(ref map, shore, start, 0, CombatDomain.SeaSurface)) continue;
                }
                var site = UnitPlacement.At(ref map, product, start);
                if (!site.Allowed || !Supported(product, site, map.WaterY)) continue;
                var body = new UnitOccupancy(product, site);
                if (Blocked(ref map, body, start, obstacles, group, -1)) continue;
                if (!Route(ref map, factory, product, body.Pose, rally, obstacles, group, -1, out waypoint)) continue;
                pose = body.Pose;
                return true;
            }
            return false;
        }

        private struct Node
        {
            public int2 Offset;
            public int Depth;
            public float2 First;
            public bool Outside;
        }

        // 从厂内起点沿建筑格找最短出口。底盘离开后只能继续走普通通路，
        // 所以隔着空隙的建筑和被完全封住的小院都不能用作捷径。
        internal static bool Route(ref MapBlueprintBlob map, BuildingFootprint factory, in UnitDefinitionBlob product,
            UnitPose pose, float2 rally, NativeList<Obstacle> obstacles, int group, int self, out float2 waypoint)
        {
            waypoint = pose.Position;
            float scale = map.CellSize / 3f;
            float radius = product.ChassisRadius;
            int2 lo = factory.Min, hi = factory.Max;
            if (group != 0)
                for (int i = 0; i < obstacles.Length; i++)
                {
                    ref var other = ref obstacles.ElementAt(i);
                    if (other.Group != group) continue;
                    lo = math.min(lo, other.Box.Min);
                    hi = math.max(hi, other.Box.Max);
                }
            float2 min = (float2)lo * scale - radius;
            float2 max = (float2)hi * scale + radius;
            using var nodes = new NativeList<Node>(32, Allocator.Temp);
            using var seen = new NativeParallelHashMap<int2, byte>(64, Allocator.Temp);
            nodes.Add(new Node { Outside = !Touches(factory, obstacles, group, pose.Position, radius, map.CellSize) });
            seen.TryAdd(default, 0);
            int best = int.MaxValue;
            float nearest = float.PositiveInfinity;
            for (int head = 0; head < nodes.Length; head++)
            {
                var node = nodes[head];
                if (node.Depth >= best) break;
                var from = pose.Position + (float2)node.Offset * scale;
                for (int direction = 0; direction < 4; direction++)
                {
                    int2 offset = node.Offset + TraversalCell.Direction(direction);
                    if (seen.ContainsKey(offset)) continue;
                    var to = pose.Position + (float2)offset * scale;
                    var site = UnitPlacement.Sweep(ref map, product, from, to);
                    if (!site.Allowed || !Supported(product, site, map.WaterY)) continue;
                    bool outside = !Touches(factory, obstacles, group, to, radius, map.CellSize);
                    if (node.Outside && !outside) continue;
                    var candidate = new UnitOccupancy(product, site);
                    if (Blocked(ref map, candidate, from, obstacles, node.Outside ? 0 : group, self)) continue;
                    seen.TryAdd(offset, 0);
                    float2 first = node.Depth == 0 ? to : node.First;
                    // 找到厂区外围后还须有一段普通通行空间。静态报价同样会排除孤立泊位。
                    if (outside && node.Outside && math.any(to < min | to > max) &&
                        LeadsOutside(obstacles, candidate, map.CellSize))
                    {
                        if (group == 0) return true;
                        float score = math.distancesq(to, rally);
                        if (score < nearest)
                        {
                            best = node.Depth + 1;
                            nearest = score;
                            waypoint = first;
                        }
                    }
                    else nodes.Add(new Node { Offset = offset, Depth = node.Depth + 1,
                        First = first, Outside = outside });
                }
            }
            return best != int.MaxValue;
        }

        // 独立围墙与工厂之间可能隔着空地。四向都还被建筑遮住时继续沿普通通路搜索，
        // 直到找到通往外围的开口，或把院子里的格子全部走完。移动单位仍按每段实际扫掠处理。
        private static bool LeadsOutside(NativeList<Obstacle> obstacles, in UnitOccupancy body, float cellSize)
        {
            if (!obstacles.IsCreated || body.Domain is CombatDomain.Air or CombatDomain.Submerged) return true;
            bool2 negative = default, positive = default;
            for (int i = 0; i < obstacles.Length; i++)
            {
                ref var item = ref obstacles.ElementAt(i);
                if (item.Box.Side == 0) continue;
                float2 delta = item.Body.Pose.Position - body.Pose.Position;
                bool2 across = math.abs(delta.yx) < item.Box.Side * cellSize / 6f + body.Radius;
                negative |= across & (delta < 0);
                positive |= across & (delta > 0);
                if (math.all(negative & positive)) return false;
            }
            return true;
        }

        private static bool Supported(in UnitDefinitionBlob product, in UnitSite site, float water) =>
            product.Identity.Domain != CombatDomain.Land || product.Identity.IsAmphibious ||
            product.Identity.Hover || site.TerrainY >= water;

        private static bool Touches(BuildingFootprint factory, NativeList<Obstacle> obstacles, int group,
            float2 position, float radius, float cellSize)
        {
            if (group == 0) return factory.Intersects(position, radius, cellSize);
            for (int i = 0; i < obstacles.Length; i++)
            {
                ref var other = ref obstacles.ElementAt(i);
                if (other.Group == group && other.Box.Intersects(position, radius, cellSize)) return true;
            }
            return false;
        }

        // 选出口与实际移动共用同一条穿行规则。起降通道始终对空中单位保留。
        internal static bool MayPass(int group, int otherGroup, bool building, bool reservesLowAir, CombatDomain domain) =>
            group != 0 && group == otherGroup && building && !(reservesLowAir && domain == CombatDomain.Air);

        private static bool Blocked(ref MapBlueprintBlob map, in UnitOccupancy end, float2 from,
            NativeList<Obstacle> obstacles, int group, int self)
        {
            if (!obstacles.IsCreated) return false;
            for (int i = 0; i < obstacles.Length; i++)
            {
                ref var item = ref obstacles.ElementAt(i);
                if (i == self || MayPass(group, item.Group, item.Box.Side != 0,
                    item.Body.ReservesLowAir, end.Domain)) continue;
                if (end.Conflicts(item.Body, map.CellSize) ||
                    math.any(end.Pose.Position != from) && end.Sweep(ref map, from, item.Body, out _)) return true;
            }
            return false;
        }
    }
}

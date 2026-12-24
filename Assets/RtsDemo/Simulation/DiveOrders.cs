using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum DiveAction : byte { Surface, Dive }

    public static class DiveOrders
    {
        static bool Owns(EntityManager manager, Entity actor, byte seat) =>
            manager.HasComponent<UnitSeatTeam>(actor) && manager.GetComponentData<UnitSeatTeam>(actor).SeatIndex == seat &&
            manager.HasComponent<Health>(actor) && manager.GetComponentData<Health>(actor).Current > 0 &&
            manager.HasComponent<LandOrder>(actor) && !manager.HasComponent<EmbarkedState>(actor) &&
            !manager.HasComponent<FactoryEgress>(actor);

        // 明确切换姿态时先检查目标净空和整段垂直占位。失败不改变旧命令或探测域。
        public static bool TryChange(EntityManager manager, Entity actor, byte seat, DiveAction action)
        {
            if (!Owns(manager, actor, seat) || action is not (DiveAction.Surface or DiveAction.Dive)) return false;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            ref var catalog = ref catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value;
            var id = manager.GetComponentData<UnitIdentity>(actor);
            if (!DivePlacement.Applies(ref map, id)) return false;
            var pose = manager.GetComponentData<UnitPose>(actor);
            bool surface = action == DiveAction.Surface;
            if (pose.Surfaced == surface) return false;
            if (manager.HasComponent<AtlasSubmarineStrategicState>(actor) &&
                SubmarineWork.Active(manager.GetComponentData<AtlasSubmarineStrategicState>(actor))) return false;
            var def = catalog.GetByIndex(id.CatalogIndex);
            pose.Surfaced = surface;
            if (surface) DivePlacement.Surface(ref def);
            var site = DomainMovement.Sweep(ref map, def, pose, pose.Position, pose.HeadingRadians);
            if (!site.Allowed) return false;

            var volume = UnitOccupancy.VerticalSweep(def, pose, site.Center.y, site.Center.y);
            using var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitPose), typeof(Health));
            using var units = query.ToEntityArray(Allocator.Temp);
            foreach (var other in units)
            {
                if (other == actor || manager.HasComponent<EmbarkedState>(other) ||
                    manager.GetComponentData<Health>(other).Current <= 0) continue;
                var identity = manager.GetComponentData<UnitIdentity>(other);
                var body = catalog.GetByIndex(identity.CatalogIndex);
                body.Identity = identity;
                if (manager.HasComponent<AtlasBuilding>(other))
                    manager.GetComponentData<AtlasBuilding>(other).Apply(ref body, identity);
                if (volume.Conflicts(new UnitOccupancy(body, manager.GetComponentData<UnitPose>(other)), map.CellSize))
                    return false;
            }

            pose.Elevation = site.Center.y;
            id.Domain = def.Identity.Domain;
            manager.SetComponentData(actor, id);
            manager.SetComponentData(actor, pose);
            manager.SetComponentData(actor, default(LandOrder));
            return true;
        }

        public static bool TryMove(EntityManager manager, Entity match, Entity actor, byte seat, float2 destination)
        {
            if (!Owns(manager, actor, seat) || !math.all(math.isfinite(destination))) return false;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            var id = manager.GetComponentData<UnitIdentity>(actor);
            if (!DivePlacement.Applies(ref map, id)) return false;
            var def = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value.GetByIndex(id.CatalogIndex);
            var pose = manager.GetComponentData<UnitPose>(actor);
            var order = new LandOrder { HasGoal = true, GoalCell = (int2)math.floor(destination / map.CellSize),
                HasDestination = true, Destination = destination };
            if (!CanMove(ref map, def, pose, order, manager.GetBuffer<TraversalProfile>(match, true),
                manager.GetBuffer<TraversalCell>(match, true))) return false;
            manager.SetComponentData(actor, order);
            return true;
        }

        // 使用与实际航行相同的通行表。目标点和目标格心之间的最后一段也必须容纳整艇。
        public static bool CanMove(ref MapBlueprintBlob map, UnitDefinitionBlob def, UnitPose pose,
            LandOrder order, DynamicBuffer<TraversalProfile> profiles, DynamicBuffer<TraversalCell> cells)
        {
            if (!DivePlacement.Applies(ref map, def.Identity) || !order.HasGoal ||
                math.any(order.GoalCell < 0 | order.GoalCell >= map.Size) ||
                order.HasDestination && (!math.all(math.isfinite(order.Destination)) ||
                    math.any((int2)math.floor(order.Destination / map.CellSize) != order.GoalCell))) return false;
            if (pose.Surfaced) DivePlacement.Surface(ref def);
            float2 goal = LandCombatSystem.OrderPoint(order, map.CellSize);
            if (Direct(ref map, def, pose, goal)) return true;
            int offset = profiles[def.Identity.CatalogIndex].ForPose(pose);
            var terrain = cells.AsNativeArray().GetSubArray(offset, map.Cells.Length);
            using var costs = new NativeList<int>(map.Cells.Length, Allocator.Temp);
            using var queue = new NativeList<int2>(map.Cells.Length, Allocator.Temp);
            LandMovement.Integrate(ref map, order.GoalCell, costs, 0, queue, terrain);
            return Waypoint(ref map, def, pose, goal, terrain, costs.AsArray(), out _);
        }

        // 舰艇先原地转向，再沿新航向平移。不能把起点直接摆成目标朝向。
        static bool Leg(ref MapBlueprintBlob map, in UnitDefinitionBlob def, UnitPose pose, float2 goal,
            out float heading)
        {
            float2 delta = goal - pose.Position;
            heading = math.lengthsq(delta) < 1e-10f ? pose.HeadingRadians : math.atan2(delta.x, delta.y);
            if (heading != pose.HeadingRadians &&
                !DivePlacement.Sweep(ref map, def, pose, pose.Position, heading, out _, false).Allowed) return false;
            pose.HeadingRadians = heading;
            return DivePlacement.Sweep(ref map, def, pose, goal, heading, out _, false).Allowed;
        }

        internal static bool Direct(ref MapBlueprintBlob map, in UnitDefinitionBlob def, UnitPose pose, float2 goal) =>
            math.distancesq(pose.Position, goal) <= 4 * map.CellSize * map.CellSize &&
            Leg(ref map, def, pose, goal, out _);

        // 指令校验与实际机动按同一顺序选起步方向。偏心出发检查真实位置到相邻格心。
        internal static bool Waypoint(ref MapBlueprintBlob map, in UnitDefinitionBlob def, UnitPose pose,
            float2 goal, NativeArray<TraversalCell> terrain, NativeArray<int> costs, out float2 waypoint)
        {
            waypoint = pose.Position;
            int2 start = (int2)math.floor(pose.Position / map.CellSize);
            int2 target = (int2)math.floor(goal / map.CellSize);
            if (math.any(start < 0 | start >= map.Size | target < 0 | target >= map.Size)) return false;
            int slot = start.y * map.Size.x + start.x;
            float2 center = ((float2)target + .5f) * map.CellSize;
            if (costs[slot] != 0 && (math.all(center == goal) ||
                UnitPlacement.Sweep(ref map, def, center, goal).Allowed))
            {
                int best = costs[slot] > 0 ? costs[slot] : int.MaxValue;
                for (int d = 0; d < 4; d++)
                {
                    int2 next = start + TraversalCell.Direction(d);
                    if (math.any(next < 0 | next >= map.Size)) continue;
                    int cost = costs[next.y * map.Size.x + next.x];
                    if (cost < 0 || cost >= best) continue;
                    float2 point = ((float2)next + .5f) * map.CellSize;
                    if (!Leg(ref map, def, pose, point, out _)) continue;
                    waypoint = point;
                    best = cost;
                }
                if (math.any(waypoint != pose.Position)) return true;
            }
            // 远处格心与起步区域完全不通时，避免对整片水域反复搜索转向。
            if (costs[slot] < 0 && math.all(center == goal) &&
                math.cmax(math.abs(start - target)) > 2)
            {
                bool connected = false;
                for (int d = 0; d < 4; d++)
                {
                    int2 next = start + TraversalCell.Direction(d);
                    if (math.all(next >= 0 & next < map.Size) && costs[next.y * map.Size.x + next.x] >= 0)
                        connected = true;
                }
                if (!connected) return false;
            }
            // 同格也可能隔着浅脊，直达失败后允许先驶出再折返。
            return Detour(ref map, def, pose, goal, terrain, out waypoint);
        }

        struct Approach
        {
            public UnitPose Pose;
            public float2 First;
        }

        // 只在普通流场无法起步或离厂尚未取得流场时使用。不同来向的掉头空间不同。
        internal static bool Detour(ref MapBlueprintBlob map, in UnitDefinitionBlob def, UnitPose pose,
            float2 goal, NativeArray<TraversalCell> terrain, out float2 waypoint)
        {
            waypoint = pose.Position;
            using var storage = new NativeArray<byte>(map.Cells.Length, Allocator.Temp);
            var seen = storage;
            using var pending = new NativeList<Approach>(Allocator.Temp);
            pending.Add(new Approach { Pose = pose });
            for (int i = 0; i < pending.Length; i++)
            {
                var node = pending[i];
                int2 cell = (int2)math.floor(node.Pose.Position / map.CellSize);
                for (int d = 0; d < 4; d++)
                {
                    if (i != 0 && terrain.IsCreated && !terrain[cell.y * map.Size.x + cell.x].CanCross(d)) continue;
                    int2 next = cell + TraversalCell.Direction(d);
                    if (math.any(next < 0 | next >= map.Size)) continue;
                    int slot = next.y * map.Size.x + next.x;
                    if ((seen[slot] & (1 << d)) != 0) continue;
                    float2 point = ((float2)next + .5f) * map.CellSize;
                    if (!Leg(ref map, def, node.Pose, point, out float heading)) continue;
                    if (i != 0) seen[slot] |= (byte)(1 << d);
                    var arrival = new UnitPose { Position = point, HeadingRadians = heading, Surfaced = pose.Surfaced };
                    float2 first = i == 0 ? point : node.First;
                    if (Direct(ref map, def, arrival, goal))
                    {
                        waypoint = first;
                        return true;
                    }
                    pending.Add(new Approach { Pose = arrival, First = first });
                }
            }
            return false;
        }
    }
}

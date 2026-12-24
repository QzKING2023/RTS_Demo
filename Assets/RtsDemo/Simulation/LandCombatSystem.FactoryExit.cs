using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public partial struct LandCombatSystem
    {
        static bool HasPassengerLeaving(NativeList<Body> bodies, uint id)
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                ref var unit = ref bodies.ElementAt(i);
                if (unit.Hp > 0 && unit.LeavingFactory && unit.Egress.ProducerId == id) return true;
            }
            return false;
        }

        // 移动产线没有厂区通行权。只在仍与来源底盘重叠时保留出舱指令。
        static bool CheckMobileDeparture(ref MapBlueprintBlob map, NativeList<Body> bodies, ref Body mover)
        {
            int lo = 0, hi = bodies.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (bodies[mid].Id < mover.Egress.ProducerId) lo = mid + 1;
                else hi = mid;
            }
            if (lo == bodies.Length) return false;
            ref var host = ref bodies.ElementAt(lo);
            if (host.Id != mover.Egress.ProducerId || host.Hp <= 0 ||
                !AtlasColossusFactory.IsMobileFactory(host.Def.Identity, host.Building.IsSite)) return false;
            float2 offset = mover.Pose.Position - host.Pose.Position;
            float clear = mover.Def.ChassisRadius + host.Def.ChassisRadius;
            if (math.lengthsq(offset) >= clear * clear)
                FinishDeparture(ref map, bodies, ref mover);
            else if (math.distancesq(mover.Pose.Position, mover.Egress.Waypoint) < .000001f)
            {
                float2 outward = math.normalizesafe(offset,
                    new float2(math.sin(mover.Pose.HeadingRadians), math.cos(mover.Pose.HeadingRadians)));
                float2 target = host.Pose.Position + outward * (clear + .35f);
                var route = UnitPlacement.Sweep(ref map, mover.Def, mover.Pose.Position, target);
                if (route.Allowed && route.TerrainY >= map.WaterY) mover.Egress.Waypoint = target;
            }
            return true;
        }

        // 建筑可能起飞或被击毁。每步只复查实际覆盖车身的那片厂区，决不跟着来源工厂传送。
        private static void PrepareDepartures(ref MapBlueprintBlob map, ref UnitCatalogBlob catalog,
            NativeList<Body> bodies, uint tick, DynamicBuffer<WorkOrder> orders,
            ComponentLookup<WorkAssignment> assignments, NativeArray<float2> retreats)
        {
            bool needed = false;
            for (int i = 0; i < bodies.Length; i++)
            {
                ref var body = ref bodies.ElementAt(i);
                // 每刻从目录重建艇型。离厂占位、情报和移动查询之前恢复显式水面状态。
                if (body.Pose.Surfaced) DivePlacement.Surface(ref body.Def);
                if (needed) continue;
                needed = body.LeavingFactory || AtlasBuilding.IsEngineer(body.Def.Identity.UnitId) &&
                    assignments.TryGetComponent(body.Entity, out var job) && job.WreckId == 0 &&
                    (job.OrderId != 0 || !body.Order.HasGoal);
            }
            if (!needed) return;
            using var obstacles = new NativeList<AtlasFactoryExit.Obstacle>(bodies.Length, Allocator.Temp);
            for (int i = 0; i < bodies.Length; i++)
            {
                ref var body = ref bodies.ElementAt(i);
                obstacles.Add(body.Hp <= 0 ? default : new AtlasFactoryExit.Obstacle(body.Id,
                    body.Building.IsSite ? byte.MaxValue : body.Owner.SeatIndex, body.Def, body.Pose, map.CellSize));
            }

            for (int i = 0; i < bodies.Length; i++)
            {
                ref var mover = ref bodies.ElementAt(i);
                if (!mover.LeavingFactory || mover.Hp <= 0) continue;
                if (CheckMobileDeparture(ref map, bodies, ref mover)) continue;
                int seed = -1;
                for (int j = 0; j < obstacles.Length; j++)
                {
                    ref var item = ref obstacles.ElementAt(j);
                    if (item.Seat != mover.Owner.SeatIndex || item.Box.Side == 0 ||
                        !item.Box.Intersects(mover.Pose.Position, mover.Def.ChassisRadius, map.CellSize)) continue;
                    seed = j;
                    if (item.Id == mover.Egress.ProducerId) break;
                }
                if (seed < 0)
                {
                    FinishDeparture(ref map, bodies, ref mover);
                    continue;
                }
                int group = AtlasFactoryExit.Connect(obstacles, seed);
                mover.ExitGroup = group;
                // 在转弯处或被前车挡住时重新选出口。受阻期间只等待，保留已有实体与位置。
                if (math.distancesq(mover.Pose.Position, mover.Egress.Waypoint) < .000001f || tick % 15 == 0)
                {
                    if (AtlasFactoryExit.Route(ref map, obstacles[seed].Box, mover.Def, mover.Pose,
                        mover.Egress.Rally, obstacles, group, i, out mover.Egress.Waypoint)) continue;
                    // A failed real route returns the current position. Recover the intended
                    // direction without granting the mover permission to cross an engineer.
                    using var probe = new NativeList<AtlasFactoryExit.Obstacle>(bodies.Length, Allocator.Temp);
                    for (int j = 0; j < bodies.Length; j++)
                        if (j != i && !CanYield(bodies[j], mover.Owner.SeatIndex, mover.Egress.OrderId, assignments))
                            probe.Add(obstacles[j]);
                    if (probe.Length < bodies.Length - 1)
                        AtlasFactoryExit.Route(ref map, obstacles[seed].Box, mover.Def, mover.Pose,
                            mover.Egress.Rally, probe, group, -1, out mover.Egress.Waypoint);
                }
            }
            // A paid order has no moving entity yet. Probe a separate snapshot without
            // eligible helpers. The economy still validates real occupancy on delivery.
            int count = orders.IsCreated ? orders.Length : 0;
            for (int k = 0; k < count; k++)
            {
                var order = orders[k];
                if (order.Kind != WorkKind.Production || order.Status != WorkStatus.Active ||
                    !catalog.TryGetById(order.UnitId, out var product)) continue;
                for (int p = 0; p < bodies.Length; p++)
                {
                    var producer = bodies[p];
                    if (producer.Id != order.ProducerId || producer.Hp <= 0 || producer.Building.IsSite ||
                        producer.Owner.SeatIndex != order.SeatIndex || !producer.Building.IsDeployed ||
                        producer.Def.Identity.UnitId is not (108 or 175)) continue;
                    if (!order.ExitBlocked || order.Progress < 1)
                    {
                        if (product.Identity.Domain == CombatDomain.Land && math.any(order.Position != 0))
                        {
                            float2 start = producer.Pose.Position;
                            float2 axis = math.normalizesafe(order.Position - start);
                            ClearLane(ref map, bodies, assignments, retreats, order.SeatIndex, order.Id,
                                start, start, start + axis * (map.CellSize / 3), product.ChassisRadius);
                        }
                        break;
                    }
                    using var probe = new NativeList<AtlasFactoryExit.Obstacle>(bodies.Length, Allocator.Temp);
                    int seed = -1;
                    for (int j = 0; j < bodies.Length; j++)
                    {
                        if (CanYield(bodies[j], order.SeatIndex, order.Id, assignments)) continue;
                        if (j == p) seed = probe.Length;
                        var item = obstacles[j];
                        item.Group = 0;
                        probe.Add(item);
                    }
                    if (probe.Length == bodies.Length) break;
                    int group = AtlasFactoryExit.Connect(probe, seed);
                    float2 rally = math.any(order.Position != 0) ? order.Position : producer.Pose.Position;
                    if (AtlasFactoryExit.TryLaunch(ref map, probe[seed].Box, rally, product, probe,
                        group, out var pose, out var waypoint))
                        ClearLane(ref map, bodies, assignments, retreats, order.SeatIndex, order.Id,
                            producer.Pose.Position, pose.Position, waypoint, product.ChassisRadius);
                    break;
                }
            }
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (b.Hp <= 0) continue;
                if (b.LeavingFactory)
                {
                    float2 center = b.Pose.Position;
                    for (int j = 0; j < bodies.Length; j++)
                        if (bodies[j].Id == b.Egress.ProducerId) { center = bodies[j].Pose.Position; break; }
                    ClearLane(ref map, bodies, assignments, retreats, b.Owner.SeatIndex, b.Egress.OrderId,
                        center, b.Pose.Position, b.Egress.Waypoint, b.Def.ChassisRadius);
                }

            }
            bool indexed = false;
            for (int i = 0; i < bodies.Length; i++)
            {
                var worker = bodies[i];
                if (math.any(retreats[i] != 0) || !CanYield(worker, worker.Owner.SeatIndex, 0, assignments)) continue;
                if (!indexed)
                {
                    for (int p = 0; p < bodies.Length; p++)
                    {
                        ref var line = ref bodies.ElementAt(p);
                        if (line.Hp > 0 && line.Def.Identity.UnitId is 108 or 175 &&
                            line.Building.IsDeployed && !line.Building.IsSite)
                            AtlasFactoryExit.Connect(obstacles, p);
                    }
                    indexed = true;
                }
                float2 point = worker.Pose.Position;
                float scale = map.CellSize / 3;
                for (int j = 0; j < obstacles.Length; j++)
                {
                    var item = obstacles[j];
                    if (item.Group == 0 || item.Seat != worker.Owner.SeatIndex) continue;
                    float2 closest = math.clamp(point, (float2)item.Box.Min * scale, (float2)item.Box.Max * scale);
                    if (math.distancesq(point, closest) >= 1.4f * 1.4f) continue;
                    retreats[i] = Retreat(ref map, bodies, i, closest, closest, 1.45f, point, false);
                    if (math.any(retreats[i] != 0)) break;
                }
            }
            for (int i = 0; i < bodies.Length; i++)
                if (obstacles[i].Group != 0) bodies.ElementAt(i).ExitGroup = obstacles[i].Group;
        }

        static bool CanYield(in Body b, byte seat, uint order, ComponentLookup<WorkAssignment> assignments)
        {
            if (b.Hp <= 0 || b.Owner.SeatIndex != seat || b.LeavingFactory || b.Building.IsSite ||
                !AtlasBuilding.IsEngineer(b.Def.Identity.UnitId) ||
                !assignments.TryGetComponent(b.Entity, out var job) || job.WreckId != 0) return false;
            return job.OrderId == 0 ? !b.Order.HasGoal : job.OrderId == order;
        }

        static void ClearLane(ref MapBlueprintBlob map, NativeList<Body> bodies,
            ComponentLookup<WorkAssignment> assignments, NativeArray<float2> retreats,
            byte seat, uint order, float2 center, float2 from, float2 waypoint, float radius)
        {
            float2 axis = math.normalizesafe(waypoint - from);
            if (math.all(axis == 0)) return;
            float2 end = waypoint + axis * map.CellSize;
            for (int i = 0; i < bodies.Length; i++)
            {
                var b = bodies[i];
                if (math.any(retreats[i] != 0) || !CanYield(b, seat, order, assignments)) continue;
                float width = radius + b.Def.ChassisRadius + .25f;
                if (LaneDistance(b.Pose.Position, from, end) >= width) continue;
                retreats[i] = Retreat(ref map, bodies, i, from, end, width, center, assignments[b.Entity].OrderId != 0);
            }
        }

        static float LaneDistance(float2 p, float2 a, float2 b)
        {
            float2 v = b - a;
            return math.distance(p, a + v * math.saturate(math.dot(p - a, v) / math.max(.0001f, math.lengthsq(v))));
        }

        static float2 Retreat(ref MapBlueprintBlob map, NativeList<Body> bodies, int index,
            float2 from, float2 end, float width, float2 center, bool assisting)
        {
            var b = bodies[index];
            float2 start = b.Pose.Position;
            var mover = new UnitOccupancy(b.Def, b.Pose);
            float2 axis = math.normalizesafe(end - from, math.normalizesafe(start - from));
            float2 side = new float2(-axis.y, axis.x);
            if (math.dot(side, start - from) < 0) side = -side;
            for (int k = 0; k < 8; k++)
            {
                bool lane = math.any(from != end);
                float2 dir = k == 0 ? (lane ? side : axis) : k == 1 ? (lane ? -side : side) :
                    k == 2 ? (lane ? axis : -side) : k == 3 ? -axis :
                    math.normalizesafe((k < 6 ? axis : -axis) + ((k & 1) == 0 ? side : -side));
                float2 target = lane && k == 2 ? end + axis * (width + .1f) : start + dir * (width + .25f);
                if (assisting && math.distance(target, center) > b.Def.Economy.WorkRange ||
                    LaneDistance(target, from, end) < width ||
                    !UnitPlacement.Sweep(ref map, b.Def, start, target).Allowed) continue;
                bool free = true;
                for (int j = 0; j < bodies.Length; j++)
                {
                    if (index == j || bodies[j].Hp <= 0) continue;
                    var other = bodies[j];
                    if (!mover.Sweep(ref map, target, new UnitOccupancy(other.Def, other.Pose), out _)) continue;
                    free = false;
                    break;
                }
                if (free) return target;
            }
            return default;
        }

        // 在同一步的索敌前撤销例外。期间的受击与侦察仍走常规结算。
        private static void ReleaseDepartures(ref MapBlueprintBlob map, NativeList<Body> bodies)
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                ref var mover = ref bodies.ElementAt(i);
                if (!mover.LeavingFactory || mover.Hp <= 0) continue;
                if (CheckMobileDeparture(ref map, bodies, ref mover)) continue;
                bool inside = false;
                for (int j = 0; j < bodies.Length; j++)
                {
                    ref var building = ref bodies.ElementAt(j);
                    if (building.ExitGroup != mover.ExitGroup || !building.Def.Identity.IsStructure) continue;
                    var box = BuildingGrid.At(building.Def.Identity.UnitId, building.Pose.Position, map.CellSize);
                    if (!box.Intersects(mover.Pose.Position, mover.Def.ChassisRadius, map.CellSize)) continue;
                    inside = true;
                    break;
                }
                if (!inside) FinishDeparture(ref map, bodies, ref mover);
            }
        }

        private static void FinishDeparture(ref MapBlueprintBlob map, NativeList<Body> bodies, ref Body mover)
        {
            float2 goal = mover.Egress.Rally;
            // 默认位置在厂内，或原集结点已被占用时，沿出口继续前行到普通空位。
            if (!FreeRally(ref map, bodies, mover, goal) ||
                DivePlacement.Applies(ref map, mover.Def.Identity) &&
                !DiveOrders.Direct(ref map, mover.Def, mover.Pose, goal) &&
                !DiveOrders.Detour(ref map, mover.Def, mover.Pose, goal, default, out _))
            {
                float2 direction = new float2(math.sin(mover.Pose.HeadingRadians), math.cos(mover.Pose.HeadingRadians));
                goal = mover.Pose.Position + direction * map.CellSize;
                if (!FreeRally(ref map, bodies, mover, goal) ||
                    !UnitPlacement.Sweep(ref map, mover.Def, mover.Pose.Position, goal).Allowed)
                    goal = mover.Pose.Position;
            }
            mover.Order = new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(goal / map.CellSize),
                HasDestination = true, Destination = goal
            };
            mover.Egress = default;
            mover.ExitGroup = 0;
        }

        private static void RecordDeparture(ref EntityCommandBuffer commands, DynamicBuffer<WorkOrder> orders,
            in Body mover, in FactoryEgress departure, uint tick)
        {
            int index = EconomySystem.FindOrder(orders, departure.OrderId);
            if (index < 0 || orders[index].DeliveredSimId != mover.Id) return;
            ref var order = ref orders.ElementAt(index);
            order.DepartedTick = tick;
            // 默认出口和受阻后选取的临时空位都不代表抵达订单指定的集结点。
            if (math.all(order.Position == 0) || math.any(mover.Order.Destination != order.Position)) return;
            if (AtRally(mover, order.Position)) order.RallyArrivalTick = tick;
            else if (mover.Hp > 0)
                commands.AddComponent(mover.Entity, new FactoryRally { OrderId = order.Id, Destination = order.Position });
        }

        private static void TrackRally(ref EntityCommandBuffer commands, DynamicBuffer<WorkOrder> orders,
            in Body mover, in FactoryRally rally, uint tick)
        {
            bool following = mover.Order.HasGoal && mover.Order.HasDestination &&
                math.all(mover.Order.Destination == rally.Destination);
            if (following && orders.IsCreated)
            {
                if (AtRally(mover, rally.Destination))
                {
                    int index = EconomySystem.FindOrder(orders, rally.OrderId);
                    if (index >= 0 && orders[index].DeliveredSimId == mover.Id)
                        orders.ElementAt(index).RallyArrivalTick = tick;
                }
                else if (mover.Hp > 0) return;
            }
            commands.RemoveComponent<FactoryRally>(mover.Entity);
        }

        // 与普通移动的最小步长一致，不能仅凭进入目标地形格认定抵达。
        private static bool AtRally(in Body mover, float2 destination) =>
            math.distancesq(mover.Pose.Position, destination) <= 1e-10f;

        private static bool FreeRally(ref MapBlueprintBlob map, NativeList<Body> bodies, in Body mover, float2 goal)
        {
            var site = UnitPlacement.At(ref map, mover.Def, goal);
            if (!site.Allowed) return false;
            var space = new UnitOccupancy(mover.Def, site);
            for (int i = 0; i < bodies.Length; i++)
            {
                ref var other = ref bodies.ElementAt(i);
                if (other.Id != mover.Id && other.Hp > 0 &&
                    space.Conflicts(new UnitOccupancy(other.Def, other.Pose), map.CellSize)) return false;
            }
            return true;
        }
    }
}

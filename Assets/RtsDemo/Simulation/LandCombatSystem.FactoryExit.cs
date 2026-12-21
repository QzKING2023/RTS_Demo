using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public partial struct LandCombatSystem
    {
        // 建筑可能起飞或被击毁。每步只复查实际覆盖车身的那片厂区，决不跟着来源工厂传送。
        private static void PrepareDepartures(ref MapBlueprintBlob map, NativeList<Body> bodies, uint tick)
        {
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
                    AtlasFactoryExit.Route(ref map, obstacles[seed].Box, mover.Def, mover.Pose,
                        mover.Egress.Rally, obstacles, group, i, out mover.Egress.Waypoint);
            }
            for (int i = 0; i < bodies.Length; i++)
                if (obstacles[i].Group != 0) bodies.ElementAt(i).ExitGroup = obstacles[i].Group;
        }

        // 在同一步的索敌前撤销例外。期间的受击与侦察仍走常规结算。
        private static void ReleaseDepartures(ref MapBlueprintBlob map, NativeList<Body> bodies)
        {
            for (int i = 0; i < bodies.Length; i++)
            {
                ref var mover = ref bodies.ElementAt(i);
                if (!mover.LeavingFactory || mover.Hp <= 0) continue;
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
            if (!FreeRally(ref map, bodies, mover, goal))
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

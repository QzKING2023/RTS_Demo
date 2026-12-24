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
        private const float ManeuverStep = 1f / MatchState.TickRate;

        // 离厂阶段继续走生产系统给出的通道。普通机动只使用指令和本队本步的实时情报。
        private static bool NeedsSeaAirContact(in Body b) =>
            b.Hp > 0 && !b.LeavingFactory && b.Def.Identity.Faction == Faction.Atlas &&
            !b.Def.Identity.IsStructure && (b.Def.Identity.Domain == CombatDomain.Air ||
                SteersIndependently(b.Def.Identity.UnitId));

        private bool PlanSeaAir(ref MapBlueprintBlob map, int index, in Body b,
            DynamicBuffer<TraversalProfile> profiles, NativeArray<TraversalCell> traversal)
        {
            var id = b.Def.Identity;
            if (b.LeavingFactory || id.Faction != Faction.Atlas || id.IsStructure ||
                id.Domain == CombatDomain.Land || id.UnitId is 118 or 122) return false;
            if (SteersIndependently(id.UnitId) && !b.Boarding)
            {
                PlanVesselOrHover(ref map, index, b, profiles[id.CatalogIndex].ForPose(b.Pose), traversal);
                return true;
            }
            if (id.Domain != CombatDomain.Air) return false;
            PlanFixedWing(ref map, index, b);
            return true;
        }

        // 舰艇可原地转向，矢量推进机可侧移或倒退。它们的朝向与本步实际位移分开提交。
        public static bool SteersIndependently(ushort id) =>
            id is 104 or 114 or 117 or 119 or 120 or 142 or 143 or 144 or 129 or 133 or 135 or 139 or 140;

        private void PlanVesselOrHover(ref MapBlueprintBlob map, int index, in Body b, int profile,
            NativeArray<TraversalCell> traversal)
        {
            ushort id = b.Def.Identity.UnitId;
            bool hover = b.Def.Identity.Domain == CombatDomain.Air;
            var start = b.Pose.Position;
            var goal = b.Order.HasGoal ? OrderPoint(b.Order, map.CellSize) : start;
            var waypoint = goal;
            if (b.Order.HasGoal && math.any(start != goal))
                waypoint = SeaAirWaypoint(ref map, index, b, profile, traversal, goal);
            float2 course = waypoint - start;
            bool moving = math.lengthsq(course) > 1e-10f;
            float2 facing = course;
            if ((!moving || hover) && TrySeaAirContact(b, out var contact)) facing = contact - start;

            float rate = id switch
            {
                104 or 114 or 133 => 75f, 117 or 120 or 139 => 60f, 142 => 45f,
                143 => 35f, 144 => 30f, 119 => 25f, 135 => 100f, _ => 90f
            };
            float turn = math.radians(rate) * ManeuverStep;
            float error = HeadingError(b.Pose.HeadingRadians, facing);
            float angle = b.Pose.HeadingRadians + math.clamp(error, -turn, turn);
            float heading = math.atan2(math.sin(angle), math.cos(angle));
            // 即便本步没有位移，舰艏和舰艉也可能扫到岸边。平移提交时再检查实际转弯轨迹。
            if (!hover && error != 0 && DomainMovement.UsesFootprint(ref map, b.Def.Identity))
            {
                if (DivePlacement.Applies(ref map, b.Def.Identity))
                {
                    var site = DivePlacement.Sweep(ref map, b.Def, b.Pose, start, heading, out float peak);
                    if (!site.Allowed) return;
                    if (peak != b.Pose.Elevation || site.Center.y != b.Pose.Elevation)
                    {
                        var volume = UnitOccupancy.VerticalSweep(b.Def, b.Pose, site.Center.y, peak);
                        var nearby = grid.Query(start - volume.Radius, start + volume.Radius);
                        while (nearby.Next(out int j))
                        {
                            if (j == index) continue;
                            ref var other = ref bodies.ElementAt(j);
                            if (other.Hp > 0 && volume.Conflicts(new UnitOccupancy(other.Def, other.Pose), map.CellSize))
                                return;
                        }
                        bodies.ElementAt(index).Pose.Elevation = site.Center.y;
                    }
                }
                else if (!DomainMovement.Sweep(ref map, b.Def, b.Pose, start, heading).Allowed) return;
            }
            bodies.ElementAt(index).Pose.HeadingRadians = heading;

            float maximum = b.Def.Combat.MoveSpeed;
            float acceleration = maximum / (id is 119 or 143 or 144 ? 2f : id == 120 ? 1.5f : 1f);
            float change = acceleration * ManeuverStep;
            float2 velocity = b.Weapon.HasPreviousPose ? (start - b.Weapon.PreviousPosition) * MatchState.TickRate : default;
            if (math.lengthsq(velocity) > (maximum + .01f) * (maximum + .01f)) velocity = default;
            float2 target = default;
            if (moving && (hover || math.abs(error) <= turn))
            {
                float2 direction = math.normalize(course);
                float limit = hover && math.dot(Forward(angle), direction) < .7071f ? maximum * .5f : maximum;
                // 到最终集结点才刹车，沿途穿过地形格中心不反复减速。
                float braking = .5f * (math.sqrt(change * change + 8 * acceleration * math.distance(goal, start)) - change);
                target = direction * math.min(limit, braking);
            }
            float2 delta = target - velocity;
            velocity += math.normalizesafe(delta) * math.min(math.length(delta), change);
            if (math.lengthsq(velocity) <= .0000001f) return;
            float2 destination = start + velocity * ManeuverStep;
            if (moving && math.dot(waypoint - destination, course) <= 0) destination = waypoint;
            if (b.Order.HasGoal && math.distancesq(start, goal) < 1e-10f) return;
            moves.Add(new MoveIntent { Index = index, Field = -1, Destination = destination });
        }

        // 复用现有流场，先取下一个可达地形格，再交给机动和逐步碰撞判定。
        private float2 SeaAirWaypoint(ref MapBlueprintBlob map, int index, in Body b, int profile,
            NativeArray<TraversalCell> traversal, float2 goal)
        {
            var start = b.Pose.Position;
            if (DivePlacement.Applies(ref map, b.Def.Identity))
            {
                if (DiveOrders.Direct(ref map, b.Def, b.Pose, goal)) return goal;
                var terrain = traversal.GetSubArray(profile, map.Cells.Length);
                int offset = Field(ref map, b.Order.GoalCell, profile, terrain);
                return DiveOrders.Waypoint(ref map, b.Def, b.Pose, goal, terrain,
                    fields.AsArray().GetSubArray(offset, map.Cells.Length), out var via) ? via : start;
            }
            if (math.distancesq(start, goal) <= 4 * map.CellSize * map.CellSize &&
                UnitPlacement.Sweep(ref map, b.Def, start, goal).Allowed) return goal;
            int slot = moves.Length;
            PlanMove(ref map, index, b, profile, traversal.GetSubArray(profile, map.Cells.Length));
            if (slot == moves.Length) return start;
            var intent = moves[slot];
            moves.RemoveAtSwapBack(slot);
            if (intent.Field < 0) return goal;
            int2 cell = grid.Cell(start);
            for (int d = 0; d < 4; d++)
            {
                if (!intent.Terrain.CanCross(d)) continue;
                int2 next = cell + TraversalCell.Direction(d);
                if (fields[intent.Field + next.y * map.Size.x + next.x] != intent.Cost - 1) continue;
                float2 center = ((float2)next + .5f) * map.CellSize;
                if (UnitPlacement.Sweep(ref map, b.Def, start, center).Allowed) return center;
            }
            return ((float2)cell + .5f) * map.CellSize;
        }

        // 两个信号等距时只按水平坐标选航向。绝不从隐藏的高度、机型或生命值做决定。
        private bool TrySeaAirContact(in Body b, out float2 point)
        {
            point = default;
            if (!NeedsSeaAirContact(b) || b.Def.Weapon.Mode == WeaponMode.None) return false;
            var origin = b.Pose.Position;
            var weapon = b.Def.Weapon;
            float range = math.max(weapon.Range, b.Def.Combat.OpticalRange);
            var enemies = b.Owner.TeamIndex == 0 ? gridTeam1 : gridTeam0;
            var contacts = enemies.QueryCells(enemies.Cell(origin - range), enemies.Cell(origin + range));
            float nearest = range * range;
            bool found = false;
            while (contacts.Next(out int i))
            {
                ref var other = ref bodies.ElementAt(i);
                var echo = other.Intel.ForTeam(b.Owner.TeamIndex);
                if (echo.Mask == IntelMask.None || !Matches(weapon.TargetDomains, echo.Domain)) continue;
                float d = math.distancesq(origin, echo.Position);
                if (d > nearest || found && d == nearest &&
                    (echo.Position.x > point.x || echo.Position.x == point.x && echo.Position.y >= point.y)) continue;
                point = echo.Position;
                nearest = d;
                found = true;
            }
            return found;
        }

        private static float2 Forward(float angle) => new(math.sin(angle), math.cos(angle));

        private static float HeadingError(float heading, float2 direction)
        {
            if (math.lengthsq(direction) < 1e-10f) return 0;
            float delta = math.atan2(direction.x, direction.y) - heading;
            return math.atan2(math.sin(delta), math.cos(delta));
        }

        internal static float2 OrderPoint(in LandOrder order, float cellSize) =>
            order.HasDestination && math.all((int2)math.floor(order.Destination / cellSize) == order.GoalCell)
                ? order.Destination : ((float2)order.GoalCell + .5f) * cellSize;

        // 固定翼须提前转弯。只绕开友军和已目视的实体，匿名回波不得提供高度或体积。
        private bool AvoidFlightObstacle(ref MapBlueprintBlob map, int index, in Body b,
            float angle, float margin, out float detour)
        {
            float2 start = b.Pose.Position;
            float2 direction = Forward(angle);
            // 提前观察两格，不让暗处大型单位改变己方的转弯时机。
            float2 end = start + direction * (margin + 2 * map.CellSize);
            float2 size = (float2)map.Size * map.CellSize;
            end = math.clamp(end, b.Def.ChassisRadius, size - b.Def.ChassisRadius);
            var path = new UnitOccupancy(b.Def, b.Pose);
            var candidates = grid.Query(math.min(start, end) - b.Def.ChassisRadius,
                math.max(start, end) + b.Def.ChassisRadius);
            detour = 0;
            float nearest = float.PositiveInfinity;
            while (candidates.Next(out int j))
            {
                if (j == index) continue;
                ref var other = ref bodies.ElementAt(j);
                if (other.Hp <= 0 || other.Owner.TeamIndex != b.Owner.TeamIndex &&
                    (other.Intel.ForTeam(b.Owner.TeamIndex).Mask & IntelMask.Optical) == 0) continue;
                float2 offset = other.Pose.Position - start;
                if (math.dot(offset, direction) <= 0 ||
                    !path.Sweep(ref map, end, new UnitOccupancy(other.Def, other.Pose), out var collision)) continue;
                float distance = math.distancesq(start, collision);
                if (distance > nearest) continue;
                float radius = other.Def.ChassisRadius;
                int side = other.Def.Identity.IsStructure ? BuildingGrid.Side(other.Def.Identity.UnitId) : 0;
                if (side > 0) radius = math.sqrt(2f) * side * map.CellSize / 6f;
                float width = radius + b.Def.ChassisRadius + b.Def.Combat.MoveSpeed * ManeuverStep;
                float tangent = math.asin(math.saturate(width / math.length(offset)));
                float bearing = HeadingError(b.Pose.HeadingRadians, offset);
                float turn = bearing + (bearing < 0 ? tangent : -tangent);
                if (distance == nearest && turn >= detour) continue;
                nearest = distance;
                detour = turn;
            }
            return math.isfinite(nearest);
        }

        private void PlanFixedWing(ref MapBlueprintBlob map, int index, in Body b)
        {
            float speed = b.Def.Combat.MoveSpeed;
            float turnRate = math.radians(b.Def.Identity.UnitId switch
            {
                105 => 150f, 130 => 180f, 131 or 134 => 135f, 121 or 137 => 120f,
                132 or 141 => 75f, 138 => 60f, _ => 90f
            });
            float heading = b.Pose.HeadingRadians;
            float2 position = b.Pose.Position;
            float2 forward = Forward(heading);
            float2 desired = forward;
            float2 rally = OrderPoint(b.Order, map.CellSize);
            if (b.Boarding)
            {
                // 进场时由舰尾引导点逐步前移，允许减速对正，不越过目标后再盘旋。
                float2 offset = rally - position;
                float stepAngle = turnRate * ManeuverStep;
                bodies.ElementAt(index).Pose.HeadingRadians = heading +
                    math.clamp(HeadingError(heading, offset), -stepAngle, stepAngle);
                if (math.lengthsq(offset) > 1e-10f)
                    moves.Add(new MoveIntent { Index = index, Field = -1, Destination =
                        position + math.normalizesafe(offset) * math.min(math.length(offset), speed * ManeuverStep) });
                return;
            }
            if (!b.Weapon.BreakingAway)
            {
                bool canBomb = b.Def.Weapon.RequiresPass && !b.Def.Weapon.Waterborne;
                if (canBomb && b.Order.AttackGround)
                    desired = b.Order.GroundPosition - position;
                else
                {
                    if (b.Order.HasGoal) desired = rally - position;
                    if ((!b.Order.HasGoal || math.lengthsq(desired) <= map.CellSize * map.CellSize) &&
                        TrySeaAirContact(b, out var contact))
                        desired = contact - position;
                    else if (!b.Order.HasGoal && b.Def.Weapon.RequiresPass && b.Weapon.ShotCount > 0)
                        // 仅搜索上轮投放时的静态坐标。再次瞄准实体仍须重新取得当前接触。
                        desired = b.Weapon.PassOrigin - position;
                }
            }

            // 在地图边缘留足半速转弯空间。绕开边界不会解除已投弹的脱离要求。
            float2 size = (float2)map.Size * map.CellSize;
            float margin = b.Def.ChassisRadius + speed * (.5f / turnRate + ManeuverStep);
            if (math.any(((position < margin) & (forward < 0)) | ((position > size - margin) & (forward > 0))))
                desired = size * .5f - position;

            float error = HeadingError(heading, desired);
            float step = turnRate * ManeuverStep;
            float next = heading + math.clamp(error, -step, step);
            if (AvoidFlightObstacle(ref map, index, b, next, margin, out var detour))
            {
                next = heading + math.clamp(detour, -step, step);
                speed *= .5f;
            }
            else if (math.abs(error) > step) speed *= .5f;
            else if (!b.Weapon.BreakingAway && b.Order.HasGoal && math.all(desired == rally - position))
            {
                // 固定翼只飞越集结点。若最后一步会低于半速，就把余程平分给最后两步。
                float remaining = math.length(desired);
                float maximum = speed * ManeuverStep;
                if (remaining >= maximum * .5f && remaining < maximum * 1.5f)
                {
                    float2 finish = remaining <= maximum ? rally : position + desired * .5f;
                    moves.Add(new MoveIntent { Index = index, Field = -1, Destination = finish });
                    return;
                }
            }
            moves.Add(new MoveIntent { Index = index, Field = -1,
                Destination = position + Forward(next) * (speed * ManeuverStep) });
        }
    }
}

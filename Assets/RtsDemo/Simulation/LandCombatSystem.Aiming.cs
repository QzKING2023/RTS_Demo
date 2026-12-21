using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public partial struct LandCombatSystem
    {
        private static Aim SelectAim(ref MapBlueprintBlob map, SpatialGrid opponents, NativeArray<Body> targets,
            in Body shooter, int focusIndex, ContactTargetingRules rules, FixedList32Bytes<int> assigned = default)
        {
            var weapon = shooter.Def.Weapon;
            if (!CanOperate(shooter) || weapon.Mode == WeaponMode.None ||
                weapon.RequiresPass && shooter.Weapon.BreakingAway) return Aim.None;
            if (shooter.Def.Identity.Faction == Faction.Atlas)
            {
                rules.AnonymousTieSeats |= (byte)(1 << shooter.Owner.SeatIndex);
                if (shooter.Order.AttackGround && weapon.Mode == WeaponMode.Indirect &&
                    (weapon.TargetDomains & (CombatDomainMask.Land | CombatDomainMask.SeaSurface)) != 0)
                    return AimAtGround(ref map, shooter);
            }
            Aim result = Aim.None;
            result.Target = Acquire(ref map, opponents, targets, shooter, focusIndex, rules, assigned,
                out result.Origin, out result.Velocity, out result.Time, out result.Destination);
            // 优先打击当前射界内的目标。没有合法目标时才为原地转身查询射界外的接触。
            if (!result.Valid && shooter.Def.Identity.WalksOnSeabed && !shooter.MovementRequested)
            {
                var turning = shooter;
                turning.Def.Weapon.HalfArcDegrees = 0;
                result.Target = Acquire(ref map, opponents, targets, turning, focusIndex, rules, assigned,
                    out result.Origin, out result.Velocity, out result.Time, out result.Destination);
                result.TurnHull = result.Target >= 0;
            }
            return result;
        }

        private static bool InRange(in WeaponProfile weapon, float distanceSq) =>
            distanceSq >= weapon.MinRange * weapon.MinRange && distanceSq <= weapon.Range * weapon.Range;

        private static bool InsideArc(in WeaponProfile weapon, in UnitPose pose, float2 point)
        {
            if (weapon.HalfArcDegrees <= 0) return true;
            float2 heading = new(math.sin(pose.HeadingRadians), math.cos(pose.HeadingRadians));
            float2 offset = point - pose.Position;
            return math.dot(offset, heading) >= math.cos(math.radians(weapon.HalfArcDegrees)) * math.length(offset);
        }

        private static Aim AimAtGround(ref MapBlueprintBlob map, in Body b)
        {
            float2 point = b.Order.GroundPosition;
            var weapon = b.Def.Weapon;
            if (!InRange(weapon, math.distancesq(b.Pose.Position, point)) || !InsideArc(weapon, b.Pose, point) ||
                !MapQuery.TryGetSurfaceHeight(ref map, point, out float terrain)) return Aim.None;
            float3 destination = new(point.x, math.max(terrain, map.WaterY), point.y);
            Aim aim = Aim.None;
            aim.Origin = Muzzle(ref map, b.Def, b.Pose);
            if (!Ballistics.Solve(destination - aim.Origin, weapon, out aim.Velocity, out aim.Time)) return Aim.None;
            // 地表就是预定的终点，不把撞地本身视作瞄准失败。
            if (MapQuery.TryGetBallisticTerrainHit(ref map, aim.Origin, aim.Velocity, weapon.Gravity,
                aim.Time, out float hit) && hit < aim.Time - .0001f) return Aim.None;
            aim.Point = true;
            aim.Destination = point;
            return aim;
        }

        private static float DropDuration(in Body b, in WeaponProfile weapon, float3 origin) =>
            b.Def.Identity.Domain == CombatDomain.Air && weapon.Waterborne
                ? math.max(0, b.BottomY - origin.y) / weapon.Speed : 0;

        private static bool TryAim(ref MapBlueprintBlob map, in Body b, in Body enemy, float distanceSq,
            float3 origin, out float3 velocity, out float time, out float2 point)
        {
            velocity = default;
            time = 0;
            var contact = enemy.Intel.ForTeam(b.Owner.TeamIndex);
            point = contact.Position;
            var weapon = b.Def.Weapon;
            if (!IsCandidate(b.Def, enemy.Def, distanceSq, contact.Mask) ||
                !InsideArc(weapon, b.Pose, contact.Position)) return false;

            // 仅凭回波时，水平预判、射界和脱离点都不受隐藏高度影响。
            if (b.Def.Identity.Faction == Faction.Atlas && math.any(contact.Velocity != 0))
            {
                float height = origin.y;
                if ((contact.Mask & IntelMask.Optical) != 0)
                    height = weapon.Waterborne && enemy.Def.Identity.Domain == CombatDomain.SeaSurface
                        ? map.WaterY : enemy.Pose.Elevation;
                float3 observed = new(point.x, height, point.y);
                float drop = DropDuration(b, weapon, origin);
                if (!Predict(observed - origin, contact.Velocity, drop, weapon, out float lead)) return false;
                point += contact.Velocity * lead;
                if (!InRange(weapon, math.distancesq(origin.xz, point)) || !InsideArc(weapon, b.Pose, point))
                    return false;
            }
            // 确定水平瞄准点后，才用真实高度校验三维弹道和遮挡。
            float3 aim = new(point.x, enemy.Pose.Elevation, point.y);
            return TryAim(ref map, b.Def, enemy.Def, distanceSq, contact.Mask, origin, aim, out velocity, out time);
        }

        // 仅在发射时预判一次。直射或固定水平速度求匀速截点，高抛炮按首个飞行时间估算。
        private static bool Predict(float3 delta, float2 motion, float drop, in WeaponProfile weapon, out float lead)
        {
            lead = 0;
            if (weapon.Gravity > 0 && !weapon.HorizontalSpeed)
                return Ballistics.Solve(delta, weapon, out _, out lead);
            delta.xz += motion * drop;
            float square = weapon.HorizontalSpeed ? math.lengthsq(delta.xz) : math.lengthsq(delta);
            float closing = weapon.Speed * weapon.Speed - math.lengthsq(motion);
            float radial = math.dot(delta.xz, motion);
            float discriminant = radial * radial + closing * square;
            if (discriminant < 0) return false;
            float denominator = math.sqrt(discriminant) - radial;
            if (denominator <= 0) return false;
            lead = drop + square / denominator;
            return true;
        }
    }
}

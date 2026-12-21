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
                out result.Origin, out result.Velocity, out result.Time);
            // 优先打击当前射界内的目标。没有合法目标时才为原地转身查询射界外的接触。
            if (!result.Valid && shooter.Def.Identity.WalksOnSeabed && !shooter.MovementRequested)
            {
                var turning = shooter;
                turning.Def.Weapon.HalfArcDegrees = 0;
                result.Target = Acquire(ref map, opponents, targets, turning, focusIndex, rules, assigned,
                    out result.Origin, out result.Velocity, out result.Time);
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
            return aim;
        }

        private static float DropDuration(in UnitDefinitionBlob unit, in UnitPose pose, float3 origin) =>
            unit.Identity.Domain == CombatDomain.Air && unit.Weapon.Waterborne
                ? math.max(0, pose.BottomY(unit.Space) - origin.y) / unit.Weapon.Speed : 0;

        private static bool TryAim(ref MapBlueprintBlob map, in Body b, in Body enemy, float distanceSq,
            float3 origin, out float3 velocity, out float time)
        {
            velocity = default;
            time = 0;
            var contact = enemy.Intel.ForTeam(b.Owner.TeamIndex);
            var weapon = b.Def.Weapon;
            if (!IsCandidate(b.Def, enemy.Def, distanceSq, contact.Mask) ||
                !InsideArc(weapon, b.Pose, contact.Position)) return false;

            // 水平信息来自同队的本步观测。只有底层弹道使用实际高度，信号和指令里均不回填。
            float3 aim = new(contact.Position.x, enemy.Pose.Elevation, contact.Position.y);
            if (weapon.Waterborne && enemy.Def.Identity.Domain == CombatDomain.SeaSurface) aim.y = map.WaterY;
            if (b.Def.Identity.Faction == Faction.Atlas && math.any(contact.Velocity != 0))
            {
                float drop = DropDuration(b.Def, b.Pose, origin);
                if (!Predict(aim - origin, contact.Velocity, drop, weapon, out float lead)) return false;
                float2 point = contact.Position + contact.Velocity * lead;
                if (!InRange(weapon, math.distancesq(origin.xz, point)) || !InsideArc(weapon, b.Pose, point))
                    return false;
                aim.xz = point;
            }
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

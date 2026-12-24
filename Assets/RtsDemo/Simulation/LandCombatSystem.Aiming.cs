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
            in Body shooter, int focusIndex, ContactTargetingRules rules, int mountIndex = 0,
            FixedList32Bytes<int> assigned = default)
        {
            var weapon = shooter.Def.Weapon;
            if (!CanOperate(shooter) || weapon.Mode == WeaponMode.None ||
                weapon.RequiresPass && shooter.Weapon.BreakingAway) return Aim.None;
            // 旧地图的底盘始终水平。连续坡面上的前炮可能高于水平车顶，交给各炮的射界判定。
            if (!map.HeightField.IsCreated && shooter.Def.Identity.UnitId == AtlasColossusFactory.UnitId &&
                shooter.TopY <= map.WaterY)
                return Aim.None;
            if (shooter.Def.Identity.Faction == Faction.Atlas)
            {
                rules.AnonymousTieSeats |= (byte)(1 << shooter.Owner.SeatIndex);
                if (shooter.Order.AttackGround && weapon.Mode == WeaponMode.Indirect &&
                    (weapon.TargetDomains & (CombatDomainMask.Land | CombatDomainMask.SeaSurface)) != 0)
                    return AimAtGround(ref map, shooter, mountIndex);
            }
            Aim result = Aim.None;
            result.Target = Acquire(ref map, opponents, targets, shooter, focusIndex, rules, mountIndex, assigned,
                out result.Origin, out result.Velocity, out result.Time, out result.Destination);
            // 优先打击当前射界内的目标。没有合法目标时才为原地转身查询射界外的接触。
            if (!result.Valid && shooter.Def.Identity.UnitId == 118 && !shooter.MovementRequested)
            {
                var turning = shooter;
                turning.Def.Weapon.HalfArcDegrees = 0;
                result.Target = Acquire(ref map, opponents, targets, turning, focusIndex, rules, mountIndex, assigned,
                    out result.Origin, out result.Velocity, out result.Time, out result.Destination);
                result.TurnHull = result.Target >= 0;
            }
            return result.Valid ? result : Aim.None;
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

        private static bool MuzzleClearsWater(in UnitDefinitionBlob def, in UnitPose pose, int mountIndex,
            float waterY, float3 velocity)
        {
            if (def.Identity.UnitId != AtlasColossusFactory.UnitId) return true;
            float pitch = math.atan2(velocity.y, math.length(velocity.xz));
            float yaw = math.atan2(velocity.x, velocity.z) - pose.HeadingRadians;
            return ColossusMounts.Get(mountIndex).ClearsWater(pose.BottomY(def.Space), waterY, yaw, pitch);
        }

        private static Aim AimAtGround(ref MapBlueprintBlob map, in Body b, int mountIndex)
        {
            float2 point = b.Order.GroundPosition;
            var weapon = b.Def.Weapon;
            if (!InRange(weapon, math.distancesq(b.Pose.Position, point)) || !InsideArc(weapon, b.Pose, point) ||
                !CombatHeight(ref map, point, out float terrain)) return Aim.None;
            float3 destination = new(point.x, math.max(terrain, map.WaterY), point.y);
            Aim aim = Aim.None;
            aim.Origin = Muzzle(ref map, b.Def, b.Pose);
            if (!Ballistics.Solve(destination - aim.Origin, weapon, out aim.Velocity, out aim.Time) ||
                !MuzzleClearsWater(b.Def, b.Pose, mountIndex, map.WaterY, aim.Velocity)) return Aim.None;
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

        // 匿名回波只提供作战域。地面和水面取固定偏移，空中统一用本局高空基准，
        // 不按敌机型号或实际飞行层挑选高度。巨像没有对潜武器。
        private static bool SurfaceEchoHeight(ref MapBlueprintBlob map, CombatDomain domain,
            float2 point, float highAirY, out float height)
        {
            switch (domain)
            {
                case CombatDomain.Land:
                    if (!CombatHeight(ref map, point, out height)) return false;
                    height = math.max(height, map.WaterY) + .6f;
                    return true;
                case CombatDomain.SeaSurface:
                    height = map.WaterY + .3f;
                    return true;
                case CombatDomain.Air:
                    height = highAirY;
                    return true;
                default:
                    height = default;
                    return false;
            }
        }

        private static bool TryAim(ref MapBlueprintBlob map, in Body b, in Body enemy, float distanceSq,
            out float3 origin, int mountIndex, out float3 velocity, out float time, out float2 point)
        {
            velocity = default;
            time = 0;
            origin = Muzzle(ref map, b.Def, b.Pose);
            var contact = enemy.Intel.ForTeam(b.Owner.TeamIndex);
            point = contact.Position;
            var weapon = b.Def.Weapon;
            if (map.HeightField.IsCreated)
            {
                if (!InsideArc(weapon, b.Pose, point)) return false;
                if ((contact.Mask & IntelMask.Optical) != 0)
                {
                    distanceSq = math.distancesq(b.Pose.Position, point);
                    var observed = enemy.Pose;
                    observed.Position = point;
                    return AimAtStructure(ref map, b.Def, b.Pose, enemy.Def, observed, contact.Velocity,
                        distanceSq, mountIndex, out origin, out velocity, out time, out point);
                }
                return AimAtEcho(ref map, b, contact, mountIndex, out point, ref origin, out velocity, out time);
            }
            if (!IsCandidate(b.Def, enemy.Def, distanceSq, contact.Mask) ||
                !InsideArc(weapon, b.Pose, contact.Position)) return false;

            bool visible = (contact.Mask & IntelMask.Optical) != 0;
            bool blindColossus = !visible && b.Def.Identity.UnitId == AtlasColossusFactory.UnitId;
            float height = origin.y;
            if (blindColossus && !SurfaceEchoHeight(ref map, enemy.Def.Identity.Domain, point,
                b.Def.Flight.HighY, out height)) return false;

            // 仅凭回波时，水平预判、射界和脱离点都不受隐藏高度影响。
            if (b.Def.Identity.Faction == Faction.Atlas && math.any(contact.Velocity != 0))
            {
                if (visible)
                    height = weapon.Waterborne && enemy.Def.Identity.Domain == CombatDomain.SeaSurface
                        ? map.WaterY : enemy.Pose.Elevation;
                float3 observed = new(point.x, height, point.y);
                float drop = DropDuration(b, weapon, origin);
                if (!Predict(observed - origin, contact.Velocity, drop, weapon, out float lead)) return false;
                point += contact.Velocity * lead;
                if (!InRange(weapon, math.distancesq(origin.xz, point)) || !InsideArc(weapon, b.Pose, point))
                    return false;
                // 预判点可能已经越过坡面，按新位置重新取公开地表。
                if (blindColossus && !SurfaceEchoHeight(ref map, enemy.Def.Identity.Domain, point,
                    b.Def.Flight.HighY, out height)) return false;
            }
            float3 aim = new(point.x, blindColossus ? height : enemy.Pose.Elevation, point.y);
            return TryAim(ref map, b.Def, enemy.Def, distanceSq, contact.Mask, origin, aim, out velocity, out time) &&
                MuzzleClearsWater(b.Def, b.Pose, mountIndex, map.WaterY, velocity);
        }

        private static bool CombatHeight(ref MapBlueprintBlob map, float2 point, out float height) =>
            map.HeightField.IsCreated ? map.HeightField.TryHeight(point, out height) :
                MapQuery.TryGetSurfaceHeight(ref map, point, out height);

        internal const int StructurePointCount = 3;

        // 仅供读取有效躯体的目视与光学查询共用，排除炮管、天线等附件。
        internal static float StructureHeight(in UnitDefinitionBlob target, in UnitPose pose, int index)
        {
            float bottom = pose.BottomY(target.Space);
            if (index == 0 && target.Identity.UnitId == AtlasColossusFactory.UnitId)
                return bottom + ColossusMounts.HullTarget.y;
            return math.lerp(bottom, pose.TopY(target.Space), index == 0 ? .5f : index == 1 ? .9f : .1f);
        }

        // 目视才可读取受击体。按中心、上部、下部的稳定顺序，最多检查三个结构点。
        private static bool AimAtStructure(ref MapBlueprintBlob map, in UnitDefinitionBlob source,
            in UnitPose pose, in UnitDefinitionBlob target, in UnitPose observed, float2 motion,
            float distanceSq, int mountIndex, out float3 origin, out float3 velocity, out float time, out float2 point)
        {
            origin = Muzzle(ref map, source, pose);
            velocity = default;
            time = 0;
            point = observed.Position;
            var weapon = source.Weapon;
            float bottom = observed.BottomY(target.Space), top = observed.TopY(target.Space);
            bool colossus = target.Identity.UnitId == AtlasColossusFactory.UnitId;
            var reachable = target;
            if (colossus)
            {
                // 查询方可能持有目录里的陆域定义，按实际水线与结算共用同一受击域。
                float low = bottom, high = top;
                if (!MatchResolution.TryColossusDomain(map.WaterY, weapon.Waterborne,
                    ref low, ref high, out reachable.Identity.Domain)) return false;
                reachable.Space.Band = weapon.Waterborne ? HeightBand.Shallow : HeightBand.Ground;
            }
            if (!IsCandidate(source, reachable, distanceSq, IntelMask.Optical)) return false;
            bool waterline = weapon.Waterborne && target.Identity.Domain == CombatDomain.SeaSurface;
            float3 rest = origin;
            int count = waterline || top <= bottom ? 1 : StructurePointCount;
            for (int i = 0; i < count; i++)
            {
                // 水线只筛选已有结构点，不随水深移动瞄准点。
                float y = waterline ? map.WaterY : StructureHeight(target, observed, i);
                if (colossus && (weapon.Waterborne ? y >= map.WaterY : y <= map.WaterY)) continue;
                point = observed.Position;
                if (!LeadPoint(source, pose, rest, y, motion, ref point)) continue;
                origin = rest;
                if (ClearShot(ref map, source, pose, mountIndex, new float3(point.x, y, point.y),
                    ref origin, out velocity, out time)) return true;
            }
            return false;
        }

        // 基准 AI 的只读射位查询与实际开火共用预判、炮口和弹道。回波入口没有敌方实体参数。
        public static bool CanAimAtEcho(ref MapBlueprintBlob map, in UnitDefinitionBlob source,
            in UnitPose pose, in IntelEcho echo)
        {
            if (!map.HeightField.IsCreated || (echo.Mask & IntelMask.Optical) != 0 ||
                source.Weapon.Mode == WeaponMode.None || !InsideArc(source.Weapon, pose, echo.Position)) return false;
            var shooter = new Body { Def = source, Pose = pose };
            bool colossus = source.Identity.UnitId == AtlasColossusFactory.UnitId;
            int first = colossus && source.Weapon.TargetDomains == CombatDomainMask.Air ? 4 : 0;
            int end = colossus ? (first == 4 ? 6 : 4) : 1;
            for (int i = first; i < end; i++)
            {
                var origin = Muzzle(ref map, source, pose);
                if (AimAtEcho(ref map, shooter, echo, i, out _, ref origin, out _, out _)) return true;
            }
            return false;
        }

        // 此入口不能接收敌方姿态或型号。匿名声呐使用浅水名义深度，实际相交在发射后判断。
        private static bool AimAtEcho(ref MapBlueprintBlob map, in Body shooter, in IntelEcho contact,
            int mountIndex, out float2 point,
            ref float3 origin, out float3 velocity, out float time)
        {
            point = contact.Position;
            var domain = contact.Domain;
            float distanceSq = math.distancesq(shooter.Pose.Position, point);
            velocity = default;
            time = 0;
            var weapon = shooter.Def.Weapon;
            IntelMask sensor = domain == CombatDomain.Submerged ? IntelMask.Sonar :
                domain == CombatDomain.SeaSurface ? IntelMask.Sonar | IntelMask.Radar : IntelMask.Radar;
            if ((contact.Mask & sensor) == 0 || !InRange(weapon, distanceSq) || !Matches(weapon.TargetDomains, domain))
                return false;
            float y = map.WaterY - 1.75f;
            if (domain != CombatDomain.Submerged &&
                !SurfaceEchoHeight(ref map, domain, point, shooter.Def.Flight.HighY, out y)) return false;
            if (weapon.Waterborne && domain == CombatDomain.SeaSurface) y = map.WaterY;
            if (!LeadPoint(shooter.Def, shooter.Pose, origin, y, contact.Velocity, ref point)) return false;
            if (domain == CombatDomain.Land &&
                !SurfaceEchoHeight(ref map, domain, point, shooter.Def.Flight.HighY, out y)) return false;
            return ClearShot(ref map, shooter.Def, shooter.Pose, mountIndex, new float3(point.x, y, point.y),
                ref origin, out velocity, out time);
        }

        private static bool LeadPoint(in UnitDefinitionBlob source, in UnitPose pose, float3 origin,
            float height, float2 motion, ref float2 point)
        {
            var weapon = source.Weapon;
            if (source.Identity.Faction != Faction.Atlas || weapon.Mode == WeaponMode.Beam ||
                math.all(motion == 0)) return true;
            float drop = source.Identity.Domain == CombatDomain.Air && weapon.Waterborne
                ? math.max(0, pose.BottomY(source.Space) - origin.y) / weapon.Speed : 0;
            if (!Predict(new float3(point.x, height, point.y) - origin, motion, drop, weapon, out float lead))
                return false;
            point += motion * lead;
            return InRange(weapon, math.distancesq(pose.Position, point)) && InsideArc(weapon, pose, point);
        }

        private static bool ClearShot(ref MapBlueprintBlob map, in UnitDefinitionBlob source, in UnitPose pose,
            int mountIndex, float3 aim, ref float3 origin, out float3 velocity, out float time)
        {
            var weapon = source.Weapon;
            velocity = default;
            time = 0;
            if (source.Identity.UnitId == AtlasColossusFactory.UnitId)
            {
                // 六座炮均为直射。先由炮座和耳轴确定方向，再从实际炮口求飞行时间。
                if ((uint)mountIndex >= ColossusMounts.Count) return false;
                var mount = ColossusMounts.Get(mountIndex);
                if (!MovementSupport.TryGet(ref map, source, pose, out var support) || !support.Allowed)
                    return false;
                var rotation = MovementSupport.Rotation(pose.HeadingRadians, support.Normal);
                float3 chassis = new(pose.Position.x, pose.BottomY(source.Space), pose.Position.y);
                // 转入底盘局部坐标求炮座转角和耳轴俯仰，回到世界坐标后才检查静水面。
                float3 localAim = math.rotate(math.inverse(rotation), aim - chassis);
                float3 offset = localAim - mount.Ring;
                float yaw = math.atan2(offset.x, offset.z);
                float3 pivot = mount.Ring + math.rotate(quaternion.RotateY(yaw), mount.TrunnionOffset);
                float3 barrel = localAim - pivot;
                float pitch = math.atan2(barrel.y, math.length(barrel.xz));
                if (pitch < math.radians(mount.MinPitchDegrees) || pitch > math.radians(mount.MaxPitchDegrees))
                    return false;
                float3 muzzle = mount.LocalMuzzle(yaw, pitch);
                origin = chassis + math.rotate(rotation, muzzle);
                if (origin.y <= map.WaterY || math.dot(localAim - muzzle, muzzle - pivot) <= 0)
                    return false;
            }
            bool beam = weapon.Mode == WeaponMode.Beam;
            velocity = aim - origin;
            time = 1;
            if (!beam && !Ballistics.Solve(aim - origin, weapon, out velocity, out time)) return false;
            float gravity = beam ? 0 : weapon.Gravity;
            if (!weapon.Waterborne && TryWaterHit(ref map, origin, velocity, gravity, time, aim.y, out _))
                return false;
            return !MapQuery.TryGetBallisticTerrainHit(ref map, origin, velocity, gravity,
                time, weapon.Waterborne, out _);
        }

        // 瞄准与逐刻飞行共用下降段的首次入水点。水下武器和明确指定的对地落点另算。
        private static bool TryWaterHit(ref MapBlueprintBlob map, float3 start, float3 velocity,
            float gravity, float duration, float endY, out float time)
        {
            time = 0;
            if (start.y <= map.WaterY || endY > map.WaterY) return false;
            float height = start.y - map.WaterY;
            float root = math.sqrt(velocity.y * velocity.y + 2 * gravity * height);
            time = 2 * height / (root - velocity.y);
            return time <= duration && CombatHeight(ref map, start.xz + velocity.xz * time, out float ground) &&
                ground < map.WaterY;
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

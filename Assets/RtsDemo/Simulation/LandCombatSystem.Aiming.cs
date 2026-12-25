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
            if (map.HeightField.IsCreated && !PlaceMuzzle(ref map, b.Def, b.Pose, mountIndex,
                destination, false, ref aim.Origin)) return Aim.None;
            if (!Ballistics.Solve(destination - aim.Origin, weapon, out aim.Velocity, out aim.Time) ||
                !MuzzleClearsWater(b.Def, b.Pose, mountIndex, map.WaterY, aim.Velocity)) return Aim.None;
            // 地表就是预定的终点，不把撞地本身视作瞄准失败。
            if (MapQuery.TryGetBallisticTerrainHit(ref map, aim.Origin, aim.Velocity, weapon.Gravity,
                aim.Time, out float hit) && hit < aim.Time - .0001f) return Aim.None;
            aim.Point = true;
            aim.Destination = point;
            return aim;
        }

        // 航空鱼雷的弹道原点在静水面。预判与发射必须用同一释放高度，旧地图仍从机腹底面起算。
        internal static float DropDuration(in UnitDefinitionBlob source, in UnitPose pose, in WeaponProfile weapon,
            float3 origin, bool continuous, out float launchHeight)
        {
            launchHeight = origin.y;
            if (source.Identity.Domain != CombatDomain.Air || !weapon.Waterborne) return 0;
            launchHeight = pose.BottomY(source.Space);
            if (continuous && source.Identity.Faction == Faction.Atlas)
                launchHeight += UnitGeometryCatalog.AirOutlet(source.Identity.UnitId, 0).RestHeight;
            return math.max(0, launchHeight - origin.y) / weapon.Speed;
        }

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
                float drop = DropDuration(b.Def, b.Pose, weapon, origin, false, out _);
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
            if (UnitGeometryCatalog.TryGet(target, out var geometry))
                return bottom + geometry.TargetHeights[index];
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
                origin = rest;
                if (!LeadFromMount(ref map, source, pose, mountIndex, distanceSq, y, motion,
                    ref origin, ref point)) continue;
                if (ClearShot(ref map, source, pose, mountIndex, distanceSq, new float3(point.x, y, point.y),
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
            int first = FirstMount(source);
            int end = colossus ? (first == 4 ? 6 : 4) : first + 1;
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
            if (!LeadFromMount(ref map, shooter.Def, shooter.Pose, mountIndex, distanceSq, y,
                contact.Velocity, ref origin, ref point)) return false;
            if (domain == CombatDomain.Land &&
                !SurfaceEchoHeight(ref map, domain, point, shooter.Def.Flight.HighY, out y)) return false;
            return ClearShot(ref map, shooter.Def, shooter.Pose, mountIndex, distanceSq, new float3(point.x, y, point.y),
                ref origin, out velocity, out time);
        }

        // 移动目标先以当前公开位置定炮口，再沿用一次预判。静止目标只在最终射击时求炮口。
        static bool LeadFromMount(ref MapBlueprintBlob map, in UnitDefinitionBlob source, in UnitPose pose,
            int index, float distanceSq, float height, float2 motion, ref float3 origin, ref float2 point)
        {
            if (math.any(motion != 0) && !PlaceMuzzle(ref map, source, pose, index,
                new float3(point.x, height, point.y), AtlasWeapons.UsesAirDefenseMissile(distanceSq),
                ref origin)) return false;
            return LeadPoint(source, pose, origin, height, motion, ref point);
        }

        private static bool LeadPoint(in UnitDefinitionBlob source, in UnitPose pose, float3 origin,
            float height, float2 motion, ref float2 point)
        {
            var weapon = source.Weapon;
            if (source.Identity.Faction != Faction.Atlas || weapon.Mode == WeaponMode.Beam ||
                math.all(motion == 0)) return true;
            float drop = DropDuration(source, pose, weapon, origin, true, out _);
            if (!Predict(new float3(point.x, height, point.y) - origin, motion, drop, weapon, out float lead))
                return false;
            point += motion * lead;
            return InRange(weapon, math.distancesq(pose.Position, point)) && InsideArc(weapon, pose, point);
        }

        // 只读射位查询拿到的是已替换武器的单位副本，须还原实际开火使用的槽位。
        internal static int FirstMount(in UnitDefinitionBlob source)
        {
            bool aa = source.Weapon.TargetDomains == CombatDomainMask.Air;
            bool indirect = source.Weapon.Mode == WeaponMode.Indirect;
            return source.Identity.UnitId switch
            {
                AtlasColossusFactory.UnitId => aa ? 4 : 0,
                114 or 117 or 142 => source.Weapon.Waterborne ? 0 : aa ? 2 : indirect ? 3 : 1,
                119 or 175 => aa ? 1 : 0,
                144 => indirect ? 1 : 0,
                _ => 0
            };
        }

        // 同一武器槽只发一轮。使用目标公开位置选最近的炮座或入水点，等距时按烘焙顺序。
        static bool PlaceSeaMuzzle(in UnitDefinitionBlob source, in UnitPose pose, int index,
            float3 aim, float water, ref float3 origin)
        {
            ushort id = source.Identity.UnitId;
            int count = UnitGeometryCatalog.SeaMountCount(id, index);
            if (count == 0) return false;
            var rotation = quaternion.RotateY(pose.HeadingRadians);
            float3 bottom = new(pose.Position.x, pose.BottomY(source.Space), pose.Position.y);
            float3 local = math.rotate(math.inverse(rotation), aim - bottom);
            var mount = UnitGeometryCatalog.SeaMount(id, index, 0);
            for (int i = 1; i < count; i++)
            {
                var next = UnitGeometryCatalog.SeaMount(id, index, i);
                if (math.distancesq(local.xz, next.Ring.xz) < math.distancesq(local.xz, mount.Ring.xz))
                    mount = next;
            }

            // 鱼雷与垂发井使用固定出口。舰炮从水平甲板的耳轴转向目标，不使用陆军悬挂。
            float3 point = mount.Ring;
            if (!source.Weapon.Waterborne && source.Weapon.Mode == WeaponMode.Direct)
            {
                float3 delta = local - mount.Ring;
                float yaw = math.atan2(delta.x, delta.z);
                float3 pivot = mount.Ring + math.rotate(quaternion.RotateY(yaw), mount.TrunnionOffset);
                float3 direction = local - pivot;
                float pitch = math.atan2(direction.y, math.length(direction.xz));
                point = mount.LocalMuzzle(yaw, pitch);
                if (math.dot(local - point, point - pivot) <= 0 || math.dot(direction.xz, delta.xz) <= 0)
                    point = pivot;
            }
            // 近身目标可能已在舰艏出口内侧。保留发射高度，退至中轴，避免反向发射或增加最小射程。
            if (source.Weapon.MinRange == 0 && math.dot(local.xz - point.xz, local.xz) <= 0)
                point.xz = default;
            origin = bottom + math.rotate(rotation, point);
            return source.Weapon.Waterborne ? origin.y < water : origin.y > water;
        }

        // 固定机炮、弹架与机身同向。活动炮座独立旋转，双出口按公开目标位置选近侧，等距取首个。
        static bool PlaceAirMuzzle(ref MapBlueprintBlob map, in UnitDefinitionBlob source, in UnitPose pose,
            int index, float3 aim, ref float3 origin)
        {
            if (index != 0) return false;
            ushort id = source.Identity.UnitId;
            var rotation = quaternion.RotateY(pose.HeadingRadians);
            float3 bottom = new(pose.Position.x, pose.BottomY(source.Space), pose.Position.y);
            float3 local = math.rotate(math.inverse(rotation), aim - bottom);
            var mount = UnitGeometryCatalog.AirOutlet(id, 0);
            if (UnitGeometryCatalog.AirOutletCount(id) == 2)
            {
                var other = UnitGeometryCatalog.AirOutlet(id, 1);
                if (math.distancesq(local.xz, other.LocalMuzzle(0, 0).xz) <
                    math.distancesq(local.xz, mount.LocalMuzzle(0, 0).xz)) mount = other;
            }
            float3 point = mount.Ring;
            if (source.Identity.HasTurret)
            {
                float3 delta = local - mount.Ring;
                float yaw = math.atan2(delta.x, delta.z);
                float3 pivot = mount.Ring + math.rotate(quaternion.RotateY(yaw), mount.TrunnionOffset);
                float3 direction = local - pivot;
                point = mount.LocalMuzzle(yaw, math.atan2(direction.y, math.length(direction.xz)));
                if (math.dot(local - point, point - pivot) <= 0) point = pivot;
            }
            // 近身和正下方投弹仍按中心射程，不能因机鼻前伸而反向射击。
            if (source.Weapon.MinRange == 0 && math.dot(local.xz - point.xz, local.xz) <= 0)
                point.xz = default;
            origin = bottom + math.rotate(rotation, point);
            if (!source.Weapon.Waterborne) return true;
            if (origin.y <= map.WaterY || !CombatHeight(ref map, origin.xz, out float bed) ||
                bed >= map.WaterY) return false;
            origin.y = map.WaterY;
            return true;
        }

        // 建筑始终保持水平。单槽多管使用出口重心，鱼雷从出口下方的原定深度入水。
        static bool PlaceBuildingMuzzle(in UnitDefinitionBlob source, in UnitPose pose, int index,
            float3 aim, ref float3 origin)
        {
            if (!UnitGeometryCatalog.TryBuildingMount(source, index, out var mount)) return false;
            var rotation = quaternion.RotateY(pose.HeadingRadians);
            float3 bottom = pose.Center - math.up() * source.Space.HalfHeight;
            if (source.Identity.Domain == CombatDomain.SeaSurface && !source.Weapon.Waterborne)
                bottom.y += UnitGeometryCatalog.FloatOffset * UnitGeometryCatalog.BuildingSide(source.Identity.UnitId) * (2f / 3f);
            float3 local = math.rotate(math.inverse(rotation), aim - bottom);
            float3 delta = local - mount.Ring;
            float yaw = math.atan2(delta.x, delta.z);
            float3 pivot = mount.Ring + math.rotate(quaternion.RotateY(yaw), mount.TrunnionOffset);
            float3 point = pivot;
            bool indirect = source.Weapon.Mode == WeaponMode.Indirect;
            float rest = math.atan2(mount.MuzzleOffset.y, mount.MuzzleOffset.z);
            for (int pass = 0; pass < (indirect ? 3 : 1); pass++)
            {
                float3 direction = local - point;
                if (indirect && !Ballistics.Solve(direction, source.Weapon, out direction, out _)) return false;
                float pitch = math.atan2(direction.y, math.length(direction.xz)) - rest;
                point = mount.LocalMuzzle(yaw, pitch);
            }
            // 目标落在炮管或侧置炮座内时从中心轴起算，不能凭偏移量增设最小射程。
            if (source.Weapon.MinRange == 0 && (math.dot(local.xz - point.xz, local.xz) <= 0 ||
                math.dot(local.xz - pivot.xz, local.xz) <= 0))
                point = math.up() * pivot.y;
            float3 muzzle = bottom + math.rotate(rotation, point);
            if (source.Weapon.Waterborne) origin.xz = muzzle.xz;
            else origin = muzzle;
            return true;
        }

        // 只用于连续地形。按公开接触距离分配弹炮，预判后的目的地不参与选弹。
        // 普通炮位的俯仰角相对模型静止姿态，只有固定高抛弹道需要按初速度修正炮口。
        static bool PlaceMuzzle(ref MapBlueprintBlob map, in UnitDefinitionBlob source, in UnitPose pose,
            int index, float3 aim, bool missile, ref float3 origin)
        {
            ushort id = source.Identity.UnitId;
            if (source.Identity.IsStructure && source.Identity.Faction == Faction.Atlas &&
                UnitGeometryCatalog.BuildingSide(id) != 0)
                return PlaceBuildingMuzzle(source, pose, index, aim, ref origin);
            if (source.Identity.Faction == Faction.Atlas && source.Identity.Domain == CombatDomain.Air &&
                !source.Identity.IsStructure && UnitGeometryCatalog.AirOutletCount(id) > 0)
                return PlaceAirMuzzle(ref map, source, pose, index, aim, ref origin);
            if (source.Identity.Faction == Faction.Atlas && !source.Identity.IsStructure &&
                source.Identity.Domain is CombatDomain.SeaSurface or CombatDomain.Submerged &&
                UnitGeometryCatalog.SeaMountCount(id, 0) > 0)
                return PlaceSeaMuzzle(source, pose, index, aim, map.WaterY, ref origin);
            if (source.Identity.Faction != Faction.Atlas || source.Identity.Domain != CombatDomain.Land ||
                source.Identity.IsStructure || source.Weapon.Mode == WeaponMode.Beam || id == AtlasColossusFactory.UnitId ||
                !UnitGeometryCatalog.TryLand(id, out var geometry) || geometry.MountCount == 0) return true;
            if (!UnitGeometryCatalog.TryMount(id, index, missile, out var mount) ||
                !MovementSupport.TryGet(ref map, source, pose, out var support) || !support.Allowed) return false;

            var rotation = MovementSupport.Rotation(pose.HeadingRadians, support.Normal);
            float3 chassis = new(pose.Position.x, pose.BottomY(source.Space), pose.Position.y);
            var inverse = math.inverse(rotation);
            float3 local = math.rotate(inverse, aim - chassis) - mount.Ring;
            // 攻城机甲炮臂偏在一侧，转角要让目标落在炮管轴线上。
            float lateral = mount.TrunnionOffset.x;
            float horizontal = math.length(local.xz);
            bool pointBlank = source.Weapon.Mode == WeaponMode.Direct && source.Weapon.MinRange == 0;
            bool insideOffset = horizontal < math.abs(lateral);
            if (insideOffset && !pointBlank) return false;
            float yaw = math.atan2(local.x, local.z);
            if (lateral != 0 && !insideOffset) yaw -= math.asin(lateral / horizontal);
            float3 pivot = mount.Ring + math.rotate(quaternion.RotateY(yaw), mount.TrunnionOffset);
            float rest = math.atan2(mount.MuzzleOffset.y, mount.MuzzleOffset.z);
            // 炮管不参与底盘碰撞。贴身时瞄准点可能已经在炮管内，不能因此增加最小射程。
            // 侧置炮臂转不过来或俯角不足时改从炮座校核，仍受俯仰、水线与地形限制。
            float3 fromPivot = local + mount.Ring - pivot;
            if (pointBlank && (insideOffset || math.lengthsq(fromPivot) <= math.lengthsq(mount.MuzzleOffset)))
            {
                float elevation = math.atan2(fromPivot.y, math.length(fromPivot.xz)) - rest;
                if (insideOffset || math.dot(fromPivot.xz, new float2(math.sin(yaw), math.cos(yaw))) <= 0 ||
                    elevation < math.radians(mount.MinPitchDegrees) || elevation > math.radians(mount.MaxPitchDegrees))
                {
                    pivot = mount.Ring;
                    elevation = math.atan2(local.y, horizontal) - rest;
                }
                origin = chassis + math.rotate(rotation, pivot);
                return elevation >= math.radians(mount.MinPitchDegrees) && elevation <= math.radians(mount.MaxPitchDegrees);
            }
            origin = chassis + math.rotate(rotation, pivot);
            bool indirect = source.Weapon.Mode == WeaponMode.Indirect;
            for (int pass = 0; pass < (indirect ? 3 : 1); pass++)
            {
                float3 direction = aim - origin;
                if (indirect && !Ballistics.Solve(aim - origin, source.Weapon, out direction, out _)) return false;
                direction = math.rotate(inverse, direction);
                if (indirect) yaw = math.atan2(direction.x, direction.z);
                float pitch = math.atan2(direction.y, math.length(direction.xz)) - rest;
                if (pitch < math.radians(mount.MinPitchDegrees) || pitch > math.radians(mount.MaxPitchDegrees))
                    return false;
                float3 muzzle = mount.LocalMuzzle(yaw, pitch);
                if (!indirect && math.dot(local + mount.Ring - muzzle, muzzle - pivot) <= 0) return false;
                origin = chassis + math.rotate(rotation, muzzle);
            }
            return true;
        }

        private static bool ClearShot(ref MapBlueprintBlob map, in UnitDefinitionBlob source, in UnitPose pose,
            int mountIndex, float distanceSq, float3 aim, ref float3 origin, out float3 velocity, out float time)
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
            else if (!PlaceMuzzle(ref map, source, pose, mountIndex, aim,
                AtlasWeapons.UsesAirDefenseMissile(distanceSq), ref origin)) return false;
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

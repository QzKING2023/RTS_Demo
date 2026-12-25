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
        // 关闭舰载雷达或随动护盾不等于切断免费武器的火力。
        private static bool CanOperate(in Body b) =>
            b.Hp > 0 && !b.Boarding && !b.LeavingFactory &&
            !b.SiegeMechWading && !b.SubmarineWeaponsBusy && !b.Building.IsSite && b.Building.IsDeployed &&
            (!b.SensorsOffline || b.Def.Identity.Faction == Faction.Atlas && !b.Def.Identity.IsStructure);

        private static void StepWeaponState(ref Body b, uint tick)
        {
            ref var state = ref b.Weapon;
            var weapon = b.Def.Weapon;
            if (weapon.SettleTicks > 0)
            {
                // 炮架转向不打断部署。还要识别在本次移动阶段开始之前发生的推挤或原地转车。
                bool moved = math.any(b.Pose.Position != b.StartPosition) || state.HasPreviousPose &&
                    (math.any(b.StartPosition != state.PreviousPosition) || b.Pose.HeadingRadians != state.PreviousHeading);
                state.StillTicks = b.LeavingFactory || moved || b.MovementRequested ||
                    b.SiegeMechWading || b.SubmarineWeaponsBusy || b.Building.IsSite
                    ? 0 : math.min(weapon.SettleTicks, state.StillTicks + 1);
                state.PreviousPosition = b.Pose.Position;
            }
            else state.PreviousPosition = b.StartPosition;
            state.PreviousHeading = b.Pose.HeadingRadians;
            state.HasPreviousPose = true;

            if (state.BreakingAway && math.distancesq(b.Pose.Position, state.PassOrigin) > weapon.Range * weapon.Range)
                state.BreakingAway = false;

            // 已发出的炮弹不依赖供电。停电只把尚未完成的长程炮装填顺延。
            if (b.SensorsOffline && (b.Def.Identity.UnitId is 160 or 161) && state.NextFireTick >= tick)
                state.NextFireTick++;
        }

        private static bool AlreadyAssigned(in FixedList32Bytes<int> assigned, int target)
        {
            for (int i = 0; i < assigned.Length; i++)
                if (assigned[i] == target) return true;
            return false;
        }

        private static bool Aligned(in WeaponProfile weapon, in UnitIdentity identity, in Aim aim, ref float yaw)
        {
            float2 direction = identity.Faction == Faction.Atlas ? aim.Destination - aim.Origin.xz : aim.Velocity.xz;
            float desired = math.atan2(direction.x, direction.y);
            // 机头和艇艏射界已在索敌时校验，只有可转动炮位还需要等待炮口转到位。
            if (weapon.HalfArcDegrees > 0 && identity.Domain is CombatDomain.Air or CombatDomain.Submerged)
            {
                yaw = desired;
                return true;
            }
            float difference = desired - yaw;
            difference = math.atan2(math.sin(difference), math.cos(difference));
            float step = weapon.TurnRate / MatchState.TickRate;
            yaw += math.clamp(difference, -step, step);
            return math.abs(difference) <= step;
        }

        private static void FireMounts(ref MapBlueprintBlob map, ref UnitCatalogBlob catalog, SpatialGrid grid, NativeArray<Body> targets,
            ref Body b, Aim primary, int focus, ContactTargetingRules rules, DynamicBuffer<Projectile> shots,
            DynamicBuffer<ProjectileEvidence> trace, ref MatchState match)
        {
            var mount = new WeaponMount
            {
                TargetId = b.Weapon.TargetId, NextFireTick = b.Weapon.NextFireTick,
                LastFireTick = b.Weapon.LastFireTick, ShotCount = b.Weapon.ShotCount,
                WorldYawRadians = b.Yaw.WorldYawRadians
            };
            FireRound(ref b, b.Def.Weapon, 0, ref mount, primary, targets, shots, trace, ref match, map.HeightField.IsCreated);
            b.Weapon.TargetId = mount.TargetId;
            b.Weapon.NextFireTick = mount.NextFireTick;
            b.Weapon.LastFireTick = mount.LastFireTick;
            b.Weapon.ShotCount = mount.ShotCount;
            b.Yaw.WorldYawRadians = mount.WorldYawRadians;

            if (b.Def.Identity.Faction != Faction.Atlas) return;
            // 巨像优先分向压制多个可见目标。没有别的目标时可集火同一个。
            bool spread = b.Def.Identity.UnitId == 122;
            var assigned = new FixedList32Bytes<int>();
            if (spread && primary.Target >= 0) assigned.Add(primary.Target);
            for (int index = 1; index <= b.Weapon.Additional.Capacity; index++)
            {
                var profile = catalog.GetAdditionalWeapon(b.Def, index);
                if (profile.Mode == WeaponMode.None)
                {
                    // 要塞起飞或暂停作战时保留各炮位冷却，清除已失效的目标。
                    for (int old = index - 1; old < b.Weapon.Additional.Length; old++)
                    {
                        var idle = b.Weapon.Additional[old];
                        idle.TargetId = 0;
                        b.Weapon.Additional[old] = idle;
                    }
                    break;
                }
                if (b.Weapon.Additional.Length < index) b.Weapon.Additional.Add(new WeaponMount());
                mount = b.Weapon.Additional[index - 1];
                var gun = b;
                gun.Def.Weapon = profile;
                var aim = SelectAim(ref map, grid, targets, gun, focus, rules, index, assigned);
                if (spread && !aim.Valid && assigned.Length > 0)
                    aim = SelectAim(ref map, grid, targets, gun, focus, rules, index);
                if (spread && aim.Target >= 0) assigned.Add(aim.Target);
                FireRound(ref b, profile, index, ref mount, aim, targets, shots, trace, ref match, map.HeightField.IsCreated);
                b.Weapon.Additional[index - 1] = mount;
            }
        }

        private static void FireRound(ref Body b, WeaponProfile weapon, int index, ref WeaponMount mount,
            in Aim aim, NativeArray<Body> targets, DynamicBuffer<Projectile> shots,
            DynamicBuffer<ProjectileEvidence> trace, ref MatchState match, bool continuous)
        {
            mount.TargetId = aim.Target < 0 ? 0 : targets[aim.Target].Id;
            if (!aim.Valid || !Aligned(weapon, b.Def.Identity, aim, ref mount.WorldYawRadians) ||
                match.Tick < mount.NextFireTick || b.Weapon.StillTicks < weapon.SettleTicks ||
                weapon.RequiresPass && b.Weapon.BreakingAway) return;

            var target = aim.Target < 0 ? default : targets[aim.Target];
            var echo = target.Intel.ForTeam(b.Owner.TeamIndex);
            bool anonymous = (echo.Mask & IntelMask.Optical) == 0;
            if (index == 0 && b.Def.Identity.Faction == Faction.Atlas && !aim.Point)
            {
                // 弹炮共用锁定与冷却，只在击发瞬间按此时的水平距离选择弹种。
                float dist = math.distancesq(b.Pose.Position, echo.Position);
                weapon = AtlasWeapons.AtRange(b.Def.Identity.UnitId, weapon, dist);
                if (b.Def.Identity.UnitId == 127)
                {
                    b.Weapon.LastMissile = AtlasWeapons.UsesAirDefenseMissile(dist);
                    if (b.Weapon.LastMissile) b.Weapon.MissileCount++;
                }
            }

            if (weapon.RequiresPass)
            {
                b.Weapon.PassOrigin = aim.Destination;
                b.Weapon.BreakingAway = true;
            }
            float drop = DropDuration(b.Def, b.Pose, weapon, aim.Origin, continuous, out float launchHeight);
            int rounds = math.max(1, weapon.Salvo);
            for (int barrel = 0; barrel < rounds; barrel++)
            {
                var round = new Projectile
                {
                    ShotId = ++match.NextShotId, LaunchTick = match.Tick, MountIndex = (byte)index,
                    Team = b.Owner.TeamIndex, SourceSeat = b.Owner.SeatIndex, SourceId = b.Id,
                    Origin = aim.Origin, Velocity = aim.Velocity, Gravity = weapon.Gravity,
                    TargetDomains = weapon.TargetDomains, Waterborne = weapon.Waterborne,
                    AnonymousAim = anonymous, AimPosition = aim.Point ? b.Order.GroundPosition :
                        anonymous ? echo.Position : default,
                    Lifetime = Projectile.FlightLifetime(aim.Time + drop, weapon.Gravity),
                    DropSeconds = drop, LaunchHeight = drop > 0 ? launchHeight : aim.Origin.y,
                    Damage = weapon.Damage, GroundSplashOnly = weapon.GroundSplashOnly,
                    SplashRadius = weapon.GroundSplashOnly && echo.Domain != CombatDomain.Land
                        ? 0 : weapon.SplashRadius
                };
                shots.Add(round);
                if (trace.IsCreated) ProjectileEvidence.Record(trace, ProjectileEvent.Launch, match.Tick, round, target,
                    groundLaunch: aim.Point);
            }
            mount.LastFireTick = match.Tick;
            mount.ShotCount++;
            int reload = weapon.ReloadTicks;
            if (weapon.ShortenEvenReload && (mount.ShotCount & 1) == 0) reload--;
            mount.NextFireTick = match.Tick + (uint)reload;
        }
    }
}

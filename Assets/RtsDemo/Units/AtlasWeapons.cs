using RtsDemo.Core;
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public static partial class AtlasWeapons
    {
        private const CombatDomainMask Surface = CombatDomainMask.Land | CombatDomainMask.SeaSurface;
        private const CombatDomainMask Water = CombatDomainMask.SeaSurface | CombatDomainMask.Submerged;
        private const CombatDomainMask Air = CombatDomainMask.Air;

        internal static void Configure(UnitDefinitionAsset unit)
        {
            ConfigureLand(unit);
            ConfigureSeaAir(unit);
            ConfigureDefense(unit);
            ConfigureMounts(unit);
            if (unit.Weapon.Mode != WeaponMode.None && unit.Domain is CombatDomain.Land or CombatDomain.SeaSurface)
                unit.Turret = new UnitTurretConfig
                {
                    HasTurret = true, TurretOffset = new UnityEngine.Vector3(0, .12f, .03f)
                };
        }

        // 只在生成默认目录时组装炮位。行星要塞的防空炮按核心当前阶梯取值。
        private static void ConfigureMounts(UnitDefinitionAsset unit)
        {
            unit.AdditionalWeaponsByTier = unit.Chassis.IsCommandCore;
            var weapons = new System.Collections.Generic.List<WeaponProfile>();
            int groups = unit.AdditionalWeaponsByTier ? 3 : 1;
            for (int group = 0; group < groups; group++)
            {
                var tier = unit.AdditionalWeaponsByTier ? (TechTier)(group + 1) : unit.Tier;
                for (int index = 1; ; index++)
                {
                    WeaponProfile weapon = default;
                    SeaAirMount(unit.UnitId, index, ref weapon);
                    DefenseMount(unit.UnitId, tier, index, ref weapon);
                    if (weapon.Mode == WeaponMode.None) break;
                    weapons.Add(weapon);
                }
            }
            unit.AdditionalWeapons = weapons.ToArray();
        }

        public static WeaponProfile AtRange(ushort id, WeaponProfile weapon, float distanceSq)
        {
            SelectLandRound(id, distanceSq, ref weapon);
            return weapon;
        }

        private static WeaponProfile Shot(CombatDomainMask targets, float range, float speed, float damage,
            int reloadTicks, float turnDegrees, float splashRadius = 0, float gravity = 0,
            float minRange = 0, float halfArc = 0, int settleTicks = 0, int salvo = 0, float muzzle = .7f,
            bool horizontalSpeed = false, bool requiresPass = false, bool groundSplashOnly = false,
            bool shortenEvenReload = false) => new()
        {
            Mode = gravity > 0 ? WeaponMode.Indirect : WeaponMode.Direct,
            Waterborne = (targets & CombatDomainMask.Submerged) != 0,
            TargetDomains = targets, Range = range, Speed = speed, Damage = damage, ReloadTicks = reloadTicks,
            TurnRate = math.radians(turnDegrees), MuzzleHeight = muzzle, SplashRadius = splashRadius, Gravity = gravity,
            MinRange = minRange, HalfArcDegrees = halfArc, SettleTicks = settleTicks, Salvo = salvo,
            HorizontalSpeed = horizontalSpeed, RequiresPass = requiresPass, GroundSplashOnly = groundSplashOnly,
            ShortenEvenReload = shortenEvenReload
        };
    }
}

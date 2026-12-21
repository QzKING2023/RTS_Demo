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
            if (unit.Weapon.Mode != WeaponMode.None && unit.Domain is CombatDomain.Land or CombatDomain.SeaSurface)
                unit.Turret = new UnitTurretConfig
                {
                    HasTurret = true, TurretOffset = new UnityEngine.Vector3(0, .12f, .03f)
                };
        }

        // 从 1 开始连续编号。主武器关闭时，整组武器都不可用（例如未竣工的工地）。
        public static WeaponProfile Additional(in UnitDefinitionBlob unit, int index)
        {
            WeaponProfile weapon = default;
            if (unit.Identity.Faction != Faction.Atlas || unit.Weapon.Mode == WeaponMode.None) return weapon;
            SeaAirMount(unit.Identity.UnitId, index, ref weapon);
            DefenseMount(unit.Identity.UnitId, unit.Identity.Tier, index, ref weapon);
            return weapon;
        }

        public static WeaponProfile AtRange(ushort id, WeaponProfile weapon, float distanceSq)
        {
            SelectLandRound(id, distanceSq, ref weapon);
            return weapon;
        }

        private static WeaponProfile Shot(CombatDomainMask targets, float range, float speed, float damage,
            int reloadTicks, float turnDegrees, float splashRadius = 0, float gravity = 0,
            float minRange = 0, float halfArc = 0, int settleTicks = 0, int salvo = 0, float muzzle = .7f,
            bool horizontalSpeed = false, bool requiresPass = false, bool groundSplashOnly = false) => new()
        {
            Mode = gravity > 0 ? WeaponMode.Indirect : WeaponMode.Direct,
            Waterborne = (targets & CombatDomainMask.Submerged) != 0,
            TargetDomains = targets, Range = range, Speed = speed, Damage = damage, ReloadTicks = reloadTicks,
            TurnRate = math.radians(turnDegrees), MuzzleHeight = muzzle, SplashRadius = splashRadius, Gravity = gravity,
            MinRange = minRange, HalfArcDegrees = halfArc, SettleTicks = settleTicks, Salvo = salvo,
            HorizontalSpeed = horizontalSpeed, RequiresPass = requiresPass, GroundSplashOnly = groundSplashOnly
        };
    }
}

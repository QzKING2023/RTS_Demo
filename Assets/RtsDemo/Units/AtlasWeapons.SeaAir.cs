using RtsDemo.Core;

namespace RtsDemo.Units
{
    public static partial class AtlasWeapons
    {
        // 双探测器独立开关时，声呐耗能等于目录总耗能减去雷达耗能。
        public static float RadarUpkeep(ushort id) => id switch
        {
            117 => 6,
            142 => 15,
            _ => 0
        };

        // 每 0.25 秒一发在 30 Hz 下为 7.5 步。切换目标时不重置开火次数。
        public static int ReloadTicks(ushort unitId, int mountIndex, WeaponProfile weapon, uint shotCount) =>
            unitId == 117 && mountIndex == 2 && (shotCount & 1) == 0
                ? weapon.ReloadTicks - 1 : weapon.ReloadTicks;

        private static void ConfigureSeaAir(UnitDefinitionAsset unit)
        {
            if (unit.Domain is not (CombatDomain.Air or CombatDomain.SeaSurface or CombatDomain.Submerged)) return;
            ushort id = unit.UnitId;
            if (unit.Domain == CombatDomain.Air)
            {
                unit.Space.ClearanceAbove = .25f;
                unit.Space.ClearanceBelow = .25f;
            }
            unit.Economy.EnergyUpkeep = id switch
            {
                114 => 2,
                117 => RadarUpkeep(id) + 4,
                142 => RadarUpkeep(id) + 8,
                104 => 4,
                120 => 8,
                134 => 6,
                121 => 15,
                _ => 0
            };

            if (id == 139)
                unit.Economy = new EconomyProfile
                {
                    EnergyUpkeep = 24, ShieldRadius = 2, ShieldHealth = 2400,
                    ShieldRecharge = 30, ShieldCooldownTicks = 300
                };

            unit.Weapon = id switch
            {
                // 三阶驱逐舰沿用反潜主通道。舰炮与防空各有自己的目标和装填时间。
                114 => Shot(CombatDomainMask.Submerged, 14, 24, 80, 60, 180),
                117 => Shot(CombatDomainMask.Submerged, 20, 30, 440, 60, 180),
                142 => Shot(CombatDomainMask.Submerged, 26, 38, 1920, 60, 180),
                143 => Shot(Air, 32, 90, 120, 6, 180, muzzle: 1.6f),
                144 => Shot(Air, 40, 105, 520, 6, 180, muzzle: 2),
                119 => Shot(Surface, 46, 80, 6400, 60, 40, muzzle: 2.2f),
                104 => Shot(Water, 18, 30, 600, 90, 75, halfArc: 60),
                120 => Shot(Water, 24, 38, 2600, 90, 60, halfArc: 60),
                105 => Shot(Air, 16, 80, 30, 12, 150, halfArc: 35, muzzle: .3f),
                131 => Shot(Air, 21, 100, 165, 12, 135, halfArc: 35, muzzle: .4f),
                137 => Shot(Air, 26, 120, 680, 12, 120, halfArc: 35, muzzle: .5f),
                128 => Bomb(0, 6, 30, 120, 150, 90, 1.6f),
                132 => Bomb(12, 24, 36, 660, 180, 75, 2.6f),
                138 => Bomb(16, 30, 42, 2640, 210, 60, 3.6f),
                136 => Shot(Water, 18, 32, 920, 150, 90, minRange: 5, halfArc: 20, requiresPass: true),
                141 => Shot(Water, 23, 40, 3740, 180, 75, minRange: 7, halfArc: 20, requiresPass: true),
                135 => Shot(Surface, 15, 60, 110, 9, 180, muzzle: .2f),
                // 双管共用目标和射击节奏，不为机翼火箭挂点添加额外伤害。
                140 => Shot(Surface, 19, 72, 450, 9, 180, muzzle: .2f),
                133 => Shot(Air | CombatDomainMask.Land, 10, 65, 12, 6, 150, muzzle: .5f),
                139 => Shot(Air | CombatDomainMask.Land, 12, 80, 75, 9, 120, 1.6f,
                    muzzle: .6f, groundSplashOnly: true),
                _ => default
            };
            if (id is 133 or 135 or 139 or 140)
                unit.Turret = new UnitTurretConfig
                {
                    HasTurret = true,
                    TurretOffset = new UnityEngine.Vector3(0, unit.Weapon.MuzzleHeight - unit.Space.HalfHeight, .1f)
                };
        }

        private static WeaponProfile Bomb(float min, float max, float speed, float damage,
            int reloadTicks, float turnDegrees, float radius) =>
            Shot(Surface, max, speed, damage, reloadTicks, turnDegrees, radius, 16,
                minRange: min, halfArc: 20, muzzle: .1f, horizontalSpeed: true, requiresPass: true);

        private static void SeaAirMount(ushort id, int index, ref WeaponProfile weapon)
        {
            weapon = (id, index) switch
            {
                (114, 1) => Shot(Surface, 18, 42, 60, 30, 90, muzzle: 1.1f),
                (117, 1) => Shot(Surface, 23, 55, 340, 30, 90, muzzle: 1.4f),
                (142, 1) => Shot(Surface, 28, 68, 1440, 30, 90, muzzle: 1.7f),
                (114, 2) => Shot(Air, 16, 60, 12, 9, 180, muzzle: 1.2f),
                (117, 2) => Shot(Air, 24, 75, 60, 8, 180, muzzle: 1.6f),
                (142, 2) => Shot(Air, 30, 90, 210, 6, 180, muzzle: 2),
                (119, 1) => Shot(Air, 16, 75, 90, 9, 180, muzzle: 2.4f),
                (142, 3) or (144, 1) => Shot(Surface, 56, 38, 1600, 150, 180, 2.5f, 16,
                    minRange: 18, muzzle: 2),
                _ => weapon
            };
        }
    }
}

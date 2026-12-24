using RtsDemo.Core;

namespace RtsDemo.Units
{
    public static partial class AtlasWeapons
    {
        private static void ConfigureDefense(UnitDefinitionAsset unit)
        {
            bool first = unit.Tier == TechTier.T1;
            bool second = unit.Tier == TechTier.T2;
            switch (unit.UnitId)
            {
                case 122: unit.Weapon = ColossusMain(); break;
                case 145: unit.Weapon = Shot(Surface, 24, 36, 60, 30, 100, muzzle: 2); break;
                case 146: unit.Weapon = Shot(Surface, 28, 44, 320, 36, 80, muzzle: 2); break;
                case 147: unit.Weapon = Shot(Surface, 38, 52, 1100, 45, 60, muzzle: 3); break;
                case >= 148 and <= 150: unit.Weapon = AirDefense(unit.Tier); break;
                case 151: unit.Weapon = Shot(Water, 20, 26, 80, 120, 90); break;
                case 152: unit.Weapon = Shot(Water, 26, 32, 360, 120, 90); break;
                case 153: unit.Weapon = Shot(Water, 32, 38, 1200, 120, 90); break;
                case >= 154 and <= 156:
                    unit.Combat.RadarRange = first ? 64 : second ? 96 : 128;
                    unit.Economy.EnergyUpkeep = first ? 3 : second ? 12 : 30;
                    break;
                case >= 157 and <= 159:
                    unit.Combat.SonarRange = first ? 36 : second ? 52 : 72;
                    unit.Economy.EnergyUpkeep = first ? 2 : second ? 6 : 15;
                    break;
                case 160:
                case 161:
                    unit.Combat.OpticalRange = second ? 18 : 22;
                    unit.Economy.EnergyUpkeep = second ? 24 : 120;
                    // 分册给出水平初速，垂直初速按目标高度和飞行时间求得。
                    unit.Weapon = second
                        ? Shot(Surface, 88, 22, 1350, 180, 30, 3, 16, minRange: 24, muzzle: 3, horizontalSpeed: true)
                        : Shot(Surface, 176, 22, 5400, 240, 20, 5, 16, minRange: 36, muzzle: 5, horizontalSpeed: true);
                    break;
                case 162:
                case 163:
                    unit.Combat.OpticalRange = second ? 18 : 22;
                    unit.Economy.EnergyUpkeep = second ? 12 : 60;
                    break;
                case 164:
                case 165:
                    unit.Combat.OpticalRange = second ? 18 : 22;
                    unit.Economy.EnergyUpkeep = second ? 12 : 48;
                    break;
                case 166:
                case 167:
                    unit.Combat.OpticalRange = second ? 18 : 22;
                    unit.Economy.EnergyUpkeep = second ? 36 : 144;
                    unit.Economy.ShieldRadius = second ? 12 : 20;
                    unit.Economy.ShieldHealth = second ? 2400 : 9600;
                    unit.Economy.ShieldRecharge = second ? 120 : 480;
                    unit.Economy.ShieldCooldownTicks = second ? 240 : 360;
                    break;
            }
        }

        private static WeaponProfile AirDefense(TechTier tier) => tier switch
        {
            TechTier.T1 => Shot(Air, 26, 65, 36, 15, 180, muzzle: 1),
            TechTier.T2 => Shot(Air, 36, 80, 170, 15, 180, muzzle: 2),
            TechTier.T3 => Shot(Air, 46, 95, 540, 15, 180, muzzle: 2),
            _ => default
        };

        public static WeaponProfile FortressMain(TechTier tier) => tier switch
        {
            TechTier.T1 => Shot(Surface, 22, 36, 180, 75, 60, splashRadius: 2, muzzle: 5),
            TechTier.T2 => Shot(Surface, 28, 44, 960, 75, 60, splashRadius: 3, muzzle: 5),
            TechTier.T3 => Shot(Surface, 38, 52, 3300, 75, 60, splashRadius: 4, muzzle: 5),
            _ => default
        };

        private static WeaponProfile ColossusMain() =>
            Shot(Surface, 56, 60, 1800, 72, 36, salvo: 3, muzzle: ColossusMounts.Get(0).RestHeight);

        private static void DefenseMount(ushort id, TechTier tier, int index, ref WeaponProfile weapon)
        {
            // 巨像的四座三联装主炮和两座防空炮分别瞄准和装填。
            if (id == 122)
            {
                if (index is >= 1 and <= 3) weapon = ColossusMain();
                else if (index is 4 or 5) weapon = Shot(Air, 40, 96, 240, 12, 180, muzzle: ColossusMounts.Get(index).RestHeight);
            }
            // 要塞两侧防空炮交替射击，共用一个目标和一次装填。
            if (id == 175 && index == 1)
            {
                weapon = AirDefense(tier);
                weapon.MuzzleHeight = 4;
            }
        }
    }
}

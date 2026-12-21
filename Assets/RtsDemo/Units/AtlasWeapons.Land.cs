namespace RtsDemo.Units
{
    public static partial class AtlasWeapons
    {
        private static void ConfigureLand(UnitDefinitionAsset unit)
        {
            switch (unit.UnitId)
            {
                case 113: unit.Weapon = default; break;
                case 111: unit.Weapon = Shot(Surface, 16, 40, 40, 30, 150); break;
                case 102: unit.Weapon = Shot(Surface, 19, 46, 240, 36, 110); break;
                case 125: unit.Weapon = Shot(Surface, 22, 52, 480, 18, 90); break;
                case 118:
                    unit.Weapon = Shot(Surface, 36, 38, 3600, 150, 45, halfArc: 60, settleTicks: 30, muzzle: 2);
                    break;

                case 124: unit.Weapon = Shot(Air, 18, 65, 10, 6, 240); break;
                case 116: unit.Weapon = Shot(Air, 24, 80, 78, 9, 210, splashRadius: 1.5f); break;
                case 127: unit.Weapon = AdvancedAirDefense(false); break;

                case 123: unit.Weapon = Shot(Surface, 36, 28, 90, 90, 75, 1.5f, 16, minRange: 8, settleTicks: 15); break;
                case 115: unit.Weapon = Shot(Surface, 48, 34, 540, 108, 55, 2.2f, 16, minRange: 11, settleTicks: 30); break;
                case 126: unit.Weapon = Shot(Surface, 64, 40, 2880, 144, 40, 3, 16, minRange: 14, settleTicks: 45); break;
            }
        }

        // 机炮与导弹共用索敌范围、预判弹速和同一份装填计时。
        private static WeaponProfile AdvancedAirDefense(bool missile) =>
            Shot(Air, 30, 95, missile ? 600 : 200, missile ? 18 : 6, 180, splashRadius: missile ? 1.5f : 0);

        public static bool UsesAirDefenseMissile(float distanceSq) => distanceSq > 24 * 24;

        private static void SelectLandRound(ushort id, float distanceSq, ref WeaponProfile weapon)
        {
            if (id == 127 && weapon.Mode != WeaponMode.None)
                weapon = AdvancedAirDefense(UsesAirDefenseMissile(distanceSq));
        }
    }
}

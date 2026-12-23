namespace RtsDemo.Core
{
    public enum ElevationTier : byte { Seabed, Shallows, Plains, Plateau }
    [System.Flags]
    public enum CombatDomainMask : byte { None=0, Land=1, SeaSurface=2, Submerged=4, Air=8, All=15 }

    public enum CombatDomain : byte { Land, SeaSurface, Submerged, Air }
    public enum TechTier : byte { T1 = 1, T2, T3, Experimental }
    public enum Faction : byte { Atlas, Lattice, Amalgam }
    public enum TacticalRole : byte
    {
        DirectFrontline, MobileRaid, IndirectArtillery, HeavyBreacher, AAInterceptor, AntiSub, ReconSensor,
        TransportSupport = 7
    }

    public static class TacticalRoleRules
    {
        public const int DirectCombatCount = 7;
        public static readonly TacticalRole[] DirectCombatRoles =
        {
            TacticalRole.DirectFrontline, TacticalRole.MobileRaid, TacticalRole.IndirectArtillery,
            TacticalRole.HeavyBreacher, TacticalRole.AAInterceptor, TacticalRole.AntiSub, TacticalRole.ReconSensor
        };

        public static bool IsDirectCombat(this TacticalRole role) => (int)role < DirectCombatCount;
    }
}

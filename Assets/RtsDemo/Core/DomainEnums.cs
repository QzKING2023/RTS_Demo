namespace RtsDemo.Core
{
    public enum ElevationTier : byte { Seabed, Shallows, Plains, Plateau }
    public enum CombatDomain : byte { Land, SeaSurface, Submerged, Air }
    public enum TechTier : byte { T1 = 1, T2, T3, Experimental }
    public enum Faction : byte { Atlas, Lattice, Amalgam }
    public enum TacticalRole : byte
    {
        DirectFrontline, MobileRaid, IndirectArtillery, HeavyBreacher, AAInterceptor, AntiSub, ReconSensor
    }
}

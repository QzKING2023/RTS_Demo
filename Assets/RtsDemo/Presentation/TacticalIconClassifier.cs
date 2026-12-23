using System;
using RtsDemo.Core;

namespace RtsDemo.Presentation
{
    public enum TacticalIconShape : byte
    {
        CommandCoreStar,
        AirChevron,
        SubmergedKeel,
        SurfaceHull,
        ArtilleryDiamond,
        ReconCircle,
        AaCrossbar
    }

    public static class TacticalIconClassifier
    {
        public static TacticalIconShape Classify(CombatDomain domain, TacticalRole role, bool isCommandCore)
        {
            if (isCommandCore)
                return TacticalIconShape.CommandCoreStar;

            return domain switch
            {
                CombatDomain.Air => TacticalIconShape.AirChevron,
                CombatDomain.Submerged => TacticalIconShape.SubmergedKeel,
                CombatDomain.Land or CombatDomain.SeaSurface => role switch
                {
                    TacticalRole.DirectFrontline or TacticalRole.MobileRaid or TacticalRole.HeavyBreacher
                        or TacticalRole.AntiSub or TacticalRole.TransportSupport => TacticalIconShape.SurfaceHull,
                    TacticalRole.IndirectArtillery => TacticalIconShape.ArtilleryDiamond,
                    TacticalRole.ReconSensor => TacticalIconShape.ReconCircle,
                    TacticalRole.AAInterceptor => TacticalIconShape.AaCrossbar,
                    _ => throw new ArgumentOutOfRangeException(nameof(role))
                },
                _ => throw new ArgumentOutOfRangeException(nameof(domain))
            };
        }

        public static int GetTierPipCount(TechTier tier) => tier switch
        {
            TechTier.T1 => 1,
            TechTier.T2 => 2,
            TechTier.T3 => 3,
            TechTier.Experimental => 0,
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        public static bool HasExperimentalBar(TechTier tier) => tier == TechTier.Experimental;

        public static bool HasExperimentalInnerRing(TechTier tier) => tier == TechTier.Experimental;
    }
}

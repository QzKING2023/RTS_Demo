using System;
using UnityEngine;
using Unity.Mathematics;

namespace RtsDemo.Core
{
    public enum PaletteToken
    {
        TerrainSeabed,
        TerrainShallows,
        TerrainPlains,
        TerrainPlateau,
        TerrainCliffRim,
        TerrainCliffShadow,
        TerrainRamp,
        TerrainGridLine,
        MassDeposit,
        EnergyAccent,
        EnergyShield,
        WreckageNeutral,
        AlertDanger,
        DormantGrey,
        UnitInkOutline,
        TurretHighlight,
        SeatA1,
        SeatB1,
        SeatA2,
        SeatB2,
        SeatA3,
        SeatB3,
        SeatA4,
        SeatB4,
        UiSurfacePrimary,
        UiSurfaceInset,
        UiSurfaceHeader,
        UiBorderHard,
        UiBorderSubtle,
        UiTextPrimary,
        UiTextSecondary,
        UiTextMuted,
        RampStripe,
        UiHardShadow,
        EnergyShieldRim,
        EnergyShieldFill,
        AtlasHullBase,
        LatticeCoreBase,
        AmalgamNucleus,
        TacticalIconBorder,
        SubmergedHydroRing,
        SonarContactPulse,
        KineticTracer,
        CoastGrass,
        CoastHighland,
        CoastShelf,
        CoastChannel,
        CoastWater,
        CoastLagoon,
        CoastFoam,
        CoastSky,
        CoastHaze,
        CoastPeak,
        CoastSun,
        CoastField,
        CoastStone,
        CoastRim,
        CoastRamp,
        CoastShade,
        CoastPine,
        CoastFir,
    }

    public static class Palette
    {
        // 天光倍率保留浮点精度，午后的红色分量超过 1，不能转成 Color32。
        public static readonly Color DawnTint = new Color(.94f, .79f, .73f);
        public static readonly Color NoonTint = Color.white;
        public static readonly Color AfternoonTint = new Color(1.04f, .91f, .78f);
        public static readonly Color DuskTint = new Color(.86f, .56f, .54f);
        public static readonly Color NightTint = new Color(.25f, .38f, .62f);
        public static readonly Color NightAmbient = new Color(.19f, .26f, .41f);

        // 地形着色器将顶点色的四个通道作为材质权重，保留浮点精度。
        public static Color TerrainWeights(float meadow, float soil, float rock, float submerged) =>
            new Color(meadow, soil, rock, submerged);
        public static readonly Color NeutralVertexTint = Color.white;

        public static float4 ToFloat4(Color32 c) => new float4(c.r, c.g, c.b, c.a) / 255f;

        public static Color32 GetColor(PaletteToken token) => token switch
        {
            PaletteToken.TerrainSeabed => Rgba(0x12293DFF),
            PaletteToken.TerrainShallows => Rgba(0x1D415EFF),
            PaletteToken.TerrainPlains => Rgba(0x2F363DFF),
            PaletteToken.TerrainPlateau => Rgba(0x434C55FF),
            PaletteToken.TerrainCliffRim => Rgba(0x7C8B99FF),
            PaletteToken.TerrainCliffShadow => Rgba(0x12161AFF),
            PaletteToken.TerrainRamp => Rgba(0x55606BFF),
            PaletteToken.TerrainGridLine => Rgba(0xFFFFFF0D),
            PaletteToken.MassDeposit => Rgba(0x00E676FF),
            PaletteToken.EnergyAccent => Rgba(0xFFC400FF),
            PaletteToken.EnergyShield => Rgba(0x00E5FFFF),
            PaletteToken.WreckageNeutral => Rgba(0x636E78FF),
            PaletteToken.AlertDanger => Rgba(0xFF2A55FF),
            PaletteToken.DormantGrey => Rgba(0x475569FF),
            PaletteToken.UnitInkOutline => Rgba(0x0B0E12FF),
            PaletteToken.TurretHighlight => Rgba(0xF1F5F9FF),
            PaletteToken.SeatA1 => Rgba(0x00E5FFFF),
            PaletteToken.SeatB1 => Rgba(0xFF6D00FF),
            PaletteToken.SeatA2 => Rgba(0x00E676FF),
            PaletteToken.SeatB2 => Rgba(0xFF2A55FF),
            PaletteToken.SeatA3 => Rgba(0x448AFFFF),
            PaletteToken.SeatB3 => Rgba(0xFFC400FF),
            PaletteToken.SeatA4 => Rgba(0x1DE9B6FF),
            PaletteToken.SeatB4 => Rgba(0xFF4081FF),
            PaletteToken.UiSurfacePrimary => Rgba(0x131920ED),
            PaletteToken.UiSurfaceInset => Rgba(0x0F141AFF),
            PaletteToken.UiSurfaceHeader => Rgba(0x141B24FF),
            PaletteToken.UiBorderHard => Rgba(0x0B0E12FF),
            PaletteToken.UiBorderSubtle => Rgba(0x263240FF),
            PaletteToken.UiTextPrimary => Rgba(0xF8FAFCFF),
            PaletteToken.UiTextSecondary => Rgba(0xCBD5E1FF),
            PaletteToken.UiTextMuted => Rgba(0x94A3B8FF),
            PaletteToken.RampStripe => Rgba(0xFFFFFF47),
            PaletteToken.UiHardShadow => Rgba(0x0000006B),
            PaletteToken.EnergyShieldRim => WithAlpha(GetColor(PaletteToken.EnergyShield), 173),
            PaletteToken.EnergyShieldFill => WithAlpha(GetColor(PaletteToken.EnergyShield), 28),
            PaletteToken.AtlasHullBase => Rgba(0x232C36FF),
            PaletteToken.LatticeCoreBase => Rgba(0x162330FF),
            PaletteToken.AmalgamNucleus => Rgba(0xFFFFFFFF),
            PaletteToken.TacticalIconBorder => Rgba(0x090D14FF),
            PaletteToken.KineticTracer => Rgba(0xFDE047FF),
            PaletteToken.SonarContactPulse => Rgba(0x38BDF8FF),
            PaletteToken.SubmergedHydroRing => Rgba(0x7DD3FCFF),
            PaletteToken.CoastGrass => Rgba(0x749F61FF),
            PaletteToken.CoastHighland => Rgba(0x88B588FF),
            PaletteToken.CoastShelf => Rgba(0x5BACCEFF),
            PaletteToken.CoastChannel => Rgba(0x2E6EB2FF),
            PaletteToken.CoastWater => Rgba(0x397DC1AE),
            PaletteToken.CoastLagoon => Rgba(0x68C2DEAE),
            PaletteToken.CoastFoam => Rgba(0xDBF5E4DC),
            PaletteToken.CoastSky => Rgba(0x69ADD9FF),
            PaletteToken.CoastHaze => Rgba(0xC4E2EEFF),
            PaletteToken.CoastPeak => Rgba(0x729AADFF),
            PaletteToken.CoastSun => Rgba(0xFFF0D2FF),
            PaletteToken.CoastField => Rgba(0xB9BF83FF),
            PaletteToken.CoastStone => Rgba(0x7B899AFF),
            PaletteToken.CoastRim => Rgba(0xACBBC4FF),
            PaletteToken.CoastRamp => Rgba(0x988E7BFF),
            PaletteToken.CoastShade => Rgba(0x283D5559),
            PaletteToken.CoastPine => Rgba(0x6B9652FF),
            PaletteToken.CoastFir => Rgba(0x30705CFF),
            _ => throw new ArgumentOutOfRangeException(nameof(token))
        };

        public static PaletteToken ForTier(ElevationTier tier) => tier switch
        {
            ElevationTier.Seabed => PaletteToken.TerrainSeabed,
            ElevationTier.Shallows => PaletteToken.TerrainShallows,
            ElevationTier.Plains => PaletteToken.TerrainPlains,
            ElevationTier.Plateau => PaletteToken.TerrainPlateau,
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        public static PaletteToken ForSeat(byte seatIndex) => seatIndex switch
        {
            0 => PaletteToken.SeatA1,
            1 => PaletteToken.SeatA2,
            2 => PaletteToken.SeatA3,
            3 => PaletteToken.SeatA4,
            4 => PaletteToken.SeatB1,
            5 => PaletteToken.SeatB2,
            6 => PaletteToken.SeatB3,
            7 => PaletteToken.SeatB4,
            _ => throw new ArgumentOutOfRangeException(nameof(seatIndex))
        };

        public static byte TeamForSeat(byte seatIndex) => seatIndex switch
        {
            < 8 => (byte)(seatIndex / 4),
            _ => throw new ArgumentOutOfRangeException(nameof(seatIndex))
        };

        private static Color32 Rgba(uint rgba) =>
            new((byte)(rgba >> 24), (byte)(rgba >> 16), (byte)(rgba >> 8), (byte)rgba);

        public static Color32 WithAlpha(Color32 color, byte alpha) => new(color.r, color.g, color.b, alpha);
    }
}

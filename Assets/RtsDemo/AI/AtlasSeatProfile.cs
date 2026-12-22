using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("RtsDemo.Tests.EditMode")]

namespace RtsDemo.AI
{
    public enum AtlasProfileMode : byte { Seeded, Standard, Aggro, Defense, Tech }
    public enum AtlasSecondaryDomain : byte { LandOnly, AirPreferred, NavalIfPossible }

    public struct AtlasProfilePolicy : IComponentData
    {
        public AtlasProfileMode DefaultMode;
        public FixedList32Bytes<byte> SeatModeOverrides;

        public AtlasProfileMode GetMode(byte seat)
        {
            byte value = seat < 8 && seat < SeatModeOverrides.Length ? SeatModeOverrides[seat] : (byte)0;
            return value == 0 ? DefaultMode : (AtlasProfileMode)(value - 1);
        }

        public void SetSeatMode(byte seat, AtlasProfileMode mode)
        {
            if (seat >= 8) throw new System.ArgumentOutOfRangeException(nameof(seat));
            while (SeatModeOverrides.Length <= seat) SeatModeOverrides.Add(0);
            SeatModeOverrides[seat] = (byte)(1 + (byte)mode);
        }
    }

    public readonly struct AtlasSeatProfile
    {
        public readonly AtlasProfileMode Archetype;
        public readonly uint DepositHashSeed;
        public readonly float NearDepositJitterCells;
        public readonly int ExtraFactoryMineLead;
        public readonly float ExtraFactorySurplusScale;
        public readonly byte LandT1Pattern, LandT2Pattern, LandT3Pattern;
        public readonly AtlasSecondaryDomain SecondaryDomain;
        public readonly bool SeededFactories;
        public readonly bool AirOpening;
        readonly uint factorySeed;

        // 同一厂序重试沿用原抽签。副厂倾向记录首座副厂在三种出口均可用时的结果。
        internal float FactoryRoll(int existingProducers) =>
            (math.hash(new uint2(factorySeed, (uint)existingProducers)) >> 8) / 16777216f;
        public readonly float TechHoldSeconds, TechReserveScale;
        public readonly bool PreferFactoryUpgradeFirst;
        public readonly int RadarCoreMinExtractors;
        public readonly bool ProactiveBaseDefense;
        public readonly uint SearchOrderSeed;
        public readonly float LaneSplitRatio;

        public static AtlasSeatProfile Resolve(uint matchSeed, byte seatIndex,
            AtlasProfileMode mode = AtlasProfileMode.Seeded) => new(matchSeed, seatIndex, mode);

        AtlasSeatProfile(uint matchSeed, byte seatIndex, AtlasProfileMode mode)
        {
            // uint3 的散列是线性组合，再混合高低位，避免各项只相差一个常数。
            uint Draw(uint salt)
            {
                uint h = math.hash(new uint3(matchSeed, seatIndex, salt));
                return math.hash(new uint2(h, h ^ (h >> 16)));
            }
            float Fraction(uint salt) => (Draw(salt) >> 8) / 16777216f;

            bool seeded = mode == AtlasProfileMode.Seeded;
            Archetype = seeded ? (AtlasProfileMode)(1 + (Draw(1) >> 30)) : mode;
            bool standard = Archetype == AtlasProfileMode.Standard;
            bool aggro = Archetype == AtlasProfileMode.Aggro;
            bool defense = Archetype == AtlasProfileMode.Defense;
            bool tech = Archetype == AtlasProfileMode.Tech;
            int lead = aggro ? -1 : tech ? 1 : 0;
            ExtraFactoryMineLead = seeded && Fraction(2) < .35f ? (int)(Draw(3) % 3) - 1 : lead;
            PreferFactoryUpgradeFirst = seeded ? Fraction(4) < .5f : aggro || tech;
            ProactiveBaseDefense = defense || seeded && Fraction(5) < .25f;
            SeededFactories = seeded;
            AirOpening = seeded && Fraction(13) < .3f;
            factorySeed = seeded ? Draw(12) : 0u;
            if (seeded)
            {
                DepositHashSeed = Draw(6);
                NearDepositJitterCells = .5f + 2.5f * Fraction(7);
                ExtraFactorySurplusScale = .75f + .6f * Fraction(8);
                LandT1Pattern = (byte)(Draw(9) >> 30);
                LandT2Pattern = (byte)(Draw(10) >> 31);
                LandT3Pattern = (byte)(Draw(11) >> 31);
                float domain = (math.hash(new uint2(factorySeed, 1u)) >> 8) / 16777216f;
                SecondaryDomain = domain < .4f ? AtlasSecondaryDomain.LandOnly :
                    domain < .7f ? AtlasSecondaryDomain.AirPreferred : AtlasSecondaryDomain.NavalIfPossible;
                TechHoldSeconds = 1.5f + 4f * Fraction(14);
                TechReserveScale = .75f + .7f * Fraction(15);
                RadarCoreMinExtractors = 2 + (int)(Draw(16) % 3);
                SearchOrderSeed = math.max(1u, Draw(17));
                LaneSplitRatio = .05f + .3f * Fraction(18);
                return;
            }

            DepositHashSeed = standard ? 0u : (uint)mode;
            SearchOrderSeed = standard ? 0u : (uint)mode;
            NearDepositJitterCells = 0f;
            ExtraFactorySurplusScale = aggro ? .8f : defense ? 1.05f : tech ? 1.25f : 1f;
            LandT1Pattern = (byte)(aggro ? 2 : defense ? 3 : tech ? 1 : 0);
            LandT2Pattern = (byte)(aggro ? 1 : 0);
            LandT3Pattern = (byte)(tech ? 1 : 0);
            SecondaryDomain = aggro || tech ? AtlasSecondaryDomain.AirPreferred : AtlasSecondaryDomain.LandOnly;
            TechHoldSeconds = aggro ? 5f : defense ? 3.5f : tech ? 1.5f : 3f;
            TechReserveScale = aggro ? 1.35f : defense ? 1.05f : tech ? .75f : 1f;
            RadarCoreMinExtractors = aggro ? 4 : defense ? 2 : 3;
            LaneSplitRatio = aggro ? .25f : defense ? .15f : tech ? .1f : 0f;
        }
    }
}

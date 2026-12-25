using System;
using System.Collections.Generic;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Presentation
{
    public enum MapPreset
    {
        TwinStraits, SplitBasin, HighCliffs, CanisFjord, IsisCaldera, CrossfireCanal, SetonsIsthmus
    }

    public readonly struct MapPresetSpec
    {
        internal static AtlasReleaseStamp ReleaseFor(MapPreset preset, bool continuous) =>
            !continuous ? AtlasFormalRelease.Current : preset switch
            {
                MapPreset.CrossfireCanal => AtlasFormalRelease.ContinuousCanal,
                MapPreset.CanisFjord => AtlasFormalRelease.ContinuousFjord,
                MapPreset.IsisCaldera => AtlasFormalRelease.ContinuousIsis,
                MapPreset.SetonsIsthmus => AtlasFormalRelease.ContinuousSetons,
                _ => AtlasFormalRelease.Current
            };

        internal static bool UsesCompetitiveEnvironment(MapPreset? preset) =>
            preset is MapPreset.CrossfireCanal or MapPreset.CanisFjord or MapPreset.IsisCaldera or MapPreset.SetonsIsthmus;

        public readonly int2 Size;
        public readonly MapSymmetry Symmetry;
        public readonly uint SeedSalt;
        public readonly string DisplayName;

        public MapPresetSpec(int2 size, MapSymmetry symmetry, uint seedSalt, string displayName)
        {
            Size = size;
            Symmetry = symmetry;
            SeedSalt = seedSalt;
            DisplayName = displayName;
        }

        public static MapPresetSpec For(MapPreset preset) => preset switch
        {
            MapPreset.TwinStraits => new(new int2(34, 26), MapSymmetry.Rotational180, 0, "Twin Straits"),
            MapPreset.SplitBasin => new(new int2(40, 30), MapSymmetry.MirrorX, 0x9E3779B9u, "Split Basin"),
            MapPreset.HighCliffs => new(new int2(46, 34), MapSymmetry.MirrorZ, 0x85EBCA6Bu, "High Cliffs"),
            _ => TryGetCompetitiveDefinition(preset, out var definition)
                ? new MapPresetSpec(definition.Size, definition.Symmetry, 0, definition.DisplayName)
                : throw new ArgumentOutOfRangeException(nameof(preset))
        };

        public static MapPreset RecommendedCompetitiveForSeats(int seatsPerTeam) => seatsPerTeam switch
        {
            1 => MapPreset.CanisFjord,
            2 => MapPreset.IsisCaldera,
            3 => MapPreset.CrossfireCanal,
            4 => MapPreset.SetonsIsthmus,
            _ => throw new ArgumentOutOfRangeException(nameof(seatsPerTeam))
        };

        public static bool TryGetCompetitiveDefinition(MapPreset preset, out CompetitiveMapDefinition definition)
        {
            definition = preset switch
            {
                MapPreset.CanisFjord => CompetitiveMaps.Get(CompetitiveMapId.CanisFjord1v1),
                MapPreset.IsisCaldera => CompetitiveMaps.Get(CompetitiveMapId.IsisCaldera2v2),
                MapPreset.CrossfireCanal => CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3),
                MapPreset.SetonsIsthmus => CompetitiveMaps.Get(CompetitiveMapId.SetonsIsthmus4v4),
                _ => null
            };
            return definition != null;
        }
    }

    [Serializable]
    public struct SeatLaunchSpec
    {
        public byte SeatIndex, TeamIndex;
        public Faction Faction;
        public bool Enabled;
    }

    public sealed class MatchLaunchConfig
    {
        public const int SeatCount = 8;
        // 版本 6、7 属于旧版多人支援策略。沿用报告字段，避免新旧录像混用。
        public const int AtlasBaselineVersion = 8;
        public const string AtlasDuelRevision = "atlas-baseline-v1";
        public int SeatsPerTeam { get; private set; }
        public MapPreset MapPreset { get; set; }
        public Daylight DaylightOverride { get; set; }
        public Daylight SelectedDaylight => SpectatorDaylight.Resolve(MapPreset, DaylightOverride);
        public MapElevations Elevations { get; set; } = MapElevations.Default;
        public ScenarioDeployment Scenario { get; set; }
        public string ScenarioName => Scenario?.Name ?? "Ordinary";
        public AtlasOpeningVersion AtlasOpening { get; set; } = AtlasOpeningVersion.Encounters;
        public uint Seed { get; set; }
        public SeatLaunchSpec[] Seats { get; } = new SeatLaunchSpec[SeatCount];

        public AtlasProfileMode AtlasProfileMode { get; set; } = AtlasProfileMode.Seeded;
        public FixedList32Bytes<byte> SeatProfileOverrides { get; set; }

        public void SetSeatProfileMode(int seatIndex, AtlasProfileMode mode)
        {
            if ((uint)seatIndex >= SeatCount) throw new ArgumentOutOfRangeException(nameof(seatIndex));
            var policy = new AtlasProfilePolicy { SeatModeOverrides = SeatProfileOverrides };
            policy.SetSeatMode((byte)seatIndex, mode);
            SeatProfileOverrides = policy.SeatModeOverrides;
        }

        private MatchLaunchConfig() { }

        public static MatchLaunchConfig CreateDefault(int seatsPerTeam = 4, MapPreset mapPreset = MapPreset.TwinStraits,
            uint seed = 42)
        {
            var config = new MatchLaunchConfig { MapPreset = mapPreset, Seed = seed };
            for (byte i = 0; i < SeatCount; i++)
                config.Seats[i] = new SeatLaunchSpec
                {
                    SeatIndex = i, TeamIndex = Palette.TeamForSeat(i), Faction = (Faction)((i % 4) % 3)
                };
            config.SetSeatsPerTeam(seatsPerTeam);
            return config;
        }

        public static MatchLaunchConfig CreateAtlasDuel(uint seed) => CreateAtlasMatch(1, seed);

        public static MatchLaunchConfig CreateAtlasMatch(int seatsPerTeam, uint seed)
        {
            var config = CreateDefault(seatsPerTeam, MapPresetSpec.RecommendedCompetitiveForSeats(seatsPerTeam), seed);
            for (int i = 0; i < SeatCount; i++) config.SetSeatFaction(i, Faction.Atlas);
            return config;
        }

        public static MatchLaunchConfig CreateScale4v4(MapPreset mapPreset = MapPreset.TwinStraits, uint seed = 42)
        {
            var config = CreateDefault(4, mapPreset, seed);
            config.AtlasOpening = AtlasOpeningVersion.Spectator;
            config.Scenario = new ScenarioDeployment(ScenarioKind.Scale4v4, 0, Array.Empty<int>());
            return config;
        }

        public void SetSeatsPerTeam(int count)
        {
            if (count < 1 || count > 4)
                throw new ArgumentOutOfRangeException(nameof(count));

            SeatsPerTeam = count;
            for (int i = 0; i < SeatCount; i++)
                Seats[i].Enabled = i % 4 < count;
            AutoBalanceTeams();
        }

        public void SetSeatFaction(int seatIndex, Faction faction)
        {
            if (faction is not (Faction.Atlas or Faction.Lattice or Faction.Amalgam))
                throw new ArgumentOutOfRangeException(nameof(faction));
            Seats[seatIndex].Faction = faction;
        }

        public void SetSeatTeam(int seatIndex, int teamIndex)
        {
            if (teamIndex < 0 || teamIndex > 1)
                throw new ArgumentOutOfRangeException(nameof(teamIndex));
            Seats[seatIndex].TeamIndex = (byte)teamIndex;
        }

        public void AutoBalanceTeams()
        {
            int alpha = 0, bravo = 0;
            foreach (var seat in Seats)
            {
                if (!seat.Enabled) continue;
                if (seat.TeamIndex == 0) alpha++;
                if (seat.TeamIndex == 1) bravo++;
            }

            for (int i = SeatCount - 1; i >= 0 && alpha != bravo; i--)
            {
                if (!Seats[i].Enabled) continue;
                if (alpha > bravo && Seats[i].TeamIndex == 0)
                {
                    Seats[i].TeamIndex = 1;
                    alpha--;
                    bravo++;
                }
                else if (bravo > alpha && Seats[i].TeamIndex == 1)
                {
                    Seats[i].TeamIndex = 0;
                    bravo--;
                    alpha++;
                }
            }
        }

        public bool Validate(out string error)
        {
            if (!Enum.IsDefined(typeof(Daylight), DaylightOverride))
            {
                error = "未知天光预设。";
                return false;
            }
            if (!AtlasOpening.IsSupported() &&
                !(Scenario != null && AtlasOpening == AtlasOpeningVersion.Spectator))
            {
                error = "Unsupported Atlas opening version.";
                return false;
            }
            if (!Elevations.Validate(out error)) return false;
            if (Scenario != null && SeatsPerTeam != 4)
            {
                error = "Scale and synthetic scenarios require four seats per team.";
                return false;
            }
            if (SeatsPerTeam < 1 || SeatsPerTeam > 4 || !Enum.IsDefined(typeof(MapPreset), MapPreset))
            {
                error = "Select a valid map preset and one to four seats per team.";
                return false;
            }

            int alpha = 0, bravo = 0;
            for (int i = 0; i < SeatCount; i++)
            {
                var seat = Seats[i];
                if (seat.SeatIndex != i || seat.TeamIndex > 1 ||
                    seat.Faction is not (Faction.Atlas or Faction.Lattice or Faction.Amalgam))
                {
                    error = $"Seat {i + 1} has an invalid index, team, or faction.";
                    return false;
                }
                if (!seat.Enabled) continue;
                if (seat.TeamIndex == 0) alpha++;
                else bravo++;
            }

            error = alpha == SeatsPerTeam && bravo == SeatsPerTeam ? null :
                $"Each team must have {SeatsPerTeam} enabled seats.";
            return error == null;
        }

#if UNITY_EDITOR
        public MapBlueprint TestMapOverride { get; set; }
#endif

        public MatchLaunchConfig Clone()
        {
            var clone = new MatchLaunchConfig
            {
                DaylightOverride = DaylightOverride,
                AtlasOpening = AtlasOpening, AtlasProfileMode = AtlasProfileMode, SeatProfileOverrides = SeatProfileOverrides,
                SeatsPerTeam = SeatsPerTeam, MapPreset = MapPreset, Seed = Seed, Scenario = Scenario, Elevations = Elevations
            };
#if UNITY_EDITOR
            clone.TestMapOverride = TestMapOverride;
#endif
            Array.Copy(Seats, clone.Seats, SeatCount);
            return clone;
        }

        public MapBlueprint BuildMap()
        {
#if UNITY_EDITOR
            if (TestMapOverride != null) return TestMapOverride;
#endif
            if (MapPresetSpec.TryGetCompetitiveDefinition(MapPreset, out var competitive))
                return competitive.BuildBlueprint(Elevations);

            var preset = MapPresetSpec.For(MapPreset);
            if (SeatsPerTeam == 4)
                return SymmetricMapGenerator.Generate(LargeMatchSettings.MapSize, Seed ^ preset.SeedSalt,
                    preset.Symmetry, Elevations, LargeMatchSettings.ExtraDepositPairs);
            return SymmetricMapGenerator.Generate(preset.Size, Seed ^ preset.SeedSalt, preset.Symmetry, Elevations);
        }

        public MatchSetup BuildMatchSetup(MapBlueprint map, BlobAssetReference<UnitCatalogBlob> catalog)
        {
            if (map == null) throw new ArgumentNullException(nameof(map));
            if (!Validate(out string error)) throw new InvalidOperationException(error);

            // Only explicit scenarios use the accelerated economy and coordinated assault.
            bool large = Scenario != null;
            MatchSetup setup = large ? new LargeMatchSetup() : new MatchSetup();
            setup.Seed = Seed;
            setup.Seats = new SeatSetup[2 * SeatsPerTeam];
            float mass = large ? LargeMatchSettings.StartingMass : 210;
            float energy = large ? LargeMatchSettings.StartingEnergy : 720;
            var anchors = BuildAnchors(map);
            var teamSlots = new int[2];
            int next = 0;
            foreach (var seat in Seats)
            {
                if (!seat.Enabled) continue;
                int slot = teamSlots[seat.TeamIndex]++;
                var anchor = anchors[slot];
                if (seat.TeamIndex == 1)
                    anchor = MapSymmetryTransform.Apply(map.Symmetry, map.Size, anchor);
                if (!catalog.Value.TryGetCommandCore(seat.Faction, out var core))
                    throw new InvalidOperationException($"Catalog has no command core for {seat.Faction}.");
                bool ordinaryAtlas = !large && seat.Faction == Faction.Atlas;
                if (ordinaryAtlas)
                {
                    if (core.Identity.UnitId != 175 || core.Identity.Tier != TechTier.T1 || !core.Identity.IsStructure)
                        throw new InvalidOperationException("Atlas requires a T1 Core Base (175).");
                    if (!catalog.Value.TryGetById(106, out var engineer) || engineer.Identity.Faction != Faction.Atlas ||
                        engineer.Identity.Tier != TechTier.T1 || engineer.Identity.IsStructure || !engineer.Identity.IsAmphibious ||
                        engineer.Economy.BuildPower <= 0)
                        throw new InvalidOperationException("Atlas requires a T1 Amphibious Engineer (106).");
                }
                bool usesEnergy = seat.Faction != Faction.Amalgam;
                var loadout = new StartingUnit[ordinaryAtlas ? 2 : 1];
                loadout[0] = new StartingUnit { UnitId = core.Identity.UnitId, Count = 1 };
                if (ordinaryAtlas) loadout[1] = new StartingUnit { UnitId = 106, Count = 1 };
                setup.Seats[next++] = new SeatSetup
                {
                    SeatIndex = seat.SeatIndex, TeamIndex = seat.TeamIndex, OverrideTeam = true,
                    Faction = seat.Faction, Anchor = anchor, Loadout = loadout,
                    StartingMass = mass, StartingEnergy = usesEnergy ? energy : 0,
                    // 阿特拉斯的仓容来自已建成的核心，席位本身不提供额外仓容。
                    MassStorageCap = ordinaryAtlas ? 0 : mass,
                    EnergyStorageCap = ordinaryAtlas || !usesEnergy ? 0 : energy
                };
            }
            return setup;
        }

        public IReadOnlyList<byte> GetAiControlledSeatIndices()
        {
            var seats = new List<byte>(SeatsPerTeam * 2);
            foreach (var seat in Seats)
                if (seat.Enabled) seats.Add(seat.SeatIndex);
            return seats;
        }

        private int2[] BuildAnchors(MapBlueprint map)
        {
            var anchors = new int2[SeatsPerTeam];
            var occupied = new HashSet<int2>();
            int authored = 0;
            if (MapPresetSpec.TryGetCompetitiveDefinition(MapPreset, out var competitive))
            {
                authored = math.min(SeatsPerTeam, competitive.SeatAnchors.Count);
                for (int i = 0; i < authored; i++)
                {
                    anchors[i] = competitive.SeatAnchors[i].AlphaCell;
                    occupied.Add(anchors[i]);
                    occupied.Add(MapSymmetryTransform.Apply(map.Symmetry, map.Size, anchors[i]));
                }
                if (authored == SeatsPerTeam)
                    return anchors;
            }

            var deposits = new HashSet<int2>();
            var sideDeposits = new List<int2>();
            bool acrossX = map.Symmetry != MapSymmetry.MirrorZ;
            int half = (acrossX ? map.Size.x : map.Size.y) / 2;
            for (int i = 0; i < map.MassDeposits.Length; i++)
            {
                var deposit = map.MassDeposits[i];
                deposits.Add(deposit);
                if (IsPlains(map[deposit]) && (acrossX ? deposit.x < half : deposit.y < half))
                    sideDeposits.Add(deposit);
            }
            sideDeposits.Sort((a, b) =>
            {
                int cmp = (acrossX ? a.y : a.x).CompareTo(acrossX ? b.y : b.x);
                return cmp != 0 ? cmp : (acrossX ? a.x : a.y).CompareTo(acrossX ? b.x : b.y);
            });

            float midAlong = sideDeposits.Count > 0
                ? 0.5f * ((acrossX ? sideDeposits[0].y : sideDeposits[0].x) +
                          (acrossX ? sideDeposits[^1].y : sideDeposits[^1].x))
                : 0f;

            for (int i = authored; i < anchors.Length; i++)
            {
                int2 target;
                if (sideDeposits.Count > 0)
                {
                    int depositIndex = sideDeposits.Count >= 4
                        ? i switch { 0 => 1, 1 => sideDeposits.Count - 2, 2 => 0, _ => sideDeposits.Count - 1 }
                        : i % sideDeposits.Count;
                    if (SeatsPerTeam == 4 && sideDeposits.Count > 4)
                        depositIndex = (2 * i + 1) * sideDeposits.Count / 8;
                    var basis = sideDeposits[depositIndex];
                    int basisAlong = acrossX ? basis.y : basis.x;
                    int dir = basisAlong < midAlong ? -1 : 1;
                    bool inner = sideDeposits.Count < 4 || (depositIndex > 0 && depositIndex < sideDeposits.Count - 1);
                    int offset = dir * ((inner ? 2 : 1) + (i / sideDeposits.Count) * 3);
                    target = acrossX ? new int2(basis.x - 1, basis.y + offset) : new int2(basis.x + offset, basis.y - 1);
                    target = math.clamp(target, new int2(1, 1), map.Size - new int2(2, 2));
                }
                else
                {
                    int along = (i + 1) * (acrossX ? map.Size.y : map.Size.x) / (SeatsPerTeam + 1);
                    target = acrossX ? new int2(1, along) : new int2(along, 1);
                }

                float best = float.PositiveInfinity;
                for (int z = 1; z < map.Size.y - 1; z++)
                for (int x = 1; x < map.Size.x - 1; x++)
                {
                    var cell = new int2(x, z);
                    var partner = MapSymmetryTransform.Apply(map.Symmetry, map.Size, cell);
                    float distance = math.distancesq((float2)cell, target);
                    if (distance >= best || cell.Equals(partner) || occupied.Contains(cell) ||
                        occupied.Contains(partner) || deposits.Contains(cell) || deposits.Contains(partner) ||
                        !IsPlains(map[cell]) || !IsPlains(map[partner]))
                        continue;

                    best = distance;
                    anchors[i] = cell;
                }

                if (float.IsPositiveInfinity(best))
                    throw new InvalidOperationException("The map has too few paired plains spawn cells.");

                occupied.Add(anchors[i]);
                occupied.Add(MapSymmetryTransform.Apply(map.Symmetry, map.Size, anchors[i]));
            }
            return anchors;
        }

        private static bool IsPlains(MapCell cell) =>
            cell.Tier == ElevationTier.Plains && cell.Ramp == RampDirection.None;
    }
}

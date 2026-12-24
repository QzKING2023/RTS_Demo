using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using RtsDemo.AI;
using RtsDemo.Core;
using UnityEngine;

namespace RtsDemo.Presentation
{
    [Serializable]
    public sealed class BatchMatchRecord
    {
        public bool TimedOut;
        public int Ordinal, SeatsPerTeam, WinningTeam;
        public MapPreset MapPreset;
        // Earlier archives omit this field and deserialize to LegacyC0.
        public AtlasOpeningVersion AtlasOpening;
        public string MapId, Scenario;
        public uint LaunchSeed, EffectiveMapSeed, DurationTicks;
        public double DurationSeconds;
        public BatchSeatRecord[] Seats;
        public BatchResources Resources;
        public string RulesetVersion = AtlasFormalRelease.RulesetVersion;
        public string MapVersion;
        public string BaselineTeacherVersion = AtlasFormalRelease.BaselineTeacherVersion;
    }

    [Serializable]
    public struct BatchSeatMacroFingerprint
    {
        public byte Archetype, LandT1Pattern, LandT2Pattern, SecondaryDomain, CoreSpecForm;
        public int ExtraFactoryMineLead;
        public float TechHoldSeconds;
        public uint FirstMineTick, SecondMineTick, ThirdMineTick;
        public uint FirstFactoryTick, SecondFactoryTick;
        public uint FirstAirModuleTick, FirstNavalModuleTick;
        public uint FirstTier2Tick, FirstTier3Tick;
        public uint FirstTier2StartTick, FirstTier3StartTick;
        public uint FirstSpecializeTick, FirstColossusTick, FirstDamageTick;
        public uint FirstLongRangeArtilleryTick, FirstReclaimTick;
        public int FirstDamageQuadrant;
        public int LandBuilt, AirBuilt, SeaSurfaceBuilt, SubmergedBuilt, ExperimentalBuilt;
        public int NavalMobileBuilt, MaxFactories, ExtractorT2Upgrades, ExtractorT3Upgrades;
        public int EngineersLost, ShortModuleFlips;
        public int Tier2Built, Tier3Built, DefenseBuilt, ShieldBuilt, Tier3ShieldBuilt, LongRangeArtilleryBuilt, RetoolCount;
        public int AssistedOrders, FactoryUpgradeAssisted;
        public int SettleArtilleryBuilt, SettleArtilleryDeployed, SettleArtilleryFired;
        public double MassAcquiredAt180s, MassAcquiredAt360s;
        public int UnitsLostAt180s, UnitsLostAt360s;
        public uint FirstThreeMinesHash, FirstFourOrdersHash, FirstSearchGoalHash;
    }

    [Serializable]
    public struct BatchSeatRecord
    {
        public BatchSeatMacroFingerprint Macro;
        public byte SeatIndex, TeamIndex, SpawnSide;
        public Faction Faction;
        public int SpawnSlot, SpawnAnchorX, SpawnAnchorZ, LiveCoresRemaining;
        public bool Won, Eliminated;
        public uint EliminationTick;
        public int UnitsBuilt, UnitsLost, UnitsKilled;
        public double TotalDamageDealt, MassKilled, MassLost, TotalMassAcquired, TotalMassReclaimed,
            TotalMassLoss, TotalEnergyGenerated, ShieldDamageIntercepted;
    }

    public class BatchWinStats
    {
        private double totalSeconds;
        public int Games { get; private set; }
        public int Wins { get; private set; }
        public double WinRate => Games == 0 ? 0 : (double)Wins / Games;
        public double AverageDurationSeconds => Games == 0 ? 0 : totalSeconds / Games;

        internal void Add(bool won, double seconds)
        {
            Games++;
            if (won) Wins++;
            totalSeconds += seconds;
        }
    }

    public sealed class BatchMatchupStats : BatchWinStats
    {
        public int MatchCount => Games;
        public int SideAWins => Wins;
        public int SideBWins => Games - Wins;
        public double SideAWinRate => WinRate;
        public double SideBWinRate => Games == 0 ? 0 : (double)SideBWins / Games;
    }

    public sealed class BatchSpawnStats : BatchWinStats
    {
        public (int X, int Z)? Anchor { get; private set; }

        internal void Add(BatchSeatRecord seat, double seconds)
        {
            var anchor = (seat.SpawnAnchorX, seat.SpawnAnchorZ);
            if (Games == 0) Anchor = anchor;
            else if (Anchor != anchor) Anchor = null;
            base.Add(seat.Won, seconds);
        }
    }

    public sealed class BatchMatchSummary
    {
        public IReadOnlyDictionary<Faction, BatchWinStats> Factions { get; }
        public IReadOnlyDictionary<(string SideA, string SideB), BatchMatchupStats> Matchups { get; }
        public IReadOnlyDictionary<(MapPreset MapPreset, int SeatsPerTeam, byte SpawnSide, int SpawnSlot), BatchSpawnStats>
            SpawnPositions { get; }

        internal BatchMatchSummary(IEnumerable<BatchMatchRecord> records)
        {
            var factions = new Dictionary<Faction, BatchWinStats>
            {
                [Faction.Atlas] = new(), [Faction.Lattice] = new(), [Faction.Amalgam] = new()
            };
            var matchups = new Dictionary<(string, string), BatchMatchupStats>();
            var positions = new Dictionary<(MapPreset, int, byte, int), BatchSpawnStats>();
            foreach (var record in records)
            {
                if (record.TimedOut) continue;
                string first = Composition(record.Seats, 0);
                string second = Composition(record.Seats, 1);
                bool swap = string.CompareOrdinal(first, second) > 0;
                var matchup = swap ? (second, first) : (first, second);
                if (!matchups.TryGetValue(matchup, out var result))
                    matchups.Add(matchup, result = new BatchMatchupStats());
                result.Add(record.WinningTeam == (swap ? 1 : 0), record.DurationSeconds);

                foreach (var seat in record.Seats)
                {
                    factions[seat.Faction].Add(seat.Won, record.DurationSeconds);
                    var slot = (record.MapPreset, record.SeatsPerTeam, seat.SpawnSide, seat.SpawnSlot);
                    if (!positions.TryGetValue(slot, out var position))
                        positions.Add(slot, position = new BatchSpawnStats());
                    position.Add(seat, record.DurationSeconds);
                }
            }
            Factions = factions;
            Matchups = matchups;
            SpawnPositions = positions;
        }

        private static string Composition(BatchSeatRecord[] seats, byte team) => string.Join("+",
            seats.Where(seat => seat.TeamIndex == team).Select(seat => seat.Faction).OrderBy(faction => faction));
    }

    public sealed class BatchMatchLedger
    {
        [Serializable]
        private sealed class Archive
        {
            public int Version;
            public BatchMatchRecord[] Records;
        }

        private readonly List<BatchMatchRecord> records;
        public IReadOnlyList<BatchMatchRecord> Records { get; }

        public BatchMatchLedger() : this(Array.Empty<BatchMatchRecord>()) { }

        private BatchMatchLedger(BatchMatchRecord[] records)
        {
            this.records = new List<BatchMatchRecord>(records);
            Records = this.records.AsReadOnly();
        }

        public BatchMatchSummary Summarize() => new(records);

        public static BatchMatchLedger Load(string path)
        {
            var archive = JsonUtility.FromJson<Archive>(File.ReadAllText(path));
            if (archive == null || archive.Version is not (1 or 2) || archive.Records == null)
                throw new InvalidDataException("Unsupported batch ledger archive.");
            // A batch request keeps one scenario across its maps and seeds. V1 never recorded it.
            foreach (var record in archive.Records)
            {
                if (record.AtlasOpening != archive.Records[0].AtlasOpening)
                    throw new InvalidDataException("Expected one Atlas opening per batch.");
                if (archive.Version == 1) record.Scenario = "Legacy";
                if (string.IsNullOrWhiteSpace(record.Scenario) || record.Scenario != archive.Records[0].Scenario)
                    throw new InvalidDataException("Expected one identified scenario per batch.");
            }
            return new BatchMatchLedger(archive.Records);
        }

        internal void Commit(string path, BatchMatchRecord record)
        {
            var archive = new Archive { Version = 2, Records = records.Append(record).ToArray() };
            string temporary = path + $".{Guid.NewGuid():N}.tmp";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), 1024, true))
                        writer.Write(JsonUtility.ToJson(archive));
                    stream.Flush(true);
                }
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        if (records.Count == 0) File.Move(temporary, path);
                        else File.Replace(temporary, path, null);
                        break;
                    }
                    catch (Exception ex) when (attempt < 5 && (ex is IOException || ex is UnauthorizedAccessException))
                    {
                        System.Threading.Thread.Sleep(50 << attempt);
                    }
                }
                records.Add(record);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        public void ExportCsv(string directory)
        {
            Directory.CreateDirectory(directory);
            using (var raw = File.CreateText(Path.Combine(directory, "matches.csv")))
            {
                raw.WriteLine("Ordinal,SeatsPerTeam,MapPreset,MapId,LaunchSeed,EffectiveMapSeed,WinningTeam,DurationTicks,DurationSeconds," +
                    "SeatIndex,TeamIndex,Faction,SpawnSide,SpawnSlot,SpawnAnchorX,SpawnAnchorZ,Won,Eliminated,EliminationTick,LiveCoresRemaining," +
                    "UnitsBuilt,UnitsLost,UnitsKilled,TotalDamageDealt,MassKilled,MassLost,TotalMassAcquired,TotalMassReclaimed,TotalMassLoss,TotalEnergyGenerated,ShieldDamageIntercepted,AtlasOpening,Scenario");
                foreach (var match in records)
                foreach (var seat in match.Seats)
                    WriteRow(raw, match.Ordinal, match.SeatsPerTeam, match.MapPreset, match.MapId, match.LaunchSeed,
                        match.EffectiveMapSeed, match.WinningTeam, match.DurationTicks, match.DurationSeconds,
                        seat.SeatIndex, seat.TeamIndex, seat.Faction, seat.SpawnSide, seat.SpawnSlot,
                        seat.SpawnAnchorX, seat.SpawnAnchorZ, seat.Won, seat.Eliminated, seat.EliminationTick,
                        seat.LiveCoresRemaining, seat.UnitsBuilt, seat.UnitsLost, seat.UnitsKilled, seat.TotalDamageDealt,
                        seat.MassKilled, seat.MassLost, seat.TotalMassAcquired, seat.TotalMassReclaimed,
                        seat.TotalMassLoss, seat.TotalEnergyGenerated, seat.ShieldDamageIntercepted, match.AtlasOpening, match.Scenario);
            }

            var summary = Summarize();
            string scenario = records.FirstOrDefault()?.Scenario;
            var opening = records.FirstOrDefault()?.AtlasOpening;
            using var output = File.CreateText(Path.Combine(directory, "summary.csv"));
            output.WriteLine("Dimension,Faction,SideA,SideB,MapPreset,SeatsPerTeam,SpawnSide,SpawnSlot,SpawnAnchorX,SpawnAnchorZ,Games,Wins,WinRate,SideBWins,SideBWinRate,AverageDurationSeconds,AtlasOpening,Scenario");
            foreach (var (faction, stats) in summary.Factions)
                WriteRow(output, "Faction", faction, null, null, null, null, null, null, null, null,
                    stats.Games, stats.Wins, stats.WinRate, null, null, stats.AverageDurationSeconds, opening, scenario);
            foreach (var (key, stats) in summary.Matchups)
                WriteRow(output, "Matchup", null, key.SideA, key.SideB, null, null, null, null, null, null,
                    stats.MatchCount, stats.SideAWins, stats.SideAWinRate, stats.SideBWins, stats.SideBWinRate, stats.AverageDurationSeconds, opening, scenario);
            foreach (var (key, stats) in summary.SpawnPositions)
                WriteRow(output, "Spawn", null, null, null, key.MapPreset, key.SeatsPerTeam, key.SpawnSide,
                    key.SpawnSlot, stats.Anchor?.X, stats.Anchor?.Z, stats.Games, stats.Wins, stats.WinRate, null, null,
                    stats.AverageDurationSeconds, opening, scenario);
        }

        private static void WriteRow(TextWriter writer, params object[] fields) => writer.WriteLine(string.Join(",",
            fields.Select(field =>
            {
                string value = Convert.ToString(field, CultureInfo.InvariantCulture);
                return value.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
            })));
    }
}

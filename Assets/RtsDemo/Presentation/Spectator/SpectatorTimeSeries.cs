using System;
using System.Collections.Generic;
using System.IO;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using UnityEngine;

namespace RtsDemo.Presentation
{
    public enum TelemetryChartGroup { MassAndReclaim, EnergyAndMotherMass, ActiveMobileForces, CombatExchange, PerformanceAndLoad }
    public enum TelemetrySeriesViewMode { TeamAggregate, AllSeats }
    public enum TelemetryDomainFilter { All, Land, SeaSurface, Submerged, Air }
    public enum TelemetryChartSubMetric { Primary, Secondary, Tertiary }

    [Serializable]
    public struct SeatTimeSeriesSample
    {
        public byte SeatIndex, TeamIndex;
        public Faction Faction;
        public bool Enabled, Eliminated, UsesEnergy;
        public double ConfirmedDamageDealt, ConfirmedMassKilled;
        public float MassInflowRate, EnergyGenerationRate, MotherMassStored;
        public double CumulativeMassReclaimed, CumulativeDamageDealt, CumulativeMassKilled, CumulativeMassLost;
        public int ActiveMobileUnits, ActiveLandUnits, ActiveSeaSurfaceUnits, ActiveSubmergedUnits, ActiveAirUnits;

        public readonly int GetActiveMobileUnits(TelemetryDomainFilter domain) => domain switch
        {
            TelemetryDomainFilter.Land => ActiveLandUnits,
            TelemetryDomainFilter.SeaSurface => ActiveSeaSurfaceUnits,
            TelemetryDomainFilter.Submerged => ActiveSubmergedUnits,
            TelemetryDomainFilter.Air => ActiveAirUnits,
            _ => ActiveMobileUnits
        };

        internal SeatTimeSeriesSample(in SeatTelemetrySnapshot seat)
        {
            SeatIndex = seat.SeatIndex;
            TeamIndex = seat.TeamIndex;
            Faction = seat.Faction;
            Enabled = seat.Enabled;
            Eliminated = seat.Eliminated;
            UsesEnergy = seat.Economy.UsesEnergy;
            MassInflowRate = seat.Economy.MassGeneration;
            CumulativeMassReclaimed = seat.Economy.TotalMassReclaimed;
            EnergyGenerationRate = UsesEnergy ? seat.Economy.EnergyGeneration : 0;
            MotherMassStored = seat.Economy.MotherMassStored;
            ActiveMobileUnits = seat.ActiveMobileUnits;
            ActiveLandUnits = seat.ActiveLandUnits;
            ActiveSeaSurfaceUnits = seat.ActiveSeaSurfaceUnits;
            ActiveSubmergedUnits = seat.ActiveSubmergedUnits;
            ActiveAirUnits = seat.ActiveAirUnits;
            CumulativeDamageDealt = seat.Ledger.TotalDamageDealt;
            CumulativeMassKilled = seat.Ledger.MassKilled;
            CumulativeMassLost = seat.Ledger.MassLost;
            ConfirmedDamageDealt = seat.Ledger.ConfirmedDamageDealt;
            ConfirmedMassKilled = seat.Ledger.ConfirmedMassKilled;
        }
    }

    [Serializable]
    public struct TeamTimeSeriesSample
    {
        public byte TeamIndex;
        public float MassInflowRate, EnergyGenerationRate, MotherMassStored;
        public double CumulativeMassReclaimed, CumulativeDamageDealt, CumulativeMassKilled, CumulativeMassLost;
        public int ActiveMobileUnits, ActiveLandUnits, ActiveSeaSurfaceUnits, ActiveSubmergedUnits, ActiveAirUnits;

        public readonly int GetActiveMobileUnits(TelemetryDomainFilter domain) => domain switch
        {
            TelemetryDomainFilter.Land => ActiveLandUnits,
            TelemetryDomainFilter.SeaSurface => ActiveSeaSurfaceUnits,
            TelemetryDomainFilter.Submerged => ActiveSubmergedUnits,
            TelemetryDomainFilter.Air => ActiveAirUnits,
            _ => ActiveMobileUnits
        };

        public void Add(in SeatTimeSeriesSample seat)
        {
            MassInflowRate += seat.MassInflowRate;
            CumulativeMassReclaimed += seat.CumulativeMassReclaimed;
            EnergyGenerationRate += seat.EnergyGenerationRate;
            MotherMassStored += seat.MotherMassStored;
            ActiveMobileUnits += seat.ActiveMobileUnits;
            ActiveLandUnits += seat.ActiveLandUnits;
            ActiveSeaSurfaceUnits += seat.ActiveSeaSurfaceUnits;
            ActiveSubmergedUnits += seat.ActiveSubmergedUnits;
            ActiveAirUnits += seat.ActiveAirUnits;
            CumulativeDamageDealt += seat.CumulativeDamageDealt;
            CumulativeMassKilled += seat.CumulativeMassKilled;
            CumulativeMassLost += seat.CumulativeMassLost;
        }
    }

    [Serializable]
    public struct TelemetryTimeSeriesSample
    {
        public uint SampleIndex, Tick;
        public double MatchTimeSeconds;
        public TeamTimeSeriesSample TeamAlpha, TeamBravo;
        public double FrameMs, P95FrameMs, SimEcsMs;
        public int ActiveMobileUnits, PeakInFlightProjectiles, CumulativePeakProjectiles;
    }

    [Serializable]
    public struct TimelineMilestonePin
    {
        public uint Sequence, Tick;
        public double MatchTimeSeconds;
        public byte SeatIndex, TeamIndex;
        public Faction Faction;
        public AiEventKind EventKind;
        public bool HasLocation;
        public float WorldX, WorldZ;
        public string Summary;
    }

    [Serializable]
    public sealed class TelemetryTimeSeriesArchive
    {
        public int FormatVersion, Capacity;
        public uint Seed, TotalSamplesRecorded;
        public MapPreset MapPreset;
        public bool Finished;
        public TelemetryTimeSeriesSample[] Samples;
        public SeatTimeSeriesSample[] SeatSamples;
        public TimelineMilestonePin[] Milestones;
    }

    public sealed class TelemetryTimeSeriesBuffer
    {
        public const int DefaultCapacity = 3600;
        private const int ArchiveVersion = 1;
        private const int SeatCount = MatchLaunchConfig.SeatCount;
        private readonly TelemetryTimeSeriesSample[] samples;
        private readonly SeatTimeSeriesSample[] seatSamples;
        private readonly SeatTimeSeriesSample[] frameSeats = new SeatTimeSeriesSample[SeatCount];
        private readonly List<TimelineMilestonePin> milestones = new();
        private readonly HashSet<uint> milestoneSequences = new();
        private int oldest;
        private double pendingFrameMs, pendingSimEcsMs;
        private int pendingProjectiles;
        private bool finished;

        public TelemetryTimeSeriesBuffer(int capacity = DefaultCapacity)
        {
            if (capacity <= 0 || capacity > int.MaxValue / SeatCount)
                throw new ArgumentOutOfRangeException(nameof(capacity));
            samples = new TelemetryTimeSeriesSample[capacity];
            seatSamples = new SeatTimeSeriesSample[capacity * SeatCount];
            Milestones = milestones.AsReadOnly();
        }

        public int Capacity => samples.Length;
        internal int ObserverTeam { get; set; } = -1;
        public int Count { get; private set; }
        public uint TotalSamplesRecorded { get; private set; }
        public bool HasWrapped => TotalSamplesRecorded > (uint)Capacity;
        public int Version { get; private set; }
        public double MinMatchTimeSeconds => Count == 0 ? 0 : GetSample(0).MatchTimeSeconds;
        public double MaxMatchTimeSeconds => Count == 0 ? 0 : GetSample(Count - 1).MatchTimeSeconds;
        public IReadOnlyList<TimelineMilestonePin> Milestones { get; }

        public void Reset()
        {
            oldest = Count = 0;
            TotalSamplesRecorded = 0;
            pendingFrameMs = pendingSimEcsMs = 0;
            pendingProjectiles = 0;
            finished = false;
            milestones.Clear();
            milestoneSequences.Clear();
            milestoneEntries = null;
            milestoneCursor = 0;
            Version++;
        }

        public bool RecordFrame(SpectatorTelemetrySnapshot snapshot, int intervalPeakProjectiles = 0)
        {
            SyncMilestones(snapshot.DoctrineEvents);
            if (finished) return false;

            var performance = snapshot.Performance;
            pendingFrameMs = Math.Max(pendingFrameMs, performance.CurrentFrameMs);
            pendingSimEcsMs = Math.Max(pendingSimEcsMs, performance.SimEcsMs);
            pendingProjectiles = Math.Max(pendingProjectiles,
                Math.Max(intervalPeakProjectiles, performance.CurrentInFlightProjectiles));

            uint previousTick = Count == 0 ? 0 : GetSample(Count - 1).Tick;
            if (Count > 0 && !snapshot.Finished && snapshot.Tick / MatchState.TickRate <= previousTick / MatchState.TickRate)
                return false;

            var sample = new TelemetryTimeSeriesSample
            {
                Tick = snapshot.Tick,
                MatchTimeSeconds = snapshot.MatchTimeSeconds,
                TeamAlpha = new TeamTimeSeriesSample { TeamIndex = 0 },
                TeamBravo = new TeamTimeSeriesSample { TeamIndex = 1 },
                FrameMs = pendingFrameMs,
                P95FrameMs = performance.P95FrameMs,
                SimEcsMs = pendingSimEcsMs,
                ActiveMobileUnits = performance.ActiveMobileUnits,
                PeakInFlightProjectiles = pendingProjectiles,
                CumulativePeakProjectiles = Math.Max(pendingProjectiles, performance.PeakInFlightProjectiles)
            };
            for (int i = 0; i < SeatCount; i++)
            {
                var seat = new SeatTimeSeriesSample(snapshot.Seats[i]);
                frameSeats[i] = seat;
                if (!seat.Enabled) continue;
                if (seat.TeamIndex == 0) sample.TeamAlpha.Add(seat);
                else sample.TeamBravo.Add(seat);
            }

            if (Count > 0)
            {
                ref readonly var previous = ref GetSample(Count - 1);
                sample.CumulativePeakProjectiles = Math.Max(sample.CumulativePeakProjectiles, previous.CumulativePeakProjectiles);
                if (snapshot.Finished && sample.Tick == previousTick)
                {
                    sample.SampleIndex = previous.SampleIndex;
                    sample.FrameMs = Math.Max(sample.FrameMs, previous.FrameMs);
                    sample.SimEcsMs = Math.Max(sample.SimEcsMs, previous.SimEcsMs);
                    sample.PeakInFlightProjectiles = Math.Max(sample.PeakInFlightProjectiles, previous.PeakInFlightProjectiles);
                    WriteSample(PhysicalIndex(Count - 1), sample, frameSeats);
                }
                else AppendSample(sample, frameSeats);
            }
            else AppendSample(sample, frameSeats);

            pendingFrameMs = pendingSimEcsMs = 0;
            pendingProjectiles = 0;
            finished = snapshot.Finished;
            return true;
        }

        public void AppendSample(in TelemetryTimeSeriesSample sample, SeatTimeSeriesSample[] seats)
        {
            if (seats == null) throw new ArgumentNullException(nameof(seats));
            if (seats.Length != SeatCount)
                throw new ArgumentException("A sample needs one entry for each seat.", nameof(seats));
            if (Count > 0 && sample.MatchTimeSeconds < MaxMatchTimeSeconds)
                throw new ArgumentException("Samples must be appended in chronological order.", nameof(sample));

            int slot = PhysicalIndex(Count);
            var recorded = sample;
            recorded.SampleIndex = TotalSamplesRecorded++;
            WriteSample(slot, recorded, seats);
            if (Count == Capacity) oldest = PhysicalIndex(1);
            else Count++;
        }

        private void WriteSample(int slot, in TelemetryTimeSeriesSample sample, SeatTimeSeriesSample[] seats)
        {
            samples[slot] = sample;
            Array.Copy(seats, 0, seatSamples, slot * SeatCount, SeatCount);
            Version++;
        }

        private int PhysicalIndex(int index) => (oldest + index) % Capacity;

        private int CheckedPhysicalIndex(int chronologicalIndex)
        {
            if ((uint)chronologicalIndex >= (uint)Count)
                throw new ArgumentOutOfRangeException(nameof(chronologicalIndex));
            return PhysicalIndex(chronologicalIndex);
        }

        public ref readonly TelemetryTimeSeriesSample GetSample(int chronologicalIndex) =>
            ref samples[CheckedPhysicalIndex(chronologicalIndex)];

        public ref readonly SeatTimeSeriesSample GetSeatSample(int chronologicalIndex, int seatIndex)
        {
            if ((uint)seatIndex >= SeatCount) throw new ArgumentOutOfRangeException(nameof(seatIndex));
            return ref seatSamples[CheckedPhysicalIndex(chronologicalIndex) * SeatCount + seatIndex];
        }

        public double ReadTeamValue(int chronologicalIndex, byte teamIndex, TelemetryChartGroup group,
            TelemetryChartSubMetric subMetric, TelemetryDomainFilter domain = TelemetryDomainFilter.All)
        {
            ref readonly var sample = ref GetSample(chronologicalIndex);
            if (teamIndex > 1) throw new ArgumentOutOfRangeException(nameof(teamIndex));
            var team = teamIndex == 0 ? sample.TeamAlpha : sample.TeamBravo;
            return group switch
            {
                TelemetryChartGroup.MassAndReclaim => Metric(subMetric, team.MassInflowRate, team.CumulativeMassReclaimed),
                TelemetryChartGroup.EnergyAndMotherMass => Metric(subMetric, team.EnergyGenerationRate, team.MotherMassStored),
                TelemetryChartGroup.ActiveMobileForces => team.GetActiveMobileUnits(domain),
                TelemetryChartGroup.CombatExchange => Metric(subMetric, team.CumulativeDamageDealt, team.CumulativeMassKilled, team.CumulativeMassLost),
                TelemetryChartGroup.PerformanceAndLoad => Metric(subMetric, sample.FrameMs, sample.SimEcsMs, sample.PeakInFlightProjectiles),
                _ => throw new ArgumentOutOfRangeException(nameof(group))
            };
        }

        public double ReadSeatValue(int chronologicalIndex, int seatIndex, TelemetryChartGroup group,
            TelemetryChartSubMetric subMetric, TelemetryDomainFilter domain = TelemetryDomainFilter.All)
        {
            ref readonly var seat = ref GetSeatSample(chronologicalIndex, seatIndex);
            return group switch
            {
                TelemetryChartGroup.MassAndReclaim => Metric(subMetric, seat.MassInflowRate, seat.CumulativeMassReclaimed),
                TelemetryChartGroup.EnergyAndMotherMass => Metric(subMetric, seat.EnergyGenerationRate, seat.MotherMassStored),
                TelemetryChartGroup.ActiveMobileForces => seat.GetActiveMobileUnits(domain),
                TelemetryChartGroup.CombatExchange => Metric(subMetric, seat.CumulativeDamageDealt, seat.CumulativeMassKilled, seat.CumulativeMassLost),
                TelemetryChartGroup.PerformanceAndLoad => ReadTeamValue(chronologicalIndex, 0, group, subMetric, domain),
                _ => throw new ArgumentOutOfRangeException(nameof(group))
            };
        }

        private static double Metric(TelemetryChartSubMetric metric, double primary, double secondary, double tertiary = 0) =>
            metric switch
            {
                TelemetryChartSubMetric.Primary => primary,
                TelemetryChartSubMetric.Secondary => secondary,
                TelemetryChartSubMetric.Tertiary => tertiary,
                _ => throw new ArgumentOutOfRangeException(nameof(metric))
            };

        public void ComputeYBounds(TelemetryChartGroup group, TelemetrySeriesViewMode viewMode,
            TelemetryChartSubMetric subMetric, TelemetryDomainFilter domain, out double minY, out double maxY)
        {
            minY = 0;
            maxY = 1;
            if (group == TelemetryChartGroup.PerformanceAndLoad)
            {
                ComputePerformanceBounds(out double timing, out double load);
                maxY = subMetric == TelemetryChartSubMetric.Tertiary ? load : timing;
                return;
            }

            for (int i = 0; i < Count; i++)
            {
                if (viewMode == TelemetrySeriesViewMode.TeamAggregate)
                {
                    Include(ReadTeamValue(i, 0, group, subMetric, domain), ref minY, ref maxY);
                    Include(ReadTeamValue(i, 1, group, subMetric, domain), ref minY, ref maxY);
                }
                else
                {
                    for (int seat = 0; seat < SeatCount; seat++)
                        if (GetSeatSample(i, seat).Enabled)
                            Include(ReadSeatValue(i, seat, group, subMetric, domain), ref minY, ref maxY);
                }
            }
        }

        private static void Include(double value, ref double min, ref double max)
        {
            min = Math.Min(min, value);
            max = Math.Max(max, value);
        }

        public void ComputePerformanceBounds(out double maxTimingMs, out double maxLoadCount)
        {
            double peakTiming = 0;
            int peakLoad = 0;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var sample = ref GetSample(i);
                peakTiming = Math.Max(peakTiming, Math.Max(sample.FrameMs, Math.Max(sample.P95FrameMs, sample.SimEcsMs)));
                peakLoad = Math.Max(peakLoad, Math.Max(sample.ActiveMobileUnits, sample.PeakInFlightProjectiles));
            }
            maxTimingMs = Math.Max(Math.Max(40.0, PerformanceTelemetrySnapshot.TargetFrameBudgetMs * 1.2), peakTiming * 1.12);
            maxLoadCount = Math.Max(10.0, peakLoad * 1.12);
        }

        public int FindNearestSampleIndex(double matchTimeSeconds)
        {
            if (Count == 0 || double.IsNaN(matchTimeSeconds)) return -1;
            int low = 0, high = Count - 1;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                if (GetSample(mid).MatchTimeSeconds < matchTimeSeconds) low = mid + 1;
                else high = mid;
            }
            if (low > 0 && matchTimeSeconds - GetSample(low - 1).MatchTimeSeconds <= GetSample(low).MatchTimeSeconds - matchTimeSeconds)
                return low - 1;
            return low;
        }

        public double NormalizeTime(double matchTimeSeconds)
        {
            double min = MinMatchTimeSeconds, span = MaxMatchTimeSeconds - min;
            return span > 0 ? Math.Max(0, Math.Min(1, (matchTimeSeconds - min) / span)) : 0;
        }

        private IReadOnlyList<DoctrineEventEntry> milestoneEntries;
        private int milestoneCursor;

        public void SyncMilestones(IReadOnlyList<DoctrineEventEntry> entries)
        {
            if (entries == null) return;
            if (!ReferenceEquals(milestoneEntries, entries) || milestoneCursor > entries.Count)
            {
                milestoneEntries = entries;
                milestoneCursor = 0;
            }
            for (; milestoneCursor < entries.Count; milestoneCursor++)
            {
                var evt = entries[milestoneCursor].Event;
                if (!SpectatorAnalyticsState.IsKeyMilestone(evt.EventKind) || !milestoneSequences.Add(evt.Sequence)) continue;
                bool hasLocation = (evt.ValidFields & AiEventFields.Location) != 0;
                milestones.Add(new TimelineMilestonePin
                {
                    Sequence = evt.Sequence,
                    Tick = evt.Tick,
                    MatchTimeSeconds = evt.MatchTimeSeconds,
                    SeatIndex = evt.SeatIndex,
                    TeamIndex = evt.TeamIndex,
                    Faction = evt.Faction,
                    EventKind = evt.EventKind,
                    HasLocation = hasLocation,
                    WorldX = hasLocation ? evt.Position.x : 0,
                    WorldZ = hasLocation ? evt.Position.y : 0,
                    Summary = SpectatorFormatters.FormatDoctrineSummary(evt)
                });
                Version++;
            }
        }

        public int GetVisibleMilestones(List<TimelineMilestonePin> destination)
        {
            destination.Clear();
            if (Count == 0) return 0;
            double min = MinMatchTimeSeconds, max = MaxMatchTimeSeconds;
            foreach (var pin in milestones)
                if (pin.MatchTimeSeconds >= min && pin.MatchTimeSeconds <= max) destination.Add(pin);
            return destination.Count;
        }

        public bool TryFindNearestMilestone(double matchTimeSeconds, double toleranceSeconds, out TimelineMilestonePin pin)
        {
            pin = default;
            if (Count == 0) return false;
            double min = MinMatchTimeSeconds, max = MaxMatchTimeSeconds;
            double nearest = toleranceSeconds;
            bool found = false;
            foreach (var candidate in milestones)
            {
                double time = candidate.MatchTimeSeconds;
                double distance = Math.Abs(time - matchTimeSeconds);
                if (time < min || time > max || !(distance <= nearest)) continue;
                if (found && distance == nearest && time >= pin.MatchTimeSeconds) continue;
                pin = candidate;
                nearest = distance;
                found = true;
            }
            return found;
        }

        public TelemetryTimeSeriesArchive CreateArchive(uint seed = 0, MapPreset mapPreset = default)
        {
            var archive = new TelemetryTimeSeriesArchive
            {
                FormatVersion = ArchiveVersion,
                Capacity = Capacity,
                Seed = seed,
                MapPreset = mapPreset,
                TotalSamplesRecorded = TotalSamplesRecorded,
                Finished = finished,
                Samples = new TelemetryTimeSeriesSample[Count],
                SeatSamples = new SeatTimeSeriesSample[Count * SeatCount],
                Milestones = milestones.ToArray()
            };
            for (int i = 0; i < Count; i++)
            {
                int slot = PhysicalIndex(i);
                archive.Samples[i] = samples[slot];
                Array.Copy(seatSamples, slot * SeatCount, archive.SeatSamples, i * SeatCount, SeatCount);
            }
            return archive;
        }

        public string ToJson(bool prettyPrint = false, uint seed = 0, MapPreset mapPreset = default) =>
            JsonUtility.ToJson(CreateArchive(seed, mapPreset), prettyPrint);

        public static TelemetryTimeSeriesBuffer FromJson(string json)
        {
            var archive = JsonUtility.FromJson<TelemetryTimeSeriesArchive>(json);
            if (archive == null || archive.FormatVersion != ArchiveVersion ||
                archive.Capacity <= 0 || archive.Capacity > int.MaxValue / SeatCount ||
                archive.Samples == null || archive.SeatSamples == null || archive.Milestones == null ||
                archive.Samples.Length != Math.Min((uint)archive.Capacity, archive.TotalSamplesRecorded) ||
                archive.SeatSamples.Length != archive.Samples.Length * SeatCount)
                throw new ArgumentException("Invalid telemetry time-series archive.", nameof(json));

            var buffer = new TelemetryTimeSeriesBuffer(archive.Capacity)
            {
                Count = archive.Samples.Length,
                TotalSamplesRecorded = archive.TotalSamplesRecorded,
                finished = archive.Finished
            };
            Array.Copy(archive.Samples, buffer.samples, buffer.Count);
            Array.Copy(archive.SeatSamples, buffer.seatSamples, archive.SeatSamples.Length);
            foreach (var pin in archive.Milestones)
                if (buffer.milestoneSequences.Add(pin.Sequence)) buffer.milestones.Add(pin);
            return buffer;
        }

        public void SaveToFile(string path, uint seed = 0, MapPreset mapPreset = default) =>
            File.WriteAllText(path, ToJson(seed: seed, mapPreset: mapPreset));

        public static TelemetryTimeSeriesBuffer LoadFromFile(string path) => FromJson(File.ReadAllText(path));
    }
}

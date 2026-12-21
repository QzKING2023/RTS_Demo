using System;
using System.Globalization;
using System.Collections.Generic;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Presentation
{
    [Flags]
    public enum SeatAnomalyFlags { None = 0, MassStall = 1, EnergyStall = 2, Disconnected = 4, Degeneration = 8 }

    public struct SeatTelemetrySnapshot
    {
        public readonly float MassSpentPerSecond => Economy.MassSpent * MatchState.TickRate;
        public readonly float NetMassPerSecond => Economy.MassGeneration - MassSpentPerSecond;
        public readonly float EnergySpentPerSecond => Economy.EnergySpent * MatchState.TickRate;
        public readonly float NetEnergyPerSecond => Economy.EnergyGeneration - EnergySpentPerSecond;

        public byte SeatIndex, TeamIndex;
        public Faction Faction;
        public bool Enabled, Eliminated;
        public int LiveCores, ActiveMobileUnits, Factories, WarGates, DisconnectedNodes, MaxLatticeHops, Mothers, SiphonCysts;
        public int ActiveLandUnits, ActiveSeaSurfaceUnits, ActiveSubmergedUnits, ActiveAirUnits;
        public uint EliminationTick;
        public TechTier FactoryTier, WarGateTier, MotherTier, MotherPeakTier;
        public FactoryModuleKind FactoryModule;
        public SeatEconomy Economy;
        public SeatLedger Ledger;
        public SeatAnomalyFlags Anomalies;
    }

    public struct TeamTelemetrySnapshot
    {
        public readonly float MassSpentPerSecond => MassSpent * MatchState.TickRate;
        public readonly float NetMassPerSecond => MassGeneration - MassSpentPerSecond;
        public readonly float EnergySpentPerSecond => EnergySpent * MatchState.TickRate;
        public readonly float NetEnergyPerSecond => EnergyGeneration - EnergySpentPerSecond;

        public byte TeamIndex;
        public int Seats, EliminatedSeats, LiveCores, ActiveMobileUnits;
        public int ActiveLandUnits, ActiveSeaSurfaceUnits, ActiveSubmergedUnits, ActiveAirUnits;
        public float MassStored, EnergyStored, MassGeneration, EnergyGeneration, MassDemand, EnergyDemand;
        public float MassStorageCap, EnergyStorageCap, MassSpent, EnergySpent, MotherMassStored;
        public SeatAnomalyFlags Anomalies;

        internal void Add(in SeatTelemetrySnapshot seat)
        {
            Seats++;
            if (seat.Eliminated) EliminatedSeats++;
            LiveCores += seat.LiveCores;
            ActiveMobileUnits += seat.ActiveMobileUnits;
            ActiveLandUnits += seat.ActiveLandUnits;
            ActiveSeaSurfaceUnits += seat.ActiveSeaSurfaceUnits;
            ActiveSubmergedUnits += seat.ActiveSubmergedUnits;
            ActiveAirUnits += seat.ActiveAirUnits;
            MassStored += seat.Economy.MassStored;
            MassStorageCap += seat.Economy.MassStorageCap;
            MassGeneration += seat.Economy.MassGeneration;
            MassDemand += seat.Economy.MassDemand;
            MassSpent += seat.Economy.MassSpent;
            MotherMassStored += seat.Economy.MotherMassStored;
            if (seat.Economy.UsesEnergy)
            {
                EnergyStored += seat.Economy.EnergyStored;
                EnergyStorageCap += seat.Economy.EnergyStorageCap;
                EnergyGeneration += seat.Economy.EnergyGeneration;
                EnergyDemand += seat.Economy.EnergyDemand;
                EnergySpent += seat.Economy.EnergySpent;
            }
            Anomalies |= seat.Anomalies;
        }
    }

    public struct PerformanceTelemetrySnapshot
    {
        public const double TargetFrameBudgetMs = 33.3;
        public double CurrentFrameMs, P95FrameMs, SimEcsMs;
        public bool ExceedsFrameBudget => CurrentFrameMs > TargetFrameBudgetMs;
        public int ActiveMobileUnits, CurrentInFlightProjectiles, PeakInFlightProjectiles;
    }

    public sealed class SpectatorTelemetrySnapshot
    {
        public SeatTelemetrySnapshot[] Seats { get; } = new SeatTelemetrySnapshot[MatchLaunchConfig.SeatCount];
        public List<DoctrineEventEntry> DoctrineEvents { get; } = new();
        public int ObserverTeam { get; internal set; } = -1;
        public TelemetryTimeSeriesBuffer TimeSeries { get; set; }
        internal object DoctrineMatchToken;
        public TeamTelemetrySnapshot TeamAlpha, TeamBravo;
        public PerformanceTelemetrySnapshot Performance;
        public string LatestDoctrineSummary = string.Empty;
        public uint LatestDoctrineSequence;
        public bool HasDoctrineEvent, Finished;
        public Entity Match;
        public uint Tick, Seed;
        public string Scenario;
        public int WinningTeam = -1;
        public bool HasWinner => Finished && WinningTeam is 0 or 1;
        public MapPreset MapPreset;
        public double MatchTimeSeconds => Tick / (double)MatchState.TickRate;
    }

    // The collector keeps the complete replay. A live team HUD receives only its own accounts
    // and event locations, including samples recorded before the observer changed.
    internal sealed class TeamTelemetryView
    {
        readonly SeatTimeSeriesSample[] seats = new SeatTimeSeriesSample[MatchLaunchConfig.SeatCount];
        readonly SpectatorTelemetrySnapshot view = new();
        readonly Dictionary<uint, uint> actors = new(), orders = new();
        int eventCursor;
        uint recorded;
        object matchToken;
        TelemetryTimeSeriesBuffer sourceSeries;
        public SpectatorAnalyticsState Analytics { get; } = new();
        public int Team => view.ObserverTeam;

        public SpectatorTelemetrySnapshot Read(SpectatorTelemetrySnapshot source, int team)
        {
            if (team != Team || matchToken != source.DoctrineMatchToken || sourceSeries != source.TimeSeries ||
                source.DoctrineEvents.Count < eventCursor || source.Tick < view.Tick)
            {
                view.ObserverTeam = team;
                matchToken = source.DoctrineMatchToken;
                sourceSeries = source.TimeSeries;
                view.DoctrineMatchToken = new object();
                eventCursor = 0;
                recorded = 0;
                actors.Clear();
                orders.Clear();
                Analytics.Reset();
                view.DoctrineEvents.Clear();
                view.TimeSeries?.Reset();
                view.HasDoctrineEvent = false;
                view.LatestDoctrineSequence = 0;
                view.LatestDoctrineSummary = string.Empty;
            }
            view.Match = source.Match;
            view.Seed = source.Seed;
            view.Scenario = source.Scenario;
            view.MapPreset = source.MapPreset;
            view.Tick = source.Tick;
            view.Finished = source.Finished;
            view.WinningTeam = source.WinningTeam;
            view.TeamAlpha = team == 0 ? source.TeamAlpha : default;
            view.TeamBravo = team == 1 ? source.TeamBravo : default;
            for (int i = 0; i < view.Seats.Length; i++)
            {
                var seat = source.Seats[i].TeamIndex == team ? source.Seats[i] : default;
                seat.Ledger = seat.Ledger.ObservedByTeam();
                view.Seats[i] = seat;
            }
            view.Performance = source.Performance;
            view.Performance.ActiveMobileUnits = view.TeamAlpha.ActiveMobileUnits + view.TeamBravo.ActiveMobileUnits;
            view.Performance.CurrentInFlightProjectiles = view.Performance.PeakInFlightProjectiles = 0;
            for (; eventCursor < source.DoctrineEvents.Count; eventCursor++)
            {
                var evt = source.DoctrineEvents[eventCursor].Event;
                if (evt.TeamIndex != team) continue;
                // The team can see why a line is waiting. Only the complete replay
                // keeps the proposed product, exit and actor of an unsubmitted plan.
                if ((evt.ValidFields & AiEventFields.PrivatePlan) != 0 &&
                    evt.EventKind is not (AiEventKind.TacticalAssignment or AiEventKind.RouteAssessment))
                    evt = new AiDoctrineEvent
                    {
                        Sequence = evt.Sequence, Tick = evt.Tick, MatchTimeSeconds = evt.MatchTimeSeconds,
                        SeatIndex = evt.SeatIndex, TeamIndex = evt.TeamIndex, Faction = evt.Faction, EventKind = evt.EventKind
                    };
                if (source.Match != Entity.Null)
                {
                    // Live IDs advance even on hidden enemy actions. Give each team its
                    // own links, disjoint from each other and the complete replay. An
                    // imported feed without a live match keeps its supplied bookmarks.
                    evt.Sequence = 0x80000000u | ((uint)view.DoctrineEvents.Count << 1) | (uint)team;
                    evt.ActorSimId = LocalId(actors, evt.ActorSimId);
                    evt.OrderId = LocalId(orders, evt.OrderId);
                }
                Analytics.AppendEvent(evt);
                view.DoctrineEvents.Add(new DoctrineEventEntry(evt));
                view.HasDoctrineEvent = true;
                view.LatestDoctrineSequence = evt.Sequence;
                view.LatestDoctrineSummary = SpectatorFormatters.FormatDoctrineSummary(evt);
            }
            if (sourceSeries != null)
                SyncHistory();
            else view.TimeSeries = null;
            return view;
        }

        static uint LocalId(Dictionary<uint, uint> ids, uint global)
        {
            if (global == 0) return 0;
            if (!ids.TryGetValue(global, out uint id))
            {
                id = (uint)ids.Count + 1;
                ids.Add(global, id);
            }
            return id;
        }

        void SyncHistory()
        {
            if (view.TimeSeries == null || view.TimeSeries.Capacity != sourceSeries.Capacity)
                view.TimeSeries = new TelemetryTimeSeriesBuffer(sourceSeries.Capacity);
            view.TimeSeries.ObserverTeam = Team;
            // A wrapped buffer can advance past the last sample while the drawer is closed.
            uint pending = sourceSeries.TotalSamplesRecorded - recorded;
            if (pending > sourceSeries.Count)
            {
                view.TimeSeries.Reset();
                pending = (uint)sourceSeries.Count;
            }
            for (int i = sourceSeries.Count - (int)pending; i < sourceSeries.Count; i++)
            {
                var sample = sourceSeries.GetSample(i);
                // Rebuild both the historical lines and the hover values from the
                // same seats, using only what was confirmed when the sample was taken.
                var own = new TeamTimeSeriesSample { TeamIndex = (byte)Team };
                for (int j = 0; j < seats.Length; j++)
                {
                    var seat = sourceSeries.GetSeatSample(i, j);
                    if (!seat.Enabled || seat.TeamIndex != Team)
                    {
                        seats[j] = default;
                        continue;
                    }
                    seat.CumulativeDamageDealt = seat.ConfirmedDamageDealt;
                    seat.CumulativeMassKilled = seat.ConfirmedMassKilled;
                    seats[j] = seat;
                    own.Add(seat);
                }
                sample.TeamAlpha = Team == 0 ? own : default;
                sample.TeamBravo = Team == 1 ? own : default;
                sample.ActiveMobileUnits = own.ActiveMobileUnits;
                sample.PeakInFlightProjectiles = sample.CumulativePeakProjectiles = 0;
                view.TimeSeries.AppendSample(sample, seats);
            }
            recorded = sourceSeries.TotalSamplesRecorded;
            view.TimeSeries.SyncMilestones(view.DoctrineEvents);
        }
    }

    public sealed class SpectatorTelemetryCollector
    {
        private const int FrameWindow = 120;
        private readonly double[] frames = new double[FrameWindow];
        private readonly double[] sortedFrames = new double[FrameWindow];
        private int frameCount, nextFrame, peakProjectiles;
        private EntityQuery unitQuery;
        private bool hasQuery, hasAggregate;
        private uint aggregateTick;
        private readonly SeatTelemetrySnapshot[] cachedSeats = new SeatTelemetrySnapshot[MatchLaunchConfig.SeatCount];
        private TeamTelemetrySnapshot cachedAlpha, cachedBravo;
        private Entity previousMatch;
        private World previousWorld;
        private uint latestSequence;
        private string latestSummary;
        private object doctrineMatchToken = new();
        public SpectatorAnalyticsState Analytics { get; } = new();
        public TelemetryTimeSeriesBuffer TimeSeries { get; }

        public SpectatorTelemetryCollector(int timeSeriesCapacity = TelemetryTimeSeriesBuffer.DefaultCapacity)
        {
            TimeSeries = new TelemetryTimeSeriesBuffer(timeSeriesCapacity);
        }

        public void ResetMatchTelemetry()
        {
            frameCount = nextFrame = peakProjectiles = 0;
            previousMatch = Entity.Null;
            if (hasQuery && previousWorld != null && previousWorld.IsCreated) unitQuery.Dispose();
            hasQuery = hasAggregate = false;
            previousWorld = null;
            latestSequence = 0;
            latestSummary = null;
            Analytics.Reset();
            TimeSeries.Reset();
            doctrineMatchToken = new object();
        }

        public void Sample(EntityManager manager, Entity match, MatchLaunchConfig config,
            SpectatorTelemetrySnapshot snapshot, double frameMsOverride = -1)
        {
            if (previousMatch != match || previousWorld != manager.World)
            {
                ResetMatchTelemetry();
                previousMatch = match;
                previousWorld = manager.World;
            }

            snapshot.Match = match;
            snapshot.Seed = config?.Seed ?? 0;
            snapshot.Scenario = config?.ScenarioName;
            snapshot.MapPreset = config?.MapPreset ?? default;
            snapshot.TeamAlpha = new TeamTelemetrySnapshot { TeamIndex = 0 };
            snapshot.TeamBravo = new TeamTelemetrySnapshot { TeamIndex = 1 };
            var performance = new PerformanceTelemetrySnapshot
            {
                CurrentFrameMs = frameMsOverride >= 0 ? frameMsOverride : Time.unscaledDeltaTime * 1000.0
            };
            frames[nextFrame] = performance.CurrentFrameMs;
            nextFrame = (nextFrame + 1) % FrameWindow;
            frameCount = Math.Min(frameCount + 1, FrameWindow);
            Array.Copy(frames, sortedFrames, frameCount);
            Array.Sort(sortedFrames, 0, frameCount);
            performance.P95FrameMs = sortedFrames[(int)Math.Ceiling(.95 * frameCount) - 1];

            bool hasMatch = match != Entity.Null && manager.HasComponent<MatchState>(match);
            var state = hasMatch ? manager.GetComponentData<MatchState>(match) : new MatchState { WinningTeam = -1 };
            snapshot.Tick = state.Tick;
            snapshot.Finished = state.Finished;
            snapshot.WinningTeam = state.WinningTeam;
            if (!hasAggregate || aggregateTick != state.Tick || !hasMatch)
            {
                for (byte i = 0; i < snapshot.Seats.Length; i++)
                {
                    var spec = config == null ? default : config.Seats[i];
                    snapshot.Seats[i] = new SeatTelemetrySnapshot
                    {
                        SeatIndex = i, TeamIndex = spec.TeamIndex, Faction = spec.Faction
                    };
                }

                if (hasMatch)
                {
                    SampleSeats(manager, match, snapshot.Seats);
                    SampleUnits(manager, snapshot.Seats);
                    foreach (var seat in snapshot.Seats)
                    {
                        if (!seat.Enabled) continue;
                        if (seat.TeamIndex == 0) snapshot.TeamAlpha.Add(seat);
                        else snapshot.TeamBravo.Add(seat);
                    }
                }
                Array.Copy(snapshot.Seats, cachedSeats, cachedSeats.Length);
                cachedAlpha = snapshot.TeamAlpha;
                cachedBravo = snapshot.TeamBravo;
                aggregateTick = state.Tick;
                hasAggregate = hasMatch;
            }
            else
            {
                Array.Copy(cachedSeats, snapshot.Seats, cachedSeats.Length);
                snapshot.TeamAlpha = cachedAlpha;
                snapshot.TeamBravo = cachedBravo;
            }
            int intervalPeak = 0;
            if (hasMatch)
            {
                performance.ActiveMobileUnits = snapshot.TeamAlpha.ActiveMobileUnits + snapshot.TeamBravo.ActiveMobileUnits;
                if (manager.HasBuffer<Projectile>(match))
                    performance.CurrentInFlightProjectiles = manager.GetBuffer<Projectile>(match, true).Length;
                SimulationStepTimingUtility.ConsumeFrameMetrics(manager, match,
                    out performance.SimEcsMs, out int tickPeak, out int intervalTickPeak);
                intervalPeak = Math.Max(intervalTickPeak, performance.CurrentInFlightProjectiles);
                peakProjectiles = Math.Max(peakProjectiles, Math.Max(tickPeak, performance.CurrentInFlightProjectiles));
                performance.PeakInFlightProjectiles = peakProjectiles;
                SampleDoctrine(manager, match);
            }

            var entries = Analytics.Entries;
            if (snapshot.DoctrineMatchToken != doctrineMatchToken || snapshot.DoctrineEvents.Count > entries.Count)
            {
                snapshot.DoctrineEvents.Clear();
                snapshot.DoctrineMatchToken = doctrineMatchToken;
            }
            for (int i = snapshot.DoctrineEvents.Count; i < entries.Count; i++)
                snapshot.DoctrineEvents.Add(entries[i]);

            snapshot.Performance = performance;
            if (hasMatch) TimeSeries.RecordFrame(snapshot, intervalPeak);
            snapshot.TimeSeries = TimeSeries;
            snapshot.HasDoctrineEvent = hasMatch && latestSummary != null;
            snapshot.LatestDoctrineSequence = snapshot.HasDoctrineEvent ? latestSequence : 0;
            snapshot.LatestDoctrineSummary = snapshot.HasDoctrineEvent ? latestSummary : string.Empty;
        }

        private static void SampleSeats(EntityManager manager, Entity match, SeatTelemetrySnapshot[] seats)
        {
            if (manager.HasBuffer<SeatState>(match))
            {
                foreach (var state in manager.GetBuffer<SeatState>(match, true))
                {
                    ref var seat = ref seats[state.SeatIndex];
                    seat.Enabled = true;
                    seat.TeamIndex = state.TeamIndex;
                    seat.Faction = state.Faction;
                    seat.LiveCores = state.LiveCores;
                    seat.EliminationTick = state.EliminationTick;
                    seat.Eliminated = state.EliminationTick != 0 || state.LiveCores == 0;
                }
            }

            if (manager.HasBuffer<SeatLedger>(match))
                foreach (var ledger in manager.GetBuffer<SeatLedger>(match, true))
                    seats[ledger.SeatIndex].Ledger = ledger;
            if (!manager.HasBuffer<SeatEconomy>(match)) return;
            foreach (var economy in manager.GetBuffer<SeatEconomy>(match, true))
            {
                ref var seat = ref seats[economy.SeatIndex];
                seat.Economy = economy;
                if (economy.MassStalled || economy.MassDemand > 0 && economy.MassThrottle < 1f)
                    seat.Anomalies |= SeatAnomalyFlags.MassStall;
                if (economy.UsesEnergy && economy.EnergyStalled)
                    seat.Anomalies |= SeatAnomalyFlags.EnergyStall;
            }
        }

        private void SampleUnits(EntityManager manager, SeatTelemetrySnapshot[] seats)
        {
            if (!hasQuery)
            {
                using var builder = new EntityQueryBuilder(Allocator.Temp)
                    .WithAll<SimId, UnitIdentity, UnitSeatTeam, Health>().WithNone<Wreckage>();
                unitQuery = manager.CreateEntityQuery(builder);
                hasQuery = true;
            }
            manager.CompleteDependencyBeforeRO<Health>();
            var healthHandle = manager.GetComponentTypeHandle<Health>(true);
            manager.CompleteDependencyBeforeRO<UnitSeatTeam>();
            var ownersHandle = manager.GetComponentTypeHandle<UnitSeatTeam>(true);
            manager.CompleteDependencyBeforeRO<UnitIdentity>();
            var identitiesHandle = manager.GetComponentTypeHandle<UnitIdentity>(true);
            manager.CompleteDependencyBeforeRO<UniversalFactoryState>();
            var factoriesHandle = manager.GetComponentTypeHandle<UniversalFactoryState>(true);
            manager.CompleteDependencyBeforeRO<WarGateState>();
            var gatesHandle = manager.GetComponentTypeHandle<WarGateState>(true);
            manager.CompleteDependencyBeforeRO<LatticeConnection>();
            var connectionsHandle = manager.GetComponentTypeHandle<LatticeConnection>(true);
            manager.CompleteDependencyBeforeRO<MotherMassState>();
            var mothersHandle = manager.GetComponentTypeHandle<MotherMassState>(true);
            manager.CompleteDependencyBeforeRO<SiphonCystState>();
            var cystsHandle = manager.GetComponentTypeHandle<SiphonCystState>(true);
            using var chunks = unitQuery.ToArchetypeChunkArray(Allocator.Temp);
            foreach (var chunk in chunks)
            {
                var health = chunk.GetNativeArray(ref healthHandle);
                var owners = chunk.GetNativeArray(ref ownersHandle);
                var identities = chunk.GetNativeArray(ref identitiesHandle);
                var factories = chunk.GetNativeArray(ref factoriesHandle);
                var gates = chunk.GetNativeArray(ref gatesHandle);
                var connections = chunk.GetNativeArray(ref connectionsHandle);
                var mothers = chunk.GetNativeArray(ref mothersHandle);
                var cysts = chunk.GetNativeArray(ref cystsHandle);
                for (int i = 0; i < chunk.Count; i++)
                {
                    if (health[i].Current <= 0) continue;
                    var owner = owners[i];
                    ref var seat = ref seats[owner.SeatIndex];
                    if (!seat.Enabled) continue;

                    var identity = identities[i];
                    if (!identity.IsStructure)
                    {
                        seat.ActiveMobileUnits++;
                        switch (identity.Domain)
                        {
                            case CombatDomain.Land: seat.ActiveLandUnits++; break;
                            case CombatDomain.SeaSurface: seat.ActiveSeaSurfaceUnits++; break;
                            case CombatDomain.Submerged: seat.ActiveSubmergedUnits++; break;
                            case CombatDomain.Air: seat.ActiveAirUnits++; break;
                        }
                    }
                    if (factories.Length != 0)
                    {
                        var factory = factories[i];
                        if (seat.Factories++ == 0 || factory.BaseTier > seat.FactoryTier)
                        {
                            seat.FactoryTier = factory.BaseTier;
                            seat.FactoryModule = factory.ActiveModule;
                        }
                    }
                    if (gates.Length != 0)
                    {
                        seat.WarGates++;
                        var gate = gates[i];
                        if (gate.Tier > seat.WarGateTier) seat.WarGateTier = gate.Tier;
                    }
                    if (connections.Length != 0)
                    {
                        var connection = connections[i];
                        if (connection.Disconnected)
                        {
                            seat.DisconnectedNodes++;
                            seat.Anomalies |= SeatAnomalyFlags.Disconnected;
                        }
                        else seat.MaxLatticeHops = Math.Max(seat.MaxLatticeHops, connection.Hops);
                    }
                    if (mothers.Length != 0)
                    {
                        seat.Mothers++;
                        var mother = mothers[i];
                        if (mother.CurrentTier > seat.MotherTier) seat.MotherTier = mother.CurrentTier;
                        if (mother.PeakTier > seat.MotherPeakTier) seat.MotherPeakTier = mother.PeakTier;
                        if (mother.IsDegenerated) seat.Anomalies |= SeatAnomalyFlags.Degeneration;
                    }
                    if (cysts.Length != 0) seat.SiphonCysts++;
                }
            }
        }

        private void SampleDoctrine(EntityManager manager, Entity match)
        {
            if (!manager.HasBuffer<AiDoctrineEvent>(match)) return;
            var events = manager.GetBuffer<AiDoctrineEvent>(match, true);
            Analytics.AppendEvents(events);
            if (events.Length == 0) return;
            var latest = events[events.Length - 1];
            if (latestSummary != null && latest.Sequence == latestSequence) return;
            latestSummary = SpectatorFormatters.FormatDoctrineSummary(latest);
            latestSequence = latest.Sequence;
        }
    }

    public static class SpectatorFormatters
    {
        public static string FormatVictory(SpectatorTelemetrySnapshot data)
        {
            if (!data.HasWinner) return string.Empty;
            string team = data.WinningTeam == 0 ? "ALPHA" : "BRAVO";
            return $"TEAM {team} VICTORY · {FormatClock(data.MatchTimeSeconds)}";
        }

        public static string FormatTeamResult(SpectatorTelemetrySnapshot data, int team)
        {
            if (!data.HasWinner) return string.Empty;
            var summary = team == 0 ? data.TeamAlpha : data.TeamBravo;
            string seats = string.Empty;
            int kills = 0, lost = 0;
            double damage = 0;
            foreach (var seat in data.Seats)
            {
                if (!seat.Enabled || seat.TeamIndex != team) continue;
                if (seats.Length > 0) seats += " ";
                seats += $"S{seat.SeatIndex + 1}";
                if (summary.Seats == 1) seats += $" {seat.Faction.ToString().ToUpperInvariant()}";
                kills += seat.Ledger.Killed;
                lost += seat.Ledger.Lost;
                damage += seat.Ledger.TotalDamageDealt;
            }
            string name = team == 0 ? "ALPHA" : "BRAVO";
            return FormattableString.Invariant($"{name}   {seats,-12}   CORES {summary.LiveCores}   ·   KILLS {kills}   ·   LOST {lost}   ·   DAMAGE {FormatMass(damage)}");
        }

        public static string FormatClock(double seconds)
        {
            long elapsed = (long)Math.Max(0, seconds);
            return FormattableString.Invariant($"{elapsed / 60:00}:{elapsed % 60:00}");
        }

        public static string FormatRate(double rate) => rate.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + "/s";
        public static string FormatMilliseconds(double milliseconds) => milliseconds.ToString("0.0", CultureInfo.InvariantCulture) + " ms";

        public static string FormatTier(TechTier tier) => tier switch
        {
            TechTier.T1 => "T1",
            TechTier.T2 => "T2",
            TechTier.T3 => "T3",
            TechTier.Experimental => "Experimental",
            _ => "—"
        };

        public static string FormatSeatStatus(in SeatTelemetrySnapshot seat)
        {
            if (!seat.Enabled) return "Disabled";
            if (!seat.Eliminated) return "Active";
            return "Assassination · " + FormatClock(seat.EliminationTick / (double)MatchState.TickRate);
        }

        public static string FormatMass(double mass) => mass.ToString("#,0.##", CultureInfo.InvariantCulture);

        public static string FormatKillLossRatio(double? ratio) => ratio.HasValue
            ? double.IsPositiveInfinity(ratio.Value) ? "∞" : ratio.Value.ToString("0.00", CultureInfo.InvariantCulture)
            : "N/A";

        public static string FormatStallDuration(uint ticks) =>
            (ticks / (double)MatchState.TickRate).ToString("0.00", CultureInfo.InvariantCulture) + " s";

        public static string FormatDomainTriple(in DomainForceCounters counters) =>
            FormattableString.Invariant($"{counters.Built} / {counters.Lost} / {counters.Killed}");

        public static string FormatDoctrineEventLabel(AiEventKind kind) => kind switch
        {
            AiEventKind.TierRequested => "Tier requested",
            AiEventKind.FactoryRetooled => "Factory retooled",
            AiEventKind.SubCoreDeployed => "Sub-Core deployed",
            AiEventKind.LatticeDisconnected => "Lattice disconnected",
            AiEventKind.MotherMassFission => "Mother-Mass split",
            AiEventKind.MotherMassDegeneration => "Mother-Mass degenerated",
            AiEventKind.ReclaimSpike => "Reclaim spike",
            AiEventKind.ExperimentalCompleted => "Experimental completed",
            AiEventKind.SeatEliminated => "Seat eliminated",
            _ => FeedLabel(kind)
        };

        static string FeedLabel(AiEventKind kind) => kind switch
        {
            AiEventKind.TacticalAssignment => "Tactical plan",
            AiEventKind.RouteAssessment => "Route assessment",
            AiEventKind.Support => "Allied support",
            AiEventKind.ObjectiveAssigned => "Movement order",
            AiEventKind.MineAwaitingFunds => "Mine needs resources",
            AiEventKind.MineBudgetDeferred => "Saving for a mine",
            AiEventKind.MineExpansionDeferred => "Expansion paused near repelled attack",
            AiEventKind.GeneratorAwaitingEnergy => "Need energy to rebuild",
            AiEventKind.FactoryAwaitingFunds => "Factory needs resources",
            AiEventKind.FactoryRebuildAwaitingFunds => "Need resources to rebuild factory",
            AiEventKind.FactoryRebuildAwaitingPower => "Need power to rebuild factory",
            AiEventKind.FactoryRebuildAwaitingSite => "No open factory site in reach",
            AiEventKind.FactoryRebuildAwaitingBuilder => "Waiting for a factory builder",
            _ => kind.ToString()
        };

        internal static bool IsTactical(AiEventKind kind) =>
            kind is AiEventKind.TacticalAssignment or AiEventKind.ObjectiveAssigned or AiEventKind.RouteAssessment or AiEventKind.Support;

        internal static string EventClock(in AiDoctrineEvent entry) =>
            IsTactical(entry.EventKind) ? PreciseClock(entry.MatchTimeSeconds) : FormatClock(entry.MatchTimeSeconds);

        // An observation and a later change of orders can fall in the same second.
        static string PreciseClock(double seconds)
        {
            long hundredths = (long)Math.Round(Math.Max(0, seconds) * 100);
            return FormattableString.Invariant($"{hundredths / 6000:00}:{hundredths / 100 % 60:00}.{hundredths % 100:00}");
        }

        internal static string TacticalDetail(in AiDoctrineEvent entry)
        {
            string task = entry.EventKind == AiEventKind.ObjectiveAssigned ? entry.Objective.ToString() :
                entry.Task == AtlasTacticalTask.ScoutRoute ? "Scout route" : entry.Task.ToString();
            string reason = entry.Reason switch
            {
                AtlasTacticalReason.HomeThreat => "Base threatened",
                AtlasTacticalReason.MineThreat => "Mine threatened",
                AtlasTacticalReason.FactoryThreat => "Factory threatened",
                AtlasTacticalReason.HomeGuard => "Guard base",
                AtlasTacticalReason.Intercepted => "Unit lost",
                AtlasTacticalReason.ResponderEliminated => "Responder eliminated",
                AtlasTacticalReason.RequesterEliminated => "Requester eliminated",
                AtlasTacticalReason.MatchFinished => "Match finished",
                AtlasTacticalReason.Expired => "Deadline passed",
                AtlasTacticalReason.SiteLost => "Facility lost",
                AtlasTacticalReason.Search => "Search area",
                AtlasTacticalReason.DivertTraffic => "Bypass congestion",
                AtlasTacticalReason.ReinforceFront => "Reinforce the front",
                AtlasTacticalReason.SearchSurvivors => "Search for remaining opponents",
                AtlasTacticalReason.PursueStronghold => "Advance on visible enemy base",
                AtlasTacticalReason.OpticalContact => "Enemy in sight",
                AtlasTacticalReason.AnonymousSignal => "Unidentified contact",
                AtlasTacticalReason.LastSeen => "Check last position",
                AtlasTacticalReason.NoContact => "No contact",
                AtlasTacticalReason.WaitingForForce => "Awaiting reinforcements",
                AtlasTacticalReason.WaitingForArrival => "Waiting for group",
                AtlasTacticalReason.Ready => "Group ready",
                AtlasTacticalReason.CoreInRange => "Core in range · Engage here",
                AtlasTacticalReason.PatrolCore => "Patrol · Focus fire on visible core",
                AtlasTacticalReason.ColossusAdvance => "Colossus · Advance on visible core",
                AtlasTacticalReason.EscortColossus => "Escort the Colossus",
                AtlasTacticalReason.AwaitEscort => "Waiting for escort",
                AtlasTacticalReason.LostContact => "Contact lost",
                AtlasTacticalReason.InsufficientSupport => "Need support",
                AtlasTacticalReason.Repelled => "Attack repelled",
                AtlasTacticalReason.Stalled => "Advance stalled",
                AtlasTacticalReason.RouteUnconfirmed => "Route unverified",
                AtlasTacticalReason.RouteBlocked => "Route blocked",
                AtlasTacticalReason.RouteRisk => "Route too risky",
                AtlasTacticalReason.RouteConfirmed => "Route verified",
                AtlasTacticalReason.Unreachable => "No path",
                AtlasTacticalReason.Incompatible => "Cannot engage",
                AtlasTacticalReason.TooLate => "Cannot arrive in time",
                AtlasTacticalReason.Covered => "Defenders in place",
                AtlasTacticalReason.ClearingPassage => "Make room for patrol",
                AtlasTacticalReason.WatchMine => "Guard a known mining site",
                AtlasTacticalReason.OtherFront => "Different front, rally separately",
                AtlasTacticalReason.ConfirmSight => "Confirm distant sighting before advance",
                AtlasTacticalReason.NoThreat => "No threat",
                AtlasTacticalReason.Released => "Defense complete",
                _ => ""
            };
            if (entry.EventKind == AiEventKind.Support) return SupportDetail(entry, reason);
            if (entry.EventKind == AiEventKind.RouteAssessment)
                return FormattableString.Invariant($"Route {entry.Route} · {reason} · Check ({entry.TargetCell.x}, {entry.TargetCell.y}) · Wave {entry.Wave}");
            string detail = reason.Length == 0 ? task : $"{task} · {reason}";
            if ((entry.ValidFields & AiEventFields.Actor) != 0)
                detail = FormattableString.Invariant($"Unit {entry.ActorSimId} · {detail}");
            if ((entry.ValidFields & AiEventFields.Location) != 0)
                detail += FormattableString.Invariant($" · Goal ({entry.TargetCell.x}, {entry.TargetCell.y})");
            if (entry.HasMine)
                detail += FormattableString.Invariant($" · Mine ({entry.Mine.x}, {entry.Mine.y})");
            if (entry.Route != 0) detail += FormattableString.Invariant($" · Route {entry.Route}");
            if (entry.Wave != 0) detail += entry.Task == AtlasTacticalTask.Support
                ? FormattableString.Invariant($" · Request {entry.Wave}") : FormattableString.Invariant($" · Wave {entry.Wave}");
            if (entry.IntelMask != IntelMask.None)
            {
                string sensor = (entry.IntelMask & IntelMask.Optical) != 0 ? "Visual" :
                    (entry.IntelMask & IntelMask.Sonar) != 0 ? "Sonar" : "Radar";
                if (entry.HistoricalIntel) sensor = "Last " + sensor;
                string clock = PreciseClock(entry.ObservedTick / (double)MatchState.TickRate);
                var p = entry.IntelPosition;
                detail += FormattableString.Invariant($" · {sensor} {clock} · X {p.x:0.#} Z {p.y:0.#}");
            }
            return detail;
        }

        static string SupportDetail(in AiDoctrineEvent entry, string reason)
        {
            var phase = (AtlasSupportPhase)entry.Route;
            var detail = FormattableString.Invariant($"Request {entry.Wave} · ");
            var support = entry.Support;
            if (phase is AtlasSupportPhase.Requested or AtlasSupportPhase.Updated)
            {
                string site = support.Kind switch
                {
                    AtlasSupportKind.Core => "Core",
                    AtlasSupportKind.Factory => "Factory",
                    AtlasSupportKind.Mine => "Mine",
                    _ => $"Take over S{support.PreviousOwner + 1}" +
                        (support.ParentId > 0 ? $" (request {support.ParentId})" : "")
                };
                if (phase == AtlasSupportPhase.Updated) detail += "Updated · ";
                string role = entry.Role switch
                {
                    TacticalRole.AAInterceptor => "air defence",
                    TacticalRole.AntiSub => "anti-sub",
                    TacticalRole.ReconSensor => "recon",
                    _ => "frontline"
                };
                string until = PreciseClock(support.ExpiresTick / (double)MatchState.TickRate);
                string seen = PreciseClock(entry.ObservedTick / (double)MatchState.TickRate);
                string source = entry.HistoricalIntel ? "Known sector" : "Visual";
                string units = support.Needed == 1 ? "unit" : "units";
                return detail + FormattableString.Invariant(
                    $"{site} ({entry.TargetCell.x}, {entry.TargetCell.y}) · Need {support.Needed} {role} {units} until {until} · {source} {seen}");
            }
            detail += phase == AtlasSupportPhase.OnSite ? "On site" : phase.ToString();
            if ((entry.ValidFields & AiEventFields.Actor) != 0)
                detail += FormattableString.Invariant($" · Unit {entry.ActorSimId} · X {entry.Position.x:0.#} Z {entry.Position.y:0.#}");
            if (phase == AtlasSupportPhase.Accepted)
                detail += $" · ETA {PreciseClock(support.EstimatedTick / (double)MatchState.TickRate)}";
            if (phase is AtlasSupportPhase.Accepted or AtlasSupportPhase.Declined)
                detail += FormattableString.Invariant($" · {support.Available} available, {support.Retained} retained");
            if (entry.Reason == AtlasTacticalReason.OtherFront) reason = "A more urgent request";
            if (phase is AtlasSupportPhase.Withdrawn or AtlasSupportPhase.Declined or AtlasSupportPhase.Released or AtlasSupportPhase.Closed)
                detail += $" · {reason}";
            return detail;
        }

        public static string FormatDoctrineSummary(in AiDoctrineEvent entry)
        {
            string summary = FormattableString.Invariant(
                $"{EventClock(entry)}  S{entry.SeatIndex + 1}  {entry.Faction}  {FeedLabel(entry.EventKind)}");
            if (IsTactical(entry.EventKind))
                return $"{summary}  {TacticalDetail(entry)}";
            var fields = entry.ValidFields;
            if ((fields & AiEventFields.Tier) != 0) summary += "  " + FormatTier(entry.TechTier);
            if ((fields & AiEventFields.Module) != 0) summary += "  " + entry.FactoryModule;
            if ((fields & AiEventFields.Product) != 0) summary += FormattableString.Invariant($"  #{entry.UnitId}");
            if ((fields & AiEventFields.Location) != 0)
                summary += FormattableString.Invariant($"  ({entry.TargetCell.x}, {entry.TargetCell.y})");
            if ((fields & AiEventFields.Objective) != 0) summary += "  " + entry.Objective;
            return summary;
        }
    }
}

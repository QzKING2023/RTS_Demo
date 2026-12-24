using System;
using System.IO;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Core;
using Unity.Entities;

namespace RtsDemo.Presentation
{
    public enum BatchSeedStrategy { Incrementing, Fixed }
    public enum BatchMapStrategy { Fixed, CyclePresets }
    public enum BatchRunStatus { Running, Completed, Canceled, SaveFailed, Failed }

    public sealed class BatchMatchRequest
    {
        private readonly MatchLaunchConfig config;
        public uint MaxTicks { get; }
        public int MatchCount { get; }
        public BatchSeedStrategy SeedStrategy { get; }
        public BatchMapStrategy MapStrategy { get; }

        public BatchMatchRequest(MatchLaunchConfig config, int matchCount,
            BatchSeedStrategy seedStrategy = BatchSeedStrategy.Incrementing, BatchMapStrategy mapStrategy = BatchMapStrategy.Fixed,
            uint maxTicks = 0)
        {
            this.config = (config ?? throw new ArgumentNullException(nameof(config))).Clone();
            if (!this.config.Validate(out string error)) throw new ArgumentException(error, nameof(config));
            if (matchCount <= 0) throw new ArgumentOutOfRangeException(nameof(matchCount), "Enter a positive match count.");
            if (!Enum.IsDefined(typeof(BatchSeedStrategy), seedStrategy)) throw new ArgumentOutOfRangeException(nameof(seedStrategy));
            if (!Enum.IsDefined(typeof(BatchMapStrategy), mapStrategy)) throw new ArgumentOutOfRangeException(nameof(mapStrategy));
            MaxTicks = maxTicks;
            MatchCount = matchCount;
            SeedStrategy = seedStrategy;
            MapStrategy = mapStrategy;
        }

        public MatchLaunchConfig ConfigFor(int ordinal)
        {
            if (ordinal < 0 || ordinal >= MatchCount) throw new ArgumentOutOfRangeException(nameof(ordinal));
            var next = config.Clone();
            if (SeedStrategy == BatchSeedStrategy.Incrementing)
                next.Seed = unchecked(next.Seed + (uint)ordinal);
            if (MapStrategy == BatchMapStrategy.CyclePresets)
                next.MapPreset = (MapPreset)(((int)next.MapPreset + ordinal % 3) % 3);
            return next;
        }
    }

    public sealed class BatchMatchRunner : IDisposable
    {
        private readonly BatchMatchRequest request;
        private readonly UnitCatalogAsset catalog;
        private World world;
        private Entity match, mapEntity, catalogEntity;
        private BlobAssetReference<MapBlueprintBlob> mapBlob;
        private BlobAssetReference<UnitCatalogBlob> catalogBlob;
        private MatchSetup setup;
        private MatchLaunchConfig config;
        private SystemHandle topology, economy, combat;
        private StrategicAiSystem ai;
        private DoctrineOutcomeSystem outcomes;
        private BatchMatchRecord pending;
        private BatchMacroObserver observer;
        private BatchResources resources;
        private FirstOrderExperiment experiment;
        private FirstOrderPolicy branch;

        public AtlasFirstOrders FirstOrders { get; private set; }
        public string JsonPath { get; }
        public BatchMatchLedger Ledger { get; } = new();
        public int Completed => Ledger.Records.Count;
        public int Target => request.MatchCount;
        public uint CurrentTick { get; private set; }
        public BatchRunStatus Status { get; private set; } = BatchRunStatus.Running;
        public Exception Error { get; private set; }
        public (int Completed, int Target, int CurrentOrdinal, uint CurrentTick, BatchRunStatus Status) Progress =>
            (Completed, Target, Completed, CurrentTick, Status);

        private BatchMatchRunner(BatchMatchRequest request, string jsonPath, UnitCatalogAsset catalog)
        {
            this.request = request ?? throw new ArgumentNullException(nameof(request));
            JsonPath = Path.GetFullPath(jsonPath);
            if (File.Exists(JsonPath)) throw new IOException($"A batch ledger already exists at {JsonPath}.");
            this.catalog = catalog;
        }

        public static BatchMatchRunner Start(BatchMatchRequest request, string jsonPath, UnitCatalogAsset catalog = null) =>
            new(request, jsonPath, catalog);

        public static BatchMatchRunner Start(FirstOrderExperiment experiment, FirstOrderPolicy policy,
            string jsonPath, UnitCatalogAsset catalog)
        {
            if (experiment == null) throw new ArgumentNullException(nameof(experiment));
            if (catalog == null) throw new ArgumentNullException(nameof(catalog));
            var request = new BatchMatchRequest(experiment.CreateLaunch(policy), 1);
            return new BatchMatchRunner(request, jsonPath, catalog) { experiment = experiment, branch = policy };
        }

#if UNITY_EDITOR
        // Read-only verification hooks. Observe Tick 0 and the last tick before world disposal.
        public bool DisableObserverForProfile { get; set; }
        public event Action TickStarting;
        public event Action<EntityManager, Entity> MatchStarted;
        public event Action<EntityManager, Entity> TickCompleted;
#endif

        public void Advance(int maxTicks)
        {
            if (maxTicks <= 0) throw new ArgumentOutOfRangeException(nameof(maxTicks));
            if (Status != BatchRunStatus.Running) return;
            try
            {
                if (world == null) StartMatch();
                var manager = world.EntityManager;
                for (int i = 0; i < maxTicks; i++)
                {
#if UNITY_EDITOR
                    TickStarting?.Invoke();
#endif
                    world.SetTime(new TimeData((CurrentTick + 1d) / MatchState.TickRate, 1f / MatchState.TickRate));
                    topology.Update(world.Unmanaged);
#if UNITY_EDITOR
                    using (HeadlessDiagnostics.Measure(ManagedStage.AiUpdate))
#endif
                    ai.Update();
                    economy.Update(world.Unmanaged);
                    combat.Update(world.Unmanaged);
                    outcomes.Update();
                    var state = manager.GetComponentData<MatchState>(match);
                    CurrentTick = state.Tick;
                    bool timedOut = !state.Finished && request.MaxTicks > 0 && CurrentTick >= request.MaxTicks;
#if UNITY_EDITOR
                    if (observer != null)
                        using (HeadlessDiagnostics.Measure(ManagedStage.Observer))
#endif
                    observer.Sample(manager, match, CurrentTick, state.Finished || timedOut);
#if UNITY_EDITOR
                    TickCompleted?.Invoke(manager, match);
#endif
                    if (!state.Finished && !timedOut)
                    {
                        if (CurrentTick % 128 == 0) resources.Peak.Include(MemorySample.Read());
                        continue;
                    }
                    resources.Flow = manager.GetComponentData<FlowFieldMetrics>(match);
                    resources.FlowHitRate = resources.Flow.HitRate;
                    resources.End = MemorySample.Read();
                    resources.Peak.Include(resources.End);

                    pending = Capture(manager, state, timedOut);
                    ReleaseMatch();
                    resources.Released(CurrentTick);
                    pending.Resources = resources;
                    CommitPending();
                    return;
                }
            }
            catch (Exception error)
            {
                ReleaseMatch();
                Error = error;
                Status = BatchRunStatus.Failed;
            }
        }

        public void RetrySave()
        {
            if (Status == BatchRunStatus.SaveFailed) CommitPending();
        }

        private void CommitPending()
        {
            try
            {
                Ledger.Commit(JsonPath, pending);
                pending = null;
                Error = null;
                CurrentTick = 0;
                Status = Completed == Target ? BatchRunStatus.Completed : BatchRunStatus.Running;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Error = error;
                Status = BatchRunStatus.SaveFailed;
            }
        }

        private void StartMatch()
        {
            resources = new BatchResources();
            config = request.ConfigFor(Completed);
            var map = config.BuildMap();
            world = new World("RTS Batch Match");
            var manager = world.EntityManager;
            SpectatorMatchRuntime.InstallMap(manager, map, ref mapBlob, ref mapEntity);
            SpectatorMatchRuntime.InstallCatalog(manager, catalog, ref catalogBlob, ref catalogEntity);
            setup = config.BuildMatchSetup(map, catalogBlob);
            SpectatorMatchRuntime.Start(manager, setup, config, ref match);
            FirstOrders = experiment?.Attach(manager, match, branch);
            topology = world.CreateSystem(typeof(LatticeTopologySystem));
            ai = world.GetOrCreateSystemManaged<StrategicAiSystem>();
            economy = world.CreateSystem(typeof(EconomySystem));
            combat = world.CreateSystem(typeof(LandCombatSystem));
            outcomes = world.GetOrCreateSystemManaged<DoctrineOutcomeSystem>();
            manager.AddComponentData(match, new FlowFieldMetrics());
#if UNITY_EDITOR
            if (!DisableObserverForProfile)
#endif
            observer = new BatchMacroObserver(manager, setup, mapBlob.Value.Size, mapBlob.Value.CellSize, catalogBlob);
            resources.Ready();
#if UNITY_EDITOR
            MatchStarted?.Invoke(manager, match);
#endif
        }

        private BatchMatchRecord Capture(EntityManager manager, MatchState state, bool timedOut)
        {
            var seats = manager.GetBuffer<SeatState>(match, true);
            var ledgers = manager.GetBuffer<SeatLedger>(match, true);
            var economies = manager.GetBuffer<SeatEconomy>(match, true);
            var policy = manager.HasComponent<AtlasProfilePolicy>(match)
                ? manager.GetComponentData<AtlasProfilePolicy>(match)
                : new AtlasProfilePolicy { DefaultMode = config.AtlasProfileMode, SeatModeOverrides = config.SeatProfileOverrides };
            var rows = new BatchSeatRecord[setup.Seats.Length];
            var slots = new int[2];
            for (int i = 0; i < rows.Length; i++)
            {
                var start = setup.Seats[i];
                int index = 0;
                while (seats[index].SeatIndex != start.SeatIndex) index++;
                var seat = seats[index];
                index = 0;
                while (ledgers[index].SeatIndex != start.SeatIndex) index++;
                var ledger = ledgers[index];
                index = 0;
                while (economies[index].SeatIndex != start.SeatIndex) index++;
                var eco = economies[index];
                rows[i] = new BatchSeatRecord
                {
                    SeatIndex = seat.SeatIndex, TeamIndex = seat.TeamIndex, Faction = seat.Faction,
                    SpawnSide = start.TeamIndex, SpawnSlot = slots[start.TeamIndex]++,
                    SpawnAnchorX = start.Anchor.x, SpawnAnchorZ = start.Anchor.y,
                    Macro = observer?.Capture(config.Seed, seat, policy, ledger) ?? default,
                    Won = !timedOut && seat.TeamIndex == state.WinningTeam, Eliminated = seat.LiveCores == 0,
                    EliminationTick = seat.EliminationTick, LiveCoresRemaining = seat.LiveCores,
                    UnitsBuilt = ledger.UnitsBuilt,
                    UnitsLost = ledger.Lost, UnitsKilled = ledger.Killed, TotalDamageDealt = ledger.TotalDamageDealt,
                    MassKilled = ledger.MassKilled, MassLost = ledger.MassLost, TotalMassAcquired = eco.TotalMassAcquired,
                    TotalMassReclaimed = eco.TotalMassReclaimed, TotalMassLoss = eco.TotalMassRetoolAndOverflowLoss,
                    TotalEnergyGenerated = eco.TotalEnergyGenerated, ShieldDamageIntercepted = eco.ShieldDamageIntercepted
                };
            }

            var preset = MapPresetSpec.For(config.MapPreset);
            var release = MapPresetSpec.ReleaseFor(config.MapPreset, mapBlob.Value.HeightField.IsCreated);
            return new BatchMatchRecord
            {
                RulesetVersion = release.RulesetVersion, MapVersion = release.MapVersion,
                BaselineTeacherVersion = release.BaselineTeacherVersion,
                AtlasOpening = manager.HasComponent<AtlasOpeningPolicy>(match)
                    ? manager.GetComponentData<AtlasOpeningPolicy>(match).Version : AtlasOpeningVersion.LegacyC0,
                Ordinal = Completed, Scenario = config.ScenarioName, SeatsPerTeam = config.SeatsPerTeam,
                MapPreset = config.MapPreset, MapId = preset.DisplayName,
                LaunchSeed = config.Seed, EffectiveMapSeed = config.Seed ^ preset.SeedSalt,
                TimedOut = timedOut, WinningTeam = timedOut ? -1 : state.WinningTeam,
                DurationTicks = state.Tick, DurationSeconds = state.MatchElapsedSeconds, Seats = rows
            };
        }

        private void ReleaseMatch()
        {
            try
            {
                if (world != null && world.IsCreated)
                {
                    world.EntityManager.CompleteAllTrackedJobs();
                    world.Dispose();
                }
            }
            finally
            {
                observer = null;
                world = null;
                ai = null;
                outcomes = null;
                setup = null;
                if (mapBlob.IsCreated) mapBlob.Dispose();
                if (catalogBlob.IsCreated) catalogBlob.Dispose();
                mapBlob = default;
                catalogBlob = default;
            }
        }

        public void Dispose()
        {
            ReleaseMatch();
            pending = null;
            if (Status == BatchRunStatus.Running || Status == BatchRunStatus.SaveFailed)
                Status = BatchRunStatus.Canceled;
        }
    }
}

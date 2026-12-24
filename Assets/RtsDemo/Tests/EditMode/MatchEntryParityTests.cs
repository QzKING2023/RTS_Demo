using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    [DisableAutoCreation, UpdateInGroup(typeof(FixedStepSimulationSystemGroup)), UpdateAfter(typeof(DoctrineOutcomeSystem))]
    internal partial class TickDigestRecorder : SystemBase
    {
        public Entity Match;
        public List<TickDigest> Trace;

        protected override void OnUpdate()
        {
            uint tick = EntityManager.GetComponentData<MatchState>(Match).Tick;
            // A catch-up frame can contain another update after assassination.
            if (tick > Trace.Count) Trace.Add(TickDigest.Capture(EntityManager,Match));
        }
    }

    // EditMode 复用观战入口的对局生命周期，只省略相机和渲染资源。
    internal sealed class SpectatorEntryFixture : IDisposable
    {
        readonly World world=new World("Spectator entry parity");
        readonly FixedStepSimulationSystemGroup group;
        readonly SpectatorMatchRuntime runtime;
        public Entity Match => runtime.Match;
        public MatchLaunchConfig CurrentConfig => runtime.CurrentConfig;
        public EntityManager Manager=>world.EntityManager;
        public MatchState State=>Manager.GetComponentData<MatchState>(Match);

        public SpectatorEntryFixture(MatchLaunchConfig config, UnitCatalogAsset catalog = null)
        {
            try
            {
                runtime = new SpectatorMatchRuntime(world, catalog);
                runtime.Launch(config);
                group=world.GetOrCreateSystemManaged<FixedStepSimulationSystemGroup>();
                group.RateManager=null;
                group.AddSystemToUpdateList(world.CreateSystem(typeof(LatticeTopologySystem)));
                group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<StrategicAiSystem>());
                group.AddSystemToUpdateList(world.CreateSystem(typeof(EconomySystem)));
                group.AddSystemToUpdateList(world.CreateSystem(typeof(LandCombatSystem)));
                group.AddSystemToUpdateList(world.GetOrCreateSystemManaged<DoctrineOutcomeSystem>());
                group.SortSystems();
            }
            catch { Dispose(); throw; }
        }

        public bool TryRematch(Entity reviewed)
        {
            // MatchSpawner 会给现有的固定步长组设置步长，随后仍由 Step 手动推进。
            group.RateManager = new RateUtils.FixedRateCatchUpManager(1f / MatchState.TickRate);
            try { return runtime.TryRematch(reviewed); }
            finally { group.RateManager = null; }
        }

        public void Replay(int speed, List<TickDigest> trace)
        {
            var playback = new SpectatorPlaybackState { Speed = speed };
            var recorder = world.GetOrCreateSystemManaged<TickDigestRecorder>();
            recorder.Trace = trace;
            recorder.Match = Match;
            group.AddSystemToUpdateList(recorder);
            group.SortSystems();
            group.RateManager = new RateUtils.FixedRateCatchUpManager(1f / MatchState.TickRate);
            float delta = playback.EffectiveTimeScale / 60f;
            for (int frame = 0; frame < 72000 && !State.Finished; frame++)
            {
                world.SetTime(new TimeData(frame * (double)delta, delta));
                group.Update();
            }
        }

        public void Step()
        {
            uint tick=State.Tick+1;
            world.SetTime(new TimeData(tick/(double)MatchState.TickRate,1f/MatchState.TickRate));
            group.Update();
            Assert.That(State.Tick,Is.EqualTo(tick));
        }

        public void AssertAssassination()
        {
            var state=State;
            Assert.That(state.Finished,Is.True,$"Match did not finish by tick {state.Tick}.");
            Assert.That(state.WinningTeam,Is.InRange(0,1));
            var seats=Manager.GetBuffer<SeatState>(Match).AsNativeArray().ToArray();
            Assert.That(seats.Any(s=>s.TeamIndex==state.WinningTeam && s.LiveCores>0),Is.True);
            Assert.That(seats.Where(s=>s.TeamIndex!=state.WinningTeam).All(s=>s.LiveCores==0 && s.EliminationTick>0),Is.True);
        }

        public void Dispose()
        {
            runtime?.Dispose();
            world.Dispose();
        }
    }

    public class MatchEntryParityTests
    {
        [Test]
        public void DaylightIsFixedAtLaunchAndNeverChangesTheTickDigest()
        {
            var draft = MatchLaunchConfig.CreateAtlasMatch(1, 73);
            Assert.That(draft.SelectedDaylight, Is.EqualTo(Daylight.Dawn));
            var key = new UnityEngine.GameObject("Daylight test");
            try
            {
                var light = key.AddComponent<UnityEngine.Light>();
                light.type = UnityEngine.LightType.Directional;
                float original = light.intensity;
                var strengths = new HashSet<float>();
                foreach (var choice in new[] { Daylight.Dawn, Daylight.Noon, Daylight.Afternoon,
                                               Daylight.Dusk, Daylight.Night })
                {
                    using (new SpectatorDaylight(light, choice)) strengths.Add(light.intensity);
                    Assert.That(light.intensity, Is.EqualTo(original).Within(.001f));
                }
                Assert.That(strengths.Count, Is.EqualTo(5));
                Assert.That(SpectatorDaylight.LampBoost(false, true, 1), Is.Zero);
                var unit = SpectatorDaylight.LampBoost(true, false, 0);
                var building = SpectatorDaylight.LampBoost(true, true, 0);
                Assert.That(building, Is.GreaterThan(unit));
                Assert.That(SpectatorDaylight.LampBoost(true, false, 1), Is.GreaterThan(building));

                List<TickDigest> Run(Daylight choice)
                {
                    draft.DaylightOverride = choice;
                    using var world = new SpectatorEntryFixture(draft);
                    draft.DaylightOverride = Daylight.Dusk;
                    Assert.That(world.CurrentConfig.SelectedDaylight, Is.EqualTo(choice));
                    using var lighting = new SpectatorDaylight(light, world.CurrentConfig.SelectedDaylight);
                    var trace = new List<TickDigest>();
                    for (int i = 0; i < 16; ++i)
                    {
                        world.Step();
                        trace.Add(TickDigest.Capture(world.Manager, world.Match));
                    }
                    return trace;
                }
                Assert.That(TickDigest.FirstDifference(Run(Daylight.Noon), Run(Daylight.Night)), Is.Null);
            }
            finally { UnityEngine.Object.DestroyImmediate(key); }
        }

        [Test]
        public void SettledSpectatorRestartsOriginalAtlasMatchInSameWorld()
        {
            var draft = MatchLaunchConfig.CreateAtlasMatch(1, 17);
            draft.SetSeatTeam(0, 1);
            draft.SetSeatTeam(4, 0);
            draft.Elevations = new MapElevations(-12, -4, 3, 4, 6);
            var originalSeats = (SeatLaunchSpec[])draft.Seats.Clone();
            using var game = new SpectatorEntryFixture(draft);
            var manager = game.Manager;
            var oldMatch = game.Match;
            var publicMines = draft.BuildMap().MassDeposits.ToArray();
            using var units = manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity));
            using var originals = units.ToEntityArray(Allocator.Temp);
            Assert.That(game.TryRematch(oldMatch), Is.False, "尚未结算时不能重开。");

            // 先让甲队实际收到敌方核心的光学情报，再用受控战损触发仿真的胜负结算。
            var cores = originals.ToArray().Where(e => manager.GetComponentData<UnitIdentity>(e).IsCommandCore).ToArray();
            var core = cores.Single(e => manager.GetComponentData<UnitSeatTeam>(e).TeamIndex == 1);
            var survivor = cores.Single(e => manager.GetComponentData<UnitSeatTeam>(e).TeamIndex == 0);
            manager.SetComponentData(core, new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = manager.GetComponentData<UnitPose>(core).Position }
            });
            AtlasTacticalTrace.Attach(manager, oldMatch);
            game.Step();
            Assert.That(manager.GetBuffer<AtlasTacticalObservation>(oldMatch).Length, Is.Positive);
            manager.SetComponentData(core, new Health());
            game.Step();
            game.AssertAssassination();
            Assert.That(game.State.WinningTeam, Is.Zero);
            uint producer = manager.GetComponentData<SimId>(survivor).Value;
            manager.GetBuffer<WorkOrder>(oldMatch).Add(new WorkOrder
            {
                Id = 900, ExitBlocked = true, SeatIndex = 4, ProducerId = producer, Kind = WorkKind.Production, UnitId = 106
            });
            manager.GetBuffer<AtlasRelocationCommand>(oldMatch).Add(new AtlasRelocationCommand
            {
                SeatIndex = 4, BuildingId = producer, Action = AtlasFlightAction.TakeOff
            });
            manager.GetBuffer<SeatEconomy>(oldMatch).ElementAt(1).MassStored = 1;

            // 草稿和对外发布的开局信息都可以被调用方修改。
            draft.SetSeatsPerTeam(2);
            draft.Seed = 73;
            var published = game.CurrentConfig;
            published.MapPreset = MapPreset.SplitBasin;
            published.SetSeatFaction(4, Faction.Lattice);
            published.Elevations = MapElevations.Default;
            Assert.That(game.TryRematch(oldMatch), Is.True);
            var match = game.Match;
            Assert.That(game.TryRematch(oldMatch), Is.False, "同一份结算不能重复触发。");
            Assert.That(game.Match, Is.EqualTo(match));
            Assert.That(manager.Exists(oldMatch), Is.False);
            foreach (var entity in originals) Assert.That(manager.Exists(entity), Is.False);

            var launch = game.CurrentConfig;
            CollectionAssert.AreEqual(originalSeats, launch.Seats);
            Assert.That(launch.MapPreset, Is.EqualTo(MapPreset.CanisFjord));
            Assert.That(launch.Seed, Is.EqualTo(17));
            Assert.That(launch.Elevations.SeabedY, Is.EqualTo(-12));
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            Assert.That(maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value.Elevations.SeabedY, Is.EqualTo(-12));
            var reopened = new List<Unity.Mathematics.int2>();
            var blueprint = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            IntelQuery.CollectDeposits(ref blueprint.Value, reopened);
            CollectionAssert.AreEqual(publicMines, reopened);
            Assert.That(manager.HasComponent<LargeMatchMacroConfig>(match), Is.False);
            Assert.That(manager.GetComponentData<AtlasOpeningPolicy>(match).Version, Is.EqualTo(AtlasOpeningVersion.Encounters));
            CollectionAssert.AreEqual(new byte[] { 0, 4 }, manager.GetBuffer<AiControlledSeat>(match)
                .AsNativeArray().ToArray().Select(s => s.SeatIndex));
            Assert.That(game.State.Seed, Is.EqualTo(17));
            Assert.That(manager.GetComponentData<StrategicAiSeed>(match).Value, Is.EqualTo(17));
            Assert.That(game.State.Tick, Is.Zero);
            Assert.That(game.State.Finished, Is.False);
            Assert.That(game.State.WinningTeam, Is.EqualTo(-1));
            Assert.That(manager.GetBuffer<WorkOrder>(match).Length, Is.Zero);
            Assert.That(manager.GetBuffer<AtlasRelocationCommand>(match).Length, Is.Zero);
            Assert.That(manager.GetBuffer<AiDoctrineEvent>(match).Length, Is.Zero);
            foreach (var seat in manager.GetBuffer<SeatEconomy>(match))
            {
                Assert.That(seat.MassStored, Is.EqualTo(210));
                Assert.That(seat.EnergyStored, Is.EqualTo(720));
                Assert.That(seat.TotalMassGenerated, Is.Zero);
            }
            using var fresh = units.ToEntityArray(Allocator.Temp);
            CollectionAssert.AreEquivalent(new ushort[] { 175, 106, 175, 106 },
                fresh.ToArray().Select(e => manager.GetComponentData<UnitIdentity>(e).UnitId));
            foreach (var entity in fresh)
            {
                var owner = manager.GetComponentData<UnitSeatTeam>(entity);
                Assert.That(owner.TeamIndex, Is.EqualTo(originalSeats[owner.SeatIndex].TeamIndex));
                Assert.That(manager.GetComponentData<LandOrder>(entity).HasGoal, Is.False);
                Assert.That(manager.GetComponentData<TeamIntel>(entity).ForTeam(1 - owner.TeamIndex).Mask, Is.EqualTo(IntelMask.None));
            }
            AtlasTacticalTrace.Attach(manager, match);
            game.Step();
            Assert.That(manager.GetBuffer<AtlasTacticalObservation>(match).Length, Is.Zero, "新局不能追查上局的敌情。");
        }

        // 天狼星峡湾西岸。工程兵距离首矿两格，只有这处矿点能立即施工。
        // 普通开局还没有母厂和战车，三次首轮决策都补入相同的通用母厂和 T1 轻型坦克。
        static (Entity worker, Entity tank, Entity enemyCore, Entity obstacle) PrepareMiningTurn(
            SpectatorEntryFixture game, bool obstruct)
        {
            var manager = game.Manager;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            using var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(SimId));
            using var entities = query.ToEntityArray(Allocator.Temp);
            var initial = entities.ToArray();
            Entity Find(byte seat, ushort id) => initial.Single(e =>
                manager.GetComponentData<UnitSeatTeam>(e).SeatIndex == seat &&
                manager.GetComponentData<UnitIdentity>(e).UnitId == id);
            var worker = Find(0, 106);
            var enemyCore = Find(4, 175);
            var state = game.State;
            float2 Center(int x, int y) => (new float2(x, y) + .5f) * map.Value.CellSize;
            var pose = manager.GetComponentData<UnitPose>(worker);
            pose.Position = Center(11, 20);
            manager.SetComponentData(worker, pose);

            Entity Add(ushort id, Entity owner, float2 position)
            {
                Assert.That(catalog.Value.TryGetById(id, out var def), Is.True);
                var site = UnitPlacement.At(ref map.Value, def, position);
                Assert.That(site.Allowed, Is.True);
                var entity = manager.Instantiate(worker);
                manager.SetComponentData(entity, new SimId { Value = ++state.NextSimId });
                manager.SetComponentData(entity, manager.GetComponentData<UnitSeatTeam>(owner));
                manager.SetComponentData(entity, def.Identity);
                manager.SetComponentData(entity, new UnitPose { Position = site.Center.xz, Elevation = site.Center.y });
                manager.SetComponentData(entity, new Health { Current = def.Combat.MaxHealth });
                if (def.Identity.IsStructure)
                    manager.AddComponentData(entity, new AtlasBuilding
                    {
                        Mass = def.Combat.MassCost, Energy = def.Combat.EnergyCost, Work = def.Combat.BuildTime,
                        InitialModule = def.Identity.IsUniversalFactory ? FactoryModuleKind.Land : FactoryModuleKind.None
                    });
                if (def.Identity.IsUniversalFactory)
                    manager.AddComponentData(entity, new UniversalFactoryState
                        { BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land });
                if (def.Economy.BuildPower == 0) manager.RemoveComponent<WorkAssignment>(entity);
                return entity;
            }

            Add(108, worker, Center(18, 38));
            var tank = Add(111, worker, Center(10, 45));
            var obstacle = obstruct ? Add(107, enemyCore, Center(11, 22)) : Entity.Null;
            manager.SetComponentData(game.Match, state);
            game.Step();
            Assert.That(game.State.Tick, Is.EqualTo(1));
            return (worker, tank, enemyCore, obstacle);
        }

        static WorkOrder FirstMine(SpectatorEntryFixture game) => game.Manager.GetBuffer<WorkOrder>(game.Match)
            .AsNativeArray().ToArray().Single(o => o.SeatIndex == 0 && o.Kind == WorkKind.Construction && o.UnitId == 107);

        static (WorkOrder mine, WorkOrder production, uint tankId, LandOrder search) ReadOpening(SpectatorEntryFixture game)
        {
            var turn = PrepareMiningTurn(game, false);
            var mine = FirstMine(game);
            Assert.That(mine.Position, Is.EqualTo(new float2(46, 90)));
            Assert.That(mine.HasInvestment, Is.True);
            var production = game.Manager.GetBuffer<WorkOrder>(game.Match).AsNativeArray().ToArray()
                .Single(o => o.SeatIndex == 0 && o.Kind == WorkKind.Production);
            Assert.That(production.UnitId, Is.EqualTo(111));
            Assert.That(production.Status, Is.EqualTo(WorkStatus.Active));
            var tankId = game.Manager.GetComponentData<SimId>(turn.tank).Value;
            var search = game.Manager.GetComponentData<LandOrder>(turn.tank);
            Assert.That(search.HasGoal, Is.True);
            Assert.That(game.Manager.GetBuffer<AiDoctrineEvent>(game.Match).AsNativeArray().ToArray().Any(e =>
                e.ActorSimId == tankId && e.EventKind == AiEventKind.ObjectiveAssigned &&
                e.Objective == AiObjectiveKind.Scout && e.TargetCell.Equals(search.GoalCell)), Is.True);
            return (mine, production, tankId, search);
        }

        [Test]
        public void RematchAfterBlockedMineRepeatsFreshMiningProductionAndSearch()
        {
            var config = MatchLaunchConfig.CreateAtlasMatch(1, 17);
            using var fresh = new SpectatorEntryFixture(config);
            var expected = ReadOpening(fresh);
            using var game = new SpectatorEntryFixture(config);
            var turn = PrepareMiningTurn(game, true);
            var blocked = FirstMine(game);
            Assert.That(blocked.Position, Is.EqualTo(expected.mine.Position));
            Assert.That(blocked.ExitBlocked, Is.True);
            Assert.That(blocked.HasInvestment, Is.False);

            // 下一轮决策前移除对方提取器。此时原址可用，只有上一轮施工失败的记录会让工程兵绕开它。
            while (game.State.Tick < 15) game.Step();
            var manager = game.Manager;
            manager.DestroyEntity(turn.obstacle);
            manager.SetComponentData(turn.enemyCore, new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical,
                    Position = manager.GetComponentData<UnitPose>(turn.enemyCore).Position }
            });
            game.Step();
            Assert.That(FirstMine(game).Status, Is.EqualTo(WorkStatus.Canceled));
            var diversion = manager.GetComponentData<LandOrder>(turn.worker);
            Assert.That(diversion.HasGoal, Is.True);
            Assert.That(diversion.GoalCell, Is.Not.EqualTo(new int2(11, 20)));
            var workerId = manager.GetComponentData<SimId>(turn.worker).Value;
            Assert.That(manager.GetBuffer<AiDoctrineEvent>(game.Match).AsNativeArray().ToArray().Any(e =>
                e.Tick == game.State.Tick && e.ActorSimId == workerId && e.EventKind == AiEventKind.ObjectiveAssigned &&
                e.Objective == AiObjectiveKind.Contest && e.TargetCell.Equals(diversion.GoalCell)), Is.True);
            var assault = manager.GetComponentData<LandOrder>(turn.tank);
            Assert.That(assault.FocusVisibleCore, Is.True);
            Assert.That(assault.GoalCell, Is.Not.EqualTo(expected.search.GoalCell));

            manager.SetComponentData(turn.enemyCore, new Health());
            game.Step();
            game.AssertAssassination();
            Assert.That(game.TryRematch(game.Match), Is.True);
            CollectionAssert.AreEqual(fresh.CurrentConfig.Seats, game.CurrentConfig.Seats);
            Assert.That(game.CurrentConfig.MapPreset, Is.EqualTo(fresh.CurrentConfig.MapPreset));
            Assert.That(game.State.Seed, Is.EqualTo(fresh.State.Seed));
            var restarted = ReadOpening(game);
            Assert.That(restarted.mine, Is.EqualTo(expected.mine));
            Assert.That(restarted.production, Is.EqualTo(expected.production));
            Assert.That(restarted.tankId, Is.EqualTo(expected.tankId));
            Assert.That(restarted.search, Is.EqualTo(expected.search));
        }

        internal sealed class Evidence
        {
            readonly HashSet<byte> harvested=new();
            readonly HashSet<ushort> products=new();
            readonly HashSet<Faction> combat=new();
            readonly HashSet<AiEventKind> events=new();
            int read;

            public void Observe(EntityManager manager,Entity match,uint tick)
            {
                if(tick<=1800)
                    foreach(var row in manager.GetBuffer<SeatEconomy>(match,true))
                        if(row.TotalMassGenerated>0) harvested.Add(row.SeatIndex);
                var log=manager.GetBuffer<AiDoctrineEvent>(match,true);
                while(read<log.Length) events.Add(log[read++].EventKind);
                using var query=manager.CreateEntityQuery(ComponentType.ReadOnly<UnitIdentity>());
                using var identities=query.ToComponentDataArray<UnitIdentity>(Allocator.Temp);
                using var definitions=manager.CreateEntityQuery(ComponentType.ReadOnly<UnitCatalogSingleton>());
                var catalog=definitions.GetSingleton<UnitCatalogSingleton>().Catalog;
                foreach(var id in identities)
                {
                    if (!products.Add(id.UnitId) || id.IsCommandCore || id.IsStructure) continue;
                    var definition=catalog.Value.GetByIndex(id.CatalogIndex);
                    if (definition.Weapon.Mode != WeaponMode.None || id.Role == TacticalRole.ReconSensor)
                        combat.Add(id.Faction);
                }
            }

            public void Verify(MatchLaunchConfig config)
            {
                var seats=config.Seats.Where(s=>s.Enabled).ToArray();
                CollectionAssert.AreEquivalent(seats.Select(s=>s.SeatIndex).ToArray(),harvested.ToArray(),
                    "Every seat must start harvesting within the first simulation minute.");
                if(seats.Any(s=>s.Faction==Faction.Atlas))
                {
                    Assert.That(products.Contains(108) && events.Contains(AiEventKind.FactoryRetooled),Is.True,"Atlas factory retool");
                    Assert.That(combat.Contains(Faction.Atlas),Is.True,"Atlas combat production");
                }
                if(seats.Any(s=>s.Faction==Faction.Lattice))
                {
                    if(config.ScenarioName==nameof(ScenarioKind.Scale4v4))
                        Assert.That(products.Contains(208) && products.Contains(213) && products.Contains(211),Is.True,"Lattice gate, relay and deployed sub-core");
                    else
                    {
                        // Ordinary Lattice seats need a working gate. Reaching beyond
                        // the anchor is exercised by DepositExpansionTests with a known mine.
                        Assert.That(products.Contains(208) && combat.Contains(Faction.Lattice),
                            Is.True,"Lattice gate and completed combat unit");
                    }
                }
                if(seats.Any(s=>s.Faction==Faction.Amalgam))
                {
                    if(config.ScenarioName==nameof(ScenarioKind.Scale4v4))
                        Assert.That(products.Contains(307) && events.Contains(AiEventKind.MotherMassFission),Is.True,"Amalgam cyst and mother split");
                    else
                        Assert.That(products.Contains(307) && combat.Contains(Faction.Amalgam),Is.True,"Amalgam cyst and combat fission");
                }
            }
        }

        internal static void AssertBatchParity(MatchLaunchConfig config, SpectatorEntryFixture game, Evidence spectator)
        {
            var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
            try
            {
                using var batch=BatchMatchRunner.Start(new BatchMatchRequest(config,1),path);
                var evidence=new Evidence();
                // Observe the final tick as well, before the batch world is released.
                batch.TickCompleted+=(manager,match)=>
                {
                    var state=manager.GetComponentData<MatchState>(match);
                    if(state.Tick%30==0 || state.Finished) evidence.Observe(manager,match,state.Tick);
                };
                batch.Advance(36000);
                Assert.That(batch.Status,Is.EqualTo(BatchRunStatus.Completed),batch.Error?.ToString());
                var record=batch.Ledger.Records.Single();
                Assert.That(record.Scenario,Is.EqualTo(config.ScenarioName));
                Assert.That(record.WinningTeam,Is.EqualTo(game.State.WinningTeam));
                Assert.That(record.DurationTicks,Is.EqualTo(game.State.Tick));
                Assert.That(record.Seats.Where(s=>!s.Won).All(s=>s.Eliminated && s.LiveCoresRemaining==0 && s.EliminationTick>0),Is.True);
                spectator.Verify(config);
                evidence.Verify(config);
            }
            finally { if(File.Exists(path)) File.Delete(path); }
        }

        [Test]
        public void OpeningEvidenceRecognizesRenumberedLatticeCombatProducts()
        {
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42);
            config.SetSeatFaction(0, Faction.Lattice);
            config.SetSeatFaction(4, Faction.Lattice);
            var catalog = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                foreach (var def in catalog.Definitions)
                    if (def.Faction == Faction.Lattice && !def.Chassis.IsStructure &&
                        (def.Weapon.Mode != WeaponMode.None || def.Role == TacticalRole.ReconSensor))
                        def.UnitId += 200;
                using var game = new SpectatorEntryFixture(config, catalog);
                var evidence = new Evidence();
                while (!game.State.Finished && game.State.Tick < 750)
                {
                    game.Step();
                    if (game.State.Tick % 30 == 0) evidence.Observe(game.Manager, game.Match, game.State.Tick);
                }
                evidence.Verify(config);
            }
            finally { UnitVisualTestWorld.DestroyCatalog(catalog); }
        }

        [Timeout(360000)]
        [TestCase(1,0)] [TestCase(1,1)] [TestCase(1,2)]
        [TestCase(2,0)] [TestCase(3,0)]
        public void BothEntriesHarvestExpandAndResolveTheSameAssassination(int size,int rotation)
        {
            var config=MatchLaunchConfig.CreateDefault(size,MapPreset.TwinStraits,42);
            if(size<=2)
                foreach(var s in config.Seats.Where(s=>s.Enabled).ToArray())
                    config.SetSeatFaction(s.SeatIndex,(Faction)((rotation+s.SeatIndex%4+s.TeamIndex)%3));
            var spectator=new Evidence();
            using var game=new SpectatorEntryFixture(config);
            while(!game.State.Finished && game.State.Tick<36000)
            {
                game.Step();
                if(game.State.Tick%30==0 || game.State.Finished)
                    spectator.Observe(game.Manager,game.Match,game.State.Tick);
            }
            game.AssertAssassination();
            AssertBatchParity(config,game,spectator);
            TestContext.WriteLine($"Twin Straits 42, {size}v{size} rotation {rotation} matched at Tick {game.State.Tick}, winner {game.State.WinningTeam}.");
        }
    }
}

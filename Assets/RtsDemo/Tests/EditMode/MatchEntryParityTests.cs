using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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

    // EditMode cannot launch the MonoBehaviour. Bind the same internal runtime entry methods
    // called by SpectatorBootstrap, without changing the runtime assembly's public surface.
    internal sealed class SpectatorEntryFixture : IDisposable
    {
        delegate void InstallMap(EntityManager manager,MapBlueprint map,ref BlobAssetReference<MapBlueprintBlob> blob,ref Entity entity);
        delegate void InstallCatalog(EntityManager manager,UnitCatalogAsset catalog,ref BlobAssetReference<UnitCatalogBlob> blob,ref Entity entity);
        delegate void StartMatch(EntityManager manager,MatchSetup setup,MatchLaunchConfig config,ref Entity match);
        static T Bind<T>(string method) where T:Delegate =>
            (T)typeof(SpectatorBootstrap).Assembly.GetType("RtsDemo.Presentation.SpectatorMatchRuntime",true)
                .GetMethod(method,BindingFlags.Static|BindingFlags.NonPublic).CreateDelegate(typeof(T));

        readonly World world=new World("Spectator entry parity");
        readonly FixedStepSimulationSystemGroup group;
        BlobAssetReference<MapBlueprintBlob> mapBlob;
        BlobAssetReference<UnitCatalogBlob> catalogBlob;
        public Entity Match { get; }
        public EntityManager Manager=>world.EntityManager;
        public MatchState State=>Manager.GetComponentData<MatchState>(Match);

        public SpectatorEntryFixture(MatchLaunchConfig config, UnitCatalogAsset catalog = null)
        {
            try
            {
                var map=config.BuildMap();
                Entity mapEntity=default,catalogEntity=default,match=default;
                Bind<InstallMap>("InstallMap")(Manager,map,ref mapBlob,ref mapEntity);
                Bind<InstallCatalog>("InstallCatalog")(Manager,catalog,ref catalogBlob,ref catalogEntity);
                Bind<StartMatch>("Start")(Manager,config.BuildMatchSetup(map,catalogBlob),config,ref match);
                Match=match;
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
            world.Dispose();
            if(mapBlob.IsCreated) mapBlob.Dispose();
            if(catalogBlob.IsCreated) catalogBlob.Dispose();
        }
    }

    public class MatchEntryParityTests
    {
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

using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 保留枚举数值以便拒绝历史启动配置。普通开局只有一套正式规则。
    public enum AtlasOpeningVersion : byte { LegacyC0, SearchOnly, BudgetOnly, Spectator, FutureAtlas, Reinforcements, Encounters }

    public static class AtlasOpeningVersions
    {
        public static bool IsSupported(this AtlasOpeningVersion version) => version == AtlasOpeningVersion.Encounters;
        public static bool Reinforces(this AtlasOpeningVersion version) => version.IsSupported();
        public static bool TracksMineIncome(this AtlasOpeningVersion version) => version.IsSupported();
        public static bool SearchesDeposits(this AtlasOpeningVersion version) => version.IsSupported();
        public static bool ReservesMineFunds(this AtlasOpeningVersion version) => version.IsSupported();
    }

    public struct AtlasOpeningPolicy : IComponentData
    {
        public AtlasOpeningVersion Version;
    }

    public struct StrategicAiSeed : IComponentData { public uint Value; }
    public static class StrategicAi
    {
        public static void Attach(EntityManager manager,Entity match,uint seed,IReadOnlyList<byte> seatIndices)
        {
            if(seatIndices.Count==0) return;
            manager.AddComponentData(match,new StrategicAiSeed {Value=seed});
            manager.AddComponentData(match, new EndgameCoreFocus { BySeat = new FixedList64Bytes<uint> { Length = 8 } });
            var controlled=manager.AddBuffer<AiControlledSeat>(match);
            foreach(var seat in seatIndices) controlled.Add(new AiControlledSeat {SeatIndex=seat});
            manager.AddBuffer<AiDoctrineEvent>(match);
            manager.AddBuffer<DoctrineOutcome>(match);
        }
    }
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup)),UpdateAfter(typeof(LatticeTopologySystem)),
     UpdateBefore(typeof(EconomySystem))]
    public partial class StrategicAiSystem : SystemBase
    {
        public FactionDoctrineRegistry Registry { get; } = new();
        internal AtlasFirstOrders FirstOrders { get; set; }
        readonly Dictionary<byte,StrategicInfluenceMap> maps=new();
        readonly (uint tick, int roles)[] previousNeeds = new (uint, int)[8];
        readonly Dictionary<uint,MoveProgress> movement=new();
        readonly List<UnitSnapshot> snapshot=new();
        readonly List<IntelEcho>[] teamSignals = { new(), new() };
        readonly AtlasSupport[] support = new AtlasSupport[2];
        readonly Dictionary<Entity,EnergyConsumer> powerChanges=new();
        BlobAssetReference<MapBlueprintBlob> routeMap;
        TerrainRoutes routes;
        int stalledSeats;
        uint assaultTick, capturedTick;
        Entity lastMatch;
        readonly DecisionOrders decisionOrders = new();
        readonly List<(uint id,float2 position)> wreckSnapshot = new();
        readonly HashSet<(float4, bool)> observers = new();
        readonly HashSet<(int3, bool)> observerCells = new();
        readonly List<IntelQuery.SurfaceSight> surfaceSight = new();
        EntityQuery live,wrecks;
        protected override void OnCreate()
        {
            RequireForUpdate<AiControlledSeat>();
            Registry.Register(new LatticeFactionDoctrine(), c => new LatticeFactionDoctrine.Budget(c));
            Registry.Register(new AmalgamFactionDoctrine(), c => new AmalgamFactionDoctrine.Budget(c));
            Registry.Register(new AtlasFactionDoctrine(), c => new AtlasFactionDoctrine.Budget(c));
            live=GetEntityQuery(typeof(UnitSeatTeam),typeof(TeamIntel),typeof(Health));
            wrecks=GetEntityQuery(typeof(Wreckage),typeof(UnitPose));
        }
        protected override void OnUpdate()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.StrategicAI);
            var match=SystemAPI.GetSingletonEntity<StrategicAiSeed>();
            AtlasTacticalTrace.Clear(EntityManager, match);
            if (EntityManager.HasBuffer<AtlasFactoryDecision>(match))
            {
                EntityManager.GetBuffer<AtlasFactoryDecision>(match).Clear();
                EntityManager.GetBuffer<AtlasFactoryOption>(match).Clear();
            }
            var state=EntityManager.GetComponentData<MatchState>(match);
            if(state.Finished) return;
            if(match!=lastMatch)
            {
                if (FirstOrders?.Match != match) FirstOrders = null;
                routes=null; maps.Clear(); movement.Clear(); snapshot.Clear(); stalledSeats=0; assaultTick=0; lastMatch=match;
                Array.Clear(previousNeeds, 0, previousNeeds.Length);
                Array.Clear(support, 0, support.Length);
                var initial = EntityManager.GetBuffer<SeatState>(match, true);
                foreach (var member in initial)
                foreach (var other in initial)
                    if (member.TeamIndex == other.TeamIndex && member.SeatIndex != other.SeatIndex)
                        support[member.TeamIndex] ??= new AtlasSupport();
            }
            var seats=EntityManager.GetBuffer<SeatState>(match);
            var control=EntityManager.GetBuffer<AiControlledSeat>(match);
            var economies=EntityManager.GetBuffer<SeatEconomy>(match);
            var map=SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            var catalog=SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            uint seed=SystemAPI.GetSingleton<StrategicAiSeed>().Value;
            if(routes==null || routeMap!=map) { routes=new TerrainRoutes(map); routeMap=map; }
            var opening = EntityManager.HasComponent<AtlasOpeningPolicy>(match)
                ? EntityManager.GetComponentData<AtlasOpeningPolicy>(match).Version : AtlasOpeningVersion.Encounters;
            if (!opening.IsSupported())
                throw new InvalidOperationException("该阿特拉斯开局已退役，请使用正式开局。");
            bool captured=false;
            bool large=EntityManager.HasComponent<LargeMatchMacroConfig>(match);
            var macro=large ? EntityManager.GetComponentData<LargeMatchMacroConfig>(match) : default;
            if(large && assaultTick==0 && state.Tick%15==0)
            {
                var counts=new FixedList64Bytes<int> { Length=8 };
                foreach(var (owner,identity,hp) in SystemAPI.Query<RefRO<UnitSeatTeam>,RefRO<UnitIdentity>,RefRO<Health>>())
                    if(!identity.ValueRO.IsStructure && hp.ValueRO.Current>0) counts[owner.ValueRO.SeatIndex]++;
                bool ready=true;
                int total=0;
                foreach(var entry in seats)
                {
                    if(entry.LiveCores==0) continue;
                    total+=counts[entry.SeatIndex];
                    if(counts[entry.SeatIndex]<LargeMatchSettings.AssaultMinimumPerSeat) ready=false;
                }
                if(ready && total>=LargeMatchSettings.AssaultMinimumTotal) assaultTick=state.Tick+1;
            }
            var targetingRules = new ContactTargetingRules();
            bool sampled = false;
            for(int i=0;i<seats.Length;i++)
            {
                var seat=seats[i];
                bool enabled=false;
                foreach(var item in control) if(item.SeatIndex==seat.SeatIndex) enabled=true;
                if(!enabled || seat.LiveCores==0 || !Registry.TryGet(seat.Faction,out var doctrine)) continue;
                var economy=economies[i];
                int bit=1<<seat.SeatIndex;
                var atlas = !large && seat.Faction == Faction.Atlas ? opening : default;
                bool enteringStall=economy.EnergyStalled && (stalledSeats & bit)==0;
                if(economy.EnergyStalled) stalledSeats |= bit; else stalledSeats &= ~bit;
                uint decisionTick=large ? state.Tick+4u*seat.SeatIndex : state.Tick;
                bool due = enteringStall || decisionTick % (large ? 30 : economy.EnergyStalled ? 5 : 15) == 0;
                if (!due && atlas != AtlasOpeningVersion.Encounters) continue;
                if(!maps.TryGetValue(seat.SeatIndex,out var influence))
                    maps.Add(seat.SeatIndex,influence=new StrategicInfluenceMap(map.Value.Size));
                if (atlas == AtlasOpeningVersion.Encounters)
                {
                    targetingRules.AnonymousTieSeats |= (byte)bit;
                    if (!sampled)
                    {
                        CaptureSignals(map);
                        sampled = true;
                    }
                    (influence.Tactics ??= new AtlasTacticalMemory()).Sample(
                        seat.SeatIndex, state.Tick, teamSignals[seat.TeamIndex]);
                }
                if (!due) continue;
                var observation=new StrategicObservation {Economy=economy,Influence=influence,CellSize=map.Value.CellSize};
                var c=new DoctrineContext { Manager=EntityManager,Match=match,Movement=movement,Map=map,Catalog=catalog,Seat=seat,
                    Macro=macro, Large=large, AssaultTick=assaultTick, Tick=state.Tick+1,Seed=seed,Observation=observation };
                c.Commands=new DoctrineCommands(c);
                c.FirstOrders = FirstOrders;
                c.AtlasOpening = atlas;
                if (atlas == AtlasOpeningVersion.Encounters) c.Support = support[seat.TeamIndex];
                if (!captured)
                {
                    decisionOrders.Reset();
                    CaptureUnits();
                    CaptureWrecks();
                    if (large) snapshot.Sort((a,b) => a.Id.Value.CompareTo(b.Id.Value));
                    capturedTick = state.Tick;
                    captured = true;
                }
                c.Orders=decisionOrders;
                c.Routes=routes;
                c.Profiles=SystemAPI.GetSingletonBuffer<TraversalProfile>(true);
                c.Terrain=SystemAPI.GetSingletonBuffer<TraversalCell>(true);
                c.PowerChanges=powerChanges;
                Observe(c);
                if (!large) Registry.Prepare(c);
                var plan=StrategicCommander.Evaluate(observation);
                if (!large) plan.Needs.Observe(c.Tick, ref previousNeeds[seat.SeatIndex]);
                if(large && assaultTick!=0 && c.Tick-assaultTick>=60*MatchState.TickRate)
                {
                    // Pursue an observed core first, otherwise advance on the mirrored home sector.
                    if(plan.Objective!=AiObjectiveKind.Assault)
                    {
                        var sector=MapSymmetryTransform.Apply(map.Value.Symmetry,map.Value.Size,observation.Home);
                        plan.ObjectiveCell=observation.Influence.Visible(sector,c.Tick)?observation.Search:sector;
                    }
                    plan.Objective=AiObjectiveKind.Assault;
                }
                var focus = EntityManager.GetComponentData<EndgameCoreFocus>(match);
                focus.BySeat[seat.SeatIndex] = c.Endgame && c.FocusCoreId != uint.MaxValue ? c.FocusCoreId : 0;
                EntityManager.SetComponentData(match, focus);
                using (StageDiagnostics.Measure(Stage.Doctrine))
                {
                    doctrine.Apply(plan,c);
                    observation.Budget?.ResumeWork(plan);
                }
            }
            // 先收齐各席的公开请求，避免先决策的一方看不到同轮求援。
            foreach (var team in support) team?.Resolve();
            // The simulation settles every tick, including those between decisions.
            if (EntityManager.HasComponent<ContactTargetingRules>(match))
                EntityManager.SetComponentData(match, targetingRules);
            else if (targetingRules.AnonymousTieSeats != 0)
                EntityManager.AddComponentData(match, targetingRules);
        }
        internal void FinishSupport(DoctrineContext c)
        {
            if (lastMatch != c.Match) return;
            foreach (var team in support) team?.Finish(c);
        }

        // A signal can disappear and return between two strategic decisions.
        // Read only the sensor feed here, never the target's pose or identity.
        void CaptureSignals(BlobAssetReference<MapBlueprintBlob> map)
        {
            teamSignals[0].Clear();
            teamSignals[1].Clear();
            foreach (var (sensor, owner) in SystemAPI.Query<RefRO<TeamIntel>, RefRO<UnitSeatTeam>>())
            {
                int team = 1 - owner.ValueRO.TeamIndex;
                var echo = sensor.ValueRO.ForTeam(team);
                if (ValidEcho(map, ref echo, out _)) teamSignals[team].Add(echo);
            }
        }

        static bool ValidEcho(BlobAssetReference<MapBlueprintBlob> map, ref IntelEcho echo, out ElevationTier terrain)
        {
            terrain = default;
            if (echo.Mask == IntelMask.None) return false;
            var cell = (int2)math.floor(echo.Position / map.Value.CellSize);
            if (!MapQuery.TryGetElevationTier(ref map.Value, cell, out terrain)) return false;
            if (terrain > ElevationTier.Shallows) echo.Mask &= ~IntelMask.Sonar;
            return echo.Mask != IntelMask.None;
        }

        struct UnitSnapshot
        {
            public Entity Entity;
            public bool HasMother, HasGate, HasConsumer, HasShield;
            public SimId Id;
            public UnitIdentity Identity;
            public UnitSeatTeam Owner;
            public UnitPose Pose;
            public Health Health;
            public TeamIntel Intel;
            public MotherMassState Mother;
            public WarGateState Gate;
            public LatticeConnection Connection;
            public EnergyConsumer Consumer;
            public UniversalFactoryState Factory;
            public AtlasBuilding Building;
        }

        void CaptureUnits()
        {
            snapshot.Clear();
            powerChanges.Clear();
            live.CompleteDependency();
            var entityHandle=GetEntityTypeHandle();
            var shieldHandle=GetComponentTypeHandle<EnergyShield>(true);
            var hId=GetComponentTypeHandle<SimId>(true);
            var hIdentity=GetComponentTypeHandle<UnitIdentity>(true);
            var hOwner=GetComponentTypeHandle<UnitSeatTeam>(true);
            var hPose=GetComponentTypeHandle<UnitPose>(true);
            var hHealth=GetComponentTypeHandle<Health>(true);
            var hIntel=GetComponentTypeHandle<TeamIntel>(true);
            var hMother=GetComponentTypeHandle<MotherMassState>(true);
            var hGate=GetComponentTypeHandle<WarGateState>(true);
            var hConnection=GetComponentTypeHandle<LatticeConnection>(true);
            var hConsumer=GetComponentTypeHandle<EnergyConsumer>(true);
            var hFactory=GetComponentTypeHandle<UniversalFactoryState>(true);
            var hBuilding=GetComponentTypeHandle<AtlasBuilding>(true);
            using var chunks=live.ToArchetypeChunkArray(Allocator.Temp);
            foreach(var chunk in chunks)
            {
                var entities=chunk.GetNativeArray(entityHandle);
                bool shield=chunk.Has(ref shieldHandle);
                var aId=chunk.GetNativeArray(ref hId);
                var aIdentity=chunk.GetNativeArray(ref hIdentity);
                var aOwner=chunk.GetNativeArray(ref hOwner);
                var aPose=chunk.GetNativeArray(ref hPose);
                var aHealth=chunk.GetNativeArray(ref hHealth);
                var aIntel=chunk.GetNativeArray(ref hIntel);
                var aMother=chunk.GetNativeArray(ref hMother);
                var aGate=chunk.GetNativeArray(ref hGate);
                var aConnection=chunk.GetNativeArray(ref hConnection);
                var aConsumer=chunk.GetNativeArray(ref hConsumer);
                var aFactory=chunk.GetNativeArray(ref hFactory);
                var aBuilding=chunk.GetNativeArray(ref hBuilding);
                for(int i=0;i<chunk.Count;i++)
                    snapshot.Add(new UnitSnapshot
                    {
                        Entity=entities[i], HasShield=shield, HasMother=aMother.Length!=0,
                        HasGate=aGate.Length!=0, HasConsumer=aConsumer.Length!=0,
                        Id=aId[i],
                        Identity=aIdentity[i],
                        Building=aBuilding.Length==0?default:aBuilding[i],
                        Owner=aOwner[i],
                        Pose=aPose[i],
                        Health=aHealth[i],
                        Intel=aIntel[i],
                        Mother=aMother.Length==0?default:aMother[i],
                        Gate=aGate.Length==0?default:aGate[i],
                        Connection=aConnection.Length==0?default:aConnection[i],
                        Consumer=aConsumer.Length==0?default:aConsumer[i],
                        Factory=aFactory.Length==0?default:aFactory[i],
                    });
            }
        }

        void CaptureWrecks()
        {
            wreckSnapshot.Clear();
            wrecks.CompleteDependency();
            var ids = GetComponentTypeHandle<SimId>(true);
            var poses = GetComponentTypeHandle<UnitPose>(true);
            var masses = GetComponentTypeHandle<Wreckage>(true);
            using var chunks = wrecks.ToArchetypeChunkArray(Allocator.Temp);
            foreach (var chunk in chunks)
            {
                var chunkIds = chunk.GetNativeArray(ref ids);
                var chunkPoses = chunk.GetNativeArray(ref poses);
                var chunkMasses = chunk.GetNativeArray(ref masses);
                for (int i = 0; i < chunk.Count; i++)
                    if (chunkMasses[i].MassValue > 0)
                        wreckSnapshot.Add((chunkIds[i].Value,chunkPoses[i].Position));
            }
        }

        void Observe(DoctrineContext c)
        {
            var o=c.Observation;
            var influence=o.Influence;
            Array.Clear(influence.Friendly,0,influence.Friendly.Length);
            Array.Clear(influence.Threat,0,influence.Threat.Length);
            if (c.Large) observerCells.Clear();
            else observers.Clear();
            surfaceSight.Clear();
            var liveHealth = GetComponentLookup<Health>(true);
            uint homeCore=uint.MaxValue;
            foreach(var row in snapshot)
            {
                var entity=row.Entity;
                if (c.Large && c.Tick-1 != capturedTick && !liveHealth.HasComponent(entity)) continue;
                var owner=row.Owner;
                if(owner.TeamIndex==c.Seat.TeamIndex && row.Health.Current<=0) continue;
                if(owner.TeamIndex!=c.Seat.TeamIndex)
                {
                    var echo=row.Intel.ForTeam(c.Seat.TeamIndex);
                    if (!ValidEcho(c.Map, ref echo, out var terrain)) continue;
                    var contact=new Contact {Echo=echo,Terrain=terrain};
                    if((echo.Mask & IntelMask.Optical)!=0)
                    {
                        var id=row.Identity;
                        contact.CatalogIndex=id.CatalogIndex;
                        contact.Domain=id.Domain; contact.Tier=id.Tier; contact.Role=id.Role;
                        contact.Structure=id.IsStructure; contact.Core=id.IsCommandCore;
                        if (c.Endgame && id.IsCommandCore && row.Health.Current > 0 && row.Id.Value < c.FocusCoreId)
                        {
                            c.FocusCoreId = row.Id.Value;
                            c.FocusCoreCell = c.Cell(echo.Position);
                        }
                        contact.Health=row.Health.Current;
                        contact.Elevation=row.Pose.Elevation;
                        var def = c.Catalog.Value.GetByIndex(id.CatalogIndex);
                        def.Identity = id;
                        if (row.HasMother) def.ChassisRadius = MotherMassRules.Radius(row.Health.Current);
                        contact.Occupancy = new UnitOccupancy(def, new UnitPose
                            { Position = echo.Position, Elevation = contact.Elevation });
                        contact.Shield=row.HasShield;
                    }
                    o.Contacts.Add(contact);
                    influence.Threat[influence.Index(c.Cell(echo.Position))]++;
                    continue;
                }
                var identity=row.Identity;
                var u=new FriendlyUnit {Entity=entity,Id=row.Id.Value,
                    Definition=c.Catalog.Value.GetByIndex(identity.CatalogIndex),Seat=owner.SeatIndex,
                    Pose=row.Pose,Health=row.Health.Current,IsSite=row.Building.IsSite};
                if (identity.Faction == Faction.Atlas && identity.IsStructure)
                    row.Building.Apply(ref u.Definition, identity);
                else u.Definition.Identity = identity;
                if(row.HasMother)
                    u.Definition.ChassisRadius=MotherMassRules.Radius(u.Health);
                c.Allies.Add(u);
                var cell=c.Cell(u.Pose.Position);
                influence.Friendly[influence.Index(cell)]++;
                if (u.IsSite) continue;
                if(u.Seat==c.Seat.SeatIndex)
                {
                    if(row.HasMother)
                        o.FactoryTier=(TechTier)math.max((int)o.FactoryTier,(int)row.Mother.CurrentTier);
                    if(row.HasGate && !row.Connection.Disconnected)
                        o.FactoryTier=(TechTier)math.max((int)o.FactoryTier,(int)row.Gate.Tier);
                    if(identity.IsCommandCore)
                    {
                        if(u.Id<homeCore) { homeCore=u.Id; o.Home=cell; }
                    }
                    else if(identity.IsUniversalFactory)
                        o.FactoryTier=(TechTier)math.max((int)o.FactoryTier,(int)row.Factory.BaseTier);
                    else if(SeatBudget.IsCombat(u.Definition))
                    { o.RoleCounts[(int)identity.Role]++; o.CombatCount++; }
                }
                var consumer = row.HasConsumer && powerChanges.TryGetValue(entity, out var updated) ? updated : row.Consumer;
                var sight = new IntelQuery.SurfaceSight(u.Definition, u.Pose.Center, u.IsSite,
                    row.Connection.Disconnected || consumer.Offline);
                if (sight.Range <= 0) continue;
                surfaceSight.Add(sight);
                if (c.Large ? !observerCells.Add((new int3(cell, (int)math.ceil(sight.Range)), sight.WaterOnly)) :
                    !observers.Add((new float4(sight.Origin, sight.Range), sight.WaterOnly))) continue;
                int r=(int)math.ceil(sight.Range/o.CellSize);
                for(int z=math.max(0,cell.y-r);z<=math.min(c.Map.Value.Size.y-1,cell.y+r);z++)
                for(int x=math.max(0,cell.x-r);x<=math.min(c.Map.Value.Size.x-1,cell.x+r);x++)
                {
                    var p=new int2(x,z);
                    if(influence.Visible(p,c.Tick)) continue;
                    if(sight.Sees(ref c.Map.Value, c.Center(p))) influence.See(p,c.Tick);
                }
            }
            if (!c.Large) c.Allies.Sort((a,b)=>a.Id.CompareTo(b.Id));
            o.Contacts.Sort(Contact.CompareObserved);
            c.IndexObservation();
            o.Search=influence.Search(ref c.Map.Value,o.Home,c.SearchSeed);
            for(int i=0;i<c.Map.Value.MassDeposits.Length;i++)
            {
                var p=c.Map.Value.MassDeposits[i];
                if (!influence.Visible(p, c.Tick)) continue;
                if (c.AtlasSearchEnabled && influence.KnownDeposits.Add(p))
                    c.Commands.Emit(AiEventKind.DepositDiscovered, pos:c.Center(p));
                if (c.DepositOccupied(p)) continue;
                if (!c.Large && (!MapQuery.TryGetElevationTier(ref c.Map.Value, p, out var terrain) ||
                    terrain < ElevationTier.Plains)) continue;
                o.Deposits.Add(p);
            }
            // Remember locations only. Recheck occupancy through this decision's visible footprints.
            if (c.AtlasSearchEnabled)
                foreach (var known in influence.KnownDeposits)
                    if (!influence.Visible(known, c.Tick) && !c.DepositOccupied(known) &&
                        MapQuery.TryGetElevationTier(ref c.Map.Value, known, out var tier) && tier >= ElevationTier.Plains)
                        o.Deposits.Add(known);
            o.Deposits.Sort((a,b)=> (math.distancesq((float2)a,o.Home),a.y,a.x).CompareTo((math.distancesq((float2)b,o.Home),b.y,b.x)));
            if(o.Deposits.Count>0) o.Deposit=o.Deposits[0];
            foreach (var wreck in wreckSnapshot)
            {
                // 残骸可能恰好落在视野边界两侧，不能拿整格中心代替实际位置。
                foreach (var sight in surfaceSight)
                {
                    if (!sight.Sees(ref c.Map.Value, wreck.position)) continue;
                    c.Wrecks.Add((wreck.id, c.Cell(wreck.position), wreck.position));
                    break;
                }
            }
            c.Wrecks.Sort((a,b)=> {int d=math.distancesq((float2)a.cell,o.Home).CompareTo(math.distancesq((float2)b.cell,o.Home));
                return d!=0?d:a.id.CompareTo(b.id);});
            if(c.Wrecks.Count>0) o.Wreck=c.Wrecks[0].cell;
        }
    }
}

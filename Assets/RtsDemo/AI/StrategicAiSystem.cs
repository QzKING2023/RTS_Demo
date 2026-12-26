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
        AtlasProductionBinding production;
        public AtlasProductionResult? LastProductionResult => production?.Result;

        public void SetProductionPolicy(byte seat, uint factoryId, IAtlasProductionPolicy policy) =>
            production = policy == null ? null : new AtlasProductionBinding(seat, factoryId, policy);

        readonly Dictionary<byte, AtlasScheduleBinding> schedules = new();
        readonly Dictionary<byte, AtlasEconomyBinding> economyDecisions = new();
        readonly Dictionary<byte, AtlasBaseBinding> baseDecisions = new();
        readonly Dictionary<byte, AtlasColossusBinding> colossi = new();

        public void SetColossusPolicy(byte seat, IAtlasColossusPolicy policy)
        {
            if (policy == null) colossi.Remove(seat);
            else if (colossi.TryGetValue(seat, out var binding)) binding.Policy = policy;
            else colossi.Add(seat, new AtlasColossusBinding { Policy = policy });
        }

        public AtlasColossusCommandFrame LastColossusCommand(byte seat) =>
            colossi.TryGetValue(seat, out var binding) ? binding.Frame : null;

        public void SetBaseDecision(byte seat, AtlasBaseDecision decide)
        {
            if (decide == null) baseDecisions.Remove(seat);
            else baseDecisions[seat] = new AtlasBaseBinding(decide);
        }

        public IReadOnlyList<AtlasBaseResult> LastBaseDecisions(byte seat) =>
            baseDecisions.TryGetValue(seat, out var binding)
                ? binding.Read(EntityManager) : Array.Empty<AtlasBaseResult>();

        public void SetEconomyDecision(byte seat, AtlasEconomyDecision decide)
        {
            if (decide == null) economyDecisions.Remove(seat);
            else economyDecisions[seat] = new AtlasEconomyBinding(decide);
        }

        public IReadOnlyList<AtlasEconomyResult> LastEconomyDecisions(byte seat) =>
            economyDecisions.TryGetValue(seat, out var binding) ? binding.Results : Array.Empty<AtlasEconomyResult>();

        // 两个策略共用本席绑定，各自可以独立撤销。
        public void SetProductionSchedule(byte seat, AtlasProductionSchedule schedule)
        {
            if (!schedules.TryGetValue(seat, out var binding))
            {
                if (schedule == null) return;
                schedules[seat] = binding = new AtlasScheduleBinding();
            }
            binding.Choose = schedule;
            binding.Results.Clear();
            if (binding.Empty) schedules.Remove(seat);
        }

        public IReadOnlyList<AtlasProductionResult> LastProductionSchedule(byte seat) =>
            schedules.TryGetValue(seat, out var schedule) ? schedule.Results : Array.Empty<AtlasProductionResult>();

        readonly Dictionary<byte,StrategicInfluenceMap> maps=new();
        readonly (uint tick, int roles)[] previousNeeds = new (uint, int)[8];
        readonly Dictionary<uint,MoveProgress> movement=new();
        readonly List<FriendlySnapshot> friendlyUnits = new();
        readonly List<(Contact sight, uint focusId)> contacts = new();
        readonly Dictionary<Entity,EnergyConsumer> powerChanges=new();
        BlobAssetReference<MapBlueprintBlob> routeMap;
        TerrainRoutes routes;
        int stalledSeats;
        uint assaultTick;
        Entity lastMatch;
        readonly DecisionOrders decisionOrders = new();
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
            live=GetEntityQuery(typeof(UnitSeatTeam),typeof(TeamIntel),typeof(Health),ComponentType.Exclude<EmbarkedState>());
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
            foreach (var bases in baseDecisions.Values) bases.Observe(EntityManager, match, state.Tick);
            bool repeatProduction = match == lastMatch && !state.Finished &&
                production?.Result?.Tick == state.Tick + 1;
            foreach (var entry in schedules)
            {
                if (repeatProduction && entry.Key == production.Seat) continue;
                entry.Value.Results.Clear();
                entry.Value.LineResults.Clear();
            }
            foreach (var entry in economyDecisions)
                if (!repeatProduction || entry.Key != production.Seat) entry.Value.Results.Clear();
            if (!repeatProduction) production?.Record(state.Tick + 1, AtlasProductionStatus.SeatUnavailable);
            if(state.Finished) return;
            if(match!=lastMatch)
            {
                foreach (var binding in colossi.Values) binding.Reset();
                routes=null; maps.Clear(); movement.Clear(); friendlyUnits.Clear(); contacts.Clear(); stalledSeats=0; assaultTick=0; lastMatch=match;
                Array.Clear(previousNeeds, 0, previousNeeds.Length);
            }
            var seats=EntityManager.GetBuffer<SeatState>(match);
            var control=EntityManager.GetBuffer<AiControlledSeat>(match);
            var economies=EntityManager.GetBuffer<SeatEconomy>(match);
            var map=SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            var catalog=SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            uint seed=SystemAPI.GetSingleton<StrategicAiSeed>().Value;
            if(routes==null || routeMap!=map) { routes=new TerrainRoutes(map); routeMap=map; }
            var policy = EntityManager.HasComponent<AtlasProfilePolicy>(match)
                ? EntityManager.GetComponentData<AtlasProfilePolicy>(match) : default;
            var opening = EntityManager.HasComponent<AtlasOpeningPolicy>(match)
                ? EntityManager.GetComponentData<AtlasOpeningPolicy>(match).Version : AtlasOpeningVersion.Encounters;
            if (!opening.IsSupported())
                throw new InvalidOperationException("该阿特拉斯开局已退役，请使用正式开局。");
            int snapshotTeam = -1;
            decisionOrders.Reset();
            powerChanges.Clear();
            bool large=EntityManager.HasComponent<LargeMatchMacroConfig>(match);
            var macro=large ? EntityManager.GetComponentData<LargeMatchMacroConfig>(match) : default;
            if(large && assaultTick==0 && state.Tick%15==0)
            {
                var counts=new FixedList64Bytes<int> { Length=8 };
                foreach(var (owner,identity,hp) in SystemAPI.Query<RefRO<UnitSeatTeam>,RefRO<UnitIdentity>,RefRO<Health>>().WithNone<EmbarkedState>())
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
                AtlasEconomyBinding economyDecision = null;
                if (atlas.IsSupported()) economyDecisions.TryGetValue(seat.SeatIndex, out economyDecision);
                bool productionDue = decisionTick % 15 == 0;
                bool due = economyDecision != null ? productionDue :
                    enteringStall || decisionTick % (large ? 30 : economy.EnergyStalled ? 5 : 15) == 0;
                if (atlas.IsSupported()) targetingRules.AnonymousTieSeats |= (byte)bit;
                if (repeatProduction && seat.SeatIndex == production.Seat) continue;
                var binding = production?.Seat == seat.SeatIndex && seat.Faction == Faction.Atlas ? production : null;
                binding?.Record(state.Tick + 1, productionDue && due ? AtlasProductionStatus.OutsideScope : AtlasProductionStatus.NotDue);
                if (!due) continue;
                if(!maps.TryGetValue(seat.SeatIndex,out var influence))
                    maps.Add(seat.SeatIndex,influence=new StrategicInfluenceMap(map.Value.Size));
#if UNITY_EDITOR
                var observationScope = HeadlessDiagnostics.Measure(ManagedStage.StrategicObservation);
#endif
                var observation=new StrategicObservation {Economy=economy,Influence=influence,CellSize=map.Value.CellSize};
                var c=new DoctrineContext { Manager=EntityManager,Match=match,Movement=movement,Map=map,Catalog=catalog,Seat=seat,
                    Macro=macro, Large=large, AssaultTick=assaultTick, Tick=state.Tick+1,Seed=seed,Observation=observation };
                c.Production = binding;
                c.ProductionDue = productionDue;
                c.EconomyDecision = economyDecision;
                c.Commands=new DoctrineCommands(c);
                c.AtlasOpening = atlas;
                if (!large && seat.Faction == Faction.Atlas)
                {
                    schedules.TryGetValue(seat.SeatIndex, out c.Schedule);
                    colossi.TryGetValue(seat.SeatIndex, out c.Colossus);
                    baseDecisions.TryGetValue(seat.SeatIndex, out c.BaseDecision);
                    if (!influence.HasAtlasProfile)
                    {
                        influence.AtlasProfile = AtlasSeatProfile.Resolve(seed, seat.SeatIndex, policy.GetMode(seat.SeatIndex));
                        influence.HasAtlasProfile = true;
                    }
                    c.AtlasProfile = influence.AtlasProfile;
                }
                if (snapshotTeam != seat.TeamIndex)
                {
                    CaptureUnits(c, snapshotTeam < 0);
                    if (large) friendlyUnits.Sort((a,b) => a.Id.Value.CompareTo(b.Id.Value));
                    snapshotTeam = seat.TeamIndex;
                }
                c.Orders=decisionOrders;
                c.Routes=routes;
                c.Profiles=SystemAPI.GetSingletonBuffer<TraversalProfile>(true);
                c.Terrain=SystemAPI.GetSingletonBuffer<TraversalCell>(true);
                c.PowerChanges=powerChanges;
                Observe(c);
#if UNITY_EDITOR
                observationScope.Dispose();
#endif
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
                    using (StageDiagnostics.MeasureApply(seat.SeatIndex))
                    using (DecisionProbe.Apply(seat.SeatIndex))
                    {
                        if (productionDue && c.Colossus != null)
                            using (DecisionProbe.Measure(DecisionModule.ColossusControl))
                                c.Colossus.Run(c);
                        doctrine.Apply(plan,c);
                    }
                    observation.Budget?.ResumeWork(plan);
                }
            }
            // The simulation settles every tick, including those between decisions.
            if (EntityManager.HasComponent<ContactTargetingRules>(match))
                EntityManager.SetComponentData(match, targetingRules);
            else if (targetingRules.AnonymousTieSeats != 0)
                EntityManager.AddComponentData(match, targetingRules);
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

        struct FriendlySnapshot
        {
            public Entity Entity;
            public bool HasMother, HasGate, HasConsumer;
            public SimId Id;
            public UnitIdentity Identity;
            public UnitSeatTeam Owner;
            public UnitPose Pose;
            public Health Health;
            public MotherMassState Mother;
            public WarGateState Gate;
            public LatticeConnection Connection;
            public EnergyConsumer Consumer;
            public TechTier FactoryTier;
            public AtlasBuilding Building;
        }

        void CaptureUnits(DoctrineContext c, bool reserveOrderIds)
        {
            friendlyUnits.Clear();
            contacts.Clear();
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
                // 跨挂件转产要到改装结束才生成新工单。只在全局编号分配器里保留它的编号。
                if (reserveOrderIds)
                    for (int i = 0; i < aFactory.Length; i++)
                        if (aFactory[i].Retooling) decisionOrders.Reserve(aFactory[i].PendingRetool.NewOrderId);
                for (int i = 0; i < chunk.Count; i++)
                {
                    if (aOwner[i].TeamIndex != c.Seat.TeamIndex)
                    {
                        var echo = aIntel[i].ForTeam(c.Seat.TeamIndex);
                        if (!ValidEcho(c.Map, ref echo, out var terrain)) continue;
                        var contact = new Contact { Echo = echo, Terrain = terrain };
                        uint focusId = 0;
                        if ((echo.Mask & IntelMask.Optical) != 0)
                        {
                            // 只投影可见形态。完整的建筑组件还含降落目标、工单和投入等私有信息。
                            var visible = new OpticalUnit { Identity = aIdentity[i] };
                            if (aBuilding.Length != 0)
                            {
                                visible.CoreForm = aBuilding[i].CoreForm;
                                visible.FlightPhase = aBuilding[i].FlightPhase;
                                visible.IsSite = aBuilding[i].IsSite;
                            }
                            contact.Identify(c, visible, aHealth[i].Current, aPose[i].Elevation, shield);
                            if (c.Endgame && contact.Core && contact.Health > 0) focusId = aId[i].Value;
                        }
                        contacts.Add((contact, focusId));
                        continue;
                    }
                    friendlyUnits.Add(new FriendlySnapshot
                    {
                        Entity = entities[i], Owner = aOwner[i], Id = aId[i], Identity = aIdentity[i],
                        HasMother = aMother.Length != 0, HasGate = aGate.Length != 0, HasConsumer = aConsumer.Length != 0,
                        Building = aBuilding.Length == 0 ? default : aBuilding[i],
                        Pose = aPose[i], Health = aHealth[i],
                        Mother = aMother.Length == 0 ? default : aMother[i],
                        Gate = aGate.Length == 0 ? default : aGate[i],
                        Connection = aConnection.Length == 0 ? default : aConnection[i],
                        Consumer = aConsumer.Length == 0 ? default : aConsumer[i],
                        FactoryTier = aFactory.Length == 0 ? default : aFactory[i].BaseTier
                    });
                }
            }
        }

        void ObserveWrecks(DoctrineContext c)
        {
            wrecks.CompleteDependency();
            var ids = GetComponentTypeHandle<SimId>(true);
            var poses = GetComponentTypeHandle<UnitPose>(true);
            var masses = GetComponentTypeHandle<Wreckage>(true);
            using var chunks = wrecks.ToArchetypeChunkArray(Allocator.Temp);
            foreach (var chunk in chunks)
            {
                IntelQuery.CollectVisibleWrecks(ref c.Map.Value, surfaceSight, chunk.GetNativeArray(ref ids),
                    chunk.GetNativeArray(ref poses), chunk.GetNativeArray(ref masses), c.Wrecks);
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
            uint homeCore=uint.MaxValue;
            foreach (var (sight, focusId) in contacts)
            {
                o.Contacts.Add(sight);
                int2 cell = c.Cell(sight.Echo.Position);
                influence.Threat[influence.Index(cell)]++;
                if (focusId == 0 || focusId >= c.FocusCoreId) continue;
                c.FocusCoreId = focusId;
                c.FocusCoreCell = cell;
            }
            foreach (var row in friendlyUnits)
            {
                if (row.Health.Current <= 0) continue;
                var entity = row.Entity;
                var owner = row.Owner;
                var identity=row.Identity;
                var u=new FriendlyUnit {Entity=entity,Id=row.Id.Value,
                    Definition=c.Catalog.Value.GetByIndex(identity.CatalogIndex),Seat=owner.SeatIndex,
                    Pose=row.Pose,Health=row.Health.Current,IsSite=row.Building.IsSite};
                if (identity.Faction == Faction.Atlas && identity.IsStructure)
                    row.Building.Apply(ref u.Definition, identity);
                else
                {
                    u.Definition.Identity = identity;
                    if (u.Pose.Surfaced)
                    {
                        u.Definition.Identity.Domain = CombatDomain.SeaSurface;
                        u.Definition.Space.Band = HeightBand.SeaSurface;
                    }
                }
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
                        o.FactoryTier=(TechTier)math.max((int)o.FactoryTier,(int)row.FactoryTier);
                    else if(SeatBudget.IsCombat(u.Definition))
                    {
                        if ((int)identity.Role < o.RoleCounts.Length) o.RoleCounts[(int)identity.Role]++;
                        o.CombatCount++;
                    }
                }
                var consumer = row.HasConsumer && powerChanges.TryGetValue(entity, out var updated) ? updated : row.Consumer;
                var sight = new IntelQuery.SurfaceSight(u.Definition, u.Pose.Center, u.IsSite,
                    row.Connection.Disconnected || consumer.Offline);
                if (sight.Range <= 0) continue;
                surfaceSight.Add(sight);
                if (c.Large ? !observerCells.Add((new int3(cell, (int)math.ceil(sight.Range)), sight.WaterOnly)) :
                    !observers.Add((new float4(sight.Observation(ref c.Map.Value), sight.Range), sight.WaterOnly))) continue;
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
            IntelQuery.CollectDeposits(ref c.Map.Value, o.Deposits);
            influence.KnownDeposits.Clear();
            influence.KnownDeposits.UnionWith(o.Deposits);
            o.Deposits.Sort((a,b)=> (math.distancesq((float2)a,o.Home),a.y,a.x).CompareTo((math.distancesq((float2)b,o.Home),b.y,b.x)));
            o.Deposits.RemoveAll(p => c.DepositOccupied(p) || !c.Large &&
                (!MapQuery.TryGetElevationTier(ref c.Map.Value, p, out var terrain) || terrain < ElevationTier.Plains));
            if(o.Deposits.Count>0) o.Deposit=o.Deposits[0];
            ObserveWrecks(c);
            c.Wrecks.Sort((a,b)=> {int d=math.distancesq((float2)a.cell,o.Home).CompareTo(math.distancesq((float2)b.cell,o.Home));
                return d!=0?d:a.id.CompareTo(b.id);});
            if(c.Wrecks.Count>0) o.Wreck=c.Wrecks[0].cell;
        }
    }
}

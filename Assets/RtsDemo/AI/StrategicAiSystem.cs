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
    public struct StrategicAiSeed : IComponentData { public uint Value; }
    public static class StrategicAi
    {
        public static void Attach(EntityManager manager,Entity match,uint seed,IReadOnlyList<byte> seatIndices)
        {
            if(seatIndices.Count==0) return;
            manager.AddComponentData(match,new StrategicAiSeed {Value=seed});
            var controlled=manager.AddBuffer<AiControlledSeat>(match);
            foreach(var seat in seatIndices) controlled.Add(new AiControlledSeat {SeatIndex=seat});
            manager.AddBuffer<AiDoctrineEvent>(match);
        }
    }
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup)),UpdateAfter(typeof(LatticeTopologySystem)),
     UpdateBefore(typeof(EconomySystem))]
    public partial class StrategicAiSystem : SystemBase
    {
        public FactionDoctrineRegistry Registry { get; } = new();
        readonly Dictionary<byte,StrategicInfluenceMap> maps=new();
        Entity lastMatch;
        EntityQuery live,wrecks;
        protected override void OnCreate()
        {
            RequireForUpdate<AiControlledSeat>();
            Registry.Register(new AtlasFactionDoctrine());
            live=GetEntityQuery(typeof(UnitSeatTeam),typeof(TeamIntel),typeof(Health));
            wrecks=GetEntityQuery(typeof(Wreckage),typeof(UnitPose));
        }
        protected override void OnUpdate()
        {
            var match=SystemAPI.GetSingletonEntity<StrategicAiSeed>();
            var state=EntityManager.GetComponentData<MatchState>(match);
            if(state.Finished) return;
            if(match!=lastMatch) { maps.Clear(); lastMatch=match; }
            var seats=EntityManager.GetBuffer<SeatState>(match);
            var control=EntityManager.GetBuffer<AiControlledSeat>(match);
            var economies=EntityManager.GetBuffer<SeatEconomy>(match);
            var map=SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            var catalog=SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            uint seed=SystemAPI.GetSingleton<StrategicAiSeed>().Value;
            for(int i=0;i<seats.Length;i++)
            {
                var seat=seats[i];
                bool enabled=false;
                foreach(var item in control) if(item.SeatIndex==seat.SeatIndex) enabled=true;
                if(!enabled || seat.LiveCores==0 || !Registry.TryGet(seat.Faction,out var doctrine)) continue;
                var economy=economies[i];
                if(state.Tick%15!=0 && !economy.EnergyStalled) continue;
                if(!maps.TryGetValue(seat.SeatIndex,out var influence))
                    maps.Add(seat.SeatIndex,influence=new StrategicInfluenceMap(map.Value.Size));
                var observation=new StrategicObservation {Economy=economy,Influence=influence,CellSize=map.Value.CellSize};
                var c=new DoctrineContext { Manager=EntityManager,Match=match,Map=map,Catalog=catalog,Seat=seat,
                    Tick=state.Tick+1,Seed=seed,Observation=observation };
                c.Commands=new DoctrineCommands(c);
                Observe(c);
                doctrine.Apply(StrategicCommander.Evaluate(observation),c);
            }
        }
        void Observe(DoctrineContext c)
        {
            var o=c.Observation;
            var influence=o.Influence;
            Array.Clear(influence.Friendly,0,influence.Friendly.Length);
            Array.Clear(influence.Threat,0,influence.Threat.Length);
            using var units=live.ToEntityArray(Allocator.Temp);
            uint homeCore=uint.MaxValue;
            foreach(var entity in units)
            {
                var owner=EntityManager.GetComponentData<UnitSeatTeam>(entity);
                if(owner.TeamIndex!=c.Seat.TeamIndex)
                {
                    var echo=EntityManager.GetComponentData<TeamIntel>(entity).ForTeam(c.Seat.TeamIndex);
                    if(echo.Mask==0 || !MapQuery.TryGetElevationTier(ref c.Map.Value,c.Cell(echo.Position),out var terrain)) continue;
                    if(terrain>ElevationTier.Shallows) echo.Mask &= ~IntelMask.Sonar;
                    if(echo.Mask==0) continue;
                    var contact=new Contact {Echo=echo,Terrain=terrain};
                    if((echo.Mask & IntelMask.Optical)!=0)
                    {
                        var id=EntityManager.GetComponentData<UnitIdentity>(entity);
                        contact.Domain=id.Domain; contact.Tier=id.Tier; contact.Role=id.Role;
                        contact.Structure=id.IsStructure; contact.Core=id.IsCommandCore;
                        contact.Health=EntityManager.GetComponentData<Health>(entity).Current;
                        contact.Elevation=EntityManager.GetComponentData<UnitPose>(entity).Elevation;
                        contact.Shield=EntityManager.HasComponent<EnergyShield>(entity);
                    }
                    o.Contacts.Add(contact);
                    influence.Threat[influence.Index(c.Cell(echo.Position))]++;
                    continue;
                }
                var identity=EntityManager.GetComponentData<UnitIdentity>(entity);
                var u=new FriendlyUnit {Entity=entity,Id=EntityManager.GetComponentData<SimId>(entity).Value,
                    Definition=c.Catalog.Value.GetByIndex(identity.CatalogIndex),Seat=owner.SeatIndex,
                    Pose=EntityManager.GetComponentData<UnitPose>(entity),Health=EntityManager.GetComponentData<Health>(entity).Current};
                c.Allies.Add(u);
                var cell=c.Cell(u.Pose.Position);
                influence.Friendly[influence.Index(cell)]++;
                if(u.Seat==c.Seat.SeatIndex)
                {
                    if(identity.IsCommandCore)
                    {
                        if(u.Id<homeCore) { homeCore=u.Id; o.Home=cell; }
                    }
                    else if(identity.IsUniversalFactory)
                        o.FactoryTier=(TechTier)math.max((int)o.FactoryTier,(int)c.Factory(u).BaseTier);
                    else if(!identity.IsStructure && u.Definition.Weapon.Mode!=WeaponMode.None)
                    { o.RoleCounts[(int)identity.Role]++; o.CombatCount++; }
                }
                float range=u.Definition.Combat.OpticalRange;
                int r=(int)math.ceil(range/o.CellSize);
                var observer=new float3(u.Pose.Position.x,u.Pose.Elevation+u.Definition.ChassisRadius,u.Pose.Position.y);
                for(int z=math.max(0,cell.y-r);z<=math.min(c.Map.Value.Size.y-1,cell.y+r);z++)
                for(int x=math.max(0,cell.x-r);x<=math.min(c.Map.Value.Size.x-1,cell.x+r);x++)
                {
                    var p=new int2(x,z); var center=c.Center(p);
                    if(MapQuery.TryGetSurfaceHeight(ref c.Map.Value,center,out float h) &&
                        IntelQuery.OpticalVisible(ref c.Map.Value,observer,new float3(center.x,h+.5f,center.y),range))
                        influence.See(p,c.Tick);
                }
            }
            c.Allies.Sort((a,b)=>a.Id.CompareTo(b.Id));
            o.Contacts.Sort(Contact.CompareObserved);
            o.Search=influence.Search(ref c.Map.Value,o.Home,math.hash(new uint2(c.Seed,c.Seat.SeatIndex)));
            float best=float.MaxValue;
            for(int i=0;i<c.Map.Value.MassDeposits.Length;i++)
            {
                var p=c.Map.Value.MassDeposits[i];
                float d=math.distancesq((float2)p,o.Home);
                if(d>=best || !influence.Visible(p,c.Tick) ||
                    c.Allies.Exists(a=>a.Definition.Identity.IsStructure && math.all(c.Cell(a.Pose.Position)==p)) ||
                    o.Contacts.Exists(contact=>(contact.Echo.Mask & IntelMask.Optical)!=0 &&
                        contact.Structure && math.all(c.Cell(contact.Echo.Position)==p))) continue;
                best=d; o.Deposit=p;
            }
            using var remains=wrecks.ToEntityArray(Allocator.Temp);
            foreach(var entity in remains)
            {
                var p=c.Cell(EntityManager.GetComponentData<UnitPose>(entity).Position);
                if(influence.Visible(p,c.Tick) && EntityManager.GetComponentData<Wreckage>(entity).MassValue>0)
                    c.Wrecks.Add((EntityManager.GetComponentData<SimId>(entity).Value,p));
            }
            c.Wrecks.Sort((a,b)=> {int d=math.distancesq((float2)a.cell,o.Home).CompareTo(math.distancesq((float2)b.cell,o.Home));
                return d!=0?d:a.id.CompareTo(b.id);});
            if(c.Wrecks.Count>0) o.Wreck=c.Wrecks[0].cell;
        }
    }
}

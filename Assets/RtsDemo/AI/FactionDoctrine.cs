using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public interface IFactionDoctrine
    {
        Faction Faction { get; }
        void Apply(in StrategicPlan plan, DoctrineContext context);
    }
    public sealed class FactionDoctrineRegistry
    {
        readonly Dictionary<Faction,IFactionDoctrine> doctrines = new();
        public void Register(IFactionDoctrine doctrine) => doctrines[doctrine.Faction] = doctrine;
        public bool TryGet(Faction faction,out IFactionDoctrine doctrine) => doctrines.TryGetValue(faction,out doctrine);
    }
    public struct FriendlyUnit
    {
        internal Entity Entity;
        public uint Id;
        public UnitDefinitionBlob Definition;
        public UnitPose Pose;
        public float Health;
        public byte Seat;
    }
    internal struct MoveProgress
    {
        internal float2 Position;
        internal uint Tick;
        internal bool Detour;
    }

    public sealed class DoctrineContext
    {
        internal EntityManager Manager;
        internal Entity Match;
        internal Dictionary<uint,MoveProgress> Movement;
        public BlobAssetReference<UnitCatalogBlob> Catalog;
        public BlobAssetReference<MapBlueprintBlob> Map;
        public SeatState Seat;
        public uint Tick, Seed;
        public StrategicObservation Observation;
        public readonly List<FriendlyUnit> Allies = new();
        public readonly List<(uint id,int2 cell,float2 position)> Wrecks = new();
        public DoctrineCommands Commands { get; internal set; }
        public int2 Cell(float2 pos) => (int2)math.floor(pos / Map.Value.CellSize);
        public float2 Center(int2 cell) => ((float2)cell + .5f) * Map.Value.CellSize;
        public UniversalFactoryState Factory(FriendlyUnit u) => Manager.GetComponentData<UniversalFactoryState>(u.Entity);
        public WorkAssignment Assignment(FriendlyUnit u) => Manager.GetComponentData<WorkAssignment>(u.Entity);
        internal bool Free(UnitDefinitionBlob def,float2 pos,uint ignoreOrder=0,uint ignoreActor=0)
        {
            if (!DomainMovement.CanPlace(ref Map.Value,pos,def.ChassisRadius,def.Identity,out _)) return false;
            foreach (var u in Allies)
                if (u.Id!=ignoreActor && DomainMovement.SharesMovementPlane(def.Identity.Domain,u.Definition.Identity.Domain) &&
                    math.distance(pos,u.Pose.Position)<def.ChassisRadius+u.Definition.ChassisRadius) return false;
            foreach (var o in Manager.GetBuffer<WorkOrder>(Match))
            {
                if (o.Id==ignoreOrder || o.Kind==WorkKind.Repair || o.Status>WorkStatus.Paused) continue;
                bool allied = Allies.Exists(a=>a.Seat==o.SeatIndex);
                if (allied && Catalog.Value.TryGetById(o.UnitId,out var other) &&
                    DomainMovement.SharesMovementPlane(def.Identity.Domain,other.Identity.Domain) &&
                    math.distance(pos,o.Position)<def.ChassisRadius+other.ChassisRadius) return false;
            }
            foreach (var contact in Observation.Contacts)
                if ((contact.Echo.Mask & IntelMask.Optical)!=0 &&
                    DomainMovement.SharesMovementPlane(def.Identity.Domain,contact.Domain) &&
                    math.distance(pos,contact.Echo.Position)<def.ChassisRadius+0.6f) return false;
            return true;
        }
    }
    internal static class DoctrinePlanning
    {
        internal static int2 ReachableGoal(DoctrineContext c,FriendlyUnit u,int2 target)
        {
            var start=c.Cell(u.Pose.Position);
            if(math.all(start==target)) return start;
            var id=u.Definition.Identity;
            var visited=new System.Collections.Generic.HashSet<int2> {start};
            var queue=new System.Collections.Generic.Queue<int2>();
            queue.Enqueue(start);
            int2 best=start;
            float distance=math.distancesq((float2)start,target);
            while(queue.Count>0)
            {
                var cell=queue.Dequeue();
                for(int i=0;i<4;i++)
                {
                    var next=cell+new int2(i==0?1:i==1?-1:0,i==2?1:i==3?-1:0);
                    if(!DomainMovement.CanCross(ref c.Map.Value,cell,next,id.Domain,id.Hover,id.IsAmphibious) ||
                        !visited.Add(next)) continue;
                    if(math.all(next==target)) return next;
                    float d=math.distancesq((float2)next,target);
                    if(d<distance) { best=next; distance=d; }
                    queue.Enqueue(next);
                }
            }
            return best;
        }

        // The simulation's distance field describes terrain. Give it the first straight
        // leg of an open route when friendly bodies obstruct the approach.
        internal static int2 Waypoint(DoctrineContext c,FriendlyUnit actor,int2 goal)
        {
            var start=c.Cell(actor.Pose.Position);
            var identity=actor.Definition.Identity;
            if(identity.Domain==CombatDomain.Air || identity.IsStructure || math.all(start==goal)) return goal;
            var blocked=new HashSet<int2>();
            bool congested=false;
            foreach(var ally in c.Allies)
            {
                if(ally.Id==actor.Id || !DomainMovement.SharesMovementPlane(identity.Domain,ally.Definition.Identity.Domain)) continue;
                var cell=c.Cell(ally.Pose.Position);
                if(math.all(cell==start))
                {
                    var dir=math.normalizesafe(ally.Pose.Position-actor.Pose.Position);
                    for(int i=0;i<4;i++)
                    {
                        var step=new int2(i==0?1:i==2?-1:0,i==1?1:i==3?-1:0);
                        if(math.dot(c.Center(start+step)-actor.Pose.Position,dir)>0) { blocked.Add(start+step); congested=true; }
                    }
                    continue;
                }
                blocked.Add(cell);
                if(math.cmax(math.abs(cell-start))<=2) congested=true;
            }
            if(!congested) return goal;
            var queue=new Queue<int2>();
            var parents=new Dictionary<int2,int2> { [start]=start };
            var nearest=start;
            float best=math.distancesq((float2)start,goal);
            queue.Enqueue(start);
            while(queue.Count>0 && best>0)
            {
                var cell=queue.Dequeue();
                for(int i=0;i<4;i++)
                {
                    var next=cell+new int2(i==0?1:i==2?-1:0,i==1?1:i==3?-1:0);
                    if(blocked.Contains(next) || parents.ContainsKey(next) ||
                        !DomainMovement.CanCross(ref c.Map.Value,cell,next,identity.Domain,identity.Hover,identity.IsAmphibious)) continue;
                    parents.Add(next,cell);
                    queue.Enqueue(next);
                    float distance=math.distancesq((float2)next,goal);
                    if(distance<best) {nearest=next;best=distance;}
                }
            }
            var turn=nearest;
            for(var cell=nearest; !math.all(cell==start); cell=parents[cell])
            {
                var parent=parents[cell];
                if(!math.all(parent==start) && !math.all(cell-parent==parent-parents[parent])) turn=parent;
            }
            return turn;
        }

        internal static void ManagePower(StrategicPlan p,DoctrineContext c,ushort generatorId=109)
        {
            var economy=c.Observation.Economy;
            bool resumed=false;
            bool generatorPending=Pending(c,generatorId);
            foreach(var u in c.Allies)
            {
                if(u.Seat!=c.Seat.SeatIndex || !c.Manager.HasComponent<EnergyConsumer>(u.Entity)) continue;
                var consumer=c.Manager.GetComponentData<EnergyConsumer>(u.Entity);
                if(consumer.Paused==p.Recovery || !p.Recovery &&
                    (generatorPending || resumed || economy.EnergyGeneration-economy.PendingRecoveryEnergyDemand<u.Definition.Economy.EnergyUpkeep)) continue;
                consumer.Paused=p.Recovery;
                c.Manager.SetComponentData(u.Entity,consumer);
                c.Commands.Emit(p.Recovery?AiEventKind.DemandPaused:AiEventKind.DemandResumed,u.Id);
                resumed=!p.Recovery;
            }
            var orders=c.Manager.GetBuffer<WorkOrder>(c.Match);
            for(int i=0;i<orders.Length;i++)
            {
                var order=orders[i];
                if(order.SeatIndex!=c.Seat.SeatIndex || order.Status>WorkStatus.Paused) continue;
                bool pause=p.Recovery;
                if(pause && order.UnitId==generatorId && !economy.EnergyStalled) continue;
                if(pause==(order.Status==WorkStatus.Paused)) continue;
                if(!pause && generatorPending)
                {
                    if(order.UnitId!=generatorId || !c.Catalog.Value.TryGetById(generatorId,out var generator)) continue;
                    var builder=c.Allies.Find(unit=>unit.Id==order.ProducerId);
                    float power=builder.Definition.Economy.BuildPower;
                    if(power<=0) continue;
                    float seconds=(1-order.Progress)*generator.Combat.BuildTime/power;
                    float surplus=math.max(0,economy.EnergyGeneration-economy.PendingRecoveryEnergyDemand);
                    float reserve=(1-order.Progress)*generator.Combat.EnergyCost-seconds*surplus;
                    if(economy.EnergyStored<math.min(economy.EnergyStorageCap,reserve)) continue;
                }
                if(!pause && (resumed || economy.EnergyStored<40 && economy.EnergyGeneration<=economy.PendingRecoveryEnergyDemand)) continue;
                order.Status=pause?WorkStatus.Paused:WorkStatus.Active;
                orders[i]=order;
                c.Commands.Emit(pause?AiEventKind.DemandPaused:AiEventKind.DemandResumed,order:order.Id);
                resumed=!pause;
            }
        }

        internal static bool Has(DoctrineContext c,ushort id)
        {
            if(c.Allies.Exists(u=>u.Seat==c.Seat.SeatIndex && u.Definition.Identity.UnitId==id)) return true;
            foreach(var o in c.Manager.GetBuffer<WorkOrder>(c.Match))
                if(o.SeatIndex==c.Seat.SeatIndex && o.UnitId==id && o.Status<=WorkStatus.Paused) return true;
            return false;
        }

        internal static bool Active(DoctrineContext c,FriendlyUnit u,out WorkOrder order)
        {
            uint id=c.Assignment(u).OrderId;
            foreach(var o in c.Manager.GetBuffer<WorkOrder>(c.Match))
                if(o.Id==id && o.Status<=WorkStatus.Paused) { order=o; return true; }
            order=default;
            return false;
        }

        internal static bool Pending(DoctrineContext c,ushort id)
        {
            foreach(var order in c.Manager.GetBuffer<WorkOrder>(c.Match))
                if(order.SeatIndex==c.Seat.SeatIndex && order.UnitId==id && order.Status<=WorkStatus.Paused) return true;
            return false;
        }

        internal static bool Site(DoctrineContext c,FriendlyUnit actor,UnitDefinitionBlob product,out float2 position)
        {
            position=default;
            float best=float.MaxValue;
            float range=actor.Definition.Economy.WorkRange;
            int radius=(int)math.ceil(range/c.Map.Value.CellSize);
            for(int y=-radius;y<=radius;y++)
            for(int x=-radius;x<=radius;x++)
            {
                var cell=c.Cell(actor.Pose.Position)+new int2(x,y);
                var pos=c.Center(cell);
                float d=math.distance(pos,actor.Pose.Position);
                if(d>range || !c.Free(product,pos)) continue;
                if(product.Identity.IsUniversalFactory && MapQuery.TryGetElevationTier(ref c.Map.Value,cell,out var terrain)
                    && terrain<=ElevationTier.Shallows) d-=range;
                if(d>=best) continue;
                best=d; position=pos;
            }
            return best<float.MaxValue;
        }

        internal static int Utility(StrategicPlan p,UnitDefinitionBlob def) =>
            8*p.RoleWeights[(int)def.Identity.Role]+(int)def.Identity.Tier+
            ((((int)p.Domains & (1<<(int)def.Identity.Domain))!=0)?4:0);

    }
}

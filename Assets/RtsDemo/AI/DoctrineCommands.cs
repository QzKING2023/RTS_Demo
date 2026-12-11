using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public sealed class DoctrineCommands
    {
        readonly DoctrineContext c;
        internal DoctrineCommands(DoctrineContext context) { c=context; }
        uint NextId()
        {
            uint id=0;
            foreach(var o in c.Manager.GetBuffer<WorkOrder>(c.Match)) id=math.max(id,o.Id);
            foreach(var r in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match)) id=math.max(id,r.NewOrderId);
            return checked(id+1);
        }
        internal void Emit(AiEventKind kind,uint actor=0,uint order=0,UnitDefinitionBlob def=default,
            float2? pos=null,FactoryModuleKind module=0,TechTier tier=0,AiObjectiveKind? objective=null)
        {
            var events=c.Manager.GetBuffer<AiDoctrineEvent>(c.Match);
            events.Add(new AiDoctrineEvent { Sequence=(uint)events.Length+1, Tick=c.Tick,
                MatchTimeSeconds=c.Tick/(double)MatchState.TickRate,SeatIndex=c.Seat.SeatIndex,TeamIndex=c.Seat.TeamIndex,
                Faction=c.Seat.Faction,EventKind=kind,ActorSimId=actor,OrderId=order,UnitId=def.Identity.UnitId,
                Role=def.Identity.Role,Domains=def.Identity.UnitId==0?0:(CombatDomainMask)(1<<(int)def.Identity.Domain),
                TechTier=tier==0?def.Identity.Tier:tier,FactoryModule=module,Position=pos.GetValueOrDefault(),
                TargetCell=c.Cell(pos.GetValueOrDefault()),Objective=objective.GetValueOrDefault(),
                ValidFields=(actor==0?0:AiEventFields.Actor)|(order==0?0:AiEventFields.Order)|
                (pos.HasValue?AiEventFields.Location:0)|(module==0?0:AiEventFields.Module)|
                (tier!=0||def.Identity.UnitId!=0?AiEventFields.Tier:0)|(def.Identity.UnitId==0?0:AiEventFields.Product)|
                (objective.HasValue?AiEventFields.Objective:0) });
        }
        public void Move(FriendlyUnit actor,int2 goal,AiObjectiveKind objective)
        {
            if(actor.Seat!=c.Seat.SeatIndex) return;
            var previous=c.Manager.GetComponentData<LandOrder>(actor.Entity);
            if(previous.HasGoal && math.all(previous.GoalCell==goal)) return;
            c.Manager.SetComponentData(actor.Entity,new LandOrder {HasGoal=true,GoalCell=goal});
            Emit(AiEventKind.ObjectiveAssigned,actor.Id,pos:c.Center(goal),objective:objective);
        }
        public void Work(FriendlyUnit actor,WorkKind kind,UnitDefinitionBlob def,float2 pos,uint target=0,
            WorkStatus status=WorkStatus.Active)
        {
            if(actor.Seat!=c.Seat.SeatIndex) return;
            uint id=NextId();
            c.Manager.GetBuffer<WorkOrder>(c.Match).Add(new WorkOrder {Id=id,SeatIndex=actor.Seat,Kind=kind,
                TargetId=target,ProducerId=actor.Id,UnitId=def.Identity.UnitId,Position=pos,Status=status});
            c.Manager.SetComponentData(actor.Entity,new WorkAssignment {OrderId=id});
            Emit(kind==WorkKind.Construction?AiEventKind.ConstructionOrdered:kind==WorkKind.Repair?
                AiEventKind.RepairOrdered:AiEventKind.ProductionOrdered,actor.Id,id,def,pos);
            if(status==WorkStatus.Paused) Emit(AiEventKind.DemandPaused,actor.Id,id);
        }
        public void Retool(FriendlyUnit actor,UnitDefinitionBlob def,float2 pos,TechTier tier=0,bool relocated=false)
        {
            if(actor.Seat!=c.Seat.SeatIndex) return;
            var module=def.Identity.UnitId==0?FactoryModuleKind.None:UniversalFactoryMath.ModuleForDomain(def.Identity.Domain);
            uint id=def.Identity.UnitId==0?0:NextId();
            c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match).Add(new FactoryRetoolCommand {
                FactorySimId=actor.Id,NewOrderId=id,TargetModule=module,TargetUnitId=def.Identity.UnitId,
                UpgradeBaseTier=tier,ExitPosition=pos});
            Emit(tier!=0?AiEventKind.TierRequested:relocated?AiEventKind.ExitRelocated:
                c.Factory(actor).ActiveModule==module?AiEventKind.ProductionOrdered:AiEventKind.FactoryRetooled,
                actor.Id,id,def,pos,module,tier);
        }
        public void Reclaim(FriendlyUnit actor,uint wreck,int2 cell)
        {
            if(actor.Seat!=c.Seat.SeatIndex || c.Assignment(actor).WreckId==wreck) return;
            c.Manager.SetComponentData(actor.Entity,new WorkAssignment {WreckId=wreck});
            Emit(AiEventKind.ReclaimAssigned,actor.Id,pos:c.Center(cell));
        }
    }
}

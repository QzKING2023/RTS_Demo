using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public sealed class LatticeFactionDoctrine : IFactionDoctrine
    {
        public Faction Faction=>Faction.Lattice;
        static LatticeConnection Connection(DoctrineContext c,FriendlyUnit u) =>
            c.Manager.GetComponentData<LatticeConnection>(u.Entity);

        public void Apply(in StrategicPlan plan,DoctrineContext c)
        {
            DoctrinePlanning.ManagePower(plan,c,209);
            foreach(var u in c.Allies)
            {
                if(u.Seat!=c.Seat.SeatIndex) continue;
                var id=u.Definition.Identity;
                if(id.IsColonizerPod) Deploy(plan,c,u);
                else if(id.UnitId==208 && !Connection(c,u).Disconnected) Produce(plan,c,u);
                else if(id.UnitId==201 || id.UnitId==211 || id.UnitId==206) Build(plan,c,u);
                else if(!id.IsStructure)
                    c.Commands.Move(u,DoctrinePlanning.ReachableGoal(c,u,plan.ObjectiveCell),plan.Objective);
            }
        }

        static bool Anchored(DoctrineContext c,float2 position)
        {
            foreach(var anchor in c.Allies)
                if(anchor.Seat==c.Seat.SeatIndex && LatticeNetwork.Backbone(anchor.Definition.Identity.NodeKind) &&
                    !Connection(c,anchor).Disconnected && LatticeNetwork.CanLink(ref c.Map.Value,anchor.Pose.Position,position)) return true;
            return false;
        }

        static void Build(StrategicPlan p,DoctrineContext c,FriendlyUnit u)
        {
            if(DoctrinePlanning.Active(c,u,out _)) return;
            bool engineer=u.Definition.Identity.UnitId==206;
            var econ=c.Observation.Economy;
            if(engineer && econ.MassGeneration==0 && econ.MassStored<35 && c.Wrecks.Count>0)
            {
                var wreck=c.Wrecks[0];
                c.Commands.Reclaim(u,wreck.id,wreck.cell);
                c.Commands.Move(u,DoctrinePlanning.ReachableGoal(c,u,wreck.cell),AiObjectiveKind.Contest);
                return;
            }
            ushort id=0;
            int2 goal=p.Deposit??p.ObjectiveCell;
            if(p.Shield && !DoctrinePlanning.Has(c,210)) id=210;
            else if(!DoctrinePlanning.Has(c,209) || (p.Power || econ.EnergyGeneration<36) &&
                (p.Recovery || DoctrinePlanning.Has(c,208)) && !DoctrinePlanning.Pending(c,209)) id=209;
            else if(p.Recovery) return;
            else if(p.Deposit.HasValue && Anchored(c,c.Center(goal)) && !DoctrinePlanning.Pending(c,207) &&
                (engineer || math.distance(c.Center(goal),u.Pose.Position)<=u.Definition.Economy.WorkRange)) id=207;
            else if(!DoctrinePlanning.Has(c,208)) id=208;
            else
            {
                bool reconnect=false;
                foreach(var ally in c.Allies)
                {
                    if(ally.Seat!=u.Seat) continue;
                    if(ally.Definition.Identity.NodeKind!=LatticeNodeKind.None && Connection(c,ally).Disconnected)
                    { goal=c.Cell(ally.Pose.Position); reconnect=true; break; }
                    if(ally.Health<ally.Definition.Combat.MaxHealth && math.distance(ally.Pose.Position,u.Pose.Position)<=u.Definition.Economy.WorkRange)
                    { c.Commands.Work(u,WorkKind.Repair,ally.Definition,ally.Pose.Position,ally.Id); return; }
                }
                if((!engineer && !reconnect) || DoctrinePlanning.Pending(c,213)) return;
                if(!Anchored(c,c.Center(goal))) id=213;
                else if(engineer && !p.Deposit.HasValue && !DoctrinePlanning.Pending(c,208) &&
                    !c.Allies.Exists(a=>a.Seat==u.Seat && a.Definition.Identity.UnitId==208 &&
                        math.distance(a.Pose.Position,c.Center(goal))<=LatticeNetwork.LinkRange)) id=208;
                else return;
            }
            if(!c.Catalog.Value.TryGetById(id,out var def)) return;
            float2 position;
            if(id==207) position=c.Center(goal);
            else if(id==213)
            {
                if(!FirstRelay(c,def,goal,out position)) return;
            }
            else
            {
                var origin=engineer && id==208 && DoctrinePlanning.Has(c,208)?goal:c.Cell(u.Pose.Position);
                float best=float.MaxValue;
                position=default;
                for(int y=-2;y<=2;y++)
                for(int x=-2;x<=2;x++)
                {
                    var cell=origin+new int2(x,y);
                    var site=c.Center(cell);
                    float d=math.distancesq(site,c.Center(origin));
                    if(d>=best || !engineer && math.distance(site,u.Pose.Position)>u.Definition.Economy.WorkRange ||
                        c.Observation.Deposits.Contains(cell) || !c.Free(def,site) || !Anchored(c,site)) continue;
                    position=site;best=d;
                }
                if(best==float.MaxValue) return;
            }
            if(math.distance(position,u.Pose.Position)>u.Definition.Economy.WorkRange || math.all(c.Cell(position)==c.Cell(u.Pose.Position)))
            {
                if(engineer)
                {
                    int2 target=c.Cell(position);
                    float nearest=float.MaxValue;
                    int2 approach=default;
                    for(int y=-1;y<=1;y++)
                    for(int x=-1;x<=1;x++)
                    {
                        var stance=target+new int2(x,y);
                        if(x==0 && y==0 || !c.Free(u.Definition,c.Center(stance),ignoreActor:u.Id) ||
                            !math.all(DoctrinePlanning.ReachableGoal(c,u,stance)==stance)) continue;
                        float distance=math.distancesq(u.Pose.Position,c.Center(stance));
                        if(distance<nearest) {nearest=distance; approach=stance;}
                    }
                    if(nearest<float.MaxValue) c.Commands.Move(u,approach,AiObjectiveKind.Contest,c.Center(approach));
                }
                return;
            }
            if(!c.Free(def,position)) return;
            c.Commands.Move(u,c.Cell(u.Pose.Position),AiObjectiveKind.Defend);
            float draw=def.Combat.EnergyCost*u.Definition.Economy.BuildPower/def.Combat.BuildTime;
            bool defer=id==209 && p.Recovery && econ.PendingRecoveryEnergyDemand+draw>econ.EnergyGeneration;
            c.Commands.Work(u,WorkKind.Construction,def,position,status:defer?WorkStatus.Paused:WorkStatus.Active);
        }

        static bool FirstRelay(DoctrineContext c,UnitDefinitionBlob relay,int2 target,out float2 position)
        {
            var queue=new Queue<(float2 pos,int2 first,bool root)>();
            var seen=new HashSet<int2>();
            foreach(var u in c.Allies)
                if(u.Seat==c.Seat.SeatIndex && LatticeNetwork.Backbone(u.Definition.Identity.NodeKind) && !Connection(c,u).Disconnected)
                    queue.Enqueue((u.Pose.Position,default,true));
            int radius=(int)math.ceil(LatticeNetwork.LinkRange/c.Map.Value.CellSize);
            while(queue.Count>0)
            {
                var node=queue.Dequeue();
                if(!node.root && LatticeNetwork.CanLink(ref c.Map.Value,node.pos,c.Center(target)))
                { position=c.Center(node.first);return true; }
                for(int y=-radius;y<=radius;y++)
                for(int x=-radius;x<=radius;x++)
                {
                    var cell=c.Cell(node.pos)+new int2(x,y);
                    var pos=c.Center(cell);
                    if(seen.Contains(cell) || c.Observation.Deposits.Contains(cell) ||
                        !LatticeNetwork.CanLink(ref c.Map.Value,node.pos,pos) || !c.Free(relay,pos)) continue;
                    seen.Add(cell);
                    queue.Enqueue((pos,node.root?cell:node.first,false));
                }
            }
            position=default;return false;
        }

        static FriendlyUnit ForwardGate(DoctrineContext c)
        {
            FriendlyUnit best=default;
            int hops=1;
            foreach(var u in c.Allies)
                if(u.Seat==c.Seat.SeatIndex && u.Definition.Identity.UnitId==208 && Connection(c,u).Hops>hops)
                {best=u;hops=Connection(c,u).Hops;}
            return best;
        }

        static void Deploy(StrategicPlan p,DoctrineContext c,FriendlyUnit pod)
        {
            var gate=ForwardGate(c);
            if(gate.Id==0 || !c.Catalog.Value.TryGetById(211,out var core)) return;
            float best=float.MaxValue;
            int2 site=default;
            for(int y=-2;y<=2;y++)
            for(int x=-2;x<=2;x++)
            {
                var cell=c.Cell(gate.Pose.Position)+new int2(x,y);
                var pos=c.Center(cell);
                float d=math.distancesq(pos,pod.Pose.Position);
                if(d>=best || !MapQuery.TryGetElevationTier(ref c.Map.Value,cell,out var terrain) || terrain<ElevationTier.Plains ||
                    !c.Free(core,pos,ignoreActor:pod.Id) || !LatticeNetwork.CanLink(ref c.Map.Value,pos,gate.Pose.Position) ||
                    !math.all(DoctrinePlanning.ReachableGoal(c,pod,cell)==cell)) continue;
                best=d;site=cell;
            }
            if(best==float.MaxValue) return;
            if(math.all(site==c.Cell(pod.Pose.Position)) && c.Free(core,pod.Pose.Position,ignoreActor:pod.Id) &&
                LatticeNetwork.CanLink(ref c.Map.Value,pod.Pose.Position,gate.Pose.Position))
                c.Manager.GetBuffer<DeploySubCoreCommand>(c.Match).Add(new DeploySubCoreCommand {SeatIndex=pod.Seat,PodId=pod.Id});
            else c.Commands.Move(pod,site,p.Objective,c.Center(site));
        }

        static void Produce(StrategicPlan p,DoctrineContext c,FriendlyUnit u)
        {
            if(p.Recovery) return;
            if(DoctrinePlanning.Active(c,u,out var active))
            {
                if(active.Kind==WorkKind.Production && active.Progress>=1 && c.Catalog.Value.TryGetById(active.UnitId,out var blocked) &&
                    !c.Free(blocked,active.Position,active.Id) && DoctrinePlanning.Site(c,u,blocked,out var alternate))
                {
                    var orders=c.Manager.GetBuffer<WorkOrder>(c.Match);
                    for(int i=0;i<orders.Length;i++)
                    {
                        if(orders[i].Id!=active.Id) continue;
                        active.Position=alternate;
                        orders[i]=active;
                        c.Commands.Emit(AiEventKind.ExitRelocated,u.Id,active.Id,blocked,alternate);
                        break;
                    }
                }
                return;
            }
            var gate=c.Manager.GetComponentData<WarGateState>(u.Entity);
            bool forward=ForwardGate(c).Id!=0 && !DoctrinePlanning.Has(c,212);
            var tier=forward && p.TargetTier<TechTier.T2?TechTier.T2:p.TargetTier;
            if(gate.Tier<tier && (forward || c.Observation.CombatCount>=2))
            {
                c.Commands.Work(u,WorkKind.GateUpgrade,u.Definition,u.Pose.Position,upgrade:(TechTier)((int)gate.Tier+1));
                return;
            }
            ushort required=!DoctrinePlanning.Has(c,206)?(ushort)206:forward?(ushort)212:(ushort)0;
            int best=int.MinValue;
            UnitDefinitionBlob product=default;
            float2 exit=default;
            for(int i=0;i<c.Catalog.Value.Count;i++)
            {
                var def=c.Catalog.Value.GetByIndex(i);
                var id=def.Identity;
                if(id.Faction!=Faction.Lattice || id.IsStructure || id.Tier>gate.Tier ||
                    (required!=0?id.UnitId!=required:def.Weapon.Mode==WeaponMode.None)) continue;
                int score=DoctrinePlanning.Utility(p,def);
                if(score<best || score==best && id.UnitId>=product.Identity.UnitId || !DoctrinePlanning.Site(c,u,def,out var site)) continue;
                best=score;product=def;exit=site;
            }
            if(best!=int.MinValue) c.Commands.Work(u,WorkKind.Production,product,exit);
        }
    }
}

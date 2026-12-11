using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public sealed class AmalgamFactionDoctrine : IFactionDoctrine
    {
        public Faction Faction => Faction.Amalgam;
        public void Apply(in StrategicPlan plan,DoctrineContext c)
        {
            int mothers=0;
            foreach(var ally in c.Allies)
                if(ally.Seat==c.Seat.SeatIndex && ally.Definition.Identity.IsCommandCore) mothers++;
            var claimed=new HashSet<int2>();
            foreach(var u in c.Allies)
            {
                var identity=u.Definition.Identity;
                if(u.Seat!=c.Seat.SeatIndex || identity.IsStructure) continue;
                if(!identity.IsCommandCore)
                {
                    c.Commands.Move(u,DoctrinePlanning.ReachableGoal(c,u,plan.ObjectiveCell),plan.Objective);
                    continue;
                }
                var state=c.Manager.GetComponentData<MotherMassState>(u.Entity);
                PlanFission(plan,c,u,state,claimed,ref mothers);
                MoveMother(plan,c,u,state);
            }
        }

        void PlanFission(StrategicPlan plan,DoctrineContext c,FriendlyUnit u,MotherMassState state,
            HashSet<int2> claimed,ref int mothers)
        {
            float spare=state.CurrentMass-MotherMassRules.Floor(state.CurrentTier);
            if(!c.Catalog.Value.TryGetById(307,out var cyst)) return;
            bool hasIncome=c.Allies.Exists(a=>a.Seat==u.Seat && a.Definition.Identity.IsSiphonCyst &&
                c.Manager.GetComponentData<SiphonCystState>(a.Entity).ParentMotherId==u.Id);
            foreach(var deposit in c.Observation.Deposits)
            {
                if(spare<cyst.Combat.MassCost || claimed.Contains(deposit) || !c.Free(cyst,c.Center(deposit))) continue;
                Queue(c,u,cyst,deposit);
                claimed.Add(deposit);
                return;
            }
            if(state.IsDegenerated) return;
            if(mothers==1 && spare>=MotherMassRules.T2Mass+cyst.Combat.MassCost &&
                c.Catalog.Value.TryGetById(301,out var child))
            {
                child.ChassisRadius=MotherMassRules.Radius(MotherMassRules.T2Mass);
                if(Site(c,u,child,out var destination))
                {
                    Queue(c,u,child,destination,MotherMassRules.T2Mass);
                    mothers++;
                    return;
                }
            }
            if(mothers==1 && c.Observation.CombatCount>=4 && hasIncome && spare<MotherMassRules.T2Mass+cyst.Combat.MassCost) return;
            float budget=hasIncome?spare:spare-cyst.Combat.MassCost;
            int best=int.MinValue;
            UnitDefinitionBlob product=default;
            int2 exit=default;
            for(int i=0;i<c.Catalog.Value.Count;i++)
            {
                var def=c.Catalog.Value.GetByIndex(i);
                var id=def.Identity;
                if(id.Faction!=Faction || id.IsCommandCore || id.IsStructure || id.Tier>state.CurrentTier || def.Combat.MassCost>budget) continue;
                int score=DoctrinePlanning.Utility(plan,def);
                if(score<best || score==best && id.UnitId>=product.Identity.UnitId || !Site(c,u,def,out var cell)) continue;
                best=score; product=def; exit=cell;
            }
            if(best!=int.MinValue) Queue(c,u,product,exit);
        }

        static void MoveMother(StrategicPlan plan,DoctrineContext c,FriendlyUnit u,MotherMassState state)
        {
            var identity=u.Definition.Identity;
            int2 goal=plan.ObjectiveCell;
            var objective=plan.Objective;
            if(state.IsDegenerated)
            {
                goal=c.Observation.Home;
                int2 here=c.Cell(u.Pose.Position);
                float best=float.NegativeInfinity;
                for(int y=-3;y<=3;y++)
                for(int x=-3;x<=3;x++)
                {
                    var cell=here+new int2(x,y);
                    if(!DomainMovement.CanOccupy(ref c.Map.Value,cell,identity.Domain,identity.Hover,identity.IsAmphibious)) continue;
                    float safety=10000;
                    foreach(var contact in c.Observation.Contacts)
                        safety=math.min(safety,math.distancesq(c.Center(cell),contact.Echo.Position));
                    float score=safety-math.distancesq((float2)cell,here)*.1f;
                    if(score>best) {best=score; goal=cell;}
                }
                objective=AiObjectiveKind.Defend;
            }
            float2? feedPoint=null;
            float distance=float.MaxValue;
            foreach(var wreck in c.Wrecks)
            {
                float d=math.distancesq(c.Center(wreck.cell),u.Pose.Position);
                if(d>=distance || state.IsDegenerated && c.Observation.Influence.Threat[c.Observation.Influence.Index(wreck.cell)]>0) continue;
                if(!math.all(DoctrinePlanning.ReachableGoal(c,u,wreck.cell)==wreck.cell)) continue;
                feedPoint=wreck.position;distance=d;goal=wreck.cell;objective=AiObjectiveKind.Contest;
            }
            c.Commands.Move(u,DoctrinePlanning.ReachableGoal(c,u,goal),objective,feedPoint);
        }

        static bool Site(DoctrineContext c,FriendlyUnit mother,UnitDefinitionBlob product,out int2 cell)
        {
            var origin=c.Cell(mother.Pose.Position);
            // Prefer a separate deployment site for a second assassination target.
            int radius=product.Identity.IsCommandCore?2:1;
            for(int r=radius;r<=radius+2;r++)
            for(int y=-r;y<=r;y++)
            for(int x=-r;x<=r;x++)
            {
                cell=origin+new int2(x,y);
                if(math.max(math.abs(x),math.abs(y))!=r || math.any(cell<0) || math.any(cell>=c.Map.Value.Size) || !c.Observation.Influence.Visible(cell,c.Tick)) continue;
                if(c.Free(product,c.Center(cell))) return true;
            }
            cell=default;return false;
        }

        static void Queue(DoctrineContext c,FriendlyUnit mother,UnitDefinitionBlob def,int2 cell,float split=0)
        {
            c.Manager.GetBuffer<AmalgamFissionCommand>(c.Match).Add(new AmalgamFissionCommand {
                MotherSimId=mother.Id,Sequence=c.Tick,UnitId=def.Identity.UnitId,SpawnCell=cell,SplitMass=split,ProtectTierFloor=1});
            if(split==0) c.Commands.Emit(AiEventKind.ProductionOrdered,mother.Id,def:def,pos:c.Center(cell));
        }
    }
}

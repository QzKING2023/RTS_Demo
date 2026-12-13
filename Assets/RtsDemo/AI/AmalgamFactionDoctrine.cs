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

        internal sealed class Budget : SeatBudget
        {
            readonly Dictionary<uint, float> mothers = new();

            internal Budget(DoctrineContext context) : base(context) { }
            protected override bool Producer(UnitIdentity id) => id.IsMotherMass;

            internal override void Prepare()
            {
                base.Prepare();
                foreach (var unit in c.Allies)
                {
                    if (unit.Seat != c.Seat.SeatIndex || !unit.Definition.Identity.IsMotherMass) continue;
                    var mother = c.Manager.GetComponentData<MotherMassState>(unit.Entity);
                    mothers.Add(unit.Id, mother.CurrentMass - MotherMassRules.Floor(mother.CurrentTier));
                }
                foreach (var queued in c.Manager.GetBuffer<AmalgamFissionCommand>(c.Match))
                    if (c.Catalog.Value.TryGetById(queued.UnitId, out var product))
                        ReserveFission(queued.MotherSimId, product, queued.SpawnCell, queued.SplitMass);
            }

            protected override float Extraction(FriendlyUnit unit)
            {
                if (!unit.Definition.Identity.IsSiphonCyst) return 0;
                var cyst = c.Manager.GetComponentData<SiphonCystState>(unit.Entity);
                return math.all(cyst.DepositCell == c.Cell(unit.Pose.Position)) &&
                    c.Allies.Exists(u => u.Seat == unit.Seat && u.Id == cyst.ParentMotherId) ? base.Extraction(unit) : 0;
            }

            internal float SpareMass(uint motherId) => mothers[motherId];

            internal float MotherIncome(uint motherId)
            {
                float rate = 0;
                foreach (var unit in c.Allies)
                    if (unit.Seat == c.Seat.SeatIndex && unit.Definition.Identity.IsSiphonCyst &&
                        c.Manager.GetComponentData<SiphonCystState>(unit.Entity).ParentMotherId == motherId)
                        rate += Extraction(unit);
                return rate;
            }

            internal bool ReserveFission(uint motherId, UnitDefinitionBlob product, int2 cell, float split)
            {
                if (!mothers.TryGetValue(motherId, out float spare)) return false;
                float cost = product.Identity.IsCommandCore ? split : product.Combat.MassCost;
                if (cost < MotherMassRules.T1Mass || spare < cost) return false;
                mothers[motherId] = spare - cost;
                Count(product, true);
                if (product.Identity.IsCommandCore) product.ChassisRadius = MotherMassRules.Radius(split);
                c.ReserveSite(product, c.Center(cell));
                return true;
            }
        }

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
                    if(c.Large) c.Maneuver(u,plan);
                    else DoctrinePlanning.Dispatch(plan, c, u);
                    continue;
                }
                var state=c.Manager.GetComponentData<MotherMassState>(u.Entity);
                PlanFission(plan,c,u,state,claimed,ref mothers);
                if(!c.Large || c.AssaultTick!=0 && c.Tick-c.AssaultTick>=60*MatchState.TickRate || state.IsDegenerated)
                    MoveMother(plan,c,u,state);
            }
        }

        void PlanFission(StrategicPlan plan,DoctrineContext c,FriendlyUnit u,MotherMassState state,
            HashSet<int2> claimed,ref int mothers)
        {
            float spare=c.Large ? state.CurrentMass-MotherMassRules.Floor(state.CurrentTier) : ((Budget)c.Budget).SpareMass(u.Id);
            if(!c.Catalog.Value.TryGetById(307,out var cyst)) return;
            float income = c.Large ? 0 : ((Budget)c.Budget).MotherIncome(u.Id);
            bool hasIncome=c.Large ? c.Allies.Exists(a=>a.Seat==u.Seat && a.Definition.Identity.IsSiphonCyst &&
                c.Manager.GetComponentData<SiphonCystState>(a.Entity).ParentMotherId==u.Id) : income > 0;
            int cysts=0;
            // A child needs its own cyst reserve above the new tier floor.
            float splitMass=MotherMassRules.T2Mass+cyst.Combat.MassCost;
            if(c.Large)
            {
                foreach(var ally in c.Allies)
                    if(ally.Seat==u.Seat && ally.Definition.Identity.IsSiphonCyst &&
                        c.Manager.GetComponentData<SiphonCystState>(ally.Entity).ParentMotherId==u.Id) cysts++;
            }
            foreach(var deposit in c.Observation.Deposits)
            {
                if (!c.Large && hasIncome && (!plan.Expand || plan.HasUrgentNeed)) break;
                if(c.Large && (cysts>=(u.Id==c.HomeCoreId || mothers>=c.Macro.MothersPerSeat?2:1) || !c.InExpansionArea(deposit))) continue;
                if(spare<cyst.Combat.MassCost || claimed.Contains(deposit) || !c.Free(cyst,c.Center(deposit))) continue;
                Queue(c,u,cyst,deposit);
                claimed.Add(deposit);
                return;
            }
            if(state.IsDegenerated) return;
            bool expand=c.Large ? !c.Endgame && mothers<c.Macro.MothersPerSeat : !plan.HasUrgentNeed;
            if(expand && spare>=splitMass &&
                c.Catalog.Value.TryGetById(301,out var child))
            {
                child.ChassisRadius=MotherMassRules.Radius(splitMass);
                if(Site(c,u,child,out var destination,c.Large?claimed:null))
                {
                    Queue(c,u,child,destination,splitMass);
                    if(c.Large) claimed.Add(destination);
                    mothers++;
                    return;
                }
            }
            if(c.Large && expand && mothers<2 && hasIncome && spare<splitMass) return;
            if(c.Large && c.MobileCount>=c.ProductionLimit) return;
            float budget=hasIncome?spare:spare-cyst.Combat.MassCost;
            // The founding mother keeps splitting while fielding inexpensive troops.
            // Other mothers can spend their entire surplus on the combat roster.
            bool breeder=c.Large && expand && u.Id==c.HomeCoreId;
            int batch=c.Large && !breeder ? math.min(3,c.ProductionLimit-c.MobileCount) : 1;
            if(breeder) budget=math.min(budget,35f);
            for(int n=0;n<batch;n++)
            {
                bool save = false;
                int best=int.MinValue;
                UnitDefinitionBlob product=default;
                int2 exit=default;
                for(int i=0;i<c.Catalog.Value.Count;i++)
                {
                    var def=c.Catalog.Value.GetByIndex(i);
                    var id=def.Identity;
                    if(id.Faction!=Faction || id.IsCommandCore || id.IsStructure) continue;
                    if (!c.Large && !SeatBudget.IsCombat(def)) continue;
                    if (id.Tier > state.CurrentTier || def.Combat.MassCost > budget)
                    {
                        if (income > 0 && plan.UrgentNeed(id.Role) > 0 &&
                            CanGrow(state.CurrentTier, spare, income, def) && Site(c, u, def, out _)) save = true;
                        continue;
                    }
                    if(c.Endgame && id.UnitId!=(u.Id==c.HomeCoreId?312:305)) continue;
                    int score=DoctrinePlanning.Utility(plan,def);
                    if(score<best || score==best && id.UnitId>=product.Identity.UnitId || !Site(c,u,def,out var cell,c.Large?claimed:null)) continue;
                    best=score; product=def; exit=cell;
                }
                if(best==int.MinValue || save && plan.UrgentNeed(product.Identity.Role) == 0) break;
                Queue(c,u,product,exit,ordinal:(uint)n);
                if(c.Large) claimed.Add(exit);
                budget-=product.Combat.MassCost;
            }
        }

        static bool CanGrow(TechTier current, float spare, float income, UnitDefinitionBlob product)
        {
            // Look ahead one product's nominal work interval. Growing through a
            // threshold also raises the amount that must remain after fission.
            var tier = current > product.Identity.Tier ? current : product.Identity.Tier;
            float available = MotherMassRules.Floor(current) + spare + income * product.Combat.BuildTime;
            while (true)
            {
                float target = MotherMassRules.Floor(tier) + product.Combat.MassCost;
                if (available < target) return false;
                var next = MotherMassRules.TierFor(target);
                if (next == tier) return true;
                tier = next;
            }
        }

        static void MoveMother(StrategicPlan plan,DoctrineContext c,FriendlyUnit u,MotherMassState state)
        {
            var identity=u.Definition.Identity;
            if(c.Endgame && !state.IsDegenerated)
            {
                c.Maneuver(u,plan);
                return;
            }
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

        static bool Site(DoctrineContext c,FriendlyUnit mother,UnitDefinitionBlob product,out int2 cell,HashSet<int2> reserved=null)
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
                if((reserved==null || !reserved.Contains(cell)) && c.Free(product,c.Center(cell))) return true;
            }
            cell=default;return false;
        }

        static void Queue(DoctrineContext c,FriendlyUnit mother,UnitDefinitionBlob def,int2 cell,float split=0,uint ordinal=0)
        {
            var queue = c.Manager.GetBuffer<AmalgamFissionCommand>(c.Match);
            uint sequence = c.Large ? c.Tick*4u+ordinal : c.Tick;
            if (!c.Large)
            {
                if (!((Budget)c.Budget).ReserveFission(mother.Id, def, cell, split)) return;
                foreach (var pending in queue)
                    if (pending.MotherSimId == mother.Id) sequence = math.max(sequence, pending.Sequence + 1);
            }
            queue.Add(new AmalgamFissionCommand {
                MotherSimId=mother.Id,Sequence=sequence,UnitId=def.Identity.UnitId,SpawnCell=cell,SplitMass=split,ProtectTierFloor=1});
            if(split==0) c.Commands.Emit(AiEventKind.ProductionOrdered,mother.Id,def:def,pos:c.Center(cell));
        }
    }
}

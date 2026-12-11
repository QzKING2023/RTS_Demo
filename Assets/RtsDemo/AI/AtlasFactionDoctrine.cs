using RtsDemo.Core;
using static RtsDemo.AI.DoctrinePlanning;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public sealed class AtlasFactionDoctrine : IFactionDoctrine
    {
        public Faction Faction => Faction.Atlas;

        public void Apply(in StrategicPlan plan, DoctrineContext c)
        {
            ManagePower(plan,c);
            bool restoringPower=Pending(c,109) && c.Allies.Exists(u=>u.Seat==c.Seat.SeatIndex &&
                c.Manager.HasComponent<EnergyConsumer>(u.Entity) &&
                c.Manager.GetComponentData<EnergyConsumer>(u.Entity).Paused);
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex) continue;
                var id = unit.Definition.Identity;
                if (id.IsUniversalFactory) { if(!restoringPower) Produce(plan,c,unit); }
                else if (id.IsCommandCore || id.UnitId == 106) { if(!restoringPower) Build(plan,c,unit); }
                else if (!id.IsStructure)
                {
                    var goal = ReachableGoal(c,unit,plan.ObjectiveCell);
                    c.Commands.Move(unit,goal,plan.Objective);
                }
            }
        }

        static void Build(StrategicPlan p,DoctrineContext c,FriendlyUnit u)
        {
            if(Active(c,u,out _)) return;
            var econ=c.Observation.Economy;
            ushort id=0;
            if(!Has(c,109)) id=109;
            else if(!p.Recovery && p.Deposit.HasValue && (!Has(c,107) || u.Definition.Identity.UnitId==106)) id=107;
            else if(!p.Recovery && !Has(c,106)) id=106;
            else if(!p.Recovery && !Has(c,108)) id=108;
            else if((p.Power || econ.EnergyGeneration<40) && econ.MassStored>=35 &&
                !Pending(c,109)) id=109;
            else if(p.Shield && !Has(c,110)) id=110;
            if(id!=0 && c.Catalog.Value.TryGetById(id,out var def))
            {
                float2 pos;
                if(id==107)
                {
                    pos=c.Center(p.Deposit.Value);
                    if(math.distance(pos,u.Pose.Position)>u.Definition.Economy.WorkRange)
                    {
                        if(!u.Definition.Identity.IsCommandCore)
                        {
                            var stance=ReachableGoal(c,u,p.Deposit.Value+new int2(1,0));
                            c.Commands.Move(u,stance,AiObjectiveKind.Contest);
                            return;
                        }
                        if(!Has(c,106) && c.Catalog.Value.TryGetById(106,out var engineer) && Site(c,u,engineer,out var exit))
                            c.Commands.Work(u,WorkKind.Production,engineer,exit);
                        return;
                    }
                }
                else if(!Site(c,u,def,out pos)) return;
                if(!c.Free(def,pos))
                {
                    if(id==107 && math.distance(pos,u.Pose.Position)<def.ChassisRadius+u.Definition.ChassisRadius &&
                        Site(c,u,u.Definition,out var stance))
                        c.Commands.Move(u,c.Cell(stance),AiObjectiveKind.Contest);
                    return;
                }
                c.Commands.Move(u,c.Cell(u.Pose.Position),AiObjectiveKind.Defend);
                float draw=def.Combat.EnergyCost*u.Definition.Economy.BuildPower/def.Combat.BuildTime;
                bool defer=id==109 && p.Recovery && econ.PendingRecoveryEnergyDemand+draw>econ.EnergyGeneration;
                c.Commands.Work(u,def.Identity.IsStructure?WorkKind.Construction:WorkKind.Production,def,pos,
                    status:defer?WorkStatus.Paused:WorkStatus.Active);
                return;
            }
            foreach(var ally in c.Allies)
                if(ally.Seat==u.Seat && ally.Health<ally.Definition.Combat.MaxHealth &&
                    math.distance(ally.Pose.Position,u.Pose.Position)<=u.Definition.Economy.WorkRange)
                { c.Commands.Work(u,WorkKind.Repair,ally.Definition,ally.Pose.Position,ally.Id); return; }
            if(u.Definition.Identity.UnitId!=106) return;
            if(c.Wrecks.Count>0)
            {
                var wreck=c.Wrecks[0];
                c.Commands.Reclaim(u,wreck.id,wreck.cell);
                c.Commands.Move(u,ReachableGoal(c,u,wreck.cell),AiObjectiveKind.Contest);
            }
            else if(econ.MassGeneration==0 && c.Map.Value.MassDeposits.Length>0)
            {
                int2 nearest=c.Observation.Search;
                float best=float.MaxValue;
                for(int i=0;i<c.Map.Value.MassDeposits.Length;i++)
                {
                    var deposit=c.Map.Value.MassDeposits[i];
                    if(c.Observation.Influence.Visible(deposit,c.Tick) ||
                        !DomainMovement.CanOccupy(ref c.Map.Value,deposit,CombatDomain.Land)) continue;
                    float d=math.distancesq(c.Center(deposit),u.Pose.Position);
                    if(d<best) { best=d; nearest=deposit; }
                }
                c.Commands.Move(u,ReachableGoal(c,u,nearest),AiObjectiveKind.Scout);
            }
        }

        static void Produce(StrategicPlan p,DoctrineContext c,FriendlyUnit u)
        {
            if(p.Recovery) return;
            var state=c.Factory(u);
            if(p.TargetTier>state.BaseTier)
            {
                c.Commands.Retool(u,default,u.Pose.Position,(TechTier)((int)state.BaseTier+1));
                return;
            }
            bool active=Active(c,u,out var order);
            if(active && order.Progress>=1 && c.Catalog.Value.TryGetById(order.UnitId,out var blocked))
            {
                if(!c.Free(blocked,order.Position,order.Id) && Site(c,u,blocked,out var alternate))
                    c.Commands.Retool(u,blocked,alternate,relocated:true);
                return;
            }
            int best=int.MinValue;
            UnitDefinitionBlob product=default;
            float2 exit=default;
            for(int i=0;i<c.Catalog.Value.Count;i++)
            {
                var def=c.Catalog.Value.GetByIndex(i);
                var id=def.Identity;
                if(id.Faction!=Faction.Atlas || id.IsCommandCore || id.IsStructure || def.Weapon.Mode==WeaponMode.None ||
                    id.Tier>state.BaseTier) continue;
                var e=c.Observation.Economy;
                if(def.Combat.MassCost>e.MassStored+10*e.MassGeneration ||
                    def.Combat.EnergyCost>e.EnergyStored+10*e.EnergyGeneration) continue;
                int utility=8*p.RoleWeights[(int)id.Role]+(int)id.Tier+
                    (((int)p.Domains & (1<<(int)id.Domain))!=0?4:0);
                if(utility<=best || !Site(c,u,def,out var pos)) continue;
                best=utility; product=def; exit=pos;
            }
            if(product.Identity.UnitId==0) return;
            var module=UniversalFactoryMath.ModuleForDomain(product.Identity.Domain);
            if(active && (module==state.ActiveModule || order.Progress>.8f)) return;
            c.Commands.Retool(u,product,exit);
        }
    }
}

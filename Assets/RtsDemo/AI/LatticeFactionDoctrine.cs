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

        internal sealed class Budget : SeatBudget
        {
            internal int DisconnectedGates { get; private set; }
            internal Budget(DoctrineContext context) : base(context) { }

            protected override bool Producer(UnitIdentity id) => id.NodeKind == LatticeNodeKind.WarGate;
            protected override TechTier Tier(FriendlyUnit actor) => c.Manager.GetComponentData<WarGateState>(actor.Entity).Tier;
            protected override bool Online(FriendlyUnit unit) =>
                unit.Definition.Identity.NodeKind == LatticeNodeKind.None || !Connection(c, unit).Disconnected;
            protected override bool Eligible(FriendlyUnit actor, UnitDefinitionBlob product) =>
                !Producer(actor.Definition.Identity) || Online(actor) && product.Identity.Tier <= Tier(actor);
            protected override bool RestoringCapacity => DisconnectedGates > 0 && (Producers == 0 || CapacityPending);

            protected override void Count(UnitDefinitionBlob def, bool pending)
            {
                base.Count(def, pending);
                if (pending && def.Identity.NodeKind == LatticeNodeKind.Relay) CapacityPending = true;
            }

            internal override void Prepare()
            {
                base.Prepare();
                foreach (var unit in c.Allies)
                    if (unit.Seat == c.Seat.SeatIndex && Producer(unit.Definition.Identity) && !Online(unit))
                        DisconnectedGates++;
                RestoreAnchors();
            }

            // A core working on construction or repair stops lending power to the subnet.
            protected override float Power(WorkOrder job, bool restart, WorkOrder proposal)
            {
                if (job.Kind is not (WorkKind.GateUpgrade or WorkKind.Production)) return base.Power(job, restart, proposal);
                var producer = builders.Find(b => b.Id == job.ProducerId);
                if (producer.Id == 0 || !Producer(producer.Definition.Identity)) return 0;
                var network = Connection(c, producer);
                if (network.SubnetId == 0) return 0;
                float shared = 0;
                int gates = 0;
                foreach (var actor in builders)
                {
                    var id = actor.Definition.Identity;
                    if (id.NodeKind == LatticeNodeKind.None || Connection(c, actor).SubnetId != network.SubnetId ||
                        c.Assignment(actor).WreckId != 0) continue;
                    bool assigned = Assigned(actor, proposal, out var other) && (restart || other.Status == WorkStatus.Active);
                    if (!assigned || other.Kind is not (WorkKind.Construction or WorkKind.Repair))
                        shared += actor.Definition.Economy.BuildPower;
                    if (assigned && Producer(id) && other.Kind is WorkKind.Production or WorkKind.GateUpgrade) gates++;
                }
                float direct = DirectPower(job, restart, proposal, producer.Pose.Position, mobileOnly:true);
                return LatticeNetwork.GatePower(shared, math.max(1, gates), direct, network.Hops);
            }

            void RestoreAnchors()
            {
                if (!IncomePending) return;
                var orders = c.Manager.GetBuffer<WorkOrder>(c.Match);
                for (int i = 0; i < c.Orders.Active.Count; i++)
                {
                    int index = c.Orders.Active[i];
                    var order = orders[index];
                    if (order.SeatIndex != c.Seat.SeatIndex || order.Kind != WorkKind.Construction ||
                        order.Status > WorkStatus.Paused || !c.Assigned.Contains((order.SeatIndex, order.Id)) ||
                        !c.Catalog.Value.TryGetById(order.UnitId, out var product) || product.Economy.ExtractionRate <= 0 ||
                        Anchored(c, order.Position) || BridgeMine(c, order.Position)) continue;
                    ReleaseMine(order, product);
                    orders.ElementAt(index).Status = WorkStatus.Canceled;
                }
            }
        }

        public void Apply(in StrategicPlan plan,DoctrineContext c)
        {
            DoctrinePlanning.ManagePower(plan,c,209);
            int gateSlot=0;
            foreach(var u in c.Budget?.ExecutionOrder(plan) ?? c.Allies)
            {
                if(u.Seat!=c.Seat.SeatIndex) continue;
                var id=u.Definition.Identity;
                if(id.IsColonizerPod)
                {
                    if (!Deploy(plan,c,u) && c.Endgame && !DoctrinePlanning.Active(c,u,out _)) c.Maneuver(u,plan);
                }
                else if(id.UnitId==208 && !Connection(c,u).Disconnected) Produce(plan,c,u,gateSlot++);
                else if(id.UnitId==201 || id.UnitId==211 || id.UnitId==206)
                {
                    if (!Build(plan,c,u) && c.Endgame && id.UnitId==206) c.Maneuver(u,plan);
                }
                else if(c.Large && !id.IsStructure) c.Maneuver(u,plan);
                else if(!id.IsStructure)
                    DoctrinePlanning.Dispatch(plan, c, u);
            }
        }

        static bool Anchored(DoctrineContext c,float2 position)
        {
            foreach(var anchor in c.Allies)
                if(anchor.Seat==c.Seat.SeatIndex && LatticeNetwork.Backbone(anchor.Definition.Identity.NodeKind) &&
                    !Connection(c,anchor).Disconnected && LatticeNetwork.CanLink(ref c.Map.Value,anchor.Pose.Position,position)) return true;
            return false;
        }

        static bool BridgeMine(DoctrineContext c, float2 mine)
        {
            if (!c.Catalog.Value.TryGetById(213, out var relay)) return false;
            foreach (var builder in c.Allies)
            {
                var id = builder.Definition.Identity;
                if (builder.Seat != c.Seat.SeatIndex || id.UnitId != 206 &&
                    (id.NodeKind is not (LatticeNodeKind.Prime or LatticeNodeKind.SubCore) ||
                     Connection(c, builder).Disconnected)) continue;
                if (DoctrinePlanning.Active(c, builder, out var job))
                {
                    if (job.UnitId == 213 && Anchored(c, job.Position) &&
                        LatticeNetwork.CanLink(ref c.Map.Value, job.Position, mine)) return true;
                    continue;
                }
                if (c.Budget.CapacityPending || !c.Budget.CanFund(builder, relay, WorkKind.Construction) ||
                    !FirstRelay(c, relay, c.Cell(mine), out var site, builder, true)) continue;
                c.Commands.Move(builder, c.Cell(builder.Pose.Position), AiObjectiveKind.Defend);
                c.Commands.Work(builder, WorkKind.Construction, relay, site);
                return true;
            }
            return false;
        }

        static bool Build(StrategicPlan p,DoctrineContext c,FriendlyUnit u)
        {
            if(DoctrinePlanning.Active(c,u,out _)) return true;
            bool engineer=u.Definition.Identity.UnitId==206;
            var econ=c.Observation.Economy;
            if(engineer && econ.MassGeneration==0 && econ.MassStored<35 && c.Wrecks.Count>0)
            {
                var wreck=c.Wrecks[0];
                c.Commands.Reclaim(u,wreck.id,wreck.cell);
                c.Commands.Move(u,DoctrinePlanning.ReachableGoal(c,u,wreck.cell),AiObjectiveKind.Contest);
                return true;
            }
            ushort id=0;
            int2 goal=p.Deposit??p.ObjectiveCell;
            float2? bridge = null;
            if(c.Large)
            {
                var deposit=c.Expansion(u,207);
                int gates=c.Planned(208);
                if(c.Planned(209)==0 || (p.Recovery || econ.EnergyGeneration<econ.EnergyDemand+24) &&
                    !DoctrinePlanning.Pending(c,209)) id=209;
                else if(!p.Recovery && gates==0 && c.Planned(207)>0) id=208;
                else if(c.OwnedTypes.Contains(208) && c.OwnedTypes.Contains(207) &&
                    DoctrinePlanning.CanFundShield(p,c,u,210)) id=210;
                else if(deposit.HasValue && c.Planned(207)<6 &&
                    (engineer || Anchored(c,c.Center(deposit.Value))))
                {
                    goal=deposit.Value;
                    id=Anchored(c,c.Center(goal))?(ushort)207:(ushort)213;
                }
                else if(!p.Recovery && gates<c.Macro.WarGatesPerSeat) id=208;
                else if(!DoctrinePlanning.Pending(c,209) && c.Planned(209)<2+gates) id=209;
                else return false;
            }
            else
            {
                bool collect = DepositPlanning.Select(c, u, 207, engineer, out var target, out var approach, Anchored);
                if (!p.Recovery && ((Budget)c.Budget).DisconnectedGates > 0 && !c.Budget.CapacityPending &&
                    !(p.EstablishIncome && collect) && TryReconnect(c, u, out var relaySite))
                    bridge = relaySite;
                var need = bridge.HasValue ? BuildNeed.None : p.NextBuild(u, false, collect, collect);
                if (DepositPlanning.Travel(c, u, 207, target, need == BuildNeed.Income ? approach : null)) return true;
                if (need == BuildNeed.Income) goal = target;
                id = need switch
                {
                    BuildNeed.None when bridge.HasValue => 213,
                    BuildNeed.Power => 209, BuildNeed.Production => 208,
                    BuildNeed.Income => 207, BuildNeed.Shield => 210, _ => (ushort)0
                };
                if (id == 0 && p.Recovery) return false;
            }
            if (id == 0)
            {
                bool reconnect=false;
                foreach(var ally in c.Allies)
                {
                    if(ally.Seat!=u.Seat) continue;
                    if(ally.Definition.Identity.NodeKind!=LatticeNodeKind.None && Connection(c,ally).Disconnected)
                    { goal=c.Cell(ally.Pose.Position); reconnect=true; break; }
                    if(ally.Health<ally.Definition.Combat.MaxHealth && math.distance(ally.Pose.Position,u.Pose.Position)<=u.Definition.Economy.WorkRange)
                    { c.Commands.Work(u,WorkKind.Repair,ally.Definition,ally.Pose.Position,ally.Id); return true; }
                }
                if((!engineer && !reconnect) || !c.Large && !reconnect && !p.Deposit.HasValue ||
                    DoctrinePlanning.Pending(c,213)) return false;
                if(!Anchored(c,c.Center(goal))) id=213;
                else if(c.Large && engineer && !p.Deposit.HasValue && !DoctrinePlanning.Pending(c,208) &&
                    !c.Allies.Exists(a=>a.Seat==u.Seat && a.Definition.Identity.UnitId==208 &&
                        math.distance(a.Pose.Position,c.Center(goal))<=LatticeNetwork.LinkRange)) id=208;
                else return false;
            }
            if(!c.Catalog.Value.TryGetById(id,out var def)) return false;
            float2 position;
            if (bridge.HasValue) position = bridge.Value;
            else if(id==207) position=c.Center(goal);
            else if(id==213)
            {
                if(!FirstRelay(c,def,goal,out position)) return false;
            }
            else
            {
                var origin=c.Cell(u.Pose.Position);
                float best=float.MaxValue;
                position=default;
                int radius=c.Large && engineer?LargeMatchSettings.ConstructionSearchRadius:2;
                for(int y=-radius;y<=radius;y++)
                for(int x=-radius;x<=radius;x++)
                {
                    var cell=origin+new int2(x,y);
                    var site=c.Center(cell);
                    float d=math.distancesq(site,c.Center(origin));
                    if(d>=best || !engineer && math.distance(site,u.Pose.Position)>u.Definition.Economy.WorkRange ||
                        c.Observation.Deposits.Contains(cell) || !c.Free(def,site) || !Anchored(c,site)) continue;
                    position=site;best=d;
                }
                if(best==float.MaxValue) return false;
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
                    if(nearest<float.MaxValue)
                    {
                        c.Commands.Move(u,approach,AiObjectiveKind.Contest,c.Center(approach));
                        return true;
                    }
                }
                return false;
            }
            if(!c.Free(def,position)) return false;
            c.Commands.Move(u,c.Cell(u.Pose.Position),AiObjectiveKind.Defend);
            float draw=def.Combat.EnergyCost*u.Definition.Economy.BuildPower/def.Combat.BuildTime;
            if(c.Large) draw*=c.Macro.BuildPowerMultiplier;
            bool defer=id==209 && p.Recovery && econ.PendingRecoveryEnergyDemand+draw>econ.EnergyGeneration;
            c.Commands.Work(u,WorkKind.Construction,def,position,status:defer?WorkStatus.Paused:WorkStatus.Active);
            return true;
        }

        static bool TryReconnect(DoctrineContext c, FriendlyUnit builder, out float2 site)
        {
            site = default;
            if (!c.Catalog.Value.TryGetById(213, out var relay) ||
                !c.Budget.CanFund(builder, relay, WorkKind.Construction)) return false;
            foreach (var gate in c.Allies)
            {
                if (gate.Seat != builder.Seat || gate.Definition.Identity.NodeKind != LatticeNodeKind.WarGate ||
                    !Connection(c, gate).Disconnected) continue;
                if (FirstRelay(c, relay, c.Cell(gate.Pose.Position), out site, builder)) return true;
            }
            return false;
        }

        static bool FirstRelay(DoctrineContext c,UnitDefinitionBlob relay,int2 target,out float2 position,
            FriendlyUnit builder = default, bool direct = false)
        {
            var queue=new Queue<(float2 pos,int2 first,bool root)>();
            var seen=new HashSet<int2>();
            foreach(var u in c.Allies)
                if(u.Seat==c.Seat.SeatIndex && LatticeNetwork.Backbone(u.Definition.Identity.NodeKind) && !Connection(c,u).Disconnected)
                    queue.Enqueue((u.Pose.Position,default,true));
            int radius=(int)math.ceil(LatticeNetwork.LinkRange/c.Map.Value.CellSize);
            bool fixedBuilder = direct || builder.Id != 0 && builder.Definition.Identity.IsStructure;
            while(queue.Count>0)
            {
                var node=queue.Dequeue();
                if(!node.root && LatticeNetwork.CanLink(ref c.Map.Value,node.pos,c.Center(target)))
                { position=c.Center(node.first);return true; }
                // A fixed core can close the last gap. Longer chains need a mobile builder.
                if (fixedBuilder && !node.root) continue;
                for(int y=-radius;y<=radius;y++)
                for(int x=-radius;x<=radius;x++)
                {
                    var cell=c.Cell(node.pos)+new int2(x,y);
                    var pos=c.Center(cell);
                    if(seen.Contains(cell) || c.Observation.Deposits.Contains(cell) ||
                        !LatticeNetwork.CanLink(ref c.Map.Value,node.pos,pos) || !c.Free(relay,pos)) continue;
                    if (fixedBuilder && math.distance(builder.Pose.Position, pos) > builder.Definition.Economy.WorkRange)
                        continue;
                    seen.Add(cell);
                    queue.Enqueue((pos,node.root?cell:node.first,false));
                }
            }
            position=default;return false;
        }

        static FriendlyUnit ForwardGate(DoctrineContext c)
        {
            FriendlyUnit best=default;
            int hops=c.Large?-1:1;
            foreach(var u in c.Allies)
                if(u.Seat==c.Seat.SeatIndex && u.Definition.Identity.UnitId==208 && Connection(c,u).Hops>hops)
                {best=u;hops=Connection(c,u).Hops;}
            return best;
        }

        static bool Deploy(StrategicPlan p,DoctrineContext c,FriendlyUnit pod)
        {
            if(c.Large && c.Catalog.Value.TryGetById(211,out var subCore) &&
                MapQuery.TryGetElevationTier(ref c.Map.Value,c.Cell(pod.Pose.Position),out var ground) &&
                ground>=ElevationTier.Plains && Anchored(c,pod.Pose.Position) &&
                c.Free(subCore,pod.Pose.Position,ignoreActor:pod.Id))
            {
                c.Manager.GetBuffer<DeploySubCoreCommand>(c.Match).Add(new DeploySubCoreCommand {SeatIndex=pod.Seat,PodId=pod.Id});
                return true;
            }
            var gate=ForwardGate(c);
            if(gate.Id==0 || !c.Catalog.Value.TryGetById(211,out var core)) return false;
            float best=float.MaxValue;
            int2 site=default;
            for(int y=-2;y<=2;y++)
            for(int x=-2;x<=2;x++)
            {
                var cell=c.Cell(gate.Pose.Position)+new int2(x,y);
                var pos=c.Center(cell);
                float d=math.distancesq(pos,pod.Pose.Position);
                if(d>=best || c.Large && !Anchored(c,pos) || !MapQuery.TryGetElevationTier(ref c.Map.Value,cell,out var terrain) || terrain<ElevationTier.Plains ||
                    !c.Free(core,pos,ignoreActor:pod.Id) || !LatticeNetwork.CanLink(ref c.Map.Value,pos,gate.Pose.Position) ||
                    !math.all(DoctrinePlanning.ReachableGoal(c,pod,cell)==cell)) continue;
                best=d;site=cell;
            }
            if(best==float.MaxValue) return false;
            if(math.all(site==c.Cell(pod.Pose.Position)) && c.Free(core,pod.Pose.Position,ignoreActor:pod.Id) &&
                LatticeNetwork.CanLink(ref c.Map.Value,pod.Pose.Position,gate.Pose.Position))
                c.Manager.GetBuffer<DeploySubCoreCommand>(c.Match).Add(new DeploySubCoreCommand {SeatIndex=pod.Seat,PodId=pod.Id});
            else c.Commands.Move(pod,site,p.Objective,c.Center(site));
            return true;
        }

        static void Produce(StrategicPlan p,DoctrineContext c,FriendlyUnit u,int gateSlot)
        {
            if(p.Recovery) return;
            if(DoctrinePlanning.Active(c,u,out var active))
            {
                if(active.Kind==WorkKind.Production && active.Progress>=1 && !(c.Endgame && active.UnitId==205) &&
                    c.Catalog.Value.TryGetById(active.UnitId,out var blocked) &&
                    DoctrinePlanning.AlternateExit(c,u,active,blocked,out var alternate))
                {
                    var orders=c.Manager.GetBuffer<WorkOrder>(c.Match);
                    for(int i=0;i<orders.Length;i++)
                    {
                        if(orders[i].Id!=active.Id) continue;
                        active.Position=alternate;
                        active.ExitBlocked=false;
                        orders[i]=active;
                        if (!c.Large) c.ReserveSite(blocked, alternate, active.Id);
                        c.Commands.Emit(AiEventKind.ExitRelocated,u.Id,active.Id,blocked,alternate);
                        break;
                    }
                }
                return;
            }
            var gate=c.Manager.GetComponentData<WarGateState>(u.Entity);
            bool forward=(!c.Large || gateSlot==0) && ForwardGate(c).Id!=0 && !DoctrinePlanning.Has(c,212) &&
                (!c.Large || c.Planned(211)<math.min(LargeMatchSettings.SubCoreTarget,c.Planned(208)));
            var tier=forward && p.TargetTier<TechTier.T2?TechTier.T2:p.TargetTier;
            if(c.Large) tier=forward || gateSlot==4?TechTier.T2:gateSlot==7?TechTier.T3:TechTier.T1;
            int strikeProduct=gateSlot%4==1?205:217;
            if(c.Endgame) tier=strikeProduct==217?TechTier.Experimental:TechTier.T2;
            if(c.Large ? gate.Tier<tier && (c.Endgame || forward || c.Observation.CombatCount>=2) :
                c.Budget.ShouldUpgrade(p, u, gate.Tier, WorkKind.GateUpgrade))
            {
                c.Commands.Work(u,WorkKind.GateUpgrade,u.Definition,u.Pose.Position,upgrade:(TechTier)((int)gate.Tier+1));
                return;
            }
            ushort required=!DoctrinePlanning.Has(c,206)?(ushort)206:forward && gate.Tier>=TechTier.T2?(ushort)212:(ushort)0;
            if (!c.Large && p.HasUrgentNeed && !p.EstablishIncome) required=0;
            if(c.Large && c.Planned(206)<6 && (!forward || c.Planned(206)==0)) required=206;
            if(c.Endgame)
            {
                // The light-aircraft line reserves resources for the heavy gates.
                if(strikeProduct==205) return;
                required=(ushort)strikeProduct;
            }
            if(c.Large && (required==0 || c.Endgame) && c.MobileCount>=c.ProductionLimit) return;
            int best=int.MinValue;
            UnitDefinitionBlob product=default;
            float2 exit=default;
            for(int i=0;i<c.Catalog.Value.Count;i++)
            {
                var def=c.Catalog.Value.GetByIndex(i);
                var id=def.Identity;
                if(id.Faction!=Faction.Lattice || id.IsStructure || id.Tier>gate.Tier ||
                    (required != 0 ? id.UnitId != required :
                        c.Large ? def.Weapon.Mode == WeaponMode.None : !SeatBudget.IsCombat(def))) continue;
                if (!c.Large && !c.Budget.CanFund(u, def)) continue;
                int score=DoctrinePlanning.Utility(p,def);
                if(score<best || score==best && id.UnitId>=product.Identity.UnitId || !DoctrinePlanning.Site(c,u,def,out var site)) continue;
                best=score;product=def;exit=site;
            }
            if(best!=int.MinValue) c.Commands.Work(u,WorkKind.Production,product,exit);
        }
    }
}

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
        uint NextId() => c.Orders.NextId(c);
        bool CanAssign(FriendlyUnit actor) =>
            actor.Seat == c.Seat.SeatIndex && !c.Manager.HasComponent<FactoryEgress>(actor.Entity);
        internal void Emit(AiEventKind kind,uint actor=0,uint order=0,UnitDefinitionBlob def=default,
            float2? pos=null,FactoryModuleKind module=0,TechTier tier=0,AiObjectiveKind? objective=null,
            float2? destination = null, uint target = 0, WorkStatus status = WorkStatus.Active,
            AtlasTacticalOption task = default)
        {
            var events=c.Manager.GetBuffer<AiDoctrineEvent>(c.Match);
            bool privatePlan = c.AtlasOpening.IsSupported() && kind is
                AiEventKind.FactoryAwaitingFunds or AiEventKind.MineBudgetDeferred or AiEventKind.MineAwaitingFunds or
                AiEventKind.GeneratorAwaitingEnergy or AiEventKind.FactoryRebuildAwaitingFunds or
                AiEventKind.FactoryRebuildAwaitingPower or AiEventKind.FactoryRebuildAwaitingSite or
                AiEventKind.FactoryRebuildAwaitingBuilder or AiEventKind.TacticalAssignment or AiEventKind.RouteAssessment or
                AiEventKind.MineExpansionDeferred;
            events.Add(new AiDoctrineEvent { Sequence=(uint)events.Length+1, Tick=c.Tick,
                MatchTimeSeconds=c.Tick/(double)MatchState.TickRate,SeatIndex=c.Seat.SeatIndex,TeamIndex=c.Seat.TeamIndex,
                Faction=c.Seat.Faction,EventKind=kind,ActorSimId=actor,OrderId=order,UnitId=def.Identity.UnitId,
                Role=def.Identity.Role,Domains=def.Identity.UnitId==0?0:(CombatDomainMask)(1<<(int)def.Identity.Domain),
                TechTier=tier==0?def.Identity.Tier:tier,FactoryModule=module,Position=pos.GetValueOrDefault(),
                TargetCell=c.Cell(pos.GetValueOrDefault()),Objective=objective.GetValueOrDefault(),
                Task=task.Task, Reason=task.Reason, ObservedTick=task.Observation.ObservedTick,
                IntelMask=task.Observation.Mask, IntelPosition=task.Observation.Position,
                HistoricalIntel=task.Observation.History, HasMine=task.HasMine, Mine=task.Mine,
                Route=task.Route, Wave=task.Wave,
                ValidFields=(privatePlan?AiEventFields.PrivatePlan:0)|(actor==0?0:AiEventFields.Actor)|(order==0?0:AiEventFields.Order)|
                (pos.HasValue?AiEventFields.Location:0)|(module==0?0:AiEventFields.Module)|
                (tier!=0||def.Identity.UnitId!=0?AiEventFields.Tier:0)|(def.Identity.UnitId==0?0:AiEventFields.Product)|
                (objective.HasValue?AiEventFields.Objective:0) });
            c.FirstOrders?.Trace.Commands.Add(new FirstOrderCommand
            {
                Event = events[events.Length - 1], TargetId = target,
                HasDestination = destination.HasValue, Destination = destination.GetValueOrDefault(),
                Status = kind == AiEventKind.DemandPaused ? WorkStatus.Paused : status
            });
        }
        public void Move(FriendlyUnit actor,int2 goal,AiObjectiveKind objective,float2? destination=null)
            => MoveIfChanged(actor, goal, objective, destination);

        internal bool MoveIfChanged(FriendlyUnit actor, int2 goal, AiObjectiveKind objective, float2? destination,
            int supportRequest = 0, float2? visibleCore = null)
        {
            if (!CanAssign(actor)) return false;
            var previous=c.Manager.GetComponentData<LandOrder>(actor.Entity);
            bool route = actor.Definition.Combat.MoveSpeed > 0 && actor.Definition.Identity.Domain != CombatDomain.Air;
            bool reassigned = false;
            if (route || !c.Large)
            {
                c.Movement.TryGetValue(actor.Id,out var progress);
                // An optical confirmation can change scouting to assault at the same cell.
                reassigned = !c.Large && progress.Objective != objective;
                if (reassigned) progress.Objective = objective;
                if (route && (progress.Tick == 0 || c.Tick - progress.Tick >= 15))
                {
                    bool blocked=progress.Tick!=0 && previous.HasGoal && !math.all(c.Cell(actor.Pose.Position)==previous.GoalCell) &&
                        math.distancesq(actor.Pose.Position,progress.Position)<.04f;
                    progress.Detour=blocked || progress.Detour && !math.all(c.Cell(actor.Pose.Position)==goal);
                    progress.Position=actor.Pose.Position;
                    progress.Tick=c.Tick;
                    c.Movement[actor.Id]=progress;
                }
                else if (reassigned) c.Movement[actor.Id] = progress;
                if (route && (progress.Detour || LeavingFactory(actor, goal) ||
                    c.AtlasOpening.IsSupported() && AtlasBuilding.IsEngineer(actor.Definition.Identity.UnitId) &&
                    objective is AiObjectiveKind.Scout or AiObjectiveKind.Contest))
                {
                    var waypoint=DoctrinePlanning.Waypoint(c,actor,goal);
                    if(!math.all(waypoint==goal))
                    {
                        goal=waypoint;
                        destination=c.Center(waypoint);
                    }
                }
            }
            bool unchanged = previous.HasGoal && math.all(previous.GoalCell == goal) &&
                previous.HasDestination == destination.HasValue && (!destination.HasValue || math.all(previous.Destination == destination.Value)) &&
                previous.FocusVisibleCore == visibleCore.HasValue && (!visibleCore.HasValue || math.all(previous.CorePosition == visibleCore.Value));
            // 多人协作另有战术改派事件，不能把原地沿用的命令再记为一次移动。
            if (unchanged && (!reassigned || c.AlliedOperations)) return false;
            if (!unchanged) c.Manager.SetComponentData(actor.Entity, new LandOrder
            {
                HasGoal = true, GoalCell = goal, HasDestination = destination.HasValue,
                Destination = destination.GetValueOrDefault(), FocusVisibleCore = visibleCore.HasValue,
                CorePosition = visibleCore.GetValueOrDefault()
            });
            // 移动指令记录实际途经格。保留队内请求号，便于把绕行指令和原防区对应起来。
            Emit(AiEventKind.ObjectiveAssigned, actor.Id, pos: c.Center(goal), objective: objective, destination: destination,
                task: supportRequest == 0 ? default : new AtlasTacticalOption
                {
                    Task = AtlasTacticalTask.Support, Wave = supportRequest
                });
            return !unchanged;
        }
        // A scout ordered back through its factory can slide between the core
        // and its surrounding structures before the usual blockage check runs.
        bool LeavingFactory(FriendlyUnit actor, int2 goal)
        {
            if (!c.AtlasOpening.IsSupported() ||
                actor.Definition.Identity.Role != TacticalRole.ReconSensor) return false;
            var here = c.Cell(actor.Pose.Position);
            foreach (var factory in c.Allies)
            {
                if (factory.Seat != actor.Seat || !factory.Definition.Identity.IsUniversalFactory) continue;
                int2 delta = c.Cell(factory.Pose.Position) - here;
                if (math.cmax(math.abs(delta)) <= 1 && math.dot((float2)delta, goal - here) > 0) return true;
            }
            return false;
        }

        public void Work(FriendlyUnit actor,WorkKind kind,UnitDefinitionBlob def,float2 pos,uint target=0,
            WorkStatus status=WorkStatus.Active,TechTier upgrade=0,AiEventKind? beforeOrder=null)
        {
            if (!CanAssign(actor)) return;
            uint id=NextId();
            if (!c.Large)
            {
                var quote = c.Budget.Quote(actor, def, kind, target, status, upgrade);
                if (status == WorkStatus.Paused ? c.Budget.Available.x < def.Combat.MassCost : !c.Budget.CanFund(quote)) return;
                var order = quote.Order;
                order.Id = id;
                order.Position = pos;
                c.Budget.Reserve(new SeatBudget.WorkQuote(order, def, quote.Available));
            }
            if (beforeOrder.HasValue) Emit(beforeOrder.Value, actor.Id, id, def, pos);
            c.Manager.GetBuffer<WorkOrder>(c.Match).Add(new WorkOrder {Id=id,SeatIndex=actor.Seat,Kind=kind,
                UpgradeTier=upgrade,TargetId=target,ProducerId=actor.Id,UnitId=def.Identity.UnitId,Position=pos,Status=status,
                InitialModule = kind == WorkKind.Construction && def.Identity.IsUniversalFactory
                    ? FactoryModuleKind.Land : FactoryModuleKind.None });
            c.Manager.SetComponentData(actor.Entity,new WorkAssignment {OrderId=id});
            if (!c.Large) c.Assigned.Add((actor.Seat, id));
            Emit(kind==WorkKind.GateUpgrade?AiEventKind.TierRequested:kind==WorkKind.Construction?AiEventKind.ConstructionOrdered:kind==WorkKind.Repair?
                AiEventKind.RepairOrdered:AiEventKind.ProductionOrdered,actor.Id,id,def,pos,tier:upgrade,target:target,status:status);
            if(status==WorkStatus.Paused) Emit(AiEventKind.DemandPaused,actor.Id,id);
        }
        public void Retool(FriendlyUnit actor,UnitDefinitionBlob def,float2 pos,TechTier tier=0,bool relocated=false)
            => SubmitRetool(actor, def, pos, tier, relocated, requireFunding: !c.AtlasOpening.IsSupported());

        internal void FirstOrder(FriendlyUnit actor, UnitDefinitionBlob def, float2 pos, TechTier tier)
            => SubmitRetool(actor, def, pos, tier, relocated: false, requireFunding: false);

        void SubmitRetool(FriendlyUnit actor, UnitDefinitionBlob def, float2 pos, TechTier tier,
            bool relocated, bool requireFunding)
        {
            if(actor.Seat!=c.Seat.SeatIndex) return;
            var module = def.Identity.UnitId == 0 ? FactoryModuleKind.None
                : AtlasBuilding.IsEngineer(def.Identity.UnitId) ? c.Factory(actor).ActiveModule
                : UniversalFactoryMath.ModuleForDomain(def.Identity.Domain);
            if (!c.Large && tier != 0)
            {
                var quote = c.Budget.Quote(actor, actor.Definition, WorkKind.FactoryUpgrade, upgrade: tier);
                if (requireFunding && !c.Budget.CanFund(quote)) return;
                c.Budget.Reserve(quote);
            }
            uint id=def.Identity.UnitId==0 && tier==0?0:NextId();
            c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match).Add(new FactoryRetoolCommand {
                FactorySimId=actor.Id,NewOrderId=id,TargetModule=module,TargetUnitId=def.Identity.UnitId,
                UpgradeBaseTier=tier,ExitPosition=pos});
            if (!c.Large && def.Identity.UnitId != 0)
            {
                c.Budget.Reserve(c.Budget.Quote(actor, def));
                c.ReserveSite(def, pos, id);
            }
            Emit(tier!=0?AiEventKind.TierRequested:relocated?AiEventKind.ExitRelocated:
                c.Factory(actor).ActiveModule==module?AiEventKind.ProductionOrdered:AiEventKind.FactoryRetooled,
                actor.Id,id,def,pos,module,tier);
        }
        public void Reclaim(FriendlyUnit actor,uint wreck,int2 cell)
        {
            if (!CanAssign(actor) || c.Assignment(actor).WreckId==wreck) return;
            c.Manager.SetComponentData(actor.Entity,new WorkAssignment {WreckId=wreck});
            Emit(AiEventKind.ReclaimAssigned,actor.Id,pos:c.Center(cell),target:wreck);
        }
    }
}

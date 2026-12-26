using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public sealed class DoctrineCommands
    {
        readonly DoctrineContext c;
        readonly AtlasColossusCommand issuer;
        internal DoctrineCommands(DoctrineContext context, AtlasColossusCommand issuer = null)
        {
            c = context;
            this.issuer = issuer;
        }
        uint NextId() => c.Orders.NextId(c);
        bool CanAssign(FriendlyUnit actor) =>
            actor.Seat == c.Seat.SeatIndex &&
            (!c.DirectColossus(actor.Definition.Identity.UnitId) || issuer == c.Colossus.Command) &&
            !c.Manager.HasComponent<FactoryEgress>(actor.Entity);
        internal void Emit(AiEventKind kind,uint actor=0,uint order=0,UnitDefinitionBlob def=default,
            float2? pos=null,FactoryModuleKind module=0,TechTier tier=0,AiObjectiveKind? objective=null,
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
        }
        public void Move(FriendlyUnit actor,int2 goal,AiObjectiveKind objective,float2? destination=null)
            => MoveIfChanged(actor, goal, objective, destination);

        internal bool MoveIfChanged(FriendlyUnit actor, int2 goal, AiObjectiveKind objective, float2? destination,
            float2? visibleCore = null)
        {
            if (!CanAssign(actor)) return false;
            var previous=c.Manager.GetComponentData<LandOrder>(actor.Entity);
            bool diver = actor.Definition.Identity.UnitId is 104 or 120 && c.Map.Value.HeightField.IsCreated;
            var requested = goal;
            var point = destination ?? c.Center(goal);
            if (diver && c.Routes.RejectedDive(actor, requested, point)) return false;
            bool route = actor.Definition.Combat.MoveSpeed > 0 && actor.Definition.Identity.Domain != CombatDomain.Air;
            bool reassigned = false;
            bool update = false;
            MoveProgress progress = default;
            if (route || !c.Large)
            {
                c.Movement.TryGetValue(actor.Id,out progress);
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
                    update = true;
                }
                if (route && !math.all(goal == c.Cell(actor.Pose.Position)) && (progress.Detour || LeavingFactory(actor, goal) ||
                    c.AtlasOpening.IsSupported() && AtlasBuilding.IsEngineer(actor.Definition.Identity.UnitId) &&
                    objective is AiObjectiveKind.Scout or AiObjectiveKind.Contest))
                {
                    var waypoint=DoctrinePlanning.Waypoint(c,actor,goal);
                    if(!math.all(waypoint==goal))
                    {
                        // 不能用可达的临时点掩盖原目标无路可走。最终落笔前再校验改写后的命令。
                        if (diver && !c.Routes.CanSail(c, actor,
                            new LandOrder { HasGoal = true, GoalCell = goal, HasDestination = destination.HasValue,
                                Destination = destination.GetValueOrDefault() })) return false;
                        goal=waypoint;
                        destination=c.Center(waypoint);
                    }
                }
            }
            bool unchanged = previous.HasGoal && math.all(previous.GoalCell == goal) &&
                previous.HasDestination == destination.HasValue && (!destination.HasValue || math.all(previous.Destination == destination.Value)) &&
                previous.FocusVisibleCore == visibleCore.HasValue && (!visibleCore.HasValue || math.all(previous.CorePosition == visibleCore.Value));
            if (!unchanged)
            {
                var order = new LandOrder
                {
                    HasGoal = true, GoalCell = goal, HasDestination = destination.HasValue,
                    Destination = destination.GetValueOrDefault(), FocusVisibleCore = visibleCore.HasValue,
                    CorePosition = visibleCore.GetValueOrDefault()
                };
                if (diver && !c.Routes.CanSail(c, actor, order))
                {
                    // 临时绕行点受阻也要跳过本次原目标，否则下一轮会再次展开同一片水域。
                    c.Routes.RejectDive(actor, requested, point);
                    return false;
                }
                c.Manager.SetComponentData(actor.Entity, order);
            }
            if (update || reassigned) c.Movement[actor.Id] = progress;
            if (unchanged && !reassigned) return false;
            Emit(AiEventKind.ObjectiveAssigned, actor.Id, pos: c.Center(goal), objective: objective);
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
            WorkStatus status=WorkStatus.Active,TechTier upgrade=0,AiEventKind? beforeOrder=null,
            AtlasCoreForm specialization=AtlasCoreForm.Ordinary,FactoryModuleKind initialModule=FactoryModuleKind.Land)
        {
            if (!CanAssign(actor)) return;
            uint id=NextId();
            if (!c.Large)
            {
                var quote = c.Budget.Quote(actor, def, kind, target, status, upgrade, specialization);
                if (status == WorkStatus.Paused && !c.AtlasOpening.IsSupported()
                    ? c.Budget.Available.x < def.Combat.MassCost : !c.Budget.CanFund(quote)) return;
                var order = quote.Order;
                order.Id = id;
                order.Position = pos;
                c.Budget.Reserve(new SeatBudget.WorkQuote(order, def, quote.Available));
            }
            if (beforeOrder.HasValue) Emit(beforeOrder.Value, actor.Id, id, def, pos);
            c.Manager.GetBuffer<WorkOrder>(c.Match).Add(new WorkOrder {Id=id,SeatIndex=actor.Seat,Kind=kind,
                UpgradeTier=upgrade,TargetId=target,ProducerId=actor.Id,UnitId=def.Identity.UnitId,Position=pos,Status=status,
                Specialization = specialization,
                InitialModule = kind == WorkKind.Construction && def.Identity.IsUniversalFactory
                    ? initialModule : FactoryModuleKind.None });
            c.Manager.SetComponentData(actor.Entity,new WorkAssignment {OrderId=id});
            if (!c.Large) c.Assigned.Add((actor.Seat, id));
            var action = kind switch
            {
                WorkKind.GateUpgrade or WorkKind.FactoryUpgrade or WorkKind.BuildingUpgrade => AiEventKind.TierRequested,
                WorkKind.Construction or WorkKind.CoreSpecialization => AiEventKind.ConstructionOrdered,
                WorkKind.Repair => AiEventKind.RepairOrdered,
                _ => AiEventKind.ProductionOrdered
            };
            Emit(action,actor.Id,id,def,pos,tier:upgrade);
            if(status==WorkStatus.Paused) Emit(AiEventKind.DemandPaused,actor.Id,id);
        }
        internal void Relocate(FriendlyUnit actor, AtlasFlightAction action, float2 target)
        {
            if (actor.Seat != c.Seat.SeatIndex) return;
            c.Manager.GetBuffer<AtlasRelocationCommand>(c.Match).Add(new AtlasRelocationCommand
            {
                SeatIndex = actor.Seat, BuildingId = actor.Id, Target = target, Action = action
            });
        }

        internal void RequestTransport(FriendlyUnit transport, AtlasTransportCommandKind kind, float2 targetPosition,
            uint passengerSimId = 0, bool allowRelocate = false, bool append = false)
        {
            if (!CanAssign(transport) || kind == AtlasTransportCommandKind.None) return;
            var commands = c.Manager.GetBuffer<AtlasTransportCommand>(c.Match);
            commands.Add(new AtlasTransportCommand
            {
                SeatIndex = transport.Seat,
                TransportSimId = transport.Id,
                Kind = kind,
                TargetPosition = targetPosition,
                PassengerSimId = passengerSimId,
                AllowRelocate = allowRelocate,
                Append = append,
                Sequence = commands.Length
            });
        }

        internal void RequestCarrierDock(FriendlyUnit carrier, uint aircraftSimId)
        {
            if (!CanAssign(carrier) || aircraftSimId == 0) return;
            var commands = c.Manager.GetBuffer<AtlasCarrierCommand>(c.Match);
            commands.Add(new AtlasCarrierCommand
            {
                SeatIndex = carrier.Seat,
                CarrierSimId = carrier.Id,
                AircraftSimId = aircraftSimId,
                Kind = AtlasCarrierCommandKind.RequestDock,
                Sequence = commands.Length
            });
        }

        internal bool RequestStrategic(FriendlyUnit actor, AtlasStrategicCommandKind kind,
            float2 targetPosition = default, bool resumeRequested = false)
        {
            if (!CanAssign(actor) || kind == AtlasStrategicCommandKind.None) return false;
            var commands = c.Manager.GetBuffer<AtlasStrategicCommand>(c.Match);
            if (resumeRequested)
                foreach (var pending in commands)
                    if (pending.SeatIndex == actor.Seat && pending.ActorSimId == actor.Id &&
                        pending.Kind != AtlasStrategicCommandKind.None) return false;
            commands.Add(new AtlasStrategicCommand
            {
                SeatIndex = actor.Seat,
                ActorSimId = actor.Id,
                Kind = kind,
                TargetPosition = targetPosition,
                ResumeRequested = resumeRequested,
                Sequence = commands.Length
            });
            return true;
        }

        public void Retool(FriendlyUnit actor,UnitDefinitionBlob def,float2 pos,TechTier tier=0,bool relocated=false)
            => Retool(actor, def, pos, tier, relocated, null);

        internal void Retool(FriendlyUnit actor, UnitDefinitionBlob def, float2 pos, TechTier tier, bool relocated,
            SeatBudget.WorkQuote? replacement)
        {
            if(actor.Seat!=c.Seat.SeatIndex || c.DirectColossus(actor.Definition.Identity.UnitId)) return;
            var module = def.Identity.UnitId == 0 ? FactoryModuleKind.None
                : AtlasBuilding.IsEngineer(def.Identity.UnitId) ? c.Factory(actor).ActiveModule
                : UniversalFactoryMath.ModuleForDomain(def.Identity.Domain);
            if (!c.Large && tier != 0)
            {
                var quote = c.Budget.Quote(actor, actor.Definition, WorkKind.FactoryUpgrade, upgrade: tier);
                c.Budget.Reserve(quote);
            }
            uint id=def.Identity.UnitId==0 && tier==0?0:NextId();
            c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match).Add(new FactoryRetoolCommand {
                FactorySimId=actor.Id,NewOrderId=id,TargetModule=module,TargetUnitId=def.Identity.UnitId,
                UpgradeBaseTier=tier,ExitPosition=pos});
            if (!c.Large && def.Identity.UnitId != 0)
            {
                c.Budget.Reserve(replacement ?? c.Budget.Quote(actor, def));
                c.ReserveSite(def, pos, id);
            }
            Emit(tier!=0?AiEventKind.TierRequested:relocated?AiEventKind.ExitRelocated:
                c.Factory(actor).ActiveModule==module?AiEventKind.ProductionOrdered:AiEventKind.FactoryRetooled,
                actor.Id,id,def,pos,module,tier);
        }
        public void Assist(FriendlyUnit actor, WorkOrder order)
        {
            if (!CanAssign(actor) || order.SeatIndex != actor.Seat) return;
            var current = c.Assignment(actor);
            if (current.OrderId == order.Id && current.WreckId == 0) return;
            c.Manager.SetComponentData(actor.Entity, new WorkAssignment { OrderId = order.Id });
            if (!c.Large) c.Assigned.Add((actor.Seat, order.Id));
        }

        public void Reclaim(FriendlyUnit actor,uint wreck,int2 cell)
        {
            if (!CanAssign(actor) || c.Assignment(actor).WreckId==wreck) return;
            c.Manager.SetComponentData(actor.Entity,new WorkAssignment {WreckId=wreck});
            Emit(AiEventKind.ReclaimAssigned,actor.Id,pos:c.Center(cell));
        }
    }
}

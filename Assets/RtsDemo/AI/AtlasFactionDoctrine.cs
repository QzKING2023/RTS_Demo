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

        internal sealed class Budget : SeatBudget
        {
            internal bool UnfundedMine;
            // No attempt, all local sites blocked, or at least one legal site.
            internal bool? FactorySiteAvailable;
            internal bool NeedsFactoryRebuild => c.AtlasReinforcementsEnabled &&
                c.Observation.Influence.HadFactory && Producers == 0 && !ProducerPending;
            internal Budget(DoctrineContext context) : base(context) { }
            protected override bool Producer(UnitIdentity id) => id.IsUniversalFactory;
            protected override TechTier Tier(FriendlyUnit actor) => c.Factory(actor).BaseTier;

            protected override bool Eligible(FriendlyUnit actor, UnitDefinitionBlob product)
            {
                if (!Producer(actor.Definition.Identity)) return true;
                var factory = c.Factory(actor);
                return product.Identity.Tier <= factory.BaseTier && (factory.ActiveModule == FactoryModuleKind.None ||
                    UniversalFactoryMath.ModuleMatchesDomain(factory.ActiveModule, product.Identity.Domain));
            }

            protected override bool Replace(FriendlyUnit actor, WorkOrder prior, UnitDefinitionBlob product, ref WorkOrder quote)
            {
                if (!Producer(actor.Definition.Identity) || prior.Kind != WorkKind.Production ||
                    prior.Status != WorkStatus.Active || quote.Kind != WorkKind.Production ||
                    !c.Catalog.Value.TryGetById(prior.UnitId, out var previous)) return false;
                quote.Progress = UniversalFactoryMath.QuoteRetool(prior, previous, product, c.Observation.Economy.UsesEnergy).Progress;
                return true;
            }

            internal override bool CanFund(in WorkQuote quote) =>
                base.CanFund(quote) && (quote.Order.Kind != WorkKind.Repair &&
                    quote.Order.Kind != WorkKind.FactoryUpgrade &&
                    !(quote.Order.Kind == WorkKind.Construction && quote.Product.Identity.UnitId == 107) ||
                    ProtectIncome(quote));

            // Re-evaluate the gap each decision. Travel and accepted work both enter
            // Committed, so once either starts there is no second hold.
            internal bool ProtectIncome(in WorkQuote quote)
            {
                if (!c.AtlasBudgetEnabled || Generation.x > 0) return true;
                var economy = c.Observation.Economy;
                var stored = new float2(economy.MassStored, economy.EnergyStored);
                float2 required = Required(quote);
                if (quote.Order.Kind == WorkKind.Construction && quote.Product.Identity.UnitId == 107)
                    return math.all(required <= stored + .00003f);
                if (IncomePending) return math.all(required <= stored + .00003f);

                if (c.Catalog.Value.TryGetById(107, out var mine))
                    required += new float2(mine.Combat.MassCost, mine.Combat.EnergyCost);
                if (!Worker && !(quote.Order.Kind == WorkKind.Production && quote.Product.Identity.UnitId == 106) &&
                    c.Catalog.Value.TryGetById(106, out var engineer))
                    required += new float2(engineer.Combat.MassCost, engineer.Combat.EnergyCost);
                return math.all(required <= stored + .00003f);
            }

            internal override void Prepare()
            {
                base.Prepare();
                // A factory can be built and destroyed between two observations.
                // Its owner's completed construction order survives both events.
                if (c.AtlasReinforcementsEnabled && !c.Observation.Influence.HadFactory)
                    c.Observation.Influence.HadFactory = Producers > 0 || CompletedFactory();
                foreach (var queued in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match))
                {
                    var factory = c.Allies.Find(u => u.Seat == c.Seat.SeatIndex && u.Id == queued.FactorySimId);
                    if (factory.Id == 0) continue;
                    if (queued.UpgradeBaseTier != 0)
                    {
                        if (!work.ContainsKey(factory.Id))
                            Reserve(Quote(factory, factory.Definition, WorkKind.FactoryUpgrade, upgrade: queued.UpgradeBaseTier));
                        continue;
                    }
                    if (!c.Catalog.Value.TryGetById(queued.TargetUnitId, out var product)) continue;
                    Reserve(Quote(factory, product));
                    c.ReserveSite(product, queued.ExitPosition, queued.NewOrderId);
                }
            }

            bool CompletedFactory()
            {
                foreach (var order in c.Manager.GetBuffer<WorkOrder>(c.Match, true))
                    if (order.SeatIndex == c.Seat.SeatIndex && order.Kind == WorkKind.Construction &&
                        order.UnitId == 108 && order.Status == WorkStatus.Complete) return true;
                return false;
            }

            internal void ReportFactoryWait(bool restoringPower)
            {
                var influence = c.Observation.Influence;
                AiEventKind? wait = null;
                if (NeedsFactoryRebuild)
                {
                    // A legal site without a pending order means the budget did not
                    // cover the rebuild. Report once, after all builders had a turn.
                    wait = restoringPower || !Generator ? AiEventKind.FactoryRebuildAwaitingPower :
                        FactorySiteAvailable switch
                        {
                            true => AiEventKind.FactoryRebuildAwaitingFunds,
                            false => AiEventKind.FactoryRebuildAwaitingSite,
                            null => AiEventKind.FactoryRebuildAwaitingBuilder
                        };
                }
                if (wait.HasValue && wait != influence.FactoryRebuildWait && c.Catalog.Value.TryGetById(108, out var factory))
                    c.Commands.Emit(wait.Value, def:factory);
                influence.FactoryRebuildWait = wait;
            }
        }

        public void Apply(in StrategicPlan plan, DoctrineContext c)
        {
            var recovery = c.FirstOrders == null ? default : AtlasFirstOrderOptions.Recovery(plan, c);
            ManagePower(plan,c,109);
            bool restoringPower=Pending(c,109) && c.Allies.Exists(u=>u.Seat==c.Seat.SeatIndex &&
                c.Manager.HasComponent<EnergyConsumer>(u.Entity) &&
                c.Manager.GetComponentData<EnergyConsumer>(u.Entity).Paused);
            int factorySlot=0;
            foreach (var unit in c.Budget?.ExecutionOrder(plan) ?? c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex) continue;
                var id = unit.Definition.Identity;
                if (id.IsUniversalFactory)
                {
                    if (c.FirstOrders != null)
                        FirstOrder(plan, c, unit, factorySlot, restoringPower,
                            c.FirstOrders.TrackRecovery(c, recovery, restoringPower));
                    else if (!restoringPower) Produce(plan, c, unit, factorySlot);
                    factorySlot++;
                }
                else if (c.Endgame && !id.IsStructure) c.Maneuver(unit,plan);
                else if (id.IsCommandCore || id.UnitId == 106) { if(c.Large || !restoringPower) Build(plan,c,unit); }
                else if (!id.IsStructure)
                {
                    if(c.Large) { c.Maneuver(unit,plan); continue; }
                    Dispatch(plan, c, unit);
                }
            }
            if (c.AtlasOpening.TracksMineIncome() && c.Catalog.Value.TryGetById(107, out var mine))
            {
                var observation = c.Observation;
                var budget = (Budget)c.Budget;
                bool waiting = !budget.IncomePending && (c.AtlasReinforcementsEnabled ? budget.UnfundedMine :
                    plan.EstablishIncome && observation.Deposits.Count > 0 &&
                    !budget.ProtectIncome(budget.Quote(default, mine, WorkKind.Construction)));
                if (waiting && !observation.Influence.AwaitingMineFunds)
                    c.Commands.Emit(AiEventKind.MineAwaitingFunds, def:mine);
                observation.Influence.AwaitingMineFunds = waiting;
            }
            if (c.AtlasReinforcementsEnabled) ((Budget)c.Budget).ReportFactoryWait(plan.Recovery || restoringPower);
            // Track the seat even if it has no live factories or a later builder took the task.
            c.FirstOrders?.TrackRecovery(c, recovery, restoringPower);
        }

        static void Build(StrategicPlan p,DoctrineContext c,FriendlyUnit u)
        {
            if(Active(c,u,out _)) return;
            var econ=c.Observation.Economy;
            ushort id=0;
            var deposit=p.Deposit;
            if(c.Large)
            {
                deposit=c.Expansion(u,107);
                if(u.Definition.Identity.IsCommandCore && deposit.HasValue &&
                    math.distance(c.Center(deposit.Value),u.Pose.Position)>u.Definition.Economy.WorkRange)
                    deposit=null;
                int factories=c.Planned(108);
                int generators=c.Planned(109);
                if(generators==0 || (p.Recovery || econ.EnergyGeneration<math.max(36, econ.EnergyDemand+24)) &&
                    !Pending(c,109)) id=109;
                else if(c.OwnedTypes.Contains(108) && c.OwnedTypes.Contains(107) &&
                    CanFundShield(p,c,u,110)) id=110;
                else if(c.Planned(106)==0 && u.Definition.Identity.IsCommandCore) id=106;
                else if(!p.Recovery && factories==0 && c.Planned(107)>0) id=108;
                else if(c.Planned(106)<6 && u.Definition.Identity.IsCommandCore) id=106;
                else if(deposit.HasValue && c.Planned(107)<6) id=107;
                else if(!p.Recovery && factories<c.Macro.FactoriesPerSeat) id=108;
                else if(!Pending(c,109) && generators<2+factories) id=109;
            }
            else
            {
                bool core = u.Definition.Identity.IsCommandCore;
                bool collect = DepositPlanning.Select(c, u, 107, !core, out var target, out var approach);
                if (c.AtlasSearchEnabled && !core && p.EstablishIncome && !collect && !c.Budget.IncomePending &&
                    !p.Recovery && c.Wrecks.Count == 0)
                {
                    DepositPlanning.Travel(c, u, 107, default, null);
                    c.Commands.Move(u, c.Routes.ScoutNearHome(c, u), AiObjectiveKind.Scout);
                    return;
                }
                // With mining intact the core can replace the lost line itself.
                // Do not tie it up training a worker first. Power still takes priority.
                bool trainWorker = core && (p.EstablishIncome || !((Budget)c.Budget).NeedsFactoryRebuild);
                var need = p.NextBuild(u, trainWorker, collect, collect && !core);
                if (c.AtlasReinforcementsEnabled && !core && p.Expand && c.Planned(107) == 1 &&
                    !c.Budget.IncomePending && c.Wrecks.Count == 0 &&
                    need is BuildNeed.None or BuildNeed.Income or BuildNeed.Power && (!collect || approach.HasValue))
                {
                    // A scout may have found a distant deposit while the approaches to home
                    // are still unexplored. Search the closer gap before committing to the trip.
                    var near = c.Routes.ScoutNearHome(c, u);
                    var home = c.Center(c.Observation.Home);
                    if (math.any(near != c.Cell(u.Pose.Position)) && (!collect ||
                        math.distance(home, c.Center(near)) + u.Definition.Combat.OpticalRange <
                        math.distance(home, c.Center(target))))
                    {
                        DepositPlanning.Travel(c, u, 107, default, null);
                        c.Commands.Move(u, near, AiObjectiveKind.Scout);
                        return;
                    }
                }
                // A reachable site may be worth waiting for, but only funded travel
                // commits the site and its cost. Reclaim is still useful while waiting.
                if (c.AtlasReinforcementsEnabled && need == BuildNeed.Income &&
                    c.Catalog.Value.TryGetById(107, out var mine) && !c.Budget.CanFund(u, mine, WorkKind.Construction))
                {
                    ((Budget)c.Budget).UnfundedMine = true;
                    if (core || c.Wrecks.Count == 0)
                    {
                        DepositPlanning.Travel(c, u, 107, default, null);
                        if (!core) c.Commands.Move(u, c.Cell(u.Pose.Position), AiObjectiveKind.Defend);
                        return;
                    }
                    need = BuildNeed.None;
                }
                if (DepositPlanning.Travel(c, u, 107, target, need == BuildNeed.Income ? approach : null)) return;
                deposit = target;
                id = need switch
                {
                    BuildNeed.Power => 109, BuildNeed.Worker => 106, BuildNeed.Production => 108,
                    BuildNeed.Income => 107, BuildNeed.Shield => 110, _ => (ushort)0
                };
            }
            if(id!=0 && c.Catalog.Value.TryGetById(id,out var def))
            {
                float2 pos;
                if(id==107)
                {
                    pos=c.Center(deposit.Value);
                    if(math.distance(pos,u.Pose.Position)>u.Definition.Economy.WorkRange)
                    {
                        if(!u.Definition.Identity.IsCommandCore)
                        {
                            var stance=ReachableGoal(c,u,deposit.Value+new int2(1,0));
                            c.Commands.Move(u,stance,AiObjectiveKind.Contest);
                            return;
                        }
                        if(!Has(c,106) && c.Catalog.Value.TryGetById(106,out var engineer) && Site(c,u,engineer,out var exit))
                            c.Commands.Work(u,WorkKind.Production,engineer,exit);
                        return;
                    }
                }
                else if(!Site(c,u,def,out pos,preferShallows: def.Identity.IsUniversalFactory))
                {
                    if (c.AtlasReinforcementsEnabled && def.Identity.IsUniversalFactory)
                        ((Budget)c.Budget).FactorySiteAvailable ??= false;
                    if(c.Large && def.Identity.IsStructure) ApproachConstructionSite(c,u,def);
                    return;
                }
                if(!c.Free(def,pos))
                {
                    if(id==107 && math.distance(pos,u.Pose.Position)<def.ChassisRadius+u.Definition.ChassisRadius &&
                        Site(c,u,u.Definition,out var stance))
                        c.Commands.Move(u,c.Cell(stance),AiObjectiveKind.Contest);
                    return;
                }
                if (id == 107 && c.AtlasSearchEnabled)
                    c.Commands.Emit(AiEventKind.BuilderArrived, u.Id, def:def, pos:pos);
                if (c.AtlasReinforcementsEnabled && def.Identity.IsUniversalFactory)
                    ((Budget)c.Budget).FactorySiteAvailable = true;
                bool emergencyPower = false;
                if (c.AtlasBudgetEnabled && id != 107 &&
                    !((Budget)c.Budget).ProtectIncome(c.Budget.Quote(u, def,
                        def.Identity.IsStructure ? WorkKind.Construction : WorkKind.Production)))
                {
                    emergencyPower = id == 109 && !c.Budget.Generator && !c.Budget.PowerPending && !c.Budget.IncomePending;
                    if (!emergencyPower)
                    {
                        c.Commands.Emit(AiEventKind.MineBudgetDeferred, u.Id, def:def);
                        return;
                    }
                }
                c.Commands.Move(u,c.Cell(u.Pose.Position),AiObjectiveKind.Defend);
                float draw=def.Combat.EnergyCost*u.Definition.Economy.BuildPower/def.Combat.BuildTime;
                if(c.Large) draw*=c.Macro.BuildPowerMultiplier;
                bool defer=id==109 && p.Recovery && econ.PendingRecoveryEnergyDemand+draw>econ.EnergyGeneration;
                c.Commands.Work(u,def.Identity.IsStructure?WorkKind.Construction:WorkKind.Production,def,pos,
                    status:defer?WorkStatus.Paused:WorkStatus.Active,
                    beforeOrder:emergencyPower ? AiEventKind.EmergencyPowerThenRetryMine : null);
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
            else if (!c.Large)
            {
                if (c.Budget.Generation.x <= 0 && !c.Budget.IncomePending)
                    c.Commands.Move(u, c.Routes.Explore(c, u, c.Observation.Search), AiObjectiveKind.Scout);
            }
            else if(econ.MassGeneration==0 && c.Map.Value.MassDeposits.Length>0)
            {
                int2 nearest=c.Observation.Search;
                float best=float.MaxValue;
                for(int i=0;i<c.Map.Value.MassDeposits.Length;i++)
                {
                    var cell=c.Map.Value.MassDeposits[i];
                    if(c.Observation.Influence.Visible(cell,c.Tick) ||
                        !DomainMovement.CanOccupy(ref c.Map.Value,cell,CombatDomain.Land)) continue;
                    float d=math.distancesq(c.Center(cell),u.Pose.Position);
                    if(d<best) { best=d; nearest=cell; }
                }
                c.Commands.Move(u,ReachableGoal(c,u,nearest),AiObjectiveKind.Scout);
            }
        }

        // Walk to a legal work stance when all sites within the builder's current reach are full.
        static void ApproachConstructionSite(DoctrineContext c,FriendlyUnit builder,UnitDefinitionBlob product)
        {
            var origin=c.Cell(builder.Pose.Position);
            for(int ring=1;ring<=LargeMatchSettings.ConstructionSearchRadius;ring++)
            for(int y=-ring;y<=ring;y++)
            for(int x=-ring;x<=ring;x++)
            {
                if(math.max(math.abs(x),math.abs(y))!=ring) continue;
                var site=origin+new int2(x,y);
                if(c.Observation.Deposits.Contains(site) || !c.Free(product,c.Center(site))) continue;
                for(int d=0;d<4;d++)
                {
                    var stance=site+new int2(d==0?1:d==1?-1:0,d==2?1:d==3?-1:0);
                    if(!c.Free(builder.Definition,c.Center(stance),ignoreActor:builder.Id) ||
                        math.any(ReachableGoal(c,builder,stance)!=stance)) continue;
                    c.Commands.Move(builder,stance,AiObjectiveKind.Contest,c.Center(stance));
                    return;
                }
            }
        }

        static void FirstOrder(StrategicPlan plan, DoctrineContext c, FriendlyUnit actor, int slot, bool restoringPower,
            FirstOrderRecovery recovery)
        {
            var input = AtlasFirstOrderOptions.Observe(plan, c, actor, recovery, out var line);
            var decision = c.FirstOrders.Begin(c, actor, input);
            decision.Line = line;
            decision.EqualAuthorityChoice = AtlasFirstOrderOptions.EqualAuthority(input);
            var commands = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match);
            int index = commands.Length;
            decision.Actual = decision.Intended;
            if (decision.Intended == FirstOrderPolicy.C0)
            {
                if (!restoringPower) Produce(plan, c, actor, slot);
            }
            else
            {
                var choice = decision.Intended switch
                {
                    FirstOrderPolicy.UpgradeT2 => FirstOrderChoice.UpgradeT2,
                    FirstOrderPolicy.Produce111 => FirstOrderChoice.Produce111,
                    _ => decision.EqualAuthorityChoice
                };
                var candidate = input.Candidates.Find(option => option.Choice == choice);
                if (candidate.Choice == FirstOrderChoice.None)
                {
                    decision.Actual = FirstOrderPolicy.None;
                    decision.NoCommandReason = FirstOrderNoCommand.CandidateUnavailable;
                    return;
                }
                decision.Choice = candidate.Choice;
                if (choice == FirstOrderChoice.UpgradeT2)
                    c.Commands.FirstOrder(actor, default, candidate.Position, TechTier.T2);
                else if (c.Catalog.Value.TryGetById(111, out var product))
                    c.Commands.FirstOrder(actor, product, candidate.Position, 0);
            }
            if (commands.Length > index) c.FirstOrders.Submitted(decision, index, commands[index]);
            else decision.NoCommandReason = FirstOrderNoCommand.C0DidNotIssue;
        }

        static void Produce(StrategicPlan p,DoctrineContext c,FriendlyUnit u,int factorySlot)
        {
            if(p.Recovery || c.Large && c.MobileCount>=c.ProductionLimit) return;
            var state=c.Factory(u);
            var targetTier=c.Large ? (factorySlot==7?TechTier.T3:factorySlot==4?TechTier.T2:TechTier.T1) : p.TargetTier;
            if(c.Endgame) targetTier=TechTier.Experimental;
            bool active=Active(c,u,out var order);
            if(active && order.Kind==WorkKind.FactoryUpgrade) return;
            if(active && order.Progress>=1 && c.Catalog.Value.TryGetById(order.UnitId,out var blocked))
            {
                if (order.Kind == WorkKind.Production && AlternateExit(c,u,order,blocked,out var alternate))
                    c.Commands.Retool(u,blocked,alternate,relocated:true);
                return;
            }
            if (c.AtlasReinforcementsEnabled)
            {
                Reinforce(p, c, u, state, active, order);
                return;
            }
            if(c.Large ? targetTier > state.BaseTier :
                !active && c.Budget.ShouldUpgrade(p, u, state.BaseTier, WorkKind.FactoryUpgrade))
            {
                if(!active) c.Commands.Retool(u,default,u.Pose.Position,state.BaseTier+1);
                return;
            }
            bool macroSwap=c.Large && active;
            if (!c.Large && active && (order.Kind != WorkKind.Production || order.Status != WorkStatus.Active ||
                order.Progress >= .5f || !p.HasUrgentNeed ||
                state.LastHotSwapTick != 0 && c.Tick - state.LastHotSwapTick < 3 * MatchState.TickRate)) return;
            int minimumUtility=int.MinValue;
            if(macroSwap)
            {
                if(factorySlot!=0 || order.Kind!=WorkKind.Production || order.Status!=WorkStatus.Active ||
                    order.Progress>=.25f || c.Observation.Contacts.Count==0 ||
                    state.LastHotSwapTick!=0 && c.Tick-state.LastHotSwapTick<15*MatchState.TickRate ||
                    !c.Catalog.Value.TryGetById(order.UnitId,out var current)) return;
                minimumUtility=Utility(p,current)+8;
            }
            int best=int.MinValue;
            UnitDefinitionBlob product=default;
            bool deferred=false;
            float2 exit=default;
            for(int i=0;i<c.Catalog.Value.Count;i++)
            {
                var def=c.Catalog.Value.GetByIndex(i);
                var id=def.Identity;
                if(id.Faction!=Faction.Atlas || id.IsCommandCore || id.IsStructure ||
                    (c.Large ? def.Weapon.Mode == WeaponMode.None : !SeatBudget.IsCombat(def)) ||
                    id.Tier>state.BaseTier) continue;
                if(c.Endgame && id.UnitId!=122) continue;
                if (!c.Large && active && !p.Needs.Confirmed(id.Role)) continue;
                var e=c.Observation.Economy;
                if (c.Large ? def.Combat.MassCost>e.MassStored+10*e.MassGeneration ||
                    def.Combat.EnergyCost>e.EnergyStored+10*e.EnergyGeneration : !c.Budget.CanFund(u, def)) continue;
                int utility=Utility(p,def);
                if(utility==int.MinValue || utility<minimumUtility) continue;
                bool wait = c.AtlasBudgetEnabled && !((Budget)c.Budget).ProtectIncome(c.Budget.Quote(u, def));
                // Rank funded production first. If every option risks the mine, wait and log the best candidate.
                if (best != int.MinValue && (wait != deferred ? wait : utility <= best)) continue;
                if (!Site(c,u,def,out var pos)) continue;
                best=utility; product=def; exit=pos; deferred=wait;
            }
            if(product.Identity.UnitId==0) return;
            if (deferred)
            {
                c.Commands.Emit(AiEventKind.MineBudgetDeferred, u.Id, def:product);
                return;
            }
            var module=UniversalFactoryMath.ModuleForDomain(product.Identity.Domain);
            if(active && (module==state.ActiveModule || order.Progress>.8f)) return;
            c.Commands.Retool(u,product,exit);
        }

        static void Reinforce(StrategicPlan plan, DoctrineContext c, FriendlyUnit actor,
            UniversalFactoryState state, bool active, WorkOrder order)
        {
            if (active && (order.Kind != WorkKind.Production || order.Status != WorkStatus.Active)) return;
            var budget = (Budget)c.Budget;
            var best = (funded: false, utility: 0);
            UnitDefinitionBlob product = default;
            float2 exit = default;
            AiEventKind? wait = null;
            for (int i = 0; i < c.Catalog.Value.Count; i++)
            {
                var candidate = c.Catalog.Value.GetByIndex(i);
                var id = candidate.Identity;
                if (id.Faction != Faction.Atlas || id.IsStructure || id.IsCommandCore || id.Tier > state.BaseTier ||
                    !Site(c, actor, candidate, out var position)) continue;

                // A scout already in the field or on order can investigate new echoes.
                // Additional scouts compete with routine support, even in quiet sectors.
                bool covered = id.Role == TacticalRole.ReconSensor &&
                    c.Observation.RoleCounts[(int)id.Role] + budget.PendingRoles[(int)id.Role] > 0;
                int utility = SeatBudget.IsCombat(candidate) ? Utility(plan, candidate, covered ? 1 : null) : 0;
                if (active && (order.Progress >= .5f || !plan.Needs.Confirmed(id.Role) ||
                    UniversalFactoryMath.ModuleMatchesDomain(state.ActiveModule, id.Domain) ||
                    state.LastHotSwapTick != 0 && c.Tick - state.LastHotSwapTick < 3 * MatchState.TickRate))
                    utility = 0;

                // Keep the best legal alternative even when the policy chooses to wait.
                // The core handles engineering support, so a worker has no combat priority.
                var quote = budget.Quote(actor, candidate);
                AiEventKind? reason = !budget.CanFund(quote) ? AiEventKind.FactoryAwaitingFunds :
                    !budget.ProtectIncome(quote) ? AiEventKind.MineBudgetDeferred : null;
                var rank = (funded: !reason.HasValue, utility);
                if (utility <= 0 || rank.CompareTo(best) <= 0) continue;
                best = rank;
                product = candidate;
                exit = position;
                wait = reason;
            }
            if (!active && state.BaseTier < TechTier.Experimental &&
                budget.ShouldUpgrade(plan, actor, state.BaseTier, WorkKind.FactoryUpgrade))
                c.Commands.Retool(actor, default, actor.Pose.Position, state.BaseTier + 1);
            else if (wait.HasValue)
                c.Commands.Emit(wait.Value, actor.Id, def: product, pos: exit);
            else if (best.utility > 0)
                c.Commands.Retool(actor, product, exit);
        }
    }
}

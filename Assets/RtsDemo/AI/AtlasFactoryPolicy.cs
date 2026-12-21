using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using static RtsDemo.AI.DoctrinePlanning;

namespace RtsDemo.AI
{
    // A seat reuses this scratch space for its factories in decision order.
    // The simulation permits an instant module change with the requested C0
    // product. A busy line can exchange paid work, but cannot start an upgrade.
    internal sealed partial class AtlasFactoryPolicy
    {
        readonly StrategicPlan plan;
        readonly DoctrineContext c;
        readonly AtlasFactionDoctrine.Budget budget;
        readonly List<AtlasFactoryOption> legal = new();
        readonly List<AtlasFactoryOption> excluded;
        internal bool BreakthroughInProgress { get; private set; }

        internal AtlasFactoryPolicy(StrategicPlan plan, DoctrineContext context)
        {
            this.plan = plan;
            c = context;
            budget = (AtlasFactionDoctrine.Budget)c.Budget;
            if (c.Manager.HasBuffer<AtlasFactoryDecision>(c.Match))
                excluded = new List<AtlasFactoryOption>();
        }

        internal void Decide(FriendlyUnit actor, bool restoringPower)
        {
            legal.Clear();
            excluded?.Clear();
            var state = c.Factory(actor);
            bool active = CurrentOrder(actor, state, out var order);
            var task = Build(actor, state, active, order, restoringPower);
            var decision = new AtlasFactoryDecision
            {
                Seat = actor.Seat, Factory = actor.Id, Tick = c.Tick, Tier = state.BaseTier, Module = state.ActiveModule,
                CurrentOrder = active ? order.Id : 0, Committed = budget.Committed, Available = budget.Available,
                Task = task, CandidateCount = legal.Count
            };
            var choice = Choose(actor, state, order, ref decision);
            var commands = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match);
            int index = commands.Length;
            Submit(actor, choice);
            // 新指令要到调度之后才结算。开工当轮与后续有在办订单的各轮都要留下守军。
            if (commands.Length > index && choice.Preference == AtlasFactoryPreference.Breakthrough ||
                active && (order.Kind == WorkKind.FactoryUpgrade && order.UpgradeTier == TechTier.Experimental ||
                           order.Kind == WorkKind.Production && order.UnitId == AtlasColossusRoute.Product))
                BreakthroughInProgress = true;
            if (commands.Length > index && commands[index].TargetUnitId == AtlasColossusRoute.Product &&
                choice.Action is (AtlasFactoryAction.Produce or AtlasFactoryAction.ChangeExit) &&
                decision.SiegeObservedTick != 0)
                c.Observation.Influence.Tactics.ColossusObjective = (decision.SiegePosition, decision.SiegeObservedTick);
            if (excluded == null) return;
            var options = c.Manager.GetBuffer<AtlasFactoryOption>(c.Match);
            decision.Start = options.Length;
            foreach (var option in legal) options.Add(option);
            foreach (var option in excluded) options.Add(option);
            decision.ExcludedCount = excluded.Count;
            decision.Choice = choice;
            decision.CommandIndex = commands.Length > index ? index : -1;
            decision.Command = commands.Length > index ? commands[index] : default;
            c.Manager.GetBuffer<AtlasFactoryDecision>(c.Match).Add(decision);
        }

        bool CurrentOrder(FriendlyUnit actor, UniversalFactoryState state, out WorkOrder order)
        {
            // Settlement checks the factory's own reference before the builder
            // assignment. The shared active index otherwise skips unassigned jobs.
            if (state.ActiveOrderId != 0 && state.ActiveOrderId != c.Assignment(actor).OrderId)
            {
                var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
                foreach (int index in c.Orders.Active)
                {
                    order = orders[index];
                    if (order.SeatIndex == actor.Seat && order.Id == state.ActiveOrderId &&
                        order.Status <= WorkStatus.Paused) return true;
                }
            }
            return Active(c, actor, out order);
        }

        void Offer(AtlasFactoryOption option)
        {
            if (option.Exclusion != AtlasFactoryExclusion.None) excluded?.Add(option);
            else
            {
                option.Ordinal = legal.Count;
                legal.Add(option);
            }
        }

        AtlasFactoryTask Build(FriendlyUnit actor, UniversalFactoryState state, bool active,
            WorkOrder order, bool restoringPower)
        {
            if (restoringPower) return AtlasFactoryTask.PausedConsumers;
            if (plan.Recovery) return AtlasFactoryTask.PowerRecovery;
            foreach (var pending in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true))
                if (pending.FactorySimId == actor.Id) return AtlasFactoryTask.Queued;
            if (active)
            {
                if (order.Kind != WorkKind.Production) return AtlasFactoryTask.Occupied;
                Offer(new AtlasFactoryOption { Action = AtlasFactoryAction.Keep });
                if (order.Status == WorkStatus.Paused) return AtlasFactoryTask.Policy;
                if (order.Progress >= 1)
                {
                    if (c.Catalog.Value.TryGetById(order.UnitId, out var paid) &&
                        (order.ExitBlocked || !c.Free(paid, order.Position, order.Id)))
                    {
                        bool found = Site(c, actor, paid, out var exit);
                        Offer(new AtlasFactoryOption
                        {
                            Action = AtlasFactoryAction.ChangeExit, Product = order.UnitId, Position = exit,
                            Module = state.ActiveModule, Tier = paid.Identity.Tier,
                            Exclusion = found ? AtlasFactoryExclusion.None : AtlasFactoryExclusion.NoAlternateExit
                        });
                    }
                    return AtlasFactoryTask.Policy;
                }
            }
            for (int i = 0; i < c.Catalog.Value.Count; i++)
            {
                var product = c.Catalog.Value.GetByIndex(i);
                var id = product.Identity;
                if (id.Faction != Faction.Atlas || id.IsStructure || id.IsCommandCore || id.Tier > TechTier.T3) continue;
                var option = new AtlasFactoryOption
                {
                    Action = active ? AtlasFactoryAction.ChangeProduct : AtlasFactoryAction.Produce,
                    Product = id.UnitId, Tier = id.Tier, Module = UniversalFactoryMath.ModuleForDomain(id.Domain),
                    Cost = new float2(product.Combat.MassCost, product.Combat.EnergyCost), Work = product.Combat.BuildTime
                };
                if (id.Tier > state.BaseTier) option.Exclusion = AtlasFactoryExclusion.Tier;
                else if (option.Module == FactoryModuleKind.None) option.Exclusion = AtlasFactoryExclusion.Module;
                else if (!Site(c, actor, product, out option.Position))
                {
                    // A body in the way can delay delivery but does not make
                    // a legal production site invalid at order acceptance.
                    if (Site(c, actor, product, out option.Position, terrainOnly: true))
                        option.Risk = AtlasFactoryRisk.BlockedExit;
                    else option.Exclusion = AtlasFactoryExclusion.Terrain;
                }
                Offer(option);
            }
            var upgrade = new AtlasFactoryOption
            {
                Action = AtlasFactoryAction.Upgrade, Tier = state.BaseTier + 1, Position = actor.Pose.Position
            };
            if (active) upgrade.Exclusion = AtlasFactoryExclusion.Occupied;
            else if (WorkCosts.ForUpgrade(WorkKind.FactoryUpgrade, upgrade.Tier, out float mass, out float energy, out upgrade.Work))
                upgrade.Cost = new float2(mass, energy);
            else upgrade.Exclusion = AtlasFactoryExclusion.MaximumTier;
            Offer(upgrade);
            if (legal.Count == 0) return AtlasFactoryTask.NoCandidates;
            if (!active) Offer(new AtlasFactoryOption { Action = AtlasFactoryAction.Wait });
            return AtlasFactoryTask.Policy;
        }

        // Prices, committed spending and role priorities enter only after all
        // legal actions are known. Preserve catalog order for equal rankings.
        AtlasFactoryOption Choose(FriendlyUnit actor, UniversalFactoryState state, WorkOrder order,
            ref AtlasFactoryDecision decision)
        {
            for (int i = 0; i < legal.Count; i++)
            {
                var option = legal[i];
                switch (option.Action)
                {
                    case AtlasFactoryAction.Keep:
                    case AtlasFactoryAction.Wait:
                        option.Preference = AtlasFactoryPreference.Hold;
                        break;
                    case AtlasFactoryAction.ChangeExit:
                        if (c.AtlasOpening == AtlasOpeningVersion.Encounters && option.Product == AtlasColossusRoute.Product)
                            RankColossusExit(actor, order, ref option, ref decision);
                        else option.Preference = AtlasFactoryPreference.Deliver;
                        break;
                    case AtlasFactoryAction.Upgrade:
                        var proposal = budget.Quote(actor, actor.Definition, WorkKind.FactoryUpgrade, upgrade: option.Tier);
                        option.Risk = budget.FactoryRisk(proposal);
                        if (c.AtlasOpening == AtlasOpeningVersion.Encounters && option.Tier == TechTier.Experimental)
                            RankBreakthrough(actor, ref option, ref decision);
                        else if (budget.PrefersUpgrade(plan, actor, state.BaseTier, proposal) && option.Risk == AtlasFactoryRisk.None)
                            option.Preference = AtlasFactoryPreference.Upgrade;
                        break;
                    default:
                        RankProduction(ref option, actor, state, order, ref decision);
                        break;
                }
                legal[i] = option;
            }
            legal.Sort(Compare);
            return legal.Count == 0 ? default : legal[0];
        }

        static int Compare(AtlasFactoryOption a, AtlasFactoryOption b)
        {
            int priority = b.Preference.CompareTo(a.Preference);
            if (priority != 0) return priority;
            int utility = b.Utility.CompareTo(a.Utility);
            return utility != 0 ? utility : a.Ordinal.CompareTo(b.Ordinal);
        }

        void RankProduction(ref AtlasFactoryOption option, FriendlyUnit actor, UniversalFactoryState state, WorkOrder order,
            ref AtlasFactoryDecision decision)
        {
            c.Catalog.Value.TryGetById(option.Product, out var product);
            option.Risk |= budget.FactoryRisk(budget.Quote(actor, product));
            if (c.AtlasOpening == AtlasOpeningVersion.Encounters)
            {
                // 转产仍是合法选项，但不占用正在补兵的产线造巨像，也不丢掉已投入的巨像进度。
                if (option.Action == AtlasFactoryAction.ChangeProduct &&
                    (option.Product == AtlasColossusRoute.Product || order.UnitId == AtlasColossusRoute.Product))
                {
                    option.Risk |= AtlasFactoryRisk.AlreadyCommitted;
                    return;
                }
                if (option.Product == AtlasColossusRoute.Product)
                {
                    RankBreakthrough(actor, ref option, ref decision);
                    return;
                }
            }
            var role = product.Identity.Role;
            bool covered = role == TacticalRole.ReconSensor &&
                c.Observation.RoleCounts[(int)role] + budget.PendingRoles[(int)role] > 0;
            option.Utility = SeatBudget.IsCombat(product) ? Utility(plan, product, covered ? 1 : null) : 0;
            // Only one patrol is dispatched. A low role weight alone still wins
            // against a large fielded army. Keep a spare as a fundable fallback
            // after actual fire support, including across factories in this pass.
            if (c.AtlasOpening == AtlasOpeningVersion.Encounters && covered &&
                (budget.PendingRoles[(int)role] > 0 || HasPatrol()))
                option.Utility = math.min(1, option.Utility);
            if (option.Action == AtlasFactoryAction.ChangeProduct && (order.Progress >= .5f ||
                !plan.Needs.Confirmed(role) || state.ActiveModule == option.Module ||
                state.LastHotSwapTick != 0 && c.Tick - state.LastHotSwapTick < 3 * MatchState.TickRate))
                option.Utility = 0;
            if (option.Utility > 0 && (option.Risk & AtlasFactoryRisk.BlockedExit) == 0)
                option.Preference = option.Risk == AtlasFactoryRisk.None
                    ? AtlasFactoryPreference.Reinforce : AtlasFactoryPreference.Deferred;
        }

        bool HasPatrol()
        {
            // Production runs before dispatch. A scout last assigned to guard
            // duty may still be unavailable. A new delivery is available now.
            foreach (var unit in c.Allies)
                if (unit.Seat == c.Seat.SeatIndex && unit.Definition.Identity.Role == TacticalRole.ReconSensor &&
                    (!c.Movement.TryGetValue(unit.Id, out var order) || order.Task != AtlasTacticalTask.Defend))
                    return true;
            return false;
        }

        void Submit(FriendlyUnit actor, AtlasFactoryOption choice)
        {
            switch (choice.Action)
            {
                case AtlasFactoryAction.Upgrade:
                    c.Commands.Retool(actor, default, choice.Position, choice.Tier);
                    break;
                case AtlasFactoryAction.Produce:
                case AtlasFactoryAction.ChangeProduct:
                case AtlasFactoryAction.ChangeExit:
                    if (c.Catalog.Value.TryGetById(choice.Product, out var product))
                        c.Commands.Retool(actor, product, choice.Position, relocated: choice.Action == AtlasFactoryAction.ChangeExit);
                    break;
                case AtlasFactoryAction.Wait:
                case AtlasFactoryAction.Keep:
                    if (legal.Count > 1 && legal[1].Preference == AtlasFactoryPreference.Deferred &&
                        c.Catalog.Value.TryGetById(legal[1].Product, out var deferred))
                        c.Commands.Emit(legal[1].Risk == AtlasFactoryRisk.Budget
                            ? AiEventKind.FactoryAwaitingFunds : AiEventKind.MineBudgetDeferred,
                            actor.Id, def: deferred, pos: legal[1].Position);
                    break;
            }
        }
    }
}

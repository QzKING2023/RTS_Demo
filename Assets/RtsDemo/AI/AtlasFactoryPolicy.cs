using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using static RtsDemo.AI.DoctrinePlanning;

namespace RtsDemo.AI
{
    // 同席母厂按顺序共用当轮预算。改装需要时间，工厂只能逐阶升级到 T3。
    internal sealed class AtlasFactoryPolicy
    {
        readonly StrategicPlan plan;
        readonly DoctrineContext c;
        readonly AtlasFactionDoctrine.Budget budget;
        readonly List<AtlasFactoryOption> legal = new();
        readonly List<AtlasFactoryOption> excluded;

        internal AtlasFactoryPolicy(StrategicPlan plan, DoctrineContext context)
        {
            this.plan = plan;
            c = context;
            budget = (AtlasFactionDoctrine.Budget)c.Budget;
            if (c.Manager.HasBuffer<AtlasFactoryDecision>(c.Match))
                excluded = new List<AtlasFactoryOption>();
        }

        internal static FactoryModuleKind InitialModule(DoctrineContext c, StrategicPlan plan,
            UnitDefinitionBlob factory, float2 site)
        {
            ushort id = factory.Identity.UnitId;
            if (plan.UrgentNeed(TacticalRole.AAInterceptor) > 0 && CanLaunchAt(c, id, site, 105)) return FactoryModuleKind.Air;
            bool land = HasLandExit(c, id, site);
            if ((!land || NavalThreat(c)) && CanLaunchAt(c, id, site, 114)) return FactoryModuleKind.Naval;
            return land ? FactoryModuleKind.Land : FactoryModuleKind.Air;
        }

        // 厂址和初始挂件都按 T1 轻型坦克（111）能否驶出厂区判断。
        internal static bool HasLandExit(DoctrineContext c, ushort factoryId, float2 site) =>
            CanLaunchAt(c, factoryId, site, 111);

        static bool CanLaunchAt(DoctrineContext c, ushort factoryId, float2 site, ushort productId) =>
            c.Catalog.Value.TryGetById(productId, out var product) &&
            AtlasFactoryExit.CanStart(ref c.Map.Value, factoryId, site, product);

        // 每局各席只缓存不可变的地形判定。实体占位、集结点和订单状态每轮重新读取。
        internal static bool CanLaunch(DoctrineContext c, FriendlyUnit line, UnitDefinitionBlob product)
        {
            var exits = c.Observation.Influence.FactoryExits;
            var key = (producer: line.Definition.Identity.UnitId, site: line.Pose.Position, product: product.Identity.UnitId);
            if (!exits.TryGetValue(key, out bool allowed))
                exits[key] = allowed = AtlasFactoryExit.CanStart(ref c.Map.Value, key.producer, key.site, product);
            return allowed;
        }

        static bool NavalThreat(DoctrineContext c) => c.Observation.Contacts.Exists(contact =>
            (contact.Echo.Mask & IntelMask.Sonar) != 0 || (contact.Echo.Mask & IntelMask.Optical) != 0 &&
            contact.Domain is CombatDomain.SeaSurface or CombatDomain.Submerged);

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
            var choice = Choose(actor, state, order);
            var commands = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match);
            int index = commands.Length;
            if (choice.Action == AtlasFactoryAction.Relocate)
                decision.Relocation = Relocate(actor, order, choice);
            else Submit(actor, choice);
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
            // 与仿真一致，已经付款的任务仍然占线，即使工程指派被临时解除。
            bool assigned = Active(c, actor, out order);
            if (assigned && order.HasInvestment) return true;
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
            foreach (int index in c.Orders.Active)
            {
                var pending = orders[index];
                if (pending.SeatIndex != actor.Seat || pending.ProducerId != actor.Id ||
                    pending.Status > WorkStatus.Paused || !pending.IsAtlasLineWork) continue;
                if (!pending.HasInvestment && pending.Id != state.ActiveOrderId) continue;
                order = pending;
                if (pending.HasInvestment) return true;
                assigned = true;
            }
            return assigned;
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
            if (state.Retooling || state.BaseTier != actor.Definition.Identity.Tier ||
                state.ActiveModule == FactoryModuleKind.None || state.ActiveModule > FactoryModuleKind.Naval)
                return AtlasFactoryTask.Occupied;
            foreach (var pending in c.Manager.GetBuffer<AtlasRelocationCommand>(c.Match, true))
                if (pending.SeatIndex == actor.Seat && pending.BuildingId == actor.Id) return AtlasFactoryTask.Queued;
            foreach (var pending in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true))
                if (pending.FactorySimId == actor.Id) return AtlasFactoryTask.Queued;
            var building = c.Manager.GetComponentData<AtlasBuilding>(actor.Entity);
            if (!building.IsDeployed)
            {
                if (building.IsAirborne && OfferLanding(actor, building)) return AtlasFactoryTask.Policy;
                return AtlasFactoryTask.Occupied;
            }
            var flights = c.Observation.Influence.FactoryFlights;
            if (flights.TryGetValue(actor.Id, out var flight) && (!active || order.Id != flight.order))
                flights.Remove(actor.Id);
            if (restoringPower) return AtlasFactoryTask.PausedConsumers;
            if (plan.Recovery) return AtlasFactoryTask.PowerRecovery;
            if (active)
            {
                if (order.Kind != WorkKind.Production) return AtlasFactoryTask.Occupied;
                Offer(new AtlasFactoryOption { Action = AtlasFactoryAction.Keep });
                if (order.Status == WorkStatus.Paused || order.Id != c.Assignment(actor).OrderId)
                    return AtlasFactoryTask.Policy;
                // 支付完毕后不能转产。出口受阻时，只要有合法落点就能选择带成品转移。
                if (order.Progress >= 1)
                {
                    if (order.ExitBlocked && order.PaidTick > 0) OfferTakeoff(actor, order);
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
                    Product = id.UnitId, Tier = id.Tier, Module = AtlasBuilding.IsEngineer(id.UnitId)
                        ? state.ActiveModule : UniversalFactoryMath.ModuleForDomain(id.Domain),
                    Cost = new float2(product.Combat.MassCost, product.Combat.EnergyCost), Work = product.Combat.BuildTime
                };
                if (id.Tier > state.BaseTier) option.Exclusion = AtlasFactoryExclusion.Tier;
                else if (option.Module == FactoryModuleKind.None) option.Exclusion = AtlasFactoryExclusion.Module;
                else if (!CanLaunch(c, actor, product))
                    option.Exclusion = AtlasFactoryExclusion.Terrain;
                else if (!Site(c, actor, product, out option.Position))
                {
                    // 可见单位挡住集结点只影响偏好，不能删掉地形允许的兵种。
                    if (!Site(c, actor, product, out option.Position, terrainOnly: true))
                        option.Position = actor.Pose.Position;
                    option.Risk = AtlasFactoryRisk.BlockedExit;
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

        void OfferTakeoff(FriendlyUnit actor, WorkOrder order)
        {
            if (!LandingSite(actor, order.UnitId, actor.Pose.Position, out var site)) return;
            float waited = (c.Tick - order.PaidTick) / (float)MatchState.TickRate;
            float seconds = 2 * AtlasBuilding.FactoryVerticalSeconds +
                math.distance(actor.Pose.Position, site) / AtlasBuilding.FactoryFlightSpeed;
            var risk = waited < seconds ? AtlasFactoryRisk.TooLate :
                CanSuspend(actor, seconds) ? AtlasFactoryRisk.None : AtlasFactoryRisk.Defence;
            // 起飞遭拒或落地后仍受阻时，规则策略不会为同一订单再次起飞。
            if (c.Observation.Influence.FactoryFlights.TryGetValue(actor.Id, out var previous) &&
                previous.order == order.Id) risk |= AtlasFactoryRisk.AlreadyCommitted;
            Offer(new AtlasFactoryOption
            {
                Action = AtlasFactoryAction.Relocate, Product = order.UnitId, Position = site, Seconds = seconds, Risk = risk
            });
        }

        bool OfferLanding(FriendlyUnit actor, AtlasBuilding building)
        {
            if (!c.Observation.Influence.FactoryFlights.TryGetValue(actor.Id, out var flight) ||
                building.LandingRequested && !building.LandingBlocked) return false;
            var site = flight.site;
            if (building.LandingBlocked && (c.Tick - flight.tick < MatchState.TickRate ||
                !LandingSite(actor, flight.product, flight.site, out site))) return false;
            Offer(new AtlasFactoryOption
            {
                Action = AtlasFactoryAction.Relocate, Product = flight.product, Position = site,
                Seconds = AtlasBuilding.FactoryVerticalSeconds +
                    math.distance(actor.Pose.Position, site) / AtlasBuilding.FactoryFlightSpeed
            });
            return true;
        }

        bool LandingSite(FriendlyUnit actor, ushort productId, float2 excludedSite, out float2 site)
        {
            site = default;
            if (!c.Catalog.Value.TryGetById(actor.Definition.Identity.UnitId, out var factory) ||
                !c.Catalog.Value.TryGetById(productId, out var product)) return false;
            // 只选附近已探明的地块。现场有新阻挡时由仿真拒绝落地，不推断障碍物身份。
            var origin = c.Cell(actor.Pose.Position);
            for (int ring = 1; ring <= 2; ring++)
            for (int y = -ring; y <= ring; y++)
            for (int x = -ring; x <= ring; x++)
            {
                if (math.max(math.abs(x), math.abs(y)) != ring) continue;
                int2 cell = origin + new int2(x, y);
                if (math.any(cell < 0 | cell >= c.Map.Value.Size) || !c.Observation.Influence.Explored(cell)) continue;
                var candidate = c.Center(cell);
                if (math.all(candidate == excludedSite) || !c.Free(factory, candidate, ignoreActor: actor.Id) ||
                    !AtlasFactoryExit.CanStart(ref c.Map.Value, factory.Identity.UnitId, candidate, product)) continue;
                site = candidate;
                return true;
            }
            return false;
        }

        AtlasRelocationCommand Relocate(FriendlyUnit actor, WorkOrder order, AtlasFactoryOption choice)
        {
            var command = new AtlasRelocationCommand
            {
                BuildingId = actor.Id, SeatIndex = actor.Seat, Target = choice.Position,
                Action = c.Manager.GetComponentData<AtlasBuilding>(actor.Entity).IsAirborne
                    ? AtlasFlightAction.Land : AtlasFlightAction.TakeOff
            };
            c.Manager.GetBuffer<AtlasRelocationCommand>(c.Match).Add(command);
            c.Observation.Influence.FactoryFlights[actor.Id] = (order.Id, choice.Product, choice.Position, c.Tick);
            if (c.Catalog.Value.TryGetById(actor.Definition.Identity.UnitId, out var factory))
                c.ReserveSite(factory, choice.Position);
            return command;
        }

        // Prices, committed spending and role priorities enter only after all
        // legal actions are known. Preserve catalog order for equal rankings.
        AtlasFactoryOption Choose(FriendlyUnit actor, UniversalFactoryState state, WorkOrder order)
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
                    case AtlasFactoryAction.Relocate:
                        if (option.Risk == AtlasFactoryRisk.None) option.Preference = AtlasFactoryPreference.Deliver;
                        break;
                    case AtlasFactoryAction.Upgrade:
                        var proposal = budget.Quote(actor, actor.Definition, WorkKind.FactoryUpgrade, upgrade: option.Tier);
                        option.Seconds = budget.FactorySeconds(proposal);
                        option.Risk = budget.FactoryRisk(proposal);
                        if (budget.UpgradingFactory()) option.Risk |= AtlasFactoryRisk.AlreadyCommitted;
                        if (!CanSuspend(actor, option.Seconds)) option.Risk |= AtlasFactoryRisk.Defence;
                        if (option.Risk == AtlasFactoryRisk.None) option.Preference = AtlasFactoryPreference.Upgrade;
                        break;
                    default:
                        RankProduction(ref option, actor, state, order);
                        break;
                }
                legal[i] = option;
            }
            legal.Sort(Compare);
            return legal.Count == 0 ? default : legal[0];
        }

        bool CanSuspend(FriendlyUnit actor, float seconds)
        {
            // 至少有一支作战部队保护侦察和采矿。唯一的防空缺口要先补上。
            var observation = c.Observation;
            if (!budget.Worker || !budget.HasMiningIncome || observation.CombatCount < 2 ||
                observation.CombatCount == observation.RoleCounts[(int)TacticalRole.ReconSensor]) return false;
            foreach (var option in legal)
                if (option.Action == AtlasFactoryAction.Produce &&
                    c.Catalog.Value.TryGetById(option.Product, out var product) &&
                    plan.UrgentNeed(product.Identity.Role) > 0) return false;
            foreach (var contact in observation.Contacts)
            {
                // 只用当前信号，按来向估计敌人在停工期间会不会进入基地或厂区。
                if (Approaches(contact.Echo, actor.Pose.Position) ||
                    Approaches(contact.Echo, c.Center(observation.Home))) return false;
            }
            return true;

            bool Approaches(IntelEcho echo, float2 center)
            {
                float2 delta = echo.Position - center;
                float speedSq = math.lengthsq(echo.Velocity);
                float t = speedSq > 0 ? math.clamp(-math.dot(delta, echo.Velocity) / speedSq, 0, seconds) : 0;
                return math.length(delta + t * echo.Velocity) <= 4 * observation.CellSize;
            }
        }

        static int Compare(AtlasFactoryOption a, AtlasFactoryOption b)
        {
            int priority = b.Preference.CompareTo(a.Preference);
            if (priority != 0) return priority;
            int utility = b.Utility.CompareTo(a.Utility);
            if (utility != 0) return utility;
            int arrival = a.ArrivalSeconds.CompareTo(b.ArrivalSeconds);
            return arrival != 0 ? arrival : a.Ordinal.CompareTo(b.Ordinal);
        }

        void RankProduction(ref AtlasFactoryOption option, FriendlyUnit actor, UniversalFactoryState state, WorkOrder order)
        {
            c.Catalog.Value.TryGetById(option.Product, out var product);
            var quote = budget.Quote(actor, product);
            option.Risk |= budget.FactoryRisk(quote);
            bool changingModule = state.ActiveModule != option.Module;
            option.Seconds = budget.FactorySeconds(quote);
            var role = product.Identity.Role;
            bool covered = role == TacticalRole.ReconSensor &&
                c.Observation.RoleCounts[(int)role] + budget.PendingRoles[(int)role] > 0;
            option.Utility = SeatBudget.IsCombat(product) ? Utility(plan, product, covered ? 1 : null) : 0;
            // Only one patrol is dispatched. A low role weight alone still wins
            // against a large fielded army. Keep a spare as a fundable fallback
            // after actual fire support, including across factories in this pass.
            if (covered &&
                (budget.PendingRoles[(int)role] > 0 || HasPatrol()))
                option.Utility = math.min(1, option.Utility);
            if (!budget.Worker)
            {
                // 普通基地无法补员时，三种挂件都能直接生产两栖工程兵。
                option.Utility = option.Action == AtlasFactoryAction.Produce && AtlasBuilding.IsEngineer(option.Product)
                    && option.Tier == TechTier.T1 ? int.MaxValue : 0;
            }
            else if (option.Action == AtlasFactoryAction.ChangeProduct &&
                (!plan.Needs.Confirmed(role) || !WorthChanging(actor, order, product, quote, changingModule)))
                option.Utility = 0;
            else if (plan.UrgentNeed(role) > 0 && SeatBudget.IsCombat(product))
            {
                // 同一项紧急需求，比较交付和赶到目标附近的总时间。改装期间不生产。
                option.Utility = 8 * plan.Needs.Priority(role, 0) + 7;
                option.ArrivalSeconds = option.Seconds + ThreatDistance(actor, role) / product.Combat.MoveSpeed;
            }
            else if (option.Module == FactoryModuleKind.Naval && option.Utility > 0 && NavalThreat(c))
                option.Utility += 5;
            else if (!budget.HasMiningIncome && changingModule)
                // 尚未开矿时优先用现有挂件维持出兵，确有防空、反潜或海战需求时仍能改装。
                option.Utility = math.min(1, option.Utility);
            if (option.Utility > 0 && (option.Risk & AtlasFactoryRisk.BlockedExit) == 0)
                option.Preference = option.Risk == AtlasFactoryRisk.None
                    ? AtlasFactoryPreference.Reinforce : AtlasFactoryPreference.Deferred;
        }

        float ThreatDistance(FriendlyUnit actor, TacticalRole role)
        {
            float distance = float.PositiveInfinity;
            foreach (var contact in c.Observation.Contacts)
            {
                bool optical = (contact.Echo.Mask & IntelMask.Optical) != 0;
                bool relevant = role == TacticalRole.AAInterceptor
                    ? optical && contact.Domain == CombatDomain.Air
                    : (contact.Echo.Mask & IntelMask.Sonar) != 0 || optical && contact.Domain == CombatDomain.Submerged;
                if (relevant) distance = math.min(distance, math.distance(actor.Pose.Position, contact.Echo.Position));
            }
            return distance;
        }

        bool WorthChanging(FriendlyUnit actor, WorkOrder prior, UnitDefinitionBlob product,
            SeatBudget.WorkQuote quote, bool changingModule)
        {
            if (prior.UnitId == product.Identity.UnitId || AtlasBuilding.IsEngineer(prior.UnitId) ||
                !c.Catalog.Value.TryGetById(prior.UnitId, out var current)) return false;
            var role = current.Identity.Role;
            if ((role is TacticalRole.AAInterceptor or TacticalRole.AntiSub) &&
                math.isfinite(ThreatDistance(actor, role))) return false;

            // 若折算损失和改装停工已超过做完原产品所需的时间，先把原订单做完。
            var retained = quote.Order;
            float lost = math.max((prior.InvestedMass - retained.InvestedMass) / current.Combat.MassCost,
                (prior.InvestedEnergy - retained.InvestedEnergy) / current.Combat.EnergyCost);
            lost = math.max(lost, (float)(prior.CompletedWork - retained.CompletedWork) / current.Combat.BuildTime);
            float remaining = budget.FactorySeconds(new SeatBudget.WorkQuote(prior, current, true));
            return remaining > math.max(0, lost) * remaining / (1 - prior.Progress) +
                (changingModule ? UniversalFactoryMath.RetoolSeconds : 0);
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
                    if (c.Catalog.Value.TryGetById(choice.Product, out var product))
                        c.Commands.Retool(actor, product, choice.Position);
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

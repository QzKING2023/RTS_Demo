using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal abstract partial class SeatBudget
    {
        // Move only immediately executable responses ahead of discretionary
        // construction. Between producers the shared role count is updated by
        // the actual command, including a deferred factory retool.
        internal IEnumerable<FriendlyUnit> ExecutionOrder(StrategicPlan plan)
        {
            HashSet<uint> handled = null;
            if (!plan.Recovery && plan.HasUrgentNeed && !(plan.EstablishIncome && plan.Deposit.HasValue))
                foreach (var actor in builders)
                {
                    if (!plan.HasUrgentNeed) break;
                    if (work.ContainsKey(actor.Id) || !Producer(actor.Definition.Identity)) continue;
                    var tier = Tier(actor);
                    for (int i = 0; i < c.Catalog.Value.Count; i++)
                    {
                        var product = c.Catalog.Value.GetByIndex(i);
                        var id = product.Identity;
                        if (id.Faction != c.Seat.Faction || id.Tier > tier || plan.UrgentNeed(id.Role) == 0 ||
                            !IsCombat(product) || !CanFund(actor, product) ||
                            !DoctrinePlanning.Site(c, actor, product, out _)) continue;
                        (handled ??= new()).Add(actor.Id);
                        yield return actor;
                        break;
                    }
                }
            // A productive gate can otherwise spend every new increment before
            // a later-built engineer can connect an outlying deposit.
            if (!plan.Recovery && !plan.HasUrgentNeed && plan.Expand && plan.Deposit.HasValue && !IncomePending)
                foreach (var actor in builders)
                {
                    if (Producer(actor.Definition.Identity) || work.ContainsKey(actor.Id)) continue;
                    (handled ??= new()).Add(actor.Id);
                    yield return actor;
                }
            foreach (var actor in c.Allies)
                if (handled == null || !handled.Contains(actor.Id)) yield return actor;
        }

        internal BuildNeed DevelopmentBuild(StrategicPlan plan, FriendlyUnit builder)
        {
            if (NeedsRecovery || plan.HasUrgentNeed || Producers == 0 || ProducerPending || CapacityPending ||
                PowerPending) return BuildNeed.None;
            UnitDefinitionBlob line = default;
            foreach (var actor in builders)
            {
                if (!Producer(actor.Definition.Identity)) continue;
                // Wait for actual production. Idle, blocked and upgrading lines
                // cannot establish a shortage of production capacity.
                if (!work.TryGetValue(actor.Id, out var job) || job.Kind != WorkKind.Production ||
                    job.Progress <= 0 || job.Progress >= 1 ||
                    !c.Catalog.Value.TryGetById(job.UnitId, out var product) || !IsCombat(product)) return BuildNeed.None;
                line = actor.Definition;
            }
            // 已经升阶的母厂保留累计投入。另建一座时仍按目录中的 T1 初建费用报价。
            if (line.Identity.IsUniversalFactory && c.Catalog.Value.TryGetById(line.Identity.UnitId, out var initial))
                line = initial;
            var construction = Quote(builder, line, WorkKind.Construction);
            if (line.Identity.UnitId == 0 || !CanFund(construction)) return BuildNeed.None;
            int best = 0;
            UnitDefinitionBlob recruit = default;
            for (int i = 0; i < c.Catalog.Value.Count; i++)
            {
                var product = c.Catalog.Value.GetByIndex(i);
                var id = product.Identity;
                if (id.Faction != c.Seat.Faction || id.Tier != TechTier.T1 || !IsCombat(product)) continue;
                int score = DoctrinePlanning.Utility(plan, product);
                if (score <= best) continue;
                best = score;
                recruit = product;
            }
            if (best == 0) return BuildNeed.None;
            // Building and operating the new line are consecutive. Budget the
            // larger load, with all existing work including paused demand once.
            var extra = new float2(recruit.Combat.MassCost, recruit.Combat.EnergyCost) *
                (line.Economy.BuildPower / recruit.Combat.BuildTime);
            var demand = math.max(Demand(true, construction.Order), RecoveryDemand + extra);
            if (Generation.x < demand.x) return BuildNeed.None;
            return Generation.y < demand.y ? BuildNeed.Power : BuildNeed.Production;
        }

        // 不必等第一支部队离厂才扩大收入。用本厂实际速率估算下一阶的持续负荷，
        // 优先补足供给比例更低的一项。产线能否立即开工还要计入现有库存和其他订单。
        internal BuildNeed FactorySupply(bool canCollect, out bool explore)
        {
            explore = false;
            if (Producers == 0 || !Generator || !HasMiningIncome || PowerPending || IncomePending)
                return BuildNeed.None;
            float2 demand = default;
            foreach (var line in builders)
            {
                if (!line.Definition.Identity.IsUniversalFactory) continue;
                var tier = Tier(line);
                if (!WorkCosts.ForUpgrade(WorkKind.FactoryUpgrade, tier + 1, out var mass, out var energy, out var time))
                    continue;
                var order = Quote(line, line.Definition, WorkKind.FactoryUpgrade, upgrade:tier + 1).Order;
                float power = Power(order, true, order);
                demand = math.max(demand, new float2(mass, energy) * (power / time));
            }
            var supply = Generation - new float2(0, Upkeep);
            if (supply.y < demand.y && (!canCollect || supply.y * demand.x <= supply.x * demand.y))
                return BuildNeed.Power;
            if (supply.x >= demand.x) return BuildNeed.None;
            explore = !canCollect;
            return canCollect ? BuildNeed.Income : BuildNeed.None;
        }

        // An inland line cannot substitute for access to a naval exit. Include
        // upgrades already commissioned this decision to avoid paying twice.
        bool CanSupplyElsewhere(FriendlyUnit actor, TacticalRole role)
        {
            foreach (var other in builders)
            {
                if (other.Id == actor.Id || !Producer(other.Definition.Identity)) continue;
                var tier = Tier(other);
                if (work.TryGetValue(other.Id, out var job) && job.UpgradeTier > tier) tier = job.UpgradeTier;
                for (int i = 0; i < c.Catalog.Value.Count; i++)
                {
                    var product = c.Catalog.Value.GetByIndex(i);
                    var id = product.Identity;
                    if (id.Faction == c.Seat.Faction && id.Role == role && id.Tier <= tier && IsCombat(product) &&
                        DoctrinePlanning.Site(c, other, product, out _)) return true;
                }
            }
            return false;
        }

        internal bool ShouldUpgrade(StrategicPlan plan, FriendlyUnit actor, TechTier tier, WorkKind kind)
        {
            var proposal = Quote(actor, actor.Definition, kind, upgrade: tier + 1);
            if (tier == TechTier.Experimental || !CanFund(proposal)) return false;
            return PrefersUpgrade(plan, actor, tier, proposal);
        }

        internal bool PrefersUpgrade(StrategicPlan plan, FriendlyUnit actor, TechTier tier, in WorkQuote proposal)
        {
            if (plan.TargetTier > tier) return true;
            if (NeedsRecovery) return false;

            // A paid upgrade occupies a line once. Allow one equal-length refill
            // interval, reserving the rest of the seat's restart load throughout.
            var baseline = RecoveryDemand;
            var additional = math.max(float2.zero, Demand(true, proposal.Order) - baseline);
            if (math.any(Generation < baseline + .5f * additional)) return false;

            // Compare roles, not the tie-breaking tier bonus. A stronger variant of
            // an available role alone does not warrant taking a line offline.
            int ready = 0, locked = 0;
            for (int i = 0; i < c.Catalog.Value.Count; i++)
            {
                var product = c.Catalog.Value.GetByIndex(i);
                var id = product.Identity;
                if (id.Faction != actor.Definition.Identity.Faction || !IsCombat(product)) continue;
                int priority = plan.Needs.Priority(id.Role, plan.RoleWeights[(int)id.Role]);
                if (priority <= (id.Tier > tier ? locked : ready) ||
                    !DoctrinePlanning.Site(c, actor, product, out _)) continue;
                if (id.Tier <= tier && plan.UrgentNeed(id.Role) > 0) return false;
                if (id.Tier > tier)
                {
                    if (!CanSupplyElsewhere(actor, id.Role)) locked = priority;
                }
                else ready = priority;
            }
            return locked > ready;
        }
    }
}

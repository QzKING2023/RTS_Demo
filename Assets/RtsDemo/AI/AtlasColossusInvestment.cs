using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasFactoryPolicy
    {
        // 只在本席本轮决策内比较母厂。下一轮重新看战况、订单、库存与通路。
        Dictionary<uint, (AtlasColossusPassage passage, float2 exit, float seconds)> routes;
        AtlasColossusRoute.Approach approach;
        uint preferredFactory;

        void RankBreakthrough(FriendlyUnit actor, ref AtlasFactoryOption option, ref AtlasFactoryDecision decision)
        {
            if (c.OwnedTypes.Contains(AtlasColossusRoute.Product) || decision.Tier < c.Observation.FactoryTier)
                option.Risk |= AtlasFactoryRisk.AlreadyCommitted;
            var siege = c.Observation.Influence.Tactics.Siege;
            if (!siege.TryStalledCore(c, out var target))
                option.Risk |= AtlasFactoryRisk.NoStalledFront;
            else
            {
                decision.SiegePosition = target.Position;
                decision.SiegeObservedTick = target.ObservedTick;
                decision.SupportSeconds = siege.SupportSeconds;
            }
            decision.HomeGuards = CountHomeGuards();
            if (decision.HomeGuards == 0 || plan.HasUrgentNeed || AtlasSiege.HomeThreat(c))
                option.Risk |= AtlasFactoryRisk.Defence;
            if (!CanSustain(actor, option, out decision.ReinforcementReserve, out float work))
                option.Risk |= AtlasFactoryRisk.ReinforcementReserve;
            if (option.Risk != AtlasFactoryRisk.None) return;

            if (routes == null) CompareFactories(target, work);
            if (!routes.TryGetValue(actor.Id, out var route))
            {
                option.Risk |= AtlasFactoryRisk.AlreadyCommitted;
                return;
            }
            // 排在前面的母厂可能刚刚为增援留了出口，不能复用已被占据的格子。
            if (route.passage == AtlasColossusPassage.Open && actor.Id == preferredFactory &&
                c.Catalog.Value.TryGetById(AtlasColossusRoute.Product, out var giant) && !c.Free(giant, route.exit))
                route.passage = approach.Exit(actor, out route.exit, out route.seconds);
            decision.ColossusExit = route.exit;
            decision.TravelSeconds = route.seconds;
            if (route.passage != AtlasColossusPassage.Open)
                option.Risk |= route.passage == AtlasColossusPassage.NoExit
                    ? AtlasFactoryRisk.BlockedExit : AtlasFactoryRisk.NoRoute;
            else
            {
                decision.ArrivalSeconds = Arrival(actor, work, route.seconds);
                if (decision.SupportSeconds > 0 && decision.ArrivalSeconds >= decision.SupportSeconds)
                    option.Risk |= AtlasFactoryRisk.TooLate;
                if (actor.Id != preferredFactory) option.Risk |= AtlasFactoryRisk.AlreadyCommitted;
                if (option.Risk != AtlasFactoryRisk.None) return;
                option.Preference = AtlasFactoryPreference.Breakthrough;
                if (option.Action == AtlasFactoryAction.Produce) option.Position = route.exit;
            }
        }

        // 出口本身已能瞄准时无需会合。还要行军时按护卫最晚到位估算。
        static float Arrival(FriendlyUnit factory, float work, float travel) =>
            work / factory.Definition.Economy.BuildPower + travel +
            (travel > 0 ? AtlasColossusEscort.MaxWaitSeconds : 0);

        int CountHomeGuards()
        {
            // 生产先于本轮调度，只统计上轮已在附近待命、本轮仍能守家的成员。
            var home = c.Center(c.Observation.Home);
            int count = 0;
            foreach (var unit in c.Allies)
            {
                if (AtlasSiege.LandFighter(c, unit) &&
                    math.distance(home, unit.Pose.Position) <= 6 * c.Map.Value.CellSize &&
                    c.Movement.TryGetValue(unit.Id, out var prior) && prior.Task == AtlasTacticalTask.Hold)
                    count++;
            }
            return count;
        }

        bool CanSustain(FriendlyUnit actor, AtlasFactoryOption option, out float2 reserve, out float work)
        {
            reserve = default;
            work = 0;
            if (!c.Catalog.Value.TryGetById(111, out var tank) ||
                !c.Catalog.Value.TryGetById(AtlasColossusRoute.Product, out var giant)) return false;
            work = giant.Combat.BuildTime + (option.Action == AtlasFactoryAction.Upgrade ? option.Work : 0);
            // 已有订单的余款已计入 Committed。每座其他母厂再留一轮轻型坦克的费用，
            // 用这批增援的生产速率估计升级期间可用于下一笔订单的净收入。
            reserve = (budget.Producers - 1) * new float2(tank.Combat.MassCost, tank.Combat.EnergyCost);
            float power = actor.Definition.Economy.BuildPower;
            if (power <= 0 || budget.NeedsRecovery || !budget.Worker) return false;
            var surplus = budget.Generation - new float2(0, budget.Upkeep + budget.PausedUpkeep) -
                reserve * (power / tank.Combat.BuildTime);
            var due = budget.Committed + option.Cost + reserve;
            if (math.any(surplus <= 0) || !budget.Covers(due)) return false;
            if (option.Action != AtlasFactoryAction.Upgrade) return true;
            var next = new float2(giant.Combat.MassCost, giant.Combat.EnergyCost);
            return budget.Covers(due + next - surplus * (option.Work / power));
        }

        void CompareFactories(AtlasTacticalObservation target, float work)
        {
            routes = new();
            var idle = new List<FriendlyUnit>();
            var commands = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true);
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || !unit.Definition.Identity.IsUniversalFactory) continue;
                bool queued = false;
                foreach (var command in commands)
                {
                    if (command.FactorySimId != unit.Id) continue;
                    if (command.UpgradeBaseTier == TechTier.Experimental ||
                        command.TargetUnitId == AtlasColossusRoute.Product) return;
                    queued = true;
                }
                var state = c.Factory(unit);
                if (CurrentOrder(unit, state, out var job))
                {
                    if (job.Kind == WorkKind.FactoryUpgrade && job.UpgradeTier == TechTier.Experimental ||
                        job.Kind == WorkKind.Production && job.UnitId == AtlasColossusRoute.Product) return;
                    continue;
                }
                // 已经有实验级母厂时，哪怕它还忙，也不另付一笔升级费。
                if (!queued && state.BaseTier == c.Observation.FactoryTier) idle.Add(unit);
            }

            approach = new AtlasColossusRoute.Approach(c, target);
            float earliest = float.PositiveInfinity;
            foreach (var factory in idle)
            {
                var passage = approach.Exit(factory, out var exit, out float seconds);
                routes.Add(factory.Id, (passage, exit, seconds));
                if (passage != AtlasColossusPassage.Open) continue;
                float arrival = Arrival(factory, work, seconds);
                if (arrival > earliest || arrival == earliest && factory.Id >= preferredFactory) continue;
                earliest = arrival;
                preferredFactory = factory.Id;
            }
        }

        // 已经付清的巨像无需再次证明攻势受阻。本土告急时只核对回到核心附近的路线。
        IEnumerable<AtlasTacticalObservation?> DeliveryTargets()
        {
            if (AtlasSiege.HomeThreat(c))
            {
                yield return null;
                yield break;
            }
            foreach (var contact in c.Observation.Contacts)
            {
                var target = AtlasTacticalObservation.From(c, contact);
                if (target.StationaryCore(c)) yield return target;
            }
        }

        void RankColossusExit(FriendlyUnit actor, WorkOrder order, ref AtlasFactoryOption option,
            ref AtlasFactoryDecision decision)
        {
            option.Risk = AtlasFactoryRisk.NoRoute;
            var objective = c.Observation.Influence.Tactics.ColossusObjective;
            foreach (var target in DeliveryTargets())
            {
                var route = new AtlasColossusRoute.Approach(c, target);
                var passage = route.Exit(actor, out var exit, out float seconds, order.Id, order.Position);
                if (passage == AtlasColossusPassage.NoExit)
                {
                    option.Risk = AtlasFactoryRisk.BlockedExit;
                    return;
                }
                bool original = target is { } sight && objective is { } prior && math.all(sight.Position == prior.position);
                if (passage != AtlasColossusPassage.Open ||
                    !original && option.Risk == AtlasFactoryRisk.None && seconds >= decision.TravelSeconds) continue;
                option.Risk = AtlasFactoryRisk.None;
                option.Preference = AtlasFactoryPreference.Deliver;
                decision.ColossusExit = option.Position = exit;
                decision.TravelSeconds = seconds;
                decision.ArrivalSeconds = target.HasValue ? Arrival(actor, 0, seconds) : seconds;
                if (target is not { } current) return;
                decision.SiegePosition = current.Position;
                decision.SiegeObservedTick = current.ObservedTick;
                if (original) return;
            }
        }
    }
}

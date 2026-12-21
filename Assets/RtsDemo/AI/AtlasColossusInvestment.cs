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
        uint preferredFactory;

        void RankBreakthrough(FriendlyUnit actor, ref AtlasFactoryOption option, ref AtlasFactoryDecision decision)
        {
            if (c.OwnedTypes.Contains(AtlasColossusRoute.Product) || decision.Tier < c.Observation.FactoryTier)
                option.Risk |= AtlasFactoryRisk.AlreadyCommitted;
            if (!c.Observation.Influence.Tactics.Siege.TryStalledCore(c, out var target))
                option.Risk |= AtlasFactoryRisk.NoStalledFront;
            decision.HomeGuards = CountHomeGuards();
            if (decision.HomeGuards == 0 || plan.HasUrgentNeed || AtlasSiege.HomeThreat(c))
                option.Risk |= AtlasFactoryRisk.Defence;
            if (!CanSustain(actor, option, out decision.ReinforcementReserve))
                option.Risk |= AtlasFactoryRisk.ReinforcementReserve;
            if (option.Risk != AtlasFactoryRisk.None) return;

            if (routes == null) CompareFactories(target);
            if (!routes.TryGetValue(actor.Id, out var route))
            {
                option.Risk |= AtlasFactoryRisk.AlreadyCommitted;
                return;
            }
            // 排在前面的母厂可能刚刚为增援留了出口，不能复用已被占据的格子。
            if (route.passage == AtlasColossusPassage.Open && actor.Id == preferredFactory &&
                c.Catalog.Value.TryGetById(AtlasColossusRoute.Product, out var giant) && !c.Free(giant, route.exit))
                route.passage = AtlasColossusRoute.CheckExit(c, actor, target, out route.exit, out route.seconds);
            decision.ColossusExit = route.exit;
            decision.TravelSeconds = route.seconds;
            if (route.passage != AtlasColossusPassage.Open)
                option.Risk |= route.passage == AtlasColossusPassage.NoExit
                    ? AtlasFactoryRisk.BlockedExit : AtlasFactoryRisk.NoRoute;
            else if (actor.Id != preferredFactory)
                option.Risk |= AtlasFactoryRisk.AlreadyCommitted;
            else
            {
                option.Preference = AtlasFactoryPreference.Breakthrough;
                if (option.Action == AtlasFactoryAction.Produce) option.Position = route.exit;
            }
        }

        int CountHomeGuards()
        {
            // 生产先于本轮调度，只统计上轮已在附近待命、本轮仍能守家的成员。
            var home = c.Center(c.Observation.Home);
            int count = 0;
            foreach (var unit in c.Allies)
            {
                var id = unit.Definition.Identity;
                if (unit.Seat == c.Seat.SeatIndex && id.Domain == CombatDomain.Land &&
                    id.Role != TacticalRole.ReconSensor && SeatBudget.IsCombat(unit.Definition) &&
                    (unit.Definition.Weapon.TargetDomains & CombatDomainMask.Land) != 0 &&
                    math.distance(home, unit.Pose.Position) <= 6 * c.Map.Value.CellSize &&
                    c.Movement.TryGetValue(unit.Id, out var prior) && prior.Task == AtlasTacticalTask.Hold)
                    count++;
            }
            return count;
        }

        bool CanSustain(FriendlyUnit actor, AtlasFactoryOption option, out float2 reserve)
        {
            reserve = default;
            if (!c.Catalog.Value.TryGetById(111, out var tank) ||
                !c.Catalog.Value.TryGetById(AtlasColossusRoute.Product, out var giant)) return false;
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

        void CompareFactories(AtlasTacticalObservation target)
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

            float shortest = float.PositiveInfinity;
            foreach (var factory in idle)
            {
                var passage = AtlasColossusRoute.CheckExit(c, factory, target, out var exit, out float seconds);
                routes.Add(factory.Id, (passage, exit, seconds));
                if (passage != AtlasColossusPassage.Open || seconds > shortest ||
                    seconds == shortest && factory.Id >= preferredFactory) continue;
                shortest = seconds;
                preferredFactory = factory.Id;
            }
        }

        // 已经付清的巨像无需再次证明攻势受阻。换出口前仍要能从新位置走到
        // 本队当前目视的核心附近并开火。没有这样的通路时保留原订单。
        void RankColossusExit(FriendlyUnit actor, WorkOrder order, ref AtlasFactoryOption option,
            ref AtlasFactoryDecision decision)
        {
            option.Risk = AtlasFactoryRisk.NoRoute;
            foreach (var contact in c.Observation.Contacts)
            {
                var target = AtlasTacticalObservation.From(c, contact);
                if (!target.StationaryCore(c)) continue;
                var passage = AtlasColossusRoute.CheckExit(c, actor, target, out var exit, out float seconds, order.Id);
                if (passage == AtlasColossusPassage.NoExit)
                {
                    option.Risk = AtlasFactoryRisk.BlockedExit;
                    return;
                }
                if (passage != AtlasColossusPassage.Open || math.all(exit == order.Position) ||
                    option.Risk == AtlasFactoryRisk.None && seconds >= decision.TravelSeconds) continue;
                option.Risk = AtlasFactoryRisk.None;
                option.Preference = AtlasFactoryPreference.Deliver;
                decision.ColossusExit = option.Position = exit;
                decision.TravelSeconds = seconds;
            }
        }
    }
}

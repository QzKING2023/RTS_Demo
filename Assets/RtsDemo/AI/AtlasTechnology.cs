using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using static RtsDemo.AI.DoctrinePlanning;

namespace RtsDemo.AI
{
    public sealed partial class StrategicInfluenceMap
    {
        internal uint SurplusSince;
    }

    internal static class AtlasTechnology
    {
        static bool Surplus(DoctrineContext c, out float2 spare)
        {
            var b = (AtlasFactionDoctrine.Budget)c.Budget;
            var e = c.Observation.Economy;
            spare = b.Generation - math.max(b.RecoveryDemand,
                new float2(e.MassDemand, math.max(e.EnergyDemand, e.PendingRecoveryEnergyDemand)));
            // 在制订单按建设速度分期扣款。留出一名工程兵的资源，避免把未来全部支出当作眼下欠款。
            return b.Engineers >= 2 && b.Producers > 0 && b.Generator && !b.NeedsPower &&
                !e.MassStalled && !e.EnergyStalled && e.ActiveExtractors > 0 && math.all(spare > 0) &&
                math.all(new float2(e.MassStored, e.EnergyStored) + spare * 10 >= new float2(35, 120) * c.AtlasProfile.TechReserveScale);
        }

        internal static void Run(DoctrineContext c, HashSet<uint> busy, FriendlyUnit candidate)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.Technology);
            var memory = c.Observation.Influence;
            var b = (AtlasFactionDoctrine.Budget)c.Budget;
            var e = c.Observation.Economy;
            bool surplus = Surplus(c, out var spare);
            uint hold = (uint)math.ceil(c.AtlasProfile.TechHoldSeconds * MatchState.TickRate);
            bool mineUpgrading = false, factoryUpgrading = false;
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
            c.Orders.Refresh(orders);
            foreach (int index in c.Orders.Active)
            {
                var job = orders[index];
                if (job.SeatIndex != c.Seat.SeatIndex || job.Status > WorkStatus.Paused) continue;
                mineUpgrading |= job.Kind == WorkKind.BuildingUpgrade && job.UnitId == 107;
                factoryUpgrading |= job.Kind == WorkKind.FactoryUpgrade;
                if (job.IsBuildingChange) busy.Add(job.ProducerId);
            }
            foreach (var command in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true))
            {
                if (!c.Allies.Exists(u => u.Id == command.FactorySimId && u.Seat == c.Seat.SeatIndex)) continue;
                busy.Add(command.FactorySimId);
                factoryUpgrading |= command.UpgradeBaseTier != 0;
            }

            if (factoryUpgrading || b.NeedsPower || e.EnergyStalled)
                memory.PendingFactoryUpgrade = memory.FactorySurplusSince = 0;
            else if (PlanFactory(c, busy, spare, hold))
            {
                b.FactoryUpgrading = true;
                // 偏好母厂的席位先等一次结算，其余席位按新订单的消耗判断能否同时升级提取器。
                if (c.AtlasProfile.PreferFactoryUpgradeFirst) return;
                surplus = Surplus(c, out spare);
            }

            if (!surplus && candidate.Id == 0)
            {
                memory.SurplusSince = 0;
                return;
            }
            if (memory.SurplusSince == 0) memory.SurplusSince = c.Tick;
            if (c.Tick - memory.SurplusSince < hold)
            {
                if (candidate.Id != 0)
                    c.Commands.Move(candidate, c.Cell(candidate.Pose.Position), AiObjectiveKind.Defend, candidate.Pose.Position);
                return;
            }
            if (candidate.Id != 0 && Siege(c, spare) && TryColossus(c, candidate))
            {
                memory.SurplusSince = 0;
                return;
            }
            if (!surplus || mineUpgrading || e.ActiveExtractors < 2) return;
            for (var tier = TechTier.T1; tier < TechTier.T3; tier++)
            foreach (var actor in c.Allies)
            {
                var id = actor.Definition.Identity;
                if (id.UnitId != 107 || id.Tier != tier || actor.Seat != c.Seat.SeatIndex || actor.IsSite ||
                    busy.Contains(actor.Id) || Active(c, actor, out _) ||
                    !c.Manager.GetComponentData<AtlasBuilding>(actor.Entity).IsDeployed ||
                    !CanUpgrade(c, actor, spare, float2.zero)) continue;
                c.Commands.Work(actor, WorkKind.BuildingUpgrade, actor.Definition, actor.Pose.Position, upgrade: tier + 1);
                busy.Add(actor.Id);
                memory.SurplusSince = 0;
                return;
            }
        }

        static bool PlanFactory(DoctrineContext c, HashSet<uint> busy, float2 spare, uint hold)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.PlanFactory);
            var stats = decision.counter;
            var memory = c.Observation.Influence;
            var b = (AtlasFactionDoctrine.Budget)c.Budget;
            var e = c.Observation.Economy;
            bool multiple = b.Producers >= 2 ||
                c.AtlasProfile.Archetype == AtlasProfileMode.Tech && e.ActiveExtractors >= 3;
            bool Eligible(FriendlyUnit actor, float2 released)
            {
                var tier = c.Factory(actor).BaseTier;
                if (multiple && !e.MassStalled && CanUpgrade(c, actor, spare, released)) return true;
                if (b.FactoryTier > tier) return false;
                return tier == TechTier.T1
                    ? multiple && e.MassGeneration >= 16 && e.EnergyGeneration >= 60
                    : e.MassGeneration >= 32 && e.EnergyGeneration >= 132;
            }

            FriendlyUnit selected = default;
            if (memory.PendingFactoryUpgrade != 0)
            {
                selected = c.Allies.Find(u => u.Id == memory.PendingFactoryUpgrade);
                if (selected.Id == 0 || !AtlasFactoryPolicy.Deployed(c, selected) ||
                    c.Factory(selected).Retooling || c.Factory(selected).BaseTier != memory.PendingFactoryUpgradeTier ||
                    c.Tick - memory.PendingFactoryUpgradeSince >= 60 * MatchState.TickRate)
                {
                    memory.PendingFactoryUpgrade = memory.FactorySurplusSince = 0;
                    return false;
                }
            }
            else
            {
                // 优先让最高阶母厂解锁下一阶。同阶优先空闲产线。
                for (var tier = TechTier.T2; tier >= TechTier.T1 && selected.Id == 0; tier--)
                foreach (var actor in c.Allies)
                {
                    stats?.Candidate();
                    if (!AtlasFactoryPolicy.Deployed(c, actor)) { stats?.Reject(DecisionReject.NotDeployed); continue; }
                    if (busy.Contains(actor.Id)) { stats?.Reject(DecisionReject.Busy); continue; }
                    var line = c.Factory(actor);
                    if (line.BaseTier != tier) { stats?.Reject(DecisionReject.Tier); continue; }
                    if (line.Retooling) { stats?.Reject(DecisionReject.Retooling); continue; }
                    if (!Active(c, actor, out var job))
                    {
                        if (line.ActiveOrderId != 0) { stats?.Reject(DecisionReject.Order); continue; }
                        if (!Eligible(actor, float2.zero)) { stats?.Reject(DecisionReject.Ineligible); continue; }
                        selected = actor;
                        break;
                    }
                    if (selected.Id != 0 || job.Kind != WorkKind.Production || job.Status != WorkStatus.Active ||
                        job.Progress >= 1 || !c.Catalog.Value.TryGetById(job.UnitId, out var product))
                    {
                        stats?.Reject(DecisionReject.Order);
                        continue;
                    }
                    var draw = new float2(product.Combat.MassCost, product.Combat.EnergyCost) *
                        (actor.Definition.Economy.BuildPower / product.Combat.BuildTime);
                    if (Eligible(actor, draw)) selected = actor;
                    else stats?.Reject(DecisionReject.Ineligible);
                }
                if (selected.Id == 0)
                {
                    memory.FactorySurplusSince = 0;
                    return false;
                }
                if (memory.FactorySurplusSince == 0) memory.FactorySurplusSince = c.Tick;
                if (c.Tick - memory.FactorySurplusSince < hold) return false;
                memory.PendingFactoryUpgrade = selected.Id;
                memory.PendingFactoryUpgradeSince = c.Tick;
                memory.PendingFactoryUpgradeTier = c.Factory(selected).BaseTier;
            }
            if (busy.Contains(selected.Id) || c.Factory(selected).ActiveOrderId != 0 ||
                Active(c, selected, out _) || e.MassStalled || !Eligible(selected, float2.zero)) return false;
            c.Commands.Retool(selected, default, selected.Pose.Position, c.Factory(selected).BaseTier + 1);
            busy.Add(selected.Id);
            memory.PendingFactoryUpgrade = memory.FactorySurplusSince = 0;
            return true;
        }

        internal static bool ShouldThrottleProduction(DoctrineContext c)
        {
            var b = (AtlasFactionDoctrine.Budget)c.Budget;
            if (!b.FactoryUpgrading && !b.BuildingColossus && c.Observation.Influence.PendingFactoryUpgrade == 0)
                return false;
            var e = c.Observation.Economy;
            float reserve = b.BuildingColossus ? 25 : b.FactoryTier >= TechTier.T2 ? 36 : 20;
            return e.MassStalled || e.EnergyStalled ||
                e.MassStored < 180 && e.MassGeneration - e.MassDemand < reserve ||
                e.EnergyStored < 540 && e.EnergyGeneration - e.EnergyDemand < reserve * 3.6f;
        }

        static bool CanUpgrade(DoctrineContext c, FriendlyUnit actor, float2 spare, float2 releasedDraw)
        {
            var id = actor.Definition.Identity;
            var profile = actor.Definition.Economy;
            if (!AtlasBuilding.QuoteUpgrade(id.UnitId, id.Tier + 1, out float mass, out float energy, out float work))
                return false;
            float duration = work / profile.BuildPower;
            var cost = new float2(mass, energy);
            var rate = cost / duration;
            var effective = spare + releasedDraw - new float2(profile.ExtractionRate, 0);
            var e = c.Observation.Economy;
            var stored = new float2(e.MassStored, e.EnergyStored);
            return math.all(effective >= rate) ||
                math.all(effective >= rate * (id.IsUniversalFactory ? .5f : 0f)) &&
                effective.y >= rate.y * .55f && math.all(stored * .85f + effective * duration >= cost);
        }

        static bool Siege(DoctrineContext c, float2 spare)
        {
            var b = (AtlasFactionDoctrine.Budget)c.Budget;
            var e = c.Observation.Economy;
            bool gross = e.ActiveExtractors >= 3 && e.MassGeneration >= 36 && e.EnergyGeneration >= 150;
            if (b.NeedsPower || e.EnergyStalled || e.ActiveExtractors < 2 ||
                !gross && (e.MassStalled || math.any(spare < new float2(18, 60))) ||
                Has(c, 122) || b.BuildingColossus ||
                c.Allies.Exists(u => u.Seat == c.Seat.SeatIndex && u.Definition.Identity.UnitId == 122)) return false;
            foreach (var enemy in c.Observation.Contacts)
                if ((enemy.Echo.Mask & IntelMask.Radar) != 0 ||
                    (enemy.Echo.Mask & IntelMask.Optical) != 0 && enemy.Health > 0 &&
                    (enemy.Core || enemy.Structure && enemy.Tier >= TechTier.T2)) return true;
            return false;
        }

        internal static bool CanConsiderColossus(DoctrineContext c, FriendlyUnit worker)
        {
            if (worker.Definition.Identity.UnitId != 169) return false;
            Surplus(c, out var spare);
            return Siege(c, spare);
        }

        static bool TryColossus(DoctrineContext c, FriendlyUnit worker)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.ColossusSite);
            var stats = decision.counter;
            if (!c.Catalog.Value.TryGetById(122, out var giant) ||
                !c.Budget.CanFund(worker, giant, WorkKind.Construction)) return false;
            var origin = c.Cell(worker.Pose.Position);
            float range = worker.Definition.Economy.WorkRange;
            int radius = LargeMatchSettings.ConstructionSearchRadius;
            int2? approach = null;
            for (int ring = 0; ring <= radius; ring++)
            for (int y = -ring; y <= ring; y++)
            for (int x = -ring; x <= ring; x++)
            {
                if (math.max(math.abs(x), math.abs(y)) != ring) continue;
                var site = c.Center(origin + new int2(x, y));
                bool inRange = math.distancesq(site, worker.Pose.Position) <= range * range;
                stats?.Candidate();
                if (!inRange && approach.HasValue) { stats?.Reject(DecisionReject.AlreadyFound); continue; }
                if (!c.Free(giant, site)) { stats?.Reject(DecisionReject.Blocked); continue; }
                if (!BuildingGrid.FitsColossus(ref c.Map.Value, UnitPlacement.At(ref c.Map.Value, giant, site)))
                {
                    stats?.Reject(DecisionReject.Footprint);
                    continue;
                }
                if (!inRange)
                {
                    if (AtlasEngineering.Stance(c, worker, site, out var stance, giant.ChassisRadius))
                        approach = stance;
                    continue;
                }
                c.Commands.Move(worker, origin, AiObjectiveKind.Defend, worker.Pose.Position);
                c.Commands.Work(worker, WorkKind.Construction, giant, site);
                ((AtlasFactionDoctrine.Budget)c.Budget).BuildingColossus = true;
                return true;
            }
            if (approach.HasValue)
                c.Commands.Move(worker, approach.Value, AiObjectiveKind.Contest, c.Center(approach.Value));
            return false;
        }
    }
}

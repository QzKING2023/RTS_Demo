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
                math.all(b.Available + spare * 10 >= new float2(35, 120) * c.AtlasProfile.TechReserveScale);
        }

        internal static void Run(DoctrineContext c, HashSet<uint> busy, FriendlyUnit candidate)
        {
            var memory = c.Observation.Influence;
            if (!Surplus(c, out var spare))
            {
                memory.SurplusSince = 0;
                return;
            }
            if (memory.SurplusSince == 0) memory.SurplusSince = c.Tick;
            if (c.Tick - memory.SurplusSince < (uint)math.ceil(c.AtlasProfile.TechHoldSeconds * MatchState.TickRate)) return;

            bool engineerPending = false;
            bool giantPending = false;
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
            c.Orders.Refresh(orders);
            foreach (int index in c.Orders.Active)
            {
                var job = orders[index];
                if (job.SeatIndex != c.Seat.SeatIndex || job.Status > WorkStatus.Paused) continue;
                if (job.Kind == WorkKind.FactoryUpgrade || job.Kind == WorkKind.BuildingUpgrade && job.UnitId == 107)
                    return;
                engineerPending |= job.UnitId == 169;
                giantPending |= job.UnitId == 122;
                if (job.IsAtlasLineWork) busy.Add(job.ProducerId);
            }
            foreach (var command in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match))
            {
                busy.Add(command.FactorySimId);
                if (command.TargetUnitId == 169 && c.Allies.Exists(u => u.Id == command.FactorySimId &&
                    u.Seat == c.Seat.SeatIndex)) engineerPending = true;
            }

            if (!giantPending && !engineerPending && Siege(c, spare) && TryColossus(c, busy, candidate))
            {
                memory.SurplusSince = 0;
                return;
            }

            bool factoriesFirst = c.AtlasProfile.PreferFactoryUpgradeFirst;
            for (var tier = TechTier.T1; tier < TechTier.T3; tier++)
            for (int pass = 0; pass < (factoriesFirst ? 2 : 1); pass++)
            foreach (var actor in c.Allies)
            {
                var id = actor.Definition.Identity;
                if (factoriesFirst && id.IsUniversalFactory != (pass == 0)) continue;
                if (id.Tier != tier || id.UnitId != 107 && !id.IsUniversalFactory ||
                    !Idle(c, actor, busy) || !CanUpgrade(actor, spare)) continue;
                if (id.IsUniversalFactory)
                {
                    var line = c.Factory(actor);
                    if (line.Retooling || line.ActiveOrderId != 0 || line.BaseTier != tier) continue;
                    c.Commands.Retool(actor, default, actor.Pose.Position, tier + 1);
                }
                else
                {
                    if (c.Observation.Economy.ActiveExtractors < 2) continue;
                    c.Commands.Work(actor, WorkKind.BuildingUpgrade, actor.Definition, actor.Pose.Position, upgrade: tier + 1);
                }
                busy.Add(actor.Id);
                memory.SurplusSince = 0;
                return;
            }
        }

        static bool Idle(DoctrineContext c, FriendlyUnit actor, HashSet<uint> busy) =>
            actor.Seat == c.Seat.SeatIndex && !actor.IsSite && !busy.Contains(actor.Id) &&
            !Active(c, actor, out _) && c.Manager.GetComponentData<AtlasBuilding>(actor.Entity).IsDeployed;

        static bool CanUpgrade(FriendlyUnit actor, float2 spare)
        {
            var id = actor.Definition.Identity;
            var profile = actor.Definition.Economy;
            if (!AtlasBuilding.QuoteUpgrade(id.UnitId, id.Tier + 1, out float mass, out float energy, out float work))
                return false;
            // 提取器开始付款后停采，不能拿它自己即将消失的收入支付升级。
            spare.x -= profile.ExtractionRate;
            return math.all(spare >= new float2(mass, energy) * (profile.BuildPower / work));
        }

        static bool Siege(DoctrineContext c, float2 spare)
        {
            if (math.any(spare < new float2(18, 60)) || c.Observation.Economy.ActiveExtractors < 2 ||
                Has(c, 122) || c.Allies.Exists(u => u.Seat == c.Seat.SeatIndex && u.Definition.Identity.UnitId == 122))
                return false;
            foreach (var enemy in c.Observation.Contacts)
                if ((enemy.Echo.Mask & IntelMask.Optical) != 0 && enemy.Health > 0 &&
                    (enemy.Core || enemy.Structure && enemy.Tier >= TechTier.T2)) return true;
            return false;
        }

        internal static bool CanConsiderColossus(DoctrineContext c, FriendlyUnit worker) =>
            worker.Definition.Identity.UnitId == 169 && Surplus(c, out var spare) && Siege(c, spare);

        static bool TryColossus(DoctrineContext c, HashSet<uint> busy, FriendlyUnit worker)
        {
            // 母厂只能生产到 T3。实验级巨像由到场的 T3 工程兵直接施工。
            if (Has(c, 169))
            {
                if (worker.Id == 0 || !c.Catalog.Value.TryGetById(122, out var giant) ||
                    !c.Budget.CanFund(worker, giant, WorkKind.Construction) ||
                    !Site(c, worker, giant, out var site)) return false;
                c.Commands.Move(worker, c.Cell(worker.Pose.Position), AiObjectiveKind.Defend, worker.Pose.Position);
                c.Commands.Work(worker, WorkKind.Construction, giant, site);
                busy.Add(worker.Id);
                return true;
            }
            if (!c.Catalog.Value.TryGetById(169, out var engineer) || c.Allies.Exists(u =>
                u.Seat == c.Seat.SeatIndex && !u.IsSite && u.Definition.Identity.IsUniversalFactory &&
                c.Factory(u).PendingRetool.TargetUnitId == 169)) return false;
            foreach (var actor in c.Allies)
            {
                if (!actor.Definition.Identity.IsUniversalFactory || !Idle(c, actor, busy)) continue;
                var line = c.Factory(actor);
                if (line.BaseTier != TechTier.T3 || line.Retooling || line.ActiveOrderId != 0 ||
                    !AtlasFactoryPolicy.CanLaunch(c, actor, engineer))
                    continue;
                if (!Site(c, actor, engineer, out var rally)) rally = actor.Pose.Position;
                c.Commands.Retool(actor, engineer, rally);
                busy.Add(actor.Id);
                return true;
            }
            return false;
        }
    }
}

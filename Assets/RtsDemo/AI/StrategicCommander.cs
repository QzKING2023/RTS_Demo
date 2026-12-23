using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum AiObjectiveKind : byte { Scout, Raid, Contest, Defend, Assault }
    internal enum BuildNeed : byte { None, Income, Power, Worker, Production, Shield }
    public sealed class StrategicPlan
    {
        internal SeatBudget Budget;
        internal RoleNeeds Needs;
        internal bool HasUrgentNeed => Needs?.Any ?? false;
        internal int UrgentNeed(TacticalRole role) => Needs?.Missing(role) ?? 0;

        internal void RequestCounter(TacticalRole role)
        {
            if (!role.IsDirectCombat()) return;
            if (Needs != null) Needs.Request(role);
            else RoleWeights[(int)role] += 6;
        }

        internal bool EstablishIncome, Expand;

        // Re-read commitments between builders so two free actors can satisfy different needs.
        internal BuildNeed NextBuild(FriendlyUnit builder, bool canTrainWorker, bool canCollect, bool canExpand)
        {
            if (!Recovery && EstablishIncome && canCollect && !Budget.IncomePending) return BuildNeed.Income;
            if ((Recovery || !Budget.Generator) && !Budget.PowerPending) return BuildNeed.Power;
            if (Recovery) return BuildNeed.None;
            if (canTrainWorker && !Budget.Worker) return BuildNeed.Worker;
            if (Budget.Producers == 0 && !Budget.ProducerPending && !Budget.CapacityPending) return BuildNeed.Production;
            if (Shield && !Budget.Shield && Budget.CanBuildShield) return BuildNeed.Shield;
            if (Expand && canExpand && !Budget.IncomePending) return BuildNeed.Income;
            if (Power && !Budget.PowerPending) return BuildNeed.Power;
            return Budget.DevelopmentBuild(this, builder);
        }
        public int[] RoleWeights = {4,2,1,1,1,1,2};
        public CombatDomainMask Domains;
        public TechTier TargetTier;
        public bool Recovery, Power, Storage, Shield;
        public int2? Deposit, Wreck;
        public int2 ObjectiveCell;
        public AiObjectiveKind Objective;
    }
    public static class StrategicCommander
    {
        internal static bool NearHome(int2 cell, int2 home) => math.distancesq((float2)cell, home) <= 16;

        public static StrategicPlan Evaluate(in StrategicObservation o)
        {
            var e = o.Economy;
            if (o.Budget != null)
            {
                e.MassGeneration = o.Budget.Generation.x;
                e.EnergyGeneration = o.Budget.Generation.y;
                e.EnergyDemand = o.Budget.ActiveDemand.y;
                e.PendingRecoveryEnergyDemand = o.Budget.RecoveryDemand.y;
            }
            float deficit = math.max(e.EnergyDemand,e.PendingRecoveryEnergyDemand) - e.EnergyGeneration;
            // The last settlement can still report a stall after supply or assignments changed.
            bool recovery = e.UsesEnergy && (e.EnergyStalled && o.Budget == null ||
                deficit > 0 && (e.EnergyStalled || e.EnergyStored <= deficit * 2 || o.Budget?.WaitingForPower == true));
            bool mining = o.Budget?.HasMiningIncome ?? e.MassGeneration > 0;
            var p = new StrategicPlan { TargetTier = o.Budget != null || o.FactoryTier == 0 ? TechTier.T1 : o.FactoryTier,
                Domains = CombatDomainMask.Land, Recovery = recovery, Power = e.UsesEnergy &&
                (recovery || e.EnergyGeneration <= e.EnergyDemand), Deposit = o.Deposit, Wreck = o.Wreck,
                Storage = e.MassStorageCap > 0 && e.MassStored >= .9f * e.MassStorageCap,
                ObjectiveCell = o.Search, Budget = o.Budget, EstablishIncome = !mining,
                Expand = !recovery && mining && o.CombatCount != 0 };
            if (o.Budget != null)
            {
                p.Needs = new RoleNeeds(o);
                p.RoleWeights[(int)TacticalRole.AAInterceptor] = 0;
                p.RoleWeights[(int)TacticalRole.AntiSub] = 0;
            }
            if (o.Budget != null && e.UsesEnergy && e.EnergyGeneration < 40 && o.Budget.Producers > 0)
                p.Power = true;
            if (o.Budget == null && o.CombatCount >= 2 && !recovery && e.MassThrottle >= .9f &&
                e.MassStored + e.MotherMassStored + e.MassGeneration * 10 > e.MassDemand * 10 &&
                p.TargetTier < TechTier.Experimental) p.TargetTier++;
            float best = float.NegativeInfinity;
            foreach (var c in o.Contacts)
            {
                bool optical = (c.Echo.Mask & IntelMask.Optical) != 0;
                if (optical && c.Domain == CombatDomain.Air)
                { p.RequestCounter(TacticalRole.AAInterceptor); p.Domains |= CombatDomainMask.Air; }
                if ((c.Echo.Mask & IntelMask.Sonar) != 0 || optical && c.Domain == CombatDomain.Submerged)
                { p.RequestCounter(TacticalRole.AntiSub); p.Domains |= CombatDomainMask.SeaSurface | CombatDomainMask.Submerged; }
                if (optical && (c.Shield || c.Role == TacticalRole.HeavyBreacher ||
                    c.Structure && c.Terrain == ElevationTier.Plateau))
                { p.RoleWeights[2] += 5; p.RoleWeights[3] += 5; }
                if (!optical) p.RoleWeights[6] += 4;
                var cell = (int2)math.floor(c.Echo.Position / o.CellSize);
                bool near = NearHome(cell, o.Home);
                if (near) { p.RoleWeights[0] += 3; p.Shield = !recovery && e.EnergyGeneration-e.EnergyDemand >= 10; }
                if (optical && c.Structure) p.RoleWeights[1] += 3;
                float rank = (optical && c.Core ? 10000 : near ? 1000 : optical ? 500 : 0) - math.distance((float2)cell,o.Home);
                if (rank <= best) continue;
                best = rank; p.ObjectiveCell = cell;
                p.Objective = !optical ? AiObjectiveKind.Scout : c.Core ? AiObjectiveKind.Assault :
                    near ? AiObjectiveKind.Defend : c.Structure ? AiObjectiveKind.Raid : AiObjectiveKind.Contest;
            }
            if (o.Contacts.Count == 0) p.RoleWeights[6] += 4;
            if (p.Needs == null)
                for (int i=0;i<TacticalRoleRules.DirectCombatCount;i++) p.RoleWeights[i] -= 2 * o.RoleCounts[i];
            return p;
        }
    }
}

using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum AiObjectiveKind : byte { Scout, Raid, Contest, Defend, Assault }
    public sealed class StrategicPlan
    {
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
        public static StrategicPlan Evaluate(in StrategicObservation o)
        {
            var e = o.Economy;
            float deficit = math.max(e.EnergyDemand,e.PendingRecoveryEnergyDemand) - e.EnergyGeneration;
            bool recovery = e.UsesEnergy && (e.EnergyStalled || deficit > 0 && e.EnergyStored <= deficit * 2);
            var p = new StrategicPlan { TargetTier = o.FactoryTier == 0 ? TechTier.T1 : o.FactoryTier,
                Domains = CombatDomainMask.Land, Recovery = recovery, Power = e.UsesEnergy &&
                (recovery || e.EnergyGeneration <= e.EnergyDemand), Deposit = o.Deposit, Wreck = o.Wreck,
                Storage = e.MassStorageCap > 0 && e.MassStored >= .9f * e.MassStorageCap,
                ObjectiveCell = o.Search };
            if (o.CombatCount >= 2 && !recovery && e.MassThrottle >= .9f &&
                e.MassStored + e.MotherMassStored + e.MassGeneration * 10 > e.MassDemand * 10 &&
                p.TargetTier < TechTier.Experimental) p.TargetTier++;
            float best = float.NegativeInfinity;
            foreach (var c in o.Contacts)
            {
                bool optical = (c.Echo.Mask & IntelMask.Optical) != 0;
                if (optical && c.Domain == CombatDomain.Air)
                { p.RoleWeights[4] += 6; p.Domains |= CombatDomainMask.Air; }
                if ((c.Echo.Mask & IntelMask.Sonar) != 0 || optical && c.Domain == CombatDomain.Submerged)
                { p.RoleWeights[5] += 6; p.Domains |= CombatDomainMask.SeaSurface | CombatDomainMask.Submerged; }
                if (optical && (c.Shield || c.Role == TacticalRole.HeavyBreacher ||
                    c.Structure && c.Terrain == ElevationTier.Plateau))
                { p.RoleWeights[2] += 5; p.RoleWeights[3] += 5; }
                if (!optical) p.RoleWeights[6] += 4;
                var cell = (int2)math.floor(c.Echo.Position / o.CellSize);
                bool near = math.distancesq((float2)cell,o.Home) <= 16;
                if (near) { p.RoleWeights[0] += 3; p.Shield = !recovery && e.EnergyGeneration-e.EnergyDemand >= 10; }
                if (optical && c.Structure) p.RoleWeights[1] += 3;
                float rank = (c.Core ? 10000 : near ? 1000 : optical ? 500 : 0) - math.distance((float2)cell,o.Home);
                if (rank <= best) continue;
                best = rank; p.ObjectiveCell = cell;
                p.Objective = !optical ? AiObjectiveKind.Scout : c.Core ? AiObjectiveKind.Assault :
                    near ? AiObjectiveKind.Defend : c.Structure ? AiObjectiveKind.Raid : AiObjectiveKind.Contest;
            }
            if (o.Contacts.Count == 0) p.RoleWeights[6] += 4;
            for (int i=0;i<7;i++) p.RoleWeights[i] -= 2 * o.RoleCounts[i];
            return p;
        }
    }
}

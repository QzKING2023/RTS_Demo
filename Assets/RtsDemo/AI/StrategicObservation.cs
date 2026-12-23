using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 目视时只留可见形态。建筑的实际造价、工单、目的地和起降剩余时间都不进入敌方观测。
    internal struct OpticalUnit
    {
        internal UnitIdentity Identity;
        internal AtlasCoreForm CoreForm;
        internal AtlasFlightPhase FlightPhase;
        internal bool IsSite;

        internal readonly UnitDefinitionBlob Definition(DoctrineContext c)
        {
            var def = c.Catalog.Value.GetByIndex(Identity.CatalogIndex);
            def.Identity = Identity;
            if (Identity.Faction != Faction.Atlas) return def;
            if (Identity.IsStructure)
            {
                var building = new AtlasBuilding { CoreForm = CoreForm, FlightPhase = FlightPhase };
                building.Apply(ref def, Identity);
                if (IsSite)
                {
                    def.Weapon = default;
                    def.Combat.MoveSpeed = 0;
                }
            }
            else if (AtlasBuilding.IsEngineer(Identity.UnitId))
                def.Space.Band = Identity.Domain == CombatDomain.SeaSurface ? HeightBand.SeaSurface : HeightBand.Ground;
            else if (!IsSite && Identity.WalksOnSeabed)
                def.Space.Band = Identity.Domain == CombatDomain.Submerged ? HeightBand.Shallow : HeightBand.Ground;
            return def;
        }
    }

    public struct Contact
    {
        public IntelEcho Echo;
        internal int CatalogIndex;
        internal OpticalUnit Optical;
        internal UnitOccupancy Occupancy;
        public ElevationTier Terrain;
        public CombatDomain Domain;
        public TacticalRole Role;
        public TechTier Tier;
        public float Health, Elevation;
        public bool Structure, Core, Shield;

        internal void Identify(DoctrineContext c, OpticalUnit visible, float health, float elevation, bool shield)
        {
            Optical = visible;
            var id = visible.Identity;
            CatalogIndex = id.CatalogIndex;
            Domain = id.Domain;
            Tier = id.Tier;
            Role = id.Role;
            Structure = id.IsStructure;
            Core = id.IsCommandCore;
            Health = health;
            Elevation = elevation;
            Shield = shield;
            var def = visible.Definition(c);
            if (id.IsMotherMass) def.ChassisRadius = MotherMassRules.Radius(health);
            Occupancy = new UnitOccupancy(def, new UnitPose { Position = Echo.Position, Elevation = elevation });
        }

        internal static int CompareObserved(Contact a,Contact b)
        {
            int order=(a.Echo.Position.x,a.Echo.Position.y,(byte)a.Echo.Mask,a.Echo.Velocity.x,a.Echo.Velocity.y)
                .CompareTo((b.Echo.Position.x,b.Echo.Position.y,(byte)b.Echo.Mask,b.Echo.Velocity.x,b.Echo.Velocity.y));
            if(order!=0) return order;
            order=((byte)a.Domain,(byte)a.Role,(byte)a.Tier,a.Structure,a.Core,a.Shield)
                .CompareTo(((byte)b.Domain,(byte)b.Role,(byte)b.Tier,b.Structure,b.Core,b.Shield));
            return order!=0 ? order : ((byte)a.Terrain,a.Health,a.Elevation,a.Optical.Identity.UnitId,
                a.Optical.IsSite,a.Optical.CoreForm,a.Optical.FlightPhase).CompareTo(((byte)b.Terrain,b.Health,b.Elevation,
                b.Optical.Identity.UnitId,b.Optical.IsSite,b.Optical.CoreForm,b.Optical.FlightPhase));
        }
    }

    public sealed class StrategicObservation
    {
        public SeatEconomy Economy;
        internal SeatBudget Budget;
        public readonly List<Contact> Contacts = new();
        public readonly int[] RoleCounts = new int[TacticalRoleRules.DirectCombatCount];
        public TechTier FactoryTier;
        public int2 Home, Search;
        public int2? Deposit, Wreck;
        public readonly List<int2> Deposits = new();
        public int CombatCount;
        public float CellSize;
        public StrategicInfluenceMap Influence;
    }
}

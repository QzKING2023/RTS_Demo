using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public struct Contact
    {
        public IntelEcho Echo;
        internal int CatalogIndex;
        internal UnitOccupancy Occupancy;
        public ElevationTier Terrain;
        public CombatDomain Domain;
        public TacticalRole Role;
        public TechTier Tier;
        public float Health, Elevation;
        public bool Structure, Core, Shield;

        internal static int CompareObserved(Contact a,Contact b)
        {
            int order=(a.Echo.Position.x,a.Echo.Position.y,(byte)a.Echo.Mask,a.Echo.Velocity.x,a.Echo.Velocity.y)
                .CompareTo((b.Echo.Position.x,b.Echo.Position.y,(byte)b.Echo.Mask,b.Echo.Velocity.x,b.Echo.Velocity.y));
            if(order!=0) return order;
            order=((byte)a.Domain,(byte)a.Role,(byte)a.Tier,a.Structure,a.Core,a.Shield)
                .CompareTo(((byte)b.Domain,(byte)b.Role,(byte)b.Tier,b.Structure,b.Core,b.Shield));
            return order!=0 ? order : ((byte)a.Terrain,a.Health,a.Elevation)
                .CompareTo(((byte)b.Terrain,b.Health,b.Elevation));
        }
    }

    public sealed class StrategicObservation
    {
        public SeatEconomy Economy;
        internal SeatBudget Budget;
        public readonly List<Contact> Contacts = new();
        public readonly int[] RoleCounts = new int[7];
        public TechTier FactoryTier;
        public int2 Home, Search;
        public int2? Deposit, Wreck;
        public readonly List<int2> Deposits = new();
        public int CombatCount;
        public float CellSize;
        public StrategicInfluenceMap Influence;
    }
}

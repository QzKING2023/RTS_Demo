using System;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    internal struct Body : IComparable<Body>
    {
        public Entity Entity;
        public uint Id;
        public UnitSeatTeam Owner;
        public UnitDefinitionBlob Def;
        public UnitPose Pose;
        public UnitTurretYaw Yaw;
        public WeaponState Weapon;
        public LandOrder Order;
        public TeamIntel Intel;
        public float2 StartPosition;
        public float PlateauY;
        public bool SensorsOffline;
        public bool Detonated;
        public MotherMassState Mother;
        public SiphonCystState Cyst;
        public uint InitialDegenerations;
        public readonly bool IsMother => Def.Identity.UnitId == 301;
        public readonly float CombatBaseY => Def.Identity.Domain == RtsDemo.Core.CombatDomain.Air
            ? math.max(Pose.Elevation, PlateauY) + 2f * Def.ChassisRadius : Pose.Elevation;
        public float Hp;
        public readonly float3 Center => new float3(Pose.Position.x, CombatBaseY + (Def.Identity.Domain == RtsDemo.Core.CombatDomain.Submerged ? 0 : Def.ChassisRadius), Pose.Position.y);
        public int CompareTo(Body other) => Id.CompareTo(other.Id);
    }

    internal struct SpatialGrid
    {
        public NativeParallelMultiHashMap<int2,int> Buckets;
        public float CellSize, MaxRadius;
        public int2 Cell(float2 p) => (int2)math.floor(p / CellSize);
        public Candidates Query(float2 min, float2 max) => new Candidates
        {
            Grid = Buckets, Min = Cell(min - MaxRadius), Max = Cell(max + MaxRadius),
            Cell = Cell(min - MaxRadius)
        };
        public struct Candidates
        {
            internal NativeParallelMultiHashMap<int2,int> Grid;
            internal int2 Min, Max, Cell;
            private NativeParallelMultiHashMapIterator<int2> iterator;
            private bool active;
            public bool Next(out int index)
            {
                if (active && Grid.TryGetNextValue(out index, ref iterator)) return true;
                while (Cell.y <= Max.y)
                {
                    int2 key = Cell;
                    if (++Cell.x > Max.x) { Cell.x = Min.x; Cell.y++; }
                    active = Grid.TryGetFirstValue(key, out index, out iterator);
                    if (active) return true;
                }
                index = -1;
                return false;
            }
        }
        public void Relocate(int index, float2 from, float2 to)
        {
            int2 previous = Cell(from), next = Cell(to);
            if (math.all(previous == next)) return;
            if (Buckets.TryGetFirstValue(previous, out int value, out var it))
                do
                {
                    if (value == index) { Buckets.Remove(it); break; }
                } while (Buckets.TryGetNextValue(out value, ref it));
            Buckets.Add(next, index);
        }
    }
}

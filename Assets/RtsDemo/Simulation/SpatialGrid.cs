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
        public float StartHeading;
        public bool MovementRequested;
        public bool Boarding, HoldPosition;
        public bool SiegeMechWading, SubmarineWeaponsBusy;
        public bool SensorsOffline;
        // 范围伤害命中核心时先结算存亡，后续连锁爆炸不能重复扣减核心计数。
        public bool CoreLossResolved;
        public bool Detonated;
        public bool ClearedByElimination;
        public byte FatalSourceSeat;
        public AtlasBuilding Building;
        public FactoryEgress Egress;
        public int ExitGroup;
        public readonly bool LeavingFactory => Egress.ProducerId != 0;
        public MotherMassState Mother;
        public SiphonCystState Cyst;
        public uint InitialDegenerations;
        public readonly bool IsMother => Def.Identity.IsMotherMass;
        public readonly float BottomY => Pose.BottomY(Def.Space);
        public readonly float TopY => Pose.TopY(Def.Space);
        public float Hp;
        public readonly float3 Center => Pose.Center;
        public int CompareTo(Body other) => Id.CompareTo(other.Id);
    }

    internal struct SpatialGrid
    {
        public NativeArray<int> Heads, Next;
        private NativeArray<int> previous;
        public int2 Size;
        public float CellSize, MaxRadius;

        public void Reset(int2 size, int capacity, float cellSize, float radius)
        {
            Size = size;
            CellSize = cellSize;
            MaxRadius = radius;
            Resize(ref Heads, size.x * size.y);
            Resize(ref Next, capacity);
            Resize(ref previous, capacity);
            for (int i = 0; i < size.x * size.y; i++) Heads[i] = -1;
        }

        static void Resize(ref NativeArray<int> array, int required)
        {
            if (array.IsCreated && array.Length >= required) return;
            if (array.IsCreated) array.Dispose();
            array = new NativeArray<int>(math.ceilpow2(math.max(1, required)), Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
        }

        public void Dispose()
        {
            if (Heads.IsCreated) Heads.Dispose();
            if (Next.IsCreated) Next.Dispose();
            if (previous.IsCreated) previous.Dispose();
        }

        public int2 Cell(float2 p) => (int2)math.floor(p / CellSize);
        int Slot(int2 cell)
        {
            cell = math.clamp(cell, 0, Size - 1);
            return cell.y * Size.x + cell.x;
        }

        public void Add(int2 cell, int index)
        {
            int slot = Slot(cell), first = Heads[slot];
            Next[index] = first;
            previous[index] = -1;
            if (first >= 0) previous[first] = index;
            Heads[slot] = index;
        }

        public void Relocate(int index, float2 from, float2 to)
        {
            int old = Slot(Cell(from));
            var dest = Cell(to);
            if (old == Slot(dest)) return;
            int before = previous[index], after = Next[index];
            if (before < 0) Heads[old] = after;
            else Next[before] = after;
            if (after >= 0) previous[after] = before;
            Add(dest, index);
        }

        public Candidates Query(float2 min, float2 max) => QueryCells(Cell(min-MaxRadius), Cell(max+MaxRadius));
        public Candidates QueryCells(int2 min, int2 max)
        {
            min = math.clamp(min, 0, Size-1);
            max = math.clamp(max, 0, Size-1);
            return new Candidates { Heads = Heads, Links = Next, Width = Size.x, Min = min, Max = max, Cell = min, Cursor = -1 };
        }

        public struct Candidates
        {
            internal NativeArray<int> Heads, Links;
            internal int Width, Cursor;
            internal int2 Min, Max, Cell;
            public bool Next(out int index)
            {
                while (Cursor < 0 && Cell.y <= Max.y)
                {
                    Cursor = Heads[Cell.y * Width + Cell.x];
                    if (++Cell.x > Max.x) { Cell.x = Min.x; Cell.y++; }
                }
                index = Cursor;
                if (index < 0) return false;
                Cursor = Links[index];
                return true;
            }
        }
    }
}

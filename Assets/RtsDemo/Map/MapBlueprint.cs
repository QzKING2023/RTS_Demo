using System;
using Unity.Mathematics;
using RtsDemo.Core;

namespace RtsDemo.Map
{
    public enum RampDirection : byte { None, PositiveX, NegativeX, PositiveZ, NegativeZ }

    public readonly struct MapCell
    {
        public readonly ElevationTier Tier;
        public readonly RampDirection Ramp;

        public MapCell(ElevationTier tier, RampDirection ramp = RampDirection.None)
        {
            Tier = tier;
            Ramp = ramp;
        }
    }

    public sealed class MapBlueprint
    {
        private readonly MapCell[] cells;
        private readonly int2[] deposits;

        public int2 Size { get; }
        public float CellSize { get; }
        public float TierHeight { get; }
        public float WaterY { get; }
        public MapSymmetry Symmetry { get; }
        public ReadOnlySpan<MapCell> Cells => cells;
        public ReadOnlySpan<int2> MassDeposits => deposits;
        public MapCell this[int2 cell] => cells[cell.y * Size.x + cell.x];

        public MapBlueprint(int2 size, float cellSize, float tierHeight, float waterY, MapSymmetry symmetry,
            MapCell[] cells, int2[] deposits)
        {
            Size = size;
            CellSize = cellSize;
            TierHeight = tierHeight;
            WaterY = waterY;
            Symmetry = symmetry;
            this.cells = (MapCell[])cells.Clone();
            this.deposits = (int2[])deposits.Clone();
        }
    }
}

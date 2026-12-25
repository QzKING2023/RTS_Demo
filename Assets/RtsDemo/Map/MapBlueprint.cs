using System;
using System.Collections.Generic;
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

    public readonly struct MapElevations
    {
        public readonly float SeabedY, ShallowsY, WaterY, PlainsY, PlateauY;
        // 水面与两档陆地标高不变。浅滩深 6，深水深 14。
        public static MapElevations Default => new(-11, -3, 3, 4, 6);

        public MapElevations(float seabedY, float shallowsY, float waterY, float plainsY, float plateauY)
        {
            SeabedY = seabedY;
            ShallowsY = shallowsY;
            WaterY = waterY;
            PlainsY = plainsY;
            PlateauY = plateauY;
        }

        public bool Validate(out string error)
        {
            error = null;
            if (!math.isfinite(SeabedY)) error = "SeabedY must be finite.";
            else if (!math.isfinite(ShallowsY) || ShallowsY <= SeabedY)
                error = "ShallowsY must be finite and above SeabedY.";
            else if (!math.isfinite(WaterY) || WaterY <= ShallowsY)
                error = "WaterY must be finite and above ShallowsY.";
            else if (!math.isfinite(PlainsY) || PlainsY <= WaterY)
                error = "PlainsY must be finite and above WaterY.";
            else if (!math.isfinite(PlateauY) || PlateauY <= PlainsY)
                error = "PlateauY must be finite and above PlainsY.";
            else if (!math.isfinite(PlateauY - SeabedY))
                error = "PlateauY minus SeabedY must be finite.";
            return error == null;
        }

        public float this[ElevationTier tier] => tier switch
        {
            ElevationTier.Seabed => SeabedY,
            ElevationTier.Shallows => ShallowsY,
            ElevationTier.Plains => PlainsY,
            ElevationTier.Plateau => PlateauY,
            _ => float.NaN
        };
    }

    public struct SpawnRegion
    {
        public int2 Min, Max;
    }

    public sealed class MapBlueprint
    {
        private readonly MapCell[] cells;
        private readonly int2[] deposits;
        private readonly SpawnRegion[] possibleStarts;
        public ReadOnlySpan<SpawnRegion> PossibleStarts => possibleStarts;

        public int2 Size { get; }
        public float CellSize { get; }
        public MapElevations Elevations { get; }
        public float WaterY => Elevations.WaterY;
        public MapSymmetry Symmetry { get; }
        public bool BakeHeightField { get; }
        public bool BakeCliffs { get; }
        internal LandingProfile Landings { get; set; }
        public ReadOnlySpan<MapCell> Cells => cells;
        public ReadOnlySpan<int2> MassDeposits => deposits;
        public MapCell this[int2 cell] => cells[cell.y * Size.x + cell.x];

        // Keep the raw list for MapValidator, but use first occurrence order in simulation and presentation.
        public List<int2> UniqueMassDeposits()
        {
            var seen = new HashSet<int2>();
            var unique = new List<int2>(deposits.Length);
            foreach (var cell in deposits)
                if (seen.Add(cell)) unique.Add(cell);
            return unique;
        }

        public MapBlueprint(int2 size, float cellSize, float tierHeight, float waterY, MapSymmetry symmetry,
            MapCell[] cells, int2[] deposits)
            : this(size, cellSize, new MapElevations(0, tierHeight, waterY, 2 * tierHeight, 3 * tierHeight),
                symmetry, cells, deposits) { }

        public MapBlueprint(int2 size, float cellSize, MapElevations elevations, MapSymmetry symmetry,
            MapCell[] cells, int2[] deposits, SpawnRegion[] possibleStarts = null, bool bakeHeightField = false,
            bool bakeCliffs = false)
        {
            BakeHeightField = bakeHeightField || bakeCliffs;
            BakeCliffs = bakeCliffs;
            this.possibleStarts = possibleStarts == null ? Array.Empty<SpawnRegion>() : (SpawnRegion[])possibleStarts.Clone();
            Size = size;
            CellSize = cellSize;
            Elevations = elevations;
            Symmetry = symmetry;
            this.cells = (MapCell[])cells.Clone();
            this.deposits = (int2[])deposits.Clone();
        }
    }
}

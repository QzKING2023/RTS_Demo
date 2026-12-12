using System;
using RtsDemo.Core;
using RtsDemo.Map;
using Unity.Mathematics;

namespace RtsDemo.SpaceLab
{
    // Deterministic route fixture for map validation, controlled matches and the space lab.
    public static class DiveChannel
    {
        public static int2 Start => new(1, 1);
        public static int2 Goal => new(7, 1);

        public static MapBlueprint Create(bool open)
        {
            var size = new int2(9, 5);
            var cells = new MapCell[size.x * size.y];
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
                cells[z * size.x + x] = x switch
                {
                    0 or 8 => new MapCell(ElevationTier.Plains),
                    _ when open && z == 4 => new MapCell(ElevationTier.Seabed),
                    3 => new MapCell(ElevationTier.Seabed, RampDirection.PositiveX),
                    4 => new MapCell(ElevationTier.Shallows),
                    5 => new MapCell(ElevationTier.Seabed, RampDirection.NegativeX),
                    _ => new MapCell(ElevationTier.Seabed)
                };
            return new MapBlueprint(size, 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, Array.Empty<int2>());
        }
    }
}

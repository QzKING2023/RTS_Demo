using System;
using System.Collections.Generic;
using RtsDemo.Core;
using Unity.Mathematics;

namespace RtsDemo.Map
{
    public static class SymmetricMapGenerator
    {
        public static MapBlueprint Generate(int2 size, uint seed, MapSymmetry symmetry)
        {
            if (math.any(size < 16))
                throw new ArgumentOutOfRangeException(nameof(size), "Both battlefield dimensions must be at least 16.");

            var random = Unity.Mathematics.Random.CreateFromIndex(seed == uint.MaxValue ? 0 : seed + 1);
            var cells = new MapCell[checked(size.x * size.y)];
            int rim = 5 + random.NextInt(math.max(1, math.cmin(size) / 6 - 1));
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
            {
                int margin = math.min(math.min(x, size.x - 1 - x), math.min(z, size.y - 1 - z));
                var tier = margin > rim ? ElevationTier.Seabed
                    : margin == rim ? ElevationTier.Shallows : ElevationTier.Plains;
                cells[z * size.x + x] = new MapCell(tier);
            }

            bool acrossX = symmetry != MapSymmetry.MirrorZ;
            int2 Axis(int across, int along) => acrossX ? new int2(across, along) : new int2(along, across);
            int alongLength = acrossX ? size.y : size.x;
            int center = random.NextInt(rim + 2, alongLength - rim - 2);

            var outward = acrossX ? RampDirection.NegativeX : RampDirection.NegativeZ;
            for (int along = center - 2; along <= center + 2; along++)
            for (int across = 1; across <= 2; across++)
                SetOrbit(Axis(across, along), new MapCell(ElevationTier.Plateau));
            SetOrbit(Axis(3, center), new MapCell(ElevationTier.Plains, outward));
            // Connect each side of the shallow shelf to the deep basin with submerged ramps.
            SetOrbit(Axis(rim + 1, center), new MapCell(ElevationTier.Seabed, outward));

            var deposits = new List<int2>();
            AddDeposit(Axis(4, center - 4));
            AddDeposit(Axis(4, center - 1));
            AddDeposit(Axis(4, center + 1));
            AddDeposit(Axis(4, center + 4));
            AddDeposit(Axis(rim + 2, center - 1));
            AddDeposit(Axis(rim + 2, center + 1));
            var map = new MapBlueprint(size, 4, 2, 3, symmetry, cells, deposits.ToArray());
            var errors = MapValidator.Validate(map);
            if (errors.Count > 0)
                throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
            return map;

            void SetOrbit(int2 p, MapCell cell)
            {
                cells[p.y * size.x + p.x] = cell;
                var partner = MapSymmetryTransform.Apply(symmetry, size, p);
                cells[partner.y * size.x + partner.x] =
                    new MapCell(cell.Tier, MapSymmetryTransform.Apply(symmetry, cell.Ramp));
            }

            void AddDeposit(int2 p)
            {
                var partner = MapSymmetryTransform.Apply(symmetry, size, p);
                if (!deposits.Contains(p))
                    deposits.Add(p);
                if (!deposits.Contains(partner))
                    deposits.Add(partner);
            }
        }
    }
}




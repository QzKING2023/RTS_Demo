using System.Collections.Generic;
using RtsDemo.Core;
using Unity.Mathematics;

namespace RtsDemo.Map
{
    public static class MapValidator
    {
        private static readonly int2[] Steps =
            { new(1, 0), new(-1, 0), new(0, 1), new(0, -1) };

        public static IReadOnlyList<string> Validate(MapBlueprint map)
        {
            var errors = new List<string>();
            if (math.any(map.Size <= 0) || (long)map.Size.x * map.Size.y != map.Cells.Length ||
                !math.isfinite(map.CellSize) || !math.isfinite(map.TierHeight) ||
                map.CellSize <= 0 || map.TierHeight <= 0 ||
                !(map.WaterY > map.TierHeight && map.WaterY < 2 * map.TierHeight) ||
                (byte)map.Symmetry > (byte)MapSymmetry.Rotational180)
            {
                errors.Add("Invalid grid dimensions, height scale, water plane or symmetry.");
                return errors;
            }

            foreach (var p in Positions(map.Size))
            {
                var cell = map[p];
                if ((byte)cell.Tier > (byte)ElevationTier.Plateau ||
                    (byte)cell.Ramp > (byte)RampDirection.NegativeZ)
                {
                    errors.Add($"Invalid tier or ramp at {p}.");
                    continue;
                }
                var counterpart = map[MapSymmetryTransform.Apply(map.Symmetry, map.Size, p)];
                if (cell.Tier != counterpart.Tier ||
                    MapSymmetryTransform.Apply(map.Symmetry, cell.Ramp) != counterpart.Ramp)
                    errors.Add($"Asymmetric cell at {p}.");

                if (cell.Ramp == RampDirection.None)
                    continue;
                var uphill = MapSymmetryTransform.Offset(cell.Ramp);
                var high = p + uphill;
                var low = p - uphill;
                if (!MapQuery.Contains(map.Size, high) || !MapQuery.Contains(map.Size, low) ||
                    (int)map[high].Tier != (int)cell.Tier + 1 || map[low].Tier != cell.Tier ||
                    !MapQuery.CanCross(cell, map[high], uphill) || !MapQuery.CanCross(cell, map[low], -uphill))
                    errors.Add($"Ramp at {p} requires aligned low and high approaches.");
            }

            var deposits = new HashSet<int2>();
            foreach (var p in map.MassDeposits)
                if (!MapQuery.Contains(map.Size, p) || !deposits.Add(p) || map[p].Ramp != RampDirection.None)
                    errors.Add($"Invalid or duplicate Mass Deposit at {p}.");
            foreach (var p in deposits)
                if (!deposits.Contains(MapSymmetryTransform.Apply(map.Symmetry, map.Size, p)))
                    errors.Add($"Asymmetric Mass Deposit at {p}.");

            if (errors.Count == 0)
            {
                if (!Connected(map, wet: true))
                    errors.Add("Navigable water must form a single connected channel.");
                if (!Connected(map, wet: false))
                    errors.Add("Dry battlefield must form a single connected region.");
            }
            return errors;
        }

        private static bool Connected(MapBlueprint map, bool wet)
        {
            bool InDomain(int2 p)
            {
                var cell = map[p];
                float low = (int)cell.Tier * map.TierHeight;
                float high = low + (cell.Ramp == RampDirection.None ? 0 : map.TierHeight);
                return wet ? high < map.WaterY : low > map.WaterY;
            }

            int total = 0;
            var pending = new Queue<int2>();
            var seen = new HashSet<int2>();
            foreach (var p in Positions(map.Size))
            {
                if (!InDomain(p))
                    continue;
                if (total++ != 0)
                    continue;
                seen.Add(p);
                pending.Enqueue(p);
            }
            while (pending.Count > 0)
            {
                var p = pending.Dequeue();
                foreach (var step in Steps)
                {
                    var next = p + step;
                    if (MapQuery.Contains(map.Size, next) && InDomain(next) &&
                        MapQuery.CanCross(map[p], map[next], step) && seen.Add(next))
                        pending.Enqueue(next);
                }
            }
            return total > 0 && total == seen.Count;
        }

        private static IEnumerable<int2> Positions(int2 size)
        {
            for (int z = 0; z < size.y; z++)
            for (int x = 0; x < size.x; x++)
                yield return new int2(x, z);
        }
    }
}

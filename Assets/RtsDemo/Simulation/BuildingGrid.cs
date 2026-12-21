using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // Min 为左下角建筑格，Max 为不含在占地内的上界。偶数边长的中心落在格线交点。
    public readonly struct BuildingFootprint
    {
        public readonly int2 Min;
        public readonly int Side;
        public int2 Max => Min + Side;
        public BuildingFootprint(int2 min, int side) { Min = min; Side = side; }

        public float2 Center(float cellSize) => ((float2)Min + Side * .5f) * (cellSize / 3f);
        public bool Contains(int2 cell) => math.all(cell >= Min & cell < Max);
        public bool Overlaps(BuildingFootprint other) => math.all(Min < other.Max & other.Min < Max);

        public int SharedEdges(BuildingFootprint other)
        {
            int2 overlap = math.min(Max, other.Max) - math.max(Min, other.Min);
            if (overlap.x == 0) return math.max(0, overlap.y);
            if (overlap.y == 0) return math.max(0, overlap.x);
            return 0;
        }

        public bool Intersects(float2 center, float radius, float cellSize)
        {
            float unit = cellSize / 3f;
            float2 nearest = math.clamp(center, (float2)Min * unit, (float2)Max * unit);
            return math.distancesq(center, nearest) < radius * radius;
        }
    }

    public static class BuildingGrid
    {
        public static int Side(ushort unitId) => unitId switch
        {
            175 or 161 or 163 => 5,
            108 or 171 or 147 or 153 or 160 or 162 or 165 or 167 => 3,
            170 or 174 or 145 or 146 or 149 or 150 or 151 or 152 or 155 or 156 or 158 or 159 or 164 or 166 => 2,
            107 or 109 or 148 or 154 or 157 or 172 or 173 => 1,
            _ => 0
        };

        public static BuildingFootprint At(ushort unitId, float2 position, float cellSize)
        {
            int side = Side(unitId);
            return new BuildingFootprint((int2)math.floor(position * (3f / cellSize) - (side - 1) * .5f), side);
        }

        // 仅在仿真最终裁定时读取完整矿点。远程选址只能查看本队已发现的矿点。
        internal static bool FitsDeposit(ref MapBlueprintBlob map, ushort unitId, BuildingFootprint footprint)
        {
            for (int i = 0; i < map.MassDeposits.Length; i++)
                if (footprint.Contains(map.MassDeposits[i] * 3 + 1))
                    return unitId == 107;
            return unitId != 107;
        }

        public static UnitSite Terrain(ref MapBlueprintBlob map, in UnitDefinitionBlob def, float2 position)
        {
            ushort id = def.Identity.UnitId;
            var box = At(id, position, map.CellSize);
            float2 center = box.Center(map.CellSize);
            var site = new UnitSite
            {
                Center = new float3(center.x, 0, center.y), Radius = def.ChassisRadius,
                Space = def.Space, AvailableAbove = float.PositiveInfinity
            };
            if (box.Side == 0 || !math.all(math.isfinite(position)) || math.any(box.Min < 0 | box.Max > map.Size * 3))
            {
                site.Block(PlacementBlock.OutsideMap, position);
                return site;
            }
            var middle = (box.Min + box.Side / 2) / 3;
            var tier = map.Cells[middle.y * map.Size.x + middle.x].Tier;
            bool water = tier <= ElevationTier.Shallows;
            if (water && id == 107)
            {
                site.Block(PlacementBlock.Terrain, center);
                return site;
            }
            int2 lo = box.Min / 3, hi = (box.Max - 1) / 3;
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                var tile = map.Cells[z * map.Size.x + x];
                bool wet = tile.Tier <= ElevationTier.Shallows;
                // 水面不随海床起伏。只有通用母厂可以横跨岸线。
                if (wet && water && tile.Ramp == RampDirection.None) continue;
                if (id == 108 && tile.Tier <= ElevationTier.Plains) continue;
                if (tile.Ramp != RampDirection.None || tile.Tier != tier)
                {
                    site.Block(PlacementBlock.Terrain, center);
                    return site;
                }
            }
            site.TerrainY = map.Elevations[tier];
            site.Space.Band = water ? HeightBand.SeaSurface : HeightBand.Ground;
            site.Center.y = (water ? map.WaterY : site.TerrainY) + site.Space.HalfHeight;
            return site;
        }

        internal static void SetDomain(ref UnitDefinitionBlob definition, HeightBand band)
        {
            definition.Identity.Domain = band == HeightBand.SeaSurface ? CombatDomain.SeaSurface : CombatDomain.Land;
            definition.Space.Band = band;
        }
    }
}

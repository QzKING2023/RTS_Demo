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

        // 远程选址、施工和降落共用公开矿心规则。这里不读取动态占用。
        public static bool FitsDeposit(ref MapBlueprintBlob map, ushort unitId, BuildingFootprint footprint)
        {
            for (int i = 0; i < map.MassDeposits.Length; i++)
                if (footprint.Contains(map.MassDeposits[i] * 3 + 1))
                    return unitId == 107;
            return unitId != 107;
        }

        // 巨像按成品的圆形占地检查干地和矿心，不能把机动单位可涉水的规则用于开工。
        public static bool FitsColossus(ref MapBlueprintBlob map, in UnitSite site)
        {
            float2 center = site.Center.xz;
            float radius = site.Radius;
            int2 low = (int2)math.floor((center - radius) / map.CellSize);
            int2 high = (int2)math.ceil((center + radius) / map.CellSize) - 1;
            if (math.any(low < 0 | high >= map.Size)) return false;
            for (int z = low.y; z <= high.y; z++)
            for (int x = low.x; x <= high.x; x++)
            {
                var cell = map.Cells[z * map.Size.x + x];
                if (cell.Tier > ElevationTier.Shallows && cell.Ramp == RampDirection.None) continue;
                float2 min = new float2(x, z) * map.CellSize;
                if (math.distancesq(center, math.clamp(center, min, min + map.CellSize)) < radius * radius)
                    return false;
            }
            for (int i = 0; i < map.MassDeposits.Length; i++)
                if (new BuildingFootprint(map.MassDeposits[i] * 3 + 1, 1).Intersects(center, radius, map.CellSize))
                    return false;
            return true;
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
            if (map.HeightField.IsCreated)
            {
                if (!TryFoundation(ref map, box, id, out float2 support, out var band))
                    site.Block(PlacementBlock.Terrain, center);
                else
                {
                    map.HeightField.TryHeight(center, out site.TerrainY);
                    site.Space.Band = band;
                    site.Center.y = support.y + site.Space.HalfHeight;
                }
                return site;
            }
            var middle = (box.Min + box.Side / 2) / 3;
            var tier = map.Cells[middle.y * map.Size.x + middle.x].Tier;
            bool water = tier <= ElevationTier.Shallows;
            bool floatingOnly = id is >= 151 and <= 153 or >= 157 and <= 159;
            bool groundOnly = id is 107 or >= 160 and <= 167;
            if (water ? groundOnly : floatingOnly)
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
                // 海床深浅不影响水面。只有通用母厂能跨过平缓岸线，坡道和断崖仍须避开。
                bool coast = id == 108 && tier <= ElevationTier.Plains && tile.Tier <= ElevationTier.Plains;
                if (tile.Ramp != RampDirection.None || tile.Tier != tier && !(wet && water) && !coast)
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

        // 工程初值。允许一米高的静态基座，坡度上限与两栖工程兵登岸一致。
        // 返回水面以上的支撑高度区间。建筑底面取上界，裙边下探至下界。
        public static bool TryFoundation(ref MapBlueprintBlob map, BuildingFootprint box, ushort id,
            out float2 support, out HeightBand band)
        {
            ref var field = ref map.HeightField;
            support = new float2(float.MaxValue, float.MinValue);
            band = HeightBand.Ground;
            if (!field.IsCreated || box.Side <= 0 || math.any(box.Min < 0 | box.Max > map.Size * 3)) return false;
            // 用 1/3 米整数坐标裁剪，避免建筑边缘因浮点取整而多吃到隔壁的断崖。
            int2 min = box.Min * TerrainHeightField.Side, max = box.Max * TerrainHeightField.Side;
            // 平整宏格的摘要已经覆盖两片三角面，常见的整格厂址和矿区无需重复裁剪。
            int2 macro = box.Min / 3;
            var summary = field.Macros[macro.y * map.Size.x + macro.x];
            if (summary.IsFlat && math.all(macro == (box.Max - 1) / 3))
                support = new float2(summary.MinY);
            else if (!MeasureFaces(ref field, min, max, map.WaterY, ref support))
                return false;

            bool wet = support.x < map.WaterY, dry = support.y > map.WaterY;
            if (wet && dry && id != 108 || wet && (id is 107 or >= 160 and <= 167) ||
                dry && (id is >= 151 and <= 153 or >= 157 and <= 159)) return false;
            support = math.max(support, map.WaterY);
            if (support.y - support.x > UnitGeometryCatalog.FoundationRise) return false;
            // 仅母厂能跨普通平原与水面的岸壁。内陆断崖不能用裙边抹平。
            if (dry && !ClearWalls(ref field, min, max, id == 108, map.WaterY)) return false;
            if (wet && (!dry || field.TryHeight(box.Center(map.CellSize), out float center) && center < map.WaterY))
                band = HeightBand.SeaSurface;
            return true;
        }

        static bool MeasureFaces(ref TerrainHeightField field, int2 min, int2 max, float water, ref float2 support)
        {
            int2 first = min / 3, last = (max - 1) / 3;
            for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
            {
                int2 cell = new int2(x, z);
                int2 lo = math.max(0, min - cell * 3), hi = math.min(3, max - cell * 3);
                // 把下降对角线镜像到 y=x。每个面极值只可能来自矩形角点或对角线交点。
                bool mirror = !TerrainHeightField.SouthWestToNorthEast(cell);
                if (mirror) (lo.x, hi.x) = (3 - hi.x, 3 - lo.x);
                float origin = field.FaceVertex(cell, cell + new int2(mirror ? 1 : 0, 0));
                for (int face = 0; face < 2; face++)
                {
                    bool upper = face != 0;
                    if (upper ? hi.y <= lo.x : lo.y >= hi.x) continue;
                    float2 slope = field.Gradient(cell, upper);
                    if (mirror) slope.x = -slope.x;
                    float2 range = new float2(float.MaxValue, float.MinValue);
                    for (int i = 0; i < 4; i++)
                    {
                        int2 p = new int2((i & 1) == 0 ? lo.x : hi.x, i < 2 ? lo.y : hi.y);
                        if (upper ? p.y >= p.x : p.y <= p.x)
                            Include(ref range, origin + math.dot(slope, (float2)p) / 3);
                    }
                    if (math.cmax(lo) <= math.cmin(hi))
                    {
                        Include(ref range, origin + math.csum(slope) * math.cmax(lo) / 3);
                        Include(ref range, origin + math.csum(slope) * math.cmin(hi) / 3);
                    }
                    if (range.y > water && math.lengthsq(slope) >
                        UnitGeometryCatalog.FoundationGrade * UnitGeometryCatalog.FoundationGrade)
                        return false;
                    Include(ref support, range.x);
                    Include(ref support, range.y);
                }
            }
            return true;
        }

        static void Include(ref float2 range, float height)
        {
            range.x = math.min(range.x, height);
            range.y = math.max(range.y, height);
        }

        static bool ClearWalls(ref TerrainHeightField field, int2 min, int2 max, bool factory, float water)
        {
            int2 first = min / (3 * TerrainHeightField.Side), last = (max - 1) / (3 * TerrainHeightField.Side);
            for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
            {
                var macro = field.Macros[z * (field.Size.x / TerrainHeightField.Side) + x];
                for (int i = macro.FirstWall; i < macro.FirstWall + macro.WallCount; i++)
                {
                    var wall = field.Walls[i];
                    int a = wall.Axis, b = 1 - a;
                    int2 p = wall.Start * 3;
                    if (p[b] <= min[b] || p[b] >= max[b] || p[a] >= max[a] || p[a] + 3 <= min[a]) continue;
                    float2 low = wall.Heights(math.max(0, min[a] - p[a]) / 3f);
                    float2 high = wall.Heights(math.min(3, max[a] - p[a]) / 3f);
                    float2 peaks = math.max(low, high);
                    if (math.cmax(peaks) > water && !(factory && math.cmin(peaks) <= water)) return false;
                }
            }
            return true;
        }

        internal static void SetDomain(ref UnitDefinitionBlob definition, HeightBand band)
        {
            definition.Identity.Domain = band == HeightBand.SeaSurface ? CombatDomain.SeaSurface : CombatDomain.Land;
            definition.Space.Band = band;
        }
    }
}

using System;
using System.Collections.Generic;
using RtsDemo.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Map
{
    // 编号写入地形摘要，保留交火运河原值。
    internal enum LandingProfile : byte { None = 0, Canal = 1, Fjord = 2, Isis = 3, Setons = 4 }

    public struct TerrainMacroCell
    {
        public float MinY, MaxY;
        // 每位对应一个四角等高的 1 米方格，先沿 X 再沿 Z 排列。
        public ushort HorizontalMask;
        // 壁面按西侧或南侧宏格归档。顶点索引加一，零表示全部共用。
        public int FirstWall, WallCount, LocalStartPlusOne;
        public bool IsFlat => MinY == MaxY;
    }

    public struct TerrainHeightField
    {
        public const int Side = 4;
        public const float Quantum = 1f / 128;
        public int2 Size; // 1 米方格数，顶点数每轴多一个。
        public BlobArray<short> Heights;
        public BlobArray<TerrainMacroCell> Macros;
        public BlobArray<short> LocalHeights;
        public BlobArray<TerrainWall> Walls;
        public ulong Digest;
        private LandingProfile landings;

        // 西侧坡顶格心、沿东向长度与半宽。火山口湾沿 X 镜像，其余地图旋转半周。
        // 峡湾南岸斜穿多排浅滩，坡脚延伸到 X=200，避免落在浅滩与深水的交界。
        private static (int CrestX, int CenterZ, int Length, int HalfWidth) Ramp(LandingProfile profile) => profile switch
        {
            LandingProfile.Canal => (146, 114, 30, 12),
            LandingProfile.Fjord => (162, 82, 38, 8),
            // 火山口湾西岸第 24 至 27 行的水线均在 X=148，坡肩止于相邻海湾之前。
            LandingProfile.Isis => (146, 102, 30, 4),
            // 西顿地峡南海西岸第 34 至 38 行共用 X=184 的水线，坡脚越过原有水下坡。
            LandingProfile.Setons => (182, 146, 30, 8),
            _ => default
        };

        // 仅供定位候选路线。局部 X 从坡顶向海，局部 Y 按西岸坐标向北。
        // 通行仍须查实际三角面、壁面和底盘支撑。
        public bool TryGetLandingRamp(float2 xz, out float2 local)
        {
            local = default;
            if (landings == LandingProfile.None) return false;
            var ramp = Ramp(landings);
            float2 p = landings == LandingProfile.Isis
                ? new float2(math.min(xz.x, Size.x - xz.x), xz.y)
                : xz.y > Size.y * .5f ? (float2)Size - xz : xz;
            float2 offset = p - new float2(ramp.CrestX, ramp.CenterZ);
            if (!(offset.x >= 0 && offset.x <= ramp.Length && math.abs(offset.y) <= ramp.HalfWidth)) return false;
            local = offset;
            return true;
        }

        public bool IsCreated => Heights.Length != 0;
        public bool HasCanalLandings => landings == LandingProfile.Canal;
        public bool HasCompetitiveEnvironment => landings != LandingProfile.None;

        // 共点默认取最高处。生成三角面必须使用带所属方格的 FaceVertex。
        public float Vertex(int2 p) => Heights[p.y * (Size.x + 1) + p.x] * Quantum;

        public float FaceVertex(int2 cell, int2 p)
        {
            int2 macro = cell / Side;
            int start = Macros[macro.y * (Size.x / Side) + macro.x].LocalStartPlusOne - 1;
            int2 local = p - macro * Side;
            return start < 0 ? Vertex(p) : LocalHeights[start + local.y * (Side + 1) + local.x] * Quantum;
        }

        // 偶数格连接西南和东北角。upper 指包含整条北边的三角形。
        public static bool SouthWestToNorthEast(int2 cell) => ((cell.x + cell.y) & 1) == 0;

        public float2 Gradient(int2 cell, bool upper)
        {
            int z = upper ? 1 : 0;
            int x = SouthWestToNorthEast(cell) ? 1 - z : z;
            return new float2(
                FaceVertex(cell, cell + new int2(1, z)) - FaceVertex(cell, cell + new int2(0, z)),
                FaceVertex(cell, cell + new int2(x, 1)) - FaceVertex(cell, cell + new int2(x, 0)));
        }

        public float3 Normal(int2 cell, bool upper)
        {
            float2 slope = Gradient(cell, upper);
            return math.normalize(new float3(-slope.x, 1, -slope.y));
        }

        // 正好落在分界线上时取相邻面的最高值，避免格子归属破坏旋转对称。
        public bool TryHeight(float2 xz, out float y)
        {
            bool found = TryHeightRange(xz, out float2 range);
            y = range.y;
            return found;
        }

        // 共角可能同时接触多段壁面，返回所有相邻三角面的最低和最高标高。
        public bool TryHeightRange(float2 xz, out float2 range)
        {
            range = default;
            if (!IsCreated || !math.all(xz >= 0 & xz <= (float2)Size)) return false;
            int2 last = math.min((int2)xz, Size - 1);
            int2 first = math.max(0, (int2)math.ceil(xz) - 1);
            range = new float2(float.MaxValue, float.MinValue);
            for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
            {
                float h = FaceHeight(new int2(x, z), xz);
                range = new float2(math.min(range.x, h), math.max(range.y, h));
            }
            return true;
        }

        // xz 位于指定 1 米方格内，含四条边。
        public float FaceHeight(int2 cell, float2 xz)
        {
            int2 macro = cell / Side;
            var summary = Macros[macro.y * (Size.x / Side) + macro.x];
            if (summary.IsFlat) return summary.MinY;
            double2 local = (double2)xz - (double2)cell;
            bool rising = SouthWestToNorthEast(cell);
            bool upper = local.y > (rising ? local.x : 1 - local.x);
            // 两个面共享对角线的南端点。
            int2 anchor = new int2(rising ? 0 : 1, 0);
            // 旋转后两个面以不同端点为原点。仅在最终高度处舍入，避免中间乘加丢位。
            return (float)(FaceVertex(cell, cell + anchor) + math.dot((double2)Gradient(cell, upper), local - (double2)anchor));
        }

        internal static void Bake(MapBlueprint map, ref TerrainHeightField field, BlobBuilder builder)
        {
            if (map.CellSize != Side || math.any(map.Size <= 0) ||
                (long)map.Size.x * map.Size.y != map.Cells.Length ||
                (byte)map.Symmetry > (byte)MapSymmetry.Rotational180)
                throw new ArgumentException("连续高度场要求正尺寸和 4 米宏格。", nameof(map));
            // 直接创建的蓝图未必经过 MapValidator。这里沿用其几何约束，允许纯陆地样图。
            for (int i = 0; i < map.Cells.Length; i++)
            {
                int2 p = new int2(i % map.Size.x, i / map.Size.x);
                var cell = map.Cells[i];
                var other = map[MapSymmetryTransform.Apply(map.Symmetry, map.Size, p)];
                if (cell.Tier != other.Tier || MapSymmetryTransform.Apply(map.Symmetry, cell.Ramp) != other.Ramp)
                    throw new ArgumentException($"宏格地形不对称 {p}", nameof(map));
            }
            int2 size = field.Size = map.Size * Side;
            field.landings = map.Landings;
            int stride = size.x + 1;
            var heights = builder.Allocate(ref field.Heights, checked(stride * (size.y + 1)));
            var macros = builder.Allocate(ref field.Macros, map.Cells.Length);
            for (int z = 0; z <= size.y; z++)
            for (int x = 0; x <= size.x; x++)
            {
                int2 p = new int2(x, z);
                int2 q = MapSymmetryTransform.Apply(map.Symmetry, size + 1, p);
                int i = z * stride + x;
                int j = q.y * stride + q.x;
                if (i > j) continue;
                short height = Quantize(map, p);
                if (i != j && height != Quantize(map, q))
                    throw new ArgumentException($"量化顶点高度不对称 {p} 与 {q}", nameof(map));
                heights[i] = heights[j] = height;
            }

            var localHeights = new List<short>();
            var walls = new List<TerrainWall>();
            // 固定顺序摘要只计算一次。覆盖尺寸、量化顶点和实际剖分方向。
            ulong digest = 14695981039346656037UL;
            void Mix(int value) => digest = unchecked((digest ^ (uint)value) * 1099511628211UL);
            Mix(size.x);
            Mix(size.y);
            if (map.Landings != LandingProfile.None) Mix((byte)field.landings);
            Mix((int)(1 / Quantum));
            for (int i = 0; i < heights.Length; i++) Mix(heights[i]);
            for (int i = 0; i < macros.Length; i++)
            {
                int2 origin = new int2(i % map.Size.x, i / map.Size.x) * Side;
                var summary = new TerrainMacroCell { MinY = float.MaxValue, MaxY = float.MinValue };
                if (map.BakeCliffs)
                {
                    int start = localHeights.Count;
                    bool split = false;
                    for (int z = 0; z <= Side; z++)
                    for (int x = 0; x <= Side; x++)
                    {
                        int2 p = origin + new int2(x, z);
                        short h = SideHeight(map, origin / Side, p);
                        split |= h != heights[p.y * stride + p.x];
                        localHeights.Add(h);
                    }
                    if (split) summary.LocalStartPlusOne = start + 1;
                    else localHeights.RemoveRange(start, localHeights.Count - start);
                    summary.FirstWall = walls.Count;
                    AddWalls(map, origin, new int2(1, 0), walls);
                    AddWalls(map, origin, new int2(0, 1), walls);
                    summary.WallCount = walls.Count - summary.FirstWall;
                }
                for (int z = 0; z < Side; z++)
                for (int x = 0; x < Side; x++)
                {
                    int2 cell = origin + new int2(x, z);
                    Mix(SouthWestToNorthEast(cell) ? 1 : 0);
                    int k = cell.y * stride + cell.x;
                    var corners = new int4(heights[k], heights[k + 1], heights[k + stride], heights[k + stride + 1]);
                    if (summary.LocalStartPlusOne != 0)
                    {
                        k = summary.LocalStartPlusOne - 1 + z * (Side + 1) + x;
                        corners = new int4(localHeights[k], localHeights[k + 1],
                            localHeights[k + Side + 1], localHeights[k + Side + 2]);
                    }
                    int low = math.cmin(corners), high = math.cmax(corners);
                    summary.MinY = math.min(summary.MinY, low * Quantum);
                    summary.MaxY = math.max(summary.MaxY, high * Quantum);
                    if (low == high) summary.HorizontalMask |= (ushort)(1 << (z * Side + x));
                }
                macros[i] = summary;
            }
            if (map.BakeCliffs)
            {
                var local = builder.Allocate(ref field.LocalHeights, localHeights.Count);
                var edges = builder.Allocate(ref field.Walls, walls.Count);
                Mix(walls.Count);
                for (int i = 0; i < macros.Length; i++) Mix(macros[i].LocalStartPlusOne);
                for (int i = 0; i < local.Length; i++) Mix(local[i] = localHeights[i]);
                for (int i = 0; i < edges.Length; i++)
                {
                    var wall = edges[i] = walls[i];
                    Mix(wall.Start.x);
                    Mix(wall.Start.y);
                    Mix(wall.AlongZ ? 1 : 0);
                    Mix(wall.NegativeStart);
                    Mix(wall.NegativeEnd);
                    Mix(wall.PositiveStart);
                    Mix(wall.PositiveEnd);
                }
            }
            field.Digest = digest;
        }

        // 每条内部宏格边只检查一次。两侧端点与三角面的量化来源相同。
        private static void AddWalls(MapBlueprint map, int2 origin, int2 step, List<TerrainWall> walls)
        {
            int2 a = origin / Side, b = a + step;
            if (!MapQuery.Contains(map.Size, b)) return;
            for (int i = 0; i < Side; i++)
            {
                int2 p = origin + step * Side + step.yx * i, q = p + step.yx;
                var wall = new TerrainWall
                {
                    Start = p, Axis = step.x,
                    NegativeStart = SideHeight(map, a, p), NegativeEnd = SideHeight(map, a, q),
                    PositiveStart = SideHeight(map, b, p), PositiveEnd = SideHeight(map, b, q)
                };
                if (wall.NegativeStart != wall.PositiveStart || wall.NegativeEnd != wall.PositiveEnd)
                    walls.Add(wall);
            }
        }

        // 浅滩通向平原的坡道保留自身坡面，不能与侧面的平浅滩平均。
        private static bool SharesSeabed(MapCell cell) => cell.Tier == ElevationTier.Seabed ||
            (cell.Tier == ElevationTier.Shallows && cell.Ramp == RampDirection.None);

        private static short SideHeight(MapBlueprint map, int2 cell, int2 p)
        {
            if (SharesSeabed(map[cell])) return Quantize(map, p, true);
            float2 local = (float2)(p - cell * Side) / Side;
            return ShapeVertex(map, p, MapQuery.SurfaceHeight(map[cell], local, map.Elevations), drySide: true);
        }

        // 有效宽度两侧各多留一米同高坡面。再向外一米已是宏格边，
        // 只在连续海床一侧过渡，坡外独立干地面保留原崖顶。
        private static short ShapeVertex(MapBlueprint map, int2 p, double original, bool drySide)
        {
            if (map.Landings == LandingProfile.None) return RoundHeight(original);
            var ramp = Ramp(map.Landings);
            int2 size = map.Size * Side;
            if (map.Landings == LandingProfile.Isis) p.x = math.min(p.x, size.x - p.x);
            else if (p.y > size.y / 2) p = size - p;
            int x = p.x - ramp.CrestX, lateral = math.abs(p.y - ramp.CenterZ);
            if (x < 0 || x > ramp.Length || lateral > ramp.HalfWidth + 2) return RoundHeight(original);

            if (lateral == ramp.HalfWidth + 2 && drySide) return RoundHeight(original);

            // 默认标高下以 1/128 米为单位，前两米降 60、68，到达水线。
            // 交火运河主体每米降 69，末四米按二次曲线缓出。峡湾按加长后的坡面等比缩小降幅。
            var e = map.Elevations;
            double y;
            if (x <= 2)
                y = e.PlainsY + ((double)e.WaterY - e.PlainsY) * (x == 1 ? 60d / 128 : x * .5);
            else
            {
                int remaining = ramp.Length - x;
                double rise = remaining < 4 ? 136d * remaining * remaining / 16 : 136 + 69 * (remaining - 4);
                y = e.SeabedY + ((double)e.WaterY - e.SeabedY) * rise / (136 + 69 * (ramp.Length - 6));
            }
            return RoundHeight(lateral == ramp.HalfWidth + 2 ? (original + y) * .5 : y);
        }

        private static short RoundHeight(double height) =>
            checked((short)Math.Round(height / Quantum, MidpointRounding.ToEven));

        // 普通共点取平均。启用壁面时，取各独立面和连续海床之间的最高值。
        private static short Quantize(MapBlueprint map, int2 p, bool waterOnly = false)
        {
            int2 first = math.max(0, p - 1) / Side;
            int2 last = math.min(map.Size - 1, p / Side);
            double sum = 0;
            double independent = double.NegativeInfinity;
            int count = 0;
            for (int z = first.y; z <= last.y; z++)
            for (int x = first.x; x <= last.x; x++)
            {
                int2 cell = new int2(x, z);
                float2 local = (float2)(p - cell * Side) / Side;
                float h = MapQuery.SurfaceHeight(map[cell], local, map.Elevations);
                if (map.BakeCliffs && !SharesSeabed(map[cell]))
                {
                    independent = Math.Max(independent, h);
                    continue;
                }
                sum += h;
                count++;
            }
            double seabed = count > 0 ? sum / count : double.NegativeInfinity;
            // 共角的崖顶和水侧分别变形后再取最高值，不能把崖顶混入海床过渡。
            if (waterOnly || count > 0 && double.IsNegativeInfinity(independent))
                return ShapeVertex(map, p, seabed, drySide: false);
            short top = ShapeVertex(map, p, independent, drySide: true);
            return count == 0 ? top : Math.Max(top, ShapeVertex(map, p, seabed, drySide: false));
        }
    }
}

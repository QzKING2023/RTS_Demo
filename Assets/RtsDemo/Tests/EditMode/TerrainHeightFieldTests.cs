using System;
using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class TerrainHeightFieldTests
    {
        [Test]
        public void CrossfireCanalPreservesGridAndEveryRotatedFace()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var root = ref blob.Value;
            ref var field = ref root.HeightField;
            Assert.AreEqual(new int2(124, 90), root.Size);
            Assert.AreEqual(4f, root.CellSize);
            Assert.AreEqual(MapSymmetry.Rotational180, root.Symmetry);
            Assert.AreEqual(new int2(496, 360), field.Size);
            Assert.AreEqual(497 * 361, field.Heights.Length);
            Assert.AreEqual(124 * 90, field.Macros.Length);
            Assert.AreEqual(1f / 128, TerrainHeightField.Quantum);
            for (int z = 0; z < 3; z++)
            for (int x = 0; x < 3; x++)
            {
                var p = new int2(x, z);
                var center = new BuildingFootprint(p, 1).Center(root.CellSize);
                Assert.AreEqual(p, BuildingGrid.At(107, center, root.CellSize).Min);
            }
            CheckSymmetry(ref field, true, true);
            int varying = 0;
            for (int i = 0; i < field.Macros.Length; i++)
            {
                int2 origin = new int2(i % root.Size.x, i / root.Size.x) * 4;
                var summary = field.Macros[i];
                float min = float.MaxValue, max = float.MinValue;
                int mask = 0;
                for (int z = 0; z <= 4; z++)
                for (int x = 0; x <= 4; x++)
                {
                    int2 p = origin + new int2(x, z);
                    float h = field.FaceVertex(origin, p);
                    min = math.min(min, h);
                    max = math.max(max, h);
                    if (x == 2 && z == 2)
                    {
                        int2 sw = p.y > 180 ? field.Size - p : p;
                        bool reshaped = sw.x >= 146 && sw.x <= 176 && sw.y >= 102 && sw.y <= 126;
                        if (!reshaped && h != MapQuery.SurfaceHeight(root.Cells[i], new float2(.5f), root.Elevations))
                            Assert.Fail($"登陆坡外的宏格中心高度改变 {p}");
                    }
                    if (x < 4 && z < 4 && h == field.FaceVertex(origin, p + 1) &&
                        h == field.FaceVertex(origin, p + new int2(1, 0)) && h == field.FaceVertex(origin, p + new int2(0, 1)))
                        mask |= 1 << (z * 4 + x);
                }
                if (summary.MinY != min || summary.MaxY != max || summary.HorizontalMask != mask)
                    Assert.Fail($"宏格摘要错误 {origin}");
                if (!summary.IsFlat) varying++;
            }
            Assert.That(varying, Is.InRange(1, field.Macros.Length - 1));
            using var again = MapBlueprintBlob.Create(map, Allocator.Persistent);
            Assert.AreEqual(field.Digest, again.Value.HeightField.Digest);
        }

        [Test]
        public void FjordPreservesEveryRotatedVertexFaceAndNormal() =>
            CheckRotatedTerrain(CompetitiveMapId.CanisFjord1v1, new int2(336, 240));

        [Test]
        public void SetonsPreservesEveryRotatedVertexFaceAndNormal() =>
            CheckRotatedTerrain(CompetitiveMapId.SetonsIsthmus4v4, new int2(576, 416));

        static void CheckRotatedTerrain(CompetitiveMapId id, int2 size)
        {
            var map = CompetitiveMaps.Get(id).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            Assert.AreEqual(MapSymmetry.Rotational180, map.Symmetry);
            Assert.AreEqual(size, field.Size);
            Assert.AreEqual((size.x + 1) * (size.y + 1), field.Heights.Length);
            Assert.IsTrue(field.HasCompetitiveEnvironment);
            Assert.IsFalse(field.HasCanalLandings);
            CheckSymmetry(ref field, true, true);
            // 共点最高值可能掩盖崖底的偏差，逐格检查两侧各自的全部局部顶点。
            for (int z = 0; z < field.Size.y; z++)
            for (int x = 0; x < field.Size.x; x++)
            {
                int2 cell = new int2(x, z), other = field.Size - 1 - cell;
                for (int i = 0; i < 4; i++)
                {
                    int2 p = cell + new int2(i & 1, i >> 1);
                    if (field.FaceVertex(cell, p) != field.FaceVertex(other, field.Size - p))
                        Assert.Fail($"{id} 局部顶点不对称 {cell} {p}");
                }
            }
        }

        [Test]
        public void IsisMirrorsEveryVertexFaceNormalAndLocalCliffCorner()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.IsisCaldera2v2).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            Assert.AreEqual(MapSymmetry.MirrorX, map.Symmetry);
            Assert.AreEqual(new int2(416, 304), field.Size);
            Assert.AreEqual(417 * 305, field.Heights.Length);
            Assert.IsTrue(field.HasCompetitiveEnvironment);
            Assert.IsFalse(field.HasCanalLandings);
            CheckSymmetry(ref field, true, false);
            for (int z = 0; z < field.Size.y; z++)
            for (int x = 0; x < field.Size.x; x++)
            {
                int2 cell = new int2(x, z), other = new int2(415 - x, z);
                for (int i = 0; i < 4; i++)
                {
                    int2 p = cell + new int2(i & 1, i >> 1);
                    if (field.FaceVertex(cell, p) != field.FaceVertex(other, new int2(416 - p.x, p.y)))
                        Assert.Fail($"火山口湾断崖两侧的局部顶点不对称 {cell} {p}");
                }
            }
        }

        [Test]
        public void SetonsLandingsFollowOriginalShoreAndKeepAdjacentCliffs()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.SetonsIsthmus4v4).BuildBlueprint();
            // 从 35913a7 原始字符图按南到北、每行从西到东计算，包含全部岸线、高台和坡道方向。
            uint layout = 2166136261u;
            foreach (var cell in map.Cells)
            {
                uint code = (uint)cell.Tier | ((uint)cell.Ramp << 4);
                layout = unchecked((layout ^ code) * 16777619u);
            }
            Assert.AreEqual(0x3085a379u, layout);
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            for (int bank = 0; bank < 2; bank++)
            {
                int2 Rotate(int2 point, int2 limit) => bank == 0 ? point : limit - point;
                for (int row = 34; row <= 38; row++)
                {
                    Assert.AreEqual(ElevationTier.Plains, map[Rotate(new int2(45, row), map.Size - 1)].Tier);
                    Assert.AreEqual(ElevationTier.Shallows, map[Rotate(new int2(46, row), map.Size - 1)].Tier);
                    Assert.AreEqual(ElevationTier.Seabed, map[Rotate(new int2(53, row), map.Size - 1)].Tier);
                }
                for (int z = 138; z <= 154; z++)
                for (int x = 182; x <= 212; x++)
                {
                    var p = Rotate(new int2(x, z), field.Size);
                    if (!field.TryHeightRange(p, out var range) || range.x != range.y ||
                        !field.TryGetLandingRamp(p, out var local) || math.any(local != new float2(x - 182, z - 146)) ||
                        range.x != field.Vertex(new int2(x, 146)) ||
                        x == 182 && range.x != map.Elevations.PlainsY || x == 184 && range.x != map.WaterY ||
                        x == 212 && range.x != map.Elevations.SeabedY ||
                        x > 182 && range.x >= field.Vertex(new int2(x - 1, z)))
                        Assert.Fail($"西顿地峡登陆坡的方向、标高或坡度错误 {p}");
                }
                foreach (int z in new[] { 134, 158 })
                {
                    var edge = Rotate(new int2(184, z), field.Size);
                    Assert.IsFalse(field.TryGetLandingRamp(edge, out _));
                    Assert.IsTrue(field.TryHeightRange(edge, out var cliff));
                    Assert.AreEqual(new float2(map.Elevations.ShallowsY, map.Elevations.PlainsY), cliff);
                }
            }
        }

        [Test]
        public void IsisLandingsFollowOriginalShoreAndKeepAdjacentCliffs()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.IsisCaldera2v2).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            for (int bank = 0; bank < 2; bank++)
            {
                int Mirror(int x) => bank == 0 ? x : 416 - x;
                for (int row = 24; row <= 27; row++)
                {
                    Assert.AreEqual(ElevationTier.Plains, map[new int2(bank == 0 ? 36 : 67, row)].Tier);
                    Assert.AreEqual(ElevationTier.Shallows, map[new int2(bank == 0 ? 37 : 66, row)].Tier);
                }
                for (int z = 98; z <= 106; z++)
                for (int x = 146; x <= 176; x++)
                {
                    var p = new int2(Mirror(x), z);
                    if (!field.TryHeightRange(p, out var range) || range.x != range.y ||
                        !field.TryGetLandingRamp(p, out var local) || math.any(local != new float2(x - 146, z - 102)) ||
                        range.x != field.Vertex(new int2(x, 102)) ||
                        x == 146 && range.x != map.Elevations.PlainsY || x == 148 && range.x != map.WaterY ||
                        x == 176 && range.x != map.Elevations.SeabedY ||
                        x > 146 && range.x >= field.Vertex(new int2(x - 1, z)))
                        Assert.Fail($"火山口湾登陆坡的方向、标高或坡度错误 {p}");
                }
                var edge = new float2(Mirror(148), 110);
                Assert.IsFalse(field.TryGetLandingRamp(edge, out _));
                Assert.IsFalse(field.TryGetLandingRamp(new float2(Mirror(148), 202), out _));
                Assert.IsTrue(field.TryHeightRange(edge, out var cliff));
                Assert.AreEqual(new float2(map.Elevations.ShallowsY, map.Elevations.PlainsY), cliff);
            }
        }

        [Test]
        public void FjordLandingsJoinBothBanksWithoutFlatteningAdjacentCliffs()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CanisFjord1v1).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            for (int z = 74; z <= 90; z++)
            for (int x = 162; x <= 200; x++)
            {
                var p = new int2(x, z);
                foreach (var point in new[] { p, field.Size - p })
                {
                    if (!field.TryHeightRange(point, out var range) || range.x != range.y ||
                        !field.TryGetLandingRamp(point, out var local) || math.any(local != new float2(x - 162, z - 82)) ||
                        range.x != field.Vertex(new int2(x, 82)))
                        Assert.Fail($"峡湾登陆坡出现台阶、横坡或方向偏差 {point}");
                    if (x == 162 && range.x != map.Elevations.PlainsY || x == 164 && range.x != map.WaterY ||
                        x == 200 && range.x != map.Elevations.SeabedY ||
                        x > 162 && range.x >= field.Vertex(new int2(x - 1, z)))
                        Assert.Fail($"峡湾登陆坡标高错误 {point}");
                }
            }
            Assert.IsFalse(field.TryGetLandingRamp(new float2(146, 114), out _));
            // 南起第 25 行（从零计）的平原与浅水分界在第 39 列西缘。
            var edge = new float2(39 * map.CellSize, 25.5f * map.CellSize);
            foreach (var point in new[] { edge, (float2)field.Size - edge })
            {
                Assert.IsTrue(field.TryHeightRange(point, out var cliff));
                Assert.AreEqual(new float2(-3, 4), cliff);
            }
        }

        [Test]
        public void CanalLandingsJoinDryLandToDeepWaterAcrossFullWidth()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            for (int bank = 0; bank < 2; bank++)
            for (int z = 102; z <= 126; z++)
            {
                float previous = 4, previousDrop = 0;
                for (int x = 140; x <= 196; x++)
                {
                    int2 p = new int2(x, z);
                    if (bank == 1) p = field.Size - p;
                    bool ramp = field.TryGetLandingRamp(p, out float2 local);
                    if (ramp != (x >= 146 && x <= 176) || ramp && math.any(local != new float2(x - 146, z - 114)))
                        Assert.Fail($"登陆坡范围或方向错误 {p}");
                    if (!field.TryHeightRange(p, out float2 range) || range.x != range.y ||
                        range.y != field.Vertex(p) || range.y != field.Vertex(new int2(x, 114)))
                        Assert.Fail($"坡面出现台阶、横坡或假墙 {p}");
                    float height = range.y;
                    if (x <= 146 && height != 4 || x == 148 && height != 3 ||
                        x == 160 && height != -3.46875f || x >= 176 && height != -11)
                        Assert.Fail($"岸线、浅滩或入口标高错误 {p}");
                    float drop = previous - height;
                    const float mainDrop = 69f / 128;
                    if (x > 146 && x <= 176 && (drop <= 0 || drop > mainDrop) ||
                        x >= 147 && x <= 149 && drop <= previousDrop ||
                        x >= 149 && x <= 172 && drop != mainDrop ||
                        x == 176 && drop >= .125f || x >= 173 && x <= 176 && drop >= previousDrop)
                        Assert.Fail($"坡顶或坡脚过渡异常 {p}");
                    previous = height;
                    previousDrop = drop;
                }
            }
            foreach (int z in new[] { 25, 31 })
            {
                Assert.AreEqual(ElevationTier.Seabed, map[new int2(41, z)].Tier);
                Assert.AreEqual(ElevationTier.Seabed, map[new int2(82, 89 - z)].Tier);
            }
            foreach (int z in new[] { 101, 127 })
            {
                Assert.IsFalse(field.TryGetLandingRamp(new float2(148, z), out _));
                Assert.IsTrue(field.TryHeightRange(new float2(148, z), out float2 edge));
                Assert.AreEqual(new float2(3), edge);
            }
            foreach (int z in new[] { 100, 128 })
            {
                Assert.IsTrue(field.TryHeightRange(new float2(148, z), out float2 shoulder));
                Assert.AreEqual(new float2(0, 4), shoulder);
            }
            // 保留登陆坡以外的陡岸。
            Assert.IsTrue(field.TryHeightRange(new float2(148, 98), out float2 cliff));
            Assert.AreEqual(new float2(-3, 4), cliff);
        }

        [Test]
        public void CanalLandingShouldersPreserveDryCliffsAndContinuousSeabed()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            for (int bank = 0; bank < 2; bank++)
            foreach (int z in new[] { 100, 128 })
            {
                int end = z == 100 ? 176 : 172;
                int outerZ = z == 100 ? z - 1 : z;
                int innerZ = z == 100 ? z : z - 1;
                for (int x = 146; x < 176; x++)
                {
                    int2 outer = new int2(x, outerZ), inner = new int2(x, innerZ);
                    if (bank == 1)
                    {
                        outer = field.Size - 1 - outer;
                        inner = field.Size - 1 - inner;
                    }
                    bool cliff = x >= 164 && x < end;
                    if (cliff)
                    {
                        int2 cell = outer / 4;
                        var summary = field.Macros[cell.y * map.Size.x + cell.x];
                        Assert.AreEqual(ElevationTier.Plains, map[cell].Tier);
                        Assert.AreEqual(4, summary.MinY);
                        Assert.AreEqual(4, summary.MaxY);
                        Assert.AreEqual(ushort.MaxValue, summary.HorizontalMask);
                    }
                    for (int u = 0; u <= 1; u++)
                    {
                        int2 p = new int2(x + u, z);
                        if (bank == 1) p = field.Size - p;
                        float outside = field.FaceVertex(outer, p), inside = field.FaceVertex(inner, p);
                        if (cliff)
                        {
                            Assert.AreEqual(4, outside);
                            Assert.AreEqual(4, field.Vertex(p));
                            Assert.Less(inside, map.WaterY);
                        }
                        else Assert.AreEqual(outside, inside);
                    }
                }
                // 岸壁端点向坡内延伸的一米，左右必须共用海床，不能生成水下隔墙。
                for (int x = 149; x <= 176; x++)
                {
                    int2 left = new int2(x - 1, innerZ), right = new int2(x, innerZ);
                    if (bank == 1)
                    {
                        left = field.Size - 1 - left;
                        right = field.Size - 1 - right;
                    }
                    for (int u = 0; u <= 1; u++)
                    {
                        int2 p = new int2(x, innerZ + u);
                        if (bank == 1) p = field.Size - p;
                        Assert.AreEqual(field.FaceVertex(left, p), field.FaceVertex(right, p));
                    }
                }
            }
        }

        [Test]
        public void CanalLandingGeometryChangesDigestWithIdenticalMacroCells()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            var plain = new MapBlueprint(map.Size, map.CellSize, map.Elevations, map.Symmetry,
                map.Cells.ToArray(), map.MassDeposits.ToArray(), map.PossibleStarts.ToArray(), bakeCliffs: true);
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            using var other = MapBlueprintBlob.Create(plain, Allocator.Persistent);
            Assert.AreNotEqual(blob.Value.HeightField.Digest, other.Value.HeightField.Digest);
            Assert.IsFalse(other.Value.HeightField.TryGetLandingRamp(new float2(148, 114), out _));
            Assert.IsTrue(other.Value.HeightField.TryHeightRange(new float2(148, 114), out float2 bank));
            Assert.AreEqual(new float2(-3, 4), bank);
        }

        [Test]
        public void CanalWallsMatchEverySharedEdgeAndItsRotation() =>
            CheckWalls(CompetitiveMapId.CrossfireCanal3v3);

        [Test]
        public void FjordWallsMatchEverySharedEdgeAndItsRotation() =>
            CheckWalls(CompetitiveMapId.CanisFjord1v1);

        [Test]
        public void SetonsWallsMatchEverySharedEdgeAndItsRotation() =>
            CheckWalls(CompetitiveMapId.SetonsIsthmus4v4);

        [Test]
        public void IsisWallsMatchEverySharedEdgeAndItsMirror() =>
            CheckWalls(CompetitiveMapId.IsisCaldera2v2, mirrorX: true);

        static void CheckWalls(CompetitiveMapId id, bool mirrorX = false)
        {
            var map = CompetitiveMaps.Get(id).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            var edges = new Dictionary<(int2, int), TerrainWall>();
            int banks = 0, cliffs = 0;
            for (int i = 0; i < field.Walls.Length; i++)
            {
                var wall = field.Walls[i];
                edges.Add((wall.Start, wall.Axis), wall);
                float2 h = wall.Heights(.5f);
                if (math.cmin(h) < map.WaterY && math.cmax(h) > map.WaterY) banks++;
                if (math.cmin(h) >= map.Elevations.PlainsY) cliffs++;
            }
            Assert.Greater(banks, 0);
            Assert.Greater(cliffs, 0);
            int found = 0;
            for (int axis = 0; axis < 2; axis++)
            for (int z = 0; z < field.Size.y; z++)
            for (int x = 0; x < field.Size.x; x++)
            {
                int2 p = new int2(x, z);
                int2 step = new int2(axis, 1 - axis);
                if (math.any(p < step)) continue;
                int2 q = p + step.yx;
                float2 start = new float2(field.FaceVertex(p - step, p), field.FaceVertex(p, p));
                float2 end = new float2(field.FaceVertex(p - step, q), field.FaceVertex(p, q));
                if (start.x == start.y && end.x == end.y) continue;
                found++;
                // 左右镜像时，沿 Z 延伸的边只交换两侧，沿 X 延伸的边只交换端点。
                bool reverse = !mirrorX || axis == 0;
                bool swapSides = !mirrorX || axis == 1;
                int2 other = mirrorX ? new int2(field.Size.x - q.x, p.y) : field.Size - q;
                if (!edges.TryGetValue((p, axis), out var wall) ||
                    math.any(wall.Heights(0) != start) || math.any(wall.Heights(1) != end) ||
                    !edges.TryGetValue((other, axis), out var counterpart) ||
                    math.any(counterpart.Heights(reverse ? 1 : 0) != (swapSides ? start.yx : start)) ||
                    math.any(counterpart.Heights(reverse ? 0 : 1) != (swapSides ? end.yx : end)))
                    Assert.Fail($"壁面与相邻三角面或对称位置不符 {p} {q}");
                float2 mid = (float2)p + .5f * (float2)step.yx;
                if (Sample(ref field, mid) != math.cmax(wall.Heights(.5f)))
                    Assert.Fail($"共边取样错误 {mid}");
            }
            Assert.AreEqual(edges.Count, found);
        }

        static MapBlueprint CliffMap(bool walls = true)
        {
            var low = new MapCell(ElevationTier.Plains);
            var high = new MapCell(ElevationTier.Plateau);
            return new MapBlueprint(new int2(2), 4, MapElevations.Default, MapSymmetry.MirrorZ,
                new[] { low, high, low, high }, Array.Empty<int2>(), bakeHeightField: true, bakeCliffs: walls);
        }

        [Test]
        public void WallKeepsTwoSurfacesAndChangesStaticDigest()
        {
            using var blob = MapBlueprintBlob.Create(CliffMap(), Allocator.Persistent);
            using var smooth = MapBlueprintBlob.Create(CliffMap(false), Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            Assert.AreNotEqual(smooth.Value.HeightField.Digest, field.Digest);
            Assert.AreEqual(8, field.Walls.Length);
            var p = new float2(4, 2.25f);
            Assert.AreEqual(4, field.FaceHeight(new int2(3, 2), p));
            Assert.AreEqual(6, field.FaceHeight(new int2(4, 2), p));
            Assert.AreEqual(6, Sample(ref field, p));
            Assert.IsTrue(field.TryHeightRange(p, out float2 range));
            Assert.AreEqual(new float2(4, 6), range);
            Assert.AreEqual(4, Sample(ref field, p - new float2(.001f, 0)));
            Assert.AreEqual(6, Sample(ref field, p + new float2(.001f, 0)));
        }

        [Test]
        public void WallChecksTrajectoryAndStepAtTheCrossing()
        {
            using var blob = MapBlueprintBlob.Create(CliffMap(), Allocator.Persistent);
            ref var root = ref blob.Value;
            float3 a = new float3(3, 4, 2.5f), b = new float3(7, 4, 2.5f);
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, a, b, out float t, out int id, maxStep: 1.99f));
            Assert.AreEqual(.25f, t);
            Assert.AreEqual(new int2(4, 2), root.HeightField.Walls[id].Start);
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, a, b, out _, out _, maxStep: 2));
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, b, a, out t, out _, arcRise: 2));
            Assert.AreEqual(.75f, t);
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, a, b, out _, out _, arcRise: 3));
            a.y = b.y = 6.01f;
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, a, b, out _, out _));
            a.y = b.y = 3.99f;
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, a, b, out _, out _));
        }

        [Test]
        public void RampWallUsesLocalRiseAndLeavesLevelEndOpen()
        {
            var low = new MapCell(ElevationTier.Plains);
            var east = new MapCell(ElevationTier.Plains, RampDirection.PositiveX);
            var west = new MapCell(ElevationTier.Plains, RampDirection.NegativeX);
            var map = new MapBlueprint(new int2(2), 4, MapElevations.Default, MapSymmetry.MirrorX,
                new[] { east, west, low, low }, Array.Empty<int2>(), bakeCliffs: true);
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var root = ref blob.Value;
            var a = new float3(2.5f, 5, 3);
            var b = new float3(2.5f, 5, 5);
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, a, b, out _, out int id, maxStep: 1.24f));
            Assert.AreEqual(new float2(5.25f, 4), root.HeightField.Walls[id].Heights(.5f));
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, a, b, out _, out _, maxStep: 1.25f));
            a.x = b.x = 0;
            a.y = b.y = 4;
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, a, b, out _, out _));
            a.y = b.y = 5;
            a.x = b.x = 1.5f;
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, a, b, out _, out _));
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, new float3(0, 5, 4), new float3(4, 5, 4),
                out float t, out _));
            Assert.AreEqual(.5f, t);
        }

        static BlobAssetReference<MapBlueprintBlob> SingleWall(short positiveStart, short positiveEnd)
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<MapBlueprintBlob>();
            root.Size = new int2(1, 2);
            root.HeightField.Size = root.Size * TerrainHeightField.Side;
            var macros = builder.Allocate(ref root.HeightField.Macros, 2);
            macros[0] = new TerrainMacroCell { WallCount = 1 };
            macros[1] = default;
            var walls = builder.Allocate(ref root.HeightField.Walls, 1);
            walls[0] = new TerrainWall
            {
                Start = new int2(0, 4), Axis = 0,
                NegativeStart = 512, NegativeEnd = 576,
                PositiveStart = positiveStart, PositiveEnd = positiveEnd
            };
            return builder.CreateBlobAssetReference<MapBlueprintBlob>(Allocator.Persistent);
        }

        [Test]
        public void CoplanarArcSkipsPassableContactAndFindsDescent()
        {
            using var blob = SingleWall(512, 512);
            ref var root = ref blob.Value;
            var start = new float3(0, 4, 4);
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, start, new float3(1, 5, 4),
                out _, out _, arcRise: 1));
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, start, new float3(1, 4, 4),
                out float t, out _, arcRise: 1));
            Assert.AreEqual(.875f, t);
            // 起点已有非零高差，恰好等于越障能力，仍须查下降交点。
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, new float3(.5f, 4.25f, 4),
                new float3(1, 4.25f, 4), out t, out _, maxStep: .25f, arcRise: 1));
            Assert.AreEqual(.9375f, t);
        }

        [Test]
        public void TinyArcPreservesCoplanarLinearLimit()
        {
            using var blob = MapBlueprintBlob.Create(CliffMap(), Allocator.Persistent);
            ref var root = ref blob.Value;
            var start = new float3(4, 8, 1);
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, start, new float3(4, 7, 5),
                out _, out _, arcRise: 1e-20f));
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, start, new float3(4, 4, 5),
                out float t, out _, arcRise: 1e-20f));
            Assert.AreEqual(.5f, t);
        }

        [Test]
        public void CrossingSidesLeaveNoWallAtTheirIntersection()
        {
            using var blob = SingleWall(576, 512);
            ref var root = ref blob.Value;
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, new float3(.5f, 4.25f, 3),
                new float3(.5f, 4.25f, 5), out _, out _));
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, new float3(.25f, 4.45f, 4),
                new float3(.75f, 4.45f, 4), out _, out _));
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, new float3(.25f, 4.4375f, 4),
                new float3(1, 4.4375f, 4), out float t, out _));
            Assert.AreEqual(5f / 6f, t);
        }

        [Test]
        public void ShallowsRampRetainsIndependentCornersAcrossBothMirrors()
        {
            var wet = new MapCell(ElevationTier.Shallows);
            var dry = new MapCell(ElevationTier.Plains);
            foreach (var symmetry in new[] { MapSymmetry.MirrorZ, MapSymmetry.MirrorX })
            {
                bool flipX = symmetry == MapSymmetry.MirrorX;
                var ramp = new MapCell(ElevationTier.Shallows,
                    flipX ? RampDirection.NegativeZ : RampDirection.NegativeX);
                var cells = flipX ? new[] { wet, dry, wet, wet, ramp, wet, wet, wet, wet }
                    : new[] { wet, wet, wet, dry, ramp, wet, wet, wet, wet };
                var map = new MapBlueprint(new int2(3), 4, MapElevations.Default, symmetry,
                    cells, Array.Empty<int2>(), bakeCliffs: true);
                using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
                ref var root = ref blob.Value;
                ref var field = ref root.HeightField;
                CheckSymmetry(ref field, flipX, !flipX);
                int2 corner = new int2(4);
                Assert.AreEqual(4, field.FaceVertex(corner, corner));
                Assert.AreEqual(-3, field.FaceVertex(flipX ? new int2(3, 4) : new int2(4, 3), corner));
                Assert.IsTrue(field.TryHeightRange(new float2(4), out float2 range));
                Assert.AreEqual(new float2(-3, 4), range);
                var a = new float3(3, 3, 4.25f);
                var b = new float3(5, 3, 4.25f);
                Assert.IsFalse(MapQuery.TryGetWallHit(ref root, flipX ? a.zyx : a, flipX ? b.zyx : b,
                    out _, out _));
                var edges = new Dictionary<(int2, int), TerrainWall>();
                for (int i = 0; i < field.Walls.Length; i++)
                {
                    var wall = field.Walls[i];
                    edges.Add((wall.Start, wall.Axis), wall);
                }
                Assert.Greater(edges.Count, 0);
                foreach (var wall in edges.Values)
                {
                    bool reverse = wall.AlongZ != flipX;
                    int2 p = reverse ? wall.End : wall.Start;
                    int2 q = flipX ? new int2(field.Size.x - p.x, p.y) : new int2(p.x, field.Size.y - p.y);
                    var other = edges[(q, wall.Axis)];
                    for (int u = 0; u <= 1; u++)
                    {
                        float2 heights = wall.Heights(u);
                        Assert.AreEqual(reverse ? heights : heights.yx, other.Heights(reverse ? 1 - u : u));
                    }
                }
            }
        }

        [Test]
        public void WallIncludesCornersAndCoplanarPaths()
        {
            using var blob = MapBlueprintBlob.Create(CliffMap(), Allocator.Persistent);
            ref var root = ref blob.Value;
            var corner = new float3(4, 5, 4);
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, corner, corner + new float3(1, 0, 1), out float t, out _));
            Assert.AreEqual(0, t);
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, new float3(3, 5, 5), new float3(5, 5, 3), out t, out _));
            Assert.AreEqual(.5f, t);
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, new float3(4, 7, 1), new float3(4, 3, 7), out t, out _));
            Assert.AreEqual(.25f, t);
            Assert.IsTrue(MapQuery.TryGetWallHit(ref root, new float3(4, 8, 4), new float3(4, 4, 4), out t, out _));
            Assert.AreEqual(.5f, t);
            Assert.IsFalse(MapQuery.TryGetWallHit(ref root, new float3(4.01f, 5, 1), new float3(4.01f, 5, 7), out _, out _));
        }

        [Test]
        public void MirrorXPreservesSlopesAndNormals() => CheckMirror(MapSymmetry.MirrorX);

        [Test]
        public void MirrorZPreservesSlopesAndNormals() => CheckMirror(MapSymmetry.MirrorZ);

        static void CheckMirror(MapSymmetry symmetry)
        {
            var low = new MapCell(ElevationTier.Plains);
            var high = new MapCell(ElevationTier.Plateau);
            var cells = symmetry == MapSymmetry.MirrorX ? new[] { low, low, high, high } : new[] { low, high, low, high };
            using var blob = MapBlueprintBlob.Create(SmallMap(symmetry, cells), Allocator.Persistent);
            CheckSymmetry(ref blob.Value.HeightField, symmetry == MapSymmetry.MirrorX, symmetry == MapSymmetry.MirrorZ);
            float2 slope = symmetry == MapSymmetry.MirrorX ? new float2(1.25f, 3.625f) : new float2(3.625f, 1.25f);
            Assert.AreEqual(4.625f, Sample(ref blob.Value.HeightField, slope));
        }

        static MapBlueprint SmallMap(MapSymmetry symmetry, MapCell[] cells) =>
            new(new int2(2), 4, MapElevations.Default, symmetry, cells, Array.Empty<int2>(), bakeHeightField: true);

        [Test]
        public void RejectsAsymmetricBlueprintBeforeCopyingVertices()
        {
            var low = new MapCell(ElevationTier.Plains);
            var map = SmallMap(MapSymmetry.Rotational180,
                new[] { low, low, low, new MapCell(ElevationTier.Plateau) });
            Assert.Throws<ArgumentException>(() =>
            {
                using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            });
        }

        [Test]
        public void QuantizesSignedHalfStepsToEven()
        {
            var elevations = new MapElevations(-11, -3 - 3f / 256, 3, 4 + 1f / 256, 6);
            var wet = new MapCell(ElevationTier.Shallows);
            var dry = new MapCell(ElevationTier.Plains);
            var map = new MapBlueprint(new int2(2), 4, elevations, MapSymmetry.Rotational180,
                new[] { wet, dry, dry, wet }, Array.Empty<int2>(), bakeHeightField: true);
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            Assert.AreEqual(-3 - 2f / 128, field.Vertex(new int2(2, 2)));
            Assert.AreEqual(4f, field.Vertex(new int2(6, 2)));
            Assert.AreEqual(.5f, field.Vertex(new int2(4, 2)));
        }

        [Test]
        public void RotatedSamplesRoundOnlyAfterInterpolation()
        {
            using var builder = new BlobBuilder(Allocator.Temp);
            ref var root = ref builder.ConstructRoot<TerrainHeightField>();
            root.Size = new int2(496, 360);
            var heights = builder.Allocate(ref root.Heights, 497 * 361);
            var macros = builder.Allocate(ref root.Macros, 124 * 90);
            // 西南、西北、东北三个顶点及其旋转副本。两个采样点都能用 float 精确表示。
            int sw = 100 * 497 + 180;
            int end = heights.Length - 1;
            heights[sw] = heights[end - sw] = -1408;
            heights[sw + 497] = heights[end - sw - 497] = -1407;
            heights[sw + 498] = heights[end - sw - 498] = 512;
            int macro = 25 * 124 + 45;
            macros[macro] = macros[macros.Length - 1 - macro] = new TerrainMacroCell { MinY = -11, MaxY = 4 };
            using var blob = builder.CreateBlobAssetReference<TerrainHeightField>(Allocator.Persistent);
            float2 p = new float2(180, 100) + new float2(10000, 20002) / 32768;
            float expected = (float)(-11 + (10000 * 1919 + 20002) / (32768d * 128));
            Assert.AreEqual(expected, Sample(ref blob.Value, p));
            Assert.AreEqual(expected, Sample(ref blob.Value, new float2(496, 360) - p));
        }

        [Test]
        public void OpeningSpaceDigestDetectsHeightFieldWithIdenticalMacroCells()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 2, 3), CombatTestWorld.Seat(4, 13, 3)
            });
            var source = game.Definition;
            var map = new MapBlueprint(source.Size, source.CellSize, source.Elevations, source.Symmetry,
                source.Cells.ToArray(), source.MassDeposits.ToArray(), bakeHeightField: true);
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            var manager = game.Manager;
            using var query = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            var history = new TickDigest.BattleHistory();
            var before = TickDigest.Capture(manager, game.Match, history);
            manager.SetComponentData(query.GetSingletonEntity(), new MapBlueprintSingleton { Blueprint = blob });
            var after = TickDigest.Capture(manager, game.Match, history);
            Assert.That(TickDigest.FirstDifference(new[] { before }, new[] { after }), Does.StartWith("Tick 0 Space:"));
            Assert.AreEqual(TickDigest.Capture(manager, game.Match).CsvRow(), after.CsvRow());
        }

        [Test]
        public void BothDiagonalsUseTrianglePlanesAndIncludeOuterEdges()
        {
            var low = new MapCell(ElevationTier.Plains);
            var high = new MapCell(ElevationTier.Plateau);
            using var blob = MapBlueprintBlob.Create(SmallMap(MapSymmetry.Rotational180,
                new[] { low, high, high, low }), Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            Assert.AreEqual(4.75f, Sample(ref field, new float2(3.25f, 3.75f)));
            Assert.AreEqual(4.75f, Sample(ref field, new float2(3.75f, 3.25f)));
            Assert.AreEqual(5.25f, Sample(ref field, new float2(4.75f, 3.75f)));
            Assert.AreEqual(5.25f, Sample(ref field, new float2(4.25f, 3.25f)));
            Assert.AreEqual(4f, Sample(ref field, new float2(8, 8)));
            Assert.IsFalse(field.TryHeight(new float2(-.125f, 0), out _));
            Assert.IsFalse(field.TryHeight(new float2(0, 8.125f), out _));
            using var flat = MapBlueprintBlob.Create(SmallMap(MapSymmetry.Rotational180,
                new[] { low, low, low, low }), Allocator.Persistent);
            Assert.AreNotEqual(field.Digest, flat.Value.HeightField.Digest);
        }

        static float Sample(ref TerrainHeightField field, float2 p)
        {
            if (!field.TryHeight(p, out float y)) Assert.Fail($"无法取样 {p}");
            return y;
        }

        // 直接由三个角点的边向量叉乘，防止两侧同时返回错误的对称法线。
        static float3 FaceNormal(ref TerrainHeightField field, int2 p, bool rising, bool upper)
        {
            int2 a = p + new int2(0, upper ? 1 : 0);
            int2 b = a + new int2(1, 0);
            int2 c = p + new int2(rising == upper ? 0 : 1, upper ? 0 : 1);
            float3 ab = new float3(1, field.FaceVertex(p, b) - field.FaceVertex(p, a), 0);
            float3 ac = new float3(c.x - a.x, field.FaceVertex(p, c) - field.FaceVertex(p, a), c.y - a.y);
            return math.normalize(upper ? math.cross(ab, ac) : math.cross(ac, ab));
        }

        static void CheckSymmetry(ref TerrainHeightField field, bool flipX, bool flipZ)
        {
            int2 size = field.Size;
            var transform = new float3(flipX ? -1 : 1, 1, flipZ ? -1 : 1);
            for (int z = 0; z <= size.y; z++)
            for (int x = 0; x <= size.x; x++)
            {
                int2 p = new int2(x, z);
                int2 q = new int2(flipX ? size.x - x : x, flipZ ? size.y - z : z);
                if (field.Vertex(p) != field.Vertex(q)) Assert.Fail($"顶点不对称 {p}");
                if (x == size.x || z == size.y) continue;
                q -= new int2(flipX ? 1 : 0, flipZ ? 1 : 0);
                bool rising = TerrainHeightField.SouthWestToNorthEast(p);
                if (rising != ((x & 1) == (z & 1)) ||
                    TerrainHeightField.SouthWestToNorthEast(q) != (rising ^ flipX ^ flipZ))
                    Assert.Fail($"对角线错误 {p}");
                for (int face = 0; face < 2; face++)
                {
                    bool upper = face == 1;
                    float3 normal = field.Normal(p, upper);
                    if (math.any(normal != FaceNormal(ref field, p, rising, upper)))
                        Assert.Fail($"法线与三角面不符 {p} {upper}");
                    if (math.any(normal * transform != field.Normal(q, upper ^ flipZ)))
                        Assert.Fail($"法线不对称 {p} {upper}");
                    if (size.x > 8 && (x % 11 != 0 || z % 7 != 0)) continue;
                    float2 a = (float2)p + new float2(.375f, upper ? .875f : .125f);
                    float2 b = new float2(flipX ? size.x - a.x : a.x, flipZ ? size.y - a.y : a.y);
                    if (Sample(ref field, a) != Sample(ref field, b)) Assert.Fail($"面内高度不对称 {a}");
                }
            }
        }
    }
}

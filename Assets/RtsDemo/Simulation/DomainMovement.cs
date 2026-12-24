using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public static class DomainMovement
    {
        public static bool CanOccupy(ref MapBlueprintBlob map, int2 cell, CombatDomain domain, bool hover = false, bool amphibious = false)
        {
            if (!MapQuery.TryGetElevationTier(ref map, cell, out var tier)) return false;
            if (hover || amphibious)
            {
                if (!map.HeightField.IsCreated) return true;
                float2 center = ((float2)cell + .5f) * map.CellSize;
                return new ShoreSweep(center, center, 0).Floating(ref map, hover, out _) == PlacementBlock.None;
            }
            return domain switch
            {
                CombatDomain.Air => true,
                // Coarse water mask. Only UnitPlacement can decide whether a particular diver fits.
                CombatDomain.Submerged or CombatDomain.SeaSurface => tier <= ElevationTier.Shallows,
                _ => tier != ElevationTier.Seabed
            };
        }

        public static bool CanCross(ref MapBlueprintBlob map, int2 from, int2 to, CombatDomain domain, bool hover = false, bool amphibious = false)
        {
            if (math.csum(math.abs(to-from)) != 1 || !CanOccupy(ref map,from,domain,hover,amphibious) ||
                !CanOccupy(ref map,to,domain,hover,amphibious)) return false;
            if (hover || amphibious)
            {
                if (map.HeightField.IsCreated)
                    return new ShoreSweep(((float2)from + .5f) * map.CellSize,
                        ((float2)to + .5f) * map.CellSize, 0).Floating(ref map, hover, out _) == PlacementBlock.None;
                MapQuery.TryGetElevationTier(ref map,from,out var a);
                MapQuery.TryGetElevationTier(ref map,to,out var b);
                if (a <= ElevationTier.Shallows && b <= ElevationTier.Shallows) return true;
                if ((a <= ElevationTier.Shallows && b == ElevationTier.Plains) ||
                    (b <= ElevationTier.Shallows && a == ElevationTier.Plains)) return true;
                return MapQuery.CanTraverse(ref map,from,to);
            }
            return domain != CombatDomain.Land || MapQuery.CanTraverse(ref map,from,to);
        }

        public static bool SharesMovementPlane(CombatDomain a, CombatDomain b) =>
            a == b || (a <= CombatDomain.SeaSurface && b <= CombatDomain.SeaSurface);

        // 竞赛地图中仅交火运河烘焙了高度场。旧图、建筑和航空继续使用原来的位置查询。
        internal static bool UsesFootprint(ref MapBlueprintBlob map, UnitIdentity id) =>
            map.HeightField.IsCreated && !id.IsStructure && id.Domain != CombatDomain.Air;

        // 中心匀速平移，朝向沿最短弧转动。返回值仅用于提交中心位置和判断整步能否通过。
        public static UnitSite Sweep(ref MapBlueprintBlob map, in UnitDefinitionBlob def, UnitPose start,
            float2 end, float heading) => Sweep(ref map, def, start, end, heading, false, out _);

        internal static UnitSite Sweep(ref MapBlueprintBlob map, in UnitDefinitionBlob def, UnitPose start,
            float2 end, float heading, bool estimateTime, out float timeRatio)
        {
            timeRatio = 1;
            if (!UsesFootprint(ref map, def.Identity))
                return UnitPlacement.SweepDisk(ref map, def, start.Position, end, def.ChassisRadius, false);

            if (DivePlacement.Applies(ref map, def.Identity))
                return DivePlacement.Sweep(ref map, def, start, end, heading, out _);

            var shape = MovementFootprint.For(def);
            var site = UnitPlacement.SweepDisk(ref map, def, start.Position, end, shape.Radius, true);
            site.Radius = def.ChassisRadius;
            if (!site.Allowed) return site;

            float angle = heading - start.HeadingRadians;
            if (math.abs(angle) > math.PI) angle = math.atan2(math.sin(angle), math.cos(angle));
            site = SweepArc(ref map, def, shape, start, end, heading, angle, site, estimateTime, ref timeRatio);
            // 正反半周在平移时扫过的区域不同。容纳朝向换算的浮点误差，平局时两边均须畅通。
            const float halfTurnTolerance = 1e-6f;
            if (!site.Allowed || math.abs(math.abs(angle) - math.PI) > halfTurnTolerance) return site;
            float other = angle - math.sign(angle) * (2f * math.PI);
            return SweepArc(ref map, def, shape, start, end, heading, other, site, estimateTime, ref timeRatio);
        }

        static UnitSite SweepArc(ref MapBlueprintBlob map, in UnitDefinitionBlob def, MovementFootprint shape,
            UnitPose start, float2 end, float heading, float angle, UnitSite site, bool estimateTime, ref float timeRatio)
        {
            int count = shape.Pairs == 0 ? 1 : math.max(1, (int)math.ceil(math.abs(angle) / math.radians(8f)));
            float step = angle / count;
            // 每段用弦扫掠，按圆心到轴心的距离补足弧高。线性平移不增加插值误差。
            float padding = 1 - math.cos(step * .5f);
            float2 a = start.Position, axisA = MovementFootprint.Axis(start.HeadingRadians);
            for (int i = 1; shape.Pairs > 0 && i <= count; i++)
            {
                float2 b = i == count ? end : math.lerp(start.Position, end, (float)i / count);
                float2 axisB = MovementFootprint.Axis(i == count ? heading : start.HeadingRadians + step * i);
                for (int j = -shape.Pairs; j <= shape.Pairs; j++)
                {
                    if (j == 0) continue;
                    float offset = shape.Spacing * j;
                    var part = UnitPlacement.SweepDisk(ref map, def, a + axisA * offset, b + axisB * offset,
                        shape.Radius + math.abs(offset) * padding, true);
                    if (!part.Allowed)
                    {
                        site.Block(part.Reason, part.BlockedAt);
                        return site;
                    }
                    site.AvailableBelow = math.min(site.AvailableBelow, part.AvailableBelow);
                }
                a = b;
                axisA = axisB;
            }
            if (MovementSupport.Applies(ref map, def.Identity))
                MovementSupport.Sweep(ref map, def, start, end, heading, angle, ref site, estimateTime, out timeRatio);
            return site;
        }

        // Coarse domain-only probe for terrain graphs and tests. For a real unit use UnitPlacement.
        public static bool Clear(ref MapBlueprintBlob map, float2 from, float2 to, float radius, CombatDomain domain, bool hover = false, bool amphibious = false) =>
            Check(ref map, from, to, radius, domain, hover, amphibious, false, false, false, out _) == PlacementBlock.None;

        internal static PlacementBlock Check(ref MapBlueprintBlob map, float2 from, float2 to, float radius,
            UnitIdentity id, out float2 blockedAt, bool oriented = false) =>
            Check(ref map, from, to, radius, id.Domain, id.Hover, id.IsAmphibious, id.IsUniversalFactory,
                id.NeedsDryLand, id.WalksOnSeabed, out blockedAt, oriented);

        private static PlacementBlock Check(ref MapBlueprintBlob map, float2 from, float2 to, float radius,
            CombatDomain domain, bool hover, bool amphibious, bool factory, bool dry, bool seabed, out float2 blockedAt,
            bool oriented = false)
        {
            if (map.HeightField.IsCreated && !factory && (hover || amphibious))
                return new ShoreSweep(from, to, radius).Floating(ref map, hover, out blockedAt);
            float2 min = math.min(from, to) - radius, max = math.max(from, to) + radius;
            var disk = new FootprintSweep(from, to, radius);
            int2 lo = oriented ? (int2)math.ceil(min / map.CellSize) - 1 : (int2)math.floor(min / map.CellSize);
            int2 hi = (int2)math.floor(max / map.CellSize);
            for (int z = lo.y; z <= hi.y; z++)
            for (int x = lo.x; x <= hi.x; x++)
            {
                int2 c = new int2(x,z);
                float2 edge = (float2)c * map.CellSize;
                if (oriented && !math.isfinite(disk.Entry(edge, edge + map.CellSize))) continue;
                blockedAt = (math.max(min, edge) + math.min(max, edge + map.CellSize)) * .5f;
                if (math.any(c < 0 | c >= map.Size)) return PlacementBlock.OutsideMap;
                // A universal factory can straddle any in-map combination of land and sea.
                if (factory) continue;
                if (!seabed && !CanOccupy(ref map,c,domain,hover,amphibious)) return PlacementBlock.Terrain;
                if (dry && map.Cells[z * map.Size.x + x].Tier <= ElevationTier.Shallows) return PlacementBlock.Terrain;
                if (oriented && !hover && !amphibious && (seabed || domain == CombatDomain.Land))
                {
                    var macro = map.HeightField.Macros[z * map.Size.x + x];
                    for (int i = macro.FirstWall; i < macro.FirstWall + macro.WallCount; i++)
                    {
                        var wall = map.HeightField.Walls[i];
                        float entry = disk.Entry(wall.Start, wall.End);
                        if (!math.isfinite(entry)) continue;
                        blockedAt = math.clamp(math.lerp(from, to, entry), (float2)wall.Start, (float2)wall.End);
                        return PlacementBlock.Edge;
                    }
                }
                // 海床行走单位沿连续三角面通行。不同旧标高之间可能已经铺成无壁的缓坡。
                if (oriented && seabed) continue;
                int2 west = c - new int2(1, 0), south = c - new int2(0, 1);
                if (x > lo.x && !(seabed ? MapQuery.CanTraverse(ref map, c, west) :
                    CanCross(ref map, c, west, domain, hover, amphibious)) &&
                    (!oriented || math.isfinite(disk.Entry(edge, edge + new float2(0, map.CellSize)))))
                {
                    blockedAt.x = edge.x;
                    return PlacementBlock.Edge;
                }
                if (z > lo.y && !(seabed ? MapQuery.CanTraverse(ref map, c, south) :
                    CanCross(ref map, c, south, domain, hover, amphibious)) &&
                    (!oriented || math.isfinite(disk.Entry(edge, edge + new float2(map.CellSize, 0)))))
                {
                    blockedAt.y = edge.y;
                    return PlacementBlock.Edge;
                }
            }
            blockedAt = default;
            return PlacementBlock.None;
        }
    }
}

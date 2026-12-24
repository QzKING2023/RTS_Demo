using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // Row-major, immutable per match. Bits 0..3 describe the cardinal edges, bit 4
    // distinguishes an isolated legal cell from a cell that cannot hold the unit.
    [InternalBufferCapacity(0)]
    public struct TraversalCell : IBufferElementData
    {
        byte mask;
        byte east, north, west, south;
        public readonly bool Timed => (mask & 32) != 0;

        // 同一底盘以平地跨一格的时间为 64。基础速度是整张图共同的比例因子。
        public const int FlatCost = 64;
        public readonly int Cost(int direction)
        {
            if (!Timed) return 1;
            int low = direction switch { 0 => east, 1 => north, 2 => west, 3 => south, _ => 0 };
            // 偏心出发最长约 1.58 格，陡坡代价可能超过 255。临时边不允许回到格心，
            // 用空出的四个方向位各存一位高位，零代价表示无边，不增加共享表尺寸。
            return Allowed ? low : low + (((mask >> direction) & 1) << 8);
        }

        internal void AllowTimed(int direction, float timeRatio, bool departure = false)
        {
            int ticks = math.clamp((int)math.round(FlatCost * timeRatio), 1, departure ? 511 : 255);
            byte cost = (byte)(ticks & 255);
            mask |= (byte)(32 | (departure ? (ticks >> 8) << direction : 16 | (1 << direction)));
            switch (direction)
            {
                case 0: east = cost; break;
                case 1: north = cost; break;
                case 2: west = cost; break;
                case 3: south = cost; break;
            }
        }

        public readonly bool Allowed => (mask & 16) != 0;
        public readonly bool CanCross(int direction) => (uint)direction < 4 &&
            (Timed && !Allowed ? Cost(direction) > 0 : (mask & (1 << direction)) != 0);

        public static int2 Direction(int n) => n switch
        { 0 => new int2(1,0), 1 => new int2(0,1), 2 => new int2(-1,0), 3 => new int2(0,-1), _ => default };

        // A legal exit can lie on the deep side of a ramp whose center is too shallow.
        // These edges belong only to this pose and never enter the shared terrain graph.
        public static TraversalCell Departure(ref MapBlueprintBlob map, in UnitDefinitionBlob def, float2 position)
        {
            var cell = (int2)math.floor(position / map.CellSize);
            bool timed = MovementSupport.Applies(ref map, def.Identity);
            var result = new TraversalCell();
            for (int d = 0; d < 4; d++)
            {
                var next = ((float2)(cell + Direction(d)) + .5f) * map.CellSize;
                if (timed)
                {
                    float2 delta = next - position;
                    float heading = math.atan2(delta.x, delta.y);
                    var pose = new UnitPose { Position = position, HeadingRadians = heading };
                    if (DomainMovement.Sweep(ref map, def, pose, next, heading, true, out float ratio).Allowed)
                        result.AllowTimed(d, ratio * math.length(delta) / map.CellSize, departure: true);
                }
                else if (UnitPlacement.Sweep(ref map, def, position, next).Allowed)
                    result.mask |= (byte)(1 << d);
            }
            return result;
        }

        public static TraversalCell Evaluate(ref MapBlueprintBlob map, in UnitDefinitionBlob def, int2 cell)
        {
            var id = def.Identity;
            if (DivePlacement.Applies(ref map, id))
            {
                var edges = new TraversalCell();
                var start = new UnitPose { Position = ((float2)cell + .5f) * map.CellSize };
                for (int d = 0; d < 4; d++)
                {
                    float2 dir = Direction(d);
                    start.HeadingRadians = math.atan2(dir.x, dir.y);
                    if (DivePlacement.Sweep(ref map, def, start, start.Position + dir * map.CellSize,
                        start.HeadingRadians, out _, false).Allowed) edges.mask |= (byte)(16 | (1 << d));
                }
                if (!edges.Allowed && UnitPlacement.At(ref map, def, start.Position).Allowed) edges.mask = 16;
                return edges;
            }
            if (MovementSupport.Applies(ref map, id))
                return GroundEdges(ref map, def, cell);
            bool layered = UnitPlacement.UsesShore(ref map, id) || id.Domain == CombatDomain.Submerged ||
                UnitPlacement.Draft(id.UnitId) > 0 ||
                id.WalksOnSeabed || id.Domain == CombatDomain.Air &&
                (def.ChassisRadius * 2 >= map.CellSize || !FlightPlacement.ClearsTerrain(ref map, def));
            if (id.NeedsDryLand && (!MapQuery.TryGetElevationTier(ref map, cell, out var currentTier) ||
                currentTier <= ElevationTier.Shallows))
                return default;
            var center = ((float2)cell + .5f) * map.CellSize;
            bool allowed = layered ? UnitPlacement.At(ref map, def, center).Allowed :
                DomainMovement.CanOccupy(ref map, cell, id.Domain, id.Hover, id.IsAmphibious);
            if (!allowed) return default;
            var result = new TraversalCell { mask = 16 };
            for (int d = 0; d < 4; d++)
            {
                int2 next = cell + Direction(d);
                if (id.NeedsDryLand && (!MapQuery.TryGetElevationTier(ref map, next, out var tier) ||
                    tier <= ElevationTier.Shallows)) continue;
                bool pass = layered ? UnitPlacement.Sweep(ref map, def, center, ((float2)next + .5f) * map.CellSize).Allowed :
                    DomainMovement.CanCross(ref map, cell, next, id.Domain, id.Hover, id.IsAmphibious);
                if (pass) result.mask |= (byte)(1 << d);
            }
            return result;
        }

        // 从本格朝邻格采样。上坡与下坡的通行性和耗时可以不同。
        // 不能以默认朝向筛掉只容许横向驶入的格子。实际转弯仍由移动提交检查。
        static TraversalCell GroundEdges(ref MapBlueprintBlob map, in UnitDefinitionBlob def, int2 cell)
        {
            if (math.any(cell < 0 | cell >= map.Size)) return default;
            var center = ((float2)cell + .5f) * map.CellSize;
            var result = new TraversalCell { mask = 32 };
            for (int d = 0; d < 4; d++)
            {
                int2 next = cell + Direction(d);
                if (math.any(next < 0 | next >= map.Size)) continue;
                float2 p = ((float2)next + .5f) * map.CellSize;
                float heading = math.atan2(p.x - center.x, p.y - center.y);
                var pose = new UnitPose { Position = center, HeadingRadians = heading };
                if (DomainMovement.Sweep(ref map, def, pose, p, heading, true, out float ratio).Allowed)
                    result.AllowTimed(d, ratio);
            }
            if (!result.Allowed && UnitPlacement.At(ref map, def, center).Allowed) result.mask |= 16;
            return result;
        }
    }

    // Flight settings are common to this catalog. Layered profiles also depend
    // on body geometry, and low flight can depend on distance per tick.
    [InternalBufferCapacity(0)]
    public struct TraversalProfile : IBufferElementData
    {
        public int Offset;
        int surfaceOffset;
        public readonly int ForPose(UnitPose pose) => pose.Surfaced ? surfaceOffset : Offset;

        internal static void Attach(EntityManager manager, Entity match, ref MapBlueprintBlob map, ref UnitCatalogBlob catalog)
        {
            manager.AddBuffer<TraversalProfile>(match);
            var cells = manager.AddBuffer<TraversalCell>(match);
            var profiles = manager.GetBuffer<TraversalProfile>(match);
            var offsets = new Dictionary<(CombatDomain, bool, bool, HeightBand, float4, float, bool, bool, float4, float4), int>();
            for (int i = 0; i < catalog.Count; i++)
            {
                var def = catalog.GetByIndex(i);
                var id = def.Identity;
                float draft = UnitPlacement.Draft(id.UnitId);
                bool layered = id.Domain is CombatDomain.Submerged or CombatDomain.Air || draft > 0 ||
                    id.WalksOnSeabed || id.Domain == CombatDomain.SeaSurface && UnitPlacement.UsesShore(ref map, id);
                var dimensions = layered ? new float4(def.ChassisRadius, def.Space.BodyHeight,
                    def.Space.ClearanceAbove, def.Space.ClearanceBelow) : default;
                float4 ground = default, limits = default;
                if (MovementSupport.Applies(ref map, id))
                {
                    var g = new MovementSupport.Geometry(def);
                    limits = MovementSupport.Limits(id.UnitId);
                    ground = new float4(g.Nose, g.HalfTrack, g.Clearance, g.Travel);
                }
                else if (UnitPlacement.UsesShore(ref map, id) || DivePlacement.Applies(ref map, id))
                {
                    var shape = MovementFootprint.For(def);
                    ground = new float4(shape.Radius, shape.HalfLength, 0, 0);
                }
                var key = (id.Domain, id.Hover, id.IsAmphibious, layered ? def.Space.Band : default, dimensions,
                    def.Space.Band == HeightBand.LowAir ? def.Combat.MoveSpeed : draft,
                    id.NeedsDryLand, id.WalksOnSeabed, ground, limits);
                if (!offsets.TryGetValue(key, out int offset))
                {
                    offset = cells.Length;
                    offsets.Add(key, offset);
                    for (int z = 0; z < map.Size.y; z++)
                    for (int x = 0; x < map.Size.x; x++)
                        cells.Add(TraversalCell.Evaluate(ref map, def, new int2(x, z)));
                }
                var profile = new TraversalProfile { Offset = offset };
                if (DivePlacement.Applies(ref map, id))
                {
                    DivePlacement.Surface(ref def);
                    profile.surfaceOffset = cells.Length;
                    for (int z = 0; z < map.Size.y; z++)
                    for (int x = 0; x < map.Size.x; x++)
                        cells.Add(TraversalCell.Evaluate(ref map, def, new int2(x, z)));
                }
                profiles.Add(profile);
            }
        }
    }
}

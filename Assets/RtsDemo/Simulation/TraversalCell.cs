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
        public readonly bool Allowed => (mask & 16) != 0;
        public readonly bool CanCross(int direction) => (uint)direction < 4 && (mask & (1 << direction)) != 0;

        public static int2 Direction(int n) => n switch
        { 0 => new int2(1,0), 1 => new int2(0,1), 2 => new int2(-1,0), 3 => new int2(0,-1), _ => default };

        // A legal exit can lie on the deep side of a ramp whose center is too shallow.
        // These edges belong only to this pose and never enter the shared terrain graph.
        public static TraversalCell Departure(ref MapBlueprintBlob map, in UnitDefinitionBlob def, float2 position)
        {
            var cell = (int2)math.floor(position / map.CellSize);
            var result = new TraversalCell();
            for (int d = 0; d < 4; d++)
            {
                var next = ((float2)(cell + Direction(d)) + .5f) * map.CellSize;
                if (UnitPlacement.Sweep(ref map, def, position, next).Allowed)
                    result.mask |= (byte)(1 << d);
            }
            return result;
        }

        public static TraversalCell Evaluate(ref MapBlueprintBlob map, in UnitDefinitionBlob def, int2 cell)
        {
            var id = def.Identity;
            bool layered = id.Domain == CombatDomain.Submerged || UnitPlacement.Draft(id.UnitId) > 0 ||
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
    }

    // Flight settings are common to this catalog. Layered profiles also depend
    // on body geometry, and low flight can depend on distance per tick.
    [InternalBufferCapacity(0)]
    public struct TraversalProfile : IBufferElementData
    {
        public int Offset;

        internal static void Attach(EntityManager manager, Entity match, ref MapBlueprintBlob map, ref UnitCatalogBlob catalog)
        {
            manager.AddBuffer<TraversalProfile>(match);
            var cells = manager.AddBuffer<TraversalCell>(match);
            var profiles = manager.GetBuffer<TraversalProfile>(match);
            var offsets = new Dictionary<(CombatDomain, bool, bool, HeightBand, float4, float, bool, bool), int>();
            for (int i = 0; i < catalog.Count; i++)
            {
                var def = catalog.GetByIndex(i);
                var id = def.Identity;
                float draft = UnitPlacement.Draft(id.UnitId);
                bool layered = id.Domain is CombatDomain.Submerged or CombatDomain.Air || draft > 0 || id.WalksOnSeabed;
                var dimensions = layered ? new float4(def.ChassisRadius, def.Space.BodyHeight,
                    def.Space.ClearanceAbove, def.Space.ClearanceBelow) : default;
                var key = (id.Domain, id.Hover, id.IsAmphibious, layered ? def.Space.Band : default, dimensions,
                    def.Space.Band == HeightBand.LowAir ? def.Combat.MoveSpeed : draft,
                    id.NeedsDryLand, id.WalksOnSeabed);
                if (!offsets.TryGetValue(key, out int offset))
                {
                    offset = cells.Length;
                    offsets.Add(key, offset);
                    for (int z = 0; z < map.Size.y; z++)
                    for (int x = 0; x < map.Size.x; x++)
                        cells.Add(TraversalCell.Evaluate(ref map, def, new int2(x, z)));
                }
                profiles.Add(new TraversalProfile { Offset = offset });
            }
        }
    }
}

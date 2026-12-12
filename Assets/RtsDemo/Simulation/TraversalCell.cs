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

        public static TraversalCell Evaluate(ref MapBlueprintBlob map, in UnitDefinitionBlob def, int2 cell)
        {
            var id = def.Identity;
            bool dive = id.Domain == CombatDomain.Submerged;
            var center = ((float2)cell + .5f) * map.CellSize;
            bool allowed = dive ? UnitPlacement.At(ref map, def, center).Allowed :
                DomainMovement.CanOccupy(ref map, cell, id.Domain, id.Hover, id.IsAmphibious);
            if (!allowed) return default;
            var result = new TraversalCell { mask = 16 };
            for (int d = 0; d < 4; d++)
            {
                int2 next = cell + Direction(d);
                bool pass = dive ? UnitPlacement.Sweep(ref map, def, center, ((float2)next + .5f) * map.CellSize).Allowed :
                    DomainMovement.CanCross(ref map, cell, next, id.Domain, id.Hover, id.IsAmphibious);
                if (pass) result.mask |= (byte)(1 << d);
            }
            return result;
        }
    }

    // Catalog-indexed offsets into the match's TraversalCell buffer. Only submerged
    // traversal depends on dimensions. Other domains keep their original terrain rules.
    [InternalBufferCapacity(0)]
    public struct TraversalProfile : IBufferElementData
    {
        public int Offset;

        internal static void Attach(EntityManager manager, Entity match, ref MapBlueprintBlob map, ref UnitCatalogBlob catalog)
        {
            manager.AddBuffer<TraversalProfile>(match);
            var cells = manager.AddBuffer<TraversalCell>(match);
            var profiles = manager.GetBuffer<TraversalProfile>(match);
            var offsets = new Dictionary<(CombatDomain, bool, bool, HeightBand, float4), int>();
            for (int i = 0; i < catalog.Count; i++)
            {
                var def = catalog.GetByIndex(i);
                var id = def.Identity;
                bool dive = id.Domain == CombatDomain.Submerged;
                var dimensions = dive ? new float4(def.ChassisRadius, def.Space.BodyHeight,
                    def.Space.ClearanceAbove, def.Space.ClearanceBelow) : default;
                var key = (id.Domain, id.Hover, id.IsAmphibious, dive ? def.Space.Band : default, dimensions);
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

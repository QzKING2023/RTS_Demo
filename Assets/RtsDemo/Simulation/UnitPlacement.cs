using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum PlacementBlock : byte
    {
        None, OutsideMap, Terrain, Edge, FlightClearance,
        DiveDepth = 8, DiveSurface, DiveBed
    }

    // Geometry at the requested destination. Available gaps are measured outside the body,
    // before subtracting the required clearance. BlockedAt is meaningful only on rejection.
    public struct UnitSite
    {
        public float3 Center;
        public float Radius, TerrainY, AvailableBelow, AvailableAbove;
        public UnitSpace Space;
        public PlacementBlock Reason;
        public float2 BlockedAt;
        public readonly bool Allowed => Reason == PlacementBlock.None;
        public readonly float BottomY => Center.y - Space.HalfHeight;
        public readonly float TopY => Center.y + Space.HalfHeight;

        internal void Block(PlacementBlock reason, float2 point)
        {
            Reason = reason;
            BlockedAt = point;
        }
    }

    public static class UnitPlacement
    {
        // 从静水面量到龙骨。浮渡工程兵和水上建筑没有舰艇吃水。
        public static float Draft(ushort id) => id switch
        {
            114 => .4f, 117 => .6f, 142 => .8f,
            143 => .7f, 144 => 1, 119 => 1.1f,
            _ => 0
        };

        public static bool TryPlace(ref MapBlueprintBlob map, in UnitDefinitionBlob def, float2 position, out float elevation)
        {
            var site = At(ref map, def, position);
            elevation = site.Center.y;
            return site.Allowed;
        }

        public static UnitSite At(ref MapBlueprintBlob map, in UnitDefinitionBlob def, float2 position) =>
            def.Identity.Faction == Faction.Atlas && def.Identity.IsStructure && def.Identity.Domain != CombatDomain.Air
                ? BuildingGrid.Terrain(ref map, def, position)
                : Sweep(ref map, def, position, position);

        public static UnitSite Sweep(ref MapBlueprintBlob map, in UnitDefinitionBlob def, float2 from, float2 to)
        {
            var site = new UnitSite
            {
                Center = new float3(to.x, 0, to.y), Radius = def.ChassisRadius,
                Space = def.Space, AvailableAbove = float.PositiveInfinity
            };
            if (!MapQuery.TryGetSurfaceHeight(ref map, to, out site.TerrainY))
            {
                site.Block(PlacementBlock.OutsideMap, to);
                return site;
            }

            var id = def.Identity;
            if (id.Domain == CombatDomain.Air)
                FlightPlacement.Evaluate(ref map, def, from, to, ref site);
            else if (!id.WalksOnSeabed && (id.Domain == CombatDomain.Submerged ||
                id.Domain == CombatDomain.SeaSurface && Draft(id.UnitId) > 0))
                DivePlacement.Evaluate(ref map, def, from, to, Draft(id.UnitId), ref site);
            else
            {
                if (AtlasBuilding.IsEngineer(id.UnitId))
                    site.Space.Band = site.TerrainY < map.WaterY ? HeightBand.SeaSurface : HeightBand.Ground;
                float support = id.Hover || id.IsAmphibious || id.IsUniversalFactory
                    ? math.max(site.TerrainY, map.WaterY)
                    : id.Domain == CombatDomain.SeaSurface ? map.WaterY : site.TerrainY;
                site.Center.y = support + def.Space.HalfHeight;
                if (id.WalksOnSeabed)
                    site.Space.Band = site.TopY <= map.WaterY ? HeightBand.Shallow : HeightBand.Ground;
                site.Reason = DomainMovement.Check(ref map, from, to, site.Radius, id, out site.BlockedAt);
            }
            return site;
        }
    }
}

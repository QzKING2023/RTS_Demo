using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum PlacementBlock : byte
    {
        None, OutsideMap, Terrain, Edge, FlightClearance, GroundClearance,
        DiveDepth = 8, DiveSurface, DiveBed
    }

    // Geometry at the requested destination. Available gaps are measured outside the body,
    // before subtracting the required clearance. BlockedAt is meaningful only on rejection.
    public struct UnitSite
    {
        public float3 Center;
        public float HeadingRadians;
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
            if (!DivePlacement.Applies(ref map, def.Identity) && !UsesShore(ref map, def.Identity) &&
                !MovementSupport.Applies(ref map, def.Identity))
                return SweepDisk(ref map, def, from, to, def.ChassisRadius, false);
            float2 dir = to - from;
            if (math.any(dir != 0))
            {
                float heading = math.atan2(dir.x, dir.y);
                return DomainMovement.Sweep(ref map, def, new UnitPose { Position = from, HeadingRadians = heading },
                    to, heading);
            }

            // 未指定朝向的落位和可达性查询与流场共用四个正交方向。
            // 已知车身朝向的停驻、转身与移动仍由 DomainMovement.Sweep 检查实际姿态。
            var pose = new UnitPose { Position = from };
            var site = DomainMovement.Sweep(ref map, def, pose, to, 0);
            if (MovementFootprint.For(def).Pairs == 0 && !MovementSupport.Applies(ref map, def.Identity))
                return site;
            for (int d = 1; !site.Allowed && d < 4; d++)
            {
                pose.HeadingRadians = d * (math.PI * .5f);
                site = DomainMovement.Sweep(ref map, def, pose, to, pose.HeadingRadians);
            }
            return site;
        }

        internal static bool UsesShore(ref MapBlueprintBlob map, UnitIdentity id) =>
            DomainMovement.UsesFootprint(ref map, id) && !id.WalksOnSeabed && !id.IsUniversalFactory &&
            id.Domain is CombatDomain.Land or CombatDomain.SeaSurface;

        internal static UnitSite SweepDisk(ref MapBlueprintBlob map, in UnitDefinitionBlob def,
            float2 from, float2 to, float radius, bool oriented)
        {
            var site = new UnitSite
            {
                Center = new float3(to.x, 0, to.y), Radius = radius,
                Space = def.Space, AvailableAbove = float.PositiveInfinity
            };
            if (!MapQuery.TryGetSurfaceHeight(ref map, to, out site.TerrainY))
            {
                site.Block(PlacementBlock.OutsideMap, to);
                return site;
            }

            var id = def.Identity;
            if (UsesShore(ref map, id))
            {
                map.HeightField.TryHeight(to, out site.TerrainY);
                bool floating = id.Hover || id.IsAmphibious;
                bool vessel = !floating && id.Domain == CombatDomain.SeaSurface;
                float draft = vessel ? Draft(id.UnitId) : 0;
                float bottom = vessel ? map.WaterY - draft :
                    floating ? math.max(site.TerrainY, map.WaterY) : site.TerrainY;
                site.Center.y = bottom + def.Space.HalfHeight;
                if (AtlasBuilding.IsEngineer(id.UnitId))
                    site.Space.Band = site.TerrainY < map.WaterY ? HeightBand.SeaSurface : HeightBand.Ground;
                site.Reason = new ShoreSweep(from, to, radius).Check(ref map, id.Hover, id.IsAmphibious,
                    id.NeedsDryLand, vessel, draft + def.Space.ClearanceBelow, out site.BlockedAt, out float peak);
                if (vessel) site.AvailableBelow = bottom - peak;
            }
            else if (id.Domain == CombatDomain.Air)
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
                site.Reason = DomainMovement.Check(ref map, from, to, site.Radius, id, out site.BlockedAt, oriented);
            }
            return site;
        }
    }
}

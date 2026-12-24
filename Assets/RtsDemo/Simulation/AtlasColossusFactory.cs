using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public static class AtlasColossusFactory
    {
        public const ushort UnitId = 122;
        public const float BaseBuildPower = 20f;
        public const float ChassisRadius = 4f;

        public static bool CanProduce(ushort unitId) => unitId is 111 or 113 or 123 or 124 or 102 or 115 or 116;

        public static bool IsMobileFactory(in UnitIdentity id, bool isSite) =>
            id.Faction == Faction.Atlas && id.UnitId == UnitId && !id.IsStructure && !isSite;

        public static bool IsWading(ref MapBlueprintBlob map, in UnitDefinitionBlob def, in UnitPose pose) =>
            pose.BottomY(def.Space) < map.WaterY ||
            MapQuery.TryGetSurfaceHeight(ref map, pose.Position, out float ground) && ground < map.WaterY;

        // 产品还在出舱时，车体不能从干地驶入水中。与生产、换装共用判定。
        internal static bool StartsWading(ref MapBlueprintBlob map, in UnitDefinitionBlob def,
            in UnitPose before, in UnitPose after) =>
            !IsWading(ref map, def, before) && IsWading(ref map, def, after);

        static float2 Backward(in UnitPose pose) =>
            -new float2(math.sin(pose.HeadingRadians), math.cos(pose.HeadingRadians));

        public static float2 BayStart(in UnitPose colossusPose, float productRadius) =>
            colossusPose.Position + Backward(colossusPose) * (ChassisRadius - .5f * productRadius);

        public static float2 BayExit(in UnitPose colossusPose, float productRadius) =>
            colossusPose.Position + Backward(colossusPose) * (ChassisRadius + productRadius + .35f);

        public static bool CanStart(ref MapBlueprintBlob map, in UnitDefinitionBlob colossusDef,
            in UnitPose colossusPose, in UnitDefinitionBlob product) =>
            CheckRoute(ref map, colossusDef, colossusPose, product, default, 0, out _, out _);

        public static bool TryLaunch(ref MapBlueprintBlob map, in UnitDefinitionBlob colossusDef,
            in UnitPose colossusPose, uint colossusId, float2 rally, in UnitDefinitionBlob product,
            NativeList<AtlasFactoryExit.Obstacle> obstacles, out UnitPose pose, out float2 waypoint) =>
            CheckRoute(ref map, colossusDef, colossusPose, product, obstacles, colossusId, out pose, out waypoint);

        // 集结命令只在脱离后生效。开工和实际交付都按当前车尾朝向检查同一条路。
        static bool CheckRoute(ref MapBlueprintBlob map, in UnitDefinitionBlob def, in UnitPose host,
            in UnitDefinitionBlob product, NativeList<AtlasFactoryExit.Obstacle> obstacles, uint source,
            out UnitPose pose, out float2 waypoint)
        {
            pose = default;
            waypoint = BayExit(host, product.ChassisRadius);
            if (!CanProduce(product.Identity.UnitId) || IsWading(ref map, def, host)) return false;
            float2 start = BayStart(host, product.ChassisRadius);
            var site = UnitPlacement.At(ref map, product, start);
            if (!site.Allowed || site.TerrainY < map.WaterY) return false;
            var exit = UnitPlacement.Sweep(ref map, product, start, waypoint);
            if (!exit.Allowed || exit.TerrainY < map.WaterY) return false;
            float2 back = Backward(host);
            pose = new UnitPose
            {
                Position = start, Elevation = site.Center.y, HeadingRadians = math.atan2(back.x, back.y)
            };
            var mover = new UnitOccupancy(product, pose);
            int count = obstacles.IsCreated ? obstacles.Length : 0;
            for (int i = 0; i < count; i++)
            {
                var item = obstacles[i];
                if (item.Id == source) continue;
                if (mover.Conflicts(item.Body, map.CellSize) ||
                    mover.Sweep(ref map, waypoint, item.Body, out _)) return false;
            }

            // 出舱后至少还能直行或侧转一格。外侧临时停车不等于建筑封路。
            var outside = new UnitOccupancy(product, exit);
            float2 side = new float2(-back.y, back.x);
            for (int k = 0; k < 3; k++)
            {
                float2 end = waypoint + (k == 0 ? back : k == 1 ? side : -side) * map.CellSize;
                var route = UnitPlacement.Sweep(ref map, product, waypoint, end);
                if (!route.Allowed || route.TerrainY < map.WaterY) continue;
                bool blocked = false;
                for (int i = 0; i < count; i++)
                {
                    var item = obstacles[i];
                    if (item.Id == source || !item.IsStructure ||
                        !outside.Sweep(ref map, end, item.Body, out _)) continue;
                    blocked = true;
                    break;
                }
                if (!blocked) return true;
            }
            return false;
        }
    }
}

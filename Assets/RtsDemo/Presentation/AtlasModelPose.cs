using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using Unity.Transforms;

namespace RtsDemo.Presentation
{
    // 对齐模型的着地点、轴线或水线。只改本帧的绘制和选取矩阵，绝不改模拟占位。
    internal static class AtlasModelPose
    {
        public static void Align(ref LocalTransform frame, UnitAppearance model, in UnitIdentity identity,
            in UnitDefinitionBlob definition, in AtlasBuilding building, MapBlueprintSingleton map,
            float transportLanding = 0)
        {
            float bottom = frame.Position.y - definition.Space.HalfHeight;
            float size = frame.Scale / definition.ChassisRadius;
            bool water = identity.Domain == CombatDomain.SeaSurface;
            switch (model)
            {
                case AtlasVesselStudyAppearance ship:
                    // 舰艇以水线为基准，潜艇以艇身轴线为基准，不重置潜航深度。
                    float datum = water ? bottom + UnitPlacement.Draft(identity.UnitId) : frame.Position.y;
                    frame.Position.y = datum - ship.Datum * frame.Scale;
                    break;
                case AtlasAircraftStudyAppearance plane:
                    float airborne = frame.Position.y - plane.transform.InverseTransformPoint(plane.Center.position).y * frame.Scale;
                    if (transportLanding <= 0) frame.Position.y = airborne;
                    else
                    {
                        float surface = map.Blueprint.IsCreated &&
                            MapQuery.TryGetSurfaceHeight(ref map.Blueprint.Value, frame.Position.xz, out float ground)
                            ? ground : bottom;
                        frame.Position.y = math.lerp(airborne, surface + frame.Scale, math.saturate(transportLanding));
                    }
                    break;
                case AtlasMobileStudyAppearance vehicle:
                    frame.Scale = vehicle.StudyRadius * size;
                    frame.Position.y = bottom + frame.Scale * (water ? 1 - vehicle.Draft : 1);
                    break;
                case AtlasStructureAppearance structure:
                    AlignBuilding(ref frame, structure, identity, definition, building, map, bottom, size, water);
                    break;
                case AtlasVehicleAppearance:
                case AtlasColossusStudyAppearance:
                    frame.Position.y = bottom + frame.Scale;
                    break;
            }

            // 先按模型自身的轴心和比例对齐，再绕底部接触点倾斜。
            if (!identity.IsStructure && (identity.Domain == CombatDomain.Land || identity.WalksOnSeabed) &&
                map.Blueprint.IsCreated && map.Blueprint.Value.HeightField.IsCreated)
                frame.Position += (math.rotate(frame.Rotation, math.up()) - math.up()) * (frame.Position.y - bottom);
        }

        private static void AlignBuilding(ref LocalTransform frame, AtlasStructureAppearance structure,
            in UnitIdentity identity, in UnitDefinitionBlob definition, in AtlasBuilding building,
            MapBlueprintSingleton map, float bottom, float size, bool water)
        {
            // 一块地图格分三格建筑用地。浮台与原生水面设施分别按各自的水线定位。
            float radius = map.Blueprint.IsCreated ? structure.SiteCells * map.Blueprint.Value.CellSize / 6 :
                structure.StudyRadius;
            float rest = radius * size;
            float groundY = bottom + rest * (water ? 1 + AtlasBuildingStudy.WaterOffset(structure) : 1);
            if (building.IsDeployed)
            {
                frame.Scale = rest;
                frame.Position.y = groundY;
                if (map.Blueprint.IsCreated && map.Blueprint.Value.HeightField.IsCreated &&
                    structure.gameObject.scene.IsValid())
                    structure.FitSkirt(ref map.Blueprint.Value, frame.Position.xz, identity.UnitId, radius, water);
                return;
            }

            // 只对副本套用正式飞行尺寸。起降占地在仿真里整步切换，模型在准备时间内收放。
            var flight = definition;
            var air = building;
            air.FlightPhase = AtlasFlightPhase.Airborne;
            air.Apply(ref flight, identity);
            float scale = flight.ChassisRadius * size;
            if (building.IsAirborne)
            {
                frame.Scale = scale;
                return;
            }

            float ticks = AtlasBuilding.VerticalFlightTicks(identity);
            float remaining = math.saturate(building.FlightTicksRemaining / ticks);
            float lift = building.FlightPhase == AtlasFlightPhase.Landing ? remaining : 1 - remaining;
            float high = map.Blueprint.IsCreated
                ? UnitPlacement.At(ref map.Blueprint.Value, flight, frame.Position.xz).Center.y
                : bottom + flight.Flight.LowOffset;
            frame.Scale = math.lerp(rest, scale, math.smoothstep(0, .75f, lift));
            frame.Position.y = math.lerp(groundY, high, math.smoothstep(0, 1, lift));
        }
    }
}

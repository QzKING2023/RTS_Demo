using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasFactoryPolicy
    {
        internal static bool Deployed(DoctrineContext c, FriendlyUnit unit) =>
            unit.Seat == c.Seat.SeatIndex && !unit.IsSite && unit.Health > 0 &&
            unit.Definition.Identity.IsUniversalFactory &&
            c.Manager.GetComponentData<AtlasBuilding>(unit.Entity).IsDeployed;

        internal static bool WantsNavalModule(DoctrineContext c, int existingProducers) =>
            existingProducers > 0 && (c.AtlasProfile.SeededFactories
                ? c.AtlasProfile.FactoryRoll(existingProducers) >= .7f
                : c.AtlasProfile.SecondaryDomain == AtlasSecondaryDomain.NavalIfPossible);

        internal static bool TryFindCoastalFactorySite(DoctrineContext c, FriendlyUnit worker,
            UnitDefinitionBlob factoryDef, out float2 site, out int2 stance)
        {
            var origin = c.Cell(worker.Pose.Position);
            float size = c.Map.Value.CellSize;
            ushort id = factoryDef.Identity.UnitId;
            bool fallback = false;
            site = default;
            stance = default;
            for (int ring = 1; ring <= 28; ring++)
            for (int y = -ring; y <= ring; y++)
            for (int x = -ring; x <= ring; x++)
            {
                if (math.max(math.abs(x), math.abs(y)) != ring) continue;
                var cell = origin + new int2(x, y);
                if (math.any(cell < 0 | cell >= c.Map.Value.Size)) continue;
                // 舰艇只能从厂区内或紧贴厂边的水面下水，内陆格无需逐个试算出口。
                bool water = MapQuery.TryGetElevationTier(ref c.Map.Value, cell, out var tier) &&
                    tier <= ElevationTier.Shallows;
                for (int d = 0; d < 4 && !water; d++)
                    water = MapQuery.TryGetElevationTier(ref c.Map.Value, cell + TraversalCell.Direction(d), out tier) &&
                        tier <= ElevationTier.Shallows;
                if (!water) continue;
                var center = BuildingGrid.At(id, c.Center(cell), size).Center(size);
                if (!c.Free(factoryDef, center) || !HasNavalExit(c, id, center) ||
                    !DoctrinePlanning.TrafficScore(c, id, BuildingGrid.At(id, center, size), out bool narrow, out _) ||
                    narrow && fallback || !DoctrinePlanning.PreservesExits(c, factoryDef, center)) continue;
                if (DepositPlanning.CanWork(c, worker, factoryDef, center, worker.Pose.Position))
                {
                    site = center;
                    stance = origin;
                    if (!narrow) return true;
                    fallback = true;
                    continue;
                }
                for (int d = 0; d < 4; d++)
                {
                    var adjacent = cell + 2 * TraversalCell.Direction(d);
                    if (math.any(adjacent < 0 | adjacent >= c.Map.Value.Size)) continue;
                    var position = c.Center(adjacent);
                    if (!DepositPlanning.CanWork(c, worker, factoryDef, center, position) ||
                        !c.Free(worker.Definition, position, ignoreActor: worker.Id) ||
                        !c.Routes.CanReach(c, worker, adjacent)) continue;
                    site = center;
                    stance = adjacent;
                    if (!narrow) return true;
                    fallback = true;
                    break;
                }
            }
            return fallback;
        }

        internal static bool HasLandExit(DoctrineContext c, ushort factoryId, float2 site) =>
            CanLaunchAt(c, factoryId, site, 111);

        internal static bool HasAirExit(DoctrineContext c, ushort factoryId, float2 site) =>
            CanLaunchAt(c, factoryId, site, 105) && CanLaunchAt(c, factoryId, site, 128);

        internal static bool HasNavalExit(DoctrineContext c, ushort factoryId, float2 site) =>
            CanLaunchAt(c, factoryId, site, 114);

        internal static FactoryModuleKind SelectInitialModule(DoctrineContext c, ushort factoryId, float2 site,
            int existingProducers)
        {
            var profile = c.AtlasProfile;
            bool land = HasLandExit(c, factoryId, site);
            bool air = HasAirExit(c, factoryId, site);
            if (existingProducers == 0)
                return air && (!land || profile.AirOpening) ? FactoryModuleKind.Air : FactoryModuleKind.Land;

            if (profile.SeededFactories)
                return PickModule(profile.FactoryRoll(existingProducers), land, air, HasNavalExit(c, factoryId, site));

            // 固定对照档仍沿用原先的副厂规则。
            if (!air || profile.SecondaryDomain == AtlasSecondaryDomain.LandOnly) return FactoryModuleKind.Land;
            const FactoryModuleKind target = FactoryModuleKind.Air;

            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || !unit.Definition.Identity.IsUniversalFactory) continue;
                var building = c.Manager.GetComponentData<AtlasBuilding>(unit.Entity);
                if (unit.IsSite ? building.InitialModule == target :
                    building.IsDeployed && c.Factory(unit).ActiveModule == target) return FactoryModuleKind.Land;
            }
            foreach (var order in c.Manager.GetBuffer<WorkOrder>(c.Match, true))
                if (order.SeatIndex == c.Seat.SeatIndex && order.Kind == WorkKind.Construction &&
                    order.Status <= WorkStatus.Paused && order.InitialModule == target)
                    return FactoryModuleKind.Land;
            return target;
        }

        internal static FactoryModuleKind PickModule(float roll, bool land, bool air, bool naval)
        {
            if (!naval) return air && (!land || roll >= .5f) ? FactoryModuleKind.Air : FactoryModuleKind.Land;
            if (!land) return air && roll < .5f ? FactoryModuleKind.Air : FactoryModuleKind.Naval;
            if (!air) return roll < 4f / 7f ? FactoryModuleKind.Land : FactoryModuleKind.Naval;
            return roll < .4f ? FactoryModuleKind.Land :
                roll < .7f ? FactoryModuleKind.Air : FactoryModuleKind.Naval;
        }

        static bool CanLaunchAt(DoctrineContext c, ushort factoryId, float2 site, ushort productId) =>
            c.Catalog.Value.TryGetById(productId, out var product) &&
            AtlasFactoryExit.CanStart(ref c.Map.Value, factoryId, site, product);

        // 每局各席只缓存不可变的地形判定。实体占位、集结点和订单状态每轮重新读取。
        internal static bool CanLaunch(DoctrineContext c, FriendlyUnit line, UnitDefinitionBlob product)
        {
            var exits = c.Observation.Influence.FactoryExits;
            var key = (producer: line.Definition.Identity.UnitId, site: line.Pose.Position, product: product.Identity.UnitId);
            if (!exits.TryGetValue(key, out bool allowed))
                exits[key] = allowed = AtlasFactoryExit.CanStart(ref c.Map.Value, key.producer, key.site, product);
            return allowed;
        }
    }
}

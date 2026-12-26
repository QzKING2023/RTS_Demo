using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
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
            using var decision = DecisionProbe.Measure(DecisionModule.CoastalSite);
            var stats = decision.counter;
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
                stats?.Candidate();
                if (math.any(cell < 0 | cell >= c.Map.Value.Size)) { stats?.Reject(DecisionReject.Outside); continue; }
                // 舰艇只能从厂区内或紧贴厂边的水面下水，内陆格无需逐个试算出口。
                bool water = MapQuery.TryGetElevationTier(ref c.Map.Value, cell, out var tier) &&
                    tier <= ElevationTier.Shallows;
                for (int d = 0; d < 4 && !water; d++)
                    water = MapQuery.TryGetElevationTier(ref c.Map.Value, cell + TraversalCell.Direction(d), out tier) &&
                        tier <= ElevationTier.Shallows;
                if (!water) { stats?.Reject(DecisionReject.NoWater); continue; }
                var center = BuildingGrid.At(id, c.Center(cell), size).Center(size);
                if (!c.Free(factoryDef, center)) { stats?.Reject(DecisionReject.Blocked); continue; }
                if (!HasNavalExit(c, id, center)) { stats?.Reject(DecisionReject.Exit); continue; }
                if (!DoctrinePlanning.TrafficScore(c, id, BuildingGrid.At(id, center, size), out bool narrow, out _))
                {
                    stats?.Reject(DecisionReject.Traffic);
                    continue;
                }
                if (narrow && fallback) { stats?.Reject(DecisionReject.Rank); continue; }
                if (!DoctrinePlanning.PreservesExits(c, factoryDef, center)) { stats?.Reject(DecisionReject.Exit); continue; }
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

        internal static bool HasAlternativeExit(DoctrineContext c, ushort factoryId, float2 site) =>
            HasAirExit(c, factoryId, site) || c.Budget.Producers > 0 && HasNavalExit(c, factoryId, site);

        internal static FactoryModuleKind SelectInitialModule(DoctrineContext c, ushort factoryId, float2 site,
            int existingProducers)
        {
            var profile = c.AtlasProfile;
            bool land = HasLandExit(c, factoryId, site);
            bool air = HasAirExit(c, factoryId, site);
            if (c.Map.Value.HeightField.IsCreated && !land && existingProducers > 0 && !profile.SeededFactories)
                return air ? FactoryModuleKind.Air : HasNavalExit(c, factoryId, site)
                    ? FactoryModuleKind.Naval : FactoryModuleKind.None;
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
            CanLaunchAt(c, factoryId, site, product);

        internal static bool CanLaunchAt(DoctrineContext c, ushort factoryId, float2 site,
            UnitDefinitionBlob product, uint moving = 0)
        {
            if (!AtlasFactoryExit.CanStart(ref c.Map.Value, factoryId, site, product)) return false;
            return !c.Map.Value.HeightField.IsCreated || KnownExit(c, factoryId, site, product, moving);
        }

        // 新址和迁址也把母厂本身放进快照，让仿真按同席、正交相连的建筑重算穿行权。
        // 不从世界补查障碍。移动单位交付时才可能挡住出口，不作为永久封路依据。
        static bool KnownExit(DoctrineContext c, ushort factoryId, float2 site,
            UnitDefinitionBlob product, uint moving)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.KnownExit);
            if (!c.Catalog.Value.TryGetById(factoryId, out var factory)) return false;
            var placement = UnitPlacement.At(ref c.Map.Value, factory, site);
            if (!placement.Allowed) return false;
            using var buildings = new NativeList<AtlasFactoryExit.Obstacle>(c.KnownBuildings.Count + 1, Allocator.Temp);
            foreach (var item in c.KnownBuildings)
            {
                if (moving != 0 && item.Id == moving) continue;
                var obstacle = item;
                // 只在本次离厂查询中排除未完工建筑的穿行权。选址仍按真实席位保护在建母厂。
                if (obstacle.Id == 0 || c.UnfinishedBuildings.Contains(obstacle.Id))
                    obstacle.Seat = byte.MaxValue;
                buildings.Add(obstacle);
            }
            buildings.Add(new AtlasFactoryExit.Obstacle(moving, c.Seat.SeatIndex, factory,
                new UnitOccupancy(factory, placement).Pose, c.Map.Value.CellSize));
            return AtlasFactoryExit.HasBuildingExit(ref c.Map.Value, buildings, buildings.Length - 1, product);
        }

        // 每局各席只缓存不可变的地形判定。实体占位、集结点和订单状态每轮重新读取。
        internal static bool CanLaunch(DoctrineContext c, FriendlyUnit line, UnitDefinitionBlob product)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.CanLaunch);
            var exits = c.Observation.Influence.FactoryExits;
            var key = (producer: line.Definition.Identity.UnitId, site: line.Pose.Position, product: product.Identity.UnitId);
            if (!exits.TryGetValue(key, out bool allowed))
                exits[key] = allowed = AtlasFactoryExit.CanStart(ref c.Map.Value, key.producer, key.site, product);
            return allowed && (!c.Map.Value.HeightField.IsCreated ||
                KnownExit(c, key.producer, key.site, product, line.Id));
        }
    }
}

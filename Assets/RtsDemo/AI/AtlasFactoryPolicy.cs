using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasFactoryPolicy
    {
        internal static bool HasLandExit(DoctrineContext c, ushort factoryId, float2 site) =>
            CanLaunchAt(c, factoryId, site, 111);

        internal static bool HasAirExit(DoctrineContext c, ushort factoryId, float2 site) =>
            CanLaunchAt(c, factoryId, site, 105);

        internal static bool HasNavalExit(DoctrineContext c, ushort factoryId, float2 site) =>
            CanLaunchAt(c, factoryId, site, 114);

        internal static FactoryModuleKind SelectInitialModule(DoctrineContext c, ushort factoryId, float2 site,
            int existingProducers)
        {
            if (existingProducers == 0)
            {
                if (HasLandExit(c, factoryId, site)) return FactoryModuleKind.Land;
                if (HasAirExit(c, factoryId, site)) return FactoryModuleKind.Air;
                return HasNavalExit(c, factoryId, site) ? FactoryModuleKind.Naval : FactoryModuleKind.Land;
            }

            var profile = c.AtlasProfile;
            if (existingProducers < profile.SecondaryDomainFactoryIndex ||
                profile.SecondaryDomain == AtlasSecondaryDomain.LandOnly) return FactoryModuleKind.Land;
            var target = profile.SecondaryDomain == AtlasSecondaryDomain.NavalIfPossible && HasNavalExit(c, factoryId, site)
                ? FactoryModuleKind.Naval : HasAirExit(c, factoryId, site) ? FactoryModuleKind.Air : FactoryModuleKind.Land;
            if (target == FactoryModuleKind.Land) return target;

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

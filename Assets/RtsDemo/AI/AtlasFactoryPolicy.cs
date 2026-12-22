using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasFactoryPolicy
    {
        // 厂址和初始挂件都按 T1 轻型坦克（111）能否驶出厂区判断。
        internal static bool HasLandExit(DoctrineContext c, ushort factoryId, float2 site) =>
            CanLaunchAt(c, factoryId, site, 111);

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

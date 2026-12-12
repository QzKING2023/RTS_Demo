using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class BurstMapQueryTests
    {
        [Test]
        public void WorldSingletonSupportsNativeBurstQueries()
        {
            using var world = new World("Map query test");
            var blueprint = new MapBlueprint(new int2(2, 1), 1, new MapElevations(-3, 1, 3, 4, 10), MapSymmetry.MirrorZ,
                new[] { new MapCell(ElevationTier.Plains, RampDirection.PositiveX), new MapCell(ElevationTier.Plateau) },
                System.Array.Empty<int2>());
            using var blob = MapBlueprintBlob.Create(blueprint, Allocator.Persistent);
            using var result = new NativeArray<int>(4, Allocator.TempJob);
            var manager = world.EntityManager;
            var entity = manager.CreateEntity(typeof(MapBlueprintSingleton));
            manager.SetComponentData(entity, new MapBlueprintSingleton { Blueprint = blob });
            using var query = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            new QueryJob { Blueprint = query.GetSingleton<MapBlueprintSingleton>().Blueprint, Result = result }
                .Schedule().Complete();
            Assert.That(result.ToArray(), Is.EqualTo(new[] { 3, 1, 1, math.asint(7f) }));
            manager.DestroyEntity(entity);
        }

        [BurstCompile(CompileSynchronously = true)]
        private struct QueryJob : IJob
        {
            [ReadOnly] public BlobAssetReference<MapBlueprintBlob> Blueprint;
            public NativeArray<int> Result;

            public void Execute()
            {
                ref var map = ref Blueprint.Value;
                MapQuery.TryGetElevationTier(ref map, new int2(1, 0), out var tier);
                Result[0] = (int)tier;
                Result[1] = MapQuery.CanTraverse(ref map, new int2(0, 0), new int2(1, 0)) ? 1 : 0;
                int compiled = 1;
                MarkManaged(ref compiled);
                Result[2] = compiled;
                MapQuery.TryGetSurfaceHeight(ref map, new float2(.5f), out var y);
                Result[3] = math.asint(y);
            }

            [BurstDiscard]
            private static void MarkManaged(ref int compiled) => compiled = 0;
        }
    }
}

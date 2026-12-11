using RtsDemo.Map;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Presentation
{
    [ExecuteAlways]
    [RequireComponent(typeof(BattlefieldRenderer))]
    public sealed class SpectatorBootstrap : MonoBehaviour
    {
        [SerializeField] private Vector2Int size = new(34, 26);
        [SerializeField] private uint seed = 42;
        [SerializeField] private MapSymmetry symmetry = MapSymmetry.Rotational180;

        private World world;
        private Entity mapEntity;
        private BlobAssetReference<MapBlueprintBlob> blob;

        public MapBlueprint BuildPreview()
        {
            var map = SymmetricMapGenerator.Generate(new int2(size.x, size.y), seed, symmetry);
            GetComponent<BattlefieldRenderer>().Build(map);
            return map;
        }

        private void OnEnable()
        {
            var map = BuildPreview();
            if (!Application.IsPlaying(gameObject))
                return;
            world = World.DefaultGameObjectInjectionWorld;
            var manager = world.EntityManager;
            blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            mapEntity = manager.CreateEntity(typeof(MapBlueprintSingleton));
            manager.SetComponentData(mapEntity, new MapBlueprintSingleton { Blueprint = blob });
        }

        private void OnDisable()
        {
            if (!blob.IsCreated)
                return;
            if (world != null && world.IsCreated)
            {
                var manager = world.EntityManager;
                manager.CompleteAllTrackedJobs();
                if (manager.Exists(mapEntity))
                    manager.DestroyEntity(mapEntity);
            }
            blob.Dispose();
            blob = default;
            mapEntity = Entity.Null;
            world = null;
        }
    }
}

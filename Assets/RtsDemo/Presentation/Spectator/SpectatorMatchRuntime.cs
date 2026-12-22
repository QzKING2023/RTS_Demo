using System;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Presentation
{
    // 一个观战世界只运行一局。地图蓝图只读，席位数组则必须与草稿和事件订阅者隔离。
    public sealed class SpectatorMatchRuntime : IDisposable
    {
        private readonly World world;
        private readonly UnitCatalogAsset authored;
        private MatchLaunchConfig initial;
        private Entity match, mapEntity, catalogEntity;
        private BlobAssetReference<MapBlueprintBlob> mapBlob;
        private BlobAssetReference<UnitCatalogBlob> catalogBlob;

        public Entity Match => match;
        public MatchLaunchConfig CurrentConfig => initial?.Clone();
        internal MapBlueprint Map { get; private set; }
        internal Entity MapEntity => mapEntity;
        internal BlobAssetReference<MapBlueprintBlob> MapBlob => mapBlob;
        internal BlobAssetReference<UnitCatalogBlob> CatalogBlob => catalogBlob;
        internal event Action Releasing;

        public SpectatorMatchRuntime(World world, UnitCatalogAsset authored = null)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.authored = authored;
        }

        public void Launch(MatchLaunchConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (!config.Validate(out string error)) throw new ArgumentException(error, nameof(config));
            Launch(config, config.BuildMap(), null);
        }

        internal void Launch(MatchLaunchConfig config, MapBlueprint map, MatchSetup setup)
        {
            var snapshot = config?.Clone();
            ReleaseMatch();
            Map = map;
            initial = snapshot;
            try
            {
                var manager = world.EntityManager;
                InstallMap(manager, map, ref mapBlob, ref mapEntity);
                InstallCatalog(manager, authored, ref catalogBlob, ref catalogEntity);
                if (initial == null) return;
                setup ??= initial.BuildMatchSetup(map, catalogBlob);
                Start(manager, setup, initial, ref match);
                SimulationStepTimingUtility.ResetPeak(manager, match);
            }
            catch
            {
                ReleaseMatch();
                throw;
            }
        }

        public bool TryRematch(Entity reviewed)
        {
            if (reviewed != match || match == Entity.Null || !world.IsCreated ||
                !world.EntityManager.HasComponent<MatchState>(match)) return false;
            var state = world.EntityManager.GetComponentData<MatchState>(match);
            if (!state.Finished || state.WinningTeam is not (0 or 1)) return false;

            // 只重用开局选项和原始地图。临时布阵、后续命令和战果均不参与新局。
            Launch(initial, Map, null);
            return true;
        }

        public void Dispose() => ReleaseMatch();

        private void ReleaseMatch()
        {
            if (Map == null) return;
            if (world.IsCreated) world.EntityManager.CompleteAllTrackedJobs();
            Releasing?.Invoke();
            if (world.IsCreated)
            {
                var manager = world.EntityManager;
                using var query = manager.CreateEntityQuery(new EntityQueryDesc
                {
                    Any = new[] { ComponentType.ReadOnly<SimId>(), ComponentType.ReadOnly<UnitLayerLinks>(),
                        ComponentType.ReadOnly<Wreckage>() },
                    Options = EntityQueryOptions.IncludeDisabledEntities | EntityQueryOptions.IncludePrefab
                });
                using var entities = query.ToEntityArray(Allocator.Temp);
                foreach (var entity in entities)
                {
                    EconomyVisualMeshLibrary.Detach(manager, entity);
                    UnitPresentationSpawner.DestroyUnit(manager, entity);
                }
                if (match != Entity.Null && manager.Exists(match)) manager.DestroyEntity(match);
                if (catalogEntity != Entity.Null && manager.Exists(catalogEntity)) manager.DestroyEntity(catalogEntity);
                if (mapEntity != Entity.Null && manager.Exists(mapEntity)) manager.DestroyEntity(mapEntity);
                SimulationStepTimingUtility.ResetPeak(manager, Entity.Null);
            }
            if (catalogBlob.IsCreated) catalogBlob.Dispose();
            if (mapBlob.IsCreated) mapBlob.Dispose();
            mapBlob = default;
            catalogBlob = default;
            match = mapEntity = catalogEntity = Entity.Null;
            initial = null;
            Map = null;
        }

        internal static void InstallMap(EntityManager manager, MapBlueprint map,
            ref BlobAssetReference<MapBlueprintBlob> blob, ref Entity entity)
        {
            blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            entity = manager.CreateEntity(typeof(MapBlueprintSingleton));
            manager.SetComponentData(entity, new MapBlueprintSingleton { Blueprint = blob });
        }

        internal static void InstallCatalog(EntityManager manager, UnitCatalogAsset authored,
            ref BlobAssetReference<UnitCatalogBlob> blob, ref Entity entity)
        {
            var source = authored != null ? authored : UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                blob = UnitCatalogBlob.Create(source, Allocator.Persistent);
            }
            finally
            {
                if (authored == null)
                {
                    foreach (var definition in source.Definitions) Release(definition);
                    Release(source);
                }
            }

            entity = manager.CreateEntity(typeof(UnitCatalogSingleton));
            manager.SetComponentData(entity, new UnitCatalogSingleton { Catalog = blob });
        }

        internal static void Start(EntityManager manager, MatchSetup setup, MatchLaunchConfig config, ref Entity match)
        {
            match = MatchSpawner.Start(manager, setup);
            if (config.Scenario != null && config.Scenario.Apply(manager, match)) return;
            StrategicAi.Attach(manager, match, config.Seed, config.GetAiControlledSeatIndices());
            if (config.Scenario == null)
            {
                manager.AddComponentData(match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
                manager.AddComponentData(match, new AtlasProfilePolicy
                {
                    DefaultMode = config.AtlasProfileMode, SeatModeOverrides = config.SeatProfileOverrides
                });
            }
        }

        private static void Release(Object asset)
        {
            if (asset == null) return;
            if (Application.isPlaying) Object.Destroy(asset);
            else Object.DestroyImmediate(asset);
        }
    }
}

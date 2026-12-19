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
    internal static class SpectatorMatchRuntime
    {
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
            UnitCatalogAsset owned = null;
            UnitCatalogAsset augmented = null;
            UnitDefinitionAsset[] generated = null;
            int firstGenerated = 0;
            try
            {
                if (authored == null)
                {
                    owned = UnitRosterFactory.CreateDefaultCatalog();
                    blob = UnitCatalogBlob.Create(owned, Allocator.Persistent);
                }
                else
                {
                    augmented = ScriptableObject.CreateInstance<UnitCatalogAsset>();
                    firstGenerated = authored.Definitions.Length;
                    generated = UnitRosterFactory.WithEconomyDefinitions(authored.Definitions);
                    augmented.Definitions = generated;
                    blob = UnitCatalogBlob.Create(augmented, Allocator.Persistent);
                }
            }
            finally
            {
                if (generated != null)
                    for (int i = firstGenerated; i < generated.Length; i++) Release(generated[i]);
                if (owned != null)
                    foreach (var definition in owned.Definitions) Release(definition);
                Release(augmented);
                Release(owned);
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
                manager.AddComponentData(match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
        }

        private static void Release(Object asset)
        {
            if (asset == null) return;
            if (Application.isPlaying) Object.Destroy(asset);
            else Object.DestroyImmediate(asset);
        }
    }
}

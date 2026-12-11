using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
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
        public const string UnitShaderName = "RtsDemo/UnitDotsUnlit";

        [SerializeField] private Vector2Int size = new(34, 26);
        [SerializeField] private uint seed = 42;
        [SerializeField] private MapSymmetry symmetry = MapSymmetry.Rotational180;
        [SerializeField] private Material unitMaterial;
        [SerializeField] private UnitCatalogAsset unitCatalog;

        private World world;
        private Entity mapEntity;
        private BlobAssetReference<MapBlueprintBlob> blob;
        private Entity catalogEntity;
        private BlobAssetReference<UnitCatalogBlob> catalogBlob;
        private UnitMeshLibrary meshLibrary;
        private Material fallbackMaterial;
        private StrategicZoomController zoomController;
        private readonly List<Entity> showcaseUnits = new();

        public void SetUnitAssets(Material material, UnitCatalogAsset catalog)
        {
            unitMaterial = material;
            unitCatalog = catalog;
        }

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
            try
            {
                var manager = world.EntityManager;
                blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
                mapEntity = manager.CreateEntity(typeof(MapBlueprintSingleton));
                manager.SetComponentData(mapEntity, new MapBlueprintSingleton { Blueprint = blob });

                catalogBlob = CreateUnitCatalog();
                catalogEntity = manager.CreateEntity(typeof(UnitCatalogSingleton));
                manager.SetComponentData(catalogEntity, new UnitCatalogSingleton { Catalog = catalogBlob });
                meshLibrary = new UnitMeshLibrary(GetUnitMaterial());

                var camera = Camera.main;
                if (camera != null)
                {
                    if (!camera.TryGetComponent(out zoomController))
                        zoomController = camera.gameObject.AddComponent<StrategicZoomController>();
                    ConfigureCameraBounds(zoomController, map);
                    zoomController.enabled = true;
                }
                SpawnShowcase(manager, map);
            }
            catch
            {
                ReleaseRuntime();
                throw;
            }
        }

        public void ConfigureCameraBounds(StrategicZoomController controller, MapBlueprint map)
        {
            float unitHeight = 3f;
            if (unitCatalog != null)
            {
                foreach (var definition in unitCatalog.Definitions)
                {
                    if (definition == null)
                        continue;
                    float radius = definition.Chassis.ChassisRadius;
                    float altitude = definition.Domain == CombatDomain.Air ? 2f * radius : 0f;
                    float turretHeight = definition.Turret.HasTurret
                        ? Mathf.Max(0, definition.Turret.TurretOffset.y) * radius : 0f;
                    unitHeight = Mathf.Max(unitHeight, altitude + turretHeight + .16f * radius + .06f);
                }
            }

            float terrainHeight = Mathf.Max(map.WaterY, (int)ElevationTier.Plateau * map.TierHeight);
            controller.SetZoom(StrategicZoomMath.MinZoom);
            controller.ConfigureBounds(map.Size.x * map.CellSize, map.Size.y * map.CellSize,
                terrainHeight + unitHeight, world);
        }

        private BlobAssetReference<UnitCatalogBlob> CreateUnitCatalog()
        {
            if (unitCatalog != null)
                return UnitCatalogBlob.Create(unitCatalog, Allocator.Persistent);

            var fallbackCatalog = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                return UnitCatalogBlob.Create(fallbackCatalog, Allocator.Persistent);
            }
            finally
            {
                foreach (var definition in fallbackCatalog.Definitions)
                    Destroy(definition);
                Destroy(fallbackCatalog);
            }
        }

        private Material GetUnitMaterial()
        {
            if (unitMaterial != null)
                return unitMaterial;
            var shader = Shader.Find(UnitShaderName);
            if (shader == null)
                throw new InvalidOperationException($"Missing shader {UnitShaderName}.");
            fallbackMaterial = new Material(shader);
            return fallbackMaterial;
        }

        private void SpawnShowcase(EntityManager manager, MapBlueprint map)
        {
            ref var catalog = ref catalogBlob.Value;
            var occupied = new HashSet<int2>();
            for (int i = 0; i < catalog.Count; i++)
            {
                var identity = catalog.GetByIndex(i).Identity;
                var target = (float2)map.Size * new float2(.24f + .13f * (i % 5), .24f + .26f * (int)identity.Faction);
                bool naval = identity.Domain == CombatDomain.SeaSurface || identity.Domain == CombatDomain.Submerged;
                var cell = FindShowcaseCell(map, target, occupied, naval);
                occupied.Add(cell);
                float2 position = ((float2)cell + .5f) * map.CellSize;
                float terrainHeight = MapQuery.SurfaceHeight(map[cell], new float2(.5f), map.TierHeight);
                var pose = new UnitPose
                {
                    Position = position,
                    Elevation = naval ? math.max(map.WaterY, terrainHeight) : terrainHeight,
                    HeadingRadians = math.radians((i * 53f + 20f) % 360f)
                };
                float turretYaw = math.radians((i * 137f + 85f) % 360f);
                showcaseUnits.Add(UnitPresentationSpawner.SpawnUnit(manager, ref catalog, identity.UnitId,
                    (byte)(i % 8), pose, turretYaw, meshLibrary));
            }
        }

        private static int2 FindShowcaseCell(MapBlueprint map, float2 target, HashSet<int2> occupied, bool naval)
        {
            int2 best = (int2)target;
            float bestScore = float.PositiveInfinity;
            for (int z = 0; z < map.Size.y; z++)
            for (int x = 0; x < map.Size.x; x++)
            {
                var cell = new int2(x, z);
                if (occupied.Contains(cell))
                    continue;
                var data = map[cell];
                bool water = MapQuery.SurfaceHeight(data, new float2(.5f), map.TierHeight) < map.WaterY;
                float score = math.distancesq((float2)cell + .5f, target);
                if (water != naval || data.Ramp != RampDirection.None)
                    score += math.lengthsq((float2)map.Size);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = cell;
                }
            }
            return best;
        }

        private void OnDisable() => ReleaseRuntime();

        private void ReleaseRuntime()
        {
            if (zoomController != null)
                zoomController.enabled = false;
            if (world != null && world.IsCreated)
            {
                var manager = world.EntityManager;
                manager.CompleteAllTrackedJobs();
                foreach (var unit in showcaseUnits)
                    UnitPresentationSpawner.DestroyUnit(manager, unit);
                if (catalogEntity != Entity.Null && manager.Exists(catalogEntity))
                    manager.DestroyEntity(catalogEntity);
                if (mapEntity != Entity.Null && manager.Exists(mapEntity))
                    manager.DestroyEntity(mapEntity);
            }
            showcaseUnits.Clear();
            if (catalogBlob.IsCreated)
                catalogBlob.Dispose();
            if (blob.IsCreated)
                blob.Dispose();
            meshLibrary?.Dispose();
            if (fallbackMaterial != null)
                Destroy(fallbackMaterial);

            zoomController = null;
            catalogEntity = Entity.Null;
            catalogBlob = default;
            meshLibrary = null;
            fallbackMaterial = null;
            blob = default;
            mapEntity = Entity.Null;
            world = null;
        }
    }
}

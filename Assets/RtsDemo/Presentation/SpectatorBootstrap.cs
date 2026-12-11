using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Transforms;
using Unity.Rendering;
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

        [SerializeField] private bool playAssassination;
        [SerializeField, Range(1,4)] private int seatsPerTeam = 1;
        [SerializeField] private MatchSetup matchSetup;
        private Entity match;
        private EntityQuery unrenderedWrecks, unrenderedUnits;
        private World world;
        private Entity mapEntity;
        private BlobAssetReference<MapBlueprintBlob> blob;
        private Entity catalogEntity;
        private BlobAssetReference<UnitCatalogBlob> catalogBlob;
        private UnitMeshLibrary meshLibrary;
        private EconomyVisualMeshLibrary economyMeshes;
        private Material fallbackMaterial;
        private StrategicZoomController zoomController;
        private bool hasRenderQueries;

        public World ActiveWorld => world;
        public Entity ActiveMatch => match;
        public MatchLaunchConfig CurrentConfig { get; private set; }
        public SpectatorPlaybackState PlaybackState { get; } = new();
        public event Action<MatchLaunchConfig, Entity> MatchStarted;

        public void SetDefaultMatchMode(bool playMatch, int defaultSeatsPerTeam = 4)
        {
            playAssassination = playMatch;
            seatsPerTeam = Mathf.Clamp(defaultSeatsPerTeam, 1, 4);
        }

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
            if (!Application.IsPlaying(gameObject))
            {
                BuildPreview();
                return;
            }

            if (playAssassination)
            {
                var config = MatchLaunchConfig.CreateDefault(seatsPerTeam, seed: seed);
                if (matchSetup?.Seats == null || matchSetup.Seats.Length == 0)
                {
                    LaunchMatch(config);
                    return;
                }

                var setup = new MatchSetup { Seats = (SeatSetup[])matchSetup.Seats.Clone() };
                config.SetSeatsPerTeam(setup.Seats.Length / 2);
                for (int i = 0; i < config.Seats.Length; i++)
                    config.Seats[i].Enabled = false;
                for (int i = 0; i < setup.Seats.Length; i++)
                {
                    ref var seat = ref setup.Seats[i];
                    if (!seat.OverrideTeam) seat.TeamIndex = Palette.TeamForSeat(seat.SeatIndex);
                    seat.OverrideTeam = true;
                    config.Seats[seat.SeatIndex] = new SeatLaunchSpec
                    {
                        SeatIndex = seat.SeatIndex, TeamIndex = seat.TeamIndex, Faction = seat.Faction, Enabled = true
                    };
                }
                if (!config.Validate(out string error)) throw new ArgumentException(error, nameof(matchSetup));
                LaunchRuntime(config, SymmetricMapGenerator.Generate(new int2(size.x, size.y), seed, symmetry), setup);
                return;
            }

            LaunchRuntime(null, SymmetricMapGenerator.Generate(new int2(size.x, size.y), seed, symmetry), null);
        }

        public void LaunchMatch(MatchLaunchConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled)
                throw new InvalidOperationException("Match launch requires an active Play Mode bootstrap.");

            config = config.Clone();
            if (!config.Validate(out string error)) throw new ArgumentException(error, nameof(config));
            var map = config.BuildMap();
            LaunchRuntime(config, map, config.BuildMatchSetup(map));
        }

        private void LaunchRuntime(MatchLaunchConfig config, MapBlueprint map, MatchSetup setup)
        {
            var runtimeWorld = World.DefaultGameObjectInjectionWorld;
            if (runtimeWorld == null || !runtimeWorld.IsCreated)
                throw new InvalidOperationException("The default ECS world is unavailable.");

            ReleaseRuntime();
            world = runtimeWorld;
            bool initialized = false;
            try
            {
                GetComponent<BattlefieldRenderer>().Build(map);
                var manager = world.EntityManager;
                blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
                mapEntity = manager.CreateEntity(typeof(MapBlueprintSingleton));
                manager.SetComponentData(mapEntity, new MapBlueprintSingleton { Blueprint = blob });
                manager.AddComponent<IntelObserverSingleton>(mapEntity);
                PlaybackState.ApplyObserverIntel(manager);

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

                if (setup != null)
                {
                    StartMatch(manager, setup, config);
                    PlaybackState.ApplyTimeScale();
                    CurrentConfig = config;
                }
                else SpawnShowcase(manager, map);
                initialized = true;
            }
            finally
            {
                if (!initialized) ReleaseRuntime();
            }

            if (setup != null)
                MatchStarted?.Invoke(config, match);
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
            var authored = unitCatalog != null ? unitCatalog : UnitRosterFactory.CreateDefaultCatalog();
            var runtimeCatalog = ScriptableObject.CreateInstance<UnitCatalogAsset>();
            int ownedStart = unitCatalog != null ? authored.Definitions.Length : 0;
            try
            {
                runtimeCatalog.Definitions = UnitRosterFactory.WithEconomyDefinitions(authored.Definitions);
                return UnitCatalogBlob.Create(runtimeCatalog, Allocator.Persistent);
            }
            finally
            {
                var definitions = runtimeCatalog.Definitions ?? authored.Definitions;
                for (int i = ownedStart; i < definitions.Length; i++)
                    Destroy(definitions[i]);
                Destroy(runtimeCatalog);
                if (unitCatalog == null) Destroy(authored);
            }
        }

        private Material GetUnitMaterial()
        {
            if (unitMaterial != null)
                return unitMaterial;
            if (fallbackMaterial != null)
                return fallbackMaterial;
            var shader = Shader.Find(UnitShaderName);
            if (shader == null)
                throw new InvalidOperationException($"Missing shader {UnitShaderName}.");
            fallbackMaterial = new Material(shader);
            return fallbackMaterial;
        }

        private void StartMatch(EntityManager manager, MatchSetup setup, MatchLaunchConfig config)
        {
            match = MatchSpawner.Start(manager, setup);
            RtsDemo.AI.StrategicAi.Attach(manager, match, config.Seed, config.GetAiControlledSeatIndices());
            SimulationStepTimingUtility.ResetPeak(manager, match);
            unrenderedWrecks = manager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Wreckage>() },
                None = new[] { ComponentType.ReadOnly<LocalTransform>() }
            });
            unrenderedUnits = manager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<SimId>(), ComponentType.ReadOnly<Health>() },
                None = new[] { ComponentType.ReadOnly<UnitLayerLinks>() }
            });
            hasRenderQueries = true;
            economyMeshes = new EconomyVisualMeshLibrary(GetUnitMaterial());
            var camera = Camera.main;
            world.GetOrCreateSystemManaged<LatticeOverlaySystem>().Bind(match,new LatticeOverlayRenderer { Library = economyMeshes, Camera = camera });
            world.GetOrCreateSystemManaged<AmalgamOverlaySystem>().Bind(match,economyMeshes,camera);
            AttachNewUnits(manager);
        }

        private void AttachNewUnits(EntityManager manager)
        {
            if (unrenderedUnits.IsEmptyIgnoreFilter) return;
            using var units = unrenderedUnits.ToEntityArray(Allocator.Temp);
            foreach (var unit in units)
            {
                var identity = manager.GetComponentData<UnitIdentity>(unit);
                UnitPresentationSpawner.Attach(manager, unit, catalogBlob.Value.GetByIndex(identity.CatalogIndex), meshLibrary);
                economyMeshes.Attach(manager, unit, identity);
            }
        }

        private void LateUpdate()
        {
            if (match == Entity.Null || world == null || !world.IsCreated) return;
            var manager = world.EntityManager;
            AttachNewUnits(manager);
            if (unrenderedWrecks.IsEmptyIgnoreFilter) return;
            using var wrecks = unrenderedWrecks.ToEntityArray(Allocator.Temp);
            foreach (var wreck in wrecks)
            {
                var pose = manager.GetComponentData<UnitPose>(wreck);
                var id = manager.GetComponentData<UnitIdentity>(wreck);
                var transform = LocalTransform.FromPositionRotationScale(new float3(pose.Position.x,pose.Elevation+.02f,pose.Position.y),
                    quaternion.RotateY(pose.HeadingRadians),catalogBlob.Value.GetByIndex(id.CatalogIndex).ChassisRadius);
                manager.AddComponentData(wreck,transform);
                RenderMeshUtility.AddComponents(wreck,manager,new RenderMeshDescription(UnityEngine.Rendering.ShadowCastingMode.Off),meshLibrary.RenderMeshes,
                    UnitMeshLibrary.GetMaterialMeshInfo(UnitMeshLibrary.GetChassisIndex(id)));
                var tint = Palette.GetColor(PaletteToken.WreckageNeutral);
                manager.AddComponentData(wreck,new UnitSeatColor { Value = new float4(tint.r,tint.g,tint.b,1) });
                manager.AddComponentData(wreck,new UnitVisualParams { Value = new float4(1,0,0,0) });
            }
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
                UnitPresentationSpawner.SpawnUnit(manager, ref catalog, identity.UnitId,
                    (byte)(i % 8), pose, turretYaw, meshLibrary);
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

        private void OnDisable()
        {
            ReleaseRuntime();
            Time.timeScale = 1f;
        }

        private void ReleaseMatchEntities(EntityManager manager)
        {
            manager.CompleteAllTrackedJobs();
            if (hasRenderQueries)
            {
                unrenderedWrecks.Dispose();
                unrenderedUnits.Dispose();
            }

            world.GetExistingSystemManaged<LatticeOverlaySystem>()?.Bind(Entity.Null, null);
            world.GetExistingSystemManaged<AmalgamOverlaySystem>()?.Bind(Entity.Null, null, null);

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

            if (match != Entity.Null && manager.Exists(match))
                manager.DestroyEntity(match);
            SimulationStepTimingUtility.ResetPeak(manager, Entity.Null);
        }

        private void ReleaseRuntime()
        {
            if (zoomController != null)
                zoomController.enabled = false;
            if (world != null && world.IsCreated)
            {
                var manager = world.EntityManager;
                ReleaseMatchEntities(manager);
                if (catalogEntity != Entity.Null && manager.Exists(catalogEntity))
                    manager.DestroyEntity(catalogEntity);
                if (mapEntity != Entity.Null && manager.Exists(mapEntity))
                    manager.DestroyEntity(mapEntity);
            }
            hasRenderQueries = false;
            match = Entity.Null;
            CurrentConfig = null;
            if (catalogBlob.IsCreated)
                catalogBlob.Dispose();
            if (blob.IsCreated)
                blob.Dispose();
            meshLibrary?.Dispose();
            economyMeshes?.Dispose();
            economyMeshes = null;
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

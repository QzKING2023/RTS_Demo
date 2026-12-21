using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using RtsDemo.Core;
using RtsDemo.AI;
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
        private readonly List<Entity> buildingSites = new();
        private World world;
        private Entity mapEntity;
        private BlobAssetReference<MapBlueprintBlob> blob;
        private Entity catalogEntity;
        private BlobAssetReference<UnitCatalogBlob> catalogBlob;
        private UnitMeshLibrary meshLibrary;
        private UnitAppearanceSystem appearanceSystem;
        private EconomyVisualMeshLibrary economyMeshes;
        private Material fallbackMaterial;
        private StrategicZoomController zoomController;
        private BattlefieldRenderer battlefield;
        private int atlasObserverTeams;
        private bool hasRenderQueries;

        public World ActiveWorld => world;
        internal UnitCatalogAsset AuthoredCatalog => unitCatalog;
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

        public static MatchLaunchConfig ParseAtlasDuel(params string[] args) => ParseAtlasDuel(args, out _);

        private static MatchLaunchConfig ParseAtlasDuel(string[] args, out string evidence)
        {
            evidence = null;
            int index = -1;
            int seats = 0;
            for (int i = 0; i < args.Length; i++)
            {
                string token = args[i];
                if (!token.StartsWith("-", StringComparison.Ordinal)) continue;
                string key = token.TrimStart('-').Split('=', ':')[0];
                if (key.Equals("atlasSeatsPerTeam", StringComparison.OrdinalIgnoreCase))
                {
                    if (token != "-atlasSeatsPerTeam" || seats != 0 || i + 1 >= args.Length ||
                        !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out seats) ||
                        seats is < 1 or > 4 || i + 2 < args.Length && !args[i + 2].StartsWith("-", StringComparison.Ordinal))
                        throw new ArgumentException("Use -atlasSeatsPerTeam <1-4> exactly once with -atlasDuel.");
                    continue;
                }
                if (key.Equals("atlasDuelEvidence", StringComparison.OrdinalIgnoreCase))
                {
                    if (token != "-atlasDuelEvidence" || evidence != null || i + 1 >= args.Length ||
                        !Path.IsPathFullyQualified(args[i + 1]) ||
                        i + 2 < args.Length && !args[i + 2].StartsWith("-", StringComparison.Ordinal))
                        throw new ArgumentException("Use -atlasDuelEvidence <absolute directory> exactly once.");
                    evidence = Path.GetFullPath(args[i + 1]);
                    if (File.Exists(evidence) || Directory.Exists(evidence) ||
                        Array.Exists(args, arg => arg.Equals("-nographics", StringComparison.OrdinalIgnoreCase) ||
                                                  arg.Equals("-batchmode", StringComparison.OrdinalIgnoreCase)))
                        throw new ArgumentException("-atlasDuelEvidence requires rendering and a new directory.");
                    continue;
                }
                if (!key.Equals("atlasDuel", StringComparison.OrdinalIgnoreCase)) continue;
                if (token != "-atlasDuel" || index >= 0)
                    throw new ArgumentException("Use -atlasDuel <seed> exactly once.");
                index = i;
            }
            if (index < 0 && (evidence != null || seats != 0))
                throw new ArgumentException("-atlasDuelEvidence and -atlasSeatsPerTeam require -atlasDuel <seed>.");
            if (index < 0) return null;
            if (Array.IndexOf(args, "-benchmark4v4") >= 0)
                throw new ArgumentException("-atlasDuel cannot be combined with -benchmark4v4.");
            if (index + 1 == args.Length ||
                !uint.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out uint duelSeed) ||
                index + 2 < args.Length && !args[index + 2].StartsWith("-", StringComparison.Ordinal))
                throw new ArgumentException("Expected -atlasDuel <seed> with an unsigned 32-bit decimal seed.");
            return MatchLaunchConfig.CreateAtlasMatch(seats == 0 ? 1 : seats, duelSeed);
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
                    string evidence;
                    try
                    {
                        config = ParseAtlasDuel(Environment.GetCommandLineArgs(), out evidence) ?? config;
                    }
                    catch (ArgumentException invalid)
                    {
                        Debug.LogError(invalid.Message);
                        Application.Quit(2);
                        return;
                    }
                    LaunchMatch(config);
                    if (evidence != null)
                        StartCoroutine(new DuelPlayerEvidence(this, evidence).Run());
                    return;
                }

                var setup = new MatchSetup { Seats = (SeatSetup[])matchSetup.Seats.Clone(), Seed = seed };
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

        public void LaunchMatch(MatchLaunchConfig config) => LaunchMatch(config, null);

        public void LaunchMatch(MatchLaunchConfig config, UnitAppearance[] appearances) =>
            LaunchMatch(config, appearances, null);

        public void LaunchMatch(MatchLaunchConfig config, UnitAppearance[] appearances, MatchSetup setup)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (!Application.IsPlaying(gameObject) || !isActiveAndEnabled)
                throw new InvalidOperationException("Match launch requires an active Play Mode bootstrap.");

            config = config.Clone();
            if (!config.Validate(out string error)) throw new ArgumentException(error, nameof(config));
            var map = config.BuildMap();
            LaunchRuntime(config, map, setup, appearances);
        }

        private void LaunchRuntime(MatchLaunchConfig config, MapBlueprint map, MatchSetup setup,
            UnitAppearance[] appearances = null)
        {
            var runtimeWorld = World.DefaultGameObjectInjectionWorld;
            if (runtimeWorld == null || !runtimeWorld.IsCreated)
                throw new InvalidOperationException("The default ECS world is unavailable.");

            ReleaseRuntime();
            world = runtimeWorld;
            bool initialized = false;
            try
            {
                battlefield = GetComponent<BattlefieldRenderer>();
                battlefield.Build(map);
                atlasObserverTeams = 0;
                var manager = world.EntityManager;
                SpectatorMatchRuntime.InstallMap(manager, map, ref blob, ref mapEntity);
                manager.AddComponent<IntelObserverSingleton>(mapEntity);
                manager.AddComponent<SpectatorDisplay>(mapEntity);
                ApplyDisplay();
                PlaybackState.ApplyObserverIntel(manager);

                SpectatorMatchRuntime.InstallCatalog(manager, unitCatalog, ref catalogBlob, ref catalogEntity);
                if (config != null) setup ??= config.BuildMatchSetup(map, catalogBlob);
                meshLibrary = new UnitMeshLibrary(GetUnitMaterial());
                appearanceSystem = world.GetOrCreateSystemManaged<UnitAppearanceSystem>();
                appearanceSystem.Bind(appearances ?? UnitAppearance.LoadDefaults());

                var camera = Camera.main;
                if (camera != null)
                {
                    if (!camera.TryGetComponent(out zoomController))
                        zoomController = camera.gameObject.AddComponent<StrategicZoomController>();
                    ConfigureCameraBounds(zoomController, map);
                    zoomController.enabled = true;
                    world.GetExistingSystemManaged<UnitMotionSystem>().Observed += zoomController.RevalidateSelection;
                }

                if (setup != null)
                {
                    StartMatch(manager, setup, config);
                    if (config != null && manager.HasComponent<AtlasOpeningPolicy>(match) &&
                        manager.GetComponentData<AtlasOpeningPolicy>(match).Version.IsSupported())
                        foreach (var seat in config.Seats)
                            if (seat.Enabled && seat.Faction == Faction.Atlas)
                                atlasObserverTeams |= 1 << seat.TeamIndex;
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

        internal void ApplyDisplay()
        {
            if (world == null || !world.IsCreated) return;
            world.EntityManager.SetComponentData(mapEntity, PlaybackState.Display);
            battlefield.SetMarkersVisible(!PlaybackState.CleanView);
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

            var bounds = new Bounds();
            bounds.SetMinMax(new Vector3(0, map.Elevations.SeabedY, 0),
                new Vector3(map.Size.x * map.CellSize, map.Elevations.PlateauY + unitHeight, map.Size.y * map.CellSize));
            controller.SetZoom(StrategicZoomMath.MinZoom);
            controller.ConfigureBounds(bounds, world, map);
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
            SpectatorMatchRuntime.Start(manager, setup, config, ref match);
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
            world.GetOrCreateSystemManaged<ProjectileVisualSystem>().Bind(match, config, camera, GetUnitMaterial());
            AttachNewUnits(manager);
        }

        private void AttachNewUnits(EntityManager manager)
        {
            // 工地绑定时还没有挂件、耗能和护盾组件。等原实体竣工后补上这些可见层。
            for (int i = buildingSites.Count - 1; i >= 0; --i)
            {
                var site = buildingSites[i];
                if (manager.HasComponent<Health>(site))
                {
                    if (manager.HasComponent<AtlasBuilding>(site) &&
                        manager.GetComponentData<AtlasBuilding>(site).IsSite) continue;
                    AttachEconomy(site, manager.GetComponentData<UnitIdentity>(site));
                }
                buildingSites.RemoveAt(i);
            }
            if (unrenderedUnits.IsEmptyIgnoreFilter) return;
            using var observers = manager.CreateEntityQuery(typeof(IntelObserverSingleton));
            int team = observers.IsEmptyIgnoreFilter ? -1 : observers.GetSingleton<IntelObserverSingleton>().TeamIndex;
            using var units = unrenderedUnits.ToEntityArray(Allocator.Temp);
            foreach (var unit in units)
            {
                var identity = manager.GetComponentData<UnitIdentity>(unit);
                var definition = catalogBlob.Value.GetByIndex(identity.CatalogIndex);
                UnitPresentationSpawner.Attach(manager, unit, definition, meshLibrary, team, appearanceSystem, PlaybackState.CommonColor);
                if (identity.IsStructure && zoomController != null)
                    zoomController.RegisterStructure(unit, definition.ChassisRadius);
                if (manager.HasComponent<AtlasBuilding>(unit) && manager.GetComponentData<AtlasBuilding>(unit).IsSite)
                    buildingSites.Add(unit);
                else AttachEconomy(unit, identity);
            }

            void AttachEconomy(Entity unit, UnitIdentity identity) =>
                economyMeshes.Attach(manager, unit, identity, identity.IsUniversalFactory &&
                    appearanceSystem?.Find(identity.UnitId) is UniversalFactoryAppearance);
        }

        private void LateUpdate()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            if (match == Entity.Null || world == null || !world.IsCreated) return;
            var manager = world.EntityManager;
            battlefield.SetMatchTime((float)manager.GetComponentData<MatchState>(match).MatchElapsedSeconds);
            if (atlasObserverTeams != 0 && manager.HasBuffer<AiDoctrineEvent>(match))
            {
                int team = PlaybackState.ObserverTeamIndex;
                if (team >= 0 && (atlasObserverTeams & (1 << team)) == 0) team = -1;
                battlefield.ShowDeposits(team, manager.GetBuffer<AiDoctrineEvent>(match, true));
            }
            AttachNewUnits(manager);
            if (unrenderedWrecks.IsEmptyIgnoreFilter) return;
            using var wrecks = unrenderedWrecks.ToEntityArray(Allocator.Temp);
            foreach (var wreck in wrecks)
                AttachWreck(manager, wreck, catalogBlob, meshLibrary);
        }

        public static void AttachWreck(EntityManager manager, Entity wreck, BlobAssetReference<UnitCatalogBlob> catalogBlob, UnitMeshLibrary meshLibrary)
        {
            var pose = manager.GetComponentData<UnitPose>(wreck);
            var id = manager.GetComponentData<UnitIdentity>(wreck);
            var def = catalogBlob.Value.GetByIndex(id.CatalogIndex);
            float y = pose.BottomY(def.Space);
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            if (id.Domain == CombatDomain.Air && !maps.IsEmptyIgnoreFilter)
            {
                var map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
                if (MapQuery.TryGetSurfaceHeight(ref map.Value, pose.Position, out float ground))
                    y = math.max(ground, map.Value.WaterY);
            }
            var transform = LocalTransform.FromPositionRotationScale(new float3(pose.Position.x,y+.02f,pose.Position.y),
                quaternion.RotateY(pose.HeadingRadians),def.ChassisRadius);
            manager.AddComponentData(wreck,transform);
            RenderMeshUtility.AddComponents(wreck,manager,new RenderMeshDescription(UnityEngine.Rendering.ShadowCastingMode.Off),meshLibrary.RenderMeshes,
                UnitMeshLibrary.GetMaterialMeshInfo(UnitMeshLibrary.GetChassisIndex(id)));
            var tint = Palette.GetColor(PaletteToken.WreckageNeutral);
            manager.AddComponentData(wreck,new UnitSeatColor { Value = Palette.ToFloat4(tint) });
            using var observers = manager.CreateEntityQuery(typeof(IntelObserverSingleton));
            int team = observers.IsEmptyIgnoreFilter ? -1 : observers.GetSingleton<IntelObserverSingleton>().TeamIndex;
            bool visible = team < 0 || team == manager.GetComponentData<UnitSeatTeam>(wreck).TeamIndex;
            manager.AddComponentData(wreck,new UnitVisualParams { Value = new float4(visible ? 1 : 0,0,0,0) });
        }

        private void SpawnShowcase(EntityManager manager, MapBlueprint map)
        {
            ref var catalog = ref catalogBlob.Value;
            var occupied = new HashSet<int2>();
            for (int i = 0; i < catalog.Count; i++)
            {
                var def = catalog.GetByIndex(i);
                var identity = def.Identity;
                var target = (float2)map.Size * new float2(.24f + .13f * (i % 5), .24f + .26f * (int)identity.Faction);
                bool naval = identity.Domain == CombatDomain.SeaSurface || identity.Domain == CombatDomain.Submerged;
                var cell = FindShowcaseCell(map, target, occupied, naval, def);
                occupied.Add(cell);
                float2 position = ((float2)cell + .5f) * map.CellSize;
                var site = UnitPlacement.At(ref blob.Value, def, position);
                var pose = new UnitPose
                {
                    Position = position,
                    Elevation = site.Center.y,
                    HeadingRadians = math.radians((i * 53f + 20f) % 360f)
                };
                float turretYaw = math.radians((i * 137f + 85f) % 360f);
                UnitPresentationSpawner.SpawnUnit(manager, ref catalog, identity.UnitId,
                    (byte)(i % 8), pose, turretYaw, meshLibrary, appearanceSystem);
            }
        }

        private int2 FindShowcaseCell(MapBlueprint map, float2 target, HashSet<int2> occupied, bool naval, UnitDefinitionBlob def)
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
                bool water = MapQuery.SurfaceHeight(data, new float2(.5f), map.Elevations) < map.WaterY;
                float score = math.distancesq((float2)cell + .5f, target);
                if (water != naval || data.Ramp != RampDirection.None)
                    score += math.lengthsq((float2)map.Size);
                if (score < bestScore && UnitPlacement.At(ref blob.Value, def, ((float2)cell + .5f) * map.CellSize).Allowed)
                {
                    bestScore = score;
                    best = cell;
                }
            }
            if (!math.isfinite(bestScore)) throw new InvalidOperationException($"No showcase position for {def.Identity.UnitId}");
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
                if (zoomController != null)
                    world.GetExistingSystemManaged<UnitMotionSystem>().Observed -= zoomController.RevalidateSelection;
                appearanceSystem?.Clear();
                world.GetExistingSystemManaged<ProjectileVisualSystem>()?.Unbind();
                ReleaseMatchEntities(manager);
                if (catalogEntity != Entity.Null && manager.Exists(catalogEntity))
                    manager.DestroyEntity(catalogEntity);
                if (mapEntity != Entity.Null && manager.Exists(mapEntity))
                    manager.DestroyEntity(mapEntity);
            }
            hasRenderQueries = false;
            buildingSites.Clear();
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
            appearanceSystem = null;
            fallbackMaterial = null;
            blob = default;
            mapEntity = Entity.Null;
            world = null;
        }
    }
}

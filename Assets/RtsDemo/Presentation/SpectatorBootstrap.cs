using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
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
        [SerializeField] private Daylight daylightOverride;
        private SpectatorDaylight daylight;
        private SpectatorShadows shadows;
        public SpectatorDaylight ActiveDaylight => daylight;
        [SerializeField, Range(1,4)] private int seatsPerTeam = 1;
        [SerializeField] private MatchSetup matchSetup;
        private SpectatorMatchRuntime runtime;
        private Entity match => runtime?.Match ?? Entity.Null;
        private EntityQuery unrenderedWrecks, unrenderedUnits;
        private readonly List<Entity> buildingSites = new();
        private World world;
        private UnitMeshLibrary meshLibrary;
        private UnitAppearanceSystem appearanceSystem;
        private EconomyVisualMeshLibrary economyMeshes;
        private Material fallbackMaterial;
        private StrategicZoomController zoomController;
        private BattlefieldRenderer battlefield;
        private bool hasRenderQueries;

        public World ActiveWorld => world;
        internal UnitCatalogAsset AuthoredCatalog => unitCatalog;
        public Entity ActiveMatch => match;
        public MatchLaunchConfig CurrentConfig => runtime?.CurrentConfig;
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
                // The five-point probe must observe scene load before the very first match.
                var commandLine = Environment.GetCommandLineArgs();
                if (Array.IndexOf(commandLine, "-benchmark4v4") >= 0 &&
                    Array.IndexOf(commandLine, "-memoryCheck") >= 0) return;
                if (matchSetup?.Seats == null || matchSetup.Seats.Length == 0)
                {
                    string evidence;
                    MatchLaunchConfig ordinary;
                    try
                    {
                        ordinary = ParseAtlasDuel(commandLine, out evidence) ??
                            MatchLaunchConfig.CreateAtlasMatch(seatsPerTeam, seed);
                    }
                    catch (ArgumentException invalid)
                    {
                        Debug.LogError(invalid.Message);
                        Application.Quit(2);
                        return;
                    }
                    LaunchMatch(ordinary);
                    if (evidence != null)
                        StartCoroutine(new DuelPlayerEvidence(this, evidence).Run());
                    return;
                }

                var setup = new MatchSetup { Seats = (SeatSetup[])matchSetup.Seats.Clone(), Seed = seed };
                var config = MatchLaunchConfig.CreateDefault(setup.Seats.Length / 2, seed: seed);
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

            if (!config.Validate(out string error)) throw new ArgumentException(error, nameof(config));
            var map = config.BuildMap();
            LaunchRuntime(config, map, setup, appearances);
        }

        private void LaunchRuntime(MatchLaunchConfig config, MapBlueprint map, MatchSetup setup,
            UnitAppearance[] appearances = null)
        {
            if (config != null && config.DaylightOverride == Daylight.MapDefault && daylightOverride != Daylight.MapDefault)
            {
                config = config.Clone();
                config.DaylightOverride = daylightOverride;
            }
            var runtimeWorld = World.DefaultGameObjectInjectionWorld;
            if (runtimeWorld == null || !runtimeWorld.IsCreated)
                throw new InvalidOperationException("The default ECS world is unavailable.");

            ReleaseRuntime();
            world = runtimeWorld;
            runtime = new SpectatorMatchRuntime(world, unitCatalog);
            runtime.Releasing += ReleasePresentation;
            try
            {
                runtime.Launch(config, map, setup);
                BindPresentation(config, appearances);
            }
            catch
            {
                ReleaseRuntime();
                throw;
            }
            if (config != null) MatchStarted?.Invoke(CurrentConfig, match);
        }

        internal bool TryRematch(Entity reviewed)
        {
            if (runtime == null || !Application.IsPlaying(gameObject) || !isActiveAndEnabled) return false;
            try
            {
                if (!runtime.TryRematch(reviewed)) return false;
                PlaybackState.IsPaused = false;
                PlaybackState.MatchmakerOpen = false;
                BindPresentation(CurrentConfig, null);
            }
            catch
            {
                ReleaseRuntime();
                throw;
            }
            MatchStarted?.Invoke(CurrentConfig, match);
            return true;
        }

        private void BindPresentation(MatchLaunchConfig config, UnitAppearance[] appearances)
        {
            var map = runtime.Map;
            battlefield = GetComponent<BattlefieldRenderer>();
            bool cast = config != null && RenderSettings.sun && RenderSettings.sun.gameObject.scene == gameObject.scene &&
                Camera.main && SystemInfo.SupportsTextureFormat(TextureFormat.RFloat);
            battlefield.Build(map, cast, runtime.MapBlob);
            var manager = world.EntityManager;
            manager.AddComponent<IntelObserverSingleton>(runtime.MapEntity);
            manager.AddComponent<SpectatorDisplay>(runtime.MapEntity);
            ApplyDisplay();
            PlaybackState.ApplyObserverIntel(manager);
            meshLibrary = new UnitMeshLibrary(GetUnitMaterial());
            appearanceSystem = world.GetOrCreateSystemManaged<UnitAppearanceSystem>();
            appearanceSystem.Bind(appearances ?? UnitAppearance.LoadDefaults());
            appearanceSystem.Battlefield = battlefield;
            appearanceSystem.Moonlit = config?.SelectedDaylight == Daylight.Night;
            if (config != null && RenderSettings.sun && RenderSettings.sun.gameObject.scene == gameObject.scene)
            {
                daylight = new SpectatorDaylight(RenderSettings.sun, config.SelectedDaylight, config.MapPreset);
                Debug.Log($"观战开局 {config.MapPreset}，种子 {config.Seed}，天光 {config.SelectedDaylight}，开局选择 {config.DaylightOverride}");
            }

            var camera = Camera.main;
            if (camera != null)
            {
                if (!camera.TryGetComponent(out zoomController))
                    zoomController = camera.gameObject.AddComponent<StrategicZoomController>();
                ConfigureCameraBounds(zoomController, map);
                zoomController.enabled = true;
                if (cast) shadows = new SpectatorShadows(map, RenderSettings.sun, camera, zoomController);
                zoomController.UseDynamicShadows = cast;
                world.GetExistingSystemManaged<UnitMotionSystem>().Observed += zoomController.RevalidateSelection;
            }

            if (config == null)
            {
                SpawnShowcase(manager, map);
                return;
            }
            BindMatchVisuals(manager, config);
            PlaybackState.ApplyTimeScale();
        }

        internal void ApplyDisplay()
        {
            if (world == null || !world.IsCreated) return;
            world.EntityManager.SetComponentData(runtime.MapEntity, PlaybackState.Display);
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

        private void BindMatchVisuals(EntityManager manager, MatchLaunchConfig config)
        {
            unrenderedWrecks = manager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<Wreckage>() },
                None = new[] { ComponentType.ReadOnly<LocalTransform>() }
            });
            unrenderedUnits = manager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<SimId>(), ComponentType.ReadOnly<Health>() },
                None = new[] { ComponentType.ReadOnly<UnitLayerLinks>(), ComponentType.ReadOnly<EmbarkedState>() }
            });
            hasRenderQueries = true;
            economyMeshes = new EconomyVisualMeshLibrary(GetUnitMaterial());
            var camera = Camera.main;
            world.GetOrCreateSystemManaged<LatticeOverlaySystem>().Bind(match,new LatticeOverlayRenderer { Library = economyMeshes, Camera = camera });
            world.GetOrCreateSystemManaged<AmalgamOverlaySystem>().Bind(match,economyMeshes,camera);
            world.GetOrCreateSystemManaged<ProjectileVisualSystem>().Bind(match, config, camera, GetUnitMaterial());
            if (MapPresetSpec.UsesCompetitiveEnvironment(config.MapPreset))
            {
                manager.AddBuffer<ConstructionOutput>(match);
                appearanceSystem.Construction = new CanalConstruction(economyMeshes, camera);
            }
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
                var definition = runtime.CatalogBlob.Value.GetByIndex(identity.CatalogIndex);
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
            AttachNewUnits(manager);
            if (unrenderedWrecks.IsEmptyIgnoreFilter) return;
            bool canal = manager.HasBuffer<CombatSample>(match);
            using var wrecks = unrenderedWrecks.ToEntityArray(Allocator.Temp);
            foreach (var wreck in wrecks)
            {
                // 回收实体已在死亡刻生成。只推迟底盘绘制，避免船体下沉时水面还叠着第二艘船。
                if (canal && appearanceSystem != null && manager.HasComponent<SimId>(wreck) &&
                    appearanceSystem.VisibleModel(manager.GetComponentData<SimId>(wreck).Value) != null) continue;
                AttachWreck(manager, wreck, runtime.CatalogBlob, meshLibrary);
            }
        }

        public static void AttachWreck(EntityManager manager, Entity wreck, BlobAssetReference<UnitCatalogBlob> catalogBlob, UnitMeshLibrary meshLibrary)
        {
            var pose = manager.GetComponentData<UnitPose>(wreck);
            var id = manager.GetComponentData<UnitIdentity>(wreck);
            var def = catalogBlob.Value.GetByIndex(id.CatalogIndex);
            float y = pose.BottomY(def.Space);
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            var effects = manager.World.GetExistingSystemManaged<ProjectileVisualSystem>();
            bool canal = effects != null && effects.IsCanal;
            if (canal && !maps.IsEmptyIgnoreFilter && !id.IsStructure &&
                id.Domain is CombatDomain.SeaSurface or CombatDomain.Submerged)
            {
                var map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint;
                if (ProjectileVisualSystem.TryBed(ref map.Value, pose.Position, out float bed)) y = bed;
            }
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
            float grey = ProjectileVisualSystem.WreckReflectance;
            var tint = canal ? new float4(grey, grey, grey, 1) : Palette.ToFloat4(Palette.GetColor(PaletteToken.WreckageNeutral));
            manager.AddComponentData(wreck,new UnitSeatColor { Value = tint });
            using var observers = manager.CreateEntityQuery(typeof(IntelObserverSingleton));
            int team = observers.IsEmptyIgnoreFilter ? -1 : observers.GetSingleton<IntelObserverSingleton>().TeamIndex;
            bool visible = team < 0 || team == manager.GetComponentData<UnitSeatTeam>(wreck).TeamIndex;
            if (effects != null && effects.ReplacesChassis(wreck)) visible = false;
            // 通用底盘的 y 分量控制纯色覆盖，避免远景重新露出原来的装甲配色。
            manager.AddComponentData(wreck,new UnitVisualParams { Value = new float4(visible ? 1 : 0, canal ? 1 : 0, 0, 0) });
        }

        private void SpawnShowcase(EntityManager manager, MapBlueprint map)
        {
            var catalogBlob = runtime.CatalogBlob;
            var blob = runtime.MapBlob;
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
            var blob = runtime.MapBlob;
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

        private void ReleaseRuntime()
        {
            runtime?.Dispose();
            runtime = null;
            world = null;
        }

        private void ReleasePresentation()
        {
            shadows?.Dispose();
            shadows = null;
            if (zoomController != null) zoomController.UseDynamicShadows = false;
            daylight?.Dispose();
            daylight = null;
            if (zoomController != null)
                zoomController.enabled = false;
            if (world != null && world.IsCreated)
            {
                if (zoomController != null)
                    world.GetExistingSystemManaged<UnitMotionSystem>().Observed -= zoomController.RevalidateSelection;
                appearanceSystem?.Clear();
                world.GetExistingSystemManaged<ProjectileVisualSystem>()?.Unbind();
                world.GetExistingSystemManaged<LatticeOverlaySystem>()?.Bind(Entity.Null, null);
                world.GetExistingSystemManaged<AmalgamOverlaySystem>()?.Bind(Entity.Null, null, null);
                if (hasRenderQueries)
                {
                    unrenderedWrecks.Dispose();
                    unrenderedUnits.Dispose();
                }
            }
            hasRenderQueries = false;
            buildingSites.Clear();
            meshLibrary?.Dispose();
            economyMeshes?.Dispose();
            economyMeshes = null;
            if (fallbackMaterial != null)
                Destroy(fallbackMaterial);

            zoomController = null;
            meshLibrary = null;
            appearanceSystem = null;
            fallbackMaterial = null;
        }
    }
}

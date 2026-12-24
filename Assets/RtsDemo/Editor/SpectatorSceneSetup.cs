using System;
using System.IO;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Units;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace RtsDemo.Editor
{
    public static class SpectatorSceneSetup
    {
        public const string ScenePath = "Assets/Scenes/Spectator.unity";
        public const string OpaqueShader = "RtsDemo/BattlefieldUnlitOpaque";
        public const string OverlayShader = "RtsDemo/BattlefieldUnlitOverlay";
        public const string PanelSettingsPath = "Assets/RtsDemo/Presentation/UI/SpectatorPanelSettings.asset";
        public const string ThemeStyleSheetPath = "Assets/RtsDemo/Presentation/UI/SpectatorTheme.tss";
        public const string HudUxmlPath = "Assets/RtsDemo/Presentation/UI/SpectatorHud.uxml";
        private const string PresentationPath = "Assets/RtsDemo/Presentation/";
        private const string DefaultCatalogPath = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";

        [MenuItem("RTS Demo/Setup Spectator Battlefield")]
        public static void SetupAll()
        {
            PaletteUssGenerator.WriteAsset();
            var opaque = WriteMaterial("BattlefieldUnlitOpaque");
            var overlay = WriteMaterial("BattlefieldUnlitOverlay");
            var sky = WriteMaterial("CoastSky");
            sky.SetColor("_Sky", Palette.GetColor(PaletteToken.CoastSky));
            sky.SetColor("_Haze", Palette.GetColor(PaletteToken.CoastHaze));
            sky.SetColor("_Peak", Palette.GetColor(PaletteToken.CoastPeak));
            sky.SetColor("_Frame", Palette.GetColor(PaletteToken.TerrainSeabed));
            EditorUtility.SetDirty(sky);
            var unitMaterial = WriteMaterial("UnitDotsUnlit");
            var unitCatalog = EnsureDefaultCatalog();
            var panelSettings = EnsurePanelSettings();
            var hudUxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath);
            if (hudUxml == null)
                throw new InvalidOperationException($"Missing Spectator HUD UXML at {HudUxmlPath}.");
            Scene previous = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            bool opened = !scene.isLoaded;
            bool replaceUntitled = opened && string.IsNullOrEmpty(previous.path);
            if (replaceUntitled && previous.isDirty && !Application.isBatchMode &&
                !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            if (opened)
            {
                scene = File.Exists(ScenePath)
                    ? EditorSceneManager.OpenScene(ScenePath, replaceUntitled ? OpenSceneMode.Single : OpenSceneMode.Additive)
                    : EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,
                        replaceUntitled ? NewSceneMode.Single : NewSceneMode.Additive);
            }
            try
            {
                SceneManager.SetActiveScene(scene);
                RenderSettings.skybox = sky;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = Palette.GetColor(PaletteToken.TerrainPlains);

                var terrain = FindOrCreate(scene, "Battlefield");
                var renderer = terrain.GetComponent<BattlefieldRenderer>();
                if (renderer == null)
                    renderer = terrain.AddComponent<BattlefieldRenderer>();
                renderer.SetMaterials(opaque, overlay);
                var bootstrap = terrain.GetComponent<SpectatorBootstrap>();
                if (bootstrap == null)
                    bootstrap = terrain.AddComponent<SpectatorBootstrap>();
                bootstrap.SetUnitAssets(unitMaterial, unitCatalog);
                bootstrap.SetDefaultMatchMode(true, 4);
                var map = bootstrap.BuildPreview();

                var cameraObject = FindOrCreate(scene, "Spectator Camera");
                cameraObject.tag = "MainCamera";
                var camera = cameraObject.GetComponent<Camera>();
                if (camera == null)
                    camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.Skybox;
                camera.backgroundColor = Palette.GetColor(PaletteToken.TerrainSeabed);
                ConfigureDaylight(scene, camera);
                float width = map.Size.x * map.CellSize, depth = map.Size.y * map.CellSize;
                var rotation = Quaternion.Euler(74, 0, 0);
                cameraObject.transform.SetPositionAndRotation(
                    new Vector3(width * .5f, map.Elevations.ShallowsY, depth * .5f) - rotation * Vector3.forward * 180,
                    rotation);
                var zoom = cameraObject.GetComponent<StrategicZoomController>();
                if (zoom == null)
                    zoom = cameraObject.AddComponent<StrategicZoomController>();
                bootstrap.ConfigureCameraBounds(zoom, map);

                var hudObject = FindOrCreate(scene, "Spectator HUD");
                var panelRenderer = hudObject.GetComponent<PanelRenderer>();
                if (panelRenderer == null)
                    panelRenderer = hudObject.AddComponent<PanelRenderer>();
                panelRenderer.panelSettings = panelSettings;
                panelRenderer.visualTreeAsset = hudUxml;
                var serializedPanel = new SerializedObject(panelRenderer);
                var settingsProp = serializedPanel.FindProperty("m_PanelSettings");
                if (settingsProp != null) settingsProp.objectReferenceValue = panelSettings;
                var treeProp = serializedPanel.FindProperty("m_VisualTreeAsset") ?? serializedPanel.FindProperty("sourceAsset");
                if (treeProp != null) treeProp.objectReferenceValue = hudUxml;
                serializedPanel.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(panelRenderer);

                var hudController = hudObject.GetComponent<SpectatorHudController>();
                if (hudController == null)
                    hudController = hudObject.AddComponent<SpectatorHudController>();
                var serializedHud = new SerializedObject(hudController);
                serializedHud.FindProperty("bootstrap").objectReferenceValue = bootstrap;
                serializedHud.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(hudController);

                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new IOException("Could not save the Spectator scene.");
                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
                AssetDatabase.SaveAssets();
            }
            finally
            {
                if (previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (opened && !replaceUntitled)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        [MenuItem("RTS Demo/Sync Default Unit Catalog")]
        public static void SyncDefaultCatalog() => SyncDefaultCatalogAtPath(DefaultCatalogPath);

        public static void SyncDefaultCatalogAtPath(string path)
        {
            EnsureDefaultCatalog(path);
            AssetDatabase.SaveAssets();
        }

        private static UnitCatalogAsset EnsureDefaultCatalog(string path = DefaultCatalogPath)
        {
            var expected = UnitRosterFactory.CreateDefaultCatalog();
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(path);
            try
            {
                if (catalog == null)
                {
                    catalog = ScriptableObject.CreateInstance<UnitCatalogAsset>();
                    catalog.name = expected.name;
                    AssetDatabase.CreateAsset(catalog, path);
                }

                var existing = AssetDatabase.LoadAllAssetsAtPath(path).OfType<UnitDefinitionAsset>().ToArray();
                // 正式目录和首次迁移的旧目录都采用定稿尺寸。单独编辑过的新版副本可保留自定净空。
                bool resetAtlasSpace = path == DefaultCatalogPath || !existing.Any(d => d.UnitId == 175);
                var ordered = expected.Definitions.OrderBy(definition => definition.UnitId).ToArray();
                for (int i = 0; i < ordered.Length; i++)
                {
                    var source = ordered[i];
                    var current = Array.Find(existing, definition => definition.UnitId == source.UnitId);
                    if (current == null)
                        AssetDatabase.AddObjectToAsset(source, catalog);
                    else
                    {
                        SyncDefinition(current, source, resetAtlasSpace && source.Faction == Faction.Atlas);
                        ordered[i] = current;
                    }
                }

                bool referencesChanged = catalog.Definitions == null || !catalog.Definitions.SequenceEqual(ordered);
                if (referencesChanged)
                {
                    catalog.Definitions = ordered;
                    EditorUtility.SetDirty(catalog);
                }
                foreach (var stale in existing)
                    if (!ordered.Any(definition => definition.UnitId == stale.UnitId))
                        UnityEngine.Object.DestroyImmediate(stale, true);
                return catalog;
            }
            finally
            {
                foreach (var definition in expected.Definitions)
                    if (!EditorUtility.IsPersistent(definition))
                        UnityEngine.Object.DestroyImmediate(definition);
                UnityEngine.Object.DestroyImmediate(expected);
            }
        }

        private static void SyncDefinition(UnitDefinitionAsset current, UnitDefinitionAsset source, bool resetSpace)
        {
            if (!resetSpace)
            {
                source.Chassis.ChassisRadius = current.Chassis.ChassisRadius;
                if (!current.Space.Equals(UnitSpace.Unauthored))
                    source.Space = current.Space;
            }
            if (current.name == source.name && current.DisplayName == source.DisplayName &&
                current.Faction == source.Faction && current.Domain == source.Domain && current.Role == source.Role &&
                current.Tier == source.Tier && current.Chassis.Equals(source.Chassis) && current.Space.Equals(source.Space) &&
                current.Turret.Equals(source.Turret) && current.Combat.Equals(source.Combat) &&
                current.Weapon.Equals(source.Weapon) && current.Economy.Equals(source.Economy) &&
                current.WreckageFraction == source.WreckageFraction) return;

            current.name = source.name;
            current.DisplayName = source.DisplayName;
            current.Faction = source.Faction;
            current.Domain = source.Domain;
            current.Role = source.Role;
            current.Tier = source.Tier;
            current.Chassis = source.Chassis;
            current.Space = source.Space;
            current.Turret = source.Turret;
            current.Combat = source.Combat;
            current.Weapon = source.Weapon;
            current.Economy = source.Economy;
            current.WreckageFraction = source.WreckageFraction;
            EditorUtility.SetDirty(current);
        }

        private static PanelSettings EnsurePanelSettings()
        {
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemeStyleSheetPath);
            if (theme == null)
            {
                AssetDatabase.ImportAsset(ThemeStyleSheetPath, ImportAssetOptions.ForceSynchronousImport);
                theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemeStyleSheetPath);
            }
            if (theme == null)
                throw new InvalidOperationException($"Missing Spectator ThemeStyleSheet at {ThemeStyleSheetPath}.");

            var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (settings == null)
            {
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(settings, PanelSettingsPath);
            }

            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1920, 1080);
            settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            settings.match = 0f;
            settings.themeStyleSheet = theme;
            EditorUtility.SetDirty(settings);
            return settings;
        }

        public static void ConfigureDaylight(Scene scene, Camera camera)
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SpectatorGrade.asset");
            if (!profile || !profile.TryGet<Tonemapping>(out var tone) || !tone.active ||
                !tone.mode.overrideState || tone.mode.value != TonemappingMode.AgX)
                throw new InvalidOperationException("观战场景缺少默认 AgX 色调映射配置。");

            var key = FindOrCreate(scene, "Spectator Sun");
            if (!key.TryGetComponent<Light>(out var sun)) sun = key.AddComponent<Light>();
            if (!key.TryGetComponent<UniversalAdditionalLightData>(out _))
                key.AddComponent<UniversalAdditionalLightData>();
            sun.type = LightType.Directional;
            sun.lightmapBakeType = LightmapBakeType.Realtime;
            sun.color = Color.white;
            sun.useColorTemperature = true;
            sun.colorTemperature = 5600;
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .65f;
            key.transform.rotation = Quaternion.Euler(50, -30, 0);
            RenderSettings.sun = sun;

            var grade = FindOrCreate(scene, "Spectator Grade");
            if (!grade.TryGetComponent<Volume>(out var volume)) volume = grade.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.weight = 1;
            volume.priority = 10;
            volume.sharedProfile = profile;
            camera.allowHDR = true;
            var data = camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.volumeLayerMask = 1 << grade.layer;
        }

        private static GameObject FindOrCreate(Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == name)
                    return root;
            return new GameObject(name);
        }

        private static Material WriteMaterial(string name)
        {
            string path = PresentationPath + name + ".mat";
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(PresentationPath + name + ".shader");
            if (shader == null)
                throw new InvalidOperationException($"Import failed for the {name} shader.");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (material.shader != shader)
            {
                material.shader = shader;
                EditorUtility.SetDirty(material);
            }
            return material;
        }
    }
}

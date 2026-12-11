using System;
using System.IO;
using RtsDemo.Core;
using RtsDemo.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RtsDemo.Editor
{
    public static class SpectatorSceneSetup
    {
        public const string ScenePath = "Assets/Scenes/Spectator.unity";
        public const string OpaqueShader = "RtsDemo/BattlefieldUnlitOpaque";
        public const string OverlayShader = "RtsDemo/BattlefieldUnlitOverlay";
        private const string PresentationPath = "Assets/RtsDemo/Presentation/";

        [MenuItem("RTS Demo/Setup Spectator Battlefield")]
        public static void SetupAll()
        {
            PaletteUssGenerator.WriteAsset();
            var opaque = WriteMaterial("BattlefieldUnlitOpaque");
            var overlay = WriteMaterial("BattlefieldUnlitOverlay");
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
                RenderSettings.skybox = null;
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
                var map = bootstrap.BuildPreview();

                var cameraObject = FindOrCreate(scene, "Spectator Camera");
                cameraObject.tag = "MainCamera";
                var camera = cameraObject.GetComponent<Camera>();
                if (camera == null)
                    camera = cameraObject.AddComponent<Camera>();
                camera.orthographic = true;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Palette.GetColor(PaletteToken.TerrainSeabed);
                camera.allowHDR = false;
                float width = map.Size.x * map.CellSize, depth = map.Size.y * map.CellSize;
                camera.orthographicSize = Mathf.Max(depth, width / (4f / 3f)) * .55f;
                var rotation = Quaternion.Euler(74, 0, 0);
                cameraObject.transform.SetPositionAndRotation(
                    new Vector3(width * .5f, map.TierHeight, depth * .5f) - rotation * Vector3.forward * 180,
                    rotation);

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

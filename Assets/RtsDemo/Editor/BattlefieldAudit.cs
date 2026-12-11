using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RtsDemo.Core;
using RtsDemo.Presentation;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RtsDemo.Editor
{
    public static class BattlefieldAudit
    {
        public static IReadOnlyList<string> Validate()
        {
            var issues = new List<string>();
            if (!File.Exists(PaletteUssGenerator.AssetPath) ||
                File.ReadAllText(PaletteUssGenerator.AssetPath) != PaletteUssGenerator.Generate())
                issues.Add("Palette.uss is missing or does not match Palette.cs.");

            foreach (string folder in new[] { "Core", "Map", "Presentation", "Units" })
            foreach (string file in Directory.EnumerateFiles("Assets/RtsDemo/" + folder, "*.cs", SearchOption.AllDirectories))
            {
                if (Path.GetFileName(file) != "Palette.cs" &&
                    Regex.IsMatch(File.ReadAllText(file), @"\b(?:Color\s*\.\s*\w+|new\s+Color(?:32)?\s*\()"))
                    issues.Add($"Color literal outside Palette in {file}.");
            }

            if (!File.Exists(SpectatorSceneSetup.ScenePath))
            {
                issues.Add("Spectator scene is missing. Run Setup Spectator Battlefield.");
                return issues;
            }

            Scene previous = SceneManager.GetActiveScene();
            Scene scene = SceneManager.GetSceneByPath(SpectatorSceneSetup.ScenePath);
            bool opened = !scene.isLoaded;
            if (opened)
                scene = EditorSceneManager.OpenScene(SpectatorSceneSetup.ScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                if (RenderSettings.skybox != null || RenderSettings.ambientMode != AmbientMode.Flat ||
                    !((Color32)RenderSettings.ambientLight).Equals(Palette.GetColor(PaletteToken.TerrainPlains)))
                    issues.Add("Spectator ambient settings differ from Palette.");

                var components = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<Component>(true)).ToArray();
                var cameras = components.OfType<Camera>().ToArray();
                if (cameras.Length != 1 || !cameras[0].orthographic ||
                    cameras[0].clearFlags != CameraClearFlags.SolidColor ||
                    !((Color32)cameras[0].backgroundColor).Equals(Palette.GetColor(PaletteToken.TerrainSeabed)))
                    issues.Add("Spectator must use one orthographic camera with a solid palette clear.");

                foreach (var component in components)
                    if (component is Terrain or Rigidbody or Collider ||
                        (component != null && component.GetType().Name.StartsWith("NavMesh", StringComparison.Ordinal)))
                        issues.Add($"Forbidden component in Spectator: {component.GetType().Name}.");

                var renderers = components.OfType<Renderer>().ToArray();
                var bootstraps = components.OfType<SpectatorBootstrap>().ToArray();
                if (bootstraps.Length != 1 || renderers.Length != 1 ||
                    !renderers[0].TryGetComponent<BattlefieldRenderer>(out _))
                    issues.Add("Spectator must contain one battlefield bootstrap and renderer.");
                else
                {
                    var materials = renderers[0].sharedMaterials;
                    if (materials.Length != 2 || !UsesShader(materials[0], SpectatorSceneSetup.OpaqueShader) ||
                        !UsesShader(materials[1], SpectatorSceneSetup.OverlayShader))
                        issues.Add("Battlefield requires its explicit opaque and overlay Unlit materials.");

                    bootstraps[0].BuildPreview();
                    var mesh = renderers[0].GetComponent<MeshFilter>().sharedMesh;
                    if (mesh == null || mesh.subMeshCount != 2 || mesh.GetIndexCount(0) == 0 || mesh.GetIndexCount(1) == 0)
                        issues.Add("Battlefield must build opaque and overlay geometry in EditMode.");
                    else
                    {
                        bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                        var colors = Enum.GetValues(typeof(PaletteToken)).Cast<PaletteToken>()
                            .Select(token => (Color)Palette.GetColor(token))
                            .Select(color => linear ? color.linear : color).ToHashSet();
                        if (mesh.colors.Length != mesh.vertexCount || mesh.colors.Any(color => !colors.Contains(color)))
                            issues.Add("Battlefield contains vertex colors outside Palette.");
                    }
                }
            }
            finally
            {
                if (previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (opened)
                    EditorSceneManager.CloseScene(scene, true);
            }
            return issues;
        }

        private static bool UsesShader(Material material, string shaderName) =>
            material != null && material.shader != null && material.shader.name == shaderName;
    }
}

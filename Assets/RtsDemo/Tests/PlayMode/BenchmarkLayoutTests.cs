#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Units;
using Unity.Entities;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RtsDemo.Tests.PlayMode
{
    public class BenchmarkLayoutTests
    {
        const string ScenePath = "Assets/Scenes/Spectator.unity";
        Scene scene;
        RenderTexture hudTarget, cameraTarget;
        PanelSettings settings;
        float previousTimeScale;

        [UnitySetUp] public IEnumerator LoadSpectator()
        {
            previousTimeScale = Time.timeScale;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
            scene = SceneManager.GetSceneByPath(ScenePath);
        }

        [UnityTearDown] public IEnumerator UnloadSpectator()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            Object.Destroy(settings);
            Object.Destroy(hudTarget);
            Object.Destroy(cameraTarget);
            Time.timeScale = previousTimeScale;
        }

        [UnityTest] public IEnumerator LayoutAt2560By1600() => Audit(1600);
        [UnityTest] public IEnumerator LayoutAt2560By1440() => Audit(1440);

        T FindInScene<T>() where T : Component => scene.GetRootGameObjects()
            .SelectMany(o => o.GetComponentsInChildren<T>(true)).First();

        IEnumerator Audit(int height)
        {
            var bootstrap = FindInScene<SpectatorBootstrap>();
            var hud = FindInScene<SpectatorHudController>();
            var camera = FindInScene<Camera>();
            var panel = hud.GetComponent<PanelRenderer>();
            hudTarget = new RenderTexture(2560, height, 0);
            cameraTarget = new RenderTexture(2560, height, 24);
            hudTarget.Create();
            cameraTarget.Create();
            settings = Object.Instantiate(panel.panelSettings);
            settings.targetTexture = hudTarget;
            panel.panelSettings = settings;
            camera.targetTexture = cameraTarget;
            camera.aspect = 2560f / height;
            var config = MatchLaunchConfig.CreateDefault(4, MapPreset.TwinStraits, 42);
            bootstrap.LaunchMatch(config);
            var zoom = camera.GetComponent<StrategicZoomController>();
            Assert.That(zoom, Is.Not.Null);
            zoom.InputBlocked = true;
            var bounds = new Bounds(zoom.FocusPoint, zoom.FocusPoint * 2);
            using var query = bootstrap.ActiveWorld.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<StrategicZoomSingleton>());
            foreach (bool full in new[] { false, true })
            {
                zoom.SetZoom(full ? StrategicZoomMath.MinZoom : StrategicZoomMath.MaxZoom);
                yield return null;
                yield return null;
                Assert.That(hud.Root, Is.Not.Null);
                Assert.That(hud.Root.worldBound.width / hud.Root.worldBound.height, Is.EqualTo(2560f/height).Within(.005f));
                var layout = BenchmarkLayoutAudit.Layout(hud);
                Assert.That(layout.Passed, Is.True, string.Join(", ", layout.Errors));
                var framing = BenchmarkLayoutAudit.Framing(camera, query.GetSingleton<StrategicZoomSingleton>(), bounds, full);
                Assert.That(framing.Passed, Is.True, $"full={full} margin={framing.MinimumViewportMargin} iconPixels={framing.IconHeightPixels}");
                foreach (string team in new[] { "alpha", "bravo" })
                    for (int i = 0; i < 4; i++)
                        foreach (string resource in new[] { "mass", "secondary" })
                        {
                            var row = hud.Root.Q($"seat-card-{team}-{i}-{resource}-row");
                            var fill = hud.Root.Q($"seat-card-{team}-{i}-{resource}-fill");
                            Assert.That(fill, Is.Not.Null);
                            var r = fill.worldBound;
                            var b = row.worldBound;
                            Assert.That(r.height, Is.GreaterThan(0));
                            Assert.That(r.xMin >= b.xMin && r.xMax <= b.xMax && r.yMin >= b.yMin && r.yMax <= b.yMax, Is.True, fill.name);
                        }
            }

            hud.SetBootstrap(null);
            var finished = hud.LatestSnapshot;
            finished.Finished = true;
            finished.WinningTeam = 0;
            hud.ApplySnapshot(finished);
            yield return null;
            yield return null;
            var victory = BenchmarkLayoutAudit.Layout(hud, true);
            Assert.That(victory.Passed, Is.True, string.Join(", ", victory.Errors));
        }
    }
}
#endif

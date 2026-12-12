using System.Collections;
using System.IO;
using NUnit.Framework;
using RtsDemo.Presentation;
using Unity.Core;
using Unity.Entities;
using RtsDemo.Simulation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public class CoastPlayModeTests
    {
        private const int Width = 1600, Height = 900;
        private RenderTexture target;
        private Texture2D frame;
        private Camera view;
        private Scene scene;

        [UnityTest]
        public IEnumerator TwinStraitsSeparatesSunlitGrassShelfAndDeepChannel()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Rendered terrain requires a graphics device.");

            yield return SceneManager.LoadSceneAsync("Spectator", LoadSceneMode.Additive);
            scene = SceneManager.GetSceneByName("Spectator");
            SceneManager.SetActiveScene(scene);
            var spectator = Object.FindAnyObjectByType<SpectatorBootstrap>();
            view = Camera.main;
            var zoom = view.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = true;
            target = new RenderTexture(Width, Height, 24);
            frame = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            view.targetTexture = target;
            spectator.PlaybackState.IsPaused = true;
            spectator.LaunchMatch(MatchLaunchConfig.CreateDefault(1, seed: 42));
            yield return null;

            Capture("overview");
            // Known clear patches on the western shore at the B0 world elevations.
            Color grass = Sample(18, 4, 38);
            Color shelf = Sample(30, 3, 38);
            Color sea = Sample(52, 3, 38);
            TestContext.WriteLine($"grass {grass}, shelf {shelf}, sea {sea}");
            Assert.That(grass.g, Is.GreaterThan(.48f).And.GreaterThan(grass.b + .08f), "Sunlit grass");
            Assert.That(shelf.g, Is.GreaterThan(sea.g + .1f), "Turquoise shelf");
            Assert.That(sea.b, Is.GreaterThan(sea.g + .12f).And.GreaterThan(.45f), "Blue channel");

            // View the west bank from the channel. Foam should meet the cliff at WaterY.
            zoom.SetZoom(1);
            yield return null;
            view.orthographic = true;
            view.orthographicSize = 3;
            Aim(new Vector3(28, 3, 46), 22, -90, 10);
            Capture("waterline");
            Color foam = Sample(28.14f, 3, 46);
            TestContext.WriteLine($"foam {foam}");
            Assert.That(foam.r, Is.GreaterThan(.58f), "Foam along the western bank at WaterY");
            Color cliff = Sample(28, 3.5f, 46);
            Assert.That(cliff.b, Is.GreaterThan(cliff.r + .025f), "Cool rock above the waterline");

            view.orthographic = false;
            view.fieldOfView = 40;
            Aim(new Vector3(23, 4, 45), 7, -54, 12);
            Capture("shore");
            var sky = frame.GetPixel(Width / 2, Height - 30);
            Assert.That(sky.b, Is.GreaterThan(.65f).And.GreaterThan(sky.r + .09f), "Blue daylight above the bank");

            if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("RTS_COAST_CAPTURE")))
                yield break;

            Aim(new Vector3(20, 4, 61), 33, -56, 29);
            Capture("coast");
            Aim(new Vector3(14, 5, 62), 23, -60, 11);
            Capture("ramp");
            foreach (int tick in new[] { 960, 1080, 1800 })
            {
                Advance(spectator, tick);
                yield return null;
                yield return null;
                view.orthographic = false;
                Aim(new Vector3(18, 4, 53), 32, -29, 24);
                Capture("base-" + tick);
            }
        }

        // Step the active match to a repeatable instant independently of editor frame time.
        private static void Advance(SpectatorBootstrap spectator, int tick)
        {
            var world = spectator.ActiveWorld;
            var group = world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            var rate = group.RateManager;
            var time = world.Time;
            try
            {
                group.RateManager = null;
                var state = world.EntityManager.GetComponentData<MatchState>(spectator.ActiveMatch);
                while (state.Tick < tick && !state.Finished)
                {
                    world.SetTime(new TimeData((state.Tick + 1d) / MatchState.TickRate, 1f / MatchState.TickRate));
                    group.Update();
                    state = world.EntityManager.GetComponentData<MatchState>(spectator.ActiveMatch);
                }
                Assert.That(state.Tick, Is.EqualTo(tick));
            }
            finally
            {
                group.RateManager = rate;
                world.SetTime(time);
            }
        }

        private void Aim(Vector3 focus, float pitch, float yaw, float distance)
        {
            var rotation = Quaternion.Euler(pitch, yaw, 0);
            view.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * distance, rotation);
        }

        private Color Sample(float x, float y, float z)
        {
            var p = view.WorldToScreenPoint(new Vector3(x, y, z));
            var samples = frame.GetPixels(Mathf.RoundToInt(p.x) - 3, Mathf.RoundToInt(p.y) - 3, 7, 7);
            Color sum = default;
            foreach (var c in samples) sum += c;
            return sum / samples.Length;
        }

        private void Capture(string name)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(view, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                string folder = System.Environment.GetEnvironmentVariable("RTS_COAST_CAPTURE");
                if (string.IsNullOrEmpty(folder)) return;
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), frame.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; }
        }

        [UnityTearDown]
        public IEnumerator Unload()
        {
            if (view) view.targetTexture = null;
            if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            if (target) Object.Destroy(target);
            if (frame) Object.Destroy(frame);
            Time.timeScale = 1;
        }
    }
}

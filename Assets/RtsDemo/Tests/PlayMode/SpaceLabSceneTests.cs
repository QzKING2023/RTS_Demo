#if UNITY_EDITOR
using System.Collections;
using System.IO;
using NUnit.Framework;
using RtsDemo.SpaceLab;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace RtsDemo.Tests.PlayMode
{
    public class SpaceLabSceneTests
    {
        const string Path = "Assets/Scenes/SpaceLab.unity";
        Scene scene;
        RenderTexture target;

        [UnityTearDown]
        public IEnumerator Close()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            if (target)
            {
                target.Release();
                Object.Destroy(target);
            }
        }

        [UnityTest]
        public IEnumerator SameTickFromBothViewsThenReplayAndReopen()
        {
            for (int i = 0; i < 2; i++)
            {
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Path, new LoadSceneParameters(LoadSceneMode.Additive));
                scene = SceneManager.GetSceneByPath(Path);
                var lab = scene.GetRootGameObjects()[0].GetComponent<SpaceLabController>();
                yield return null;
                Assert.That(lab.Trial.Tick, Is.Zero);
                if (i == 1) yield break;

                if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                {
                    target = new RenderTexture(1600, 900, 24);
                    target.Create();
                    lab.GetComponent<PanelRenderer>().panelSettings.targetTexture = target;
                }
                lab.Seek(160);
                var expected = lab.Trial.Pose.Center;
                Assert.That(expected.y, Is.EqualTo(6.3f).Within(.001f));
                yield return Capture(lab, "ramp");
                Assert.That(lab.Trial.Tick, Is.EqualTo(160));
                Assert.That(lab.Trial.Pose.Center, Is.EqualTo(expected));
                Assert.That(lab.Root.Q<Label>("sim").text, Does.Contain("6.30"));
                Assert.That(lab.Root.Q<Label>("view").text, Does.Contain("6.30"));
                lab.SetRise(4);
                Assert.That(lab.Trial.Tick, Is.EqualTo(160));
                Assert.That(lab.Trial.Pose.Elevation, Is.EqualTo(7.3f).Within(.001f));
                lab.ResetTrial();
                Assert.That(lab.Trial.Tick, Is.Zero);
                lab.Seek(160);
                Assert.That(lab.Trial.Pose.Center, Is.EqualTo(expected));
                yield return SceneManager.UnloadSceneAsync(scene);
            }
        }

        [UnityTest]
        public IEnumerator ClearanceCasesPauseAtTheSameInputAndRestore()
        {
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(Path, new LoadSceneParameters(LoadSceneMode.Additive));
            scene = SceneManager.GetSceneByPath(Path);
            var lab = scene.GetRootGameObjects()[0].GetComponent<SpaceLabController>();
            yield return null;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                target = new RenderTexture(1600, 900, 24);
                target.Create();
                lab.GetComponent<PanelRenderer>().panelSettings.targetTexture = target;
            }
            lab.Select(LabCase.Coast);
            lab.Seek(80);
            var baseline = lab.Trial.Pose.Center;
            yield return Capture(lab, "coast");
            lab.Toggle(LabOptions.Tight);
            Assert.That(lab.Trial.Tick, Is.EqualTo(80));
            Assert.That(lab.Trial.HoldTick, Is.EqualTo(22));
            lab.Seek(22);
            yield return Capture(lab, "coast-hold");
            lab.ResetTrial();
            lab.Seek(80);
            Assert.That(lab.Trial.Pose.Center, Is.EqualTo(baseline));
            lab.Select(LabCase.Channel);
            lab.SeekMinimum();
            Assert.That(lab.Trial.Tick, Is.EqualTo(10));
            Assert.That(lab.Root.Q<Label>("above").text, Does.Contain("0.125"));
            yield return Capture(lab, "minimum");
            lab.Seek(24);
            Assert.That(lab.Trial.AtGoal);
            yield return Capture(lab, "shortcut");
            lab.Toggle(LabOptions.Deep);
            Assert.That(lab.Trial.AtGoal, Is.False);
            lab.Seek(45);
            Assert.That(lab.Trial.AtGoal);
            yield return Capture(lab, "bypass");
            lab.Toggle(LabOptions.Closed);
            Assert.That(lab.Trial.AtGoal, Is.False);
            yield return Capture(lab, "closed");
            lab.Toggle(LabOptions.Deep);
            lab.Toggle(LabOptions.Tight);
            lab.Seek(10);
            yield return Capture(lab, "bed");
            lab.Select(LabCase.Shoal);
            lab.Toggle(LabOptions.Deep);
            lab.Seek(4);
            yield return Capture(lab, "shoal");
            foreach (var pair in new[] { LabCase.AirPair, LabCase.DivePair })
            {
                lab.Select(pair);
                lab.Seek(1);
                Assert.That(lab.Trial.AtGoal);
                yield return Capture(lab, pair + "-pass");
                lab.Toggle(LabOptions.Same);
                Assert.That(lab.Trial.AtGoal, Is.False);
                yield return Capture(lab, pair + "-same");
                lab.Toggle(LabOptions.Same);
                lab.Toggle(LabOptions.Tight);
                Assert.That(lab.Trial.AtGoal, Is.False);
                yield return Capture(lab, pair + "-tight");
                lab.Toggle(LabOptions.Spawn);
                Assert.That(lab.Trial.Tick, Is.Zero);
                yield return Capture(lab, pair + "-spawn");
                lab.ResetTrial();
                lab.Seek(1);
                Assert.That(lab.Trial.AtGoal);
            }
        }

        IEnumerator Capture(SpaceLabController lab, string name)
        {
            var tick = lab.Trial.Tick;
            var center = lab.Trial.Pose.Center;
            foreach (bool side in new[] { false, true })
            {
                lab.SetSide(side);
                yield return null;
                yield return null;
                Assert.That(lab.Trial.Tick, Is.EqualTo(tick));
                Assert.That(lab.Trial.Pose.Center, Is.EqualTo(center));
                if (!target) continue;
                var before = RenderTexture.active;
                var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                try
                {
                    RenderTexture.active = target;
                    frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    Directory.CreateDirectory("Logs/SpaceLab");
                    File.WriteAllBytes($"Logs/SpaceLab/{name}-{(side ? "side" : "plan")}.png", frame.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.active = before;
                    Object.Destroy(frame);
                }
            }
        }
    }
}
#endif

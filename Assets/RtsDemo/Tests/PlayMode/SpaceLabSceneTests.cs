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

        IEnumerator Capture(SpaceLabController lab, string name)
        {
            foreach (bool side in new[] { false, true })
            {
                lab.SetSide(side);
                yield return null;
                yield return null;
                if (!target) continue;
                var before = RenderTexture.active;
                var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
                try
                {
                    RenderTexture.active = target;
                    frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    File.WriteAllBytes($"Temp/{name}-{(side ? "side" : "plan")}.png", frame.EncodeToPNG());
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

#if UNITY_EDITOR
using System.Collections;
using System.IO;
using NUnit.Framework;
using RtsDemo.Presentation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public class LobeGuardPlayModeTests
    {
        [UnityTest]
        public IEnumerator Engagement() => FixedEngagement.Check(311);

        [UnityTest]
        public IEnumerator TheFirstSporeLiftsFromTheMovingMantleAndClearsItsSilhouette()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Inspecting the visible gap requires a graphics device.");
            using var duel = new FixedEngagement();
            duel.Launch(311, 311);
            yield return null;
            var model = duel.Model(duel.Right);
            var effects = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            Vector3 Spore() => effects.BodyMatrix(4, 0).MultiplyPoint3x4(Vector3.zero);
            var view = duel.View;
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            var folder = System.Environment.GetEnvironmentVariable("B1_CAPTURE_DIR");
            try
            {
                view.targetTexture = target;
                if (!string.IsNullOrEmpty(folder))
                {
                    yield return Frame(4, "lead", true);
                    yield return Frame(11, "follow", true);
                }
                yield return Frame(15, "bud");
                Assert.That(effects.SporeCount(4), Is.EqualTo(1));
                Assert.That(Vector3.Distance(Spore(), model.EffectOrigin.position), Is.LessThan(.001f));
                yield return Frame(17, "gap");
                CheckGap();
                yield return Frame(18, "gap", true);
                CheckGap();
                if (!string.IsNullOrEmpty(folder))
                    yield return Frame(40, "collapse");
            }
            finally
            {
                view.targetTexture = null;
                Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }

            IEnumerator Frame(uint tick, string action, bool above = false)
            {
                while (duel.Tick < tick) duel.Step();
                yield return null;
                view.orthographic = true;
                view.orthographicSize = above ? 2.8f : 1.25f;
                view.transform.rotation = Quaternion.Euler(above ? 74 : 22, 0, 0);
                view.transform.position = model.transform.position - view.transform.forward * 9;
                yield return null;
                duel.CaptureFrame(target, pixels);
                if (!string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllBytes(Path.Combine(folder, $"311-{action}-{tick}.png"), pixels.EncodeToPNG());
                }
            }

            void CheckGap()
            {
                // Look along the projected flight direction. Compare with the same patch of
                // meadow beside the shot so this check tolerates changes to sunlight and tint.
                Assert.That(effects.SporeCount(4), Is.EqualTo(1));
                var shot = view.WorldToScreenPoint(Spore());
                var body = view.WorldToScreenPoint(model.transform.position);
                Vector4 Sample(Vector3 p) => pixels.GetPixel(Mathf.RoundToInt(p.x), Mathf.RoundToInt(p.y));
                var grass = Sample(shot - Vector3.right * 145);
                Assert.That(Vector4.Distance(Sample(shot), grass), Is.GreaterThan(.18f));
                int clear = 0;
                for (int i = 1; i < 50; i++)
                {
                    var p = Vector3.Lerp(shot, body, i / 100f);
                    clear = Vector4.Distance(Sample(p), grass) < .1f ? clear + 1 : 0;
                    if (clear >= 3) break;
                }
                Assert.That(clear, Is.GreaterThanOrEqualTo(3), "Meadow visible between the spore and mantle");
            }
        }
    }
}
#endif

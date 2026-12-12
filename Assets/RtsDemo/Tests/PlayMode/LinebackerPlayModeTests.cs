#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Units;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.PlayMode
{
    public class LinebackerPlayModeTests
    {
        [UnityTest]
        public IEnumerator Engagement() => FixedEngagement.Check(111);

        [UnityTest]
        public IEnumerator PausedRoundTripThroughFullMapRestoresRecoilAndTheEmissionSide()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.SetView(SpectatorView.Near);
            yield return null;
            while (duel.Tick < 15) duel.Step();
            yield return null;
            var model = duel.Model(duel.Right);
            Assert.That(model.Motion.Fire, Is.EqualTo(1));
            var tip = model.EffectOrigin.position;
            float side = model.transform.InverseTransformPoint(tip).x;
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            Assert.That(duel.Model(duel.Right), Is.Null);
            zoom.SetView(SpectatorView.Near);
            yield return null;
            model = duel.Model(duel.Right);
            Assert.That(model.Motion.Fire, Is.EqualTo(1));
            Assert.That(model.EffectOrigin.position, Is.EqualTo(tip));
            var effects = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            Assert.That(effects.TracerCount, Is.EqualTo(2));
            float Distance(int n) => Vector3.Distance(tip, effects.BodyMatrix(4, n).MultiplyPoint3x4(Vector3.zero));
            Assert.That(Mathf.Min(Distance(0), Distance(1)), Is.LessThan(.001f));

            while (model.Motion.ShotTick == 15 && duel.Tick < 40)
            {
                duel.Step();
                yield return null;
            }
            Assert.That(model.Motion.ShotNumber, Is.EqualTo(2));
            Assert.That(side * model.transform.InverseTransformPoint(model.EffectOrigin.position).x, Is.LessThan(0));
        }

        [UnityTest]
        public IEnumerator ConsecutiveShotsAlternateVisibleTipsAcrossAChangeOfScale()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 111);
            yield return null;
            var model = duel.Model(duel.Right);
            var effects = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            float firstSide = 0;
            for (int shot = 1; shot <= 2; shot++)
            {
                while (model.Motion.ShotNumber < shot && duel.Tick < 40)
                {
                    duel.Step();
                    yield return null;
                    if (duel.Tick == 14)
                    {
                        Capture(duel, duel.Model(duel.Left), "cyan", 206);
                        Capture(duel, model, "side", 26);
                        Capture(duel, model, "plan", 0, 78);
                    }
                }
                Assert.That(model.Motion.ShotTick, Is.EqualTo(duel.Tick));
                Assert.That(effects.FlashCount, Is.EqualTo(2));
                Assert.That(effects.TracerCount, Is.EqualTo(2));
                var tip = model.EffectOrigin.position;
                float Distance(int n) => Vector3.Distance(tip, effects.BodyMatrix(4, n).MultiplyPoint3x4(Vector3.zero));
                Assert.That(Mathf.Min(Distance(0), Distance(1)), Is.LessThan(.001f));
                float side = model.transform.InverseTransformPoint(tip).x;
                Capture(duel, model, "tip", 10);
                Capture(duel, model, "overhead", 0, 86);
                if (shot == 1)
                {
                    firstSide = side;
                    var scale = duel.Manager.GetComponentData<UnitVisualState>(duel.Right);
                    scale.VisualScale = .8f;
                    duel.Manager.SetComponentData(duel.Right, scale);
                }
                else Assert.That(side * firstSide, Is.LessThan(0), "Fire from the other side of the hull");
            }
        }

        private static void Capture(FixedEngagement duel, UnitAppearance model, string view, float yaw, float pitch = 23)
        {
            var folder = Environment.GetEnvironmentVariable("B1_CAPTURE_DIR");
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            var camera = duel.View;
            var position = camera.transform.position;
            var rotation = camera.transform.rotation;
            var size = camera.orthographicSize;
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                camera.targetTexture = target;
                camera.transform.rotation = Quaternion.Euler(pitch, yaw, 0);
                camera.transform.position = model.transform.position - camera.transform.forward * 9;
                camera.orthographicSize = 1.24f;
                duel.CaptureFrame(target, pixels);
                File.WriteAllBytes(Path.Combine(folder, $"111-{view}-{duel.Tick}.png"), pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                camera.orthographicSize = size;
                camera.transform.SetPositionAndRotation(position, rotation);
                Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
#endif

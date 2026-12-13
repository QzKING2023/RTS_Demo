#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using RtsDemo.Units;
using NUnit.Framework;
using RtsDemo.Simulation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.PlayMode
{
    public sealed class DartPlayModeTests
    {
        [UnityTest]
        public IEnumerator Engagement() => FixedEngagement.Check(214);

        [UnityTest]
        public IEnumerator TheBeamSpansItsTargetImmediatelyAndKeepsItsWidthAcrossViews() => CheckBeam(false);

        [UnityTest]
        public IEnumerator NewlyIdentifiedDartCannotRevealAnEarlierBeam() => CheckBeam(true);

        private static IEnumerator CheckBeam(bool gap)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Camera readback requires a graphics device.");

            using var duel = new FixedEngagement();
            duel.Launch(214, 111);
            yield return null;
            yield return null;
            while (duel.Tick < 30 && duel.Manager.GetBuffer<LaserLance>(duel.Match).Length == 0)
                duel.Step();
            yield return null;
            var dart = duel.Model(duel.Left);
            var shots = duel.Manager.GetBuffer<LaserLance>(duel.Match);
            Assert.That(shots.Length, Is.EqualTo(1));
            var shot = shots[0];
            Assert.That(shot.Tick, Is.EqualTo(duel.Tick));
            Assert.That(shot.SourceId, Is.EqualTo(duel.Manager.GetComponentData<SimId>(duel.Left).Value));
            Assert.That(shot.HitId, Is.EqualTo(duel.Manager.GetComponentData<SimId>(duel.Right).Value));
            void CheckBravoSight()
            {
                Assert.That(duel.Manager.GetComponentData<UnitSeatTeam>(duel.Right).TeamIndex, Is.EqualTo(1));
                Assert.That(duel.Manager.GetComponentData<TeamIntel>(duel.Left).Team1.Mask & IntelMask.Optical,
                    Is.EqualTo(IntelMask.Optical));
            }
            CheckBravoSight();
            Assert.That(dart.Motion.ShotTick, Is.EqualTo(shot.Tick));
            Assert.That(dart.Motion.ShotNumber, Is.EqualTo(1));
            var tip = dart.EffectOrigin.position;
            Vector3 middle = (tip + (Vector3)shot.End) / 2;
            Assert.That(Vector3.Angle(dart.EffectOrigin.forward, middle - tip), Is.LessThan(6));

            var view = duel.View;
            var target = RenderTexture.GetTemporary(960, 540, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                view.targetTexture = target;
                var folder = Environment.GetEnvironmentVariable("B1_CAPTURE_DIR");
                if (!gap && !string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                    view.orthographic = true;
                    view.orthographicSize = 1.13f;
                    foreach (int pitch in new[] { 26, 82 })
                    {
                        view.transform.rotation = Quaternion.Euler(pitch, pitch == 26 ? -35 : 0, 0);
                        view.transform.position = dart.transform.position - view.transform.forward * 8;
                        yield return null;
                        duel.CaptureFrame(target, pixels);
                        File.WriteAllBytes(Path.Combine(folder, $"214-cyan-{pitch}-{duel.Tick}.png"), pixels.EncodeToPNG());
                    }
                }
                view.orthographicSize = 3.3f;
                view.fieldOfView = 36;
                view.transform.rotation = Quaternion.Euler(23, 0, 0);
                view.transform.position = middle - view.transform.forward * 11;
                foreach (bool orthographic in new[] { true, false })
                {
                    view.orthographic = orthographic;
                    yield return null;
                    Assert.That(BeamWidth(), Is.InRange(2, 4), $"Three pixels at midpoint, orthographic={orthographic}");
                }
                var playback = duel.Spectator.PlaybackState;
                playback.Speed = 4;
                playback.ApplyTimeScale();
                yield return null;
                Assert.That(dart.EffectOrigin.position, Is.EqualTo(tip));
                Assert.That(BeamWidth(), Is.InRange(2, 4));
                if (gap)
                {
                    // Omit one endpoint from Bravo's optical picture during launch.
                    // The current omniscient observer can still see the beam.
                    duel.Manager.SetComponentData(duel.Left, default(TeamIntel));
                    playback.ApplyObserverIntel(duel.Manager);
                    Assert.That(playback.ObserverTeamIndex, Is.EqualTo(-1));
                }
                playback.IsPaused = false;
                playback.ApplyTimeScale();
                duel.Step();
                yield return null;
                int width = BeamWidth();
                Assert.That(width, Is.InRange(2, 4));
                Assert.That(dart.Motion.ShotNumber, Is.EqualTo(1));
                Assert.That(duel.Tick, Is.EqualTo(shot.Tick + 1));
                CheckBravoSight();
                var fire = dart.Motion.Fire;
                Assert.That(fire, Is.GreaterThan(0).And.LessThan(1));
                playback.IsPaused = true;
                playback.ApplyTimeScale();
                playback.ObserverTeamIndex = 1;
                playback.ApplyObserverIntel(duel.Manager);
                yield return null;
                CheckBravoSight();
                Assert.That(duel.Manager.GetBuffer<LaserLance>(duel.Match)[0].ShotId, Is.EqualTo(shot.ShotId));
                var observed = duel.Model(duel.Left);
                Assert.That(observed, Is.Not.Null);
                Assert.That(observed.Motion.Fire, Is.LessThanOrEqualTo(gap ? 0 : fire), "No new firing impulse");
                Assert.That(observed.Motion.ShotNumber, Is.LessThanOrEqualTo(gap ? 0 : 1));
                Assert.That(BeamWidth(), Is.EqualTo(gap ? 0 : width));
                var identified = duel.Manager.GetComponentData<TeamIntel>(duel.Left);
                duel.Manager.SetComponentData(duel.Left, default(TeamIntel));
                yield return null;
                Assert.That(duel.Model(duel.Left), Is.Null);
                duel.Manager.SetComponentData(duel.Left, identified);
                yield return null;
                Assert.That(duel.Model(duel.Left).Motion.Fire, Is.Zero);
                Assert.That(BeamWidth(), Is.Zero);
            }
            finally
            {
                view.targetTexture = null;
                Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }

            // The cyan beam crosses open ground at the center of the frame.
            int BeamWidth()
            {
                duel.CaptureFrame(target, pixels);
                int count = 0;
                for (int y = target.height / 2 - 20; y <= target.height / 2 + 20; y++)
                {
                    Color32 c = pixels.GetPixel(target.width / 2, y);
                    if (c.r < 55 && c.g > 175 && c.b > 200) count++;
                }
                return count;
            }
        }
    }
}
#endif

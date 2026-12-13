#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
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
        public IEnumerator PausedBeamSurvivesDetailChanges()
        {
            using var duel = new FixedEngagement();
            duel.Launch(214, 214);
            var camera = duel.View;
            var zoom = camera.GetComponent<StrategicZoomController>();
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var panel = new GameObject("Dart comparison");
            var folder = Environment.GetEnvironmentVariable("B3_DART_DIR");
            var pixels = string.IsNullOrEmpty(folder) ? null : new Texture2D(1280, 720, TextureFormat.RGB24, false);
            int frame = 0;
            void Save(string view)
            {
                if (pixels == null) return;
                Directory.CreateDirectory(folder);
                var label = $"{frame++:D3}-{view}";
                duel.CaptureFrame(target, pixels);
                File.WriteAllBytes(Path.Combine(folder, label + ".png"), pixels.EncodeToPNG());
                foreach (var unit in new[] { duel.Left, duel.Right })
                {
                    if (!zoom.Projections.TryGetValue(unit, out var item)) continue;
                    File.AppendAllText(Path.Combine(folder, "frames.csv"), FormattableString.Invariant(
                        $"{label},{duel.Tick},{item.SimId},{item.ModelPixels:F2},{item.Detail},{item.Anchor.x:F1},{item.Anchor.y:F1}\n"));
                }
            }

            try
            {
                camera.targetTexture = target;
                var hud = panel.AddComponent<RtsDemo.Presentation.UI.SpectatorHudController>();
                hud.SetBootstrap(duel.Spectator);
                yield return null;
                var midpoint = (duel.Model(duel.Left).transform.position + duel.Model(duel.Right).transform.position) / 2;
                camera.transform.rotation = Quaternion.Euler(8, 72, 0);
                camera.transform.position = midpoint - camera.transform.forward * 15;
                yield return null;
                Save("pair");
                Assert.That(zoom.Projections[duel.Left].Detail, Is.EqualTo(UnitDetail.Lod0));
                Assert.That(zoom.Projections[duel.Right].Detail, Is.EqualTo(UnitDetail.Lod1));
                Assert.That(camera.pixelRect.Contains(zoom.Projections[duel.Left].Anchor), Is.True);
                Assert.That(camera.pixelRect.Contains(zoom.Projections[duel.Right].Anchor), Is.True);

                zoom.SetView(SpectatorView.Near);
                var trace = new System.Collections.Generic.List<TickDigest>();
                void Advance()
                {
                    duel.Step();
                    trace.Add(TickDigest.Capture(duel.Manager, duel.Match));
                }
                while (duel.Tick < 30 && duel.Manager.GetBuffer<LaserLance>(duel.Match).Length == 0)
                {
                    Advance();
                    yield return null;
                    Save("approach");
                }
                var dart = duel.Model(duel.Left);
                Assert.That(dart.Motion.Fire, Is.EqualTo(1));
                var motion = dart.Motion;
                var tip = dart.EffectOrigin.position;
                var center = dart.transform.position;
                foreach (bool common in new[] { false, true })
                {
                    if (common) hud.ToggleCommonColor();
                    var levels = new System.Collections.Generic.HashSet<UnitDetail>();
                    foreach (int distance in new[] { 8, 17, 38, 0, 38, 17, 8 })
                    {
                        if (distance == 0) zoom.SetView(SpectatorView.FullMap);
                        else
                        {
                            zoom.SetView(SpectatorView.Near);
                            camera.transform.rotation = Quaternion.Euler(16, 0, 0);
                            camera.transform.position = center - camera.transform.forward * distance;
                        }
                        yield return null;
                        Save(common ? "common" : "seat");
                        var item = zoom.Projections[duel.Left];
                        levels.Add(item.Detail);
                        var model = duel.Model(duel.Left);
                        Assert.That(item.SymbolBounds.width > 0, Is.EqualTo(model == null));
                        if (model == null) continue;
                        Assert.That(model.Motion, Is.EqualTo(motion));
                        Assert.That(model.EffectOrigin.position, Is.EqualTo(tip));
                    }
                    Assert.That(levels.Count, Is.EqualTo(4));
                }

                hud.ToggleCommonColor();
                zoom.SetView(SpectatorView.Near);
                while (duel.Tick < 80)
                {
                    Advance();
                    yield return null;
                    if (!zoom.Projections.ContainsKey(duel.Right)) break;
                    if (duel.Tick <= motion.ShotTick + 3) Save("release");
                }
                Save("death");
                Assert.That(zoom.Projections.ContainsKey(duel.Right), Is.False);
                duel.Launch(214, 214, Array.Empty<UnitAppearance>());
                var control = new System.Collections.Generic.List<TickDigest>();
                foreach (var _ in trace)
                {
                    duel.Step();
                    control.Add(TickDigest.Capture(duel.Manager, duel.Match));
                }
                Assert.That(TickDigest.FirstDifference(trace, control), Is.Null);

                duel.Launch(214, 214);
                var map = duel.Spectator.CurrentConfig.BuildMap();
                int index = Array.FindIndex(map.Cells.ToArray(), c =>
                    c.Tier == ElevationTier.Plains && c.Ramp != RampDirection.None);
                var cell = new Unity.Mathematics.int2(index % map.Size.x, index / map.Size.x);
                duel.Place(duel.Right, cell, cell + MapSymmetryTransform.Offset(map[cell].Ramp));
                yield return null;
                duel.Step(.5f);
                yield return null;
                var climbing = duel.Model(duel.Right);
                var slope = climbing.Motion;
                camera.transform.rotation = Quaternion.Euler(14, 30, 0);
                foreach (int distance in new[] { 8, 17, 38 })
                {
                    camera.transform.position = climbing.transform.position - camera.transform.forward * distance;
                    yield return null;
                    Save("ramp");
                    Assert.That(climbing.Motion, Is.EqualTo(slope));
                }
            }
            finally
            {
                camera.targetTexture = null;
                Object.DestroyImmediate(panel);
                if (pixels != null) Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator WheelRoundTripKeepsTheFollowedDart()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(214, 214);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            yield return input.Click(zoom.Projections[duel.Right].DisplayCenter);
            yield return input.Click(zoom.Projections[duel.Right].DisplayCenter);
            yield return input.WheelRoundTrip(duel.View.pixelRect.center, zoom, duel.Right);
            Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Right));
        }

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
                SaveObserver("all");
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
                SaveObserver("bravo");
                var identified = duel.Manager.GetComponentData<TeamIntel>(duel.Left);
                duel.Manager.SetComponentData(duel.Left, default(TeamIntel));
                yield return null;
                Assert.That(duel.Model(duel.Left), Is.Null);
                Assert.That(BeamWidth(), Is.Zero);
                SaveObserver("lost");
                duel.Manager.SetComponentData(duel.Left, identified);
                yield return null;
                Assert.That(duel.Model(duel.Left).Motion.Fire, Is.Zero);
                Assert.That(BeamWidth(), Is.Zero);
                SaveObserver("regained");
            }
            finally
            {
                view.targetTexture = null;
                Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }

            void SaveObserver(string name)
            {
                var folder = Environment.GetEnvironmentVariable("B3_DART_DIR");
                if (string.IsNullOrEmpty(folder)) return;
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, $"{(gap ? "gap" : "continuous")}-{duel.Tick}-{name}.png");
                File.WriteAllBytes(path, pixels.EncodeToPNG());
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

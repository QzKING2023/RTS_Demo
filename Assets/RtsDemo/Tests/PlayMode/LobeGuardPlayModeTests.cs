#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine.UIElements;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public class LobeGuardPlayModeTests
    {
        [UnityTest]
        public IEnumerator MantleAcrossDistancesAndIdentificationGaps()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(311, 311);
            var camera = duel.View;
            var zoom = camera.GetComponent<StrategicZoomController>();
            var folder = System.Environment.GetEnvironmentVariable("B3_LOBE_DIR");
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            var pixels = string.IsNullOrEmpty(folder) ? null : new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var panel = new GameObject("Lobe Guard HUD");
            var playback = duel.Spectator.PlaybackState;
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
                    File.AppendAllText(Path.Combine(folder, "frames.csv"), System.FormattableString.Invariant(
                        $"{label},{duel.Tick},{zoom.ZoomPercent:F3},{item.SimId},{item.ModelPixels:F2},{item.Detail},{item.Anchor.x:F1},{item.Anchor.y:F1},{playback.CommonColor}\n"));
                }
            }

            try
            {
                camera.targetTexture = target;
                zoom.SetView(SpectatorView.Near);
                yield return null;
                var left = duel.Model(duel.Left);
                var right = duel.Model(duel.Right);
                var midpoint = (left.transform.position + right.transform.position) / 2;
                camera.transform.rotation = Quaternion.Euler(8, 72, 0);
                camera.transform.position = midpoint - camera.transform.forward * 19;
                yield return null;
                Save("pair");
                Assert.That(left.Detail, Is.EqualTo(UnitDetail.Lod0));
                Assert.That(right.Detail, Is.EqualTo(UnitDetail.Lod1));

                var trace = new List<TickDigest>();
                void Advance()
                {
                    duel.Step();
                    trace.Add(TickDigest.Capture(duel.Manager, duel.Match));
                }
                zoom.SetView(SpectatorView.Near);
                while (duel.Tick < 17)
                {
                    Advance();
                    yield return null;
                    if (duel.Tick > 4 && duel.Tick != 11 && duel.Tick < 15) continue;
                    var motion = right.Motion;
                    Save("flow");
                    zoom.SetZoom(.54f);
                    yield return null;
                    Save("flow");
                    Assert.That(right.Motion, Is.EqualTo(motion));
                    zoom.SetView(SpectatorView.Near);
                    yield return null;
                }
                panel.SetActive(false);
                var renderer = panel.AddComponent<PanelRenderer>();
                const string ui = "Assets/RtsDemo/Presentation/UI/";
                renderer.panelSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(ui + "SpectatorPanelSettings.asset");
                renderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ui + "SpectatorHud.uxml");
                var hud = panel.AddComponent<SpectatorHudController>();
                panel.SetActive(true);
                hud.SetBootstrap(duel.Spectator);
                yield return null;
                foreach (bool common in new[] { false, true })
                {
                    if (common) hud.ToggleCommonColor();
                    zoom.InputBlocked = true; // HUD binding restores live camera controls.
                    foreach (float pitch in new[] { 16f, 84f })
                    {
                        camera.transform.rotation = Quaternion.Euler(pitch, 0, 0);
                        var details = new List<UnitDetail>();
                        foreach (float distance in new[] { 10f, 24f, 49f })
                        {
                            camera.transform.position = right.transform.position - camera.transform.forward * distance;
                            yield return null;
                            Assert.That(camera.transform.eulerAngles.x, Is.EqualTo(pitch).Within(.01f));
                            Save(pitch == 16 ? "side" : "plan");
                            details.Add(right.Detail);
                        }
                        Assert.That(details, Is.EqualTo(new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 }));
                    }
                }
                hud.ToggleCommonColor();
                Object.DestroyImmediate(panel);
                var overlap = new List<UnitDetail>();
                foreach (float value in new[] { 1f, .7f, .6f, .55f, .52f, .50f, .48f, .46f, .15f, .46f, .48f, .50f, .52f, .55f, 1f })
                {
                    zoom.SetZoom(value);
                    yield return null;
                    Save("reverse");
                    if (value == .50f) overlap.Add(zoom.Projections[duel.Right].Detail);
                }
                Assert.That(overlap, Is.EqualTo(new[] { UnitDetail.Lod1, UnitDetail.Lod2 }));
                right = duel.Model(duel.Right);
                bool hit = false, death = false;
                while (duel.Tick < 80 && right != null)
                {
                    Advance();
                    yield return null;
                    if (right == null) break;
                    var action = right.Motion;
                    if (action.Hit > 0 && !hit || action.Death > 0 && !death)
                    {
                        hit |= action.Hit > 0;
                        death |= action.Death > 0;
                        foreach (float value in new[] { 1f, .62f, .54f, 1f })
                        {
                            zoom.SetZoom(value);
                            yield return null;
                            Save(action.Death > 0 ? "death" : "hit");
                            Assert.That(right.Motion, Is.EqualTo(action));
                        }
                    }
                }
                Assert.That(hit && death, Is.True);
                duel.Launch(311, 311, System.Array.Empty<UnitAppearance>());
                var control = new List<TickDigest>();
                foreach (var _ in trace)
                {
                    duel.Step();
                    control.Add(TickDigest.Capture(duel.Manager, duel.Match));
                }
                Assert.That(TickDigest.FirstDifference(trace, control), Is.Null);

                duel.Launch(111, 311, UnitAppearance.LoadDefaults().Where(p => p.UnitId == 311).ToArray());
                yield return null;
                while (duel.Tick < 17) duel.Step();
                yield return null;
                zoom.SetZoom(.62f);
                yield return null;
                Save("legacy");
                Assert.That(zoom.Projections[duel.Left].Detail, Is.EqualTo(UnitDetail.Legacy));
                zoom.InputBlocked = false;
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
                yield return input.Click(zoom.Projections[duel.Right].DisplayCenter);
                yield return input.Click(zoom.Projections[duel.Right].DisplayCenter);
                yield return input.WheelRoundTrip(camera.pixelRect.center, zoom, duel.Right);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Right));
                Save("follow");
                duel.Manager.SetComponentData(duel.Right, default(TeamIntel));
                playback.ObserverTeamIndex = 0;
                playback.ApplyObserverIntel(duel.Manager);
                yield return null;
                Save("loss");
                Assert.That(zoom.Projections.ContainsKey(duel.Right), Is.False);
                playback.ObserverTeamIndex = 1;
                playback.ApplyObserverIntel(duel.Manager);
                yield return null;
                Save("return");
                Assert.That(zoom.SelectedUnit, Is.Not.EqualTo(duel.Right));
                Assert.That(zoom.FollowedUnit, Is.Not.EqualTo(duel.Right));
                Assert.That(duel.Model(duel.Right).Motion.ShotNumber, Is.Zero);
                Assert.That(duel.Model(duel.Right).Motion.Speed, Is.Zero);
            }
            finally
            {
                if (panel != null) Object.DestroyImmediate(panel);
                camera.targetTexture = null;
                if (pixels != null) Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator ZoomKeepsTheMantleInPhaseAndTheDetachedSporeInFlight()
        {
            using var duel = new FixedEngagement();
            duel.Launch(311, 311);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var effects = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            Vector3 Spore() => effects.BodyMatrix(4, 0).MultiplyPoint3x4(Vector3.zero);
            var target = RenderTexture.GetTemporary(1280, 720, 24);
            try
            {
                duel.View.targetTexture = target;
                zoom.SetView(SpectatorView.Near);
                yield return null;
                for (int tick = 1; tick <= 18; tick++)
                {
                    duel.Step();
                    yield return null;
                    if (tick < 15) continue;
                    var right = duel.Model(duel.Right);
                    var motion = right.Motion;
                    var tip = right.EffectOrigin.position;
                    var shot = Spore();
                    if (tick == 15) Assert.That(Vector3.Distance(shot, tip), Is.LessThan(.001f));
                    if (tick >= 17) Assert.That(Vector3.Distance(shot, tip), Is.GreaterThan(.1f));
                    var levels = new HashSet<UnitDetail>();
                    foreach (float value in new[] { 1f, .74f, .66f, .58f, .5f, .47f, .41f, .15f, .41f, .47f, .5f, .66f, 1f })
                    {
                        zoom.SetZoom(value);
                        yield return null;
                        var item = zoom.Projections[duel.Right];
                        Assert.That(item.Detail, Is.Not.EqualTo(UnitDetail.Legacy), $"Tick {tick}, zoom {value}, {item.ModelPixels}px");
                        levels.Add(item.Detail);
                        var current = duel.Model(duel.Right);
                        if (item.Detail == UnitDetail.Symbol)
                        {
                            Assert.That(current, Is.Null);
                            Assert.That(item.SymbolBounds.width, Is.Positive);
                            continue;
                        }
                        Assert.That(current.Motion, Is.EqualTo(motion));
                        Assert.That(current.EffectOrigin.position, Is.EqualTo(tip));
                        if (value <= StrategicZoomMath.BlendEndZoom) continue;
                        Assert.That(effects.SporeCount(4), Is.EqualTo(1));
                        Assert.That(Spore(), Is.EqualTo(shot));
                    }
                    Assert.That(levels, Is.EquivalentTo(new[]
                        { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2, UnitDetail.Symbol }));
                }
            }
            finally
            {
                duel.View.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
            }
        }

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

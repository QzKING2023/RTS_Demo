#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Units;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public class EngagementViewPlayModeTests
    {
        [UnityTest]
        public IEnumerator FullMapShowsGroundUnitTierAndAnOutwardRadarHeadingAtBothResolutions()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Inspecting full-map markers requires a graphics device.");
            using var duel = new FixedEngagement();
            duel.Launch(111, 214);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var observer = duel.Spectator.PlaybackState;
            observer.ObserverTeamIndex = 0;
            observer.ApplyObserverIntel(duel.Manager);
            duel.Manager.SetComponentData(duel.Right, new TeamIntel { Team0 = new IntelEcho
                { Mask = IntelMask.Radar, Position = new float2(138, 2), Velocity = new float2(0, -1) } });
            var icon = duel.Manager.GetComponentData<UnitLayerLinks>(duel.Left).IconEntity;
            var radar = duel.Manager.GetComponentData<UnitLayerLinks>(duel.Right).RadarSquare;
            foreach (var (width, height) in new[] { (1600, 900), (1280, 800) })
            {
                var target = RenderTexture.GetTemporary(width, height, 24);
                var frame = new Texture2D(width, height, TextureFormat.RGB24, false);
                try
                {
                    duel.View.targetTexture = target;
                    zoom.SetView(SpectatorView.FullMap);
                    yield return null;
                    yield return null;
                    duel.CaptureFrame(target, frame);
                    var folder = System.Environment.GetEnvironmentVariable("RTS_COAST_CAPTURE");
                    if (!string.IsNullOrEmpty(folder))
                    {
                        Directory.CreateDirectory(folder);
                        File.WriteAllBytes(Path.Combine(folder, $"map-markers-{width}.png"), frame.EncodeToPNG());
                    }
                    var unit = duel.View.WorldToScreenPoint(duel.Manager.GetComponentData<LocalTransform>(icon).Position);
                    var echo = duel.View.WorldToScreenPoint(duel.Manager.GetComponentData<LocalTransform>(radar).Position);
                    Assert.That(Bright(unit, 12), Is.True, $"T1 pip over grass at {width}x{height}");
                    Assert.That(echo.y, Is.GreaterThan(28), "Room for a full outward heading at the map edge");
                    Assert.That(Bright(echo, 13), Is.True, "Radar square clears the terrain");
                    Assert.That(Bright(echo, 26), Is.True, "The radar heading reaches beyond the square");

                    bool Bright(Vector3 center, int below)
                    {
                        int x = Mathf.FloorToInt(center.x), y = Mathf.FloorToInt(center.y) - below;
                        var color = frame.GetPixel(x, y);
                        return Mathf.Min(color.r, color.g, color.b) > .8f;
                    }
                }
                finally
                {
                    duel.View.targetTexture = null;
                    Object.DestroyImmediate(frame);
                    RenderTexture.ReleaseTemporary(target);
                }
            }
        }

        [UnityTest]
        public IEnumerator ModelAndFallbackShareTheSameScreenAnchorWithTheirSymbols()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 214, UnitAppearance.LoadDefaults().Where(model => model.UnitId == 111).ToArray());
            var view = duel.View;
            var zoom = view.GetComponent<StrategicZoomController>();
            var target = RenderTexture.GetTemporary(1600, 900, 24);
            var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                view.targetTexture = target;
                var folder = System.Environment.GetEnvironmentVariable("RTS_COAST_CAPTURE");
                for (int step = 0; step <= 20; step++)
                {
                    zoom.SetZoom(.44f + .02f * Mathf.Abs(step - 10));
                    yield return null;
                    foreach (var unit in new[] { duel.Left, duel.Right })
                    {
                        var links = duel.Manager.GetComponentData<UnitLayerLinks>(unit);
                        float opacity = duel.Manager.GetComponentData<UnitVisualParams>(links.IconEntity).Value.x;
                        float body = duel.Manager.GetComponentData<UnitVisualParams>(links.ChassisEntity).Value.x;
                        Assert.That(body + opacity, Is.EqualTo(1).Within(.001f));
                        if (opacity < .001f) continue;
                        var icon = duel.Manager.GetComponentData<LocalToWorld>(links.IconEntity);
                        var pose = duel.Manager.GetComponentData<UnitPose>(unit);
                        Vector2 anchor = view.WorldToScreenPoint(pose.Center);
                        Vector2 center = view.WorldToScreenPoint(icon.Position);
                        Vector2 top = view.WorldToScreenPoint(icon.Position + icon.Value.c1.xyz);
                        Assert.That(Vector2.Distance(center, anchor), Is.LessThan(.25f), $"step {step}");
                        Assert.That(top.y - center.y, Is.EqualTo(14).Within(.1f), $"step {step}");
                    }
                    if (string.IsNullOrEmpty(folder)) continue;
                    Directory.CreateDirectory(folder);
                    duel.CaptureFrame(target, frame);
                    File.WriteAllBytes(Path.Combine(folder, $"handoff-{step:D2}.png"), frame.EncodeToPNG());
                }
            }
            finally
            {
                view.targetTexture = null;
                Object.DestroyImmediate(frame);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator BothOpponentsFitAndSwitchingViewsPreservesEveryTick()
        {
            using var duel = new FixedEngagement();
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var expected = new TickDigest[31];
            var actual = new TickDigest[31];
            var legacy = System.Array.Empty<UnitAppearance>();
            var folder = System.Environment.GetEnvironmentVariable("RTS_COAST_CAPTURE");
            var presets = new[] { SpectatorView.Near, SpectatorView.Tactical, SpectatorView.FullMap };
            duel.Launch(111, 214, legacy);
            zoom.SetView(SpectatorView.FullMap);
            for (int i = 0; i < expected.Length; i++)
            {
                if (i != 0) duel.Step();
                expected[i] = TickDigest.Capture(duel.Manager, duel.Match);
            }

            var target = RenderTexture.GetTemporary(1600, 900, 24);
            var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                duel.View.targetTexture = target;
                duel.Launch(111, 214, legacy);
                zoom.SetView(SpectatorView.Near, new Vector2(144, 50));
                for (int i = 0; i < actual.Length; i++)
                {
                    if (i != 0) duel.Step();
                    zoom.SetZoom(Mathf.Lerp(1, .15f, (15 - Mathf.Abs(i - 15)) / 15f));
                    yield return null;
                    if (i == 15)
                    {
                        foreach (var preset in presets)
                        {
                            zoom.SetView(preset);
                            yield return null;
                            foreach (var unit in new[] { duel.Left, duel.Right })
                            {
                                var pose = duel.Manager.GetComponentData<UnitPose>(unit);
                                var p = duel.View.WorldToViewportPoint(pose.Center);
                                Assert.That(p.x, Is.InRange(.1f, .9f), preset.ToString());
                                Assert.That(p.y, Is.InRange(.1f, .9f), preset.ToString());
                                var links = duel.Manager.GetComponentData<UnitLayerLinks>(unit);
                                bool icon = preset == SpectatorView.FullMap;
                                Assert.That(duel.Manager.GetComponentData<UnitVisualParams>(links.ChassisEntity).Value.x,
                                    Is.EqualTo(icon ? 0 : 1), preset.ToString());
                                Assert.That(duel.Manager.GetComponentData<UnitVisualParams>(links.IconEntity).Value.x,
                                    Is.EqualTo(icon ? 1 : 0), preset.ToString());
                            }
                            if (string.IsNullOrEmpty(folder)) continue;
                            Directory.CreateDirectory(folder);
                            duel.CaptureFrame(target, frame);
                            File.WriteAllBytes(Path.Combine(folder, $"engagement-15-{preset}.png"), frame.EncodeToPNG());
                        }
                    }
                    actual[i] = TickDigest.Capture(duel.Manager, duel.Match);
                }
                Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            }
            finally
            {
                duel.View.targetTexture = null;
                Object.DestroyImmediate(frame);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
#endif

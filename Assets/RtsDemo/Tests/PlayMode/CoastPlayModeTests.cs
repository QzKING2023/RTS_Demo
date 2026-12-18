using System.Collections;
using System.IO;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Units;
using Unity.Core;
using Unity.Entities;
using RtsDemo.Simulation;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;

namespace RtsDemo.Tests.PlayMode
{
    public class CoastPlayModeTests
    {
        private const int Width = 1600, Height = 900;
        private RenderTexture target;
        private Texture2D frame;
        private Camera view;
        private Scene scene;
        private SpectatorBootstrap spectator;
        private StrategicZoomController zoom;

        [UnitySetUp]
        public IEnumerator Load()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
                Assert.Ignore("Rendered terrain requires a graphics device.");

            yield return SceneManager.LoadSceneAsync("Spectator", LoadSceneMode.Additive);
            scene = SceneManager.GetSceneByName("Spectator");
            SceneManager.SetActiveScene(scene);
            spectator = Object.FindAnyObjectByType<SpectatorBootstrap>();
            view = Camera.main;
            zoom = view.GetComponent<StrategicZoomController>();
            target = new RenderTexture(Width, Height, 24);
            frame = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            view.targetTexture = target;
            spectator.PlaybackState.IsPaused = true;
            spectator.LaunchMatch(MatchLaunchConfig.CreateDefault(1, seed: 42));
            zoom.InputBlocked = true;
            yield return null;
        }

#if UNITY_EDITOR
        private void SetOutput(int height)
        {
            Object.Destroy(target);
            target = new RenderTexture(2560, height, 24);
            view.targetTexture = target;
            view.aspect = 2560f / height;
        }

        [UnityTest]
        public IEnumerator WheelFramesShoreRampAndAllFourCorners()
        {
            using var input = new SpectatorInput();
            zoom.InputBlocked = false;
            foreach (int height in new[] { 1440, 1600 })
            foreach (var point in new[] {
                new Vector3(29, 3, 46), new Vector3(14, 5, 62),
                new Vector3(2, 4, 2), new Vector3(2, 4, 102),
                new Vector3(134, 4, 2), new Vector3(134, 4, 102) })
            {
                SetOutput(height);
                zoom.SetView(SpectatorView.Near, new Vector2(point.x, point.z));
                foreach (int direction in new[] { -1, 1 })
                {
                    float free = 0, constrained = 0, motion = 0;
                    var end = direction < 0 ? SpectatorView.FullMap : SpectatorView.Near;
                    Vector2 pixel = view.WorldToScreenPoint(point);
                    const int wheelSteps = 34;
                    double deadline = double.PositiveInfinity;
                    for (int i = 0; zoom.CurrentView != end && Time.unscaledTimeAsDouble < deadline; ++i)
                    {
                        if (i < wheelSteps)
                        {
                            pixel = view.WorldToScreenPoint(point);
                            Assert.That(zoom.OnBattlefield(pixel), Is.True, $"{point} {pixel}");
                            InputSystem.QueueStateEvent(input.Mouse,
                                new MouseState { position = pixel, scroll = Vector2.up * direction });
                        }
                        Vector2 last = view.WorldToScreenPoint(point);
                        var previous = zoom.ZoomPercent;
                        yield return null;
                        // The wheel eases for 120 ms after the last input, even in a paused match.
                        // Count unscaled time so fast renderers cannot exhaust a frame budget early.
                        if (i == wheelSteps - 1) deadline = Time.unscaledTimeAsDouble + .21;
                        Assert.That((zoom.ZoomPercent - previous) * direction, Is.Positive);
                        Assert.That(view.transform.position.y, Is.GreaterThan(6 + view.nearClipPlane));
                        Vector2 current = view.WorldToScreenPoint(point);
                        Assert.That(view.pixelRect.Contains(current), Is.True, $"{point} {current}");
                        // Allow sub-pixel rounding at rest. Limit correction to a quarter
                        // of the output height per detent, even for the farthest corner.
                        float detents = Mathf.Abs(zoom.ZoomPercent - previous) / .025f;
                        float shift = Vector2.Distance(last, current);
                        Assert.That(shift, Is.LessThanOrEqualTo(2 + height * .25f * detents));
                        motion = Mathf.Max(motion, shift);
                        var offset = Vector2.Distance(pixel, current);
                        var focus = zoom.FocusLocation;
                        if (focus.x == 0 || focus.x == 136 || focus.y == 0 || focus.y == 104 || view.orthographic)
                            constrained = Mathf.Max(constrained, offset);
                        else free = Mathf.Max(free, offset);
                    }
                    TestContext.Out.WriteLine($"{height} {point} to {end} peak free {free:F3}px boundary/overview {constrained:F3}px max frame {motion:F1}px");
                    Assert.That(zoom.CurrentView, Is.EqualTo(end));
                    Assert.That(free, Is.LessThanOrEqualTo(2));
                    if (view.orthographic)
                    foreach (float x in new[] { 0f, 136f })
                    foreach (float z in new[] { 0f, 104f })
                    {
                        Vector2 corner = view.WorldToScreenPoint(new Vector3(x, 4, z));
                        Assert.That(corner.x, Is.InRange(28f, 2560f - 28));
                        Assert.That(corner.y, Is.InRange(28f, height - 28f));
                    }
                }
            }
        }


        [UnityTest]
        public IEnumerator WheelCrossesShoreWithoutLosingWaterAnchor()
        {
            using var input = new SpectatorInput();
            zoom.InputBlocked = false;
            SetOutput(1600);
            zoom.SetView(SpectatorView.Tactical, new Vector2(27.6f, 46));
            var water = new Vector3(29, 3, 46);
            Vector2 pixel = view.WorldToScreenPoint(water);
            float peak = 0;
            foreach (int step in new[] { 1, -1 })
            {
                for (int i = 0; i < 15; ++i)
                {
                    float before = zoom.FocusPoint.y;
                    InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = pixel, scroll = Vector2.up * step });
                    yield return null;
                    Assert.That(Mathf.Abs(zoom.FocusPoint.y - before), Is.LessThan(.5f), "Shore height discontinuity");
                    peak = Mathf.Max(peak, Vector2.Distance(pixel, view.WorldToScreenPoint(water)));
                }
                yield return new WaitForSecondsRealtime(.21f);
                peak = Mathf.Max(peak, Vector2.Distance(pixel, view.WorldToScreenPoint(water)));
                TestContext.Out.WriteLine($"shore {step} peak {peak:F4}px {zoom.FocusLocation}");
            }
            Assert.That(peak, Is.LessThanOrEqualTo(2));
        }

        [UnityTest]
        public IEnumerator WheelLocksVisibleSurfaceUntilAnotherScroll()
        {
            using var input = new SpectatorInput();
            view.targetTexture = null;
            zoom.InputBlocked = false;

            foreach (var point in new[] { new Vector3(59, 3, 46), new Vector3(14, 4, 50), new Vector3(14, 5, 62) })
            {
                zoom.SetView(SpectatorView.Tactical, new Vector2(point.x + 3, point.z));
                Vector2 pointer = view.WorldToScreenPoint(point);
                Assert.That(zoom.OnBattlefield(pointer), Is.True);
                float peak = 0;
                void Measure() => peak = Mathf.Max(peak, Vector2.Distance(pointer, view.WorldToScreenPoint(point)));
                foreach (float step in new[] { .5f, 3, 3, -2 })
                {
                    float before = zoom.ZoomPercent;
                    input.Roll(pointer, step);
                    yield return null;
                    Assert.That((zoom.ZoomPercent - before) * step, Is.Positive);
                    Measure();
                }
                input.Roll(view.pixelRect.center, 0);
                double start = Time.unscaledTimeAsDouble;
                do
                {
                    yield return null;
                    Measure();
                } while (Time.unscaledTimeAsDouble - start < .21);
                TestContext.Out.WriteLine($"{point} peak {peak:F4}px");
                Assert.That(peak, Is.LessThanOrEqualTo(2));
            }

            // Repeat the same route with and without moving the idle pointer.
            var sea = new Vector3(59, 3, 46);
            zoom.SetView(SpectatorView.Tactical, new Vector2(56, 46));
            Vector2 fixedPixel = view.WorldToScreenPoint(sea);
            foreach (bool move in new[] { false, true })
            foreach (int direction in new[] { -3, 3 })
            {
                input.Roll(fixedPixel, direction);
                yield return null;
                if (move) input.Roll(view.pixelRect.center, 0);
                double start = Time.unscaledTimeAsDouble;
                do
                {
                    Assert.That(Vector2.Distance(fixedPixel, view.WorldToScreenPoint(sea)), Is.LessThanOrEqualTo(2));
                    yield return null;
                } while (Time.unscaledTimeAsDouble - start < .21);
            }
            Assert.That(zoom.ZoomPercent, Is.EqualTo(.62f).Within(.0001f));
            Assert.That(Vector2.Distance(fixedPixel, view.WorldToScreenPoint(sea)), Is.LessThanOrEqualTo(2));

            zoom.SetView(SpectatorView.FullMap);
            Vector2 blank = view.WorldToScreenPoint(new Vector3(-2, 4, 52));
            Assert.That(zoom.OnBattlefield(blank), Is.True);
            input.Roll(blank, 2);
            yield return null;
            var water = new Vector3(52, 3, 46);
            Vector2 strait = view.WorldToScreenPoint(water);
            input.Roll(strait, 0);
            yield return null;
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
            input.Roll(strait, 3);
            yield return null;
            Assert.That(zoom.CurrentView, Is.Null);
            Assert.That(Vector2.Distance(strait, view.WorldToScreenPoint(water)), Is.LessThanOrEqualTo(2));
            var other = new Vector3(80, 3, 52);
            Vector2 next = view.WorldToScreenPoint(other);
            input.Roll(next, 3);
            double change = Time.unscaledTimeAsDouble;
            do
            {
                yield return null;
                Assert.That(Vector2.Distance(next, view.WorldToScreenPoint(other)), Is.LessThanOrEqualTo(2));
            } while (Time.unscaledTimeAsDouble - change < .21);
        }

        [UnityTest]
        public IEnumerator WheelTravels34StepsBothWaysAndYieldsToNewFraming()
        {
            using var input = new SpectatorInput();
            view.targetTexture = null;
            zoom.InputBlocked = false;
            Vector2 point = view.pixelRect.center;
            IEnumerator Roll(int direction)
            {
                InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point, scroll = Vector2.up * direction });
                yield return null;
            }

            zoom.SetView(SpectatorView.Near);
            foreach (int direction in new[] { -1, 1 })
            {
                for (int step = 0; step < 34; ++step) yield return Roll(direction);
                Assert.That(zoom.CurrentView, Is.Null);
                yield return new WaitForSecondsRealtime(.21f);
                Assert.That(zoom.CurrentView, Is.EqualTo(direction < 0 ? SpectatorView.FullMap : SpectatorView.Near));
            }
            yield return Roll(-3);
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.Digit2));
            yield return null;
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Tactical));
            yield return new WaitForSecondsRealtime(.21f);
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Tactical));

            foreach (var operation in new System.Action[] {
                () => zoom.Pan(Vector2.right),
                () => zoom.FocusWorldPosition(new Vector2(56, 46)),
                () => zoom.Recenter(),
                () => spectator.LaunchMatch(MatchLaunchConfig.CreateDefault(1, seed: 42))
            })
            {
                yield return Roll(3);
                operation();
                var framing = view.worldToCameraMatrix;
                yield return new WaitForSecondsRealtime(.21f);
                Assert.That(view.worldToCameraMatrix, Is.EqualTo(framing));
            }
        }

        [UnityTest]
        public IEnumerator WheelReversesVisibleScaleImmediatelyAndSettlesAtEveryPlaybackSpeed()
        {
            using var input = new SpectatorInput();
            var hud = Object.FindAnyObjectByType<SpectatorHudController>();
            view.targetTexture = null;
            zoom.InputBlocked = false;
            Vector2 pointer = view.pixelRect.center;
            Assert.That(zoom.OnBattlefield(pointer), Is.True);
            var water = new Vector3(56, 3, 46);
            float Span() => view.WorldToScreenPoint(water + Vector3.right).x - view.WorldToScreenPoint(water).x;
            foreach (float speed in new[] { 0f, .5f, 1f, 2f, 4f })
            {
                if (speed > 0) hud.SetPlaybackSpeed(speed);
                zoom.SetView(SpectatorView.Tactical, new Vector2(water.x, water.z));
                float previous = Span();
                for (int i = 0; i < 3; ++i)
                {
                    input.Roll(pointer, 3);
                    yield return null;
                    Assert.That(Span(), Is.GreaterThan(previous));
                    previous = Span();
                }
                float reversal = zoom.ZoomPercent;
                input.Roll(pointer, -.5f);
                yield return null;
                double start = Time.unscaledTimeAsDouble;
                Assert.That(Span(), Is.LessThan(previous), $"reverse at {speed}x");
                float targetZoom = reversal - .0125f;
                Assert.That(zoom.ZoomPercent, Is.GreaterThan(targetZoom));
                while (zoom.ZoomPercent != targetZoom)
                {
                    previous = Span();
                    yield return null;
                    Assert.That(Span(), Is.LessThanOrEqualTo(previous + .001f));
                    Assert.That(zoom.ZoomPercent, Is.GreaterThanOrEqualTo(targetZoom));
                    Assert.That(Time.unscaledTimeAsDouble - start, Is.LessThanOrEqualTo(.2));
                }
                TestContext.Out.WriteLine($"{speed}x settled in {Time.unscaledTimeAsDouble - start:F4}s");
                previous = Span();
                yield return new WaitForSecondsRealtime(.21f);
                Assert.That(Span(), Is.EqualTo(previous));
            }
        }

#endif
        [UnityTest]
        public IEnumerator MapClickAndShortcutsWorkAtPauseAndRespectTheSetupDialog()
        {
            var hud = Object.FindAnyObjectByType<SpectatorHudController>();
            var settings = InputSystem.settings;
            // The batch editor has no focused Game view. Route virtual input there for this test.
            var initial = settings.editorInputBehaviorInPlayMode;
            var previous = settings.backgroundBehavior;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            try
            {
                hud.SetPlaybackSpeed(2);
                hud.TogglePause();
                hud.SetObserverTeam(0);
                view.targetTexture = null;
                zoom.ApplyAndSync();
                var water = new Vector3(56, 3, 46);
                var click = new MouseState { position = view.WorldToScreenPoint(water) };
                InputSystem.QueueStateEvent(mouse, click.WithButton(MouseButton.Left));
                yield return null;
                Assert.That(view.orthographic, Is.True, "Press alone can still become an orbit");
                InputSystem.QueueStateEvent(mouse, new MouseState { position = click.position + Vector2.right * 15 }
                    .WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, click.WithButton(MouseButton.Left, false));
                yield return null;
                Assert.That(view.orthographic, Is.True, "Dragging away and back cancels the click");
                InputSystem.QueueStateEvent(mouse, click.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(mouse, click.WithButton(MouseButton.Left, false));
                yield return null;
                Assert.That(view.orthographic, Is.False, "Click into the tactical view");
                Assert.That(zoom.FocusPoint.z, Is.EqualTo(water.z).Within(.02f));
                Assert.That(zoom.FocusPoint.x, Is.EqualTo(water.x).Within(.02f));
                Assert.That(zoom.FocusPoint.y, Is.InRange(3f, 4f), "Aim at the water surface");
                var initialPixel = view.WorldToScreenPoint(water);
                var wheel = new MouseState { position = click.position,
                    scroll = Vector2.down };
                InputSystem.QueueStateEvent(mouse, wheel);
                yield return null;
                float between = zoom.ZoomPercent;
                Assert.That(between, Is.GreaterThan(.15f).And.LessThan(.62f));
                Assert.That(zoom.CurrentView, Is.Null);
                Assert.That(between, Is.GreaterThan(.595f));
                yield return new WaitForSecondsRealtime(.21f);
                Assert.That(zoom.ZoomPercent, Is.EqualTo(.595f).Within(.0001f));
                var held = view.projectionMatrix;
                yield return null;
                Assert.That(view.projectionMatrix, Is.EqualTo(held));
                wheel.scroll = Vector2.up;
                InputSystem.QueueStateEvent(mouse, wheel);
                yield return null;
                yield return new WaitForSecondsRealtime(.21f);
                Assert.That(zoom.ZoomPercent, Is.EqualTo(.62f).Within(.0001f));
                Assert.That(Vector2.Distance(view.WorldToScreenPoint(water), initialPixel),
                    Is.LessThanOrEqualTo(2));

                var tactical = view.worldToCameraMatrix;
                var button = hud.Root.Q<Button>("view-map-btn");
                var panel = hud.Root.worldBound;
                var pixel = button.worldBound.center;
                wheel.position = new Vector2(pixel.x / panel.width * Screen.width,
                    (1 - pixel.y / panel.height) * Screen.height);
                InputSystem.QueueStateEvent(mouse, wheel);
                yield return null;
                Assert.That(view.worldToCameraMatrix, Is.EqualTo(tactical), "HUD consumes scroll");
                wheel.position = new Vector2(-10, view.pixelRect.center.y);
                InputSystem.QueueStateEvent(mouse, wheel);
                yield return null;
                Assert.That(view.worldToCameraMatrix, Is.EqualTo(tactical), "Outside the viewport");

                wheel.position = view.pixelRect.center;
                InputSystem.QueueStateEvent(mouse, wheel);
                yield return null;
                Assert.That(zoom.CurrentView, Is.Null);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit1));
                yield return null;
                Assert.That(view.transform.eulerAngles.x, Is.EqualTo(55f).Within(.1f));
                hud.OpenMatchmaker();
                wheel.scroll = Vector2.down;
                InputSystem.QueueStateEvent(mouse, wheel);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit3));
                yield return null;
                Assert.That(view.orthographic, Is.False, "Typing a seed leaves the view alone");
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
                hud.CloseMatchmaker();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
                yield return null;
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Tactical));
                Assert.That(Vector2.Distance(view.WorldToScreenPoint(water), initialPixel), Is.LessThanOrEqualTo(2));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit3));
                yield return null;
                Assert.That(view.orthographic, Is.True);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit2));
                yield return null;
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Tactical));
                Assert.That(Vector2.Distance(view.WorldToScreenPoint(water), initialPixel), Is.LessThanOrEqualTo(2));
                foreach (var key in new[] { Key.E, Key.Minus, Key.Equals, Key.Q })
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                    yield return null;
                    Assert.That(zoom.CurrentView, Is.EqualTo(key is Key.E or Key.Equals
                        ? SpectatorView.Near : SpectatorView.Tactical));
                }
                foreach (var (control, expected) in new[] { ("view-near-btn", SpectatorView.Near),
                    ("view-tactical-btn", SpectatorView.Tactical), ("view-map-btn", SpectatorView.FullMap) })
                {
                    wheel.scroll = zoom.CurrentView == SpectatorView.Near ? Vector2.down : Vector2.up;
                    InputSystem.QueueStateEvent(mouse, wheel);
                    yield return null;
                    Assert.That(zoom.CurrentView, Is.Null);
                    using (var submit = NavigationSubmitEvent.GetPooled())
                    {
                        var controlButton = hud.Root.Q<Button>(control);
                        submit.target = controlButton;
                        controlButton.SendEvent(submit);
                    }
                    yield return null;
                    Assert.That(zoom.CurrentView, Is.EqualTo(expected));
                    yield return new WaitForSecondsRealtime(.21f);
                    Assert.That(zoom.CurrentView, Is.EqualTo(expected));
                    if (expected == SpectatorView.Tactical)
                        Assert.That(Vector2.Distance(view.WorldToScreenPoint(water), initialPixel), Is.LessThanOrEqualTo(2));
                }
                Assert.That(view.orthographic, Is.True);
                Assert.That(spectator.PlaybackState.ObserverTeamIndex, Is.Zero);
                Assert.That(spectator.PlaybackState.Speed, Is.EqualTo(2));
                Assert.That(Time.timeScale, Is.Zero);
            }
            finally
            {
                InputSystem.RemoveDevice(mouse);
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = initial;
                settings.backgroundBehavior = previous;
            }
        }

        [UnityTest]
        public IEnumerator PausedZoomKeepsShoreRampAndMapEdgeInViewBothWays()
        {
            string folder = System.Environment.GetEnvironmentVariable("RTS_COAST_CAPTURE");
            foreach (var (width, height) in new[] { (1600, 900), (1280, 800) })
            {
                Object.Destroy(target);
                Object.Destroy(frame);
                target = new RenderTexture(width, height, 24);
                frame = new Texture2D(width, height, TextureFormat.RGB24, false);
                view.targetTexture = target;
                view.aspect = (float)width / height;
                foreach (var (name, point) in new[]
                {
                    ("shore", new Vector3(29, 3, 46)),
                    ("ramp", new Vector3(14, 5, 62)),
                    ("edge", new Vector3(2, 3, 2))
                })
                {
                    zoom.SetView(SpectatorView.Near, new Vector2(point.x, point.z));
                    var start = view.worldToCameraMatrix;
                    var trace = new System.Text.StringBuilder("frame,zoom,x,y,oneWorldUnitPixels\n");
                    for (int i = 0; i <= 68; i++)
                    {
                        zoom.SetZoom(Mathf.Lerp(1, .15f, (34 - Mathf.Abs(i - 34)) / 34f));
                        yield return null;
                        Vector3 p = view.WorldToScreenPoint(point);
                        float span = view.WorldToScreenPoint(point + Vector3.right).x - p.x;
                        Assert.That(p.x, Is.InRange(0f, (float)width), $"{name} {i}");
                        Assert.That(p.y, Is.InRange(0f, (float)height), $"{name} {i}");
                        Assert.That(span, Is.Positive);
                        if (string.IsNullOrEmpty(folder)) continue;
                        trace.AppendLine(System.FormattableString.Invariant($"{i},{zoom.ZoomPercent},{p.x},{p.y},{span}"));
                        Capture($"path-{width}-{name}-{i:D2}", true);
                    }
                    Assert.That(view.worldToCameraMatrix, Is.EqualTo(start));
                    if (!string.IsNullOrEmpty(folder))
                        File.WriteAllText(Path.Combine(folder, $"path-{width}-{name}.csv"), trace.ToString());
                }
            }
        }

        [UnityTest]
        public IEnumerator FixedViewsReturnToTheSameVisibleSurface()
        {
            var overview = view.worldToCameraMatrix;
            var framing = view.projectionMatrix;
            using var query = spectator.ActiveWorld.EntityManager.CreateEntityQuery(typeof(StrategicZoomSingleton));
            foreach (var (name, surface) in new[]
            {
                ("shore", new Vector3(29, 3, 46)),
                ("ramp", new Vector3(14, 5, 62)),
                ("cliff", new Vector3(11, 6, 54)),
                ("base", new Vector3(14, 4, 50))
            })
            {
                zoom.SetView(SpectatorView.Near, new Vector2(surface.x, surface.z));
                var closeup = view.worldToCameraMatrix;
                float nearSpan = view.WorldToViewportPoint(surface + Vector3.right).x - .5f;
                foreach (var preset in new[] { SpectatorView.Near, SpectatorView.Tactical,
                             SpectatorView.FullMap, SpectatorView.Tactical, SpectatorView.Near })
                {
                    zoom.SetView(preset);
                    yield return null;
                    var layers = query.GetSingleton<StrategicZoomSingleton>();
                    bool full = preset == SpectatorView.FullMap;
                    Assert.That(layers.World25DAlpha, Is.EqualTo(full ? 0 : 1));
                    Assert.That(layers.TacticalIconAlpha, Is.EqualTo(full ? 1 : 0));
                    Assert.That(view.orthographic, Is.EqualTo(full));
                    if (full)
                    {
                        Assert.That(view.worldToCameraMatrix, Is.EqualTo(overview));
                        Assert.That(view.projectionMatrix, Is.EqualTo(framing));
                        continue;
                    }
                    var ground = view.WorldToViewportPoint(surface);
                    Assert.That(ground.x, Is.EqualTo(.5f).Within(.001f));
                    Assert.That(ground.y, Is.InRange(.35f, .5f));
                    Assert.That(ground.z, Is.InRange(view.nearClipPlane, view.farClipPlane));
                    Assert.That(view.transform.position.y, Is.GreaterThan(6 + view.nearClipPlane));
                    if (preset == SpectatorView.Near)
                    {
                        Assert.That(view.worldToCameraMatrix, Is.EqualTo(closeup));
                        Assert.That(view.transform.eulerAngles.x, Is.EqualTo(55f).Within(.1f));
                    }
                    else
                    {
                        Assert.That(view.WorldToViewportPoint(surface + Vector3.right).x - .5f,
                            Is.LessThan(nearSpan * .75f));
                        Assert.That(view.transform.eulerAngles.x, Is.EqualTo(65f).Within(.1f));
                    }
                    if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("RTS_COAST_CAPTURE")))
                        Capture($"view-{name}-{preset}");
                }
            }
        }

        [UnityTest]
        public IEnumerator DaylightAndWaterAdvanceOnlyWithCommittedTicks()
        {
            var group = spectator.ActiveWorld.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
            var playback = spectator.PlaybackState;
            Capture("clock-start");
            var grass = Patch(18, 4, 38);
            var water = Patch(52, 3, 38);
            bool enabled = group.Enabled;
            try
            {
                // Elapse engine time without committing a single step, as between render frames.
                group.Enabled = false;
                playback.IsPaused = false;
                playback.ApplyTimeScale();
                yield return new WaitForSecondsRealtime(.15f);
                Capture("clock-held");
                Assert.That(Patch(52, 3, 38), Is.EqualTo(water), "Waves changed at the same Tick");
                Assert.That(Patch(18, 4, 38), Is.EqualTo(grass), "Clouds changed at the same Tick");
            }
            finally
            {
                playback.IsPaused = true;
                playback.ApplyTimeScale();
                group.Enabled = enabled;
            }

            Advance(spectator, 60);
            yield return null;
            Capture("clock-advanced");
            Assert.That(Patch(52, 3, 38), Is.Not.EqualTo(water), "Waves after two match seconds");
            Assert.That(Patch(18, 4, 38), Is.Not.EqualTo(grass), "Clouds after two match seconds");

            Color[] Patch(float x, float y, float z)
            {
                var center = view.WorldToScreenPoint(new Vector3(x, y, z));
                return frame.GetPixels(Mathf.RoundToInt(center.x) - 32, Mathf.RoundToInt(center.y) - 32, 64, 64);
            }
        }

        [UnityTest]
        public IEnumerator TwinStraitsSeparatesSunlitGrassShelfAndDeepChannel()
        {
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

        private void Capture(string name, bool sequence = false)
        {
            var previous = RenderTexture.active;
            try
            {
                RenderPipeline.SubmitRenderRequest(view, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                string folder = System.Environment.GetEnvironmentVariable("RTS_COAST_CAPTURE");
                if (string.IsNullOrEmpty(folder)) return;
                Directory.CreateDirectory(folder);
                if (sequence) File.WriteAllBytes(Path.Combine(folder, name + ".jpg"), frame.EncodeToJPG(88));
                else File.WriteAllBytes(Path.Combine(folder, name + ".png"), frame.EncodeToPNG());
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

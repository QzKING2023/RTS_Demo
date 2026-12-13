#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RtsDemo.Presentation.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public class FullMapFollowTests
    {
        private Scene scene;

        [UnityTearDown]
        public IEnumerator Unload()
        {
            if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }

        [UnityTest]
        public IEnumerator OnlyValidInwardScrollAtOverviewReleasesFollow()
        {
            yield return SceneManager.LoadSceneAsync("Spectator", LoadSceneMode.Additive);
            scene = SceneManager.GetSceneByName("Spectator");
            SceneManager.SetActiveScene(scene);
            var spectator = Object.FindAnyObjectByType<SpectatorBootstrap>();
            var hud = Object.FindAnyObjectByType<SpectatorHudController>();
            var view = Camera.main;
            var zoom = view.GetComponent<StrategicZoomController>();
            using var input = new SpectatorInput();
            spectator.PlaybackState.IsPaused = true;
            spectator.LaunchMatch(MatchLaunchConfig.CreateDefault(1, seed: 42));
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            yield return null;
            var map = view.worldToCameraMatrix;
            var unit = zoom.Projections.First(p => !p.Value.Crowded && zoom.OnBattlefield(p.Value.DisplayCenter));
            yield return input.Click(unit.Value.DisplayCenter);
            yield return input.Click(zoom.Projections[unit.Key].DisplayCenter);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(unit.Key));

            for (int i = 0; i < 12; ++i)
            {
                input.Roll(view.pixelRect.center, -3);
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.21f);
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
            Assert.That(view.worldToCameraMatrix, Is.EqualTo(map));

            var water = new Vector3(59, 3, 46);
            Vector2 destination = view.WorldToScreenPoint(water);
            Vector2 blank = view.WorldToScreenPoint(new Vector3(-2, 4, 52));
            Assert.That(zoom.OnBattlefield(blank), Is.True);
            input.Roll(blank, 3);
            input.Roll(destination, 0);
            yield return null;
            input.Roll(new Vector2(-10, destination.y), 3);
            yield return null;
            var button = hud.Root.Q<UnityEngine.UIElements.Button>("view-map-btn").worldBound.center;
            var bounds = hud.Root.worldBound;
            input.Roll(new Vector2(button.x / bounds.width * Screen.width, (1 - button.y / bounds.height) * Screen.height), 3);
            input.Roll(destination, 0);
            yield return null;
            hud.OpenMatchmaker();
            input.Roll(destination, 3);
            yield return null;
            hud.CloseMatchmaker();
            input.Roll(destination, 0);
            yield return null;
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
            Assert.That(zoom.FollowedUnit, Is.EqualTo(unit.Key));
            input.Roll(destination, 3);
            input.Roll(blank, 0);
            yield return null;
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(zoom.IsChasing, Is.False);
            yield return new WaitForSecondsRealtime(.21f);
            Assert.That(Vector2.Distance(view.WorldToScreenPoint(water), destination), Is.LessThanOrEqualTo(2));
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
        }
    }

    public class SpectatorFollowPlayModeTests
    {
        [UnityTest]
        public IEnumerator ReleasedFollowResumesOrdinaryWheel()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var view = duel.View;
            var zoom = view.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            var pose = duel.Manager.GetComponentData<UnitPose>(duel.Right);
            zoom.SetView(SpectatorView.Tactical, pose.Position);
            yield return null;
            Vector2 point = view.WorldToScreenPoint(pose.Center);
            yield return input.Click(point);
            yield return input.Click(point);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Right));
            yield return null;
            var before = view.worldToCameraMatrix;
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.Escape));
            yield return null;
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(view.worldToCameraMatrix, Is.EqualTo(before));
            input.Roll(view.pixelRect.center, -2);
            yield return new WaitForSecondsRealtime(.21f);
            Assert.That(view.transform.eulerAngles.x, Is.InRange(54f, 60f));
        }

        [UnityTest]
        public IEnumerator DoubleClickFollowsTheMovingInstanceThroughTheOverviewAndBack()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            var start = duel.Manager.GetComponentData<UnitPose>(duel.Left);
            var overview = duel.View.worldToCameraMatrix;
            Vector2 point = duel.View.WorldToScreenPoint(start.Center);
            yield return input.Click(point);
            Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Left));
            Assert.That(duel.View.worldToCameraMatrix, Is.EqualTo(overview));
            yield return input.Click(point);
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
            yield return null;
            var model = duel.Model(duel.Left);
            var trace = new List<TickDigest>();
            for (int i = 1; i <= 20; ++i)
            {
                duel.Step(.5f);
                trace.Add(TickDigest.Capture(duel.Manager, duel.Match));
                yield return null;
                Assert.That(zoom.FocusPoint, Is.EqualTo(model.transform.position));
            }
            yield return input.BeginPullback(duel.View);
            duel.Manager.SetComponentData(duel.Left, new Health { Current = 0 });
            duel.Step();
            Assert.That(duel.Manager.HasComponent<Wreckage>(duel.Left));
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
            duel.Launch(111, 111);
            var baseline = new List<TickDigest>();
            foreach (var _ in trace)
            {
                duel.Step();
                baseline.Add(TickDigest.Capture(duel.Manager, duel.Match));
            }
            Assert.That(TickDigest.FirstDifference(trace, baseline), Is.Null);
        }

        [UnityTest]
        public IEnumerator LocalWheelKeepsManualOrbitUntilLeavingTheOverview()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var view = duel.View;
            var zoom = view.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            zoom.SetView(SpectatorView.Near, new Vector2(59, 46));
            yield return null;
            var standard = view.transform.rotation;
            Vector2 center = view.pixelRect.center;
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = center }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = center + new Vector2(80, 120) });
            yield return null;
            var manual = view.transform.rotation;
            Assert.That(manual.eulerAngles.x, Is.LessThan(30));
            yield return input.BeginPullback(view);
            yield return new WaitForSecondsRealtime(.21f);
            Assert.That(Quaternion.Angle(view.transform.rotation, manual), Is.LessThan(.1f));
            zoom.SetView(SpectatorView.FullMap);
            for (int i = 0; i < 12; ++i)
            {
                InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = center, scroll = Vector2.up * 3 });
                yield return null;
            }
            yield return new WaitForSecondsRealtime(.21f);
            Assert.That(Quaternion.Angle(view.transform.rotation, standard), Is.LessThan(.1f));
        }

        [UnityTest]
        public IEnumerator MotherMassBreathingDoesNotMoveTheCamera()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            var start = new int2(34, 12);
            duel.LaunchRoute((301, start, start));
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            yield return null;
            var center = duel.Manager.GetComponentData<UnitPose>(duel.Left).Center;
            Vector2 point = duel.View.WorldToScreenPoint(center);
            yield return input.Click(point);
            yield return input.Click(point);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
            float Distance() => Vector3.Distance(zoom.FocusPoint, duel.View.transform.position);
            float distance = Distance();
            var world = duel.Spectator.ActiveWorld;
            var time = world.Time;
            var chassis = duel.Manager.GetComponentData<UnitLayerLinks>(duel.Left).ChassisEntity;
            float Scale() => duel.Manager.GetComponentData<LocalTransform>(chassis).Scale;
            float scale = Scale();
            try
            {
                bool breathed = false;
                for (int i = 1; i <= 8; ++i)
                {
                    world.SetTime(new Unity.Core.TimeData(time.ElapsedTime + i / 30d, 0));
                    world.GetExistingSystem<UnitVisualSystem>().Update(world.Unmanaged);
                    zoom.ApplyAndSync();
                    breathed |= Mathf.Abs(Scale() - scale) > .001f;
                    Assert.That(Distance(), Is.EqualTo(distance).Within(.0001f));
                }
                Assert.That(breathed, Is.True);
            }
            finally { world.SetTime(time); }
        }

        [UnityTest]
        public IEnumerator ManualTakeoverFromFullMapDropsTheReturnPoint()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            var center = zoom.FocusPoint;
            var unit = duel.Manager.GetComponentData<UnitPose>(duel.Left);
            Vector2 point = duel.View.WorldToScreenPoint(unit.Center);
            foreach (var (key, button) in new[] { (Key.Escape, MouseButton.Left), (Key.D, MouseButton.Left),
                (Key.UpArrow, MouseButton.Left), (Key.None, MouseButton.Right), (Key.None, MouseButton.Middle) })
            {
                yield return input.Click(point);
                yield return input.Click(point);
                Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
                var corner = new Vector2(32, 32);
                yield return input.Click(corner);
                Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left), "Empty near click");
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
                if (key != Key.None)
                {
                    InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(key));
                    yield return null;
                    InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState());
                }
                else
                {
                    InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point }.WithButton(button));
                    yield return null;
                    InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point + Vector2.right * 40 });
                }
                yield return null;
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null), key.ToString());
                Assert.That(zoom.FocusPoint, Is.EqualTo(center));
                zoom.SetView(SpectatorView.Near);
                Assert.That(zoom.FocusLocation, Is.EqualTo(new Vector2(center.x, center.z)));
                InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
                yield return null;
                InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point + Vector2.right * 40 });
                yield return null;
                Assert.That(zoom.FocusLocation, Is.EqualTo(new Vector2(center.x, center.z)), "Orbit after release");
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator AHiddenCommitCancelsMapFollowBeforeTheNextDraw()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var manager = duel.Manager;
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var observer = duel.Spectator.PlaybackState;
            zoom.InputBlocked = false;
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            var center = zoom.FocusPoint;
            var map = duel.Spectator.CurrentConfig.BuildMap();
            int index = System.Array.FindIndex(map.Cells.ToArray(), c => c.Tier == ElevationTier.Plains && c.Ramp != RampDirection.None);
            var remote = new int2(index % map.Size.x, index / map.Size.x);
            var unit = duel.Right;
            while (duel.Tick < 15) duel.Step();
            observer.ObserverTeamIndex = 0;
            observer.ApplyObserverIntel(manager);
            yield return null;
            var point = zoom.Projections[unit].DisplayCenter;
            yield return input.Click(point);
            yield return input.Click(point);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(unit));
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            duel.Place(unit, remote, remote + MapSymmetryTransform.Offset(map[remote].Ramp));
            duel.Step();
            Assert.That(SpectatorMotion.TryGetPose(manager, unit, out _, out _), Is.False);
            duel.Place(unit, new int2(37, 12), new int2(34, 12));
            duel.Step(.25f);
            Assert.That(SpectatorMotion.TryGetPose(manager, unit, out _, out _), Is.True);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
            zoom.SetView(SpectatorView.Near);
            yield return null;
            Assert.That(zoom.FocusLocation, Is.EqualTo(new Vector2(center.x, center.z)));
        }

        [UnityTest]
        public IEnumerator WheelReturnKeepsTheSameLinebackerAfterTwoPassEachOther()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            void Open() => duel.LaunchRoute((111, new int2(34, 12), new int2(37, 12)), 0,
                (111, new int2(36, 11), new int2(33, 11)), allied: true);
            Open();
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            yield return null;
            var model = duel.Model(duel.Left);
            Vector2 point = duel.View.WorldToScreenPoint(model.transform.position);
            yield return input.Click(point);
            yield return input.Click(point);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point + new Vector2(85, -35) }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point + new Vector2(85, -35) });
            yield return null;
            var rotation = duel.View.transform.rotation;
            Assert.That(rotation.eulerAngles.y, Is.InRange(16f, 19f));
            Capture(duel, "linebacker", 0);
            var trace = new List<TickDigest>();
            for (int i = 1; i <= 54; i++)
            {
                if (i == 42) duel.Order(duel.Left, new int2(34, 12));
                duel.Step(.5f);
                trace.Add(TickDigest.Capture(duel.Manager, duel.Match));
                float wheel = i <= 12 ? -3 : i > 39 ? 3 : 0;
                // Render the same zoom that produced the ECS icon. A queued wheel event would
                // already have moved the camera in the next Update before this coroutine resumes.
                if (wheel != 0) zoom.ZoomBy(wheel * .025f);
                yield return null;
                Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
                var icon = duel.Manager.GetComponentData<UnitLayerLinks>(duel.Left).IconEntity;
                if (duel.Manager.GetComponentData<UnitVisualParams>(icon).Value.x > .001f)
                {
                    Assert.That(SpectatorMotion.TryGetPose(duel.Manager, duel.Left, out var visible, out _));
                    Vector2 bodyPixel = duel.View.WorldToScreenPoint(visible.Center);
                    var symbol = duel.Manager.GetComponentData<LocalToWorld>(icon);
                    Vector2 iconPixel = duel.View.WorldToScreenPoint(symbol.Position);
                    Vector3 span = symbol.Value.c1.xyz * TacticalIconMeshLibrary.NominalHeight;
                    var tip = duel.View.WorldToScreenPoint((Vector3)symbol.Position + span);
                    Assert.That(tip.y - iconPixel.y, Is.EqualTo(28).Within(.1f), $"Icon height at frame {i}");
                    Assert.That(Vector2.Distance(iconPixel, bodyPixel), Is.LessThan(.25f), $"Linebacker frame {i}");
                }
                Capture(duel, "linebacker", i);
                if (i == 36)
                {
                    Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                    Assert.That(duel.Manager.GetComponentData<UnitPose>(duel.Left).Position.x,
                        Is.GreaterThan(duel.Manager.GetComponentData<UnitPose>(duel.Right).Position.x));
                }
            }
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
            Assert.That(SpectatorMotion.TryGetPose(duel.Manager, duel.Left, out var pose, out _));
            Assert.That(zoom.FocusPoint, Is.EqualTo((Vector3)pose.Center));
            Assert.That(Quaternion.Angle(rotation, duel.View.transform.rotation), Is.LessThan(.05f));
            // Repeat the round trip through the Input System while paused at the last commit.
            yield return input.WheelRoundTrip(point, zoom, duel.Left);
            Assert.That(duel.Tick, Is.EqualTo(54));
            Open();
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
            var baseline = new List<TickDigest>();
            for (int i = 1; i <= trace.Count; i++)
            {
                if (i == 42) duel.Order(duel.Left, new int2(34, 12));
                duel.Step();
                baseline.Add(TickDigest.Capture(duel.Manager, duel.Match));
            }
            Assert.That(TickDigest.FirstDifference(trace, baseline), Is.Null);
        }

        [UnityTest]
        public IEnumerator ASignalCannotSteerTheCameraOrRecoverTheFollow()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            var views = new List<Matrix4x4>();
            foreach (var mask in new[] { IntelMask.Radar, IntelMask.Sonar })
            for (int run = 0; run < 2; ++run)
            {
                duel.Spectator.PlaybackState.ObserverTeamIndex = -1;
                duel.Launch(111, 111);
                var manager = duel.Manager;
                var zoom = duel.View.GetComponent<StrategicZoomController>();
                zoom.InputBlocked = false;
                var unit = duel.Right;
                var pose = manager.GetComponentData<UnitPose>(unit);
                zoom.SetView(SpectatorView.Tactical, pose.Position);
                yield return null;
                Vector2 point = duel.View.WorldToScreenPoint(pose.Center);
                yield return input.Click(point);
                yield return input.Click(point);
                Assert.That(zoom.FollowedUnit, Is.EqualTo(unit));
                yield return null;
                if (run == 0) Capture(duel, mask.ToString(), 0);
                var before = duel.View.worldToCameraMatrix;
                manager.SetComponentData(unit, new TeamIntel { Team0 = new IntelEcho
                    { Mask = mask, Position = new float2(132, 90) } });
                var playback = duel.Spectator.PlaybackState;
                playback.ObserverTeamIndex = 0;
                playback.ApplyObserverIntel(manager);
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                yield return null;
                Assert.That(duel.View.worldToCameraMatrix, Is.EqualTo(before), "Hold the last authorized framing on release");
                if (run == 0) Capture(duel, mask.ToString(), 1);
                for (int i = 1; i <= 12; i++)
                {
                    pose.Position.x += run == 0 ? 1 : -1;
                    manager.SetComponentData(unit, pose);
                    zoom.SetZoom(1 - Mathf.Min(i, 12 - i) * .1f);
                    yield return null;
                    if (run == 0)
                    {
                        Capture(duel, mask.ToString(), i + 1);
                        views.Add(duel.View.worldToCameraMatrix);
                    }
                    else Assert.That(duel.View.worldToCameraMatrix, Is.EqualTo(views[i - 1]));
                }
                input.Roll(duel.View.pixelRect.center, -2);
                yield return new WaitForSecondsRealtime(.21f);
                Assert.That(duel.View.transform.eulerAngles.x, Is.InRange(54f, 60f));
                var links = manager.GetComponentData<UnitLayerLinks>(unit);
                var symbol = mask == IntelMask.Radar ? links.RadarSquare : links.SonarDiamond;
                zoom.SetView(SpectatorView.Tactical, new Vector2(132, 90));
                yield return null;
                point = duel.View.WorldToScreenPoint(manager.GetComponentData<LocalToWorld>(symbol).Position);
                yield return input.Click(point);
                yield return input.Click(point);
                playback.ObserverTeamIndex = -1;
                playback.ApplyObserverIntel(manager);
                zoom.SetView(SpectatorView.Near);
                yield return null;
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                if (run == 1) views.Clear();
            }
        }

        internal static void Capture(FixedEngagement duel, string clip, int frame, string environmentVariable = "RTS_FOLLOW_CAPTURE")
        {
            var folder = System.Environment.GetEnvironmentVariable(environmentVariable);
            if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            string csv = Path.Combine(folder, clip + ".csv");
            if (frame == 0)
                File.WriteAllText(csv, "frame,renderFrame,tick,team,zoom,selected,followed,focusX,focusY,focusZ,eyeX,eyeY,eyeZ,screenX,screenY\n");
            var view = duel.View;
            var zoom = view.GetComponent<StrategicZoomController>();
            var eye = view.transform.position;
            var focus = zoom.FocusPoint;
            uint Id(Entity unit) => unit == Entity.Null ? 0 : duel.Manager.GetComponentData<SimId>(unit).Value;
            var pixel = zoom.FollowedUnit != Entity.Null && SpectatorMotion.TryGetPose(duel.Manager, zoom.FollowedUnit, out var pose, out _)
                ? view.WorldToScreenPoint(pose.Center) : new Vector3(-1, -1, 0);
            File.AppendAllText(csv, System.FormattableString.Invariant(
                $"{frame},{Time.frameCount},{duel.Tick},{duel.Spectator.PlaybackState.ObserverTeamIndex},{zoom.ZoomPercent},{Id(zoom.SelectedUnit)},{Id(zoom.FollowedUnit)},{focus.x},{focus.y},{focus.z},{eye.x},{eye.y},{eye.z},{pixel.x},{pixel.y}\n"));
            var target = RenderTexture.GetTemporary(Screen.width, Screen.height, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                view.targetTexture = target;
                duel.CaptureFrame(target, pixels);
                File.WriteAllBytes(Path.Combine(folder, $"{clip}-{frame:D3}.png"), pixels.EncodeToPNG());
            }
            finally
            {
                view.targetTexture = null;
                Object.Destroy(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }
    }
}
#endif

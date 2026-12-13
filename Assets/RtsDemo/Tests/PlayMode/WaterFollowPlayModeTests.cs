#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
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
using static RtsDemo.Tests.PlayMode.SpectatorFollowPlayModeTests;

namespace RtsDemo.Tests.PlayMode
{
    public class WaterFollowPlayModeTests
    {
        private static void CheckContact(FixedEngagement duel, Entity target, bool sonar)
        {
            var manager = duel.Manager;
            var links = manager.GetComponentData<UnitLayerLinks>(target);
            float Alpha(Entity layer) => layer == Entity.Null ? 0 : manager.GetComponentData<UnitVisualParams>(layer).Value.x;
            Assert.That(Alpha(links.ChassisEntity) + Alpha(links.TurretEntity) + Alpha(links.ShadowEntity)
                + Alpha(links.IconEntity) + Alpha(links.RadarSquare) + Alpha(links.RadarHeading), Is.Zero);
            Assert.That(Alpha(links.SonarDiamond), Is.EqualTo(sonar ? 1 : 0));
            Assert.That(Alpha(links.SonarRings), Is.EqualTo(sonar ? 1 : 0));
            Assert.That(SpectatorMotion.TryGetPose(manager, target, out _, out _), Is.False);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(zoom.Projections.ContainsKey(target), Is.False);
            Assert.That(zoom.SelectionDetails, Is.Empty);
            if (!sonar) return;
            var marker = manager.GetComponentData<LocalTransform>(links.SonarDiamond);
            Assert.That(marker.Position.y, Is.EqualTo(3.15f).Within(.001f));
            Assert.That(manager.GetComponentData<UnitSeatColor>(links.SonarDiamond).Value, Is.EqualTo(new float4(1)));
        }

        private static IEnumerator Dive(FixedEngagement duel, SpectatorInput input, Entity unit)
        {
            var view = duel.View;
            var zoom = view.GetComponent<StrategicZoomController>();
            var target = duel.Manager.GetComponentData<UnitPose>(unit);
            zoom.SetView(SpectatorView.Tactical, target.Position);
            yield return null;
            Vector2 point = view.WorldToScreenPoint(target.Center);
            yield return input.Click(point);
            yield return input.Click(point);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(unit));
            Assert.That(zoom.IsChasing, Is.False);
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point + Vector2.up * 80 });
            yield return null;
            yield return null;
            Assert.That(view.transform.position.y, Is.LessThan(MapElevations.Default.WaterY));
        }

        [UnityTest]
        public IEnumerator WithdrawingTheSensorReleasesAnIdentifiedDiverEvenOnTheMap()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            foreach (bool overview in new[] { false, true })
            foreach (bool sonar in new[] { true, false })
            {
                var start = new int2(34, 24);
                var target = new int2(36, 24);
                duel.LaunchRoute((104, start, start), 0, (120, target, target));
                var zoom = duel.View.GetComponent<StrategicZoomController>();
                IntelMask Contact() => duel.Manager.GetComponentData<TeamIntel>(duel.Right).Team0.Mask;
                duel.Step();
                Assert.That(Contact() & IntelMask.Optical, Is.EqualTo(IntelMask.Optical));
                yield return Dive(duel, input, duel.Right);
                if (overview)
                {
                    zoom.SetView(SpectatorView.FullMap);
                    yield return null;
                }
                else yield return input.BeginPullback(duel.View);
                string clip = $"sensor-{(overview ? "map" : "dive")}-{(sonar ? "sonar" : "lost")}";
                Capture(duel, clip, 0);
                var retreat = new int2(sonar ? 32 : 28, 24);
                duel.Place(duel.Left, retreat, retreat);
                duel.Step();
                Assert.That(Contact(), Is.EqualTo(sonar ? IntelMask.Sonar : default));
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                yield return null;
                CheckContact(duel, duel.Right, sonar);
                Capture(duel, clip, 1);
                // Re-select as the owner, then switch back without another tick.
                var playback = duel.Spectator.PlaybackState;
                playback.ObserverTeamIndex = 1;
                playback.ApplyObserverIntel(duel.Manager);
                yield return Dive(duel, input, duel.Right);
                if (overview)
                {
                    zoom.SetView(SpectatorView.FullMap);
                    yield return null;
                }
                else yield return input.BeginPullback(duel.View);
                Capture(duel, clip, 2);
                playback.ObserverTeamIndex = 0;
                playback.ApplyObserverIntel(duel.Manager);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                yield return null;
                CheckContact(duel, duel.Right, sonar);
                Assert.That(duel.Tick, Is.EqualTo(2));
                Capture(duel, clip, 3);
                duel.Place(duel.Left, start, start);
                duel.Step();
                zoom.SetView(SpectatorView.Near);
                yield return null;
                Assert.That(SpectatorMotion.TryGetPose(duel.Manager, duel.Right, out _, out _));
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                Capture(duel, clip, 4);
            }
        }

        [UnityTest]
        public IEnumerator PausedSonarEchoHasTheSameCameraPickingAndMarkerAtTwoHiddenDepths()
        {
            using var input = new SpectatorInput();
            var camera = new List<Matrix4x4>();
            var diamonds = new List<float4x4>();
            var settled = Matrix4x4.identity;
            for (int run = 0; run < 2; run++)
            {
                // Replay from an identical camera, including its initial rotation and clipping planes.
                using var duel = new FixedEngagement();
                duel.LaunchRoute((104, new int2(34, 24), new int2(34, 30)));
                yield return Dive(duel, input, duel.Left);
                var playback = duel.Spectator.PlaybackState;
                var view = duel.View;
                var zoom = view.GetComponent<StrategicZoomController>();
                var target = duel.Left;
                var manager = duel.Manager;
                var body = manager.GetComponentData<UnitPose>(target);
                string clip = run == 0 ? "echo-shallow" : "echo-deep";
                Capture(duel, clip, 0);
                yield return input.BeginPullback(view);
                manager.SetComponentData(target, new TeamIntel { Team1 = new IntelEcho
                    { Position = body.Position, Mask = IntelMask.Sonar } });
                playback.ObserverTeamIndex = 1;
                playback.ApplyObserverIntel(manager);
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                // A single controlled change behind the intel boundary, with no new
                // simulation tick. The last permitted pose is identical in both runs.
                body.Elevation = run == 0 ? 2.5f : 1.25f;
                manager.SetComponentData(target, body);
                yield return new WaitForSecondsRealtime(.21f);
                CheckContact(duel, target, true);
                if (run == 0) settled = view.projectionMatrix * view.worldToCameraMatrix;
                else Assert.That(view.projectionMatrix * view.worldToCameraMatrix, Is.EqualTo(settled));
                var diamond = manager.GetComponentData<UnitLayerLinks>(target).SonarDiamond;
                for (int i = 0; i <= 24; i++)
                {
                    zoom.SetZoom(1 - Mathf.Min(i, 24 - i) * .075f);
                    yield return null;
                    CheckContact(duel, target, true);
                    var marker = manager.GetComponentData<LocalToWorld>(diamond);
                    var projected = view.projectionMatrix * view.worldToCameraMatrix;
                    if (run == 0)
                    {
                        camera.Add(projected);
                        diamonds.Add(marker.Value);
                    }
                    else
                    {
                        Assert.That(projected, Is.EqualTo(camera[i]));
                        Assert.That(marker.Value, Is.EqualTo(diamonds[i]));
                    }
                    Capture(duel, clip, i + 1);
                }
                Vector2 point = view.WorldToScreenPoint(manager.GetComponentData<LocalToWorld>(diamond).Position);
                Assert.That(view.pixelRect.Contains(point));
                yield return input.Click(point);
                yield return input.Click(point);
                CheckContact(duel, target, true);
                playback.ObserverTeamIndex = 0;
                playback.ApplyObserverIntel(manager);
                yield return null;
                Assert.That(SpectatorMotion.TryGetPose(manager, target, out _, out _));
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                Assert.That(duel.Tick, Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator NavalFollowCrossesTheWaterlineAndReturnsFromOverview()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            foreach (ushort id in new ushort[] { 103, 104, 120 })
            {
                void Open() => duel.LaunchRoute((id, new int2(34, 24), new int2(34, 30)), observer: 0);
                Open();
                yield return null;
                var view = duel.View;
                var zoom = view.GetComponent<StrategicZoomController>();
                var start = duel.Manager.GetComponentData<UnitPose>(duel.Left);
                Vector2 point = view.WorldToScreenPoint(start.Center);
                yield return input.Click(point);
                yield return input.Click(point);
                Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));

                var trace = new List<TickDigest>();
                var eye = view.transform;
                var origin = new Vector2(view.pixelWidth * .2f, view.pixelHeight * .25f);
                var previous = eye.position;
                var side = eye.rotation;
                string clip = "water-" + id;
                const int steps = 30;
                Capture(duel, clip, 0);
                for (int i = 1; i <= 2 * steps + 2; i++)
                {
                    duel.Step(.5f);
                    trace.Add(TickDigest.Capture(duel.Manager, duel.Match));
                    var state = new MouseState { position = origin + new Vector2(10, 6) * Mathf.Min(i - 1, steps) };
                    if (i <= steps) state = state.WithButton(MouseButton.Left);
                    if (i <= steps + 1) InputSystem.QueueStateEvent(input.Mouse, state);
                    // Change the zoom before the render. A wheel event in the following
                    // Update would put the camera one frame ahead of the captured layers.
                    if (i > steps + 2) zoom.ZoomBy(i <= steps + 17 ? -.075f : .075f);
                    yield return null;
                    Capture(duel, clip, i);
                    Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
                    Assert.That(zoom.IsChasing, Is.False);
                    Assert.That(eye.position.y, Is.GreaterThan(view.nearClipPlane), "Clear the flat seabed");
                    if (zoom.CurrentView == SpectatorView.Near)
                    {
                        Assert.That(SpectatorMotion.TryGetPose(duel.Manager, duel.Left, out var pose, out _));
                        Assert.That(zoom.FocusPoint, Is.EqualTo((Vector3)pose.Center));
                    }
                    // The test coroutine resumes after Update, before the follow
                    // controller publishes that frame's final pose in LateUpdate.
                    if (i <= steps + 2)
                    {
                        Assert.That(Vector3.Distance(previous, eye.position), Is.LessThan(.65f), $"orbit frame {i}");
                        previous = eye.position;
                        side = eye.rotation;
                    }
                    if (i == steps + 2)
                    {
                        Assert.That(eye.position.y, Is.LessThan(MapElevations.Default.WaterY - .25f), id.ToString());
                        Assert.That(eye.forward.y, Is.Positive, "Look up at the underside");
                        var layers = duel.Manager.GetComponentData<UnitLayerLinks>(duel.Left);
                        float Opacity(Entity layer) => duel.Manager.GetComponentData<UnitVisualParams>(layer).Value.x;
                        Assert.That(Opacity(layers.ShadowEntity), Is.Zero, "No shadow floating above the hull");
                        Assert.That(Opacity(layers.ChassisEntity), Is.EqualTo(1), "Opaque silhouette below the waves");
                    }
                    if (i == steps + 17)
                        Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                }
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
                Assert.That(Quaternion.Angle(eye.rotation, side), Is.LessThan(.1f));
                Assert.That(zoom.FocusPoint.z, Is.GreaterThan(start.Position.y));
                // Repeat via real input while paused at the end of the route.
                yield return input.WheelRoundTrip(point, zoom, duel.Left);
                Assert.That(eye.position.y, Is.LessThan(MapElevations.Default.WaterY));
                Open();
                var baseline = new List<TickDigest>();
                foreach (var _ in trace)
                {
                    duel.Step();
                    baseline.Add(TickDigest.Capture(duel.Manager, duel.Match));
                }
                Assert.That(TickDigest.FirstDifference(trace, baseline), Is.Null);
            }
        }
    }
}
#endif

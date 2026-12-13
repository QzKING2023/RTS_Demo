#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public class SpectatorFlightPlayModeTests
    {
        [UnityTest]
        public IEnumerator PicketAndOspreyCrossTheShoreTurnAndReturnFromTheMap()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            foreach (ushort id in new ushort[] { 105, 121 })
            {
                void Open()
                {
                    duel.LaunchRoute(id, new int2(11, 25), new int2(17, 25), 0,
                        114, new int2(15, 25), new int2(15, 25), allied: true);
                    using var query = duel.Manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam));
                    using var units = query.ToEntityArray(Allocator.Temp);
                    var vehicle = units.Where(u => duel.Manager.GetComponentData<UnitSeatTeam>(u).SeatIndex == 0
                        && duel.Manager.GetComponentData<UnitIdentity>(u).UnitId == 111)
                        .OrderBy(u => duel.Manager.GetComponentData<SimId>(u).Value).First();
                    duel.Place(vehicle, new int2(13, 25), new int2(13, 25));
                }
                void Step(int tick)
                {
                    if (tick == 116) duel.Order(duel.Left, new int2(11, 25));
                    duel.Step(.5f);
                }

                Open();
                var zoom = duel.View.GetComponent<StrategicZoomController>();
                var camera = duel.View.transform;
                var trace = new List<TickDigest>();
                yield return null;
                Vector2 point = duel.View.WorldToScreenPoint(duel.Manager.GetComponentData<UnitPose>(duel.Left).Center);
                yield return input.Click(point);
                yield return input.Click(point);
                Assert.That(zoom.IsChasing, Is.True);
                for (int i = 0; i <= 200; ++i)
                {
                    if (i > 0)
                    {
                        Step(i);
                        trace.Add(TickDigest.Capture(duel.Manager, duel.Match));
                    }
                    float wheel = i < 4 || i is >= 150 and < 159 ? -3 : i >= 180 ? 3 : 0;
                    var previous = camera.rotation;
                    // Drive the same wheel increment before yielding. A queued event would
                    // change the camera again in Update before we capture the last ECS draw.
                    if (wheel != 0) zoom.ZoomBy(wheel * .025f);
                    yield return null;
                    SpectatorFollowPlayModeTests.Capture(duel, $"flight-{id}", i, "RTS_FLIGHT_CAPTURE");
                    Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
                    if (i is > 4 and < 150)
                    {
                        Assert.That(Quaternion.Angle(camera.rotation, previous), Is.LessThan(10), $"Turn at {i}");
                        Assert.That(camera.position.y, Is.GreaterThan(zoom.FocusPoint.y));
                    }
                    if (i == 110) Assert.That(zoom.FocusLocation.x, Is.EqualTo(70).Within(.3f));
                    if (i == 164) Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                }
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
                Assert.That(SpectatorMotion.TryGetPose(duel.Manager, duel.Left, out var pose, out _));
                Assert.That(zoom.FocusPoint, Is.EqualTo((Vector3)pose.Center));
                Assert.That(zoom.FocusLocation.x, Is.LessThan(52));

                Open();
                var baseline = new List<TickDigest>();
                for (int i = 1; i <= trace.Count; i++)
                {
                    Step(i);
                    baseline.Add(TickDigest.Capture(duel.Manager, duel.Match));
                }
                Assert.That(TickDigest.FirstDifference(trace, baseline), Is.Null);
            }
        }

        [UnityTest]
        public IEnumerator LosingOpticalIdentificationOnTheMapDropsFlightAndAltitude()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.LaunchRoute(121, new int2(34, 12), new int2(37, 12));
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var observer = duel.Spectator.PlaybackState;
            var manager = duel.Manager;
            var pose = manager.GetComponentData<UnitPose>(duel.Left);
            void Identify(IntelMask mask)
            {
                manager.SetComponentData(duel.Left, new TeamIntel { Team1 = new IntelEcho { Mask = mask, Position = pose.Position } });
                observer.ObserverTeamIndex = 1;
                observer.ApplyObserverIntel(manager);
            }
            Identify(IntelMask.Optical);
            yield return null;
            Vector2 point = duel.View.WorldToScreenPoint(pose.Center);
            yield return input.Click(point);
            yield return input.Click(point);
            Assert.That(zoom.IsChasing, Is.True);
            for (int i = 0; i < 27; i++)
            {
                if (i == 13) Identify(IntelMask.Radar);
                if (i == 26) Identify(IntelMask.Optical);
                float wheel = i < 12 ? -3 : i >= 14 ? 3 : 0;
                if (wheel != 0) zoom.ZoomBy(wheel * .025f);
                yield return null;
                SpectatorFollowPlayModeTests.Capture(duel, "air-radar", i, "RTS_FLIGHT_CAPTURE");
                if (i == 12) Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                if (i < 13) continue;
                Assert.That(zoom.IsChasing, Is.False);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                if (i == 15)
                {
                    var radar = manager.GetComponentData<UnitLayerLinks>(duel.Left).RadarSquare;
                    Assert.That(manager.GetComponentData<LocalTransform>(radar).Position.y, Is.EqualTo(4.15f).Within(.001f));
                }
            }
            Assert.That(zoom.FocusLocation, Is.EqualTo(new Vector2(144, 104)));
        }

        [UnityTest]
        public IEnumerator LowPassClearsTheWesternPlateauAtBothPlaybackSpeeds()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            var map = MatchLaunchConfig.CreateDefault().BuildMap();
            int row = Enumerable.Range(0, map.Size.y).First(y => map[new int2(3, y)].Ramp == RampDirection.NegativeX);
            duel.LaunchRoute(105, new int2(1, row), new int2(5, row));
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var playback = duel.Spectator.PlaybackState;
            yield return null;
            Vector2 point = duel.View.WorldToScreenPoint(duel.Manager.GetComponentData<UnitPose>(duel.Left).Center);
            yield return input.Click(point);
            yield return input.Click(point);
            playback.IsPaused = false;
            for (int i = 0; i < 70; ++i)
            {
                playback.Speed = i < 35 ? .5f : 2;
                playback.ApplyTimeScale();
                duel.Step();
                yield return null;
                SpectatorFollowPlayModeTests.Capture(duel, "ramp", i, "RTS_FLIGHT_CAPTURE");
                Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
                for (int j = 0; j < 20; ++j)
                {
                    Vector3 sight = Vector3.Lerp(duel.View.transform.position, zoom.FocusPoint, j / 20f);
                    var grid = new float2(sight.x, sight.z) / map.CellSize;
                    var cell = (int2)math.floor(grid);
                    Assert.That(sight.y, Is.GreaterThan(MapQuery.SurfaceHeight(map[cell], grid - cell, map.Elevations)));
                }
            }
            Assert.That(zoom.FocusPoint.y, Is.EqualTo(5.5f).Within(.01f));
        }

        [UnityTest]
        public IEnumerator PicketTurnsTheCameraBehindItsFlightPath()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.LaunchRoute(105, new int2(34, 12), new int2(37, 12));
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            yield return null;
            Vector2 point = duel.View.WorldToScreenPoint(duel.Manager.GetComponentData<UnitPose>(duel.Left).Center);
            yield return input.Click(point);
            yield return input.Click(point);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
            var camera = duel.View.transform;
            for (int i = 1; i <= 40; ++i)
            {
                var previous = camera.rotation;
                duel.Step(.5f);
                yield return null;
                Assert.That(Quaternion.Angle(previous, camera.rotation), Is.LessThan(10), $"Frame {i}");
                Assert.That(camera.position.y, Is.GreaterThan(zoom.FocusPoint.y));
            }
            yield return new WaitForSecondsRealtime(1);
            Assert.That(camera.forward.x, Is.GreaterThan(.9f));
            for (int i = 0; i < 24; ++i)
            {
                var wheel = Vector2.up * (i < 12 ? -3 : 3);
                InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point, scroll = wheel });
                yield return null;
                Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
                if (i == 11) Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
            }
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
            // Crossing due south while partway back to north-up must not flip the view.
            zoom.SetZoom(.38f);
            duel.Order(duel.Left, new int2(34, 8));
            duel.Step();
            float until = Time.unscaledTime + 1;
            while (Time.unscaledTime < until)
            {
                var rotation = camera.rotation;
                yield return null;
                Assert.That(Quaternion.Angle(rotation, camera.rotation), Is.LessThan(10));
            }
            duel.Manager.SetComponentData(duel.Left, new Health { Current = 0 });
            duel.Step();
            Assert.That(zoom.IsChasing, Is.False);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
        }

        [UnityTest]
        public IEnumerator OrbitCanInspectTheOspreyFromBelowWhileChaseIsEngaged()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.LaunchRoute(121, new int2(34, 12), new int2(37, 12));
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var camera = duel.View.transform;
            yield return null;
            Vector2 point = duel.View.WorldToScreenPoint(duel.Manager.GetComponentData<UnitPose>(duel.Left).Center);
            yield return input.Click(point);
            yield return input.Click(point);
            Assert.That(zoom.IsChasing, Is.True);
            float distance = Vector3.Distance(camera.position, zoom.FocusPoint);
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null;
            point += new Vector2(220, 145);
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
            yield return null;
            yield return null;
            Assert.That(camera.position.y, Is.LessThan(zoom.FocusPoint.y));
            SpectatorFollowPlayModeTests.Capture(duel, "belly", 0, "RTS_FLIGHT_CAPTURE");
            var held = camera.rotation;
            for (int i = 0; i < 12; i++)
            {
                duel.Step();
                yield return null;
                Assert.That(Quaternion.Angle(camera.rotation, held), Is.LessThan(.05f));
            }
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point });
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.F));
            yield return null;
            Assert.That(zoom.IsChasing, Is.False);
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState());
            duel.Step();
            yield return null;
            Assert.That(Quaternion.Angle(camera.rotation, held), Is.LessThan(.05f));
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.F));
            yield return null;
            Assert.That(zoom.IsChasing, Is.True);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
            Assert.That(Vector3.Distance(camera.position, zoom.FocusPoint), Is.EqualTo(distance).Within(.001f));
            yield return new WaitForSecondsRealtime(1f);
            Assert.That(camera.position.y, Is.GreaterThan(zoom.FocusPoint.y));
            Assert.That(camera.forward.x, Is.GreaterThan(.9f));
        }
    }
}
#endif

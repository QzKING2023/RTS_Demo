#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public class SpectatorSelectionPlayModeTests
    {
        private static readonly string Folder = System.Environment.GetEnvironmentVariable("RTS_PICK_CAPTURE");

        private static void Capture(FixedEngagement duel, string name)
        {
            if (string.IsNullOrEmpty(Folder)) return;
            Directory.CreateDirectory(Folder);
            var target = RenderTexture.GetTemporary(Screen.width, Screen.height, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                duel.View.targetTexture = target;
                duel.CaptureFrame(target, pixels);
                File.WriteAllBytes(Path.Combine(Folder, $"{name}.png"), pixels.EncodeToPNG());
            }
            finally
            {
                duel.View.targetTexture = null;
                Object.Destroy(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator WheelReversalKeepsTheDisplayedUnitPickable()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            var pose = duel.Manager.GetComponentData<UnitPose>(duel.Left);
            zoom.SetView(SpectatorView.Tactical, pose.Position);
            yield return null;

            // Roll through the model/symbol handoff and back without settling.
            bool symbol = false;
            foreach (int direction in new[] { -1, 1 })
            {
                double deadline = Time.unscaledTimeAsDouble + 1;
                while (Time.unscaledTimeAsDouble < deadline)
                {
                    var pixel = duel.View.WorldToScreenPoint(pose.Center);
                    InputSystem.QueueStateEvent(input.Mouse,
                        new MouseState { position = pixel, scroll = Vector2.up * (3 * direction) });
                    yield return null;
                    Vector2 expected = duel.View.WorldToScreenPoint(pose.Center);
                    yield return null; // LateUpdate published the preceding frame's projection.
                    var item = zoom.Projections[duel.Left];
                    Assert.That(Vector2.Distance(item.Anchor, expected), Is.LessThan(1));
                    symbol = item.SymbolBounds.width > 0;
                    if (symbol == (direction < 0)) break;
                }
                Assert.That(symbol, Is.EqualTo(direction < 0));
                var point = zoom.Projections[duel.Left].DisplayCenter;
                yield return input.Click(point);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Left));
            }
        }

        [UnityTest]
        public IEnumerator OrbitFramesTheSelectedBodyAndClearsOnlyIdentifiedStructures()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            var manager = duel.Manager;
            var observer = duel.Spectator.PlaybackState;
            observer.ObserverTeamIndex = 0;
            observer.ApplyObserverIntel(manager);
            var pose = manager.GetComponentData<UnitPose>(duel.Left);
            zoom.SetView(SpectatorView.Near, pose.Position);
            yield return null;
            Vector2 point = duel.View.WorldToScreenPoint(pose.Center);
            yield return input.Click(point);
            Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Left));
            Vector2 start = point + Vector2.left * 60;
            Vector2 end = point + new Vector2(45, 70);
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = start }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = end }.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = end });
            yield return null;
            Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Left));
            Assert.That(zoom.FocusPoint, Is.EqualTo((Vector3)pose.Center));
            Assert.That(duel.View.transform.eulerAngles.x, Is.InRange(1f, 14f));
            Assert.That(duel.View.transform.eulerAngles.y, Is.InRange(15f, 30f));
            var camera = duel.View.transform.position;
            Assert.That(Vector3.Distance(camera, pose.Center), Is.InRange(3f, 10f));
            Capture(duel, "orbit");
            using var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitLayerLinks));
            using var units = query.ToEntityArray(Allocator.Persistent);
            var building = units.First(u => manager.GetComponentData<UnitIdentity>(u).IsStructure &&
                manager.GetComponentData<UnitSeatTeam>(u).TeamIndex == 1);
            manager.SetComponentData(building, new UnitPose
                { Position = new Unity.Mathematics.float2(camera.x, camera.z), Elevation = camera.y });
            yield return null;
            Assert.That(duel.View.transform.position, Is.EqualTo(camera), "A hidden building cannot affect orbit");
            Capture(duel, "orbit-hidden");
            observer.ObserverTeamIndex = -1;
            observer.ApplyObserverIntel(manager);
            yield return null;
            Assert.That(Vector3.Distance(duel.View.transform.position, camera), Is.GreaterThan(1.3f));
            Capture(duel, "orbit-identified");
            // Put the building on the final, blended line of sight as models fade out.
            observer.ObserverTeamIndex = 0;
            observer.ApplyObserverIntel(manager);
            zoom.SetZoom(.46f);
            var obstruction = zoom.FocusPoint - duel.View.transform.forward * 10;
            manager.SetComponentData(building, new UnitPose
                { Position = new Unity.Mathematics.float2(obstruction.x, obstruction.z), Elevation = obstruction.y });
            observer.ObserverTeamIndex = -1;
            observer.ApplyObserverIntel(manager);
            zoom.SetZoom(.4601f);
            var raised = duel.View.transform.rotation;
            foreach (float level in new[] { .46f, .4599f, .4601f })
            {
                zoom.SetZoom(level);
                var ray = new Ray(zoom.FocusPoint, -duel.View.transform.forward);
                Assert.That(Vector3.Cross(ray.direction, obstruction - ray.origin).magnitude, Is.GreaterThan(1f));
                Assert.That(Quaternion.Angle(raised, duel.View.transform.rotation), Is.LessThan(.25f));
            }
            zoom.SetView(SpectatorView.Near);
            foreach (var button in new[] { MouseButton.Right, MouseButton.Middle })
            {
                var location = zoom.FocusLocation;
                InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = start }.WithButton(button));
                yield return null;
                InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = end }.WithButton(button));
                yield return null;
                InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = end });
                yield return null;
                Assert.That(zoom.FocusLocation, Is.Not.EqualTo(location));
            }
        }

        [UnityTest]
        public IEnumerator OnlyConsecutiveClicksOnTheSameIdentifiedInstanceCanRequestFollow()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            zoom.SetView(SpectatorView.FullMap);
            var manager = duel.Manager;
            var observer = duel.Spectator.PlaybackState;
            var links = manager.GetComponentData<UnitLayerLinks>(duel.Right);
            Vector2 Pixel(Entity layer) =>
                duel.View.WorldToScreenPoint(manager.GetComponentData<LocalToWorld>(layer).Position);
            yield return null;
            yield return input.Click(Pixel(manager.GetComponentData<UnitLayerLinks>(duel.Left).IconEntity));
            yield return input.Click(Pixel(links.IconEntity));
            Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Right));
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            yield return input.Click(Pixel(links.IconEntity));
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Right));
            zoom.SetView(SpectatorView.FullMap);
            // One paused observer change can invalidate the selection before the next draw.
            observer.ObserverTeamIndex = 0;
            observer.ApplyObserverIntel(manager);
            observer.ObserverTeamIndex = -1;
            observer.ApplyObserverIntel(manager);
            yield return null;
            Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
            observer.ObserverTeamIndex = 0;
            observer.ApplyObserverIntel(manager);
            foreach (var mask in new[] { IntelMask.Radar, IntelMask.Sonar })
            {
                manager.SetComponentData(duel.Right, new TeamIntel { Team0 = new IntelEcho
                    { Mask = mask, Position = new Unity.Mathematics.float2(132, 90) } });
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
                yield return input.Click(Pixel(mask == IntelMask.Radar ? links.RadarSquare : links.SonarDiamond));
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null), mask.ToString());
            }
            observer.ObserverTeamIndex = -1;
            observer.ApplyObserverIntel(manager);
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            var friendly = manager.GetComponentData<UnitLayerLinks>(duel.Left).IconEntity;
            yield return input.Click(Pixel(friendly));
            yield return input.Click(Pixel(friendly));
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
            zoom.SetView(SpectatorView.FullMap);
            yield return null;
            yield return input.Click(Pixel(links.IconEntity));
            yield return null;
            Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Right), "Selection retains the new target's continuity");
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            duel.Launch(111, 111);
            Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
        }

        [UnityTest]
        public IEnumerator PicksTheRenderedInstanceAcrossTheHandoffWithoutMovingTheMap()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            var manager = duel.Manager;
            if (!string.IsNullOrEmpty(Folder))
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(Path.Combine(Folder, "selection.csv"), "width,height,frame,zoom,x,y,unitId,simId\n");
            }
            using var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitLayerLinks));
            using var units = query.ToEntityArray(Allocator.Persistent);
            var building = units.First(u => manager.GetComponentData<UnitIdentity>(u).IsStructure);
            foreach (var (unit, level) in new[] { (duel.Left, .15f), (duel.Right, .15f), (building, .15f),
                (duel.Left, .54f), (duel.Right, .62f), (duel.Left, 1f), (building, 1f) })
            {
                var pose = manager.GetComponentData<UnitPose>(unit);
                zoom.FocusWorldPosition(pose.Position);
                zoom.SetZoom(level);
                yield return null;
                var before = duel.View.worldToCameraMatrix;
                var point = zoom.Projections[unit].DisplayCenter;
                yield return input.Click(point);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(unit), $"pick {unit} at {level}, pixel {point}");
                Assert.That(duel.View.worldToCameraMatrix, Is.EqualTo(before));
                Assert.That(duel.Tick, Is.Zero);
                if (!string.IsNullOrEmpty(Folder))
                {
                    uint selected = manager.GetComponentData<SimId>(zoom.SelectedUnit).Value;
                    Capture(duel, $"pick-{level:F2}-{selected}");
                    File.AppendAllText(Path.Combine(Folder, "selection.csv"),
                        $"{Screen.width},{Screen.height},{Time.frameCount},{level},{point.x},{point.y}," +
                        $"{manager.GetComponentData<UnitIdentity>(unit).UnitId},{selected}\n");
                }
            }
        }
    }
}
#endif

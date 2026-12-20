using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Core;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace RtsDemo.Tests.PlayMode
{
    public class SpectatorHudPlayModeTests
    {
        private const string PanelSettingsPath = "Assets/RtsDemo/Presentation/UI/SpectatorPanelSettings.asset";
        private const string ThemePath = "Assets/RtsDemo/Presentation/UI/SpectatorTheme.tss";
        private const string HudUxmlPath = "Assets/RtsDemo/Presentation/UI/SpectatorHud.uxml";
        private const string UnitCatalogPath = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";
        private const string UnitMaterialPath = "Assets/RtsDemo/Presentation/UnitDotsUnlit.mat";
        private const string OpaqueMatPath = "Assets/RtsDemo/Presentation/BattlefieldUnlitOpaque.mat";
        private const string OverlayMatPath = "Assets/RtsDemo/Presentation/BattlefieldUnlitOverlay.mat";

        private GameObject hudGo;
        private PanelSettings clonedSettings;
        private RenderTexture targetTexture;

        [TearDown]
        public void TearDown()
        {
            if (hudGo != null)
            {
                Object.DestroyImmediate(hudGo);
                hudGo = null;
            }
            if (clonedSettings != null)
            {
                Object.DestroyImmediate(clonedSettings);
                clonedSettings = null;
            }
            if (targetTexture != null)
            {
                targetTexture.Release();
                Object.DestroyImmediate(targetTexture);
                targetTexture = null;
            }
            Time.timeScale = 1f;
        }

#if UNITY_EDITOR
        private void CaptureMarker(string variable, string file)
        {
            var folder = System.Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
                var old = RenderTexture.active;
                var image = new Texture2D(targetTexture.width, targetTexture.height, TextureFormat.RGBA32, false);
                try
                {
                    RenderTexture.active = targetTexture;
                    image.ReadPixels(new Rect(0, 0, targetTexture.width, targetTexture.height), 0, 0);
                    File.WriteAllBytes(Path.Combine(folder, file), image.EncodeToPNG());
                }
                finally
                {
                    RenderTexture.active = old;
                    Object.Destroy(image);
                }
            }
        }

        [UnityTest]
        public IEnumerator DenseSymbolsWide() => DenseSymbols(720);

        [UnityTest]
        public IEnumerator DenseSymbolsTall() => DenseSymbols(800);

        private IEnumerator DenseSymbols(int height)
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.LaunchRoute((105, new(15, 25), new(17, 25)), -1,
                (121, new(16, 25), new(18, 27)));
            var hud = CreateHudAtResolution(1280, height);
            hud.SetBootstrap(duel.Spectator);
            clonedSettings.clearColor = true;
            var target = RenderTexture.GetTemporary(1280, height, 24);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            try
            {
                duel.View.targetTexture = target;
                zoom.SetView(SpectatorView.FullMap);
                var manager = duel.Manager;
                void Stack(float x, float z)
                {
                    using var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitPose));
                    using var units = query.ToEntityArray(Unity.Collections.Allocator.Temp);
                    foreach (var unit in units)
                        manager.SetComponentData(unit, new UnitPose { Position = new Unity.Mathematics.float2(x, z), Elevation = 2 });
                }
                Stack(8, 102);
                yield return null;
                yield return null;
                yield return null;
                var badge = hud.Root.Q<Label>(className: "symbol-count");
                Assert.That(badge, Is.Not.Null, $"No badge for {zoom.Projections.Count} overlapping units");
                Assert.That(int.Parse(badge.text) + zoom.Projections.Values.Count(p => p.SymbolBounds.width > 0),
                    Is.EqualTo(zoom.Projections.Count));
                Vector2 BadgePoint()
                {
                    var center = hud.Root.Q<Label>(className: "symbol-count").worldBound.center;
                    center *= 1280f / hud.Root.contentRect.width;
                    return new Vector2(center.x, height - center.y);
                }

                var folder = System.Environment.GetEnvironmentVariable("RTS_DENSE_CAPTURE");
                void Capture(string stage)
                {
                    if (string.IsNullOrEmpty(folder)) return;
                    CaptureMarker("RTS_DENSE_CAPTURE", $"{height}-{stage}-hud.png");
                    var frame = new Texture2D(1280, height, TextureFormat.RGB24, false);
                    duel.CaptureFrame(target, frame);
                    File.WriteAllBytes(Path.Combine(folder, $"{height}-{stage}.png"), frame.EncodeToPNG());
                    Object.Destroy(frame);
                    File.WriteAllLines(Path.Combine(folder, $"{height}-{stage}.csv"),
                        new[] { "frame,sim,anchorX,anchorY,displayX,displayY,folded,selected,followed" }
                            .Concat(zoom.Projections.Select(pair =>
                            {
                                var p = pair.Value;
                                return $"{Time.frameCount},{p.SimId},{p.Anchor.x:F2},{p.Anchor.y:F2}," +
                                    $"{p.DisplayCenter.x:F2},{p.DisplayCenter.y:F2},{p.Crowded}," +
                                    $"{zoom.SelectedUnit == pair.Key},{zoom.FollowedUnit == pair.Key}";
                            })));
                }
                Capture("folded");
                var focus = zoom.FocusPoint;
                var members = zoom.Projections.Where(pair => pair.Value.Crowded).Select(pair => pair.Key).ToArray();
                var point = BadgePoint();
                Assert.That(zoom.OnBattlefield(point), Is.True, point.ToString());
                yield return input.Click(point);
                yield return null;
                Capture("expanded");
                Assert.That(zoom.FocusPoint, Is.EqualTo(focus));
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                Assert.That(hud.Root.Q<Label>(className: "symbol-count"), Is.Null);
                foreach (var a in members)
                {
                    var symbol = zoom.Projections[a];
                    Assert.That(symbol.SymbolBounds.width, Is.Positive);
                    Assert.That(zoom.OnBattlefield(symbol.DisplayCenter), Is.True);
                    foreach (var b in zoom.Projections)
                        if (b.Key != a) Assert.That(symbol.SymbolBounds.Overlaps(b.Value.SymbolBounds), Is.False);
                }
                var blank = new Vector2(850, height / 2);
                yield return input.Click(blank);
                yield return null;
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                Assert.That(hud.Root.Q<Label>(className: "symbol-count"), Is.Not.Null);
                Capture("collapsed");
                yield return input.Click(blank);
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Tactical));
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
                yield return null;
                yield return input.Click(BadgePoint());
                yield return null;
                var chosen = height == 720 ? duel.Right : members.Single(e => zoom.Projections[e].SimId == 9);
                Assert.That(members, Does.Contain(chosen));
                var click = zoom.Projections[chosen].DisplayCenter;
                yield return input.Click(click);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(chosen));
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                Capture("single");
                yield return input.Click(click);
                Assert.That(zoom.FollowedUnit, Is.EqualTo(chosen));
                Assert.That(zoom.IsChasing, Is.EqualTo(height == 720));
                yield return null;
                Capture("double");
                yield return input.WheelRoundTrip(blank, zoom, chosen);
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
                yield return null;
                Assert.That(zoom.Projections[chosen].Crowded, Is.False);
                Capture("return");
                int team = manager.GetComponentData<UnitSeatTeam>(chosen).TeamIndex;
                hud.SetObserverTeam(1 - team);
                yield return null;
                yield return null;
                Assert.That(zoom.Projections.ContainsKey(chosen), Is.False);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                Capture("switch");
                hud.SetObserverTeam(-1);
                yield return null;
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                yield return null;
                yield return input.Click(BadgePoint());
                yield return null;
                var former = zoom.Projections[duel.Right].DisplayCenter;
                yield return input.Click(former);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Right));
                hud.SetObserverTeam(0);
                yield return null;
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                yield return input.Click(former);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null), "The second click must not select a replacement");
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                var authorized = zoom.Projections.Values.Select(p => p.DisplayCenter).ToArray();
                manager.SetComponentData(duel.Right, new UnitPose { Position = new Unity.Mathematics.float2(250, 180), Elevation = -12 });
                manager.SetComponentData(duel.Right, new TeamIntel { Team0 = new IntelEcho
                    { Mask = IntelMask.Sonar, Position = new Unity.Mathematics.float2(8, 102) } });
                yield return null;
                Assert.That(zoom.Projections.Values.Select(p => p.DisplayCenter), Is.EqualTo(authorized));
                Assert.That(zoom.FocusPoint, Is.EqualTo(focus));
                hud.ToggleCleanView();
                yield return null;
                yield return null;
                Assert.That(hud.Root.Q<Label>(className: "symbol-count"), Is.Null);
                hud.ToggleCleanView();
                yield return null;
                yield return null;
                Assert.That(hud.Root.Q<Label>(className: "symbol-count"), Is.Not.Null);
                yield return input.Click(BadgePoint());
                yield return null;
                manager.SetComponentData(duel.Left, new Health { Current = 0 });
                duel.Step();
                yield return null;
                Assert.That(zoom.Projections.ContainsKey(duel.Left), Is.False);
                duel.LaunchRoute((105, new(15, 25), new(17, 25)), 0);
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
                yield return null;
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                yield return input.Click(blank);
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Tactical));

                duel.LaunchRoute((105, new(15, 25), new(17, 25)));
                manager = duel.Manager;
                Stack(1, 206);
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
                yield return null;
                yield return null;
                var corner = BadgePoint();
                var drag = new MouseState { position = corner }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left);
                InputSystem.QueueStateEvent(input.Mouse, drag);
                yield return null;
                drag.position += Vector2.right * 9;
                InputSystem.QueueStateEvent(input.Mouse, drag);
                yield return null;
                InputSystem.QueueStateEvent(input.Mouse, drag.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left, false));
                yield return null;
                Assert.That(hud.Root.Q<Label>(className: "symbol-count"), Is.Not.Null);
                hud.OpenMatchmaker();
                yield return null;
                yield return input.Click(corner);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                hud.CloseMatchmaker();
                hud.SetAnalyticsDrawerOpen(true);
                yield return null;
                yield return null;
                var drawer = hud.Root.Q("analytics-drawer-host").worldBound.center * (1280f / hud.Root.contentRect.width);
                var overHud = new Vector2(drawer.x, height - drawer.y);
                Assert.That(zoom.OnBattlefield(overHud), Is.False);
                yield return input.Click(overHud);
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                hud.SetAnalyticsDrawerOpen(false);
                yield return null;
                yield return null;
                yield return input.Click(BadgePoint());
                yield return null;
                Capture("corner");
                Assert.That(zoom.Projections.Values.All(p => !p.Crowded && zoom.OnBattlefield(p.DisplayCenter)), Is.True);

                var opening = MatchLaunchConfig.CreateDefault(4);
                opening.Scenario = new ScenarioDeployment(ScenarioKind.Static, 64, new[] { 1, 0, 0, 0 });
                duel.Spectator.LaunchMatch(opening);
                manager = duel.Manager;
                Stack(144, 102);
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
                yield return null;
                yield return null;
                var remaining = zoom.Projections.Where(pair => pair.Value.Crowded).Select(pair => pair.Key).ToHashSet();
                Assert.That(remaining.Count, Is.GreaterThan(36));
                for (int page = 1; page <= 4; page++)
                {
                    yield return input.Click(BadgePoint());
                    yield return null;
                    Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                    var visible = zoom.Projections.Where(p => !p.Value.Crowded).Select(p => p.Key).ToArray();
                    remaining.ExceptWith(visible);
                    var count = hud.Root.Q<Label>(className: "symbol-count");
                    Assert.That(count, Is.Not.Null);
                    Assert.That(int.Parse(count.text) + visible.Length, Is.EqualTo(zoom.Projections.Count));
                    Capture($"page-{page}");
                }
                Assert.That(remaining, Is.Empty, "The count should advance beyond the first two pages");

                var distant = zoom.Projections.First(p => !p.Value.Crowded &&
                    Vector2.Distance(p.Value.DisplayCenter, p.Value.Anchor) > 80);
                yield return input.Click(distant.Value.DisplayCenter);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(distant.Key));
                var second = zoom.Projections.First(p => p.Key != distant.Key && !p.Value.Crowded);
                yield return input.Click(second.Value.DisplayCenter);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(second.Key));
                yield return input.Click(new Vector2(950, height / 2));
                yield return null;
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                var formerSlot = zoom.Projections[distant.Key];
                Assert.That(formerSlot.Crowded || Vector2.Distance(formerSlot.DisplayCenter, formerSlot.Anchor) < 80,
                    Is.True, "Closing an expansion must release a formerly selected distant slot");

                // Leave just a 3 x 3 patch of local slots in the HUD.
                var anchor = zoom.Projections[second.Key].Anchor;
                var scale = hud.Root.contentRect.width / 1280f;
                void Cover(float x, float y, float w, float h)
                {
                    var mask = new VisualElement();
                    mask.style.position = Position.Absolute;
                    mask.style.left = x * scale;
                    mask.style.bottom = y * scale;
                    mask.style.width = w * scale;
                    mask.style.height = h * scale;
                    hud.Root.Add(mask);
                }
                Cover(0, 0, anchor.x - 80, height);
                Cover(anchor.x + 80, 0, 1280, height);
                Cover(0, 0, 1280, anchor.y - 60);
                Cover(0, anchor.y + 60, 1280, height);
                yield return null;
                yield return null;
                yield return null;
                var safePoint = BadgePoint();
                Assert.That(zoom.OnBattlefield(safePoint), Is.True);
                var safeBadge = new Rect(safePoint - new Vector2(22, 15), new Vector2(44, 30));
                Assert.That(zoom.Projections.Values.Any(p => !p.Crowded && p.SymbolBounds.Overlaps(safeBadge)), Is.False);
                Assert.That(zoom.Projections[second.Key].Crowded, Is.False);
                var hidden = zoom.Projections.Where(p => p.Value.Crowded).Select(p => p.Key).ToArray();
                yield return input.Click(safePoint);
                yield return null;
                Assert.That(hidden.Any(e => !zoom.Projections[e].Crowded), Is.True);
            }
            finally
            {
                duel.View.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator OverlappingAirWide() => OverlappingAir(720);

        [UnityTest]
        public IEnumerator OverlappingAirTall() => OverlappingAir(800);

        private IEnumerator OverlappingAir(int height)
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.LaunchRoute((105, new(15, 25), new(17, 25)), 0,
                (121, new(15, 25), new(18, 27)), allied: true);
            var hud = CreateHudAtResolution(1280, height);
            hud.SetBootstrap(duel.Spectator);
            clonedSettings.clearColor = true;
            var target = RenderTexture.GetTemporary(1280, height, 24);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var folder = System.Environment.GetEnvironmentVariable("RTS_LAYOUT_CAPTURE");
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, $"layout-{height}.csv"),
                    "stage,frame,sim,anchorX,anchorY,displayX,displayY,selected,followed\n");
                File.WriteAllText(Path.Combine(folder, $"clicks-{height}.csv"), "frame,x,y,selected,followed\n");
            }
            IEnumerator Click(Vector2 point, Entity expected)
            {
                Assert.That(zoom.OnBattlefield(point), Is.True);
                yield return input.Click(point);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(expected));
                if (!string.IsNullOrEmpty(folder))
                    File.AppendAllText(Path.Combine(folder, $"clicks-{height}.csv"),
                        $"{Time.frameCount},{point.x:F2},{point.y:F2},{zoom.Projections[expected].SimId},{zoom.FollowedUnit == expected}\n");
            }
            void Capture(string stage)
            {
                if (string.IsNullOrEmpty(folder)) return;
                CaptureMarker("RTS_LAYOUT_CAPTURE", $"{height}-{stage}-hud.png");
                var frame = new Texture2D(target.width, height, TextureFormat.RGB24, false);
                duel.CaptureFrame(target, frame);
                File.WriteAllBytes(Path.Combine(folder, $"{height}-{stage}.png"), frame.EncodeToPNG());
                Object.Destroy(frame);
                foreach (var pair in zoom.Projections)
                {
                    var p = pair.Value;
                    File.AppendAllText(Path.Combine(folder, $"layout-{height}.csv"),
                        $"{stage},{Time.frameCount},{p.SimId},{p.Anchor.x:F2},{p.Anchor.y:F2}," +
                        $"{p.DisplayCenter.x:F2},{p.DisplayCenter.y:F2},{zoom.SelectedUnit == pair.Key},{zoom.FollowedUnit == pair.Key}\n");
                }
            }
            try
            {
                duel.View.targetTexture = target;
                zoom.SetView(SpectatorView.FullMap);
                yield return null;
                yield return null;
                var low = zoom.Projections[duel.Left];
                var high = zoom.Projections[duel.Right];
                Assert.That(Vector2.Distance(low.Anchor, high.Anchor), Is.LessThan(6f));
                Assert.That(low.SymbolBounds.Overlaps(high.SymbolBounds), Is.False);
                Capture("pair");
                yield return null;
                Capture("paused");
                Assert.That(zoom.Projections[duel.Right].DisplayCenter, Is.EqualTo(high.DisplayCenter));
                // At the old high-air anchor only the low aircraft remains.
                yield return Click(high.Anchor, duel.Left);
                yield return Click(high.DisplayCenter, duel.Right);
                yield return Click(high.DisplayCenter, duel.Right);
                Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Right));

                yield return null;
                Assert.That(zoom.FocusPoint, Is.EqualTo((Vector3)duel.Manager.GetComponentData<UnitPose>(duel.Right).Center));
                yield return input.WheelRoundTrip(new Vector2(640, height / 2), zoom, duel.Right);

                // Identical aircraft cross on adjacent parallel tracks, a friendly unit below.
                duel.LaunchRoute((105, new(14, 25), new(24, 25)), 0,
                    (105, new(16, 26), new(6, 26)), allied: true);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                zoom.SetView(SpectatorView.FullMap);
                var manager = duel.Manager;
                Entity ally, enemy;
                using (var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam)))
                using (var units = query.ToEntityArray(Unity.Collections.Allocator.Temp))
                {
                    // Seat 1 also owns a base. ECS chunk order varies across suite runs.
                    // Use the mobile reserve from the recorded crossing, leaving the base at the edge.
                    ally = units.Single(e => manager.GetComponentData<SimId>(e).Value == 12);
                    enemy = units.First(e => manager.GetComponentData<UnitSeatTeam>(e).TeamIndex == 1);
                }
                manager.SetComponentData(ally, new UnitPose { Position = new Unity.Mathematics.float2(62, 102), Elevation = 2 });
                yield return null;
                yield return null;
                var trio = new[] { duel.Left, duel.Right, ally };
                void CheckTrio()
                {
                    foreach (var a in trio)
                    foreach (var b in trio)
                    {
                        if (a == b) continue;
                        var left = zoom.Projections[a];
                        Assert.That(left.SymbolBounds.Overlaps(zoom.Projections[b].SymbolBounds), Is.False);
                        Assert.That(zoom.OnBattlefield(left.DisplayCenter), Is.True);
                    }
                }
                CheckTrio();
                Capture("three");
                // Preserve all three collision-free slots through small reversals.
                var offsets = trio.ToDictionary(e => e,
                    e => zoom.Projections[e].DisplayCenter - zoom.Projections[e].Anchor);
                Assert.That(offsets[duel.Right].y, Is.EqualTo(40).Within(.1f));
                foreach (var level in new[] { .151f, .15f })
                {
                    zoom.SetZoom(level);
                    yield return null;
                    CheckTrio();
                    foreach (var e in trio)
                    {
                        var shifted = zoom.Projections[e];
                        Assert.That(Vector2.Distance(shifted.DisplayCenter - shifted.Anchor, offsets[e]),
                            Is.LessThan(.1f), $"Slot changed for {shifted.SimId} at {level}");
                    }
                }
                var edge = zoom.Projections.First(pair => pair.Value.SimId == 4);
                yield return Click(edge.Value.DisplayCenter, edge.Key);
                yield return null;
                Capture("edge");
                var centers = trio.Select(e => zoom.Projections[e].DisplayCenter).ToArray();
                manager.SetComponentData(enemy, new UnitPose { Position = new Unity.Mathematics.float2(62, 102), Elevation = -12 });
                manager.SetComponentData(enemy, new TeamIntel { Team0 = new IntelEcho
                    { Mask = IntelMask.Sonar, Position = new Unity.Mathematics.float2(62, 102) } });
                yield return null;
                Assert.That(zoom.Projections.ContainsKey(enemy), Is.False);
                Assert.That(trio.Select(e => zoom.Projections[e].DisplayCenter), Is.EqualTo(centers));
                foreach (var unit in trio)
                {
                    yield return Click(zoom.Projections[unit].DisplayCenter, unit);
                    CheckTrio();
                }
                var tracked = duel.Right;
                var click = zoom.Projections[tracked].DisplayCenter;
                yield return Click(click, tracked);
                yield return Click(click, tracked);
                Assert.That(zoom.FollowedUnit, Is.EqualTo(tracked));
                zoom.SetView(SpectatorView.FullMap);
                for (int i = 0; i < 180; ++i)
                {
                    duel.Step();
                    yield return null;
                    Assert.That(zoom.FollowedUnit, Is.EqualTo(tracked));
                    if (i is 15 or 16 or 17 or 179) Capture($"cross-{i}");
                }
                Assert.That(zoom.Projections[tracked].Anchor.x, Is.LessThan(zoom.Projections[duel.Left].Anchor.x));
                Assert.That(zoom.Projections[tracked].DisplayCenter, Is.EqualTo(zoom.Projections[tracked].Anchor));
                zoom.SetView(SpectatorView.Near);
                yield return null;
                Assert.That(zoom.FollowedUnit, Is.EqualTo(tracked));
            }
            finally
            {
                duel.View.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator AirBandsAtWideScreen() => AirBands(720);

        [UnityTest]
        public IEnumerator AirBandsAtTallScreen() => AirBands(800);

        [UnityTest]
        public IEnumerator DepthBandsAtWideScreen() => DepthBands(720);

        [UnityTest]
        public IEnumerator DepthBandsAtTallScreen() => DepthBands(800);

        private IEnumerator DepthBands(int height)
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.LaunchRoute((104, new(34, 24), new(34, 30)), 0,
                (120, new(34, 30), new(34, 24)), true,
                (0, 111, new(30, 12)), (1, 214, new(34, 12)), (2, 311, new(38, 12)),
                (0, 103, new(34, 27)), (0, 105, new(28, 24)), (3, 121, new(28, 30)));
            var hud = CreateHudAtResolution(1280, height);
            hud.SetBootstrap(duel.Spectator);
            clonedSettings.clearColor = true;
            var target = RenderTexture.GetTemporary(1280, height, 24);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            void Capture(string phase)
            {
                const string variable = "RTS_DEPTH_CAPTURE";
                var folder = System.Environment.GetEnvironmentVariable(variable);
                if (string.IsNullOrEmpty(folder)) return;
                CaptureMarker(variable, $"{height}-{phase}-hud.png");
                var frame = new Texture2D(target.width, height, TextureFormat.RGB24, false);
                duel.CaptureFrame(target, frame);
                File.WriteAllBytes(Path.Combine(folder, $"{height}-{phase}.png"), frame.EncodeToPNG());
                Object.Destroy(frame);
            }
            try
            {
                duel.View.targetTexture = target;
                // Stack before the first presentation sample so a paused frame sees the new pose.
                using (var units = duel.Manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitPose)))
                using (var all = units.ToEntityArray(Unity.Collections.Allocator.Temp))
                {
                    Entity Find(int id) => all.First(e => duel.Manager.GetComponentData<UnitIdentity>(e).UnitId == id);
                    duel.Manager.SetComponentData(Find(103), duel.Manager.GetComponentData<UnitPose>(Find(111)));
                }
                foreach (var mode in new[] { SpectatorView.Tactical, SpectatorView.FullMap })
                {
                    zoom.SetView(mode, new Vector2(138, 110));
                    yield return null;
                    yield return null;
                    var shallow = zoom.Projections[duel.Left];
                    var deep = zoom.Projections[duel.Right];
                    Assert.That(shallow.SideMark.width, Is.Positive);
                    Assert.That(deep.SideMark.height, Is.GreaterThan(shallow.SideMark.height));
                    Assert.That(deep.GuideEnd.HasValue, Is.EqualTo(mode == SpectatorView.Tactical));
                    foreach (var unit in new[] { duel.Left, duel.Right })
                    {
                        if (mode == SpectatorView.Tactical)
                        {
                            zoom.SetView(mode, duel.Manager.GetComponentData<UnitPose>(unit).Position);
                            yield return null;
                            yield return null;
                        }
                        var mark = zoom.Projections[unit].SideMark.center;
                        Assert.That(zoom.OnBattlefield(mark), Is.True, $"{mode} {mark}");
                        yield return input.Click(mark);
                        yield return null;
                        Assert.That(zoom.SelectedUnit, Is.EqualTo(unit));
                        var label = hud.Root.Q<Label>("selection-details");
                        string band = unit == duel.Left ? "Shallow" : "Deep";
                        Assert.That(label.text, Does.Contain("Submerged").And.Contain(band)
                            .And.Contain($"{duel.Manager.GetComponentData<UnitPose>(unit).Elevation:F2}"));
                        Capture($"{mode}-{band}");
                    }
                }
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.G));
                yield return null;
                yield return null;
                Capture("Mono");
                SpectatorProjection Symbol(int id) => zoom.Projections.Where(pair =>
                    duel.Manager.GetComponentData<UnitIdentity>(pair.Key).UnitId == id)
                    .OrderBy(pair => pair.Value.SimId).First().Value;
                var widths = new[] { 111, 214, 311 }.Select(id => Mathf.RoundToInt(Symbol(id).SymbolBounds.width));
                Assert.That(widths.Distinct().Count(), Is.EqualTo(3));
                // Isolate picking at a shared anchor without advancing the match.
                Entity Unit(int id)
                {
                    var simId = Symbol(id).SimId;
                    return zoom.Projections.First(p => p.Value.SimId == simId).Key;
                }

                yield return null;
                yield return null;
                Assert.That(Symbol(103).Anchor, Is.EqualTo(Symbol(111).Anchor));
                Assert.That(Symbol(103).SymbolBounds.Overlaps(Symbol(111).SymbolBounds), Is.False);
                Capture("ShoreStack");
                // Nominal 28 px. Sample inside the cut corner, facet, lobe or ear, then the tier plaque.
                foreach (bool tier in new[] { false, true })
                foreach (int id in new[] { 103, 111, 214, 311 })
                {
                    var unit = Unit(id);
                    var symbol = zoom.Projections[unit];
                    Assert.That(symbol.SideMark.width, Is.Zero);
                    float edge = id switch { 111 => 10, 214 => 13, _ => 12 };
                    var hit = symbol.DisplayCenter + (tier ? Vector2.down * 12 : Vector2.right * edge);
                    yield return input.Click(hit);
                    yield return null; // Let selection priority settle before aiming at the next symbol.
                    Assert.That(zoom.SelectedUnit, Is.EqualTo(unit), $"Unit {id} at {hit}");
                    Assert.That(zoom.SelectionDetails, Does.StartWith(id == 103 ? "SeaSurface" : "Land"));
                }
                Assert.That(Symbol(105).SideMark.width, Is.Positive);
                Assert.That(Symbol(121).SideMark.width, Is.Positive);
                var deepMark = zoom.Projections[duel.Right].SideMark.center;
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.V));
                yield return null;
                yield return null;
                Assert.That(zoom.Projections[duel.Right].HitBounds.Contains(deepMark), Is.False);
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.H));
                yield return null;
                yield return null;
                Assert.That(zoom.Projections[duel.Right].SymbolBounds.width, Is.Zero);
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.H, Key.V));
                yield return null;
                yield return null;
                yield return input.Click(zoom.Projections[duel.Right].SideMark.center);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Right));
                var observer = duel.Spectator.PlaybackState;
                duel.Manager.SetComponentData(duel.Right, new TeamIntel { Team1 = new IntelEcho
                    { Mask = IntelMask.Sonar, Position = duel.Manager.GetComponentData<UnitPose>(duel.Right).Position } });
                observer.ObserverTeamIndex = 1;
                observer.ApplyObserverIntel(duel.Manager);
                yield return null;
                yield return null;
                Assert.That(zoom.Projections.ContainsKey(duel.Right), Is.False);
                Assert.That(zoom.SelectionDetails, Is.Empty);
                Capture("Sonar");
            }
            finally
            {
                duel.View.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        private IEnumerator AirBands(int height)
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            void Open() => duel.LaunchRoute((105, new(11, 25), new(17, 25)), 0,
                (121, new(12, 27), new(18, 27)), allied: true);
            Open();
            var view = duel.View;
            var hud = CreateHudAtResolution(1280, height);
            hud.SetBootstrap(duel.Spectator);
            clonedSettings.clearColor = true;
            var target = RenderTexture.GetTemporary(1280, height, 24);
            var folder = System.Environment.GetEnvironmentVariable("RTS_BANDS_CAPTURE");
            var zoom = view.GetComponent<StrategicZoomController>();
            var manager = duel.Manager;
            var observer = duel.Spectator.PlaybackState;
            var trace = new System.Collections.Generic.List<TickDigest>();
            void Capture(string name)
            {
                if (string.IsNullOrEmpty(folder)) return;
                Directory.CreateDirectory(folder);
                CaptureMarker("RTS_BANDS_CAPTURE", $"{height}-{name}-hud.png");
                var frame = new Texture2D(target.width, height, TextureFormat.RGB24, false);
                duel.CaptureFrame(target, frame);
                File.WriteAllBytes(Path.Combine(folder, $"{height}-{name}.png"), frame.EncodeToPNG());
                Object.Destroy(frame);
                foreach (var unit in new[] { duel.Left, duel.Right })
                {
                    if (!zoom.Projections.TryGetValue(unit, out var p)) continue;
                    File.AppendAllText(Path.Combine(folder, "flight.csv"),
                        $"{height},{name},{duel.Tick},{p.SimId},{p.Band},{p.Anchor.x:F2},{p.Anchor.y:F2},{p.ModelPixels:F2}," +
                        $"{manager.GetComponentData<UnitPose>(unit).Elevation:F3},{zoom.SelectedUnit == unit},{zoom.FollowedUnit == unit}\n");
                }
            }
            try
            {
                view.targetTexture = target;
                zoom.SetView(SpectatorView.Tactical, new Vector2(48, 107));
                yield return null;
                yield return null;
                var low = zoom.Projections[duel.Left];
                var high = zoom.Projections[duel.Right];
                Assert.That(low.Band, Is.EqualTo(HeightBand.LowAir));
                Assert.That(high.Band, Is.EqualTo(HeightBand.HighAir));
                Assert.That(low.GuideEnd, Is.Not.Null);
                Assert.That(high.SideMark.width, Is.Positive);
                Assert.That(zoom.OnBattlefield(high.SideMark.center), Is.True);
                Assert.That(zoom.OnBattlefield(low.SideMark.center), Is.True);
                Assert.That(Mathf.Abs(low.ModelPixels - high.ModelPixels), Is.GreaterThan(.5f));
                Assert.That(Vector2.Distance(low.Anchor, view.WorldToScreenPoint(manager.GetComponentData<UnitPose>(duel.Left).Center)), Is.LessThan(.5f));
                yield return input.Click(low.Anchor);
                yield return null;
                var details = hud.Root.Q<Label>("selection-details");
                Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Left));
                Assert.That(details.text, Does.Contain("LowAir"));
                Assert.That(details.text, Does.Contain("5.50"));
                Capture("tactical");
                yield return input.Click(low.Anchor);
                Assert.That(zoom.IsChasing, Is.True);
                for (int i = 0; i < 110; i++)
                {
                    duel.Step(.5f);
                    trace.Add(TickDigest.Capture(manager, duel.Match));
                    yield return null;
                    Assert.That(zoom.SelectionDetails, Does.Contain($"{manager.GetComponentData<UnitPose>(duel.Left).Elevation:F2}"));
                }
                yield return null;
                Capture("near");
                var reading = details.text;
                Assert.That(reading, Does.Contain("LowAir").And.Contain("4.50"));
                zoom.SetView(SpectatorView.FullMap);
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.G));
                yield return null;
                yield return null;
                Capture("map");
                var symbol = zoom.Projections[duel.Right];
                Assert.That(symbol.GuideEnd, Is.Null);
                Assert.That(symbol.ModelPixels, Is.LessThan(high.ModelPixels));
                Assert.That(symbol.SymbolBounds.Contains(symbol.SideMark.center), Is.True);
                Assert.That(symbol.HitBounds.Contains(symbol.SideMark.center), Is.True);
                Assert.That(details.text, Is.EqualTo(reading));
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.V));
                yield return null;
                yield return null;
                Assert.That(zoom.Projections[duel.Right].SideMark.width, Is.Zero);
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.H));
                yield return null;
                yield return null;
                Assert.That(zoom.Projections[duel.Right].SymbolBounds.width, Is.Zero);
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState());
                yield return null;
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.H, Key.V));
                yield return null;
                yield return input.Click(symbol.SideMark.center);
                Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Right));
                yield return null;
                Assert.That(details.text, Does.Contain("HighAir"));
                yield return input.Click(symbol.SideMark.center);
                Assert.That(zoom.IsChasing, Is.True);
                yield return null;
                Capture("return");
                void Identify(IntelMask mask)
                {
                    manager.SetComponentData(duel.Right, new TeamIntel { Team1 = new IntelEcho
                        { Mask = mask, Position = manager.GetComponentData<UnitPose>(duel.Right).Position } });
                    observer.ObserverTeamIndex = 1;
                    observer.ApplyObserverIntel(manager);
                }
                Identify(IntelMask.Radar);
                Identify(IntelMask.Optical);
                Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
                yield return null;
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                Identify(IntelMask.Radar);
                yield return null;
                yield return null;
                Assert.That(zoom.Projections.ContainsKey(duel.Right), Is.False);
                Assert.That(details.text, Is.Empty);
                Capture("radar");
                yield return input.Click(new Vector2(target.width / 2, height / 2));
                Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
                Open();
                var baseline = new System.Collections.Generic.List<TickDigest>();
                foreach (var _ in trace)
                {
                    duel.Step();
                    baseline.Add(TickDigest.Capture(manager, duel.Match));
                }
                Assert.That(TickDigest.FirstDifference(trace, baseline), Is.Null);
            }
            finally
            {
                view.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [UnityTest]
        public IEnumerator FollowMarkerAndInputSurvivePlaybackChangesButNotARelaunch()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var hud = CreateHudAtResolution(Screen.width, Screen.height);
            hud.SetBootstrap(duel.Spectator);
            // This offscreen panel has no camera underneath to clear the previous frame.
            clonedSettings.clearColor = true;
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var pose = duel.Manager.GetComponentData<UnitPose>(duel.Left);
            zoom.SetView(SpectatorView.Tactical, pose.Position);
            yield return null;
            yield return null;
            Vector2 point = duel.View.WorldToScreenPoint(pose.Center);
            yield return input.Click(point);
            yield return input.Click(point);
            yield return null;
            var marker = hud.Root.Q("selection-brackets");
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
            Assert.That(marker.ClassListContains("following"), Is.True);
            var mode = marker.Q<Label>("follow-mode");
            Assert.That(mode, Is.Not.Null);
            Assert.That(mode.text, Does.Contain("FREE"));
            CaptureMarker("RTS_FOLLOW_CAPTURE", "follow-brackets.png");
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.F));
            yield return null;
            yield return null;
            Assert.That(mode.text, Does.Contain("CHASE"));
            CaptureMarker("RTS_FLIGHT_CAPTURE", "chase-hud.png");
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
            void Submit(string name)
            {
                var button = hud.Root.Q<Button>(name);
                using var submit = NavigationSubmitEvent.GetPooled();
                submit.target = button;
                button.SendEvent(submit);
            }
            Submit("speed-2-btn");
            Assert.That(duel.Spectator.PlaybackState.Speed, Is.EqualTo(2));
            duel.Step();
            yield return null;
            Assert.That(zoom.FocusPoint, Is.EqualTo(duel.Model(duel.Left).transform.position));
            foreach (var key in new[] { Key.G, Key.H, Key.Space })
            {
                InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(key));
                yield return null;
            }
            Assert.That(duel.Spectator.PlaybackState.IsPaused, Is.True);
            Assert.That(duel.Spectator.PlaybackState.CommonColor, Is.True);
            Assert.That(hud.Root.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.H));
            yield return null;
            Submit("matchmaker-btn");
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.Escape, Key.Digit3));
            yield return null;
            Assert.That(hud.IsMatchmakerOpen, Is.True);
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
            Assert.That(zoom.FollowedUnit, Is.EqualTo(duel.Left));
            Submit("modal-launch-btn");
            yield return null;
            Assert.That(hud.IsMatchmakerOpen, Is.False);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
        }

        [UnityTest]
        public IEnumerator SelectionBracketsTrackTheIdentifiedTargetAndHideWithTheHud()
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            var hud = CreateHudAtResolution(Screen.width, Screen.height);
            hud.SetBootstrap(duel.Spectator);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.InputBlocked = false;
            var pose = duel.Manager.GetComponentData<UnitPose>(duel.Right);
            zoom.SetView(SpectatorView.Tactical, pose.Position);
            yield return null;
            yield return null;
            Vector2 point = duel.View.WorldToScreenPoint(pose.Center);
            yield return input.Click(point);
            yield return null;
            Assert.That(zoom.SelectedUnit, Is.EqualTo(duel.Right));
            var marker = hud.Root.Q("selection-brackets");
            Assert.That(marker, Is.Not.Null);
            Assert.That(marker.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(Vector2.Distance(marker.worldBound.center, hud.Root.worldBound.center), Is.LessThan(2));
            Assert.That(zoom.OnBattlefield(point), Is.True);
            CaptureMarker("RTS_PICK_CAPTURE", "brackets.png");
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.G));
            yield return null;
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.H));
            yield return null;
            yield return null;
            Assert.That(hud.Root.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            hud.ToggleCleanView();
            hud.SetObserverTeam(0);
            yield return null;
            yield return null;
            Assert.That(zoom.SelectedUnit, Is.EqualTo(Entity.Null));
            Assert.That(marker.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        }

        [UnityTest]
        public IEnumerator CleanViewShowsBothCombatantsInAllSixClips()
        {
            using var duel = new FixedEngagement();
            var hud = CreateHudAtResolution(1920, 1080);
            hud.SetBootstrap(duel.Spectator);
            yield return null;
            hud.ToggleCleanView();
            hud.ToggleCommonColor();
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var folder = System.Environment.GetEnvironmentVariable("RTS_DUEL_CAPTURE");
            var target = RenderTexture.GetTemporary(1920, 1080, 24);
            var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                duel.View.targetTexture = target;
                foreach (var (left, right) in new (ushort, ushort)[] { (111, 214), (111, 311), (214, 311) })
                foreach (var view in new[] { SpectatorView.Near, SpectatorView.Tactical })
                {
                    string clip = $"{left}-{right}-{view}";
                    duel.Launch(left, right);
                    zoom.SetView(view, new Vector2(144, 50));
                    yield return null;
                    Assert.That(hud.Root.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                    Assert.That(duel.Spectator.PlaybackState.ObserverTeamIndex, Is.EqualTo(-1));
                    Assert.That(duel.Spectator.PlaybackState.CommonColor, Is.True);
                    var a = duel.Model(duel.Left);
                    var b = duel.Model(duel.Right);
                    for (int tick = 0; tick <= 31; tick++)
                    {
                        if (tick > 0)
                        {
                            duel.Step();
                            yield return null;
                        }
                        CheckInFrame(a, left);
                        CheckInFrame(b, right);
                        if (string.IsNullOrEmpty(folder)) continue;
                        if (tick == 0) Directory.CreateDirectory(folder);
                        duel.CaptureFrame(target, frame);
                        File.WriteAllBytes(Path.Combine(folder, $"{clip}-{tick:D2}.png"), frame.EncodeToPNG());
                    }
                    Assert.That(a.Motion.ShotTick, Is.GreaterThan(0), clip);
                    Assert.That(b.Motion.ShotTick, Is.GreaterThan(0), clip);
                }
            }
            finally
            {
                duel.View.targetTexture = null;
                Object.DestroyImmediate(frame);
                RenderTexture.ReleaseTemporary(target);
            }

            void CheckInFrame(UnitAppearance unit, ushort id)
            {
                Assert.That(unit != null && unit.gameObject.activeInHierarchy, Is.True, $"Unit {id}, Tick {duel.Tick}");
                Assert.That(unit.UnitId, Is.EqualTo(id));
                Assert.That(unit.Motion.Tick, Is.EqualTo(duel.Tick));
                var point = duel.View.WorldToViewportPoint(unit.transform.position);
                Assert.That(point.z, Is.Positive);
                Assert.That(point.x, Is.InRange(.04f, .96f));
                Assert.That(point.y, Is.InRange(.1f, .9f));
            }
        }

        [UnityTest]
        public IEnumerator CleanViewDropsLostIntelEvenWhileHiddenAndPaused()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 311);
            var hud = CreateHudAtResolution(1920, 1080);
            hud.SetBootstrap(duel.Spectator);
            hud.SetObserverTeam(0);
            hud.ToggleCleanView();
            hud.ToggleCommonColor();
            duel.View.GetComponent<StrategicZoomController>().SetView(SpectatorView.Near);
            yield return null;
            while (duel.Tick < 15) duel.Step();
            yield return null;
            var shots = duel.Spectator.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>();
            Assert.That(duel.Model(duel.Right), Is.Not.Null);
            Assert.That(shots.SporeCount(4), Is.Positive);
            var optical = duel.Manager.GetComponentData<TeamIntel>(duel.Right);
            var layers = duel.Manager.GetComponentData<UnitLayerLinks>(duel.Right);
            var signal = new IntelEcho { Mask = IntelMask.Radar, Position = new Unity.Mathematics.float2(149, 50) };
            duel.Manager.SetComponentData(duel.Right, new TeamIntel { Team0 = signal });
            yield return null;
            Assert.That(duel.Model(duel.Right), Is.Null);
            Assert.That(duel.Manager.GetComponentData<UnitVisualParams>(layers.RadarSquare).Value.x, Is.Zero);
            Assert.That(shots.SporeCount(4), Is.Zero);
            hud.ToggleCleanView();
            yield return null;
            Assert.That(duel.Manager.GetComponentData<UnitVisualParams>(layers.RadarSquare).Value.x, Is.EqualTo(1));
            Assert.That(duel.Manager.GetComponentData<UnitVisualParams>(layers.ShadowEntity).Value.x, Is.Zero);
            hud.ToggleCommonColor();
            duel.Manager.SetComponentData(duel.Right, optical);
            yield return null;
            Assert.That(duel.Model(duel.Right).Motion.Fire, Is.Zero);
            Assert.That(shots.SporeCount(4), Is.Zero);
            Assert.That(duel.Tick, Is.EqualTo(15));
        }

        [UnityTest]
        public IEnumerator CleanViewHidesHudAndSymbolsWithoutChangingThePausedView()
        {
            using var duel = new FixedEngagement();
            duel.Launch(111, 214);
            var hud = CreateHudAtResolution(1920, 1080);
            hud.SetBootstrap(duel.Spectator);
            hud.SetPlaybackSpeed(2);
            hud.TogglePause();
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            zoom.SetView(SpectatorView.FullMap);
            var frame = duel.View.worldToCameraMatrix;
            var icon = duel.Manager.GetComponentData<UnitLayerLinks>(duel.Left).IconEntity;
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var background = settings.backgroundBehavior;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                yield return null;
                yield return null;
                Assert.That(duel.Manager.GetComponentData<UnitVisualParams>(icon).Value.x, Is.EqualTo(1));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.H));
                yield return null;
                yield return null;
                Assert.That(hud.Root.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                Assert.That(duel.Manager.GetComponentData<UnitVisualParams>(icon).Value.x, Is.Zero);
                Assert.That(duel.View.worldToCameraMatrix, Is.EqualTo(frame));
                foreach (float level in new[] { .46f, .54f, .58f, .54f, .46f })
                {
                    zoom.SetZoom(level);
                    yield return null;
                    Assert.That(duel.Manager.GetComponentData<UnitVisualParams>(icon).Value.x, Is.Zero);
                }
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Digit1));
                yield return null;
                yield return null;
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
                Vector4 left = SeatTint(duel.Model(duel.Left)), right = SeatTint(duel.Model(duel.Right));
                Assert.That(left, Is.Not.EqualTo(right));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.G));
                yield return null;
                yield return null;
                Assert.That(SeatTint(duel.Model(duel.Left)), Is.EqualTo(SeatTint(duel.Model(duel.Right))));
                Assert.That(hud.Root.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                hud.SetObserverTeam(0);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.H));
                yield return null;
                yield return null;
                Assert.That(hud.Root.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(duel.Model(duel.Right), Is.Null);
                var common = SeatTint(duel.Model(duel.Left));
                Assert.That(common, Is.Not.EqualTo(left));
                duel.Launch(111, 214);
                yield return null;
                yield return null;
                Assert.That(duel.Model(duel.Right), Is.Null);
                Assert.That(SeatTint(duel.Model(duel.Left)), Is.EqualTo(common));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.G));
                yield return null;
                yield return null;
                Assert.That(SeatTint(duel.Model(duel.Left)), Is.EqualTo(left));
                Assert.That(hud.Root.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(duel.Spectator.PlaybackState.ObserverTeamIndex, Is.Zero);
                Assert.That(duel.Spectator.PlaybackState.Speed, Is.EqualTo(2));
                Assert.That(Time.timeScale, Is.Zero);
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = routing;
                settings.backgroundBehavior = background;
            }

            static Vector4 SeatTint(UnitAppearance model)
            {
                Assert.That(model, Is.Not.Null);
                var block = new MaterialPropertyBlock();
                model.SeatRegions[0].GetPropertyBlock(block);
                return block.GetVector("_SeatColor");
            }
        }

        [UnityTest]
        public IEnumerator StartupUsesOrdinaryDuelOnlyWhenRequested()
        {
            var args = System.Environment.GetCommandLineArgs();
            int option = System.Array.IndexOf(args, "-atlasDuel");
            using var game = new FixedEngagement();
            yield return null;
            var current = game.Spectator.CurrentConfig;
            if (option < 0)
            {
                Assert.That(current.MapPreset, Is.EqualTo(MapPreset.TwinStraits));
                Assert.That(current.Seed, Is.EqualTo(42u));
                yield break;
            }
            Assert.That(current.MapPreset, Is.EqualTo(MapPreset.CanisFjord));
            Assert.That(current.Seed, Is.EqualTo(uint.Parse(args[option + 1])));
            Assert.That(current.Scenario, Is.Null);
            CollectionAssert.AreEqual(new byte[] { 0, 4 }, current.GetAiControlledSeatIndices());
            Assert.That(current.Seats[0].Faction, Is.EqualTo(Faction.Atlas));
            Assert.That(current.Seats[4].Faction, Is.EqualTo(Faction.Atlas));
        }

        private static void Submit(SpectatorHudController hud, string name)
        {
            var button = hud.Root.Q<Button>(name);
            Assert.That(button.enabledInHierarchy, Is.True, name);
            Assert.That(button.panel.Pick(button.worldBound.center), Is.SameAs(button), name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        // 只在受控首局增派 T1 轻型坦克（111）并安排交火，重开后回到普通单挑。
        private static void StartSkirmish(FixedEngagement game, MatchLaunchConfig config, int attackingTeam)
        {
            MatchSetup setup;
            using (var catalogs = game.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton)))
                setup = config.BuildMatchSetup(config.BuildMap(), catalogs.GetSingleton<UnitCatalogSingleton>().Catalog);
            var line = new[]
            {
                new int2(-2, -1), new int2(-2, 0), new int2(-2, 1), new int2(0, 2),
                new int2(2, 1), new int2(2, 0), new int2(2, -1), new int2(0, -2)
            };
            var formation = setup.Seats[attackingTeam].Loadout;
            setup.Seats[attackingTeam].Loadout = formation.Append(new StartingUnit { UnitId = 111, Count = 8 }).ToArray();
            game.Spectator.LaunchMatch(config, null, setup);
            using var query = game.Manager.CreateEntityQuery(typeof(UnitIdentity));
            using var units = query.ToEntityArray(Unity.Collections.Allocator.Temp);
            int placed = 0;
            foreach (var unit in units)
            {
                if (game.Manager.GetComponentData<UnitIdentity>(unit).UnitId != 111) continue;
                var cell = setup.Seats[1 - attackingTeam].Anchor + line[placed++];
                game.Place(unit, cell, cell);
            }
            Assert.That(placed, Is.EqualTo(line.Length));
        }

        private static void ResolveSkirmish(FixedEngagement game)
        {
            while (!game.Manager.GetComponentData<MatchState>(game.Match).Finished && game.Tick < 450)
                game.Step();
            Assert.That(game.Manager.GetComponentData<MatchState>(game.Match).Finished, Is.True);
        }

        private static void AssertDuelResult(FixedEngagement game, SpectatorHudController hud, uint seed)
        {
            var end = game.Manager.GetComponentData<MatchState>(game.Match);
            var winner = end.WinningTeam == 0 ? "ALPHA" : "BRAVO";
            var root = hud.Root;
            Assert.That(root.Q<Label>("victory-title").text,
                Is.EqualTo($"TEAM {winner} VICTORY · 00:{end.Tick / MatchState.TickRate:00}"));
            Assert.That(root.Q<Label>("ledger-scope").text, Does.StartWith("2 SEATS"));
            Assert.That(root.Q<Label>("victory-settings").text, Does.Contain("Canis Fjord").And.Contain($"SEED {seed}")
                .And.Contain("1v1").And.Contain("ASSASSINATION"));
            foreach (var seat in game.Manager.GetBuffer<SeatState>(game.Match, true))
            {
                string team = seat.TeamIndex == 0 ? "alpha" : "bravo";
                var row = root.Q<Label>($"victory-{team}");
                var tally = game.Manager.GetBuffer<SeatLedger>(game.Match, true).AsNativeArray()
                    .Single(l => l.SeatIndex == seat.SeatIndex);
                Assert.That(row.text, Does.Contain($"S{seat.SeatIndex + 1} ATLAS")
                    .And.Contain($"CORES {seat.LiveCores}").And.Contain($"KILLS {tally.Killed}")
                    .And.Contain($"LOST {tally.Lost}").And.Contain($"DAMAGE {SpectatorFormatters.FormatMass(tally.TotalDamageDealt)}"));
            }
            var banner = root.Q("victory-banner").worldBound;
            AssertInside(root.worldBound, banner, "victory-banner");
            foreach (var name in new[] { "analytics-drawer-host", "top-header", "left-wing", "right-wing" })
                AssertNoOverlap(banner, root.Q(name).worldBound, name);
            foreach (var name in new[] { "victory-title", "victory-settings", "victory-alpha", "victory-bravo",
                         "victory-rematch-btn", "victory-config-btn" })
            {
                var element = root.Q<TextElement>(name);
                Assert.That(element.isElided, Is.False, name);
                AssertInside(banner, element.worldBound, name);
            }
            AssertNoOverlap(root.Q("victory-rematch-btn").worldBound, root.Q("victory-config-btn").worldBound,
                "victory actions");
        }

        [UnityTest]
        public IEnumerator DuelLedgerFitsThreeDigitCountsAndLeavesVictoryButtonsReachable()
        {
            // 天狼星峡湾种子 17 的首局战报。短时交火的个位数统计不足以发现文字被裁切。
            var report = new SpectatorTelemetrySnapshot
            {
                MapPreset = MapPreset.CanisFjord, Seed = 17, Tick = 27487, Finished = true, WinningTeam = 1,
                TeamAlpha = new TeamTelemetrySnapshot { Seats = 1, EliminatedSeats = 1 },
                TeamBravo = new TeamTelemetrySnapshot { Seats = 1, TeamIndex = 1, LiveCores = 1 }
            };
            report.Seats[0] = Result(0, 0, 303, 304, 341, 48280.44, 12898.4, 505.9, 2724.31, 59609.2);
            report.Seats[4] = Result(4, 1, 512, 341, 295, 46235.44, 20311.73, 289.1, 1725.03, 86195.2);
            foreach (var (width, height) in new[] { (1280, 720), (1920, 1080), (2560, 1440), (2560, 1600) })
            {
                TearDown();
                // 与实机取证一致，保留 UI Toolkit 裁切需要的模板缓冲。
                var hud = CreateHudAtResolution(width, height, depthBits: 24);
                clonedSettings.clearColor = true;
                yield return null;
                hud.ApplySnapshot(report);
                for (int i = 0; i < 7; i++) yield return null;
                CaptureMarker("RTS_DUEL_CAPTURE", $"ledger-{width}x{height}.png");
                var root = hud.Root;
                Assert.That(hud.IsAnalyticsDrawerOpen, Is.True);
                Assert.That(root.Q<Label>("meta-map-label").text, Is.EqualTo("1v1 · Canis Fjord"));
                Assert.That(root.Q<Label>("victory-settings").text, Does.StartWith("1v1 · Canis Fjord"));
                Assert.That(root.Q<Label>("ledger-row-0-land").text, Is.EqualTo("303 / 304 / 341"));
                Assert.That(root.Q<Label>("ledger-row-4-land").text, Is.EqualTo("512 / 341 / 295"));
                var drawer = root.Q("analytics-drawer-host").worldBound;
                AssertInside(root.worldBound, drawer, "ledger");
                AssertNoOverlap(drawer, root.Q("victory-banner").worldBound, "ledger vs victory");
                foreach (var name in new[] { "victory-config-btn", "victory-rematch-btn" })
                {
                    var button = root.Q<Button>(name);
                    Assert.That(button.enabledInHierarchy, Is.True, name);
                    Assert.That(button.panel.Pick(button.worldBound.center), Is.SameAs(button), name);
                    AssertFits(button);
                }
                foreach (string row in new[] { "ledger-col-header", "ledger-row-0", "ledger-row-4" })
                {
                    foreach (var label in root.Q(row).Children().OfType<Label>())
                    {
                        AssertInside(drawer, label.worldBound, $"{row} {label.text}");
                        AssertFits(label);
                    }
                }

                void AssertFits(TextElement element)
                {
                    var size = element.MeasureTextSize(element.text, 0, VisualElement.MeasureMode.Undefined,
                        0, VisualElement.MeasureMode.Undefined);
                    string context = $"{width}x{height} {element.name} {element.text}";
                    TestContext.WriteLine($"{context} {size.x:R} / {element.contentRect.width:R}");
                    Assert.That(element.isElided, Is.False, context);
                    Assert.That(size.x, Is.Positive, context);
                    Assert.That(size.x, Is.LessThanOrEqualTo(element.contentRect.width), context);
                }
            }

            static SeatTelemetrySnapshot Result(byte seat, byte team, int built, int lost, int killed, double damage,
                double mined, double reclaimed, double losses, double energy) =>
                new()
                {
                    Enabled = true, Faction = Faction.Atlas, SeatIndex = seat, TeamIndex = team,
                    LiveCores = team == 1 ? 1 : 0, Eliminated = team == 0,
                    Economy = new SeatEconomy
                    {
                        UsesEnergy = true, TotalMassGenerated = mined, TotalMassReclaimed = reclaimed,
                        TotalMassOverflowLoss = losses, TotalEnergyGenerated = energy
                    },
                    Ledger = new SeatLedger
                    {
                        SeatIndex = seat, Killed = killed, Lost = lost, TotalDamageDealt = damage,
                        Land = new DomainForceCounters { Built = built, Lost = lost, Killed = killed }
                    }
                };
        }

        [UnityTest]
        public IEnumerator UnresolvedReportKeepsTeamPrivacyAndHidesVictory()
        {
            var hud = CreateHudAtResolution(1920, 1080);
            yield return null;
            hud.SetObserverTeam(0);
            var report = BuildEightSeatSnapshot();
            report.Tick = 120 * 60 * MatchState.TickRate;
            foreach (var (finished, winner) in new[] { (true, -1), (false, 1) })
            {
                // 即使观察窗口已结束，缺少正式胜方的报告也不能开启全知复盘。
                report.Finished = finished;
                report.WinningTeam = winner;
                hud.ApplySnapshot(report);
                yield return null;
                Assert.That(hud.Root.Q("victory-banner").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
                Assert.That(hud.Root.Q<Label>("victory-title").text, Is.Empty);
                Assert.That(hud.Root.Q<Label>("drawer-match-result").text, Is.Empty);
                Assert.That(hud.IsAnalyticsDrawerOpen, Is.False);
                Assert.That(hud.LatestSnapshot.Seats[4].Enabled, Is.False);
            }
        }

        [UnityTest]
        public IEnumerator RematchIgnoresCancelledSeedAndMapChanges()
        {
            using var game = new FixedEngagement();
            var config = MatchLaunchConfig.CreateAtlasDuel(17);
            StartSkirmish(game, config, 1);
            var hud = CreateHudAtResolution(1920, 1080, game.View);
            hud.SetBootstrap(game.Spectator);
            yield return null;
            ResolveSkirmish(game);
            yield return null;
            yield return null;
            yield return null;
            Assert.That(hud.LatestSnapshot.Finished, Is.True);
            CaptureMarker("RTS_DUEL_CAPTURE", "victory.png");
            AssertDuelResult(game, hud, 17);
            Submit(hud, "victory-config-btn");
            yield return null;
            Submit(hud, "map-splitbasin-btn");
            hud.Root.Q<TextField>("seed-field").value = "777";
            Assert.That(hud.GetDraftConfig().Seed, Is.EqualTo(777));
            Submit(hud, "modal-close-btn");
            yield return null;
            Assert.That(hud.IsMatchmakerOpen, Is.False);
            var previous = game.Match;
            Submit(hud, "victory-rematch-btn");
            Assert.That(game.Match, Is.Not.EqualTo(previous));
            var launched = game.Spectator.CurrentConfig;
            Assert.That(launched.Seed, Is.EqualTo(17));
            Assert.That(launched.MapPreset, Is.EqualTo(MapPreset.CanisFjord));
            Assert.That(launched.AtlasOpening, Is.EqualTo(config.AtlasOpening));
            Assert.That(launched.Scenario, Is.Null);
            CollectionAssert.AreEqual(config.Seats, launched.Seats);

            // 同一帧内重复到达的提交事件不能重启刚开始的新局。
            var restarted = game.Match;
            var rematch = hud.Root.Q<Button>("victory-rematch-btn");
            using var repeated = NavigationSubmitEvent.GetPooled();
            repeated.target = rematch;
            rematch.SendEvent(repeated);
            Assert.That(game.Match, Is.EqualTo(restarted));
        }

        [UnityTest]
        public IEnumerator PausedTeamRematchClearsReviewAndStartsMining()
        {
            using var game = new FixedEngagement();
            using var input = new SpectatorInput();
            StartSkirmish(game, MatchLaunchConfig.CreateAtlasDuel(73), 0);
            var hud = CreateHudAtResolution(1280, 720, game.View);
            hud.SetBootstrap(game.Spectator);
            var camera = game.View.GetComponent<StrategicZoomController>();
            yield return null;
            yield return null;
            Submit(hud, "intel-alpha-btn");
            Submit(hud, "speed-4-btn");
            for (int i = 0; i < MatchState.TickRate; i++) game.Step();
            yield return null;
            yield return null;
            var own = camera.Projections.Single(p => game.Manager.GetComponentData<UnitIdentity>(p.Key).IsCommandCore &&
                game.Manager.GetComponentData<UnitSeatTeam>(p.Key).SeatIndex == 0);
            yield return input.Click(own.Value.DisplayCenter);
            yield return input.Click(camera.Projections[own.Key].DisplayCenter);
            Submit(hud, "view-near-btn");
            Assert.That(camera.FollowedUnit, Is.EqualTo(own.Key));
            Assert.That(hud.LatestSnapshot.Seats[4].Enabled, Is.False);
            ResolveSkirmish(game);
            yield return null;
            yield return null;
            yield return null;
            CaptureMarker("RTS_DUEL_CAPTURE", "victory-720.png");
            AssertDuelResult(game, hud, 73);
            Submit(hud, "pause-btn");
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(hud.IsAnalyticsDrawerOpen, Is.True);
            Assert.That(hud.LatestSnapshot.Seats[4].Ledger.Lost, Is.Positive);
            Assert.That(hud.AnalyticsState.Entries, Is.Not.Empty);
            Assert.That(camera.FollowedUnit, Is.EqualTo(own.Key));
            var previous = game.Match;
            // 新局交还给 Unity 的正常更新循环，不再手动推进。
            game.Spectator.ActiveWorld.GetExistingSystemManaged<FixedStepSimulationSystemGroup>().Enabled = true;
            Submit(hud, "victory-rematch-btn");
            Assert.That(game.Spectator.PlaybackState.IsPaused, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(4f));
            Assert.That(game.Manager.Exists(previous), Is.False);
            Assert.That(game.Manager.Exists(own.Key), Is.False);
            Assert.That(camera.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(camera.SelectedUnit, Is.EqualTo(Entity.Null));
            Assert.That(camera.CurrentView, Is.EqualTo(SpectatorView.FullMap));
            Assert.That(game.Tick, Is.Zero);
            Assert.That(hud.LatestSnapshot.Finished, Is.False);
            Assert.That(hud.LatestSnapshot.ObserverTeam, Is.Zero);
            foreach (string name in new[] { "victory-title", "victory-settings", "victory-alpha", "victory-bravo" })
                Assert.That(hud.Root.Q<Label>(name).text, Is.Empty, name);
            Assert.That(hud.LatestSnapshot.Seats[4].Enabled, Is.False);
            Assert.That(hud.LatestSnapshot.Seats[0].Economy.TotalMassGenerated, Is.Zero);
            Assert.That(hud.IsAnalyticsDrawerOpen, Is.False);
            Assert.That(hud.AnalyticsState.Entries, Is.Empty);
            Assert.That(hud.TimeSeries.Count, Is.EqualTo(1));
            Assert.That(hud.TimeSeries.GetSample(0).Tick, Is.Zero);
            double deadline = Time.realtimeSinceStartupAsDouble + 45;
            while (hud.LatestSnapshot.Seats[0].Economy.TotalMassGenerated <= 0 && game.Tick < 1800 &&
                   Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.That(game.Tick, Is.Positive);
            Assert.That(hud.LatestSnapshot.Seats[0].Economy.TotalMassGenerated, Is.Positive);
            Assert.That(hud.LatestSnapshot.Seats[4].Enabled, Is.False);
            Assert.That(hud.LatestSnapshot.DoctrineEvents.All(e => e.Event.TeamIndex == 0), Is.True);
            Assert.That(hud.Root.Q("victory-banner").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
        }
#endif

        [UnityTest]
        public IEnumerator BenchmarkKeepsHudVisibleButIgnoresSpectatorInput()
        {
            var hud = CreateHudAtResolution(2560, 1440);
            yield return null;
            var speed = hud.Root.Q<Button>("speed-4-btn");
            Assert.That(speed.pickingMode, Is.EqualTo(PickingMode.Position));
            hud.LockBenchmarkInput();
            foreach (var button in new[] { speed, hud.Root.Q<Button>("intel-alpha-btn") })
            {
                Assert.That(button.pickingMode, Is.EqualTo(PickingMode.Ignore));
                Assert.That(button.focusable, Is.False);
                Assert.That(button.visible, Is.True);
            }
            hud.SetPlaybackSpeed(2);
            Assert.That(Time.timeScale, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator HudFontsCoverDynamicReadoutsBeforeOpeningDrawer()
        {
            var hud = CreateHudAtResolution(2560, 1440);
            yield return null;
            var regular = hud.Root.Q<Label>("meta-map-label").resolvedStyle.unityFontDefinition.fontAsset;
            var mono = hud.Root.Q<Label>("meta-seed-label").resolvedStyle.unityFontDefinition.fontAsset;
            Assert.That(regular, Is.Not.Null);
            Assert.That(mono, Is.Not.Null.And.Not.SameAs(regular));
            foreach (var font in new[] { regular, mono })
            {
                foreach (char c in "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789·×—+:%")
                    Assert.That(font.HasCharacter(c), Is.True, $"Missing {c} from {font.name}");
            }
            hud.ApplySnapshot(BuildEightSeatSnapshot());
            hud.SetAnalyticsDrawerOpen(true);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.Charts);
            yield return null;
            Assert.That(hud.Root.Q<Label>("chart-hover-readout").resolvedStyle.unityFontDefinition.fontAsset, Is.SameAs(mono));
        }

        [UnityTest]
        public IEnumerator PanelMatchesMeasuredSamplesAndFitsBesideVictoryAndDrawer()
        {
            var options = BenchmarkArguments.Parse("-benchmark4v4", "-report", "test.json", "-screenshotDir", ".", "-diagnostics", "-panel");
            Assert.That(options.Errors, Is.Empty);
            Assert.That(BenchmarkArguments.Parse("-benchmark4v4", "-report", "test.json", "-screenshotDir", ".", "-panel").Errors, Is.Not.Empty);
            var report = new BenchmarkReportData { DiagnosticsEnabled = true };
            report.BeginResourceWindow();
            report.StartStageCapture();
            try
            {
                report.RecordTick(new ClashTickSample { Tick = 91, LiveMobileUnits = 3600, DurationMs = 2.125, MainThreadBytes = -1 }, 16);
                report.RecordFrame(16, 8.25, 0);
            }
            finally { report.StopStageCapture(); }
            report.SummarizeTiming();
            foreach (int height in new[] { 1440, 1600 })
            {
                TearDown();
                var hud = CreateHudAtResolution(2560, height);
                yield return null;
                var snapshot = BuildEightSeatSnapshot();
                snapshot.Finished = true;
                snapshot.WinningTeam = 1;
                hud.ApplySnapshot(snapshot);
                hud.ShowBenchmarkDiagnostics(report, report.WallElapsedSeconds, true);
                yield return null;
                yield return null;
                var panel = hud.Root.Q<Label>("developer-diagnostics");
                Assert.That(panel.text, Does.Contain("8.250 ms").And.Contain("2.125 ms").And.Contain("Mobile 3600").And.Contain("GC N/A"));
                Assert.That(panel.pickingMode, Is.EqualTo(PickingMode.Ignore));
                AssertInside(hud.Root.worldBound, panel.worldBound, "diagnostics");
                foreach (string name in new[] { "right-wing", "victory-banner", "analytics-drawer-host" })
                    AssertNoOverlap(panel.worldBound, hud.Root.Q(name).worldBound, name);
            }
        }

        [UnityTest]
        public IEnumerator DiagnosticsAreOptInAndHiddenFromTeamObservers()
        {
            var hud = CreateHudAtResolution(2560, 1440);
            yield return null;
            var panel = hud.Root.Q<Label>("developer-diagnostics");
            Assert.That(panel, Is.Not.Null);
            Assert.That(panel.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            hud.ToggleDiagnostics();
            yield return null;
            Assert.That(panel.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            hud.SetObserverTeam(0);
            yield return null;
            Assert.That(panel.resolvedStyle.display, Is.EqualTo(DisplayStyle.None));
            Assert.That(panel.text, Is.Empty);
        }
        [UnityTest]
        public IEnumerator DualWingHudLayoutFitsWithoutOverlapAt16By9And16By10()
        {
            var resolutions = new[] { new Vector2Int(2560, 1440), new Vector2Int(2560, 1600) };
            foreach (var res in resolutions)
            {
                TearDown();
                var hud = CreateHudAtResolution(res.x, res.y);
                yield return null;
                yield return null;

                Assert.That(hud.Root, Is.Not.Null, $"Root failed to initialize at {res.x}x{res.y}");

                var fullMatch = BuildEightSeatSnapshot();
                hud.ApplySnapshot(fullMatch);
                yield return null;
                yield return null;

                var rootRect = hud.Root.worldBound;
                Assert.That(rootRect.width, Is.GreaterThanOrEqualTo(1900f), $"Expected scaled 1920 width at {res.x}x{res.y}");
                Assert.That(rootRect.height, Is.GreaterThanOrEqualTo(1060f), $"Expected >=1080 height at {res.x}x{res.y}");

                var observer = hud.Root.Q<VisualElement>("observer-capsule").worldBound;
                var topHeader = hud.Root.Q<VisualElement>("top-header").worldBound;
                var perf = hud.Root.Q<VisualElement>("perf-capsule").worldBound;
                var leftWing = hud.Root.Q<VisualElement>("left-wing").worldBound;
                var rightWing = hud.Root.Q<VisualElement>("right-wing").worldBound;
                var analyticsPill = hud.Root.Q<VisualElement>("analytics-pill").worldBound;

                var panels = new[]
                {
                    ("observer-capsule", observer),
                    ("top-header", topHeader),
                    ("perf-capsule", perf),
                    ("left-wing", leftWing),
                    ("right-wing", rightWing),
                    ("analytics-pill", analyticsPill)
                };

                foreach (var (panelName, rect) in panels)
                {
                    Assert.That(rect.width, Is.GreaterThan(0f), $"{panelName} width at {res.x}x{res.y}");
                    Assert.That(rect.height, Is.GreaterThan(0f), $"{panelName} height at {res.x}x{res.y}");
                    AssertInside(rootRect, rect, $"{panelName} at {res.x}x{res.y}");
                }

                for (int i = 0; i < panels.Length; i++)
                for (int j = i + 1; j < panels.Length; j++)
                    AssertNoOverlap(panels[i].Item2, panels[j].Item2,
                        $"{panels[i].Item1} vs {panels[j].Item1} at {res.x}x{res.y}");

                // Verify all 8 seat cards are visible, sized, and inside their wings.
                for (int slot = 0; slot < 4; slot++)
                {
                    var alphaCard = hud.Root.Q<VisualElement>($"seat-card-alpha-{slot}").worldBound;
                    var bravoCard = hud.Root.Q<VisualElement>($"seat-card-bravo-{slot}").worldBound;
                    Assert.That(alphaCard.width, Is.GreaterThan(200f), $"Alpha card {slot} at {res.x}x{res.y}");
                    Assert.That(alphaCard.height, Is.GreaterThan(80f), $"Alpha card {slot} height at {res.x}x{res.y}");
                    Assert.That(bravoCard.width, Is.GreaterThan(200f), $"Bravo card {slot} at {res.x}x{res.y}");
                    Assert.That(bravoCard.height, Is.GreaterThan(80f), $"Bravo card {slot} height at {res.x}x{res.y}");
                    AssertInside(rootRect, alphaCard, $"Alpha card {slot} at {res.x}x{res.y}");
                    AssertInside(rootRect, bravoCard, $"Bravo card {slot} at {res.x}x{res.y}");
                }

                // Verify central Strategic Zoom battlefield viewport remains wide open & unobstructed.
                float centerWidth = rightWing.xMin - leftWing.xMax;
                float centerHeight = analyticsPill.yMin - topHeader.yMax;
                Assert.That(centerWidth / rootRect.width, Is.GreaterThan(0.65f),
                    $"Central battlefield width ratio too small at {res.x}x{res.y}: {centerWidth}/{rootRect.width}");
                Assert.That(centerHeight / rootRect.height, Is.GreaterThan(0.80f),
                    $"Central battlefield height ratio too small at {res.x}x{res.y}: {centerHeight}/{rootRect.height}");
            }
        }

        [UnityTest]
        public IEnumerator StateBindingsCoverThreeFactionsAnomaliesEliminationAndPerfCapsule()
        {
            var hud = CreateHudAtResolution(2560, 1440);
            yield return null;
            yield return null;

            var snapshot = BuildEightSeatSnapshot();
            snapshot.Tick = 30 * 125; // 02:05
            snapshot.Performance = new PerformanceTelemetrySnapshot
            {
                CurrentFrameMs = 16.4,
                P95FrameMs = 21.2,
                SimEcsMs = 3.8,
                ActiveMobileUnits = 420,
                CurrentInFlightProjectiles = 45,
                PeakInFlightProjectiles = 118
            };
            snapshot.HasDoctrineEvent = true;
            snapshot.LatestDoctrineSummary = "02:05  S2  Lattice  SubCoreDeployed  (14, 9)";

            // Seat 0 (Atlas): MassStall
            snapshot.Seats[0].Anomalies = SeatAnomalyFlags.MassStall;
            // Seat 1 (Lattice): Disconnected
            snapshot.Seats[1].DisconnectedNodes = 2;
            snapshot.Seats[1].Anomalies = SeatAnomalyFlags.Disconnected;
            // Seat 2 (Amalgam): Degeneration + Mother-Mass biomass
            snapshot.Seats[2].Economy.UsesEnergy = false;
            snapshot.Seats[2].Economy.MotherMassStored = 340f;
            snapshot.Seats[2].Economy.MassGeneration = 12.5f;
            snapshot.Seats[2].Anomalies = SeatAnomalyFlags.Degeneration;
            // Seat 3 (Atlas): Assassination eliminated
            snapshot.Seats[3].Eliminated = true;
            snapshot.Seats[3].LiveCores = 0;
            snapshot.Seats[3].EliminationTick = 30 * 95;
            // Seat 4 (Bravo Atlas): EnergyStall
            snapshot.Seats[4].Economy.EnergyStalled = true;
            snapshot.Seats[4].Anomalies = SeatAnomalyFlags.EnergyStall;

            hud.ApplySnapshot(snapshot);
            yield return null;

            Assert.That(hud.Root.Q<Label>("match-clock").text, Is.EqualTo("02:05"));
            Assert.That(hud.Root.Q<Label>("perf-frame-ms").text, Is.EqualTo("16.4 ms"));
            Assert.That(hud.Root.Q<Label>("perf-ecs-ms").text, Is.EqualTo("3.8 ms"));
            Assert.That(hud.Root.Q<Label>("perf-units").text, Is.EqualTo("420"));
            Assert.That(hud.Root.Q<Label>("perf-proj-peak").text, Is.EqualTo("118"));
            Assert.That(hud.Root.Q<VisualElement>("perf-capsule").ClassListContains("perf-capsule--over-budget"), Is.False);

            // Atlas card (slot 0): M + E rows + MassStall alert
            var card0 = hud.Root.Q<VisualElement>("seat-card-alpha-0");
            Assert.That(card0.ClassListContains("seat-card--mass-stall"), Is.True);
            Assert.That(hud.Root.Q<Label>("seat-card-alpha-0-mass-tag").text, Is.EqualTo("M"));
            Assert.That(hud.Root.Q<Label>("seat-card-alpha-0-secondary-tag").text, Is.EqualTo("E"));
            Assert.That(hud.Root.Q<Label>("seat-card-alpha-0-anomaly").text, Is.EqualTo("M-STALL"));

            // Lattice card (slot 1): Disconnected alert
            var card1 = hud.Root.Q<VisualElement>("seat-card-alpha-1");
            Assert.That(card1.ClassListContains("seat-card--disconnected"), Is.True);
            Assert.That(hud.Root.Q<Label>("seat-card-alpha-1-anomaly").text, Is.EqualTo("DISCONN"));

            // Amalgam card (slot 2): M+ inflow & BIO Mother-Mass pool (no Energy) + Degeneration
            var card2 = hud.Root.Q<VisualElement>("seat-card-alpha-2");
            Assert.That(card2.ClassListContains("seat-card--degeneration"), Is.True);
            Assert.That(hud.Root.Q<Label>("seat-card-alpha-2-mass-tag").text, Is.EqualTo("M+"));
            Assert.That(hud.Root.Q<Label>("seat-card-alpha-2-secondary-tag").text, Is.EqualTo("BIO"));
            Assert.That(hud.Root.Q<Label>("seat-card-alpha-2-secondary-readout").text, Does.Contain("340 M"));
            Assert.That(hud.Root.Q<Label>("seat-card-alpha-2-anomaly").text, Is.EqualTo("DEGEN"));

            // Eliminated seat (slot 3): dimmed retained card while teammates remain active
            var card3 = hud.Root.Q<VisualElement>("seat-card-alpha-3");
            Assert.That(card3.ClassListContains("seat-card--eliminated"), Is.True);
            Assert.That(card3.ClassListContains("seat-card--inactive"), Is.False);
            Assert.That(hud.Root.Q<Label>("seat-card-alpha-3-anomaly").text, Is.EqualTo("OUT"));
            Assert.That(card0.ClassListContains("seat-card--eliminated"), Is.False);

            // Bravo slot 0: EnergyStall
            var bravo0 = hud.Root.Q<VisualElement>("seat-card-bravo-0");
            Assert.That(bravo0.ClassListContains("seat-card--energy-stall"), Is.True);
            Assert.That(hud.Root.Q<Label>("seat-card-bravo-0-anomaly").text, Is.EqualTo("E-STALL"));

            // Over-budget frame threshold (> 33.3 ms)
            snapshot.Performance.CurrentFrameMs = 38.7;
            hud.ApplySnapshot(snapshot);
            yield return null;
            Assert.That(hud.Root.Q<VisualElement>("perf-capsule").ClassListContains("perf-capsule--over-budget"), Is.True);
            Assert.That(hud.Root.Q<Label>("perf-frame-ms").ClassListContains("perf-value--warn"), Is.True);

            // Speed & Pause controls
            hud.SetPlaybackSpeed(2f);
            Assert.That(Time.timeScale, Is.EqualTo(2f));
            Assert.That(hud.Root.Q<Button>("speed-2-btn").ClassListContains("hud-btn--active"), Is.True);
            hud.TogglePause();
            Assert.That(Time.timeScale, Is.EqualTo(0f));
            Assert.That(hud.Root.Q<Button>("pause-btn").ClassListContains("hud-btn--paused"), Is.True);
            hud.SetPlaybackSpeed(1f);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator MatchOrchestratorConfiguresAndLaunchesLiveEcsMatch()
        {
            var camGo = new GameObject("Test Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            camGo.AddComponent<StrategicZoomController>();

            var fieldGo = new GameObject("Test Battlefield");
            fieldGo.SetActive(false);
            var renderer = fieldGo.AddComponent<BattlefieldRenderer>();
            var bootstrap = fieldGo.AddComponent<SpectatorBootstrap>();
#if UNITY_EDITOR
            renderer.SetMaterials(
                AssetDatabase.LoadAssetAtPath<Material>(OpaqueMatPath),
                AssetDatabase.LoadAssetAtPath<Material>(OverlayMatPath));
            bootstrap.SetUnitAssets(
                AssetDatabase.LoadAssetAtPath<Material>(UnitMaterialPath),
                AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(UnitCatalogPath));
#endif
            bootstrap.SetDefaultMatchMode(true, 1);
            fieldGo.SetActive(true);

            var hud = CreateHudAtResolution(2560, 1440);
            hud.SetBootstrap(bootstrap);
            yield return null;
            yield return null;

            try
            {
                hud.ToggleDiagnostics();
                yield return new WaitForSecondsRealtime(1.3f);
                var panel = hud.Root.Q<Label>("developer-diagnostics");
                Assert.That(panel.text, Does.Contain("JobComplete").And.Contain("Mobile").And.Contain("Flow"));
                Assert.That(StageDiagnostics.Enabled, Is.True);
                hud.ToggleDiagnostics();
                Assert.That(StageDiagnostics.Enabled, Is.False);
                Assert.That(panel.text, Is.Empty);
                hud.ToggleDiagnostics();
                hud.TogglePause();
                yield return new WaitForSecondsRealtime(1.1f);
                Assert.That(panel.text, Does.Contain("PAUSED"));
                hud.TogglePause();
                hud.OpenMatchmaker();
                Assert.That(hud.IsMatchmakerOpen, Is.True);
                Assert.That(hud.Root.Q<VisualElement>("matchmaker-backdrop").ClassListContains("modal-backdrop--open"), Is.True);

                hud.SetDraftSeatsPerTeam(2);
                hud.SetDraftMapPreset(MapPreset.SplitBasin);
                hud.SetDraftSeatFaction(0, Faction.Atlas);
                hud.SetDraftSeatFaction(1, Faction.Amalgam);
                hud.SetDraftSeatFaction(4, Faction.Lattice);
                hud.SetDraftSeatFaction(5, Faction.Atlas);
                var seedField = hud.Root.Q<TextField>("seed-field");
                seedField.value = "777";

                bool launched = hud.LaunchDraftMatch();
                Assert.That(launched, Is.True);
                Assert.That(StageDiagnostics.Enabled, Is.False);
                Assert.That(panel.text, Is.Empty);
                Assert.That(hud.IsMatchmakerOpen, Is.False);

                // Let fixed-step simulation & AI tick forward in PlayMode.
                for (int f = 0; f < 10; f++)
                    yield return null;

                Assert.That(bootstrap.ActiveMatch, Is.Not.EqualTo(Entity.Null));
                Assert.That(bootstrap.CurrentConfig.SeatsPerTeam, Is.EqualTo(2));
                Assert.That(bootstrap.CurrentConfig.MapPreset, Is.EqualTo(MapPreset.SplitBasin));
                Assert.That(bootstrap.CurrentConfig.Seed, Is.EqualTo(777u));

                var matchState = bootstrap.ActiveWorld.EntityManager.GetComponentData<MatchState>(bootstrap.ActiveMatch);
                Assert.That(matchState.Tick, Is.GreaterThan(0u));

                Assert.That(hud.Root.Q<Label>("meta-map-label").text, Is.EqualTo("2v2 · Split Basin"));
                Assert.That(hud.Root.Q<Label>("meta-seed-label").text, Is.EqualTo("SEED 777"));
                Assert.That(hud.Root.Q<VisualElement>("seat-card-alpha-0").ClassListContains("seat-card--inactive"), Is.False);
                Assert.That(hud.Root.Q<VisualElement>("seat-card-alpha-1").ClassListContains("seat-card--inactive"), Is.False);
                Assert.That(hud.Root.Q<VisualElement>("seat-card-alpha-2").ClassListContains("seat-card--inactive"), Is.True);
                Assert.That(hud.Root.Q<Label>("seat-card-alpha-1-secondary-tag").text, Is.EqualTo("BIO"));
                Assert.That(hud.Root.Q<Label>("seat-card-bravo-0-title").text, Does.Contain("LATTICE"));
            }
            finally
            {
                Object.DestroyImmediate(fieldGo);
                Object.DestroyImmediate(camGo);
            }
        }

        [UnityTest]
        public IEnumerator BatchMatchesLiveSpectatorAssassination()
        {
            string directory = Path.Combine(Path.GetTempPath(), System.Guid.NewGuid().ToString("N"));
            string path = Path.Combine(directory, "batch.json");
            var field = new GameObject("Batch parity battlefield");
            field.SetActive(false);
            var renderer = field.AddComponent<BattlefieldRenderer>();
            var bootstrap = field.AddComponent<SpectatorBootstrap>();
            UnitCatalogAsset catalog = null;
#if UNITY_EDITOR
            catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(UnitCatalogPath);
            renderer.SetMaterials(AssetDatabase.LoadAssetAtPath<Material>(OpaqueMatPath),
                AssetDatabase.LoadAssetAtPath<Material>(OverlayMatPath));
            bootstrap.SetUnitAssets(AssetDatabase.LoadAssetAtPath<Material>(UnitMaterialPath), catalog);
#endif
            try
            {
                Assert.That(catalog, Is.Not.Null);
                bootstrap.SetDefaultMatchMode(true, 1);
                field.SetActive(true);
                var config = MatchLaunchConfig.CreateDefault(1);
                config.SetSeatFaction(4, Faction.Lattice);
                bootstrap.PlaybackState.IsPaused = true;
                bootstrap.LaunchMatch(config);
                using var batch = BatchMatchRunner.Start(new BatchMatchRequest(config, 1), path, catalog);
                var world = bootstrap.ActiveWorld;
                var group = world.GetExistingSystemManaged<FixedStepSimulationSystemGroup>();
                var manager = world.EntityManager;
                var state = manager.GetComponentData<MatchState>(bootstrap.ActiveMatch);
                for (int tick = 0; tick < 36000 && (!state.Finished || batch.Status == BatchRunStatus.Running); tick += 512)
                {
                    var rateManager = group.RateManager;
                    var time = world.Time;
                    try
                    {
                        group.RateManager = null;
                        for (int step = 0; step < 512 && !state.Finished; step++)
                        {
                            world.SetTime(new TimeData((state.Tick + 1d) / MatchState.TickRate, 1f / MatchState.TickRate));
                            group.Update();
                            state = manager.GetComponentData<MatchState>(bootstrap.ActiveMatch);
                        }
                    }
                    finally
                    {
                        group.RateManager = rateManager;
                        world.SetTime(time);
                    }
                    batch.Advance(512);
                    if (!state.Finished || batch.Status == BatchRunStatus.Running) yield return null;
                }

                Assert.That(state.Finished, Is.True);
                Assert.That(batch.Status, Is.EqualTo(BatchRunStatus.Completed), batch.Error?.ToString());
                var record = BatchMatchLedger.Load(path).Records.Single();
                Assert.That(record.WinningTeam, Is.EqualTo(state.WinningTeam));
                Assert.That(record.DurationTicks, Is.EqualTo(state.Tick));
                Assert.That(record.DurationSeconds, Is.EqualTo(state.MatchElapsedSeconds).Within(1e-9));
            }
            finally
            {
                Object.DestroyImmediate(field);
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [UnityTest]
        public IEnumerator BatchModalKeepsFooterVisibleAndProgressSurvivesReload()
        {
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), System.Guid.NewGuid().ToString("N"))).FullName;
            string ledger = Path.Combine(directory, "fixture.json");
            var rows = Enumerable.Range(0, 8).Select(i =>
                $"{{\"SeatIndex\":{i},\"TeamIndex\":{i / 4},\"Faction\":{i % 3},\"SpawnSide\":{i / 4},\"SpawnSlot\":{i % 4},\"Won\":{(i < 4 ? "true" : "false")}}}");
            File.WriteAllText(ledger, $"{{\"Version\":1,\"Records\":[{{\"SeatsPerTeam\":4,\"DurationSeconds\":10,\"Seats\":[{string.Join(",", rows)}]}}]}}");
            try
            {
                foreach (int height in new[] { 1080, 1200 })
                {
                    TearDown();
                    var hud = CreateHudAtResolution(1920, height);
                    yield return null;
                    hud.OpenMatchmaker();
                    hud.SetDraftSeatsPerTeam(4);
                    hud.LoadBatchLedger(ledger);
                    yield return null;
                    yield return null;

                    var root = hud.Root.worldBound;
                    foreach (var name in new[] { "matchmaker-modal", "modal-balance-btn", "modal-launch-btn" })
                    {
                        var bounds = hud.Root.Q<VisualElement>(name).worldBound;
                        Assert.That(bounds.width, Is.GreaterThan(0f), name);
                        Assert.That(bounds.height, Is.GreaterThan(0f), name);
                        Assert.That(bounds.xMin, Is.GreaterThanOrEqualTo(root.xMin), name);
                        Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(root.yMin), name);
                        Assert.That(bounds.xMax, Is.LessThanOrEqualTo(root.xMax), name);
                        Assert.That(bounds.yMax, Is.LessThanOrEqualTo(root.yMax), name);
                    }
                    Assert.That(hud.BatchRunnerSlot.Q<Label>("batch-factions").text, Does.Contain("Atlas"));
                    Assert.That(hud.BatchRunnerSlot.Q<Label>("batch-matchups").text, Does.Contain(" vs "));
                    Assert.That(hud.BatchRunnerSlot.Q<Label>("batch-spawn-positions").text, Does.Contain("4v4"));

                    hud.TogglePause();
                    hud.StartDraftBatch(2, jsonPath: Path.Combine(directory, $"run-{height}.json"));
                    hud.CloseMatchmaker();
                    yield return null;
                    yield return null;
                    Assert.That(Time.timeScale, Is.Zero);
                    var runner = hud.BatchRunner;
                    uint tick = runner.CurrentTick;
                    Assert.That(tick, Is.GreaterThan(0u));
                    hud.OpenMatchmaker();
                    var oldSlot = hud.BatchRunnerSlot;
                    var panel = hud.GetComponent<PanelRenderer>();
                    var original = panel.visualTreeAsset;
                    var replacement = Object.Instantiate(original);
                    try
                    {
                        panel.visualTreeAsset = replacement;
                        yield return null;
                        yield return null;
                        Assert.That(hud.BatchRunnerSlot, Is.Not.SameAs(oldSlot));
                        Assert.That(hud.BatchRunner, Is.SameAs(runner));
                        Assert.That(runner.CurrentTick, Is.GreaterThan(tick));
                        Assert.That(hud.BatchRunnerSlot.Query<Button>("batch-stop-btn").ToList().Count, Is.EqualTo(1));
                        Assert.That(hud.BatchRunnerSlot.Q<Label>("batch-progress").text, Does.Contain("0 / 2"));
                        var stop = hud.BatchRunnerSlot.Q<Button>("batch-stop-btn");
                        using (var submit = NavigationSubmitEvent.GetPooled())
                        {
                            submit.target = stop;
                            stop.SendEvent(submit);
                        }
                        Assert.That(runner.Status, Is.EqualTo(BatchRunStatus.Canceled));
                        Assert.That(File.Exists(runner.JsonPath), Is.False);
                        hud.LoadBatchLedger(ledger);
                        hud.ExportBatchCsv(directory);
                        Assert.That(File.ReadAllLines(Path.Combine(directory, "matches.csv")).Length, Is.EqualTo(9));
                    }
                    finally
                    {
                        panel.visualTreeAsset = original;
                        Object.DestroyImmediate(replacement);
                    }
                }
            }
            finally { Directory.Delete(directory, true); }
        }

        private SpectatorHudController CreateHudAtResolution(int width, int height, Camera battlefield = null,
            int depthBits = 0)
        {
            targetTexture = new RenderTexture(width, height, battlefield == null ? depthBits : 24, RenderTextureFormat.ARGB32);
            targetTexture.Create();
            if (battlefield != null) battlefield.targetTexture = targetTexture;

            clonedSettings = ScriptableObject.CreateInstance<PanelSettings>();
            clonedSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            clonedSettings.referenceResolution = new Vector2Int(1920, 1080);
            clonedSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            clonedSettings.match = 0f;
            clonedSettings.targetTexture = targetTexture;

            VisualTreeAsset uxml = null;
#if UNITY_EDITOR
            var savedSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (savedSettings != null && savedSettings.themeStyleSheet != null)
                clonedSettings.themeStyleSheet = savedSettings.themeStyleSheet;
            else
                clonedSettings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath);
#endif
            Assert.That(clonedSettings.themeStyleSheet, Is.Not.Null, "SpectatorTheme.tss missing");
            Assert.That(uxml, Is.Not.Null, "SpectatorHud.uxml missing");

            hudGo = new GameObject("Test Spectator HUD");
            hudGo.SetActive(false);
            var panel = hudGo.AddComponent<PanelRenderer>();
            panel.panelSettings = clonedSettings;
            panel.visualTreeAsset = uxml;
            var controller = hudGo.AddComponent<SpectatorHudController>();
            hudGo.SetActive(true);
            return controller;
        }

        private static SpectatorTelemetrySnapshot BuildEightSeatSnapshot()
        {
            var snapshot = new SpectatorTelemetrySnapshot
            {
                MapPreset = MapPreset.TwinStraits,
                Seed = 42,
                Tick = 30 * 60,
                WinningTeam = -1
            };
            var factions = new[]
            {
                Faction.Atlas, Faction.Lattice, Faction.Amalgam, Faction.Atlas,
                Faction.Atlas, Faction.Lattice, Faction.Amalgam, Faction.Lattice
            };
            for (byte i = 0; i < 8; i++)
            {
                byte team = (byte)(i < 4 ? 0 : 1);
                bool usesEnergy = factions[i] != Faction.Amalgam;
                snapshot.Seats[i] = new SeatTelemetrySnapshot
                {
                    SeatIndex = i,
                    TeamIndex = team,
                    Faction = factions[i],
                    Enabled = true,
                    LiveCores = 1,
                    ActiveMobileUnits = 24 + i,
                    Factories = factions[i] == Faction.Atlas ? 2 : 0,
                    FactoryTier = TechTier.T2,
                    FactoryModule = FactoryModuleKind.Land,
                    WarGates = factions[i] == Faction.Lattice ? 2 : 0,
                    WarGateTier = TechTier.T2,
                    MaxLatticeHops = 2,
                    Mothers = factions[i] == Faction.Amalgam ? 1 : 0,
                    MotherTier = TechTier.T2,
                    SiphonCysts = factions[i] == Faction.Amalgam ? 2 : 0,
                    Economy = new SeatEconomy
                    {
                        SeatIndex = i,
                        UsesEnergy = usesEnergy,
                        MassStorageCap = 210f,
                        MassStored = 150f,
                        MassGeneration = 10f + i,
                        MassSpent = 6f / MatchState.TickRate,
                        MassThrottle = 1f,
                        EnergyStorageCap = usesEnergy ? 720f : 0f,
                        EnergyStored = usesEnergy ? 540f : 0f,
                        EnergyGeneration = usesEnergy ? 36f : 0f,
                        EnergySpent = usesEnergy ? 24f / MatchState.TickRate : 0f,
                        MotherMassStored = usesEnergy ? 0f : 560f
                    }
                };
                if (team == 0)
                {
                    snapshot.TeamAlpha.Seats++;
                    snapshot.TeamAlpha.LiveCores++;
                    snapshot.TeamAlpha.ActiveMobileUnits += snapshot.Seats[i].ActiveMobileUnits;
                    snapshot.TeamAlpha.MassGeneration += snapshot.Seats[i].Economy.MassGeneration;
                    snapshot.TeamAlpha.MassSpent += snapshot.Seats[i].Economy.MassSpent;
                }
                else
                {
                    snapshot.TeamBravo.Seats++;
                    snapshot.TeamBravo.LiveCores++;
                    snapshot.TeamBravo.ActiveMobileUnits += snapshot.Seats[i].ActiveMobileUnits;
                    snapshot.TeamBravo.MassGeneration += snapshot.Seats[i].Economy.MassGeneration;
                    snapshot.TeamBravo.MassSpent += snapshot.Seats[i].Economy.MassSpent;
                }
            }
            snapshot.Performance = new PerformanceTelemetrySnapshot
            {
                CurrentFrameMs = 14.2,
                P95FrameMs = 18.0,
                SimEcsMs = 2.4,
                ActiveMobileUnits = snapshot.TeamAlpha.ActiveMobileUnits + snapshot.TeamBravo.ActiveMobileUnits,
                PeakInFlightProjectiles = 32
            };
            return snapshot;
        }

        private static void AssertInside(Rect outer, Rect inner, string label)
        {
            const float eps = 1.5f;
            Assert.That(inner.xMin, Is.GreaterThanOrEqualTo(outer.xMin - eps), $"{label} xMin out of bounds");
            Assert.That(inner.yMin, Is.GreaterThanOrEqualTo(outer.yMin - eps), $"{label} yMin out of bounds");
            Assert.That(inner.xMax, Is.LessThanOrEqualTo(outer.xMax + eps), $"{label} xMax out of bounds");
            Assert.That(inner.yMax, Is.LessThanOrEqualTo(outer.yMax + eps), $"{label} yMax out of bounds");
        }

        private static void AssertNoOverlap(Rect a, Rect b, string label)
        {
            bool separated = a.xMax <= b.xMin + 0.5f || b.xMax <= a.xMin + 0.5f ||
                a.yMax <= b.yMin + 0.5f || b.yMax <= a.yMin + 0.5f;
            Assert.That(separated, Is.True, $"Overlap detected for {label}: {a} vs {b}");
        }
    }
}

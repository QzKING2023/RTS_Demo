#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using MouseButton = UnityEngine.InputSystem.LowLevel.MouseButton;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.PlayMode
{
    public class MixedSpectatorPlayModeTests
    {
        private FixedEngagement game;
        private SpectatorHudController hud;
        private StrategicZoomController camera;
        private SpectatorInput input;
        private uint hiddenSequence;
        private string operation;
        private HashSet<ushort> authored;
        private RenderTexture battlefield, overlay;
        private SpectatorPlaybackState Playback => game.Spectator.PlaybackState;
        private MatchState State => game.Manager.GetComponentData<MatchState>(game.Match);

        [UnityTest, Timeout(180000)]
        public IEnumerator ChangingViewAndObserverPreservesTheOpening() => Replay(false);

        [UnityTest, Timeout(3600000)]
        public IEnumerator ScaleMatchAgreesWithBatchThroughVictoryAndReview()
        {
            if (Environment.GetEnvironmentVariable("RTS_B1_MATCH") != "1")
                Assert.Ignore("Set RTS_B1_MATCH=1 for the complete Scale4v4 replay.");
            yield return Replay(true);
        }

        private IEnumerator Replay(bool fullMatch)
        {
            // The B1–B3 camera and group checks refer to this opening's units at Ticks 600 and 4200.
            var config = MatchLaunchConfig.CreateScale4v4(MapPreset.TwinStraits, 42);
            authored = UnitAppearance.LoadDefaults().Select(model => model.UnitId).ToHashSet();
            CollectionAssert.IsSubsetOf(new ushort[] { 106, 107, 108, 109, 111, 113, 214, 311 }, authored);
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            using var session = game = new FixedEngagement();
            using var devices = input = new SpectatorInput();
            camera = game.View.GetComponent<StrategicZoomController>();
            var panel = new GameObject("Mixed match HUD");
            var settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>(
                "Assets/RtsDemo/Presentation/UI/SpectatorPanelSettings.asset"));
            battlefield = RenderTexture.GetTemporary(1280, fullMatch ? 720 : 800, 24);
            overlay = RenderTexture.GetTemporary(1280, battlefield.height, 24);
            try
            {
                game.View.targetTexture = battlefield;
                settings.clearColor = true;
                settings.targetTexture = overlay;
                panel.SetActive(false);
                var renderer = panel.AddComponent<PanelRenderer>();
                const string ui = "Assets/RtsDemo/Presentation/UI/";
                renderer.panelSettings = settings;
                renderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ui + "SpectatorHud.uxml");
                hud = panel.AddComponent<SpectatorHudController>();
                panel.SetActive(true);
                hud.SetBootstrap(game.Spectator);
                yield return null;
                Submit("matchmaker-btn");
                hud.LoadDraftConfig(config);
                Submit("modal-launch-btn");
                Assert.That(hud.IsMatchmakerOpen, Is.False);
                Assert.That(game.Spectator.CurrentConfig.SeatsPerTeam, Is.EqualTo(4));
                Assert.That(hud.Root.Q<Label>("meta-map-label").text, Does.Contain("Scale4v4"));
                Submit("speed-1-btn");
                Assert.That(Time.timeScale, Is.EqualTo(1));
                Submit("view-map-btn");
                yield return null;

                var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
                Assert.That(catalog, Is.Not.Null);
                using var batch = BatchMatchRunner.Start(new BatchMatchRequest(config, 1), path, catalog);
                var expected = new TickDigest[1];
                var actual = new TickDigest[1];
                var reference = new List<TickDigest>();
                var seen = new HashSet<ushort>();
                using var live = game.Manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity), typeof(Health));
                batch.TickCompleted += (manager, match) => expected[0] = TickDigest.Capture(manager, match);
                Mark();
                for (int tick = 1; tick <= (fullMatch ? 36000 : 630); tick++)
                {
                    // Step the real fixed group once per digest. Render at least once per HUD sample.
                    game.Step();
                    expected[0] = null;
                    batch.Advance(1);
                    Assert.That(batch.Error, Is.Null, operation);
                    Assert.That(expected[0], Is.Not.Null, $"Missing batch Tick {tick} after {operation}");
                    actual[0] = TickDigest.Capture(game.Manager, game.Match);
                    Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null, operation);
                    if (!fullMatch) reference.Add(actual[0]);
                    ObserveIds(live, seen);
                    if (tick % 1000 == 0) Debug.Log($"4v4 Tick {tick} matched after {operation}");
                    if (State.Finished) break;
                    if (tick % MatchState.TickRate != 0) continue;
                    yield return null;
                    if (tick == 600) yield return SwitchViews();
                    if (tick == 630)
                    {
                        var followed = camera.FollowedUnit;
                        Assert.That(followed, Is.Not.EqualTo(Entity.Null));
                        yield return Press(Key.Digit1);
                        Assert.That(camera.FocusPoint, Is.EqualTo(game.Model(followed).transform.position));
                        yield return Still("return");
                        yield return Press(Key.Escape);
                        Assert.That(camera.FollowedUnit, Is.EqualTo(Entity.Null));
                        yield return Press(Key.Digit3);
                        Mark();
                    }
                    if (tick == 1200)
                    {
                        Submit("speed-4-btn");
                        Assert.That(Time.timeScale, Is.EqualTo(4));
                        Submit("intel-all-btn");
                        Mark();
                    }
                    if (tick == 4200)
                    {
                        Submit("pause-btn");
                        yield return InspectGroups();
                        Submit("speed-4-btn");
                        yield return ObserveBattle();
                    }
                    if (tick == 4230)
                    {
                        Submit("view-map-btn");
                        Submit("intel-alpha-btn");
                        Mark();
                    }
                }
                if (fullMatch)
                {
                    Assert.That(batch.Status, Is.EqualTo(BatchRunStatus.Completed), operation);
                    Debug.Log($"4v4 live IDs {string.Join(",", seen.OrderBy(id => id))}");
                    yield return null;
                    yield return Review(batch.Ledger.Records.Single());
                }
                else
                {
                    Assert.That(reference.Count, Is.EqualTo(630));
                    yield return ReplayOpening(config, reference);
                }
            }
            finally
            {
                Object.DestroyImmediate(panel);
                Object.DestroyImmediate(settings);
                game.View.targetTexture = null;
                RenderTexture.ReleaseTemporary(overlay);
                RenderTexture.ReleaseTemporary(battlefield);
                if (File.Exists(path)) File.Delete(path);
            }
        }

        private IEnumerator ReplayOpening(MatchLaunchConfig config, List<TickDigest> reference)
        {
            // Advance with H and G on, a moving camera and a different render cadence.
            hud.SetObserverTeam(-1);
            hud.SetPlaybackSpeed(1);
            game.Spectator.LaunchMatch(config);
            camera.SetView(SpectatorView.Near, new Vector2(144, 50));
            hud.ToggleCleanView();
            hud.ToggleCommonColor();
            yield return null;
            Mark();
            for (int tick = 1; tick <= reference.Count; tick++)
            {
                game.Step();
                var replay = TickDigest.Capture(game.Manager, game.Match);
                Assert.That(TickDigest.FirstDifference(new[] { reference[tick - 1] }, new[] { replay }), Is.Null, operation);
                if (tick % 15 != 0) continue;
                if (tick == 300)
                {
                    camera.SetView(SpectatorView.Tactical, new Vector2(144, 104));
                    Mark();
                }
                camera.Pan(new Vector2(1, 0));
                yield return null;
            }
        }

        private IEnumerator ObserveBattle()
        {
            // Follow the nearest active exchange, including shots by legacy units.
            var manager = game.Manager;
            using var units = manager.CreateEntityQuery(typeof(SimId), typeof(Health), typeof(UnitPose));
            var roots = units.ToEntityArray(Allocator.Temp).ToArray()
                .ToDictionary(e => manager.GetComponentData<SimId>(e).Value);
            var shots = manager.GetBuffer<Projectile>(game.Match, true).AsNativeArray().ToArray();
            var pair = (from shot in shots
                        where roots.ContainsKey(shot.SourceId)
                        let source = roots[shot.SourceId]
                        where manager.HasComponent<WeaponState>(source)
                        let targetId = manager.GetComponentData<WeaponState>(source).TargetId
                        where roots.ContainsKey(targetId)
                        let a = (Vector3)manager.GetComponentData<UnitPose>(source).Center
                        let b = (Vector3)manager.GetComponentData<UnitPose>(roots[targetId]).Center
                        orderby (a - b).sqrMagnitude, shot.ShotId
                        select (a, b, shot.ShotId)).First();
            var center = (pair.a + pair.b) * .5f;
            camera.SetView(SpectatorView.Tactical, new Vector2(center.x, center.z));
            Mark();
            yield return null;
            Debug.Log($"4v4 Tactical shot {pair.ShotId}, source {pair.a}, current target {pair.b}");
            foreach (var point in new[] { pair.a, pair.b })
            {
                var screen = game.View.WorldToViewportPoint(point);
                Assert.That(screen.z, Is.Positive);
                Assert.That(screen.x, Is.InRange(0f, 1f));
                Assert.That(screen.y, Is.InRange(0f, 1f));
            }
            yield return Still("combat");
        }

        private void Mark()
        {
            operation = $"Twin Straits 42 Scale4v4 Tick {game.Tick} {camera.CurrentView} team {Playback.ObserverTeamIndex} " +
                $"H={Playback.CleanView} G={Playback.CommonColor} speed={Time.timeScale}";
            Debug.Log(operation);
        }

        private static void ObserveIds(EntityQuery live, HashSet<ushort> seen)
        {
            using var ids = live.ToComponentDataArray<UnitIdentity>(Allocator.Temp);
            using var hp = live.ToComponentDataArray<Health>(Allocator.Temp);
            for (int i = 0; i < ids.Length; i++)
                if (hp[i].Current > 0) seen.Add(ids[i].UnitId);
        }

        private void Submit(string name)
        {
            var button = hud.Root.Q<Button>(name);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private IEnumerator Press(Key key)
        {
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator SwitchViews()
        {
            Submit("pause-btn");
            yield return Press(Key.Tab);
            Assert.That(hud.IsAnalyticsDrawerOpen, Is.True);
            Submit("drawer-tab-events");
            var events = hud.LatestSnapshot.DoctrineEvents.Select(e => e.Event).ToArray();
            hiddenSequence = events.First(e => e.TeamIndex == 1 && (e.ValidFields & AiEventFields.Location) != 0).Sequence;
            Assert.That(hud.TryFocusDoctrineEvent(hiddenSequence), Is.True);
            Submit("intel-alpha-btn");
            Assert.That(hud.TryFocusDoctrineEvent(hiddenSequence), Is.False);
            Assert.That(hud.HighlightedDoctrineEventSequence, Is.Null);
            Submit("intel-all-btn");
            yield return Press(Key.Tab);
            Assert.That(hud.IsAnalyticsDrawerOpen, Is.False);
            using var units = game.Manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity), typeof(Health));
            var target = units.ToEntityArray(Allocator.Temp).ToArray()
                .Where(e => game.Manager.GetComponentData<UnitIdentity>(e).UnitId == 111)
                .Where(e => game.Manager.GetComponentData<UnitSeatTeam>(e).TeamIndex == 0)
                .OrderBy(e => game.Manager.GetComponentData<SimId>(e).Value).First();
            Vector2 focus = game.Manager.GetComponentData<UnitPose>(target).Position;
            camera.SetView(SpectatorView.Near, focus);
            yield return CheckView(-1, SpectatorView.Near, false, false);
            yield return Still("near");
            Submit("intel-alpha-btn");
            yield return Press(Key.H);
            yield return CheckView(0, SpectatorView.Near, true, false);
            yield return Press(Key.G);
            yield return Press(Key.O);
            yield return Press(Key.Digit2);
            yield return CheckView(1, SpectatorView.Tactical, true, true);
            yield return Press(Key.H);
            Submit("intel-all-btn");
            yield return CheckView(-1, SpectatorView.Tactical, false, true);
            yield return Still("tactical");
            yield return Press(Key.G);
            Submit("intel-alpha-btn");
            yield return null;
            yield return FollowLinebacker(target);
            yield return Press(Key.Digit3);
            yield return CheckView(0, SpectatorView.FullMap, false, false);
            Assert.That(camera.FollowedUnit, Is.EqualTo(target));
            Submit("speed-2-btn");
            Assert.That(Time.timeScale, Is.EqualTo(2));
            Mark();
        }

        private IEnumerator FollowLinebacker(Entity target)
        {
            Vector2 point = game.View.WorldToScreenPoint(game.Model(target).transform.position);
            Debug.Log($"4v4 Alpha 111 SimId {game.Manager.GetComponentData<SimId>(target).Value} at {point}");
            Assert.That(camera.OnBattlefield(point), Is.True);
            yield return input.Click(point);
            Assert.That(camera.SelectedUnit, Is.EqualTo(target));
            Assert.That(camera.FollowedUnit, Is.EqualTo(Entity.Null));
            yield return input.Click(point);
            Assert.That(camera.FollowedUnit, Is.EqualTo(target));
            var before = game.View.transform.rotation;
            var drag = new MouseState { position = point };
            InputSystem.QueueStateEvent(input.Mouse, drag.WithButton(MouseButton.Left));
            yield return null;
            drag.position += new Vector2(45, -18);
            InputSystem.QueueStateEvent(input.Mouse, drag.WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(input.Mouse, drag.WithButton(MouseButton.Left, false));
            yield return null;
            Assert.That(Quaternion.Angle(before, game.View.transform.rotation), Is.GreaterThan(5));
            yield return Press(Key.F);
            Assert.That(camera.IsChasing, Is.True);
            yield return Still("chase");
            foreach (var direction in new[] { -3, 3, -3 })
            {
                var previous = camera.ZoomPercent;
                InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point, scroll = Vector2.up * direction });
                yield return null;
                Assert.That((camera.ZoomPercent - previous) * direction, Is.Positive);
            }
        }

        private IEnumerator CheckView(int team, SpectatorView view, bool clean, bool common)
        {
            yield return null;
            yield return null;
            Mark();
            Assert.That(game.Tick, Is.EqualTo(600));
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(camera.CurrentView, Is.EqualTo(view));
            Assert.That(hud.Root.resolvedStyle.display, Is.EqualTo(clean ? DisplayStyle.None : DisplayStyle.Flex));
            Assert.That(Playback.CommonColor, Is.EqualTo(common));
            var snapshot = hud.LatestSnapshot;
            Assert.That(snapshot.Seats.Count(s => s.Enabled), Is.EqualTo(team < 0 ? 8 : 4));
            if (team >= 0)
            {
                Assert.That(snapshot.DoctrineEvents.All(e => e.Event.TeamIndex == team), Is.True);
                int other = team == 0 ? 4 : 0;
                Assert.That(snapshot.Seats[other], Is.EqualTo(default(SeatTelemetrySnapshot)));
                Assert.That(hud.TimeSeries.GetSeatSample(0, other), Is.EqualTo(default(SeatTimeSeriesSample)));
            }

            CheckBodies(team, view, clean, common);
        }

        private void CheckBodies(int team, SpectatorView view, bool clean, bool common)
        {
            var manager = game.Manager;
            using var units = manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity), typeof(Health));
            using var roots = units.ToEntityArray(Allocator.Temp);
            var visible = new List<(ushort, Vector3)>();
            var legacy = new HashSet<ushort>();
            foreach (var unit in roots)
            {
                var id = manager.GetComponentData<UnitIdentity>(unit);
                var owner = manager.GetComponentData<UnitSeatTeam>(unit);
                var links = manager.GetComponentData<UnitLayerLinks>(unit);
                bool known = team < 0 || owner.TeamIndex == team || (manager.HasComponent<TeamIntel>(unit) &&
                    (manager.GetComponentData<TeamIntel>(unit).ForTeam(team).Mask & IntelMask.Optical) != 0);
                bool projected = camera.Projections.TryGetValue(unit, out var item);
                if (projected) Assert.That(known, Is.True);
                bool symbol = view == SpectatorView.FullMap || item.Detail == UnitDetail.Symbol;
                bool body = known && !symbol;
                if (projected || !known)
                    Assert.That(Shown(links.IconEntity), Is.EqualTo(known && !clean && symbol && !item.Crowded));
                else if (authored.Contains(id.UnitId))
                    body = Shown(links.ChassisEntity); // Outside the camera depth range, the last LOD may persist.
                Assert.That(Shown(links.ChassisEntity), Is.EqualTo(body));
                if (!known) Assert.That(Shown(links.ShadowEntity), Is.False);
                if (!body) continue;
                if (authored.Contains(id.UnitId))
                    visible.Add((id.UnitId, manager.GetComponentData<UnitPose>(unit).Center));
                else if (manager.HasComponent<MaterialMeshInfo>(links.ChassisEntity))
                    legacy.Add(id.UnitId);
            }
            var models = Object.FindObjectsByType<UnitAppearance>();
            CollectionAssert.AreEquivalent(visible, models.Select(m => (m.UnitId, m.transform.position)).ToArray(), operation);
            if (team < 0)
            {
                CollectionAssert.IsSubsetOf(new ushort[] { 101, 201 }, legacy, "Commander and Prime Core");
                CollectionAssert.IsSubsetOf(new ushort[] { 111, 214, 311 }, camera.Projections.Keys
                    .Select(e => manager.GetComponentData<UnitIdentity>(e).UnitId).Distinct().ToArray());
                if (common)
                {
                    var block = new MaterialPropertyBlock();
                    foreach (var model in models)
                    {
                        model.SeatRegions.First().GetPropertyBlock(block);
                        Assert.That(block.GetVector("_SeatColor"), Is.EqualTo((Vector4)UnitSeatColor.FromSeat(0, true).Value));
                    }
                }
            }
            bool Shown(Entity layer) => manager.GetComponentData<UnitVisualParams>(layer).Value.x > .001f;
        }

        private IEnumerator Review(BatchMatchRecord record)
        {
            var snapshot = hud.LatestSnapshot;
            Assert.That(Playback.ObserverTeamIndex, Is.EqualTo(0));
            Assert.That(snapshot.Finished, Is.True);
            Assert.That(snapshot.Tick, Is.EqualTo(record.DurationTicks));
            Assert.That(snapshot.WinningTeam, Is.EqualTo(record.WinningTeam).And.InRange(0, 1));
            Assert.That(hud.Root.Q<Label>("victory-title").text,
                Does.Contain(record.WinningTeam == 0 ? "TEAM ALPHA VICTORY" : "TEAM BRAVO VICTORY"));
            Assert.That(hud.IsAnalyticsDrawerOpen, Is.True);
            Assert.That(record.Seats, Has.Length.EqualTo(8));
            Assert.That(snapshot.Seats.Any(s => s.TeamIndex == record.WinningTeam && s.LiveCores > 0), Is.True);
            Assert.That(snapshot.Seats.Where(s => s.TeamIndex != record.WinningTeam)
                .All(s => s.LiveCores == 0 && s.EliminationTick > 0), Is.True);
            Assert.That(hud.ActiveAnalyticsTab, Is.EqualTo(AnalyticsDrawerTab.Ledger));
            foreach (var expected in record.Seats)
            {
                var seat = snapshot.Seats[expected.SeatIndex];
                Assert.That(seat.Enabled, Is.True);
                Assert.That(seat.TeamIndex, Is.EqualTo(expected.TeamIndex));
                Assert.That(seat.Faction, Is.EqualTo(expected.Faction));
                Assert.That(seat.LiveCores, Is.EqualTo(expected.LiveCoresRemaining));
                Assert.That(seat.EliminationTick, Is.EqualTo(expected.EliminationTick));
                Assert.That(seat.Ledger.Lost, Is.EqualTo(expected.UnitsLost));
                Assert.That(seat.Ledger.Killed, Is.EqualTo(expected.UnitsKilled));
                Assert.That(seat.Ledger.TotalDamageDealt, Is.EqualTo(expected.TotalDamageDealt));
                Assert.That(seat.Economy.TotalMassAcquired, Is.EqualTo(expected.TotalMassAcquired));
                Debug.Log($"4v4 seat {seat.SeatIndex} {seat.Faction} cores {seat.LiveCores} out {seat.EliminationTick} " +
                    $"lost {seat.Ledger.Lost} killed {seat.Ledger.Killed} damage {seat.Ledger.TotalDamageDealt} mass {seat.Economy.TotalMassAcquired}");
            }
            Submit("drawer-tab-charts");
            yield return null;
            Assert.That(hud.ActiveAnalyticsTab, Is.EqualTo(AnalyticsDrawerTab.Charts));
            Assert.That(hud.TimeSeries.GetSample(hud.TimeSeries.Count - 1).Tick, Is.EqualTo(record.DurationTicks));
            Assert.That(hud.TimeSeries.Count, Is.EqualTo(1 + Mathf.CeilToInt((float)record.DurationSeconds)));
            for (int i = 0; i < hud.TimeSeries.Count; i++)
            {
                Assert.That(hud.TimeSeries.GetSample(i).Tick, Is.EqualTo(Math.Min(i * MatchState.TickRate, record.DurationTicks)));
                for (int seat = 0; seat < 8; seat++)
                    Assert.That(hud.TimeSeries.GetSeatSample(i, seat).Enabled, Is.True, $"Chart sample {i}, seat {seat}");
            }
            Submit("drawer-tab-events");
            yield return null;
            Assert.That(hud.ActiveAnalyticsTab, Is.EqualTo(AnalyticsDrawerTab.EventFeed));
            var events = game.Manager.GetBuffer<AiDoctrineEvent>(game.Match, true).AsNativeArray().ToArray();
            CollectionAssert.AreEqual(events, snapshot.DoctrineEvents.Select(e => e.Event).ToArray());
            Assert.That(hud.TryFocusDoctrineEvent(hiddenSequence), Is.True);
            Assert.That(camera.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(hud.HighlightedDoctrineEventSequence, Is.EqualTo(hiddenSequence));
            Debug.Log($"4v4 result {snapshot.Tick} ticks matched, team {snapshot.WinningTeam}, " +
                $"{events.Length} events, {hud.TimeSeries.Count} chart samples, restored event {hiddenSequence}");
            Submit("victory-rematch-btn");
            yield return null;
            Assert.That(game.Tick, Is.Zero);
            Assert.That(game.Spectator.CurrentConfig.ScenarioName, Is.EqualTo("Scale4v4"));
            Assert.That(camera.SelectedUnit, Is.EqualTo(Entity.Null));
            Assert.That(camera.FollowedUnit, Is.EqualTo(Entity.Null));
            Assert.That(hud.HighlightedDoctrineEventSequence, Is.Null);
        }

        private IEnumerator InspectGroups()
        {
            yield return Press(Key.Digit3);
            yield return Still("battle");
            Assert.That(Time.timeScale, Is.Zero);
            Assert.That(Playback.ObserverTeamIndex, Is.EqualTo(-1));
            var badges = CheckPopulation();
            Assert.That(badges, Is.Not.Empty);
            var folded = camera.Projections.Where(p => p.Value.Crowded).Select(p => p.Key).ToHashSet();
            var badge = badges.OrderByDescending(b => int.Parse(b.text)).First();
            var center = badge.worldBound.center * (battlefield.width / hud.Root.contentRect.width);
            center.y = battlefield.height - center.y;
            Debug.Log($"4v4 expand {badge.text} at {center}");
            yield return input.Click(center);
            yield return Still("expanded");
            Assert.That(camera.SelectedUnit, Is.EqualTo(Entity.Null));
            CheckPopulation();
            var member = camera.Projections.Where(p => folded.Contains(p.Key) && p.Value.SymbolBounds.width > 0)
                .OrderByDescending(p => p.Value.Band == HeightBand.HighAir)
                .ThenByDescending(p => p.Value.Band == HeightBand.LowAir)
                .ThenBy(p => p.Value.SimId).First();
            var point = member.Value.SideMark.width > 0 ? member.Value.SideMark.center : member.Value.DisplayCenter;
            Debug.Log($"4v4 select {member.Value.SimId} at {point}");
            yield return input.Click(point);
            double first = Time.unscaledTimeAsDouble;
            Assert.That(camera.SelectedUnit, Is.EqualTo(member.Key));
            Assert.That(camera.FollowedUnit, Is.EqualTo(Entity.Null));
            yield return input.Click(point);
            Debug.Log($"4v4 double {Time.unscaledTimeAsDouble - first:F3}s");
            yield return Still("follow");
            Assert.That(camera.FollowedUnit, Is.EqualTo(member.Key));
            yield return input.WheelRoundTrip(game.View.pixelRect.center, camera, member.Key);
            yield return Press(Key.Digit3);
            yield return Still("returned");
            CheckPopulation();
            Assert.That(camera.FollowedUnit, Is.EqualTo(member.Key));
            Assert.That(camera.Projections[member.Key].SymbolBounds.width, Is.Positive);
            yield return Press(Key.Escape);
            Mark();
        }

        private List<Label> CheckPopulation()
        {
            Assert.That(camera.CurrentView, Is.EqualTo(SpectatorView.FullMap));
            var labels = hud.Root.Query<Label>(className: "symbol-count").ToList();
            var items = camera.Projections.Values;
            Assert.That(items.Select(p => p.SimId), Is.Unique);
            Assert.That(labels.Sum(b => int.Parse(b.text)) + items.Count(p => p.SymbolBounds.width > 0),
                Is.EqualTo(camera.Projections.Count));
            return labels;
        }

        private IEnumerator Still(string name)
        {
            yield return null;
            yield return null;
            string folder = Environment.GetEnvironmentVariable("RTS_B1_MATCH_CAPTURE");
            if (string.IsNullOrEmpty(folder)) yield break;
            Directory.CreateDirectory(folder);
            string prefix = Path.Combine(folder, $"Scale4v4-{battlefield.height}-{game.Tick}-{name}");
            var frame = new Texture2D(battlefield.width, battlefield.height, TextureFormat.RGBA32, false);
            var old = RenderTexture.active;
            try
            {
                RenderTexture.active = overlay;
                frame.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
                File.WriteAllBytes(prefix + "-hud.png", frame.EncodeToPNG());
                game.CaptureFrame(battlefield, frame);
                File.WriteAllBytes(prefix + ".png", frame.EncodeToPNG());
                File.WriteAllLines(prefix + ".csv", new[] {
                    "sim,unit,seat,band,anchorX,anchorY,displayX,displayY,folded,selected,followed,detail,pixels"
                }.Concat(camera.Projections.Select(pair =>
                {
                    var p = pair.Value;
                    var unit = game.Manager.GetComponentData<UnitIdentity>(pair.Key);
                    var owner = game.Manager.GetComponentData<UnitSeatTeam>(pair.Key);
                    return $"{p.SimId},{unit.UnitId},{owner.SeatIndex},{p.Band},{p.Anchor.x:F2},{p.Anchor.y:F2}," +
                        $"{p.DisplayCenter.x:F2},{p.DisplayCenter.y:F2},{p.Crowded},{camera.SelectedUnit == pair.Key}," +
                        $"{camera.FollowedUnit == pair.Key},{p.Detail},{p.ModelPixels:F2}";
                })));
            }
            finally
            {
                RenderTexture.active = old;
                Object.DestroyImmediate(frame);
            }
        }
    }
}
#endif

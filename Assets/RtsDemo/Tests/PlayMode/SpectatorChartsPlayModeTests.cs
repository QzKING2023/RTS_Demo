using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
#if UNITY_EDITOR
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace RtsDemo.Tests.PlayMode
{
    public class SpectatorChartsPlayModeTests
    {
        private const string PanelSettingsPath = "Assets/RtsDemo/Presentation/UI/SpectatorPanelSettings.asset";
        private const string ThemePath = "Assets/RtsDemo/Presentation/UI/SpectatorTheme.tss";
        private const string HudUxmlPath = "Assets/RtsDemo/Presentation/UI/SpectatorHud.uxml";

        private GameObject hudGo;
        private GameObject camGo;
        private PanelSettings clonedSettings;
        private RenderTexture targetTexture, frame;

        [TearDown]
        public void TearDown()
        {
            if (hudGo != null)
            {
                Object.DestroyImmediate(hudGo);
                hudGo = null;
            }
            if (camGo != null)
            {
                Object.DestroyImmediate(camGo);
                camGo = null;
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
            if (frame != null) Object.DestroyImmediate(frame);
            Time.timeScale = 1f;
        }

#if UNITY_EDITOR
        [UnityTest]
        public IEnumerator AuthorizedEventTakesOverBuildingFollowAt16By9() => CheckEventTakeover(900);

        [UnityTest]
        public IEnumerator AuthorizedEventTakesOverBuildingFollowAt16By10() => CheckEventTakeover(1000);

        private IEnumerator CheckEventTakeover(int height)
        {
            using var duel = new FixedEngagement();
            using var input = new SpectatorInput();
            duel.Launch(111, 111);
            const int width = 1600;
            var hud = CreateHudAtResolution(width, height);
            var view = duel.View;
            frame = new RenderTexture(width, height, 24);
            view.targetTexture = frame;
            view.aspect = width / (float)height;
            hud.SetBootstrap(duel.Spectator);
            hud.SetObserverTeam(0);
            var zoom = duel.View.GetComponent<StrategicZoomController>();
            var manager = duel.Manager;
            Entity building;
            using (var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam)))
            using (var units = query.ToEntityArray(Allocator.Temp))
                building = units.First(u => manager.GetComponentData<UnitIdentity>(u).IsStructure &&
                    manager.GetComponentData<UnitSeatTeam>(u).TeamIndex == 0);
            var pose = manager.GetComponentData<UnitPose>(building);
            zoom.SetView(SpectatorView.Tactical, pose.Position);
            yield return null;
            yield return null;
            Assert.That((view.pixelWidth, view.pixelHeight), Is.EqualTo((width, height)));
            Assert.That(hud.Root.worldBound.width / hud.Root.worldBound.height, Is.EqualTo(view.aspect).Within(.005f));
            Debug.Log($"Building follow {view.pixelWidth}x{view.pixelHeight} HUD {hud.Root.worldBound.size}");
            Vector2 point = duel.View.WorldToScreenPoint(pose.Center);
            yield return input.Click(point);
            yield return input.Click(point);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(building));
            Assert.That(zoom.FocusPoint, Is.EqualTo((Vector3)pose.Center));
            yield return null;
            var marker = hud.Root.Q("selection-brackets");
            Assert.That(Vector2.Distance(marker.worldBound.center, hud.Root.worldBound.center), Is.LessThan(2));
            var button = hud.Root.Q<Button>("view-map-btn");
            var buttonPoint = button.worldBound.center * (width / hud.Root.worldBound.width);
            buttonPoint.y = height - buttonPoint.y;
            Assert.That(zoom.OnBattlefield(buttonPoint), Is.False, "HUD button must intercept input");
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = buttonPoint, scroll = Vector2.down });
            yield return null;
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
            yield return input.WheelRoundTrip(point, zoom, building);
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState(Key.Digit2));
            yield return null;
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Tactical));
            InputSystem.QueueStateEvent(input.Keyboard, new KeyboardState());
            yield return null;
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = button;
                button.SendEvent(submit);
            }
            Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
            var before = duel.View.worldToCameraMatrix;
            foreach (int hiddenCell in new[] { 4, 48 })
            {
                hud.ApplySnapshot(BuildRichTimeSeriesSnapshot(hiddenCell));
                Assert.That(hud.TryFocusDoctrineEvent(3), Is.False);
                Assert.That(hud.HighlightedDoctrineEventSequence, Is.Null);
                Assert.That(duel.View.worldToCameraMatrix, Is.EqualTo(before));
                Assert.That(zoom.FollowedUnit, Is.EqualTo(building));
                Assert.That(zoom.SelectedUnit, Is.EqualTo(building));
            }
            hud.SetAnalyticsDrawerOpen(true);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.EventFeed);
            var row = hud.Root.Q("doctrine-event-row-2");
            Assert.That(row, Is.Not.Null);
            using (var click = ClickEvent.GetPooled())
            {
                click.target = row;
                row.SendEvent(click);
            }
            Assert.That(hud.HighlightedDoctrineEventSequence, Is.EqualTo(2));
            hud.SetAnalyticsDrawerOpen(false);
            Assert.That(zoom.FollowedUnit, Is.EqualTo(Entity.Null));
            duel.Step();
            yield return null;
            Assert.That(zoom.FocusLocation, Is.EqualTo(new Vector2(52, 36)));
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point }.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(input.Mouse, new MouseState { position = point + Vector2.right * 40 });
            yield return null;
            Assert.That(zoom.FocusLocation, Is.EqualTo(new Vector2(52, 36)));
            view.targetTexture = null;
        }
#endif

        [UnityTest]
        public IEnumerator ATeamCanSeeWhyAnAllyWaitsButNotAnUnsubmittedProductOrExit()
        {
            var hud = CreateHudAtResolution(2560, 1440);
            yield return null;
            var snapshot = BuildRichTimeSeriesSnapshot();
            var plan = new AiDoctrineEvent
            {
                Sequence = 5, Tick = 600, MatchTimeSeconds = 20, SeatIndex = 1, TeamIndex = 0,
                Faction = Faction.Atlas, EventKind = AiEventKind.FactoryAwaitingFunds,
                ActorSimId = 7, UnitId = 111, TechTier = TechTier.T1, FactoryModule = FactoryModuleKind.Land,
                Position = new float2(30, 26), TargetCell = new int2(7, 6),
                ValidFields = AiEventFields.PrivatePlan | AiEventFields.Actor | AiEventFields.Product |
                    AiEventFields.Module | AiEventFields.Tier | AiEventFields.Location
            };
            snapshot.DoctrineEvents.Add(new DoctrineEventEntry(plan));
            hud.ApplySnapshot(snapshot);
            Assert.That(hud.LatestSnapshot.DoctrineEvents.Last().Event, Is.EqualTo(plan));
            hud.SetObserverTeam(0);
            var reason = new AiDoctrineEvent
            {
                Sequence = plan.Sequence, Tick = plan.Tick, MatchTimeSeconds = plan.MatchTimeSeconds,
                SeatIndex = plan.SeatIndex, TeamIndex = plan.TeamIndex, Faction = plan.Faction, EventKind = plan.EventKind
            };
            Assert.That(hud.LatestSnapshot.DoctrineEvents.Last().Event, Is.EqualTo(reason));
            Assert.That(hud.LatestSnapshot.LatestDoctrineSummary, Is.EqualTo(SpectatorFormatters.FormatDoctrineSummary(reason)));
            Assert.That(hud.AnalyticsState.TryGetFocusTarget(plan.Sequence, out _), Is.False);
            Assert.That(hud.AnalyticsState.TryGetFocusTarget(2, out _), Is.True);
            hud.SetObserverTeam(1);
            Assert.That(hud.LatestSnapshot.DoctrineEvents.Any(e => e.Event.Sequence == plan.Sequence), Is.False);
            hud.SetObserverTeam(-1);
            Assert.That(hud.LatestSnapshot.DoctrineEvents.Last().Event, Is.EqualTo(plan));
        }

        [UnityTest]
        public IEnumerator TeamSwitchRevokesEventSelectionAndLocationEvenWhilePaused()
        {
            camGo = new GameObject("Team switch camera") { tag = "MainCamera" };
            camGo.transform.position = new Vector3(34f, 40f, 10f);
            camGo.transform.rotation = Quaternion.Euler(55f, 0f, 0f);
            camGo.AddComponent<Camera>().orthographic = true;
            var zoom = camGo.AddComponent<StrategicZoomController>();
            zoom.ConfigureBounds(68f, 52f, 8f);
            zoom.SetZoom(.8f);
            var center = zoom.FocusPoint;
            var hud = CreateHudAtResolution(2560, 1440);
            yield return null;
            hud.TogglePause();
            var snapshot = BuildRichTimeSeriesSnapshot();
            hud.SetAnalyticsDrawerOpen(true);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.Charts);
            hud.ApplySnapshot(snapshot);
            Assert.That(hud.TryActivateChartMilestonePin(2), Is.True);
            Assert.That(zoom.FocusPoint, Is.Not.EqualTo(center));
            hud.SetAnalyticsDrawerOpen(false);
            hud.SetObserverTeam(1);
            Assert.That(zoom.FocusPoint, Is.EqualTo(center));
            Assert.That(hud.TryActivateChartMilestonePin(2), Is.False);
            Assert.That(hud.AnalyticsChartsView.CurrentMilestoneStatus, Does.Not.Contain("SubCoreDeployed"));
            Assert.That(hud.TryFocusDoctrineEvent(3), Is.True);
            hud.SetAnalyticsDrawerOpen(true);
            zoom.SetView(SpectatorView.FullMap);
            hud.SetObserverTeam(0);
            zoom.SetView(SpectatorView.Near);
            Assert.That(zoom.FocusPoint.x, Is.EqualTo(center.x), "No return to a revoked event from the full map");
            Assert.That(zoom.FocusPoint.z, Is.EqualTo(center.z));
            Assert.That(hud.HighlightedDoctrineEventSequence, Is.Null);
            Assert.That(hud.TryFocusDoctrineEvent(3), Is.False);
            Assert.That(hud.TryActivateChartMilestonePin(3), Is.False);
            Assert.That(hud.TimeSeries.Milestones.Count, Is.EqualTo(2));
            Assert.That(hud.TimeSeries.GetSeatSample(0, 5).Enabled, Is.False);
            Assert.That(hud.LatestSnapshot.Seats[5].Enabled, Is.False);
            Assert.That(hud.LatestSnapshot.LatestDoctrineSequence, Is.EqualTo(2));
            Assert.That(hud.LatestSnapshot.TeamBravo.ActiveMobileUnits, Is.Zero);
            Assert.That(hud.AnalyticsChartsView.CurrentHoverReadout, Does.Not.Contain(" |  B "));
            hud.SetObserverTeam(1);
            Assert.That(hud.TryFocusDoctrineEvent(2), Is.False);
            Assert.That(hud.TryFocusDoctrineEvent(3), Is.True);
            hud.SetObserverTeam(-1);
            Assert.That(hud.TimeSeries.Milestones.Count, Is.EqualTo(4));
            Assert.That(hud.LatestSnapshot.Seats[5].Enabled, Is.True);
            Assert.That(hud.TryFocusDoctrineEvent(2), Is.True);
            zoom.Pan(new Vector2(-6, -4));
            var manual = zoom.FocusPoint;
            hud.SetObserverTeam(1);
            Assert.That(zoom.FocusPoint, Is.EqualTo(manual));
            snapshot.Finished = true;
            hud.ApplySnapshot(snapshot);
            // 离线样本只有结束标记时仍按乙队筛选。补齐正式胜方后才展示双方战报。
            Assert.That(hud.LatestSnapshot.DoctrineEvents.Count, Is.EqualTo(2));
            Assert.That(hud.LatestSnapshot.DoctrineEvents.All(row => row.Event.TeamIndex == 1), Is.True);
            snapshot.WinningTeam = 1;
            hud.ApplySnapshot(snapshot);
            Assert.That(hud.LatestSnapshot.DoctrineEvents.Count, Is.EqualTo(4));
        }

        [UnityTest]
        public IEnumerator AllFiveChartGroupsModesDomainFiltersAndPainter2DDrawExecuteWithoutOverlap()
        {
            var resolutions = new[] { new Vector2Int(2560, 1440), new Vector2Int(2560, 1600) };
            foreach (var res in resolutions)
            {
                TearDown();
                var hud = CreateHudAtResolution(res.x, res.y);
                yield return null;
                yield return null;

                var snapshot = BuildRichTimeSeriesSnapshot();
                hud.SetAnalyticsDrawerOpen(true);
                hud.SelectAnalyticsTab(AnalyticsDrawerTab.Charts);
                hud.ApplySnapshot(snapshot);
                yield return null;
                yield return null;

                var drawerRect = hud.AnalyticsDrawerHost.worldBound;
                var slotRect = hud.AnalyticsChartsSlot.worldBound;
                var canvas = hud.AnalyticsChartsView.Canvas;
                Assert.That(canvas, Is.Not.Null);

                var canvasRect = canvas.worldBound;
                Assert.That(drawerRect.height, Is.EqualTo(248f).Within(2f), $"Drawer height at {res.x}x{res.y}");
                Assert.That(canvasRect.width, Is.GreaterThan(1000f), $"Canvas width at {res.x}x{res.y}");
                Assert.That(canvasRect.height, Is.GreaterThan(120f), $"Canvas height at {res.x}x{res.y}");
                AssertInside(slotRect, canvasRect, $"canvas inside charts slot at {res.x}x{res.y}");

                var leftWing = hud.Root.Q<VisualElement>("left-wing").worldBound;
                var rightWing = hud.Root.Q<VisualElement>("right-wing").worldBound;
                AssertNoOverlap(drawerRect, leftWing, $"charts drawer vs left wing at {res.x}x{res.y}");
                AssertNoOverlap(drawerRect, rightWing, $"charts drawer vs right wing at {res.x}x{res.y}");

                // Group 0: Mass & Reclaim (Teams + 8 Seats + SubMetric toggle)
                hud.SelectChartGroup(TelemetryChartGroup.MassAndReclaim);
                hud.SelectChartViewMode(TelemetrySeriesViewMode.TeamAggregate);
                yield return null;
                int drawsAfterMassTeam = canvas.DrawCount;
                Assert.That(drawsAfterMassTeam, Is.GreaterThan(0));
                Assert.That(canvas.LastDrawnSeriesCount, Is.EqualTo(2));
                Assert.That(canvas.LastDrawnMilestoneCount, Is.EqualTo(4));

                hud.SelectChartSubMetric(TelemetryChartSubMetric.Secondary);
                hud.SelectChartViewMode(TelemetrySeriesViewMode.AllSeats);
                yield return null;
                Assert.That(canvas.DrawCount, Is.GreaterThan(drawsAfterMassTeam));
                Assert.That(canvas.LastDrawnSeriesCount, Is.EqualTo(8));

                // Group 1: Energy & Amalgam Mother-Mass
                int prevDraws = canvas.DrawCount;
                hud.SelectChartGroup(TelemetryChartGroup.EnergyAndMotherMass);
                hud.SelectChartViewMode(TelemetrySeriesViewMode.TeamAggregate);
                hud.SelectChartSubMetric(TelemetryChartSubMetric.Secondary);
                yield return null;
                Assert.That(canvas.DrawCount, Is.GreaterThan(prevDraws));
                Assert.That(canvas.LastDrawnSeriesCount, Is.EqualTo(2));

                // Group 2: Active Mobile Forces across all 4 CombatDomain filters
                hud.SelectChartGroup(TelemetryChartGroup.ActiveMobileForces);
                foreach (var domain in new[]
                         {
                             TelemetryDomainFilter.All, TelemetryDomainFilter.Land,
                             TelemetryDomainFilter.SeaSurface, TelemetryDomainFilter.Submerged,
                             TelemetryDomainFilter.Air
                         })
                {
                    prevDraws = canvas.DrawCount;
                    hud.SelectChartDomainFilter(domain);
                    yield return null;
                    Assert.That(hud.ActiveChartDomainFilter, Is.EqualTo(domain));
                    Assert.That(canvas.DrawCount, Is.GreaterThanOrEqualTo(prevDraws));
                }

                // Group 3: Combat Exchange (Damage, Mass Killed, Mass Lost)
                prevDraws = canvas.DrawCount;
                hud.SelectChartGroup(TelemetryChartGroup.CombatExchange);
                hud.SelectChartSubMetric(TelemetryChartSubMetric.Tertiary);
                yield return null;
                Assert.That(canvas.DrawCount, Is.GreaterThan(prevDraws));

                // Group 4: Performance & Load (4 dual-axis series + 33.3 ms budget tag visible)
                prevDraws = canvas.DrawCount;
                hud.SelectChartGroup(TelemetryChartGroup.PerformanceAndLoad);
                yield return null;
                Assert.That(canvas.DrawCount, Is.GreaterThan(prevDraws));
                Assert.That(canvas.LastDrawnSeriesCount, Is.EqualTo(4));
                var budgetTag = canvas.Q<Label>("chart-budget-tag");
                Assert.That(budgetTag, Is.Not.Null);
                Assert.That(budgetTag.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
                Assert.That(budgetTag.text, Is.EqualTo("33.3 ms"));
            }
        }

        [UnityTest]
        public IEnumerator HoverCrosshairReadoutAndMilestonePinActivationSyncCameraAndDoctrineFeed()
        {
            camGo = new GameObject("Test Charts Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(34f, 40f, 10f);
            camGo.transform.rotation = Quaternion.Euler(55f, 0f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            var zoom = camGo.AddComponent<StrategicZoomController>();
            zoom.ConfigureBounds(68f, 52f, 8f);
            zoom.SetZoom(StrategicZoomMath.MinZoom);

            var hud = CreateHudAtResolution(2560, 1440);
            yield return null;
            yield return null;

            var focusedEvents = new List<DoctrineEventEntry>();
            hud.DoctrineEventFocused += entry => focusedEvents.Add(entry);

            var snapshot = BuildRichTimeSeriesSnapshot();
            hud.SetAnalyticsDrawerOpen(true);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.Charts);
            hud.ApplySnapshot(snapshot);
            yield return null;
            yield return null;

            // Hover crosshair at t = 10s on Mass & Reclaim -> exact tabular readout updates
            hud.SelectChartGroup(TelemetryChartGroup.MassAndReclaim);
            hud.SelectChartViewMode(TelemetrySeriesViewMode.TeamAggregate);
            bool hovered = hud.HoverChartAtTime(10.0);
            yield return null;
            Assert.That(hovered, Is.True);
            Assert.That(hud.AnalyticsChartsView.Canvas.HoveredSampleIndex, Is.EqualTo(10));
            Assert.That(hud.AnalyticsChartsView.CurrentHoverReadout, Does.Contain("00:10"));
            Assert.That(hud.AnalyticsChartsView.CurrentHoverReadout, Does.Contain("RCL"));

            // Hover crosshair on Performance & Load at t = 15s (spike above 33.3 ms -> OVER budget)
            hud.SelectChartGroup(TelemetryChartGroup.PerformanceAndLoad);
            hud.HoverChartAtTime(15.0);
            yield return null;
            Assert.That(hud.AnalyticsChartsView.CurrentHoverReadout, Does.Contain("00:15"));
            Assert.That(hud.AnalyticsChartsView.CurrentHoverReadout, Does.Contain("OVER"));
            Assert.That(hud.AnalyticsChartsView.CurrentHoverReadout, Does.Contain("PROJ"));

            // Hover crosshair on Forces with Submerged filter
            hud.SelectChartGroup(TelemetryChartGroup.ActiveMobileForces);
            hud.SelectChartDomainFilter(TelemetryDomainFilter.Submerged);
            hud.HoverChartAtTime(12.0);
            yield return null;
            Assert.That(hud.AnalyticsChartsView.CurrentHoverReadout, Does.Contain("[SUB]"));

            // Activate located milestone pin #2 (SubCoreDeployed at t=12s, world XZ 52, 36) -> jumps camera & syncs Doctrine Feed highlight!
            bool activated = hud.TryActivateChartMilestonePin(2);
            yield return null;
            Assert.That(activated, Is.True);
            Assert.That(hud.HighlightedDoctrineEventSequence, Is.EqualTo(2u));
            Assert.That(focusedEvents.Count, Is.EqualTo(1));
            Assert.That(focusedEvents[0].Event.Sequence, Is.EqualTo(2u));
            Assert.That(zoom.ZoomPercent, Is.GreaterThanOrEqualTo(0.58f - 0.001f));
            Assert.That(Vector2.Distance(new Vector2(zoom.FocusPoint.x, zoom.FocusPoint.z), new Vector2(52f, 36f)),
                Is.LessThan(10f));
            Assert.That(hud.AnalyticsChartsView.CurrentMilestoneStatus, Does.Contain("SubCoreDeployed"));

            // Switch to Doctrine Feed tab -> matching event row #2 must carry the synced selected highlight class!
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.EventFeed);
            yield return null;
            var highlightedRow = hud.Root.Q<VisualElement>("doctrine-event-row-2");
            Assert.That(highlightedRow, Is.Not.Null);
            Assert.That(highlightedRow.ClassListContains("event-row--selected"), Is.True);

            // Clearing hover resets crosshair cleanly
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.Charts);
            hud.HoverChartAtTime(null);
            yield return null;
            Assert.That(hud.AnalyticsChartsView.Canvas.HoveredSampleIndex, Is.EqualTo(-1));
        }

        private SpectatorHudController CreateHudAtResolution(int width, int height)
        {
#if UNITY_EDITOR
            var baseSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath);
            Assert.That(baseSettings, Is.Not.Null);
            Assert.That(theme, Is.Not.Null);
            Assert.That(uxml, Is.Not.Null);

            clonedSettings = Object.Instantiate(baseSettings);
            clonedSettings.themeStyleSheet = theme;
            targetTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            targetTexture.Create();
            clonedSettings.targetTexture = targetTexture;

            hudGo = new GameObject($"SpectatorChartsTestHud_{width}x{height}");
            var renderer = hudGo.AddComponent<PanelRenderer>();
            renderer.panelSettings = clonedSettings;
            renderer.visualTreeAsset = uxml;
            return hudGo.AddComponent<SpectatorHudController>();
#else
            Assert.Fail("PlayMode chart tests require Editor AssetDatabase to load UI assets.");
            return null;
#endif
        }

        private static SpectatorTelemetrySnapshot BuildRichTimeSeriesSnapshot(int bravoCellX = 4)
        {
            var snapshot = new SpectatorTelemetrySnapshot
            {
                Tick = 600,
                Seed = 42,
                MapPreset = MapPreset.TwinStraits
            };

            var factions = new[]
            {
                Faction.Atlas, Faction.Lattice, Faction.Amalgam, Faction.Atlas,
                Faction.Lattice, Faction.Amalgam, Faction.Atlas, Faction.Lattice
            };

            for (byte i = 0; i < MatchLaunchConfig.SeatCount; i++)
            {
                snapshot.Seats[i] = new SeatTelemetrySnapshot
                {
                    SeatIndex = i,
                    TeamIndex = Palette.TeamForSeat(i),
                    Faction = factions[i],
                    Enabled = true,
                    LiveCores = 1
                };
            }

            var buffer = new TelemetryTimeSeriesBuffer();
            var seatRow = new SeatTimeSeriesSample[MatchLaunchConfig.SeatCount];

            for (int sec = 0; sec <= 20; sec++)
            {
                var teamA = new TeamTimeSeriesSample { TeamIndex = 0 };
                var teamB = new TeamTimeSeriesSample { TeamIndex = 1 };

                for (byte s = 0; s < MatchLaunchConfig.SeatCount; s++)
                {
                    bool usesEnergy = factions[s] != Faction.Amalgam;
                    int land = 4 + sec + s;
                    int sea = 1 + (sec / 3) + (s % 2);
                    int sub = 1 + (sec / 4);
                    int air = 2 + (sec / 2);

                    var seatSample = new SeatTimeSeriesSample
                    {
                        SeatIndex = s,
                        TeamIndex = Palette.TeamForSeat(s),
                        Faction = factions[s],
                        Enabled = true,
                        UsesEnergy = usesEnergy,
                        MassInflowRate = 8f + sec * 1.4f + s * 0.8f,
                        CumulativeMassReclaimed = sec * 25.0 + s * 10.0,
                        EnergyGenerationRate = usesEnergy ? 40f + sec * 6f + s * 5f : 0f,
                        MotherMassStored = usesEnergy ? 0f : 450f + sec * 32f,
                        ActiveLandUnits = land,
                        ActiveSeaSurfaceUnits = sea,
                        ActiveSubmergedUnits = sub,
                        ActiveAirUnits = air,
                        ActiveMobileUnits = land + sea + sub + air,
                        CumulativeDamageDealt = sec * 180.0 + s * 45.0,
                        CumulativeMassKilled = sec * 45.0 + s * 15.0,
                        CumulativeMassLost = sec * 32.0 + s * 12.0
                    };
                    seatRow[s] = seatSample;
                    if (seatSample.TeamIndex == 0) teamA.Add(seatSample);
                    else teamB.Add(seatSample);
                }

                // Introduce a clear frame budget spike at t=15s (39.5 ms > 33.3 ms)
                double frameMs = sec == 15 ? 39.5 : 14.0 + sec * 0.45;
                var sample = new TelemetryTimeSeriesSample
                {
                    Tick = (uint)(sec * MatchState.TickRate),
                    MatchTimeSeconds = sec,
                    TeamAlpha = teamA,
                    TeamBravo = teamB,
                    FrameMs = frameMs,
                    P95FrameMs = frameMs,
                    SimEcsMs = 3.2 + sec * 0.35,
                    ActiveMobileUnits = teamA.ActiveMobileUnits + teamB.ActiveMobileUnits,
                    PeakInFlightProjectiles = sec == 15 ? 164 : 18 + sec * 5,
                    CumulativePeakProjectiles = sec >= 15 ? 164 : 18 + sec * 5
                };
                buffer.AppendSample(sample, seatRow);
            }

            var events = new[]
            {
                new AiDoctrineEvent
                {
                    Sequence = 1, Tick = 180, MatchTimeSeconds = 6.0, SeatIndex = 0, TeamIndex = 0,
                    Faction = Faction.Atlas, EventKind = AiEventKind.FactoryRetooled,
                    FactoryModule = FactoryModuleKind.Air, ValidFields = AiEventFields.Module | AiEventFields.Location,
                    Position = new float2(16f, 14f), TargetCell = new int2(4, 3)
                },
                new AiDoctrineEvent
                {
                    Sequence = 2, Tick = 360, MatchTimeSeconds = 12.0, SeatIndex = 1, TeamIndex = 0,
                    Faction = Faction.Lattice, EventKind = AiEventKind.SubCoreDeployed,
                    ValidFields = AiEventFields.Location, Position = new float2(52f, 36f), TargetCell = new int2(13, 9)
                },
                new AiDoctrineEvent
                {
                    Sequence = 3, Tick = 450, MatchTimeSeconds = 15.0, SeatIndex = 5, TeamIndex = 1,
                    Faction = Faction.Amalgam, EventKind = AiEventKind.ReclaimSpike,
                    ValidFields = AiEventFields.Location, Position = new float2(4 * bravoCellX + 2, 30f), TargetCell = new int2(bravoCellX, 7)
                },
                new AiDoctrineEvent
                {
                    Sequence = 4, Tick = 570, MatchTimeSeconds = 19.0, SeatIndex = 7, TeamIndex = 1,
                    Faction = Faction.Lattice, EventKind = AiEventKind.SeatEliminated
                }
            };

            foreach (var evt in events)
                snapshot.DoctrineEvents.Add(new DoctrineEventEntry(evt));

            buffer.SyncMilestones(snapshot.DoctrineEvents);
            snapshot.TimeSeries = buffer;
            snapshot.HasDoctrineEvent = true;
            snapshot.LatestDoctrineSequence = 4;
            snapshot.LatestDoctrineSummary = SpectatorFormatters.FormatDoctrineSummary(events[^1]);
            return snapshot;
        }

        private static void AssertInside(Rect container, Rect child, string label)
        {
            const float eps = 1.5f;
            Assert.That(child.xMin, Is.GreaterThanOrEqualTo(container.xMin - eps), $"{label} xMin clipped");
            Assert.That(child.yMin, Is.GreaterThanOrEqualTo(container.yMin - eps), $"{label} yMin clipped");
            Assert.That(child.xMax, Is.LessThanOrEqualTo(container.xMax + eps), $"{label} xMax clipped");
            Assert.That(child.yMax, Is.LessThanOrEqualTo(container.yMax + eps), $"{label} yMax clipped");
        }

        private static void AssertNoOverlap(Rect a, Rect b, string label)
        {
            const float eps = 1.0f;
            bool overlaps = a.xMin < b.xMax - eps && a.xMax > b.xMin + eps &&
                            a.yMin < b.yMax - eps && a.yMax > b.yMin + eps;
            Assert.That(overlaps, Is.False, $"{label} overlap: {a} vs {b}");
        }
    }
}

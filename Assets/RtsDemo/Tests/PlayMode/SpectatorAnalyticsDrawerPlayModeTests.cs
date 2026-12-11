using System.Collections;
using System.Collections.Generic;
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
using UnityEditor;
#endif

namespace RtsDemo.Tests.PlayMode
{
    public class SpectatorAnalyticsDrawerPlayModeTests
    {
        private const string PanelSettingsPath = "Assets/RtsDemo/Presentation/UI/SpectatorPanelSettings.asset";
        private const string ThemePath = "Assets/RtsDemo/Presentation/UI/SpectatorTheme.tss";
        private const string HudUxmlPath = "Assets/RtsDemo/Presentation/UI/SpectatorHud.uxml";

        private GameObject hudGo;
        private GameObject camGo;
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
            Time.timeScale = 1f;
        }

        [UnityTest]
        public IEnumerator AnalyticsDrawerOpenLayoutFitsBetweenWingsWithoutOverlapAt16By9And16By10()
        {
            var resolutions = new[] { new Vector2Int(2560, 1440), new Vector2Int(2560, 1600) };
            foreach (var res in resolutions)
            {
                TearDown();
                var hud = CreateHudAtResolution(res.x, res.y);
                yield return null;
                yield return null;

                var snapshot = BuildRichEightSeatSnapshot(finished: true, winningTeam: 0);
                hud.ApplySnapshot(snapshot);
                yield return null;
                yield return null;

                Assert.That(hud.IsAnalyticsDrawerOpen, Is.True, $"Drawer should auto-open on finish at {res.x}x{res.y}");

                var rootRect = hud.Root.worldBound;
                var topHeader = hud.Root.Q<VisualElement>("top-header").worldBound;
                var victoryBanner = hud.Root.Q<VisualElement>("victory-banner").worldBound;
                var leftWing = hud.Root.Q<VisualElement>("left-wing").worldBound;
                var rightWing = hud.Root.Q<VisualElement>("right-wing").worldBound;
                var drawer = hud.AnalyticsDrawerHost.worldBound;
                var analyticsPill = hud.Root.Q<VisualElement>("analytics-pill").worldBound;

                Assert.That(drawer.width, Is.GreaterThan(1200f), $"Drawer width at {res.x}x{res.y}");
                Assert.That(drawer.height, Is.EqualTo(248f).Within(2f), $"Drawer height at {res.x}x{res.y}");
                AssertInside(rootRect, drawer, $"analytics-drawer-host at {res.x}x{res.y}");

                AssertNoOverlap(drawer, leftWing, $"drawer vs left-wing at {res.x}x{res.y}");
                AssertNoOverlap(drawer, rightWing, $"drawer vs right-wing at {res.x}x{res.y}");
                AssertNoOverlap(drawer, topHeader, $"drawer vs top-header at {res.x}x{res.y}");
                AssertNoOverlap(drawer, victoryBanner, $"drawer vs victory-banner at {res.x}x{res.y}");
                AssertNoOverlap(drawer, analyticsPill, $"drawer vs analytics-pill at {res.x}x{res.y}");

                // All 8 ledger rows must be visible and fit inside the drawer without clipping.
                for (int i = 0; i < 8; i++)
                {
                    var rowRect = hud.Root.Q<VisualElement>($"ledger-row-{i}").worldBound;
                    Assert.That(rowRect.width, Is.GreaterThan(1000f), $"ledger-row-{i} width at {res.x}x{res.y}");
                    Assert.That(rowRect.height, Is.GreaterThan(16f), $"ledger-row-{i} height at {res.x}x{res.y}");
                    AssertInside(drawer, rowRect, $"ledger-row-{i} inside drawer at {res.x}x{res.y}");
                }

                // Verify Issue #14 charts slot seam activates cleanly.
                Assert.That(hud.AnalyticsChartsSlot, Is.Not.Null);
                hud.SelectAnalyticsTab(AnalyticsDrawerTab.Charts);
                yield return null;
                var chartsRect = hud.AnalyticsChartsSlot.worldBound;
                Assert.That(chartsRect.width, Is.GreaterThan(1000f), $"charts slot width at {res.x}x{res.y}");
                Assert.That(chartsRect.height, Is.GreaterThan(150f), $"charts slot height at {res.x}x{res.y}");
                AssertInside(drawer, chartsRect, $"charts slot inside drawer at {res.x}x{res.y}");
            }
        }

        [UnityTest]
        public IEnumerator EightSeatThreeCategoryPhysicalTruthLedgerBindingsMatchUnderlyingData()
        {
            var hud = CreateHudAtResolution(2560, 1440);
            yield return null;
            yield return null;

            var snapshot = BuildRichEightSeatSnapshot(finished: false, winningTeam: -1);
            hud.SetAnalyticsDrawerOpen(true);
            hud.ApplySnapshot(snapshot);
            yield return null;

            // Seat 0 (Atlas): normal K/L ratio, Energy + Stall duration, all 4 domains + Experimental
            Assert.That(hud.Root.Q<Label>("ledger-row-0-dmg").text, Is.EqualTo("4,250"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-shield").text, Is.EqualTo("320"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-kl").text, Is.EqualTo("2.00"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-mass").text, Is.EqualTo("1,550 (250)"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-loss").text, Is.EqualTo("75"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-energy").text, Is.EqualTo("6,400"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-stall").text, Is.EqualTo("3.00 s"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-land").text, Is.EqualTo("12 / 3 / 9"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-sea").text, Is.EqualTo("4 / 1 / 2"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-sub").text, Is.EqualTo("2 / 0 / 1"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-air").text, Is.EqualTo("6 / 2 / 4"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-exp").text, Is.EqualTo("1 / 0 / 1"));

            // Seat 1 (Lattice): positive killed mass, zero lost mass -> ∞ ratio
            Assert.That(hud.Root.Q<Label>("ledger-row-1-kl").text, Is.EqualTo("∞"));
            Assert.That(hud.Root.Q<Label>("ledger-row-1-shield").text, Is.EqualTo("1,840"));

            // Seat 2 (Amalgam): no Energy (N/A), Degeneration count instead of Stall duration, 0/0 K/L -> N/A
            Assert.That(hud.Root.Q<Label>("ledger-row-2-kl").text, Is.EqualTo("N/A"));
            Assert.That(hud.Root.Q<Label>("ledger-row-2-energy").text, Is.EqualTo("N/A"));
            Assert.That(hud.Root.Q<Label>("ledger-row-2-stall").text, Is.EqualTo("DEGEN ×3"));
            Assert.That(hud.Root.Q<Label>("ledger-row-2-stall").ClassListContains("ledger-cell--danger"), Is.True);

            // Seat 3 (Eliminated): dimmed row + OUT badge
            var row3 = hud.Root.Q<VisualElement>("ledger-row-3");
            Assert.That(row3.ClassListContains("ledger-row--eliminated"), Is.True);
            Assert.That(hud.Root.Q<Label>("ledger-row-3-ko").ClassListContains("ledger-seat-ko--visible"), Is.True);

            // Category sub-tab expansion shows detailed breakdowns
            hud.SelectLedgerCategory(LedgerCategoryView.CombatExchange);
            yield return null;
            Assert.That(hud.Root.Q<VisualElement>("ledger-table").ClassListContains("ledger-table--cat-exchange"), Is.True);
            Assert.That(hud.Root.Q<Label>("ledger-row-0-kl").text, Is.EqualTo("2.00 (1,400/700)"));

            hud.SelectLedgerCategory(LedgerCategoryView.MassAndEnergy);
            yield return null;
            Assert.That(hud.Root.Q<VisualElement>("ledger-table").ClassListContains("ledger-table--cat-economy"), Is.True);
            Assert.That(hud.Root.Q<Label>("ledger-row-0-loss").text, Is.EqualTo("75 (50+25)"));
            Assert.That(hud.Root.Q<Label>("ledger-row-0-stall").text, Is.EqualTo("E 2.00 s / M 1.50 s"));
        }

        [UnityTest]
        public IEnumerator DoctrineEventFeedFilteringCameraJumpAndAutoOpenOnVictoryWorkEndToEnd()
        {
            camGo = new GameObject("Test Spectator Camera");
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

            var toggleLog = new List<bool>();
            var focusedLog = new List<DoctrineEventEntry>();
            hud.AnalyticsDrawerToggled += open => toggleLog.Add(open);
            hud.DoctrineEventFocused += entry => focusedLog.Add(entry);

            var snapshot = BuildRichEightSeatSnapshot(finished: false, winningTeam: -1);
            AppendSampleDoctrineEvents(snapshot);
            hud.ApplySnapshot(snapshot);
            yield return null;

            // Starts collapsed, pill displays latest doctrine summary
            Assert.That(hud.IsAnalyticsDrawerOpen, Is.False);
            Assert.That(hud.Root.Q<Label>("doctrine-feed-label").text, Does.Contain("SeatEliminated"));

            // Manual Tab toggle opens and closes drawer
            hud.ToggleAnalyticsDrawer();
            Assert.That(hud.IsAnalyticsDrawerOpen, Is.True);
            hud.SelectAnalyticsTab(AnalyticsDrawerTab.EventFeed);
            yield return null;

            var scroll = hud.Root.Q<ScrollView>("doctrine-events-scroll");
            Assert.That(scroll.Q<VisualElement>("doctrine-event-row-1"), Is.Not.Null);
            Assert.That(scroll.Q<VisualElement>("doctrine-event-row-9"), Is.Not.Null);
            Assert.That(hud.Root.Q<Label>("event-feed-count").text, Is.EqualTo("9 EVENTS"));

            // Filter by Faction: Amalgam -> only MotherMassFission (#5), MotherMassDegeneration (#6), ReclaimSpike (#7)
            hud.SetEventFeedFilters(Faction.Amalgam, null, DoctrineEventFilterCategory.All);
            yield return null;
            Assert.That(hud.Root.Q<Label>("event-feed-count").text, Is.EqualTo("3 / 9 EVENTS"));
            Assert.That(scroll.Q<VisualElement>("doctrine-event-row-5"), Is.Not.Null);
            Assert.That(scroll.Q<VisualElement>("doctrine-event-row-6"), Is.Not.Null);
            Assert.That(scroll.Q<VisualElement>("doctrine-event-row-7"), Is.Not.Null);
            Assert.That(scroll.Q<VisualElement>("doctrine-event-row-1"), Is.Null);

            // Filter by Seat 1 (index 1, Lattice) + FactionMechanics -> SubCoreDeployed (#3) & LatticeDisconnected (#4)
            hud.SetEventFeedFilters(null, 1, DoctrineEventFilterCategory.FactionMechanics);
            yield return null;
            Assert.That(hud.Root.Q<Label>("event-feed-count").text, Is.EqualTo("2 / 9 EVENTS"));
            Assert.That(scroll.Q<VisualElement>("doctrine-event-row-3"), Is.Not.Null);
            Assert.That(scroll.Q<VisualElement>("doctrine-event-row-4"), Is.Not.Null);

            // Filter Key Milestones only across all seats -> excludes non-milestone ProductionOrdered (#8)
            hud.SetEventFeedFilters(null, null, DoctrineEventFilterCategory.All, keyMilestonesOnly: true);
            yield return null;
            Assert.That(hud.Root.Q<Label>("event-feed-count").text, Is.EqualTo("8 / 9 EVENTS"));
            Assert.That(scroll.Q<VisualElement>("doctrine-event-row-8"), Is.Null);

            // Click-to-focus camera jump on SubCoreDeployed (#3 at world XZ 50, 38)
            bool focused = hud.TryFocusDoctrineEvent(3);
            Assert.That(focused, Is.True);
            Assert.That(focusedLog.Count, Is.EqualTo(1));
            Assert.That(focusedLog[0].Event.Sequence, Is.EqualTo(3u));
            Assert.That(zoom.ZoomPercent, Is.GreaterThanOrEqualTo(0.58f - 0.001f));
            Assert.That(Vector2.Distance(new Vector2(zoom.FocusPoint.x, zoom.FocusPoint.z), new Vector2(50f, 38f)),
                Is.LessThan(10f));

            // Event without Location (#9 SeatEliminated) refuses camera jump cleanly
            Assert.That(hud.TryFocusDoctrineEvent(9), Is.False);

            // Close drawer manually, then finish match -> must auto-open ONCE onto Ledger tab with victory result
            hud.SetAnalyticsDrawerOpen(false);
            Assert.That(hud.IsAnalyticsDrawerOpen, Is.False);
            snapshot.Finished = true;
            snapshot.WinningTeam = 1;
            hud.ApplySnapshot(snapshot);
            yield return null;

            Assert.That(hud.IsAnalyticsDrawerOpen, Is.True);
            Assert.That(hud.ActiveAnalyticsTab, Is.EqualTo(AnalyticsDrawerTab.Ledger));
            var resultLabel = hud.Root.Q<Label>("drawer-match-result");
            Assert.That(resultLabel.ClassListContains("drawer-match-result--visible"), Is.True);
            Assert.That(resultLabel.ClassListContains("drawer-match-result--bravo"), Is.True);
            Assert.That(resultLabel.text, Does.Contain("TEAM BRAVO VICTORY"));

            // Closing after finish must stay closed on subsequent ApplySnapshot ticks (one-shot auto-open)
            hud.SetAnalyticsDrawerOpen(false);
            hud.ApplySnapshot(snapshot);
            yield return null;
            Assert.That(hud.IsAnalyticsDrawerOpen, Is.False);
        }

        private SpectatorHudController CreateHudAtResolution(int width, int height)
        {
            targetTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
            targetTexture.Create();

            clonedSettings = ScriptableObject.CreateInstance<PanelSettings>();
            clonedSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            clonedSettings.referenceResolution = new Vector2Int(1920, 1080);
            clonedSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            clonedSettings.match = 0f;
            clonedSettings.targetTexture = targetTexture;

            VisualTreeAsset uxml = null;
#if UNITY_EDITOR
            var savedSettings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            clonedSettings.themeStyleSheet = savedSettings != null && savedSettings.themeStyleSheet != null
                ? savedSettings.themeStyleSheet
                : AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath);
            uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(HudUxmlPath);
#endif
            Assert.That(clonedSettings.themeStyleSheet, Is.Not.Null, "SpectatorTheme.tss missing");
            Assert.That(uxml, Is.Not.Null, "SpectatorHud.uxml missing");

            hudGo = new GameObject("Test Spectator Analytics HUD");
            hudGo.SetActive(false);
            var panel = hudGo.AddComponent<PanelRenderer>();
            panel.panelSettings = clonedSettings;
            panel.visualTreeAsset = uxml;
            var controller = hudGo.AddComponent<SpectatorHudController>();
            hudGo.SetActive(true);
            return controller;
        }

        private static SpectatorTelemetrySnapshot BuildRichEightSeatSnapshot(bool finished, int winningTeam)
        {
            var snapshot = new SpectatorTelemetrySnapshot
            {
                MapPreset = MapPreset.TwinStraits,
                Seed = 42,
                Tick = 30 * 185,
                Finished = finished,
                WinningTeam = winningTeam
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
                    Eliminated = i == 3,
                    EliminationTick = i == 3 ? 30u * 120u : 0u,
                    LiveCores = i == 3 ? 0 : 1,
                    ActiveMobileUnits = i == 3 ? 0 : 18 + i,
                    Economy = new SeatEconomy
                    {
                        SeatIndex = i,
                        UsesEnergy = usesEnergy,
                        MassStorageCap = 210f,
                        MassStored = 120f,
                        MassGeneration = 10f + i,
                        MassSpent = 6f / MatchState.TickRate,
                        MassThrottle = 1f,
                        EnergyStorageCap = usesEnergy ? 720f : 0f,
                        EnergyStored = usesEnergy ? 480f : 0f,
                        EnergyGeneration = usesEnergy ? 32f : 0f,
                        EnergySpent = usesEnergy ? 20f / MatchState.TickRate : 0f,
                        MotherMassStored = usesEnergy ? 0f : 560f,
                        TotalMassGenerated = 1000 + i * 100,
                        TotalMassReclaimed = 100 + i * 20,
                        TotalEnergyGenerated = usesEnergy ? 3000 + i * 200 : 0,
                        ShieldDamageIntercepted = usesEnergy ? 200 + i * 50 : 0
                    },
                    Ledger = new SeatLedger
                    {
                        SeatIndex = i,
                        TotalDamageDealt = 1000 + i * 250,
                        MassKilled = 500 + i * 100,
                        MassLost = 250 + i * 50,
                        Land = new DomainForceCounters { Built = 6 + i, Lost = 2, Killed = 4 }
                    }
                };
            }

            // Explicit physical-truth fixtures for Seats 0, 1, 2
            snapshot.Seats[0].Economy.TotalMassGenerated = 1300;
            snapshot.Seats[0].Economy.TotalMassReclaimed = 250;
            snapshot.Seats[0].Economy.TotalMassRetoolLoss = 50;
            snapshot.Seats[0].Economy.TotalMassOverflowLoss = 25;
            snapshot.Seats[0].Economy.TotalEnergyGenerated = 6400;
            snapshot.Seats[0].Economy.ShieldDamageIntercepted = 320;
            snapshot.Seats[0].Economy.EnergyStallTicks = 60; // 2.00 s
            snapshot.Seats[0].Economy.MassStallTicks = 45;   // 1.50 s
            snapshot.Seats[0].Economy.AnyStallTicks = 90;    // 3.00 s
            snapshot.Seats[0].Ledger = new SeatLedger
            {
                SeatIndex = 0,
                TotalDamageDealt = 4250,
                MassKilled = 1400,
                MassLost = 700,
                Land = new DomainForceCounters { Built = 12, Lost = 3, Killed = 9 },
                SeaSurface = new DomainForceCounters { Built = 4, Lost = 1, Killed = 2 },
                Submerged = new DomainForceCounters { Built = 2, Lost = 0, Killed = 1 },
                Air = new DomainForceCounters { Built = 6, Lost = 2, Killed = 4 },
                Experimental = new DomainForceCounters { Built = 1, Lost = 0, Killed = 1 }
            };

            snapshot.Seats[1].Economy.ShieldDamageIntercepted = 1840;
            snapshot.Seats[1].Ledger.MassKilled = 630;
            snapshot.Seats[1].Ledger.MassLost = 0;

            snapshot.Seats[2].Economy.UsesEnergy = false;
            snapshot.Seats[2].Economy.TotalEnergyGenerated = 0;
            snapshot.Seats[2].Economy.DegenerationCount = 3;
            snapshot.Seats[2].Ledger.MassKilled = 0;
            snapshot.Seats[2].Ledger.MassLost = 0;

            for (int i = 0; i < 8; i++)
            {
                if (snapshot.Seats[i].TeamIndex == 0)
                {
                    snapshot.TeamAlpha.Seats++;
                    snapshot.TeamAlpha.LiveCores += snapshot.Seats[i].LiveCores;
                    if (snapshot.Seats[i].Eliminated) snapshot.TeamAlpha.EliminatedSeats++;
                    snapshot.TeamAlpha.MassGeneration += snapshot.Seats[i].Economy.MassGeneration;
                }
                else
                {
                    snapshot.TeamBravo.Seats++;
                    snapshot.TeamBravo.LiveCores += snapshot.Seats[i].LiveCores;
                    if (snapshot.Seats[i].Eliminated) snapshot.TeamBravo.EliminatedSeats++;
                    snapshot.TeamBravo.MassGeneration += snapshot.Seats[i].Economy.MassGeneration;
                }
            }

            return snapshot;
        }

        private static void AppendSampleDoctrineEvents(SpectatorTelemetrySnapshot snapshot)
        {
            var events = new[]
            {
                new AiDoctrineEvent
                {
                    Sequence = 1, Tick = 300, MatchTimeSeconds = 10, SeatIndex = 0, TeamIndex = 0,
                    Faction = Faction.Atlas, EventKind = AiEventKind.TierRequested, TechTier = TechTier.T2,
                    ValidFields = AiEventFields.Actor | AiEventFields.Tier
                },
                new AiDoctrineEvent
                {
                    Sequence = 2, Tick = 600, MatchTimeSeconds = 20, SeatIndex = 0, TeamIndex = 0,
                    Faction = Faction.Atlas, EventKind = AiEventKind.FactoryRetooled, FactoryModule = FactoryModuleKind.Air,
                    Position = new float2(14f, 18f), TargetCell = new int2(7, 9),
                    ValidFields = AiEventFields.Actor | AiEventFields.Module | AiEventFields.Location
                },
                new AiDoctrineEvent
                {
                    Sequence = 3, Tick = 900, MatchTimeSeconds = 30, SeatIndex = 1, TeamIndex = 0,
                    Faction = Faction.Lattice, EventKind = AiEventKind.SubCoreDeployed, UnitId = 211,
                    Position = new float2(50f, 38f), TargetCell = new int2(25, 19),
                    ValidFields = AiEventFields.Actor | AiEventFields.Product | AiEventFields.Location
                },
                new AiDoctrineEvent
                {
                    Sequence = 4, Tick = 1200, MatchTimeSeconds = 40, SeatIndex = 1, TeamIndex = 0,
                    Faction = Faction.Lattice, EventKind = AiEventKind.LatticeDisconnected,
                    Position = new float2(48f, 36f), TargetCell = new int2(24, 18),
                    ValidFields = AiEventFields.Actor | AiEventFields.Location
                },
                new AiDoctrineEvent
                {
                    Sequence = 5, Tick = 1500, MatchTimeSeconds = 50, SeatIndex = 2, TeamIndex = 0,
                    Faction = Faction.Amalgam, EventKind = AiEventKind.MotherMassFission, UnitId = 301,
                    Position = new float2(22f, 30f), TargetCell = new int2(11, 15),
                    ValidFields = AiEventFields.Actor | AiEventFields.Product | AiEventFields.Location
                },
                new AiDoctrineEvent
                {
                    Sequence = 6, Tick = 1800, MatchTimeSeconds = 60, SeatIndex = 2, TeamIndex = 0,
                    Faction = Faction.Amalgam, EventKind = AiEventKind.MotherMassDegeneration,
                    Position = new float2(24f, 30f), TargetCell = new int2(12, 15),
                    ValidFields = AiEventFields.Actor | AiEventFields.Location
                },
                new AiDoctrineEvent
                {
                    Sequence = 7, Tick = 2100, MatchTimeSeconds = 70, SeatIndex = 2, TeamIndex = 0,
                    Faction = Faction.Amalgam, EventKind = AiEventKind.ReclaimSpike,
                    Position = new float2(30f, 26f), TargetCell = new int2(15, 13),
                    ValidFields = AiEventFields.Location
                },
                new AiDoctrineEvent
                {
                    Sequence = 8, Tick = 2400, MatchTimeSeconds = 80, SeatIndex = 4, TeamIndex = 1,
                    Faction = Faction.Atlas, EventKind = AiEventKind.ProductionOrdered, UnitId = 111,
                    Position = new float2(58f, 44f), TargetCell = new int2(29, 22),
                    ValidFields = AiEventFields.Actor | AiEventFields.Product | AiEventFields.Location
                },
                new AiDoctrineEvent
                {
                    Sequence = 9, Tick = 3600, MatchTimeSeconds = 120, SeatIndex = 3, TeamIndex = 0,
                    Faction = Faction.Atlas, EventKind = AiEventKind.SeatEliminated,
                    ValidFields = 0
                }
            };

            foreach (var evt in events)
                snapshot.DoctrineEvents.Add(new DoctrineEventEntry(evt));
            var last = events[events.Length - 1];
            snapshot.HasDoctrineEvent = true;
            snapshot.LatestDoctrineSequence = last.Sequence;
            snapshot.LatestDoctrineSummary = SpectatorFormatters.FormatDoctrineSummary(last);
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

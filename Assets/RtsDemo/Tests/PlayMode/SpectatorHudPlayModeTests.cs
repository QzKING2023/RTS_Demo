using System.Collections;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
#if UNITY_EDITOR
using UnityEditor;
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
                        MassSpent = 6f,
                        MassThrottle = 1f,
                        EnergyStorageCap = usesEnergy ? 720f : 0f,
                        EnergyStored = usesEnergy ? 540f : 0f,
                        EnergyGeneration = usesEnergy ? 36f : 0f,
                        EnergySpent = usesEnergy ? 24f : 0f,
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

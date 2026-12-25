using System;
using System.Globalization;
using System.IO;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation.UI
{
    [RequireComponent(typeof(PanelRenderer))]
    public sealed class SpectatorHudController : MonoBehaviour
    {
        private const int WingSlots = 4;
        private const int TotalSeats = MatchLaunchConfig.SeatCount;
        private const float StallPulseHz = 0.9f;

        [SerializeField] private SpectatorBootstrap bootstrap;

        private PanelRenderer panelRenderer;
        private int uiVersion;
        private bool callbackRegistered;

        private readonly SpectatorTelemetryCollector telemetryCollector = new();
        private readonly SpectatorTelemetrySnapshot snapshot = new();
        private readonly TeamTelemetryView teamView = new();
        private SpectatorTelemetrySnapshot complete;
        private int displayedTeam = -1;
        private uint? focusedEvent;
        private Vector2 eventFocus;
        private readonly SeatCardRefs[] alphaCards = new SeatCardRefs[WingSlots];
        private readonly SeatCardRefs[] bravoCards = new SeatCardRefs[WingSlots];
        private readonly SeatRowRefs[] modalRows = new SeatRowRefs[TotalSeats];

        private MatchLaunchConfig activeConfig, draftConfig;
        private SpectatorPlaybackState activePlayback;
        // UI Toolkit retains text meshes across panel destruction. Share these
        // three atlases for the play session so cached materials stay alive.
        private static Font osRegularFont, osSymbolFont, osMonoFont;
        private static FontAsset regularFontAsset, symbolFontAsset, monoFontAsset;
        private bool pulseDimmed;
        private SpectatorTelemetrySnapshot displayed;
        private object displayedMatchToken;
        private uint displayedTick;
        private bool displayedFinished;

        // Top-left observer & meta
        private Label metaMapLabel;
        private Label metaSeedLabel;
        private Button intelAllBtn;
        private Button intelAlphaBtn;
        private Button intelBravoBtn;

        // Top-center tug-of-war header
        private Label alphaCoresLabel;
        private Label alphaUnitsLabel;
        private Label alphaMassNetLabel;
        private Label bravoCoresLabel;
        private Label bravoUnitsLabel;
        private Label bravoMassNetLabel;
        private Label clockLabel;
        private Button speed05Btn;
        private Button speed1Btn;
        private Button speed2Btn;
        private Button speed4Btn;
        private Button pauseBtn;
        private Button matchmakerBtn;
        private Button analyticsBtn;
        private VisualElement tugAlphaFill;

        // Top-right performance telemetry capsule
        private VisualElement perfCapsule;
        private Label diagnostics;
        private bool diagnosticsOpen;
        private SpectatorDiagnostics liveDiagnostics;

        private bool benchmark;

        private Label perfFrameCaption;
        private Label perfFrameMsLabel;
        private Label perfEcsMsLabel;
        private Label perfUnitsLabel;
        private Label perfProjPeakLabel;

        // Wings
        private VisualElement leftWing;
        private VisualElement rightWing;

        // Victory banner
        private VisualElement victoryBanner;
        private Label victoryTitle;
        private Label victorySettings, victoryAlpha, victoryBravo;
        private Button victoryRematchBtn;
        private Button victoryConfigBtn;

        // Bottom analytics pill & drawer host (Issue #13/#14 seam)
        private VisualElement analyticsDrawerHost;
        private AnalyticsDrawerView analyticsDrawerView;
        private Label doctrineFeedLabel;
        private Button analyticsPillBtn;
        private Button nearView, tacticalView, mapView;
        private StrategicZoomController cameraControl;
        private VisualElement selection, heightLayer;
        private Label followMode, details;

        // Match orchestrator modal
        private VisualElement modalBackdrop;
        private Button modalCloseBtn;
        private Button[] scaleButtons;
        private Button[] mapButtons;
        private TextField seedField;
        private Button seedRandomBtn;
        private VisualElement seatConfigGrid;
        private VisualElement batchRunnerSlot;
        private BatchRunnerView batchRunnerView;
        private Label modalValidationLabel;
        private Button modalBalanceBtn;
        private Button modalLaunchBtn;

        public VisualElement Root { get; private set; }
        public VisualElement AnalyticsDrawerHost => analyticsDrawerHost;
        public VisualElement AnalyticsChartsSlot => analyticsDrawerView?.ChartsSlot;
        public AnalyticsChartsView AnalyticsChartsView => analyticsDrawerView?.ChartsView;
        public VisualElement BatchRunnerSlot => batchRunnerSlot;
        public BatchMatchRunner BatchRunner { get; private set; }
        public BatchMatchLedger BatchLedger { get; private set; }
        internal string BatchLedgerPath { get; private set; }
        public SpectatorTelemetrySnapshot LatestSnapshot => displayed ?? snapshot;
        public SpectatorAnalyticsState AnalyticsState => displayedTeam < 0 ? telemetryCollector.Analytics : teamView.Analytics;
        public TelemetryTimeSeriesBuffer TimeSeries => LatestSnapshot.TimeSeries;
        public AnalyticsDrawerTab ActiveAnalyticsTab => analyticsDrawerView?.ActiveTab ?? AnalyticsDrawerTab.Ledger;
        public TelemetryChartGroup ActiveChartGroup => analyticsDrawerView?.ActiveChartGroup ?? TelemetryChartGroup.MassAndReclaim;
        public TelemetrySeriesViewMode ActiveChartViewMode => analyticsDrawerView?.ActiveChartViewMode ?? TelemetrySeriesViewMode.TeamAggregate;
        public TelemetryDomainFilter ActiveChartDomainFilter => analyticsDrawerView?.ActiveChartDomainFilter ?? TelemetryDomainFilter.All;
        public TelemetryChartSubMetric ActiveChartSubMetric => analyticsDrawerView?.ActiveChartSubMetric ?? TelemetryChartSubMetric.Primary;
        public uint? HighlightedDoctrineEventSequence => analyticsDrawerView?.HighlightedEventSequence;
        public bool IsMatchmakerOpen => activePlayback?.MatchmakerOpen ?? false;
        public bool IsAnalyticsDrawerOpen => activePlayback?.AnalyticsDrawerOpen ?? false;
        public event Action<bool> AnalyticsDrawerToggled;
        public event Action<AnalyticsDrawerTab> AnalyticsTabChanged;
        public event Action<DoctrineEventEntry> DoctrineEventFocused;
        public event Action<MatchLaunchConfig> MatchLaunchRequested;

        public string ShowBenchmarkDiagnostics(BenchmarkReportData report, double elapsed, bool final)
        {
            if (!report.DiagnosticsEnabled || activePlayback.ObserverTeamIndex >= 0) return null;
            diagnosticsOpen = true;
            diagnostics.style.display = DisplayStyle.Flex;
            return diagnostics.text = SpectatorDiagnostics.Format(report, elapsed, final ? "WINDOW END" : "MEASURING");
        }

        public void ToggleDiagnostics()
        {
            if (!benchmark && diagnostics != null && !IsMatchmakerOpen && activePlayback.ObserverTeamIndex < 0 &&
                BatchRunner?.Status != BatchRunStatus.Running)
                SetDiagnostics(!diagnosticsOpen);
        }

        private void SetDiagnostics(bool open)
        {
            liveDiagnostics?.Dispose();
            liveDiagnostics = null;
            if (open && bootstrap != null && bootstrap.ActiveMatch != Entity.Null)
                liveDiagnostics = new SpectatorDiagnostics(bootstrap);
            diagnosticsOpen = open;
            diagnostics.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            diagnostics.text = open ? "F3   DIAGNOSTICS   |   Waiting for samples" : "";
        }

        public void SetBootstrap(SpectatorBootstrap target)
        {
            if (bootstrap == target) return;
            if (diagnosticsOpen) SetDiagnostics(false);
            if (bootstrap != null)
                bootstrap.MatchStarted -= OnBootstrapMatchStarted;
            bootstrap = target;
            if (bootstrap != null && isActiveAndEnabled)
            {
                bootstrap.MatchStarted += OnBootstrapMatchStarted;
                activePlayback = bootstrap.PlaybackState;
                SyncFromBootstrap();
            }
        }

        private void Awake()
        {
            panelRenderer = GetComponent<PanelRenderer>();
            activePlayback = bootstrap != null ? bootstrap.PlaybackState : new SpectatorPlaybackState();
            benchmark = Array.IndexOf(Environment.GetCommandLineArgs(), "-benchmark4v4") >= 0;
            draftConfig = MatchLaunchConfig.CreateAtlasMatch(4, 42);
        }

        private void OnEnable()
        {
            if (panelRenderer == null)
                panelRenderer = GetComponent<PanelRenderer>();
            if (!callbackRegistered && panelRenderer != null)
            {
                panelRenderer.RegisterUIReloadCallback(OnUIReload);
                callbackRegistered = true;
            }
            if (bootstrap != null)
            {
                bootstrap.MatchStarted -= OnBootstrapMatchStarted;
                bootstrap.MatchStarted += OnBootstrapMatchStarted;
                activePlayback = bootstrap.PlaybackState;
                SyncFromBootstrap();
            }
        }

        private void OnDisable()
        {
            if (diagnosticsOpen) SetDiagnostics(false);
            CancelBatch();
            if (bootstrap != null)
                bootstrap.MatchStarted -= OnBootstrapMatchStarted;
            SetCameraInputBlocked(false);
        }

        private void OnDestroy()
        {
            if (diagnosticsOpen) SetDiagnostics(false);
            telemetryCollector.ResetMatchTelemetry();
            if (callbackRegistered && panelRenderer != null)
            {
                panelRenderer.UnregisterUIReloadCallback(OnUIReload);
                callbackRegistered = false;
            }
        }

        private void Update()
        {
            if (diagnosticsOpen && (activePlayback.ObserverTeamIndex >= 0 ||
                (liveDiagnostics != null && (bootstrap == null || bootstrap.ActiveMatch == Entity.Null))))
                SetDiagnostics(false);
            if (!benchmarkInputLocked && Root != null && Application.isPlaying && Keyboard.current?.f3Key.wasPressedThisFrame == true)
                ToggleDiagnostics();
            if (liveDiagnostics != null && liveDiagnostics.Refresh(activePlayback) is string text)
                diagnostics.text = text;
            using var stageScope = StageDiagnostics.Measure(Stage.Presentation);
            if (BatchRunner?.Status == BatchRunStatus.Running)
            {
                double deadline = Time.realtimeSinceStartupAsDouble + 0.008;
                int completed = BatchRunner.Completed;
                do BatchRunner.Advance(8);
                while (BatchRunner.Status == BatchRunStatus.Running && BatchRunner.Completed == completed &&
                    Time.realtimeSinceStartupAsDouble < deadline);
                batchRunnerView?.Refresh();
            }
            if (Root == null) return;

            if (!benchmarkInputLocked && Application.isPlaying)
            {
                var keyboard = Keyboard.current;
                if (keyboard != null && keyboard.tabKey.wasPressedThisFrame)
                    ToggleAnalyticsDrawer();
                if (keyboard != null && !IsMatchmakerOpen)
                {
                    if (bootstrap != null && bootstrap.ActiveMatch != Entity.Null &&
                        MapPresetSpec.UsesCompetitiveEnvironment(bootstrap.CurrentConfig?.MapPreset))
                    {
                        CanalQuality? quality = keyboard.f5Key.wasPressedThisFrame ? CanalQuality.Performance :
                            keyboard.f6Key.wasPressedThisFrame ? CanalQuality.Balanced :
                            keyboard.f7Key.wasPressedThisFrame ? CanalQuality.High :
                            keyboard.f8Key.wasPressedThisFrame ? CanalQuality.Showcase : null;
                        if (quality.HasValue)
                            bootstrap.ActiveWorld.GetExistingSystemManaged<ProjectileVisualSystem>()?.Budget?.Select(quality.Value);
                    }
                    if (keyboard.hKey.wasPressedThisFrame) ToggleCleanView();
                    if (keyboard.gKey.wasPressedThisFrame) ToggleCommonColor();
                    if (keyboard.vKey.wasPressedThisFrame)
                    {
                        activePlayback.Display.HideHeight = !activePlayback.Display.HideHeight;
                        bootstrap?.ApplyDisplay();
                    }
                    if (activePlayback.CleanView)
                    {
                        if (keyboard.spaceKey.wasPressedThisFrame) TogglePause();
                        if (keyboard.leftBracketKey.wasPressedThisFrame) SetPlaybackSpeed(Mathf.Max(.5f, activePlayback.Speed / 2));
                        if (keyboard.rightBracketKey.wasPressedThisFrame) SetPlaybackSpeed(Mathf.Min(4, activePlayback.Speed * 2));
                        if (keyboard.oKey.wasPressedThisFrame) SetObserverTeam(activePlayback.ObserverTeamIndex == 1 ? -1 : activePlayback.ObserverTeamIndex + 1);
                    }
                }
            }

            UpdateStallPulse(Time.unscaledTime);
            if (cameraControl != null)
            {
                ToggleClass(nearView, "hud-btn--active", cameraControl.CurrentView == SpectatorView.Near);
                ToggleClass(tacticalView, "hud-btn--active", cameraControl.CurrentView == SpectatorView.Tactical);
                ToggleClass(mapView, "hud-btn--active", cameraControl.CurrentView == SpectatorView.FullMap);
            }

            if (bootstrap != null && Application.isPlaying && bootstrap.ActiveWorld != null &&
                bootstrap.ActiveWorld.IsCreated)
            {
                telemetryCollector.Sample(bootstrap.ActiveWorld.EntityManager, bootstrap.ActiveMatch,
                    activeConfig, snapshot);
                ApplySnapshot(snapshot);
            }
        }

        private void LateUpdate()
        {
            if (selection == null) return;
            UpdateCounts();
            heightLayer.MarkDirtyRepaint();
            if (cameraControl == null || activePlayback.CleanView ||
                !cameraControl.TryGetMarker(out var pixel, out float radius))
            {
                selection.style.display = DisplayStyle.None;
                details.style.display = DisplayStyle.None;
                details.text = string.Empty;
                return;
            }
            details.style.display = DisplayStyle.Flex;
            details.text = cameraControl.SelectionDetails;
            bool following = cameraControl.FollowedUnit != Entity.Null;
            followMode.style.display = following ? DisplayStyle.Flex : DisplayStyle.None;
            followMode.text = cameraControl.IsChasing ? "F  CHASE" : "F  FREE";
            if (selection.ClassListContains("following") != following)
            {
                selection.EnableInClassList("following", following);
                selection.MarkDirtyRepaint();
            }
            float scale = Root.contentRect.width / cameraControl.OutputWidth;
            selection.style.left = (pixel.x - radius) * scale;
            selection.style.top = (pixel.y - radius) * scale;
            selection.style.width = selection.style.height = 2 * radius * scale;
            selection.style.display = DisplayStyle.Flex;
        }

        private void UpdateCounts()
        {
            var groups = cameraControl == null || activePlayback.CleanView ? null : cameraControl.Groups;
            int count = groups?.Count ?? 0;
            while (heightLayer.childCount > count)
                heightLayer.RemoveAt(heightLayer.childCount - 1);
            if (count == 0) return;
            float scale = Root.contentRect.width / cameraControl.OutputWidth;
            for (int i = 0; i < count; i++)
            {
                if (i == heightLayer.childCount)
                {
                    var label = new Label { pickingMode = PickingMode.Ignore };
                    label.AddToClassList("symbol-count");
                    label.AddToClassList("tabular-num");
                    if (monoFontAsset != null)
                        label.style.unityFontDefinition = FontDefinition.FromSDFFont(monoFontAsset);
                    heightLayer.Add(label);
                }
                var marker = (Label)heightLayer[i];
                var rect = groups[i].Badge;
                marker.text = groups[i].Members.Count.ToString(CultureInfo.InvariantCulture);
                marker.style.fontSize = 16 * scale;
                marker.style.left = rect.xMin * scale;
                marker.style.top = Root.contentRect.height - rect.yMax * scale;
                marker.style.width = rect.width * scale;
                marker.style.height = rect.height * scale;
            }
        }

        private void DrawHeight(MeshGenerationContext context)
        {
            // 首次重绘可能早于相机初始化。没有分组时仍可能有单个单位的高度标记。
            if (cameraControl == null || (cameraControl.Groups.Count == 0 && cameraControl.Projections.Count == 0)
                || activePlayback.CleanView) return;
            float scale = Root.contentRect.width / cameraControl.OutputWidth;
            Vector2 Panel(Vector2 p) => new(p.x * scale, Root.contentRect.height - p.y * scale);
            var pen = context.painter2D;
            foreach (var group in cameraControl.Groups)
            {
                if (group.Badge.Contains(group.Anchor)) continue;
                pen.BeginPath();
                pen.MoveTo(Panel(group.Badge.center));
                pen.LineTo(Panel(group.Anchor));
                pen.lineWidth = 1.5f * scale;
                pen.strokeColor = Palette.GetColor(PaletteToken.EnergyAccent);
                pen.Stroke();
            }
            foreach (var pair in cameraControl.Projections)
            {
                var item = pair.Value;
                if (item.DisplayCenter != item.Anchor)
                {
                    var direction = (item.DisplayCenter - item.Anchor).normalized;
                    pen.BeginPath();
                    pen.MoveTo(Panel(item.DisplayCenter - direction * 12));
                    pen.LineTo(Panel(item.Anchor));
                    pen.lineWidth = 1.5f * scale;
                    Color ink = Palette.GetColor(PaletteToken.UiTextPrimary);
                    if (item.Expanded && pair.Key != cameraControl.SelectedUnit) ink.a *= .45f;
                    pen.strokeColor = ink;
                    pen.Stroke();
                }
                var mark = item.SideMark;
                if (mark.width == 0) continue;
                if (item.GuideEnd is Vector2 foot)
                {
                    pen.BeginPath();
                    pen.MoveTo(Panel(item.Anchor));
                    pen.LineTo(Panel(foot));
                    pen.MoveTo(Panel(foot - Vector2.right * 4));
                    pen.LineTo(Panel(foot + Vector2.right * 4));
                    pen.lineWidth = 1.4f * scale;
                    pen.strokeColor = Palette.GetColor(PaletteToken.UiTextPrimary);
                    pen.Stroke();
                }
                bool down = item.Band is HeightBand.Shallow or HeightBand.Deep;
                for (int i = 0; i < 2; i++)
                {
                    pen.BeginPath();
                    for (float y = mark.yMin + 2; y < mark.yMax - 4; y += 6)
                    {
                        float edge = down ? y + 4 : y;
                        pen.MoveTo(Panel(new Vector2(mark.xMin + 2, edge)));
                        pen.LineTo(Panel(new Vector2(mark.center.x, down ? y : y + 4)));
                        pen.LineTo(Panel(new Vector2(mark.xMax - 2, edge)));
                    }
                    pen.lineWidth = (i == 0 ? 4 : 2) * scale;
                    pen.strokeColor = Palette.GetColor(i == 0 ? PaletteToken.TacticalIconBorder : PaletteToken.UiTextPrimary);
                    pen.Stroke();
                }
            }
        }

        private static void DrawSelection(MeshGenerationContext context)
        {
            var painter = context.painter2D;
            float size = context.visualElement.contentRect.width;
            float line = Mathf.Clamp(size * .04f, 2, 5);
            bool following = context.visualElement.ClassListContains("following");
            painter.BeginPath();
            for (int i = 0; i < 4; i++)
            {
                float x = i % 2 == 0 ? 1 : -1, y = i < 2 ? 1 : -1;
                var corner = new Vector2(x > 0 ? line : size - line, y > 0 ? line : size - line);
                painter.MoveTo(corner + Vector2.right * (x * size * .2f));
                painter.LineTo(corner);
                painter.LineTo(corner + Vector2.up * (y * size * .2f));
                if (!following) continue;
                // Four inward chevrons remain distinct from plain corners in common-color mode.
                var axis = i < 2 ? Vector2.right * x : Vector2.up * x;
                var edge = Vector2.one * (size * .5f) + axis * (size * .5f - line);
                var tangent = Vector2.Perpendicular(axis) * (line * 2);
                painter.MoveTo(edge - tangent);
                painter.LineTo(edge - axis * (line * 2));
                painter.LineTo(edge + tangent);
            }
            painter.lineWidth = 2 * line;
            painter.strokeColor = Palette.GetColor(PaletteToken.UnitInkOutline);
            painter.Stroke();
            painter.lineWidth = line;
            painter.strokeColor = Palette.GetColor(following ? PaletteToken.EnergyAccent : PaletteToken.UiTextPrimary);
            painter.Stroke();
        }

        private void OnUIReload(PanelRenderer renderer, VisualElement rootElement, int version)
        {
            if (rootElement == null || version == uiVersion) return;
            displayed = null;
            uiVersion = version;
            if (diagnosticsOpen) SetDiagnostics(false);
            Root = rootElement;
            selection = new VisualElement { name = "selection-brackets", pickingMode = PickingMode.Ignore };
            selection.style.position = Position.Absolute;
            selection.style.display = DisplayStyle.None;
            selection.generateVisualContent += DrawSelection;
            followMode = new Label { name = "follow-mode", pickingMode = PickingMode.Ignore };
            selection.Add(followMode);
            details = new Label { name = "selection-details", pickingMode = PickingMode.Ignore };
            Root.Insert(0, details);
            Root.Insert(0, selection);
            heightLayer = new VisualElement { name = "height-guides", pickingMode = PickingMode.Ignore };
            heightLayer.StretchToParentSize();
            heightLayer.generateVisualContent += DrawHeight;
            Root.Insert(0, heightLayer);
            diagnostics = rootElement.Q<Label>("developer-diagnostics");

            QueryElements(rootElement);
            BuildWingCards();
            BuildModalSeatRows();
            batchRunnerView = BatchRunnerSlot == null ? null : new BatchRunnerView(this, BatchRunnerSlot);
            rootElement.style.unityTextGenerator = TextGeneratorType.Standard;
            EnsureHudFonts();
            if (regularFontAsset != null)
                rootElement.style.unityFontDefinition = FontDefinition.FromSDFFont(regularFontAsset);
            BuildAnalyticsDrawer();
            ApplyMonospaceFont(rootElement);
            WireControls();

            ApplyPlaybackState(activePlayback);
            RefreshModalFromDraft();
            if (bootstrap != null && bootstrap.ActiveMatch != Entity.Null)
                SyncFromBootstrap();
            else
                ApplySnapshot(snapshot);
        }

        private void QueryElements(VisualElement root)
        {
            metaMapLabel = root.Q<Label>("meta-map-label");
            metaSeedLabel = root.Q<Label>("meta-seed-label");
            intelAllBtn = root.Q<Button>("intel-all-btn");
            intelAlphaBtn = root.Q<Button>("intel-alpha-btn");
            intelBravoBtn = root.Q<Button>("intel-bravo-btn");

            alphaCoresLabel = root.Q<Label>("alpha-cores");
            alphaUnitsLabel = root.Q<Label>("alpha-units");
            alphaMassNetLabel = root.Q<Label>("alpha-mass-net");
            bravoCoresLabel = root.Q<Label>("bravo-cores");
            bravoUnitsLabel = root.Q<Label>("bravo-units");
            bravoMassNetLabel = root.Q<Label>("bravo-mass-net");
            clockLabel = root.Q<Label>("match-clock");
            speed05Btn = root.Q<Button>("speed-05-btn");
            speed1Btn = root.Q<Button>("speed-1-btn");
            speed2Btn = root.Q<Button>("speed-2-btn");
            speed4Btn = root.Q<Button>("speed-4-btn");
            pauseBtn = root.Q<Button>("pause-btn");
            matchmakerBtn = root.Q<Button>("matchmaker-btn");
            analyticsBtn = root.Q<Button>("analytics-btn");
            tugAlphaFill = root.Q<VisualElement>("tug-bar-alpha");

            perfCapsule = root.Q<VisualElement>("perf-capsule");
            perfFrameCaption = root.Q<Label>("perf-frame-caption");
            perfFrameMsLabel = root.Q<Label>("perf-frame-ms");
            perfEcsMsLabel = root.Q<Label>("perf-ecs-ms");
            perfUnitsLabel = root.Q<Label>("perf-units");
            perfProjPeakLabel = root.Q<Label>("perf-proj-peak");

            leftWing = root.Q<VisualElement>("left-wing");
            rightWing = root.Q<VisualElement>("right-wing");

            victoryBanner = root.Q<VisualElement>("victory-banner");
            victoryTitle = root.Q<Label>("victory-title");
            victorySettings = root.Q<Label>("victory-settings");
            victoryAlpha = root.Q<Label>("victory-alpha");
            victoryBravo = root.Q<Label>("victory-bravo");
            victoryRematchBtn = root.Q<Button>("victory-rematch-btn");
            victoryConfigBtn = root.Q<Button>("victory-config-btn");

            analyticsDrawerHost = root.Q<VisualElement>("analytics-drawer-host");
            doctrineFeedLabel = root.Q<Label>("doctrine-feed-label");
            analyticsPillBtn = root.Q<Button>("analytics-pill-btn");

            modalBackdrop = root.Q<VisualElement>("matchmaker-backdrop");
            modalCloseBtn = root.Q<Button>("modal-close-btn");
            scaleButtons = new[]
            {
                root.Q<Button>("scale-1v1-btn"),
                root.Q<Button>("scale-2v2-btn"),
                root.Q<Button>("scale-3v3-btn"),
                root.Q<Button>("scale-4v4-btn")
            };
            mapButtons = new[]
            {
                root.Q<Button>("map-twinstraits-btn"),
                root.Q<Button>("map-splitbasin-btn"),
                root.Q<Button>("map-highcliffs-btn"),
                root.Q<Button>("map-canisfjord-btn"),
                root.Q<Button>("map-isiscaldera-btn"),
                root.Q<Button>("map-crossfirecanal-btn"),
                root.Q<Button>("map-setonsisthmus-btn")
            };
            seedField = root.Q<TextField>("seed-field");
            seedRandomBtn = root.Q<Button>("seed-random-btn");
            seatConfigGrid = root.Q<VisualElement>("seat-config-grid");
            batchRunnerSlot = root.Q<VisualElement>("batch-runner-slot");
            modalValidationLabel = root.Q<Label>("modal-validation");
            modalBalanceBtn = root.Q<Button>("modal-balance-btn");
            modalLaunchBtn = root.Q<Button>("modal-launch-btn");
        }

        private void BuildWingCards()
        {
            if (leftWing != null)
            {
                leftWing.Clear();
                for (int i = 0; i < WingSlots; i++)
                {
                    alphaCards[i] = CreateSeatCard($"seat-card-alpha-{i}", i);
                    leftWing.Add(alphaCards[i].Root);
                }
            }
            if (rightWing != null)
            {
                rightWing.Clear();
                for (int i = 0; i < WingSlots; i++)
                {
                    bravoCards[i] = CreateSeatCard($"seat-card-bravo-{i}", WingSlots + i);
                    rightWing.Add(bravoCards[i].Root);
                }
            }
        }

        private static SeatCardRefs CreateSeatCard(string cardName, int defaultSeatIndex)
        {
            var card = new VisualElement { name = cardName };
            card.AddToClassList("panel-surface");
            card.AddToClassList("seat-card");

            var colorBar = new VisualElement { name = $"{cardName}-bar", pickingMode = PickingMode.Ignore };
            colorBar.AddToClassList("seat-color-bar");
            colorBar.AddToClassList($"seat-color-{defaultSeatIndex}");
            card.Add(colorBar);

            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.AddToClassList("seat-body");
            card.Add(body);

            var header = new VisualElement { pickingMode = PickingMode.Ignore };
            header.AddToClassList("seat-header");
            body.Add(header);

            var identity = new VisualElement { pickingMode = PickingMode.Ignore };
            identity.AddToClassList("seat-identity");
            header.Add(identity);

            var badge = new FactionBadgeElement { name = $"{cardName}-faction-badge" };
            badge.AddToClassList("faction-badge");
            identity.Add(badge);

            var title = new Label($"S{defaultSeatIndex + 1} · ATLAS") { name = $"{cardName}-title" };
            title.AddToClassList("seat-title");
            identity.Add(title);

            var badges = new VisualElement { pickingMode = PickingMode.Ignore };
            badges.AddToClassList("seat-badges");
            header.Add(badges);

            var anomalyPill = new Label("") { name = $"{cardName}-anomaly" };
            anomalyPill.AddToClassList("anomaly-pill");
            badges.Add(anomalyPill);

            var tierPill = new Label("T1") { name = $"{cardName}-tier" };
            tierPill.AddToClassList("tier-pill");
            tierPill.AddToClassList("tabular-num");
            badges.Add(tierPill);

            // Row 1: Mass
            var massRow = CreateResourceRow($"{cardName}-mass", "M", "resource-fill--mass",
                out var massTag, out var massFill, out var massReadout);
            body.Add(massRow);

            // Row 2: Energy (Atlas/Lattice) or Mother-Mass Biomass (Amalgam)
            var secondaryRow = CreateResourceRow($"{cardName}-secondary", "E", "resource-fill--energy",
                out var secondaryTag, out var secondaryFill, out var secondaryReadout);
            body.Add(secondaryRow);

            var statusLine = new Label("Active") { name = $"{cardName}-status" };
            statusLine.AddToClassList("seat-status-line");
            statusLine.AddToClassList("tabular-num");
            body.Add(statusLine);

            return new SeatCardRefs
            {
                Root = card,
                ColorBar = colorBar,
                FactionBadge = badge,
                TitleLabel = title,
                TierPill = tierPill,
                AnomalyPill = anomalyPill,
                MassTag = massTag,
                MassFill = massFill,
                MassReadout = massReadout,
                SecondaryTag = secondaryTag,
                SecondaryFill = secondaryFill,
                SecondaryReadout = secondaryReadout,
                StatusLabel = statusLine,
                BoundSeatIndex = -1
            };
        }

        private static VisualElement CreateResourceRow(string prefix, string tagText, string fillClass,
            out Label tagLabel, out VisualElement fill, out Label readoutLabel)
        {
            var row = new VisualElement { name = $"{prefix}-row", pickingMode = PickingMode.Ignore };
            row.AddToClassList("resource-row");

            tagLabel = new Label(tagText) { name = $"{prefix}-tag" };
            tagLabel.AddToClassList("resource-tag");
            row.Add(tagLabel);

            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("resource-track");
            fill = new VisualElement { name = $"{prefix}-fill", pickingMode = PickingMode.Ignore };
            fill.AddToClassList("resource-fill");
            fill.AddToClassList(fillClass);
            track.Add(fill);
            row.Add(track);

            readoutLabel = new Label("0 · 0.0/s") { name = $"{prefix}-readout" };
            readoutLabel.AddToClassList("resource-readout");
            readoutLabel.AddToClassList("tabular-num");
            row.Add(readoutLabel);
            return row;
        }

        private void BuildModalSeatRows()
        {
            if (seatConfigGrid == null) return;
            seatConfigGrid.Clear();
            for (int i = 0; i < TotalSeats; i++)
            {
                int seatIdx = i;
                var row = new VisualElement { name = $"seat-config-row-{i}" };
                row.AddToClassList("seat-config-row");

                var leftGroup = new VisualElement();
                leftGroup.AddToClassList("modal-group");
                var swatch = new VisualElement();
                swatch.AddToClassList("seat-config-swatch");
                swatch.AddToClassList($"seat-color-{i}");
                leftGroup.Add(swatch);

                var badge = new FactionBadgeElement { name = $"seat-config-badge-{i}" };
                badge.AddToClassList("faction-badge");
                leftGroup.Add(badge);

                var nameLabel = new Label($"SEAT {i + 1}");
                nameLabel.AddToClassList("seat-config-name");
                leftGroup.Add(nameLabel);
                row.Add(leftGroup);

                var factionGroup = new VisualElement();
                factionGroup.AddToClassList("seat-config-factions");
                var atlasBtn = CreateModalButton($"seat-{i}-atlas-btn", "ATLAS", () => SetDraftSeatFaction(seatIdx, Faction.Atlas));
                var latticeBtn = CreateModalButton($"seat-{i}-lattice-btn", "LATTICE", () => SetDraftSeatFaction(seatIdx, Faction.Lattice));
                var amalgamBtn = CreateModalButton($"seat-{i}-amalgam-btn", "AMALGAM", () => SetDraftSeatFaction(seatIdx, Faction.Amalgam));
                factionGroup.Add(atlasBtn);
                factionGroup.Add(latticeBtn);
                factionGroup.Add(amalgamBtn);
                row.Add(factionGroup);

                var teamGroup = new VisualElement();
                teamGroup.AddToClassList("seat-config-team");
                var alphaBtn = CreateModalButton($"seat-{i}-alpha-btn", "TEAM ALPHA", () => SetDraftSeatTeam(seatIdx, 0));
                var bravoBtn = CreateModalButton($"seat-{i}-bravo-btn", "TEAM BRAVO", () => SetDraftSeatTeam(seatIdx, 1));
                teamGroup.Add(alphaBtn);
                teamGroup.Add(bravoBtn);
                row.Add(teamGroup);

                seatConfigGrid.Add(row);
                modalRows[i] = new SeatRowRefs
                {
                    Row = row,
                    Badge = badge,
                    AtlasBtn = atlasBtn,
                    LatticeBtn = latticeBtn,
                    AmalgamBtn = amalgamBtn,
                    AlphaBtn = alphaBtn,
                    BravoBtn = bravoBtn
                };
            }
        }

        private static Button CreateModalButton(string buttonName, string text, Action onClick)
        {
            var btn = new Button(onClick) { name = buttonName, text = text };
            btn.AddToClassList("hud-btn");
            return btn;
        }

        private void BuildAnalyticsDrawer()
        {
            FontDefinition? fontDef = monoFontAsset != null
                ? FontDefinition.FromSDFFont(monoFontAsset)
                : (FontDefinition?)null;
            analyticsDrawerView = new AnalyticsDrawerView(analyticsDrawerHost, AnalyticsState, fontDef);
            analyticsDrawerView.CloseRequested += () => SetAnalyticsDrawerOpen(false);
            analyticsDrawerView.TabChanged += tab => AnalyticsTabChanged?.Invoke(tab);
            analyticsDrawerView.EventFocusRequested += OnDoctrineEventFocusRequested;
            analyticsDrawerView.MilestonePinActivated += OnChartMilestonePinActivated;
        }

        private void WireControls()
        {
            if (intelAllBtn != null) intelAllBtn.clicked += () => SetObserverTeam(-1);
            if (intelAlphaBtn != null) intelAlphaBtn.clicked += () => SetObserverTeam(0);
            if (intelBravoBtn != null) intelBravoBtn.clicked += () => SetObserverTeam(1);

            if (speed05Btn != null) speed05Btn.clicked += () => SetPlaybackSpeed(0.5f);
            if (speed1Btn != null) speed1Btn.clicked += () => SetPlaybackSpeed(1f);
            if (speed2Btn != null) speed2Btn.clicked += () => SetPlaybackSpeed(2f);
            if (speed4Btn != null) speed4Btn.clicked += () => SetPlaybackSpeed(4f);
            if (pauseBtn != null) pauseBtn.clicked += TogglePause;

            if (matchmakerBtn != null) matchmakerBtn.clicked += ToggleMatchmaker;
            if (analyticsBtn != null) analyticsBtn.clicked += ToggleAnalyticsDrawer;
            if (analyticsPillBtn != null) analyticsPillBtn.clicked += ToggleAnalyticsDrawer;
            nearView = BindViewButton("view-near-btn", SpectatorView.Near);
            tacticalView = BindViewButton("view-tactical-btn", SpectatorView.Tactical);
            mapView = BindViewButton("view-map-btn", SpectatorView.FullMap);

            if (victoryRematchBtn != null) victoryRematchBtn.clicked += LaunchRematch;
            if (victoryConfigBtn != null) victoryConfigBtn.clicked += OpenMatchmaker;

            if (modalCloseBtn != null) modalCloseBtn.clicked += CloseMatchmaker;
            if (scaleButtons != null)
            {
                for (int i = 0; i < scaleButtons.Length; i++)
                {
                    int seatsPerTeam = i + 1;
                    if (scaleButtons[i] != null)
                        scaleButtons[i].clicked += () => SetDraftSeatsPerTeam(seatsPerTeam);
                }
            }
            if (mapButtons != null)
            {
                for (int i = 0; i < mapButtons.Length; i++)
                {
                    var preset = (MapPreset)i;
                    if (mapButtons[i] != null)
                        mapButtons[i].clicked += () => SetDraftMapPreset(preset);
                }
            }
            if (seedField != null)
            {
                seedField.RegisterValueChangedCallback(evt =>
                {
                    if (uint.TryParse(evt.newValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint parsed))
                        draftConfig.Seed = parsed;
                    RefreshModalValidation();
                });
            }
            if (seedRandomBtn != null)
            {
                seedRandomBtn.clicked += () =>
                {
                    uint next = (uint)System.Environment.TickCount ^ (draftConfig.Seed * 1664525u + 1013904223u);
                    if (next == 0) next = 1;
                    draftConfig.Seed = next;
                    RefreshModalFromDraft();
                };
            }
            if (modalBalanceBtn != null)
            {
                modalBalanceBtn.clicked += () =>
                {
                    draftConfig.AutoBalanceTeams();
                    RefreshModalFromDraft();
                };
            }
            if (modalLaunchBtn != null) modalLaunchBtn.clicked += () => LaunchDraftMatch();
        }

        private static void EnsureHudFonts()
        {
            if (regularFontAsset != null) return;
            // Populate both atlases before layout, including later drawer and victory strings.
            const string symbols = "⌖⏸▶◆⚙✕";
            const string text = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~·×—↓∞▲▼";
            symbolFontAsset = CreateHudFont(new[] { "Segoe UI Symbol" }, symbols, out osSymbolFont);
            regularFontAsset = CreateHudFont(new[] { "Arial", "Liberation Sans" }, text, out osRegularFont);
            monoFontAsset = CreateHudFont(new[] { "Consolas", "Cascadia Mono", "Courier New" }, text, out osMonoFont);
            if (symbolFontAsset == null) return;
            foreach (var face in new[] { regularFontAsset, monoFontAsset })
                if (face != null)
                    face.fallbackFontAssetTable = new System.Collections.Generic.List<FontAsset> { symbolFontAsset };
        }

        private static FontAsset CreateHudFont(string[] families, string characters, out Font source)
        {
            source = Font.CreateDynamicFontFromOSFont(families, 14);
            if (source == null) return null;
            var asset = FontAsset.CreateFontAsset(source, 36, 4,
                UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, false);
            if (asset == null) return null;
            asset.TryAddCharacters(characters);
            asset.atlasPopulationMode = AtlasPopulationMode.Static;
            return asset;
        }

        private void ApplyMonospaceFont(VisualElement root)
        {
            if (monoFontAsset == null) return;

            var fontDef = FontDefinition.FromSDFFont(monoFontAsset);
            root.Query<VisualElement>(className: "tabular-num").ForEach(el => el.style.unityFontDefinition = fontDef);
        }

        public void SyncFromBootstrap()
        {
            if (bootstrap == null) return;
            activePlayback = bootstrap.PlaybackState;
            activeConfig = bootstrap.CurrentConfig;
            if (activeConfig != null)
                draftConfig = activeConfig.Clone();
            ApplyPlaybackState(activePlayback);
            RefreshModalFromDraft();
            if (bootstrap.ActiveWorld != null && bootstrap.ActiveWorld.IsCreated)
            {
                telemetryCollector.Sample(bootstrap.ActiveWorld.EntityManager, bootstrap.ActiveMatch,
                    activeConfig, snapshot);
                ApplySnapshot(snapshot);
            }
        }

        private void OnBootstrapMatchStarted(MatchLaunchConfig _, Entity match)
        {
            if (bootstrap == null || bootstrap.ActiveMatch != match) return;
            complete = displayed = null;
            displayedMatchToken = null;
            displayedTeam = -1;
            focusedEvent = null;
            eventFocus = default;
            if (selection != null)
            {
                selection.style.display = DisplayStyle.None;
                selection.EnableInClassList("following", false);
                followMode.style.display = DisplayStyle.None;
                details.style.display = DisplayStyle.None;
                details.text = string.Empty;
            }
            if (diagnosticsOpen) SetDiagnostics(false);
            telemetryCollector.ResetMatchTelemetry();
            analyticsDrawerView?.ResetFilters();
            analyticsDrawerView?.SetState(AnalyticsState);
            bootstrap.PlaybackState.AnalyticsDrawerOpen = false;
            SyncFromBootstrap();
        }

        public void ResetState()
        {
            complete = null;
            focusedEvent = null;
            if (diagnosticsOpen) SetDiagnostics(false);
            telemetryCollector.ResetMatchTelemetry();
            analyticsDrawerView?.ResetFilters();
            analyticsDrawerView?.SetState(telemetryCollector.Analytics);
            activePlayback = bootstrap != null ? bootstrap.PlaybackState : new SpectatorPlaybackState();
            activePlayback.Display = default;
            bootstrap?.ApplyDisplay();
            activePlayback.Speed = 1f;
            activePlayback.IsPaused = false;
            activePlayback.ObserverTeamIndex = -1;
            activePlayback.MatchmakerOpen = false;
            activePlayback.AnalyticsDrawerOpen = false;
            draftConfig = MatchLaunchConfig.CreateAtlasMatch(4, 42);
            pulseDimmed = false;

            ApplyPlaybackState(activePlayback);
            RefreshModalFromDraft();
            ApplySnapshot(new SpectatorTelemetrySnapshot());
        }

        public void ApplyPlaybackState(SpectatorPlaybackState playback)
        {
            if (playback == null) return;
            activePlayback = playback;
            if (Root != null) Root.style.display = playback.CleanView ? DisplayStyle.None : DisplayStyle.Flex;
            if (diagnosticsOpen && playback.ObserverTeamIndex >= 0) SetDiagnostics(false);
            if (complete != null && displayedTeam != ReportTeam(complete))
                ApplySnapshot(complete);

            ToggleClass(speed05Btn, "hud-btn--active", !playback.IsPaused && Mathf.Approximately(playback.Speed, 0.5f));
            ToggleClass(speed1Btn, "hud-btn--active", !playback.IsPaused && Mathf.Approximately(playback.Speed, 1f));
            ToggleClass(speed2Btn, "hud-btn--active", !playback.IsPaused && Mathf.Approximately(playback.Speed, 2f));
            ToggleClass(speed4Btn, "hud-btn--active", !playback.IsPaused && Mathf.Approximately(playback.Speed, 4f));
            if (pauseBtn != null)
            {
                pauseBtn.text = playback.IsPaused ? "▶" : "⏸";
                ToggleClass(pauseBtn, "hud-btn--paused", playback.IsPaused);
            }

            ToggleClass(intelAllBtn, "hud-btn--active", playback.ObserverTeamIndex == -1);
            ToggleClass(intelAlphaBtn, "hud-btn--active", playback.ObserverTeamIndex == 0);
            ToggleClass(intelBravoBtn, "hud-btn--active", playback.ObserverTeamIndex == 1);

            ToggleClass(modalBackdrop, "modal-backdrop--open", playback.MatchmakerOpen);
            ToggleClass(matchmakerBtn, "hud-btn--active", playback.MatchmakerOpen);

            analyticsDrawerView?.SetOpen(playback.AnalyticsDrawerOpen);
            ToggleClass(analyticsDrawerHost, "analytics-drawer-host--open", playback.AnalyticsDrawerOpen);
            ToggleClass(analyticsBtn, "hud-btn--active", playback.AnalyticsDrawerOpen);
            if (analyticsPillBtn != null)
                analyticsPillBtn.text = playback.AnalyticsDrawerOpen ? "▼ ANALYTICS (TAB)" : "▲ ANALYTICS (TAB)";

            SetCameraInputBlocked(playback.MatchmakerOpen);
        }

        private static void SetText(Label label, string value)
        {
            if (label != null && label.text != value) label.text = value;
        }

        private static void SetWidth(VisualElement element, float percent)
        {
            StyleLength width = Length.Percent(percent);
            if (element.style.width != width) element.style.width = width;
        }

        // Live team reports contain confirmed observations only. The post-match
        // review always shows the authoritative ledger, including offline archives.
        private int ReportTeam(SpectatorTelemetrySnapshot data) =>
            data.HasWinner ? -1 : activePlayback.ObserverTeamIndex;

        public void ApplySnapshot(SpectatorTelemetrySnapshot data)
        {
            if (Root == null || data == null) return;
            complete = data;
            int team = ReportTeam(data);
            var tab = ActiveAnalyticsTab;
            if (team >= 0) data = teamView.Read(data, team);
            if (displayedTeam != team)
            {
                displayedTeam = team;
                AnalyticsState.Tab = tab;
                if (focusedEvent.HasValue && !AnalyticsState.TryGetFocusTarget(focusedEvent.Value, out _))
                {
                    var camera = Camera.main;
                    if (camera != null && camera.TryGetComponent<StrategicZoomController>(out var zoom) &&
                        zoom.FocusLocation == eventFocus)
                        zoom.Recenter();
                    focusedEvent = null;
                }
                analyticsDrawerView?.SetState(AnalyticsState);
                analyticsDrawerView?.HighlightEvent(null);
                analyticsDrawerView?.HoverChartAtTime(null);
                displayed = null;
            }

            bool updateMatch = data.DoctrineMatchToken == null || displayed != data ||
                displayedMatchToken != data.DoctrineMatchToken || displayedTick != data.Tick || displayedFinished != data.Finished;
            displayed = data;
            displayedMatchToken = data.DoctrineMatchToken;
            displayedTick = data.Tick;
            displayedFinished = data.Finished;
            if (updateMatch) BindMatchHud(data);

            // Top-right Performance Telemetry Capsule
            var perf = data.Performance;
            bool overBudget = perf.ExceedsFrameBudget || perf.P95FrameMs > PerformanceTelemetrySnapshot.TargetFrameBudgetMs;
            ToggleClass(perfCapsule, "perf-capsule--over-budget", overBudget);
            if (perfFrameCaption != null)
                SetText(perfFrameCaption, overBudget ? "FRAME · >33.3" : "FRAME · <=33.3");
            if (perfFrameMsLabel != null)
            {
                SetText(perfFrameMsLabel, SpectatorFormatters.FormatMilliseconds(perf.CurrentFrameMs));
                ToggleClass(perfFrameMsLabel, "perf-value--ok", !overBudget);
                ToggleClass(perfFrameMsLabel, "perf-value--warn", overBudget);
            }
            if (perfEcsMsLabel != null)
                SetText(perfEcsMsLabel, SpectatorFormatters.FormatMilliseconds(perf.SimEcsMs));
            if (perfUnitsLabel != null)
                SetText(perfUnitsLabel, perf.ActiveMobileUnits.ToString(CultureInfo.InvariantCulture));
            if (perfProjPeakLabel != null)
                SetText(perfProjPeakLabel, team >= 0 ? "—" : perf.PeakInFlightProjectiles.ToString(CultureInfo.InvariantCulture));

            // Bottom collapsed doctrine pill & Tab analytics replay drawer
            if (doctrineFeedLabel != null)
                SetText(doctrineFeedLabel, data.HasDoctrineEvent
                    ? data.LatestDoctrineSummary
                    : "Awaiting AI Faction Doctrine telemetry...");

            analyticsDrawerView?.ApplySnapshot(data);
            if (telemetryCollector.Analytics.ConsumeMatchFinishedAutoOpen(data.HasWinner))
            {
                analyticsDrawerView?.SelectTab(AnalyticsDrawerTab.Ledger);
                SetAnalyticsDrawerOpen(true);
            }
        }

        private void BindMatchHud(SpectatorTelemetrySnapshot data)
        {
            int activeTeamSeats = Math.Max(data.TeamAlpha.Seats, data.TeamBravo.Seats);
            int displayScale = activeTeamSeats > 0 ? activeTeamSeats : (draftConfig?.SeatsPerTeam ?? 4);
            var mapSpec = MapPresetSpec.For(data.MapPreset);
            string format = data.Scenario is null or "Ordinary" ? $"{displayScale}v{displayScale}" : data.Scenario;
            if (metaMapLabel != null)
                SetText(metaMapLabel, $"{format} · {mapSpec.DisplayName}");
            if (metaSeedLabel != null)
                SetText(metaSeedLabel, FormattableString.Invariant($"SEED {data.Seed}"));

            // Top-center Tug-of-War Header
            int alphaTotal = Math.Max(data.TeamAlpha.Seats, 0);
            int bravoTotal = Math.Max(data.TeamBravo.Seats, 0);
            int alphaAliveSeats = Math.Max(0, data.TeamAlpha.Seats - data.TeamAlpha.EliminatedSeats);
            int bravoAliveSeats = Math.Max(0, data.TeamBravo.Seats - data.TeamBravo.EliminatedSeats);
            float alphaMassNet = data.TeamAlpha.NetMassPerSecond;
            float bravoMassNet = data.TeamBravo.NetMassPerSecond;

            if (alphaCoresLabel != null)
                SetText(alphaCoresLabel, FormattableString.Invariant($"{data.TeamAlpha.LiveCores} ({alphaAliveSeats}/{alphaTotal})"));
            if (alphaUnitsLabel != null)
                SetText(alphaUnitsLabel, data.TeamAlpha.ActiveMobileUnits.ToString(CultureInfo.InvariantCulture));
            if (alphaMassNetLabel != null)
                SetText(alphaMassNetLabel, SpectatorFormatters.FormatRate(alphaMassNet));

            if (bravoCoresLabel != null)
                SetText(bravoCoresLabel, FormattableString.Invariant($"{data.TeamBravo.LiveCores} ({bravoAliveSeats}/{bravoTotal})"));
            if (bravoUnitsLabel != null)
                SetText(bravoUnitsLabel, data.TeamBravo.ActiveMobileUnits.ToString(CultureInfo.InvariantCulture));
            if (bravoMassNetLabel != null)
                SetText(bravoMassNetLabel, SpectatorFormatters.FormatRate(bravoMassNet));
            if (displayedTeam >= 0)
            {
                SetText(displayedTeam == 0 ? bravoCoresLabel : alphaCoresLabel, "—");
                SetText(displayedTeam == 0 ? bravoUnitsLabel : alphaUnitsLabel, "—");
                SetText(displayedTeam == 0 ? bravoMassNetLabel : alphaMassNetLabel, "—");
            }

            if (clockLabel != null)
                SetText(clockLabel, SpectatorFormatters.FormatClock(data.MatchTimeSeconds));

            if (tugAlphaFill != null)
            {
                tugAlphaFill.parent.style.visibility = displayedTeam < 0 ? Visibility.Visible : Visibility.Hidden;
                float alphaPos = Mathf.Max(0f, data.TeamAlpha.MassGeneration);
                float bravoPos = Mathf.Max(0f, data.TeamBravo.MassGeneration);
                float ratio = alphaPos + bravoPos > 0.001f ? alphaPos / (alphaPos + bravoPos) : 0.5f;
                SetWidth(tugAlphaFill, Mathf.Clamp(ratio * 100f, 5f, 95f));
            }

            // Dual-wing 8-seat cards (Alpha -> Left Wing, Bravo -> Right Wing)
            int alphaSlot = 0, bravoSlot = 0;
            for (int i = 0; i < data.Seats.Length; i++)
            {
                var seat = data.Seats[i];
                if (!seat.Enabled) continue;
                if (seat.TeamIndex == 0 && alphaSlot < WingSlots)
                    BindSeatCard(alphaCards[alphaSlot++], seat);
                else if (seat.TeamIndex == 1 && bravoSlot < WingSlots)
                    BindSeatCard(bravoCards[bravoSlot++], seat);
            }
            for (int i = alphaSlot; i < WingSlots; i++)
                HideSeatCard(alphaCards[i]);
            for (int i = bravoSlot; i < WingSlots; i++)
                HideSeatCard(bravoCards[i]);

            // Victory banner
            if (victoryBanner != null)
            {
                ToggleClass(victoryBanner, "victory-banner--visible", data.HasWinner);
                ToggleClass(diagnostics, "diagnostics--postmatch", data.HasWinner);
                SetText(victoryTitle, SpectatorFormatters.FormatVictory(data));
                SetText(victorySettings, data.HasWinner
                    ? FormattableString.Invariant($"{format} · {mapSpec.DisplayName} · SEED {data.Seed} · ASSASSINATION")
                    : string.Empty);
                SetText(victoryAlpha, SpectatorFormatters.FormatTeamResult(data, 0));
                SetText(victoryBravo, SpectatorFormatters.FormatTeamResult(data, 1));
                ToggleClass(victoryTitle, "victory-title--alpha", data.HasWinner && data.WinningTeam == 0);
                ToggleClass(victoryTitle, "victory-title--bravo", data.HasWinner && data.WinningTeam == 1);
            }
        }

        private void BindSeatCard(SeatCardRefs card, in SeatTelemetrySnapshot seat)
        {
            if (card == null) return;
            card.BoundSeatIndex = seat.SeatIndex;
            card.HasStallAlert = !seat.Eliminated &&
                (seat.Anomalies & (SeatAnomalyFlags.MassStall | SeatAnomalyFlags.EnergyStall)) != 0;

            card.Root.RemoveFromClassList("seat-card--inactive");
            ToggleClass(card.Root, "seat-card--eliminated", seat.Eliminated);
            ToggleClass(card.Root, "seat-card--energy-stall", !seat.Eliminated && (seat.Anomalies & SeatAnomalyFlags.EnergyStall) != 0);
            ToggleClass(card.Root, "seat-card--mass-stall", !seat.Eliminated && (seat.Anomalies & SeatAnomalyFlags.EnergyStall) == 0 && (seat.Anomalies & SeatAnomalyFlags.MassStall) != 0);
            ToggleClass(card.Root, "seat-card--disconnected", !seat.Eliminated && (seat.Anomalies & (SeatAnomalyFlags.EnergyStall | SeatAnomalyFlags.MassStall)) == 0 && (seat.Anomalies & SeatAnomalyFlags.Disconnected) != 0);
            ToggleClass(card.Root, "seat-card--degeneration", !seat.Eliminated && (seat.Anomalies & SeatAnomalyFlags.Degeneration) != 0);

            for (int c = 0; c < TotalSeats; c++)
                ToggleClass(card.ColorBar, $"seat-color-{c}", !seat.Eliminated && seat.SeatIndex == c);
            ToggleClass(card.ColorBar, "seat-color-eliminated", seat.Eliminated);

            card.FactionBadge.Faction = seat.Faction;
            card.FactionBadge.Eliminated = seat.Eliminated;

            string factionName = seat.Faction switch
            {
                Faction.Atlas => "ATLAS",
                Faction.Lattice => "LATTICE",
                Faction.Amalgam => "AMALGAM",
                _ => "UNKNOWN"
            };
            SetText(card.TitleLabel, FormattableString.Invariant($"S{seat.SeatIndex + 1} · {factionName}"));

            TechTier tier = ResolveSeatTier(seat);
            SetText(card.TierPill, tier == TechTier.Experimental ? "EXP" : SpectatorFormatters.FormatTier(tier));

            UpdateAnomalyPill(card.AnomalyPill, seat);

            // Row 1: Mass (all factions)
            float massNet = seat.NetMassPerSecond;
            if (seat.Faction == Faction.Amalgam)
            {
                float massFillRatio = Mathf.Clamp01(seat.Economy.MassGeneration / 24f);
                SetText(card.MassTag, "M+");
                SetWidth(card.MassFill, massFillRatio * 100f);
                SetText(card.MassReadout, SpectatorFormatters.FormatRate(seat.Economy.MassGeneration));
                ToggleClass(card.MassReadout, "resource-readout--mass-pos", seat.Economy.MassGeneration > 0.01f);
                ToggleClass(card.MassReadout, "resource-readout--deficit", false);

                // Row 2: Amalgam Mother-Mass Biomass Pool (no Energy system)
                float bioFillRatio = Mathf.Clamp01(seat.Economy.MotherMassStored / (MotherMassRules.InitialMass * 2f));
                SetText(card.SecondaryTag, "BIO");
                SetWidth(card.SecondaryFill, bioFillRatio * 100f);
                ToggleClass(card.SecondaryFill, "resource-fill--energy", false);
                ToggleClass(card.SecondaryFill, "resource-fill--biomass", true);
                SetText(card.SecondaryReadout, FormattableString.Invariant($"{seat.Economy.MotherMassStored:0} M"));
                ToggleClass(card.SecondaryReadout, "resource-readout--energy-pos", false);
                ToggleClass(card.SecondaryReadout, "resource-readout--deficit", (seat.Anomalies & SeatAnomalyFlags.Degeneration) != 0);
                ToggleClass(card.SecondaryReadout, "resource-readout--biomass", (seat.Anomalies & SeatAnomalyFlags.Degeneration) == 0);
            }
            else
            {
                float massCap = Mathf.Max(1f, seat.Economy.MassStorageCap);
                float massPct = Mathf.Clamp01(seat.Economy.MassStored / massCap) * 100f;
                SetText(card.MassTag, "M");
                SetWidth(card.MassFill, massPct);
                SetText(card.MassReadout, FormattableString.Invariant(
                    $"{seat.Economy.MassStored:0} · {SpectatorFormatters.FormatRate(massNet)}"));
                ToggleClass(card.MassReadout, "resource-readout--mass-pos", massNet >= 0f);
                ToggleClass(card.MassReadout, "resource-readout--deficit", massNet < 0f);

                float energyCap = Mathf.Max(1f, seat.Economy.EnergyStorageCap);
                float energyPct = Mathf.Clamp01(seat.Economy.EnergyStored / energyCap) * 100f;
                float energyNet = seat.NetEnergyPerSecond;
                SetText(card.SecondaryTag, "E");
                SetWidth(card.SecondaryFill, energyPct);
                ToggleClass(card.SecondaryFill, "resource-fill--energy", true);
                ToggleClass(card.SecondaryFill, "resource-fill--biomass", false);
                SetText(card.SecondaryReadout, FormattableString.Invariant(
                    $"{seat.Economy.EnergyStored:0} · {SpectatorFormatters.FormatRate(energyNet)}"));
                ToggleClass(card.SecondaryReadout, "resource-readout--biomass", false);
                ToggleClass(card.SecondaryReadout, "resource-readout--energy-pos", !seat.Economy.EnergyStalled && energyNet >= 0f);
                ToggleClass(card.SecondaryReadout, "resource-readout--deficit", seat.Economy.EnergyStalled || energyNet < 0f);
            }

            SetText(card.StatusLabel, FormatFactionStatusLine(seat));
        }

        private static void HideSeatCard(SeatCardRefs card)
        {
            if (card == null) return;
            card.BoundSeatIndex = -1;
            card.HasStallAlert = false;
            card.Root.AddToClassList("seat-card--inactive");
        }

        private static TechTier ResolveSeatTier(in SeatTelemetrySnapshot seat)
        {
            TechTier tier = seat.Faction switch
            {
                Faction.Atlas => seat.FactoryTier,
                Faction.Lattice => seat.WarGateTier,
                Faction.Amalgam => seat.MotherTier,
                _ => TechTier.T1
            };
            return tier == 0 ? TechTier.T1 : tier;
        }

        private static void UpdateAnomalyPill(Label pill, in SeatTelemetrySnapshot seat)
        {
            string text = null;
            string styleClass = null;

            if (seat.Eliminated)
            {
                text = "OUT";
                styleClass = "anomaly-pill--eliminated";
            }
            else if ((seat.Anomalies & SeatAnomalyFlags.EnergyStall) != 0)
            {
                text = "E-STALL";
                styleClass = "anomaly-pill--energy-stall";
            }
            else if ((seat.Anomalies & SeatAnomalyFlags.Degeneration) != 0)
            {
                text = "DEGEN";
                styleClass = "anomaly-pill--degeneration";
            }
            else if ((seat.Anomalies & SeatAnomalyFlags.Disconnected) != 0)
            {
                text = "DISCONN";
                styleClass = "anomaly-pill--disconnected";
            }
            else if ((seat.Anomalies & SeatAnomalyFlags.MassStall) != 0)
            {
                text = "M-STALL";
                styleClass = "anomaly-pill--mass-stall";
            }

            ToggleClass(pill, "anomaly-pill--visible", text != null);
            ToggleClass(pill, "anomaly-pill--eliminated", styleClass == "anomaly-pill--eliminated");
            ToggleClass(pill, "anomaly-pill--energy-stall", styleClass == "anomaly-pill--energy-stall");
            ToggleClass(pill, "anomaly-pill--mass-stall", styleClass == "anomaly-pill--mass-stall");
            ToggleClass(pill, "anomaly-pill--disconnected", styleClass == "anomaly-pill--disconnected");
            ToggleClass(pill, "anomaly-pill--degeneration", styleClass == "anomaly-pill--degeneration");
            if (text != null) SetText(pill, text);
        }

        private static string FormatFactionStatusLine(in SeatTelemetrySnapshot seat)
        {
            if (seat.Eliminated)
                return SpectatorFormatters.FormatSeatStatus(seat);

            return seat.Faction switch
            {
                Faction.Atlas => FormattableString.Invariant(
                    $"UF:{seat.FactoryModule} · {seat.Factories} FAC · {seat.ActiveMobileUnits} UNITS"),
                Faction.Lattice => seat.DisconnectedNodes > 0
                    ? FormattableString.Invariant($"DISCONNECTED {seat.DisconnectedNodes} · {seat.WarGates} GATES · {seat.ActiveMobileUnits} U")
                    : FormattableString.Invariant($"{seat.MaxLatticeHops}-HOP · {seat.WarGates} GATES · {seat.ActiveMobileUnits} UNITS"),
                Faction.Amalgam => FormattableString.Invariant(
                    $"{seat.Mothers} CORES · {seat.SiphonCysts} CYSTS · {seat.ActiveMobileUnits} UNITS"),
                _ => SpectatorFormatters.FormatSeatStatus(seat)
            };
        }

        private void UpdateStallPulse(float unscaledTime)
        {
            bool dim = Mathf.Sin(unscaledTime * StallPulseHz * Mathf.PI * 2f) < 0f;
            if (dim == pulseDimmed) return;
            pulseDimmed = dim;
            ApplyPulse(alphaCards, dim);
            ApplyPulse(bravoCards, dim);
        }

        private static void ApplyPulse(SeatCardRefs[] cards, bool dim)
        {
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i];
                if (card == null) continue;
                ToggleClass(card.AnomalyPill, "anomaly-pill--pulse-dim", card.HasStallAlert && dim);
            }
        }

        // ==================== PLAYBACK & OBSERVER ACTIONS ====================

        private bool benchmarkInputLocked;

        // Only the standalone benchmark owns playback until the process exits.
        // Keep normal styles, including the active perspective and speed.
        public void LockBenchmarkInput()
        {
            benchmarkInputLocked = true;
            Root.Query<VisualElement>().ForEach(element =>
            {
                element.Blur();
                element.focusable = false;
                element.pickingMode = PickingMode.Ignore;
            });
            SetCameraInputBlocked(true);
        }

        public void ToggleCleanView()
        {
            activePlayback.Display.CleanView = !activePlayback.CleanView;
            bootstrap?.ApplyDisplay();
            ApplyPlaybackState(activePlayback);
        }

        public void ToggleCommonColor()
        {
            activePlayback.Display.CommonColor = !activePlayback.CommonColor;
            bootstrap?.ApplyDisplay();
        }

        public void SetPlaybackSpeed(float multiplier)
        {
            activePlayback.Speed = multiplier;
            activePlayback.IsPaused = false;
            if (Application.isPlaying)
                activePlayback.ApplyTimeScale();
            ApplyPlaybackState(activePlayback);
        }

        public void TogglePause()
        {
            activePlayback.IsPaused = !activePlayback.IsPaused;
            if (Application.isPlaying)
                activePlayback.ApplyTimeScale();
            ApplyPlaybackState(activePlayback);
        }

        public void SetObserverTeam(int teamIndex)
        {
            activePlayback.ObserverTeamIndex = teamIndex;
            if (bootstrap != null && bootstrap.ActiveWorld != null && bootstrap.ActiveWorld.IsCreated)
                activePlayback.ApplyObserverIntel(bootstrap.ActiveWorld.EntityManager);
            ApplyPlaybackState(activePlayback);
        }

        public void ToggleAnalyticsDrawer() => SetAnalyticsDrawerOpen(!activePlayback.AnalyticsDrawerOpen);

        public void SetAnalyticsDrawerOpen(bool open)
        {
            if (activePlayback == null) return;
            bool changed = activePlayback.AnalyticsDrawerOpen != open;
            activePlayback.AnalyticsDrawerOpen = open;
            ApplyPlaybackState(activePlayback);
            if (changed) AnalyticsDrawerToggled?.Invoke(open);
        }

        public void SelectAnalyticsTab(AnalyticsDrawerTab tab) => analyticsDrawerView?.SelectTab(tab);

        public void SelectLedgerCategory(LedgerCategoryView category) => analyticsDrawerView?.SelectLedgerCategory(category);

        public void SelectChartGroup(TelemetryChartGroup group) => analyticsDrawerView?.SelectChartGroup(group);

        public void SelectChartViewMode(TelemetrySeriesViewMode mode) => analyticsDrawerView?.SelectChartViewMode(mode);

        public void SelectChartDomainFilter(TelemetryDomainFilter domain) => analyticsDrawerView?.SelectChartDomainFilter(domain);

        public void SelectChartSubMetric(TelemetryChartSubMetric subMetric) => analyticsDrawerView?.SelectChartSubMetric(subMetric);

        public bool HoverChartAtTime(double? matchTimeSeconds) =>
            analyticsDrawerView != null && analyticsDrawerView.HoverChartAtTime(matchTimeSeconds);

        public bool TryActivateChartMilestonePin(uint sequence) =>
            analyticsDrawerView != null && analyticsDrawerView.TryActivateChartMilestone(sequence, out _);

        public void SetEventFeedFilters(Faction? faction, byte? seat, DoctrineEventFilterCategory category,
            bool keyMilestonesOnly = false) =>
            analyticsDrawerView?.SetEventFilters(faction, seat, category, keyMilestonesOnly);

        public bool TryFocusDoctrineEvent(uint sequence)
        {
            if (!AnalyticsState.TryGetFocusTarget(sequence, out var worldPos))
                return false;
            analyticsDrawerView?.HighlightEvent(sequence);
            var camera = Camera.main;
            if (camera != null && camera.TryGetComponent<StrategicZoomController>(out var zoom))
            {
                zoom.SetView(zoom.ZoomPercent == StrategicZoomMath.MaxZoom
                    ? SpectatorView.Near : SpectatorView.Tactical, worldPos);
                eventFocus = zoom.FocusLocation;
                focusedEvent = sequence;
            }
            var entries = AnalyticsState.Entries;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (entries[i].Event.Sequence == sequence)
                {
                    DoctrineEventFocused?.Invoke(entries[i]);
                    break;
                }
            }
            return true;
        }

        private void OnChartMilestonePinActivated(TimelineMilestonePin pin)
        {
            TryFocusDoctrineEvent(pin.Sequence);
        }

        private void OnDoctrineEventFocusRequested(DoctrineEventEntry entry)
        {
            TryFocusDoctrineEvent(entry.Event.Sequence);
        }

        // ==================== MATCH ORCHESTRATOR MODAL ====================

        public void OpenMatchmaker()
        {
            if (bootstrap != null && bootstrap.CurrentConfig is { } current)
                draftConfig = current;
            activePlayback.MatchmakerOpen = true;
            RefreshModalFromDraft();
            ApplyPlaybackState(activePlayback);
        }

        public void CloseMatchmaker()
        {
            activePlayback.MatchmakerOpen = false;
            ApplyPlaybackState(activePlayback);
        }

        public void ToggleMatchmaker()
        {
            if (activePlayback.MatchmakerOpen) CloseMatchmaker();
            else OpenMatchmaker();
        }

        public void LoadDraftConfig(MatchLaunchConfig config)
        {
            if (config == null) throw new ArgumentNullException(nameof(config));
            draftConfig = config.Clone();
            RefreshModalFromDraft();
        }

        public MatchLaunchConfig GetDraftConfig() => draftConfig.Clone();

        public void StartDraftBatch(int matchCount, BatchSeedStrategy seedStrategy = BatchSeedStrategy.Incrementing,
            BatchMapStrategy mapStrategy = BatchMapStrategy.Fixed, string jsonPath = null)
        {
            EnsureBatchIdle();
            var config = GetDraftConfig();
            if (seedField != null)
            {
                if (!uint.TryParse(seedField.value, NumberStyles.Integer, CultureInfo.InvariantCulture, out uint seed))
                    throw new ArgumentException("Enter an unsigned integer seed.");
                config.Seed = seed;
            }
            var request = new BatchMatchRequest(config, matchCount, seedStrategy, mapStrategy);
            jsonPath ??= Path.Combine(Application.persistentDataPath, "Batches", $"{Guid.NewGuid():N}.json");
            BatchRunner?.Dispose();
            if (diagnosticsOpen) SetDiagnostics(false);
            BatchRunner = BatchMatchRunner.Start(request, jsonPath, bootstrap != null ? bootstrap.AuthoredCatalog : null);
            BatchLedger = BatchRunner.Ledger;
            BatchLedgerPath = BatchRunner.JsonPath;
            batchRunnerView?.Refresh();
        }

        public void CancelBatch()
        {
            BatchRunner?.Dispose();
            batchRunnerView?.Refresh();
        }

        public void RetryBatchSave()
        {
            BatchRunner?.RetrySave();
            batchRunnerView?.Refresh();
        }

        public void ExportBatchCsv(string directory) => BatchLedger.ExportCsv(directory);

        public void LoadBatchLedger(string path)
        {
            EnsureBatchIdle();
            var ledger = BatchMatchLedger.Load(path);
            BatchRunner?.Dispose();
            BatchRunner = null;
            BatchLedger = ledger;
            BatchLedgerPath = Path.GetFullPath(path);
            batchRunnerView?.Refresh();
        }

        private void EnsureBatchIdle()
        {
            if (BatchRunner?.Status is BatchRunStatus.Running or BatchRunStatus.SaveFailed)
                throw new InvalidOperationException("Finish or stop the current batch first.");
        }

        public void SetDraftSeatsPerTeam(int seatsPerTeam)
        {
            // 从规模验证切回普通对局时，不沿用验证场景的阵营或开局策略。
            if (draftConfig.Scenario != null)
                draftConfig = MatchLaunchConfig.CreateAtlasMatch(seatsPerTeam, draftConfig.Seed);
            else
            {
                draftConfig.SetSeatsPerTeam(seatsPerTeam);
                draftConfig.MapPreset = MapPresetSpec.RecommendedCompetitiveForSeats(seatsPerTeam);
            }
            RefreshModalFromDraft();
        }

        public void SetDraftMapPreset(MapPreset preset)
        {
            draftConfig.MapPreset = preset;
            RefreshModalFromDraft();
        }

        public void SetDraftSeatFaction(int seatIndex, Faction faction)
        {
            draftConfig.SetSeatFaction(seatIndex, faction);
            RefreshModalFromDraft();
        }

        public void SetDraftSeatTeam(int seatIndex, int teamIndex)
        {
            draftConfig.SetSeatTeam(seatIndex, teamIndex);
            RefreshModalFromDraft();
        }

        public bool LaunchDraftMatch()
        {
            if (seedField != null && uint.TryParse(seedField.value, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out uint parsedSeed))
                draftConfig.Seed = parsedSeed;

            if (!draftConfig.Validate(out string error))
            {
                if (modalValidationLabel != null) modalValidationLabel.text = error;
                return false;
            }

            LaunchConfiguredMatch(draftConfig);
            return true;
        }

        private void LaunchRematch()
        {
            if (bootstrap == null || IsMatchmakerOpen || !LatestSnapshot.HasWinner ||
                !bootstrap.TryRematch(LatestSnapshot.Match)) return;
            MatchLaunchRequested?.Invoke(bootstrap.CurrentConfig);
        }

        private void LaunchConfiguredMatch(MatchLaunchConfig config)
        {
            var toLaunch = config.Clone();
            activePlayback.MatchmakerOpen = false;
            ApplyPlaybackState(activePlayback);

            if (bootstrap != null && Application.isPlaying && bootstrap.isActiveAndEnabled)
                bootstrap.LaunchMatch(toLaunch);
            MatchLaunchRequested?.Invoke(toLaunch);
        }

        private void RefreshModalFromDraft()
        {
            if (draftConfig == null || Root == null) return;
            if (modalLaunchBtn != null)
                modalLaunchBtn.text = draftConfig.Scenario == null ? "LAUNCH / RESTART" : $"LAUNCH {draftConfig.ScenarioName}";

            if (scaleButtons != null)
            {
                for (int i = 0; i < scaleButtons.Length; i++)
                    ToggleClass(scaleButtons[i], "hud-btn--active", draftConfig.SeatsPerTeam == i + 1);
            }
            if (mapButtons != null)
            {
                for (int i = 0; i < mapButtons.Length; i++)
                    ToggleClass(mapButtons[i], "hud-btn--active", (int)draftConfig.MapPreset == i);
            }
            if (seedField != null)
                seedField.SetValueWithoutNotify(draftConfig.Seed.ToString(CultureInfo.InvariantCulture));

            for (int i = 0; i < TotalSeats; i++)
            {
                var row = modalRows[i];
                if (row == null) continue;
                var spec = draftConfig.Seats[i];
                ToggleClass(row.Row, "seat-config-row--disabled", !spec.Enabled);
                row.Badge.Faction = spec.Faction;
                ToggleClass(row.AtlasBtn, "hud-btn--active", spec.Faction == Faction.Atlas);
                ToggleClass(row.LatticeBtn, "hud-btn--active", spec.Faction == Faction.Lattice);
                ToggleClass(row.AmalgamBtn, "hud-btn--active", spec.Faction == Faction.Amalgam);
                ToggleClass(row.AlphaBtn, "team-btn--alpha", spec.TeamIndex == 0);
                ToggleClass(row.BravoBtn, "team-btn--bravo", spec.TeamIndex == 1);
            }

            RefreshModalValidation();
        }

        private void RefreshModalValidation()
        {
            if (draftConfig == null) return;
            bool valid = draftConfig.Validate(out string error);
            if (modalValidationLabel != null)
                modalValidationLabel.text = valid ? string.Empty : error;
            modalLaunchBtn?.SetEnabled(valid);
        }

        private Button BindViewButton(string name, SpectatorView view)
        {
            var button = Root.Q<Button>(name);
            if (button != null) button.clicked += () =>
            {
                if (cameraControl != null && !cameraControl.InputBlocked) cameraControl.SetView(view);
            };
            return button;
        }

        private void SetCameraInputBlocked(bool blocked)
        {
            var cam = Camera.main;
            if (cam != null && cam.TryGetComponent<StrategicZoomController>(out var zoom))
            {
                cameraControl = zoom;
                zoom.HudRoot = isActiveAndEnabled ? Root : null;
                zoom.InputBlocked = benchmarkInputLocked || blocked;
            }
        }

        private static void ToggleClass(VisualElement element, string className, bool enabled)
        {
            if (element == null) return;
            if (enabled) element.AddToClassList(className);
            else element.RemoveFromClassList(className);
        }

        private sealed class SeatCardRefs
        {
            public VisualElement Root;
            public VisualElement ColorBar;
            public FactionBadgeElement FactionBadge;
            public Label TitleLabel;
            public Label TierPill;
            public Label AnomalyPill;
            public Label MassTag;
            public VisualElement MassFill;
            public Label MassReadout;
            public Label SecondaryTag;
            public VisualElement SecondaryFill;
            public Label SecondaryReadout;
            public Label StatusLabel;
            public int BoundSeatIndex;
            public bool HasStallAlert;
        }

        private sealed class SeatRowRefs
        {
            public VisualElement Row;
            public FactionBadgeElement Badge;
            public Button AtlasBtn;
            public Button LatticeBtn;
            public Button AmalgamBtn;
            public Button AlphaBtn;
            public Button BravoBtn;
        }
    }
}

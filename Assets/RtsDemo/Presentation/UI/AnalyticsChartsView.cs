using System;
using System.Globalization;
using RtsDemo.Core;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation.UI
{
    public sealed class AnalyticsChartsView
    {
        private const int TotalSeats = MatchLaunchConfig.SeatCount;

        private readonly VisualElement headerHost;
        private readonly VisualElement slotHost;
        private readonly FontDefinition? monoFont;

        private Button groupMassBtn;
        private Button groupEnergyBtn;
        private Button groupForcesBtn;
        private Button groupCombatBtn;
        private Button groupPerfBtn;

        private VisualElement modeGroup;
        private Button modeTeamBtn;
        private Button modeSeatsBtn;

        private VisualElement subMetricGroup;
        private Button subPrimaryBtn;
        private Button subSecondaryBtn;
        private Button subTertiaryBtn;

        private VisualElement domainFilterGroup;
        private Button domainAllBtn;
        private Button domainLandBtn;
        private Button domainSeaBtn;
        private Button domainSubBtn;
        private Button domainAirBtn;

        private VisualElement perfBadgeGroup;

        private VisualElement legendHost;
        private readonly VisualElement[] teamChips = new VisualElement[2];
        private readonly VisualElement[] seatChips = new VisualElement[TotalSeats];
        private readonly Label[] seatChipLabels = new Label[TotalSeats];
        private readonly VisualElement[] perfChips = new VisualElement[4];
        private Label hoverReadoutLabel;
        private TelemetryChartCanvasElement canvas;
        private Label milestoneStatusLabel;
        private Button milestoneFeedLinkBtn;

        private TelemetryTimeSeriesBuffer activeBuffer;
        private TelemetryChartGroup activeGroup = TelemetryChartGroup.MassAndReclaim;
        private TelemetrySeriesViewMode activeViewMode = TelemetrySeriesViewMode.TeamAggregate;
        private TelemetryDomainFilter activeDomain = TelemetryDomainFilter.All;
        private TelemetryChartSubMetric activeSubMetric = TelemetryChartSubMetric.Primary;
        private int lastHoveredSample = -1;
        private TimelineMilestonePin? activeMilestonePin;
        private int lastSeatMask = -1;

        public TelemetryChartCanvasElement Canvas => canvas;
        public TelemetryChartGroup ActiveGroup => activeGroup;
        public TelemetrySeriesViewMode ActiveViewMode => activeViewMode;
        public TelemetryDomainFilter ActiveDomainFilter => activeDomain;
        public TelemetryChartSubMetric ActiveSubMetric => activeSubMetric;
        public string CurrentHoverReadout => hoverReadoutLabel?.text ?? string.Empty;
        public string CurrentMilestoneStatus => milestoneStatusLabel?.text ?? string.Empty;
        public uint? SelectedMilestoneSequence => canvas?.SelectedMilestoneSequence;

        public event Action<TimelineMilestonePin> MilestoneActivated;
        public event Action<uint> ShowInFeedRequested;

        public AnalyticsChartsView(VisualElement chartsHeader, VisualElement chartsSlot, FontDefinition? monospaceFont)
        {
            headerHost = chartsHeader;
            slotHost = chartsSlot;
            monoFont = monospaceFont;

            if (headerHost != null) QueryHeaderControls();
            if (slotHost != null) BuildSlotVisuals();
            WireControls();
            RefreshToolbarVisuals();
            RefreshLegendVisuals();
            RefreshReadoutAndMilestoneBar();
        }

        public void ResetView()
        {
            activeGroup = TelemetryChartGroup.MassAndReclaim;
            activeViewMode = TelemetrySeriesViewMode.TeamAggregate;
            activeDomain = TelemetryDomainFilter.All;
            activeSubMetric = TelemetryChartSubMetric.Primary;
            lastHoveredSample = -1;
            activeMilestonePin = null;
            lastSeatMask = -1;

            if (canvas != null)
            {
                canvas.SetSelectedMilestone(null);
                canvas.SetHoverTimeSeconds(null);
                canvas.SetConfiguration(activeGroup, activeViewMode, activeDomain, activeSubMetric);
            }
            RefreshToolbarVisuals();
            RefreshLegendVisuals();
            RefreshReadoutAndMilestoneBar();
        }

        public void ApplySnapshot(SpectatorTelemetrySnapshot snapshot)
        {
            if (slotHost == null || snapshot == null) return;
            activeBuffer = snapshot.TimeSeries;
            canvas?.BindBuffer(activeBuffer);

            int seatMask = ComputeEnabledSeatMask(snapshot);
            if (seatMask != lastSeatMask)
            {
                lastSeatMask = seatMask;
                RefreshLegendVisuals(snapshot);
            }

            RefreshReadoutAndMilestoneBar();
        }

        public void SelectChartGroup(TelemetryChartGroup chartGroup)
        {
            if (activeGroup == chartGroup) return;
            activeGroup = chartGroup;
            if (activeSubMetric == TelemetryChartSubMetric.Tertiary && chartGroup != TelemetryChartGroup.CombatExchange)
                activeSubMetric = TelemetryChartSubMetric.Primary;
            canvas?.SetConfiguration(activeGroup, activeViewMode, activeDomain, activeSubMetric);
            RefreshToolbarVisuals();
            RefreshLegendVisuals();
            RefreshReadoutAndMilestoneBar();
        }

        public void SelectViewMode(TelemetrySeriesViewMode mode)
        {
            if (activeViewMode == mode) return;
            activeViewMode = mode;
            canvas?.SetConfiguration(activeGroup, activeViewMode, activeDomain, activeSubMetric);
            RefreshToolbarVisuals();
            RefreshLegendVisuals();
            RefreshReadoutAndMilestoneBar();
        }

        public void SelectDomainFilter(TelemetryDomainFilter domain)
        {
            if (activeDomain == domain) return;
            activeDomain = domain;
            canvas?.SetConfiguration(activeGroup, activeViewMode, activeDomain, activeSubMetric);
            RefreshToolbarVisuals();
            RefreshReadoutAndMilestoneBar();
        }

        public void SelectSubMetric(TelemetryChartSubMetric metric)
        {
            if (activeSubMetric == metric) return;
            activeSubMetric = metric;
            canvas?.SetConfiguration(activeGroup, activeViewMode, activeDomain, activeSubMetric);
            RefreshToolbarVisuals();
            RefreshReadoutAndMilestoneBar();
        }

        public bool HoverAtTime(double? matchTimeSeconds) => canvas != null && canvas.SetHoverTimeSeconds(matchTimeSeconds);

        public void HighlightMilestone(uint? sequence)
        {
            canvas?.SetSelectedMilestone(sequence);
            if (sequence.HasValue && canvas != null && canvas.TryFindMilestoneBySequence(sequence.Value, out var pin))
                activeMilestonePin = pin;
            else if (!sequence.HasValue)
                activeMilestonePin = null;
            RefreshReadoutAndMilestoneBar();
        }

        public bool TryActivateMilestone(uint sequence, out TimelineMilestonePin activated)
        {
            activated = default;
            if (canvas == null || !canvas.TryFindMilestoneBySequence(sequence, out activated))
                return false;

            canvas.SetSelectedMilestone(sequence);
            canvas.SetHoverTimeSeconds(activated.MatchTimeSeconds);
            activeMilestonePin = activated;
            RefreshReadoutAndMilestoneBar();
            MilestoneActivated?.Invoke(activated);
            return true;
        }

        private void QueryHeaderControls()
        {
            groupMassBtn = headerHost.Q<Button>("chart-group-mass");
            groupEnergyBtn = headerHost.Q<Button>("chart-group-energy");
            groupForcesBtn = headerHost.Q<Button>("chart-group-forces");
            groupCombatBtn = headerHost.Q<Button>("chart-group-combat");
            groupPerfBtn = headerHost.Q<Button>("chart-group-perf");

            modeGroup = headerHost.Q<VisualElement>("chart-mode-group");
            modeTeamBtn = headerHost.Q<Button>("chart-mode-team");
            modeSeatsBtn = headerHost.Q<Button>("chart-mode-seats");

            subMetricGroup = headerHost.Q<VisualElement>("chart-submetric-group");
            subPrimaryBtn = headerHost.Q<Button>("chart-sub-primary");
            subSecondaryBtn = headerHost.Q<Button>("chart-sub-secondary");
            subTertiaryBtn = headerHost.Q<Button>("chart-sub-tertiary");

            domainFilterGroup = headerHost.Q<VisualElement>("chart-domain-group");
            domainAllBtn = headerHost.Q<Button>("chart-domain-all");
            domainLandBtn = headerHost.Q<Button>("chart-domain-land");
            domainSeaBtn = headerHost.Q<Button>("chart-domain-sea");
            domainSubBtn = headerHost.Q<Button>("chart-domain-sub");
            domainAirBtn = headerHost.Q<Button>("chart-domain-air");

            perfBadgeGroup = headerHost.Q<VisualElement>("chart-perf-badge");
        }

        private void BuildSlotVisuals()
        {
            slotHost.Clear();

            var readoutBar = new VisualElement { name = "chart-readout-bar" };
            readoutBar.AddToClassList("charts-readout-bar");

            legendHost = new VisualElement { name = "chart-series-legend" };
            legendHost.AddToClassList("charts-legend");
            BuildLegendChips();
            readoutBar.Add(legendHost);

            hoverReadoutLabel = new Label("00:00 · Awaiting telemetry") { name = "chart-hover-readout" };
            hoverReadoutLabel.AddToClassList("charts-hover-readout");
            hoverReadoutLabel.AddToClassList("tabular-num");
            if (monoFont.HasValue) hoverReadoutLabel.style.unityFontDefinition = monoFont.Value;
            readoutBar.Add(hoverReadoutLabel);

            canvas = new TelemetryChartCanvasElement { name = "telemetry-chart-canvas" };
            canvas.ApplyMonospaceFont(monoFont);
            canvas.HoverChanged += OnCanvasHoverChanged;
            canvas.MilestoneClicked += OnCanvasMilestoneClicked;

            var milestoneBar = new VisualElement { name = "chart-milestone-bar" };
            milestoneBar.AddToClassList("charts-milestone-bar");

            milestoneStatusLabel = new Label("0 TIMELINE MILESTONES") { name = "chart-milestone-status" };
            milestoneStatusLabel.AddToClassList("charts-milestone-status");
            milestoneStatusLabel.AddToClassList("tabular-num");
            if (monoFont.HasValue) milestoneStatusLabel.style.unityFontDefinition = monoFont.Value;
            milestoneBar.Add(milestoneStatusLabel);

            milestoneFeedLinkBtn = new Button { name = "chart-milestone-feed-btn", text = "SYNC FEED" };
            milestoneFeedLinkBtn.AddToClassList("hud-btn");
            milestoneFeedLinkBtn.AddToClassList("hud-btn--small");
            milestoneFeedLinkBtn.AddToClassList("charts-milestone-link--hidden");
            milestoneBar.Add(milestoneFeedLinkBtn);

            slotHost.Add(readoutBar);
            slotHost.Add(canvas);
            slotHost.Add(milestoneBar);
        }

        private void BuildLegendChips()
        {
            teamChips[0] = CreateLegendChip("chart-legend-alpha", "seat-color-0", "TEAM ALPHA", out _);
            teamChips[1] = CreateLegendChip("chart-legend-bravo", "seat-color-4", "TEAM BRAVO", out _);
            legendHost.Add(teamChips[0]);
            legendHost.Add(teamChips[1]);

            for (int i = 0; i < TotalSeats; i++)
            {
                seatChips[i] = CreateLegendChip($"chart-legend-s{i}", $"seat-color-{i}", $"S{i + 1}", out seatChipLabels[i]);
                legendHost.Add(seatChips[i]);
            }

            perfChips[0] = CreateLegendChip("chart-legend-frame", "charts-swatch--energy", "FRAME ms", out _);
            perfChips[1] = CreateLegendChip("chart-legend-ecs", "seat-color-0", "SIM ECS ms", out _);
            perfChips[2] = CreateLegendChip("chart-legend-units", "charts-swatch--mass", "MOBILE UNITS", out _);
            perfChips[3] = CreateLegendChip("chart-legend-proj", "seat-color-7", "PROJ PEAK", out _);
            for (int i = 0; i < perfChips.Length; i++) legendHost.Add(perfChips[i]);
        }

        private VisualElement CreateLegendChip(string name, string swatchClass, string text, out Label textLabel)
        {
            var chip = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            chip.AddToClassList("charts-legend-chip");

            var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
            swatch.AddToClassList("charts-legend-swatch");
            swatch.AddToClassList(swatchClass);
            chip.Add(swatch);

            textLabel = new Label(text) { pickingMode = PickingMode.Ignore };
            textLabel.AddToClassList("charts-legend-label");
            chip.Add(textLabel);
            return chip;
        }

        private void WireControls()
        {
            if (groupMassBtn != null) groupMassBtn.clicked += () => SelectChartGroup(TelemetryChartGroup.MassAndReclaim);
            if (groupEnergyBtn != null) groupEnergyBtn.clicked += () => SelectChartGroup(TelemetryChartGroup.EnergyAndMotherMass);
            if (groupForcesBtn != null) groupForcesBtn.clicked += () => SelectChartGroup(TelemetryChartGroup.ActiveMobileForces);
            if (groupCombatBtn != null) groupCombatBtn.clicked += () => SelectChartGroup(TelemetryChartGroup.CombatExchange);
            if (groupPerfBtn != null) groupPerfBtn.clicked += () => SelectChartGroup(TelemetryChartGroup.PerformanceAndLoad);

            if (modeTeamBtn != null) modeTeamBtn.clicked += () => SelectViewMode(TelemetrySeriesViewMode.TeamAggregate);
            if (modeSeatsBtn != null) modeSeatsBtn.clicked += () => SelectViewMode(TelemetrySeriesViewMode.AllSeats);

            if (subPrimaryBtn != null) subPrimaryBtn.clicked += () => SelectSubMetric(TelemetryChartSubMetric.Primary);
            if (subSecondaryBtn != null) subSecondaryBtn.clicked += () => SelectSubMetric(TelemetryChartSubMetric.Secondary);
            if (subTertiaryBtn != null) subTertiaryBtn.clicked += () => SelectSubMetric(TelemetryChartSubMetric.Tertiary);

            if (domainAllBtn != null) domainAllBtn.clicked += () => SelectDomainFilter(TelemetryDomainFilter.All);
            if (domainLandBtn != null) domainLandBtn.clicked += () => SelectDomainFilter(TelemetryDomainFilter.Land);
            if (domainSeaBtn != null) domainSeaBtn.clicked += () => SelectDomainFilter(TelemetryDomainFilter.SeaSurface);
            if (domainSubBtn != null) domainSubBtn.clicked += () => SelectDomainFilter(TelemetryDomainFilter.Submerged);
            if (domainAirBtn != null) domainAirBtn.clicked += () => SelectDomainFilter(TelemetryDomainFilter.Air);

            if (milestoneFeedLinkBtn != null)
            {
                milestoneFeedLinkBtn.clicked += () =>
                {
                    if (activeMilestonePin.HasValue)
                        ShowInFeedRequested?.Invoke(activeMilestonePin.Value.Sequence);
                };
            }
        }

        private void OnCanvasHoverChanged(int sampleIndex, TimelineMilestonePin? hoveredPin)
        {
            lastHoveredSample = sampleIndex;
            if (hoveredPin.HasValue) activeMilestonePin = hoveredPin;
            else if (canvas != null && canvas.SelectedMilestoneSequence.HasValue &&
                     canvas.TryFindMilestoneBySequence(canvas.SelectedMilestoneSequence.Value, out var selectedPin))
                activeMilestonePin = selectedPin;
            else
                activeMilestonePin = null;

            RefreshReadoutAndMilestoneBar();
        }

        private void OnCanvasMilestoneClicked(TimelineMilestonePin pin)
        {
            activeMilestonePin = pin;
            RefreshReadoutAndMilestoneBar();
            MilestoneActivated?.Invoke(pin);
        }

        private void RefreshToolbarVisuals()
        {
            ToggleClass(groupMassBtn, "hud-btn--active", activeGroup == TelemetryChartGroup.MassAndReclaim);
            ToggleClass(groupEnergyBtn, "hud-btn--active", activeGroup == TelemetryChartGroup.EnergyAndMotherMass);
            ToggleClass(groupForcesBtn, "hud-btn--active", activeGroup == TelemetryChartGroup.ActiveMobileForces);
            ToggleClass(groupCombatBtn, "hud-btn--active", activeGroup == TelemetryChartGroup.CombatExchange);
            ToggleClass(groupPerfBtn, "hud-btn--active", activeGroup == TelemetryChartGroup.PerformanceAndLoad);

            bool isPerf = activeGroup == TelemetryChartGroup.PerformanceAndLoad;
            bool isForces = activeGroup == TelemetryChartGroup.ActiveMobileForces;
            bool hasSubMetrics = activeGroup == TelemetryChartGroup.MassAndReclaim ||
                                 activeGroup == TelemetryChartGroup.EnergyAndMotherMass ||
                                 activeGroup == TelemetryChartGroup.CombatExchange;

            ToggleClass(modeGroup, "charts-toolbar-group--hidden", isPerf);
            ToggleClass(modeTeamBtn, "hud-btn--active", activeViewMode == TelemetrySeriesViewMode.TeamAggregate);
            ToggleClass(modeSeatsBtn, "hud-btn--active", activeViewMode == TelemetrySeriesViewMode.AllSeats);

            ToggleClass(subMetricGroup, "charts-toolbar-group--hidden", !hasSubMetrics);
            ToggleClass(domainFilterGroup, "charts-toolbar-group--hidden", !isForces);
            ToggleClass(perfBadgeGroup, "charts-toolbar-group--hidden", !isPerf);

            if (hasSubMetrics)
            {
                if (activeGroup == TelemetryChartGroup.MassAndReclaim)
                {
                    if (subPrimaryBtn != null) subPrimaryBtn.text = "MASS/S";
                    if (subSecondaryBtn != null) subSecondaryBtn.text = "RECLAIM";
                    ToggleClass(subTertiaryBtn, "charts-toolbar-group--hidden", true);
                }
                else if (activeGroup == TelemetryChartGroup.EnergyAndMotherMass)
                {
                    if (subPrimaryBtn != null) subPrimaryBtn.text = "ENERGY/S";
                    if (subSecondaryBtn != null) subSecondaryBtn.text = "MOTHER-MASS";
                    ToggleClass(subTertiaryBtn, "charts-toolbar-group--hidden", true);
                }
                else
                {
                    if (subPrimaryBtn != null) subPrimaryBtn.text = "DAMAGE";
                    if (subSecondaryBtn != null) subSecondaryBtn.text = "KILLED M";
                    if (subTertiaryBtn != null) subTertiaryBtn.text = "LOST M";
                    ToggleClass(subTertiaryBtn, "charts-toolbar-group--hidden", false);
                }

                ToggleClass(subPrimaryBtn, "hud-btn--active", activeSubMetric == TelemetryChartSubMetric.Primary);
                ToggleClass(subSecondaryBtn, "hud-btn--active", activeSubMetric == TelemetryChartSubMetric.Secondary);
                ToggleClass(subTertiaryBtn, "hud-btn--active", activeSubMetric == TelemetryChartSubMetric.Tertiary);
            }

            if (isForces)
            {
                ToggleClass(domainAllBtn, "hud-btn--active", activeDomain == TelemetryDomainFilter.All);
                ToggleClass(domainLandBtn, "hud-btn--active", activeDomain == TelemetryDomainFilter.Land);
                ToggleClass(domainSeaBtn, "hud-btn--active", activeDomain == TelemetryDomainFilter.SeaSurface);
                ToggleClass(domainSubBtn, "hud-btn--active", activeDomain == TelemetryDomainFilter.Submerged);
                ToggleClass(domainAirBtn, "hud-btn--active", activeDomain == TelemetryDomainFilter.Air);
            }
        }

        private void RefreshLegendVisuals(SpectatorTelemetrySnapshot snapshot = null)
        {
            if (legendHost == null) return;
            bool isPerf = activeGroup == TelemetryChartGroup.PerformanceAndLoad;
            bool showTeams = !isPerf && activeViewMode == TelemetrySeriesViewMode.TeamAggregate;
            bool showSeats = !isPerf && activeViewMode == TelemetrySeriesViewMode.AllSeats;

            int team = activeBuffer?.ObserverTeam ?? -1;
            for (int i = 0; i < teamChips.Length; i++)
                ToggleClass(teamChips[i], "charts-legend-chip--hidden", !showTeams || team >= 0 && i != team);

            for (int i = 0; i < perfChips.Length; i++)
                ToggleClass(perfChips[i], "charts-legend-chip--hidden", !isPerf || team >= 0 && i == 3);

            for (int i = 0; i < TotalSeats; i++)
            {
                bool enabled = true;
                if (snapshot != null)
                {
                    enabled = snapshot.Seats[i].Enabled;
                    seatChipLabels[i].text = FormattableString.Invariant($"S{i + 1}");
                }
                else if (activeBuffer != null && activeBuffer.Count > 0)
                {
                    enabled = activeBuffer.GetSeatSample(activeBuffer.Count - 1, i).Enabled;
                }
                ToggleClass(seatChips[i], "charts-legend-chip--hidden", !showSeats || !enabled);
            }
        }

        private void RefreshReadoutAndMilestoneBar()
        {
            if (hoverReadoutLabel == null || milestoneStatusLabel == null) return;

            if (activeBuffer == null || activeBuffer.Count == 0)
            {
                hoverReadoutLabel.text = "00:00 · Awaiting 1 Hz telemetry";
                milestoneStatusLabel.text = "0 TIMELINE MILESTONES";
                ToggleClass(milestoneFeedLinkBtn, "charts-milestone-link--hidden", true);
                return;
            }

            int idx = lastHoveredSample >= 0 && lastHoveredSample < activeBuffer.Count
                ? lastHoveredSample
                : activeBuffer.Count - 1;
            ref readonly var sample = ref activeBuffer.GetSample(idx);
            string clock = SpectatorFormatters.FormatClock(sample.MatchTimeSeconds);
            string prefix = lastHoveredSample >= 0 ? $"⌖ {clock}" : $"LIVE {clock}";

            hoverReadoutLabel.text = FormatSampleReadout(prefix, idx, sample);

            if (activeMilestonePin.HasValue)
            {
                var pin = activeMilestonePin.Value;
                string focusHint = pin.HasLocation ? " · ⌖ LOCATED" : "";
                milestoneStatusLabel.text = FormattableString.Invariant($"◆ {pin.Summary}{focusHint}");
                ToggleClass(milestoneFeedLinkBtn, "charts-milestone-link--hidden", false);
            }
            else
            {
                int milestoneCount = activeBuffer.Milestones.Count;
                milestoneStatusLabel.text = milestoneCount > 0
                    ? FormattableString.Invariant($"{milestoneCount} MILESTONES · CLICK DIAMOND PIN TO FOCUS CAMERA & SYNC FEED")
                    : "0 MILESTONES · KEY DOCTRINE EVENTS AUTO-PIN ON TIMELINE";
                ToggleClass(milestoneFeedLinkBtn, "charts-milestone-link--hidden", true);
            }
        }

        private string FormatSampleReadout(string prefix, int sampleIndex, in TelemetryTimeSeriesSample sample)
        {
            if (activeGroup == TelemetryChartGroup.PerformanceAndLoad)
            {
                string budgetState = sample.FrameMs > PerformanceTelemetrySnapshot.TargetFrameBudgetMs ? "OVER" : "OK";
                if (activeBuffer.ObserverTeam >= 0)
                    return FormattableString.Invariant($"{prefix}  FRAME {sample.FrameMs:0.0} ms ({budgetState}) · ECS {sample.SimEcsMs:0.0} ms · UNITS {sample.ActiveMobileUnits}");
                return FormattableString.Invariant(
                    $"{prefix}  FRAME {sample.FrameMs:0.0} ms ({budgetState}) · ECS {sample.SimEcsMs:0.0} ms · UNITS {sample.ActiveMobileUnits} · PROJ {sample.PeakInFlightProjectiles}");
            }

            if (activeBuffer.ObserverTeam >= 0 && activeGroup == TelemetryChartGroup.CombatExchange &&
                activeSubMetric != TelemetryChartSubMetric.Tertiary)
                prefix += " · CONFIRMED ONLY";
            if (activeViewMode == TelemetrySeriesViewMode.TeamAggregate)
            {
                int team = activeBuffer.ObserverTeam;
                if (team >= 0)
                {
                    double value = activeBuffer.ReadTeamValue(sampleIndex, (byte)team, activeGroup, activeSubMetric, activeDomain);
                    string domain = activeGroup == TelemetryChartGroup.ActiveMobileForces ? $"[{FormatDomainTag(activeDomain)}] " : "";
                    return FormattableString.Invariant($"{prefix}  {domain}{(team == 0 ? "ALPHA" : "BRAVO")} {FormatCompact(value)}");
                }
                return activeGroup switch
                {
                    TelemetryChartGroup.MassAndReclaim => FormattableString.Invariant(
                        $"{prefix}  A {sample.TeamAlpha.MassInflowRate:0.0}/s (RCL {SpectatorFormatters.FormatMass(sample.TeamAlpha.CumulativeMassReclaimed)})  |  B {sample.TeamBravo.MassInflowRate:0.0}/s (RCL {SpectatorFormatters.FormatMass(sample.TeamBravo.CumulativeMassReclaimed)})"),
                    TelemetryChartGroup.EnergyAndMotherMass => FormattableString.Invariant(
                        $"{prefix}  A {sample.TeamAlpha.EnergyGenerationRate:0.0} E/s · MM {SpectatorFormatters.FormatMass(sample.TeamAlpha.MotherMassStored)}  |  B {sample.TeamBravo.EnergyGenerationRate:0.0} E/s · MM {SpectatorFormatters.FormatMass(sample.TeamBravo.MotherMassStored)}"),
                    TelemetryChartGroup.ActiveMobileForces => FormattableString.Invariant(
                        $"{prefix}  [{FormatDomainTag(activeDomain)}]  ALPHA {sample.TeamAlpha.GetActiveMobileUnits(activeDomain)}  |  BRAVO {sample.TeamBravo.GetActiveMobileUnits(activeDomain)}"),
                    TelemetryChartGroup.CombatExchange => FormattableString.Invariant(
                        $"{prefix}  A DMG {SpectatorFormatters.FormatMass(sample.TeamAlpha.CumulativeDamageDealt)} (K {SpectatorFormatters.FormatMass(sample.TeamAlpha.CumulativeMassKilled)} / L {SpectatorFormatters.FormatMass(sample.TeamAlpha.CumulativeMassLost)})  |  B DMG {SpectatorFormatters.FormatMass(sample.TeamBravo.CumulativeDamageDealt)} (K {SpectatorFormatters.FormatMass(sample.TeamBravo.CumulativeMassKilled)} / L {SpectatorFormatters.FormatMass(sample.TeamBravo.CumulativeMassLost)})"),
                    _ => prefix
                };
            }

            // 8-Seat compact summary readout for active metric
            string unitSuffix = activeGroup switch
            {
                TelemetryChartGroup.MassAndReclaim when activeSubMetric == TelemetryChartSubMetric.Primary => "/s",
                TelemetryChartGroup.EnergyAndMotherMass when activeSubMetric == TelemetryChartSubMetric.Primary => " E/s",
                _ => string.Empty
            };

            string readout = prefix;
            for (int seat = 0; seat < TotalSeats; seat++)
            {
                ref readonly var s = ref activeBuffer.GetSeatSample(sampleIndex, seat);
                if (!s.Enabled) continue;
                double val = activeBuffer.ReadSeatValue(sampleIndex, seat, activeGroup, activeSubMetric, activeDomain);
                readout += FormattableString.Invariant($"  S{seat + 1}:{FormatCompact(val)}{unitSuffix}");
            }
            return readout;
        }

        private static int ComputeEnabledSeatMask(SpectatorTelemetrySnapshot snapshot)
        {
            int mask = 0;
            for (int i = 0; i < TotalSeats; i++)
                if (snapshot.Seats[i].Enabled) mask |= 1 << i;
            return mask;
        }

        private static string FormatDomainTag(TelemetryDomainFilter domain) => domain switch
        {
            TelemetryDomainFilter.Land => "LAND",
            TelemetryDomainFilter.SeaSurface => "SEA",
            TelemetryDomainFilter.Submerged => "SUB",
            TelemetryDomainFilter.Air => "AIR",
            _ => "ALL DOMAINS"
        };

        private static string FormatCompact(double value)
        {
            if (value >= 10000.0) return (value / 1000.0).ToString("0.0", CultureInfo.InvariantCulture) + "k";
            if (value >= 100.0) return value.ToString("0", CultureInfo.InvariantCulture);
            return value.ToString("0.#", CultureInfo.InvariantCulture);
        }

        private static void ToggleClass(VisualElement element, string className, bool enabled)
        {
            if (element == null) return;
            if (enabled) element.AddToClassList(className);
            else element.RemoveFromClassList(className);
        }
    }
}

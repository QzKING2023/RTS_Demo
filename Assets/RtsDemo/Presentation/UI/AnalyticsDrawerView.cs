using System;
using System.Collections.Generic;
using System.Globalization;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation.UI
{
    public sealed class AnalyticsDrawerView
    {
        private const int TotalSeats = MatchLaunchConfig.SeatCount;
        private const int MaxRenderedEvents = 160;

        private readonly VisualElement host;
        private readonly LedgerRowRefs[] ledgerRows = new LedgerRowRefs[TotalSeats];
        private readonly List<DoctrineEventEntry> filteredScratch = new();

        private Button tabLedgerBtn;
        private Button tabEventsBtn;
        private Button tabChartsBtn;

        private VisualElement ledgerFiltersGroup;
        private Button ledgerCatAllBtn;
        private Button ledgerCatExchangeBtn;
        private Button ledgerCatEconomyBtn;
        private Button ledgerCatForcesBtn;

        private VisualElement eventFiltersGroup;
        private Button eventFactionAllBtn;
        private Button eventFactionAtlasBtn;
        private Button eventFactionLatticeBtn;
        private Button eventFactionAmalgamBtn;
        private Button eventSeatCycleBtn;
        private Button eventCatAllBtn;
        private Button eventCatKeyBtn;
        private Button eventCatEconBtn;
        private Button eventCatTechBtn;
        private Button eventCatTacticsBtn;
        private Button eventCatDoctrineBtn;
        private Button eventCatKoBtn;

        private VisualElement chartsHeaderGroup;
        private Label matchResultLabel;
        private Button closeBtn;

        private VisualElement ledgerPane;
        private VisualElement ledgerTable;
        private VisualElement ledgerRowsHost;
        private Label ledgerScope, exchangeScope;
        private VisualElement eventsPane;
        private Label eventFeedCountLabel;
        private ScrollView eventsScroll;
        private VisualElement chartsPane;
        private VisualElement chartsSlot;
        private AnalyticsChartsView chartsView;

        private SpectatorAnalyticsState state;
        private SpectatorTelemetrySnapshot lastSnapshot;
        private FontDefinition? monoFont;
        private bool keyMilestonesOnly;
        private Faction? filterFaction;
        private byte? filterSeat;
        private DoctrineEventFilterCategory filterCategory = DoctrineEventFilterCategory.All;
        private uint? highlightedEventSequence;
        private int lastEventRenderVersion = -1;
        private int lastEventSourceCount = -1;
        private uint lastEventTailSequence;
        private int filterRevision;

        public VisualElement ChartsSlot => chartsSlot;
        public AnalyticsChartsView ChartsView => chartsView;
        public AnalyticsDrawerTab ActiveTab => state?.Tab ?? AnalyticsDrawerTab.Ledger;
        public LedgerCategoryView ActiveLedgerCategory => state?.LedgerCategory ?? LedgerCategoryView.All;
        public TelemetryChartGroup ActiveChartGroup => chartsView?.ActiveGroup ?? TelemetryChartGroup.MassAndReclaim;
        public TelemetrySeriesViewMode ActiveChartViewMode => chartsView?.ActiveViewMode ?? TelemetrySeriesViewMode.TeamAggregate;
        public TelemetryDomainFilter ActiveChartDomainFilter => chartsView?.ActiveDomainFilter ?? TelemetryDomainFilter.All;
        public TelemetryChartSubMetric ActiveChartSubMetric => chartsView?.ActiveSubMetric ?? TelemetryChartSubMetric.Primary;
        public uint? HighlightedEventSequence => highlightedEventSequence;
        public Faction? FilterFaction => filterFaction;
        public byte? FilterSeat => filterSeat;
        public DoctrineEventFilterCategory FilterCategory => filterCategory;
        public bool KeyMilestonesOnly => keyMilestonesOnly;

        public event Action CloseRequested;
        public event Action<AnalyticsDrawerTab> TabChanged;
        public event Action<DoctrineEventEntry> EventFocusRequested;
        public event Action<TimelineMilestonePin> MilestonePinActivated;

        public AnalyticsDrawerView(VisualElement drawerHost, SpectatorAnalyticsState analyticsState, FontDefinition? monospaceFont)
        {
            host = drawerHost;
            state = analyticsState ?? new SpectatorAnalyticsState();
            monoFont = monospaceFont;

            if (host == null) return;
            QueryElements();
            BuildLedgerRows();
            chartsView = new AnalyticsChartsView(chartsHeaderGroup, chartsSlot, monoFont);
            chartsView.MilestoneActivated += OnMilestonePinActivated;
            chartsView.ShowInFeedRequested += OnShowMilestoneInFeedRequested;
            WireControls();
            RefreshTabAndFilterVisuals();
        }

        public void SetState(SpectatorAnalyticsState analyticsState)
        {
            state = analyticsState ?? new SpectatorAnalyticsState();
            InvalidateEventFeed();
            RefreshTabAndFilterVisuals();
        }

        public void ResetFilters()
        {
            filterFaction = null;
            filterSeat = null;
            filterCategory = DoctrineEventFilterCategory.All;
            keyMilestonesOnly = false;
            highlightedEventSequence = null;
            filterRevision++;
            InvalidateEventFeed();
            chartsView?.ResetView();
            RefreshTabAndFilterVisuals();
            if (lastSnapshot != null) RefreshEventFeed(force: true);
        }

        public void SelectChartGroup(TelemetryChartGroup group) => chartsView?.SelectChartGroup(group);
        public void SelectChartViewMode(TelemetrySeriesViewMode mode) => chartsView?.SelectViewMode(mode);
        public void SelectChartDomainFilter(TelemetryDomainFilter domain) => chartsView?.SelectDomainFilter(domain);
        public void SelectChartSubMetric(TelemetryChartSubMetric subMetric) => chartsView?.SelectSubMetric(subMetric);
        public bool HoverChartAtTime(double? matchTimeSeconds) => chartsView != null && chartsView.HoverAtTime(matchTimeSeconds);

        public void HighlightEvent(uint? sequence)
        {
            highlightedEventSequence = sequence;
            chartsView?.HighlightMilestone(sequence);
            ApplyEventRowSelectionVisuals();
        }

        public bool TryActivateChartMilestone(uint sequence, out TimelineMilestonePin pin)
        {
            pin = default;
            return chartsView != null && chartsView.TryActivateMilestone(sequence, out pin);
        }

        public void SelectTab(AnalyticsDrawerTab tab)
        {
            if (state == null) return;
            bool changed = state.Tab != tab;
            state.Tab = tab;
            RefreshTabAndFilterVisuals();
            if (tab == AnalyticsDrawerTab.EventFeed) RefreshEventFeed(force: false);
            if (changed) TabChanged?.Invoke(tab);
        }

        public void SelectLedgerCategory(LedgerCategoryView category)
        {
            if (state == null) return;
            state.LedgerCategory = category;
            RefreshTabAndFilterVisuals();
            if (open && lastSnapshot != null) BindLedger(lastSnapshot);
        }

        public void SetEventFilters(Faction? faction, byte? seat, DoctrineEventFilterCategory category, bool milestonesOnly = false)
        {
            filterFaction = faction;
            filterSeat = seat;
            filterCategory = category;
            keyMilestonesOnly = milestonesOnly;
            filterRevision++;
            InvalidateEventFeed();
            RefreshTabAndFilterVisuals();
            RefreshEventFeed(force: true);
        }

        private bool open;
        private object ledgerMatchToken;
        private uint ledgerTick;
        private bool ledgerFinished;

        public void SetOpen(bool value)
        {
            if (open == value) return;
            open = value;
            ledgerMatchToken = null;
            if (open && lastSnapshot != null) ApplySnapshot(lastSnapshot);
        }

        public void ApplySnapshot(SpectatorTelemetrySnapshot data)
        {
            if (host == null || data == null) return;
            lastSnapshot = data;

            // Sync standalone snapshots (e.g. unit/PlayMode tests) into state when not already present.
            if (data.DoctrineEvents != null && data.DoctrineEvents.Count > 0 &&
                (state.Entries.Count == 0 || state.Entries[state.Entries.Count - 1].Event.Sequence !=
                    data.DoctrineEvents[data.DoctrineEvents.Count - 1].Event.Sequence))
            {
                for (int i = 0; i < data.DoctrineEvents.Count; i++)
                    state.AppendEvent(data.DoctrineEvents[i].Event);
            }

            // Rebind even a closed drawer when the observer changes. A previously selected
            // milestone must no longer be actionable through the chart or event feed.
            if (!open && ledgerMatchToken == data.DoctrineMatchToken && ledgerMatchToken != null) return;
            if (data.DoctrineMatchToken == null || ledgerMatchToken != data.DoctrineMatchToken ||
                ledgerTick != data.Tick || ledgerFinished != data.Finished)
            {
                BindMatchResult(data);
                BindLedger(data);
                ledgerMatchToken = data.DoctrineMatchToken;
                ledgerTick = data.Tick;
                ledgerFinished = data.Finished;
            }
            RefreshEventFeed(force: !open);
            chartsView?.ApplySnapshot(data);
        }

        private void QueryElements()
        {
            tabLedgerBtn = host.Q<Button>("drawer-tab-ledger");
            tabEventsBtn = host.Q<Button>("drawer-tab-events");
            tabChartsBtn = host.Q<Button>("drawer-tab-charts");

            ledgerFiltersGroup = host.Q<VisualElement>("drawer-ledger-filters");
            ledgerCatAllBtn = host.Q<Button>("ledger-cat-all");
            ledgerCatExchangeBtn = host.Q<Button>("ledger-cat-exchange");
            ledgerCatEconomyBtn = host.Q<Button>("ledger-cat-economy");
            ledgerCatForcesBtn = host.Q<Button>("ledger-cat-forces");

            eventFiltersGroup = host.Q<VisualElement>("drawer-event-filters");
            eventFactionAllBtn = host.Q<Button>("event-faction-all");
            eventFactionAtlasBtn = host.Q<Button>("event-faction-atlas");
            eventFactionLatticeBtn = host.Q<Button>("event-faction-lattice");
            eventFactionAmalgamBtn = host.Q<Button>("event-faction-amalgam");
            eventSeatCycleBtn = host.Q<Button>("event-seat-cycle");
            eventCatAllBtn = host.Q<Button>("event-cat-all");
            eventCatKeyBtn = host.Q<Button>("event-cat-key");
            eventCatEconBtn = host.Q<Button>("event-cat-econ");
            eventCatTechBtn = host.Q<Button>("event-cat-tech");
            eventCatTacticsBtn = host.Q<Button>("event-cat-tactics");
            eventCatDoctrineBtn = host.Q<Button>("event-cat-doctrine");
            eventCatKoBtn = host.Q<Button>("event-cat-ko");

            chartsHeaderGroup = host.Q<VisualElement>("drawer-charts-header");
            matchResultLabel = host.Q<Label>("drawer-match-result");
            closeBtn = host.Q<Button>("drawer-close-btn");

            ledgerPane = host.Q<VisualElement>("drawer-ledger-pane");
            ledgerTable = host.Q<VisualElement>("ledger-table");
            ledgerRowsHost = host.Q<VisualElement>("ledger-rows-host");
            ledgerScope = host.Q<Label>("ledger-scope");
            exchangeScope = host.Q<Label>("ledger-grp-exchange");
            eventsPane = host.Q<VisualElement>("drawer-events-pane");
            eventFeedCountLabel = host.Q<Label>("event-feed-count");
            eventsScroll = host.Q<ScrollView>("doctrine-events-scroll");
            chartsPane = host.Q<VisualElement>("drawer-charts-pane");
            chartsSlot = host.Q<VisualElement>("analytics-charts-slot");
        }

        private void BuildLedgerRows()
        {
            if (ledgerRowsHost == null) return;
            ledgerRowsHost.Clear();

            for (int i = 0; i < TotalSeats; i++)
            {
                var row = new VisualElement { name = $"ledger-row-{i}" };
                row.AddToClassList("ledger-row");
                if ((i & 1) == 1) row.AddToClassList("ledger-row--alt");
                if (i == 4) row.AddToClassList("ledger-row--bravo-start");

                var seatCell = new VisualElement { pickingMode = PickingMode.Ignore };
                seatCell.AddToClassList("ledger-col-seat");

                var colorBar = new VisualElement { name = $"ledger-row-{i}-bar", pickingMode = PickingMode.Ignore };
                colorBar.AddToClassList("ledger-seat-bar");
                colorBar.AddToClassList($"seat-color-{i}");
                seatCell.Add(colorBar);

                var badge = new FactionBadgeElement { name = $"ledger-row-{i}-badge" };
                badge.AddToClassList("ledger-seat-badge");
                seatCell.Add(badge);

                var nameLabel = new Label($"S{i + 1}") { name = $"ledger-row-{i}-name" };
                nameLabel.AddToClassList("ledger-seat-name");
                seatCell.Add(nameLabel);

                var koLabel = new Label("OUT") { name = $"ledger-row-{i}-ko" };
                koLabel.AddToClassList("ledger-seat-ko");
                seatCell.Add(koLabel);

                row.Add(seatCell);

                var dmg = CreateCell($"ledger-row-{i}-dmg", "ledger-col-dmg", "ledger-cat-exchange", "ledger-cell--primary");
                var shield = CreateCell($"ledger-row-{i}-shield", "ledger-col-shield", "ledger-cat-exchange", "ledger-cell--shield");
                var kl = CreateCell($"ledger-row-{i}-kl", "ledger-col-kl", "ledger-cat-exchange", "ledger-cell--primary");

                var mass = CreateCell($"ledger-row-{i}-mass", "ledger-col-mass", "ledger-cat-economy", "ledger-cell--mass");
                var sources = CreateCell($"ledger-row-{i}-sources", "ledger-col-sources", "ledger-cat-economy", "ledger-cell--mass");
                var loss = CreateCell($"ledger-row-{i}-loss", "ledger-col-loss", "ledger-cat-economy", null);
                var energy = CreateCell($"ledger-row-{i}-energy", "ledger-col-energy", "ledger-cat-economy", "ledger-cell--energy");
                var stall = CreateCell($"ledger-row-{i}-stall", "ledger-col-stall", "ledger-cat-economy", null);

                var land = CreateCell($"ledger-row-{i}-land", "ledger-col-domain", "ledger-cat-forces", "ledger-col-domain--first");
                var sea = CreateCell($"ledger-row-{i}-sea", "ledger-col-domain", "ledger-cat-forces", null);
                var sub = CreateCell($"ledger-row-{i}-sub", "ledger-col-domain", "ledger-cat-forces", null);
                var air = CreateCell($"ledger-row-{i}-air", "ledger-col-domain", "ledger-cat-forces", null);
                var exp = CreateCell($"ledger-row-{i}-exp", "ledger-col-domain", "ledger-cat-forces", "ledger-cell--primary");

                row.Add(dmg);
                row.Add(shield);
                row.Add(kl);
                row.Add(mass);
                row.Add(sources);
                row.Add(loss);
                row.Add(energy);
                row.Add(stall);
                row.Add(land);
                row.Add(sea);
                row.Add(sub);
                row.Add(air);
                row.Add(exp);

                ledgerRowsHost.Add(row);
                ledgerRows[i] = new LedgerRowRefs
                {
                    Row = row,
                    ColorBar = colorBar,
                    Badge = badge,
                    NameLabel = nameLabel,
                    KoLabel = koLabel,
                    DmgLabel = dmg,
                    ShieldLabel = shield,
                    KlLabel = kl,
                    MassLabel = mass,
                    SourcesLabel = sources,
                    LossLabel = loss,
                    EnergyLabel = energy,
                    StallLabel = stall,
                    LandLabel = land,
                    SeaLabel = sea,
                    SubLabel = sub,
                    AirLabel = air,
                    ExpLabel = exp
                };
            }
        }

        private Label CreateCell(string name, string colClass, string catClass, string toneClass)
        {
            var label = new Label("0") { name = name };
            label.AddToClassList("ledger-cell");
            label.AddToClassList("tabular-num");
            label.AddToClassList(colClass);
            label.AddToClassList(catClass);
            if (!string.IsNullOrEmpty(toneClass)) label.AddToClassList(toneClass);
            if (monoFont.HasValue) label.style.unityFontDefinition = monoFont.Value;
            return label;
        }

        private void WireControls()
        {
            if (tabLedgerBtn != null) tabLedgerBtn.clicked += () => SelectTab(AnalyticsDrawerTab.Ledger);
            if (tabEventsBtn != null) tabEventsBtn.clicked += () => SelectTab(AnalyticsDrawerTab.EventFeed);
            if (tabChartsBtn != null) tabChartsBtn.clicked += () => SelectTab(AnalyticsDrawerTab.Charts);

            if (ledgerCatAllBtn != null) ledgerCatAllBtn.clicked += () => SelectLedgerCategory(LedgerCategoryView.All);
            if (ledgerCatExchangeBtn != null) ledgerCatExchangeBtn.clicked += () => SelectLedgerCategory(LedgerCategoryView.CombatExchange);
            if (ledgerCatEconomyBtn != null) ledgerCatEconomyBtn.clicked += () => SelectLedgerCategory(LedgerCategoryView.MassAndEnergy);
            if (ledgerCatForcesBtn != null) ledgerCatForcesBtn.clicked += () => SelectLedgerCategory(LedgerCategoryView.CombatDomains);

            if (eventFactionAllBtn != null) eventFactionAllBtn.clicked += () => SetEventFilters(null, filterSeat, filterCategory, keyMilestonesOnly);
            if (eventFactionAtlasBtn != null) eventFactionAtlasBtn.clicked += () => SetEventFilters(Faction.Atlas, filterSeat, filterCategory, keyMilestonesOnly);
            if (eventFactionLatticeBtn != null) eventFactionLatticeBtn.clicked += () => SetEventFilters(Faction.Lattice, filterSeat, filterCategory, keyMilestonesOnly);
            if (eventFactionAmalgamBtn != null) eventFactionAmalgamBtn.clicked += () => SetEventFilters(Faction.Amalgam, filterSeat, filterCategory, keyMilestonesOnly);
            if (eventSeatCycleBtn != null)
            {
                eventSeatCycleBtn.clicked += () =>
                {
                    byte? next = !filterSeat.HasValue ? (byte)0
                        : filterSeat.Value + 1 < TotalSeats ? (byte)(filterSeat.Value + 1) : (byte?)null;
                    SetEventFilters(filterFaction, next, filterCategory, keyMilestonesOnly);
                };
            }

            if (eventCatAllBtn != null) eventCatAllBtn.clicked += () => SetEventFilters(filterFaction, filterSeat, DoctrineEventFilterCategory.All, false);
            if (eventCatKeyBtn != null) eventCatKeyBtn.clicked += () => SetEventFilters(filterFaction, filterSeat, DoctrineEventFilterCategory.All, true);
            if (eventCatEconBtn != null) eventCatEconBtn.clicked += () => SetEventFilters(filterFaction, filterSeat, DoctrineEventFilterCategory.Economy, false);
            if (eventCatTechBtn != null) eventCatTechBtn.clicked += () => SetEventFilters(filterFaction, filterSeat, DoctrineEventFilterCategory.Technology, false);
            if (eventCatTacticsBtn != null) eventCatTacticsBtn.clicked += () => SetEventFilters(filterFaction, filterSeat, DoctrineEventFilterCategory.Objectives, false);
            if (eventCatDoctrineBtn != null) eventCatDoctrineBtn.clicked += () => SetEventFilters(filterFaction, filterSeat, DoctrineEventFilterCategory.FactionMechanics, false);
            if (eventCatKoBtn != null) eventCatKoBtn.clicked += () => SetEventFilters(filterFaction, filterSeat, DoctrineEventFilterCategory.Elimination, false);

            if (closeBtn != null) closeBtn.clicked += () => CloseRequested?.Invoke();
        }

        private void RefreshTabAndFilterVisuals()
        {
            var tab = state?.Tab ?? AnalyticsDrawerTab.Ledger;
            var category = state?.LedgerCategory ?? LedgerCategoryView.All;

            ToggleClass(tabLedgerBtn, "hud-btn--active", tab == AnalyticsDrawerTab.Ledger);
            ToggleClass(tabEventsBtn, "hud-btn--active", tab == AnalyticsDrawerTab.EventFeed);
            ToggleClass(tabChartsBtn, "hud-btn--active", tab == AnalyticsDrawerTab.Charts);

            ToggleClass(ledgerPane, "drawer-pane--hidden", tab != AnalyticsDrawerTab.Ledger);
            ToggleClass(eventsPane, "drawer-pane--hidden", tab != AnalyticsDrawerTab.EventFeed);
            ToggleClass(chartsPane, "drawer-pane--hidden", tab != AnalyticsDrawerTab.Charts);

            ToggleClass(ledgerFiltersGroup, "drawer-filter-group--hidden", tab != AnalyticsDrawerTab.Ledger);
            ToggleClass(eventFiltersGroup, "drawer-filter-group--hidden", tab != AnalyticsDrawerTab.EventFeed);
            ToggleClass(chartsHeaderGroup, "drawer-filter-group--hidden", tab != AnalyticsDrawerTab.Charts);

            ToggleClass(ledgerCatAllBtn, "hud-btn--active", category == LedgerCategoryView.All);
            ToggleClass(ledgerCatExchangeBtn, "hud-btn--active", category == LedgerCategoryView.CombatExchange);
            ToggleClass(ledgerCatEconomyBtn, "hud-btn--active", category == LedgerCategoryView.MassAndEnergy);
            ToggleClass(ledgerCatForcesBtn, "hud-btn--active", category == LedgerCategoryView.CombatDomains);

            ToggleClass(ledgerTable, "ledger-table--cat-exchange", category == LedgerCategoryView.CombatExchange);
            ToggleClass(ledgerTable, "ledger-table--cat-economy", category == LedgerCategoryView.MassAndEnergy);
            ToggleClass(ledgerTable, "ledger-table--cat-forces", category == LedgerCategoryView.CombatDomains);

            ToggleClass(eventFactionAllBtn, "hud-btn--active", !filterFaction.HasValue);
            ToggleClass(eventFactionAtlasBtn, "hud-btn--active", filterFaction == Faction.Atlas);
            ToggleClass(eventFactionLatticeBtn, "hud-btn--active", filterFaction == Faction.Lattice);
            ToggleClass(eventFactionAmalgamBtn, "hud-btn--active", filterFaction == Faction.Amalgam);
            if (eventSeatCycleBtn != null)
            {
                eventSeatCycleBtn.text = filterSeat.HasValue
                    ? FormattableString.Invariant($"SEAT: S{filterSeat.Value + 1}")
                    : "SEAT: ALL";
                ToggleClass(eventSeatCycleBtn, "hud-btn--active", filterSeat.HasValue);
            }

            ToggleClass(eventCatAllBtn, "hud-btn--active", !keyMilestonesOnly && filterCategory == DoctrineEventFilterCategory.All);
            ToggleClass(eventCatKeyBtn, "hud-btn--active", keyMilestonesOnly);
            ToggleClass(eventCatEconBtn, "hud-btn--active", !keyMilestonesOnly && filterCategory == DoctrineEventFilterCategory.Economy);
            ToggleClass(eventCatTechBtn, "hud-btn--active", !keyMilestonesOnly && filterCategory == DoctrineEventFilterCategory.Technology);
            ToggleClass(eventCatTacticsBtn, "hud-btn--active", !keyMilestonesOnly && filterCategory == DoctrineEventFilterCategory.Objectives);
            ToggleClass(eventCatDoctrineBtn, "hud-btn--active", !keyMilestonesOnly && filterCategory == DoctrineEventFilterCategory.FactionMechanics);
            ToggleClass(eventCatKoBtn, "hud-btn--active", !keyMilestonesOnly && filterCategory == DoctrineEventFilterCategory.Elimination);
        }

        private void BindMatchResult(SpectatorTelemetrySnapshot data)
        {
            if (matchResultLabel == null) return;
            ToggleClass(matchResultLabel, "drawer-match-result--visible", data.HasWinner);
            ToggleClass(matchResultLabel, "drawer-match-result--alpha", data.HasWinner && data.WinningTeam == 0);
            ToggleClass(matchResultLabel, "drawer-match-result--bravo", data.HasWinner && data.WinningTeam == 1);
            matchResultLabel.text = SpectatorFormatters.FormatVictory(data);
        }

        private void BindLedger(SpectatorTelemetrySnapshot data)
        {
            var category = state?.LedgerCategory ?? LedgerCategoryView.All;
            bool teamView = data.ObserverTeam >= 0;
            ledgerScope.text = teamView ? "TEAM REPORT" : $"{data.TeamAlpha.Seats + data.TeamBravo.Seats} SEATS · ALL";
            exchangeScope.text = teamView ? "CONFIRMED ONLY · UNSEEN HITS UNKNOWN" : "COMBAT EXCHANGE";
            bool expandedExchange = category == LedgerCategoryView.CombatExchange;
            bool expandedEconomy = category == LedgerCategoryView.MassAndEnergy;
            int visibleBravoCount = 0;

            for (int i = 0; i < TotalSeats; i++)
            {
                var row = ledgerRows[i];
                if (row == null) continue;
                var seat = data.Seats[i];

                ToggleClass(row.Row, "ledger-row--hidden", !seat.Enabled);
                if (!seat.Enabled) continue;

                bool firstBravo = seat.TeamIndex == 1 && visibleBravoCount++ == 0;
                ToggleClass(row.Row, "ledger-row--bravo-start", firstBravo);
                ToggleClass(row.Row, "ledger-row--eliminated", seat.Eliminated);

                for (int c = 0; c < TotalSeats; c++)
                    ToggleClass(row.ColorBar, $"seat-color-{c}", !seat.Eliminated && seat.SeatIndex == c);
                ToggleClass(row.ColorBar, "seat-color-eliminated", seat.Eliminated);

                row.Badge.Faction = seat.Faction;
                row.Badge.Eliminated = seat.Eliminated;
                row.NameLabel.text = FormattableString.Invariant($"S{seat.SeatIndex + 1} · {FactionTag(seat.Faction)}");
                ToggleClass(row.KoLabel, "ledger-seat-ko--visible", seat.Eliminated);

                var ledger = seat.Ledger;
                var econ = seat.Economy;

                // Category 1: Combat Exchange
                row.DmgLabel.text = SpectatorFormatters.FormatMass(ledger.TotalDamageDealt);
                row.ShieldLabel.text = SpectatorFormatters.FormatMass(econ.ShieldDamageIntercepted);
                string klText = SpectatorFormatters.FormatKillLossRatio(ledger.KillLossRatio);
                row.KlLabel.text = expandedExchange
                    ? FormattableString.Invariant($"{klText} ({SpectatorFormatters.FormatMass(ledger.MassKilled)}/{SpectatorFormatters.FormatMass(ledger.MassLost)})")
                    : klText;

                // Category 2: Mass & Energy
                string totalMass = SpectatorFormatters.FormatMass(econ.TotalMassAcquired);
                string reclaimed = SpectatorFormatters.FormatMass(econ.TotalMassReclaimed);
                row.MassLabel.text = FormattableString.Invariant($"{totalMass} ({reclaimed})");
                row.SourcesLabel.text = expandedEconomy && seat.Faction == Faction.Atlas
                    ? $"{SpectatorFormatters.FormatMass(econ.TotalCoreMass)} / {SpectatorFormatters.FormatMass(econ.TotalMassMined)} / {SpectatorFormatters.FormatMass(econ.TotalMassFabricated)}"
                    : "—";

                string totalLoss = SpectatorFormatters.FormatMass(econ.TotalMassRetoolAndOverflowLoss);
                row.LossLabel.text = expandedEconomy
                    ? FormattableString.Invariant($"{totalLoss} ({SpectatorFormatters.FormatMass(econ.TotalMassRetoolLoss)}+{SpectatorFormatters.FormatMass(econ.TotalMassOverflowLoss)})")
                    : totalLoss;
                ToggleClass(row.LossLabel, "ledger-cell--danger", econ.TotalMassRetoolAndOverflowLoss > 0.01);

                if (econ.UsesEnergy)
                {
                    row.EnergyLabel.text = SpectatorFormatters.FormatMass(econ.TotalEnergyGenerated);
                    ToggleClass(row.EnergyLabel, "ledger-cell--energy", true);
                    ToggleClass(row.EnergyLabel, "ledger-cell--muted", false);

                    string stallText = expandedEconomy
                        ? FormattableString.Invariant($"E {SpectatorFormatters.FormatStallDuration(econ.EnergyStallTicks)} / M {SpectatorFormatters.FormatStallDuration(econ.MassStallTicks)}")
                        : SpectatorFormatters.FormatStallDuration(econ.AnyStallTicks);
                    row.StallLabel.text = stallText;
                    ToggleClass(row.StallLabel, "ledger-cell--danger", econ.EnergyStallTicks > 0);
                    ToggleClass(row.StallLabel, "ledger-cell--energy", econ.EnergyStallTicks == 0 && econ.MassStallTicks > 0);
                }
                else
                {
                    row.EnergyLabel.text = "N/A";
                    ToggleClass(row.EnergyLabel, "ledger-cell--energy", false);
                    ToggleClass(row.EnergyLabel, "ledger-cell--muted", true);

                    row.StallLabel.text = FormattableString.Invariant($"DEGEN ×{econ.DegenerationCount}");
                    ToggleClass(row.StallLabel, "ledger-cell--danger", econ.DegenerationCount > 0);
                    ToggleClass(row.StallLabel, "ledger-cell--energy", false);
                }

                // Category 3: Four Combat Domains & Experimental (Built / Lost / Killed)
                row.LandLabel.text = SpectatorFormatters.FormatDomainTriple(ledger.Land);
                row.SeaLabel.text = SpectatorFormatters.FormatDomainTriple(ledger.SeaSurface);
                row.SubLabel.text = SpectatorFormatters.FormatDomainTriple(ledger.Submerged);
                row.AirLabel.text = SpectatorFormatters.FormatDomainTriple(ledger.Air);
                row.ExpLabel.text = SpectatorFormatters.FormatDomainTriple(ledger.Experimental);
            }
        }

        private void InvalidateEventFeed()
        {
            lastEventRenderVersion = -1;
            lastEventSourceCount = -1;
            lastEventTailSequence = 0;
        }

        private void RefreshEventFeed(bool force)
        {
            if (!open && !force) return;
            if (eventsScroll == null || state == null) return;
            var entries = state.Entries;
            int count = entries.Count;
            uint tailSeq = count > 0 ? entries[count - 1].Event.Sequence : 0;

            if (!force && lastEventRenderVersion == filterRevision &&
                lastEventSourceCount == count && lastEventTailSequence == tailSeq)
                return;

            lastEventRenderVersion = filterRevision;
            lastEventSourceCount = count;
            lastEventTailSequence = tailSeq;

            filteredScratch.Clear();
            foreach (var entry in state.FilterEvents(filterFaction, filterSeat, filterCategory))
            {
                if (keyMilestonesOnly && !SpectatorAnalyticsState.IsKeyMilestone(entry.Event.EventKind))
                    continue;
                filteredScratch.Add(entry);
            }

            if (eventFeedCountLabel != null)
            {
                eventFeedCountLabel.text = filteredScratch.Count == count
                    ? FormattableString.Invariant($"{count} EVENTS")
                    : FormattableString.Invariant($"{filteredScratch.Count} / {count} EVENTS");
            }

            eventsScroll.Clear();
            if (filteredScratch.Count == 0)
            {
                var empty = new Label("No matching AI Faction Doctrine events recorded yet.") { name = "event-feed-empty" };
                empty.AddToClassList("event-feed-empty");
                eventsScroll.Add(empty);
                return;
            }

            int start = Math.Max(0, filteredScratch.Count - MaxRenderedEvents);
            for (int i = filteredScratch.Count - 1; i >= start; i--)
                eventsScroll.Add(CreateEventRow(filteredScratch[i]));
        }

        private VisualElement CreateEventRow(DoctrineEventEntry entry)
        {
            var evt = entry.Event;
            bool hasLocation = (evt.ValidFields & AiEventFields.Location) != 0;
            bool milestone = SpectatorAnalyticsState.IsKeyMilestone(evt.EventKind);

            var row = new VisualElement { name = FormattableString.Invariant($"doctrine-event-row-{evt.Sequence}") };
            row.AddToClassList("event-row");
            if (SpectatorFormatters.IsTactical(evt.EventKind))
                row.AddToClassList("event-row--tactical");
            if (hasLocation) row.AddToClassList("event-row--locatable");
            if (milestone) row.AddToClassList("event-row--milestone");
            if (highlightedEventSequence.HasValue && highlightedEventSequence.Value == evt.Sequence)
                row.AddToClassList("event-row--selected");

            var seatBar = new VisualElement { pickingMode = PickingMode.Ignore };
            seatBar.AddToClassList("event-seat-bar");
            seatBar.AddToClassList($"seat-color-{evt.SeatIndex % TotalSeats}");
            row.Add(seatBar);

            var timeLabel = new Label(SpectatorFormatters.EventClock(evt)) { pickingMode = PickingMode.Ignore };
            timeLabel.AddToClassList("event-time");
            timeLabel.AddToClassList("tabular-num");
            if (monoFont.HasValue) timeLabel.style.unityFontDefinition = monoFont.Value;
            row.Add(timeLabel);

            var seatLabel = new Label(FormattableString.Invariant($"S{evt.SeatIndex + 1} · {FactionTag(evt.Faction)}"))
            {
                pickingMode = PickingMode.Ignore
            };
            seatLabel.AddToClassList("event-seat-tag");
            row.Add(seatLabel);

            var kindPill = new Label(SpectatorFormatters.FormatDoctrineEventLabel(evt.EventKind))
            {
                pickingMode = PickingMode.Ignore
            };
            kindPill.AddToClassList("event-kind-pill");
            string pillTone = EventPillToneClass(evt.EventKind);
            if (pillTone != null) kindPill.AddToClassList(pillTone);
            row.Add(kindPill);

            var detailLabel = new Label(FormatEventDetail(evt)) { pickingMode = PickingMode.Ignore };
            detailLabel.AddToClassList("event-detail");
            detailLabel.AddToClassList("tabular-num");
            if (monoFont.HasValue) detailLabel.style.unityFontDefinition = monoFont.Value;
            row.Add(detailLabel);

            var jumpTag = new Label(hasLocation ? "⌖ FOCUS" : "—") { pickingMode = PickingMode.Ignore };
            jumpTag.AddToClassList("event-jump-tag");
            if (!hasLocation) jumpTag.AddToClassList("event-jump-tag--none");
            row.Add(jumpTag);

            row.RegisterCallback<ClickEvent>(_ =>
            {
                HighlightEvent(evt.Sequence);
                if (hasLocation) EventFocusRequested?.Invoke(entry);
            });

            return row;
        }

        private void OnMilestonePinActivated(TimelineMilestonePin pin)
        {
            HighlightEvent(pin.Sequence);
            MilestonePinActivated?.Invoke(pin);
        }

        private void OnShowMilestoneInFeedRequested(uint sequence)
        {
            filterFaction = null;
            filterSeat = null;
            filterCategory = DoctrineEventFilterCategory.All;
            keyMilestonesOnly = false;
            filterRevision++;
            HighlightEvent(sequence);
            SelectTab(AnalyticsDrawerTab.EventFeed);
            RefreshEventFeed(force: true);
            var row = eventsScroll?.Q<VisualElement>(FormattableString.Invariant($"doctrine-event-row-{sequence}"));
            if (row != null) eventsScroll.ScrollTo(row);
        }

        private void ApplyEventRowSelectionVisuals()
        {
            if (eventsScroll == null) return;
            string targetName = highlightedEventSequence.HasValue
                ? FormattableString.Invariant($"doctrine-event-row-{highlightedEventSequence.Value}")
                : null;
            eventsScroll.Query<VisualElement>(className: "event-row").ForEach(row =>
                ToggleClass(row, "event-row--selected", targetName != null && row.name == targetName));
        }

        private static string FormatEventDetail(in AiDoctrineEvent evt)
        {
            if (SpectatorFormatters.IsTactical(evt.EventKind))
                return SpectatorFormatters.TacticalDetail(evt);
            var parts = new List<string>(4);
            var fields = evt.ValidFields;
            if ((fields & AiEventFields.Tier) != 0) parts.Add(SpectatorFormatters.FormatTier(evt.TechTier));
            if ((fields & AiEventFields.Module) != 0) parts.Add(evt.FactoryModule.ToString().ToUpperInvariant());
            if ((fields & AiEventFields.Product) != 0) parts.Add(FormattableString.Invariant($"UNIT #{evt.UnitId}"));
            if ((fields & AiEventFields.Objective) != 0) parts.Add(evt.Objective.ToString());
            if ((fields & AiEventFields.Location) != 0)
                parts.Add(FormattableString.Invariant($"({evt.TargetCell.x}, {evt.TargetCell.y})"));
            return parts.Count > 0 ? string.Join(" · ", parts) : "—";
        }

        private static string EventPillToneClass(AiEventKind kind) => kind switch
        {
            AiEventKind.SeatEliminated or AiEventKind.MotherMassDegeneration => "event-kind-pill--danger",
            AiEventKind.ReclaimSpike or AiEventKind.MotherMassFission => "event-kind-pill--mass",
            AiEventKind.FactoryRetooled or AiEventKind.TierRequested => "event-kind-pill--energy",
            AiEventKind.SubCoreDeployed or AiEventKind.ExperimentalCompleted => "event-kind-pill--shield",
            AiEventKind.LatticeDisconnected or AiEventKind.DemandPaused => "event-kind-pill--dormant",
            _ => null
        };

        private static string FactionTag(Faction faction) => faction switch
        {
            Faction.Atlas => "ATLAS",
            Faction.Lattice => "LATTICE",
            Faction.Amalgam => "AMALGAM",
            _ => "UNK"
        };

        private static void ToggleClass(VisualElement element, string className, bool enabled)
        {
            if (element == null) return;
            if (enabled) element.AddToClassList(className);
            else element.RemoveFromClassList(className);
        }

        private sealed class LedgerRowRefs
        {
            public VisualElement Row;
            public VisualElement ColorBar;
            public FactionBadgeElement Badge;
            public Label NameLabel;
            public Label KoLabel;
            public Label DmgLabel;
            public Label ShieldLabel;
            public Label KlLabel;
            public Label MassLabel;
            public Label SourcesLabel;
            public Label LossLabel;
            public Label EnergyLabel;
            public Label StallLabel;
            public Label LandLabel;
            public Label SeaLabel;
            public Label SubLabel;
            public Label AirLabel;
            public Label ExpLabel;
        }
    }
}

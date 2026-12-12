using System;
using System.Collections.Generic;
using System.Globalization;
using RtsDemo.AI;
using RtsDemo.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation.UI
{
    [UxmlElement]
    public partial class TelemetryChartCanvasElement : VisualElement
    {
        private const float LeftMargin = 54f;
        private const float RightMarginSingle = 16f;
        private const float RightMarginDual = 54f;
        private const float TopMargin = 8f;
        private const float BottomMargin = 24f;
        private const float PinTrackOffset = 10f;
        private const float PinHitRadiusPx = 11f;
        private const int HorizontalGridLines = 4;
        private const int VerticalGridLines = 5;

        private readonly List<TimelineMilestonePin> visibleMilestones = new(64);

        private readonly Label yLeftMaxLabel;
        private readonly Label yLeftMidLabel;
        private readonly Label yLeftMinLabel;
        private readonly Label yRightMaxLabel;
        private readonly Label yRightMidLabel;
        private readonly Label yRightMinLabel;
        private readonly Label budgetLineLabel;
        private readonly Label xStartLabel;
        private readonly Label xMidLabel;
        private readonly Label xEndLabel;
        private readonly Label emptyStateLabel;

        private TelemetryTimeSeriesBuffer buffer;
        private TelemetryChartGroup group = TelemetryChartGroup.MassAndReclaim;
        private TelemetrySeriesViewMode viewMode = TelemetrySeriesViewMode.TeamAggregate;
        private TelemetryDomainFilter domainFilter = TelemetryDomainFilter.All;
        private TelemetryChartSubMetric subMetric = TelemetryChartSubMetric.Primary;

        private int lastRenderedVersion = -1;
        private int hoveredSampleIndex = -1;
        private uint? hoveredMilestoneSequence;
        private uint? selectedMilestoneSequence;
        private double cachedMinY;
        private double cachedMaxY = 1.0;
        private double cachedMaxTimingMs = 40.0;
        private double cachedMaxLoadCount = 10.0;
        private float cachedPlotTop;
        private float cachedPlotHeight;

        public int DrawCount { get; private set; }
        public int LastDrawnSeriesCount { get; private set; }
        public int LastDrawnMilestoneCount { get; private set; }
        public int HoveredSampleIndex => hoveredSampleIndex;
        public uint? HoveredMilestoneSequence => hoveredMilestoneSequence;
        public uint? SelectedMilestoneSequence => selectedMilestoneSequence;

        public event Action<int, TimelineMilestonePin?> HoverChanged;
        public event Action<TimelineMilestonePin> MilestoneClicked;

        public TelemetryChartCanvasElement()
        {
            AddToClassList("charts-canvas");
            pickingMode = PickingMode.Position;

            yLeftMaxLabel = CreateAxisLabel("chart-y-left-max", "charts-axis-label--left");
            yLeftMidLabel = CreateAxisLabel("chart-y-left-mid", "charts-axis-label--left");
            yLeftMinLabel = CreateAxisLabel("chart-y-left-min", "charts-axis-label--left");
            yRightMaxLabel = CreateAxisLabel("chart-y-right-max", "charts-axis-label--right");
            yRightMidLabel = CreateAxisLabel("chart-y-right-mid", "charts-axis-label--right");
            yRightMinLabel = CreateAxisLabel("chart-y-right-min", "charts-axis-label--right");
            budgetLineLabel = CreateAxisLabel("chart-budget-tag", "charts-budget-tag");
            budgetLineLabel.text = "33.3 ms";
            xStartLabel = CreateAxisLabel("chart-x-start", "charts-axis-label--x-start");
            xMidLabel = CreateAxisLabel("chart-x-mid", "charts-axis-label--x-mid");
            xEndLabel = CreateAxisLabel("chart-x-end", "charts-axis-label--x-end");

            emptyStateLabel = new Label("Awaiting 1 Hz telemetry samples...")
            {
                name = "chart-empty-label",
                pickingMode = PickingMode.Ignore
            };
            emptyStateLabel.AddToClassList("charts-empty-label");
            Add(emptyStateLabel);

            generateVisualContent += OnGenerateVisualContent;
            RegisterCallback<GeometryChangedEvent>(_ => RefreshAxisLabels());
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerLeaveEvent>(OnPointerLeave);
            RegisterCallback<PointerDownEvent>(OnPointerDown);
        }

        public void ApplyMonospaceFont(FontDefinition? fontDef)
        {
            if (!fontDef.HasValue) return;
            var font = fontDef.Value;
            yLeftMaxLabel.style.unityFontDefinition = font;
            yLeftMidLabel.style.unityFontDefinition = font;
            yLeftMinLabel.style.unityFontDefinition = font;
            yRightMaxLabel.style.unityFontDefinition = font;
            yRightMidLabel.style.unityFontDefinition = font;
            yRightMinLabel.style.unityFontDefinition = font;
            budgetLineLabel.style.unityFontDefinition = font;
            xStartLabel.style.unityFontDefinition = font;
            xMidLabel.style.unityFontDefinition = font;
            xEndLabel.style.unityFontDefinition = font;
        }

        public void SetConfiguration(TelemetryChartGroup chartGroup, TelemetrySeriesViewMode mode,
            TelemetryDomainFilter domain, TelemetryChartSubMetric metric)
        {
            bool changed = group != chartGroup || viewMode != mode || domainFilter != domain || subMetric != metric;
            group = chartGroup;
            viewMode = mode;
            domainFilter = domain;
            subMetric = metric;
            if (!changed) return;

            RecomputeBoundsAndLabels();
            MarkDirtyRepaint();
        }

        public void BindBuffer(TelemetryTimeSeriesBuffer timeSeries, bool force = false)
        {
            bool bufferChanged = !ReferenceEquals(buffer, timeSeries);
            int version = timeSeries?.Version ?? -1;
            if (!force && !bufferChanged && version == lastRenderedVersion)
                return;

            buffer = timeSeries;
            lastRenderedVersion = version;

            if (buffer == null || buffer.Count == 0)
            {
                hoveredSampleIndex = -1;
                hoveredMilestoneSequence = null;
            }
            else if (hoveredSampleIndex >= buffer.Count)
            {
                hoveredSampleIndex = buffer.Count - 1;
            }

            RecomputeBoundsAndLabels();
            MarkDirtyRepaint();
        }

        public void SetSelectedMilestone(uint? sequence)
        {
            if (selectedMilestoneSequence == sequence) return;
            selectedMilestoneSequence = sequence;
            MarkDirtyRepaint();
        }

        public bool SetHoverTimeSeconds(double? matchTimeSeconds)
        {
            if (!matchTimeSeconds.HasValue || buffer == null || buffer.Count == 0)
            {
                bool hadHover = hoveredSampleIndex >= 0 || hoveredMilestoneSequence.HasValue;
                hoveredSampleIndex = -1;
                hoveredMilestoneSequence = null;
                if (hadHover)
                {
                    MarkDirtyRepaint();
                    HoverChanged?.Invoke(-1, null);
                }
                return false;
            }

            int nearest = buffer.FindNearestSampleIndex(matchTimeSeconds.Value);
            double span = Math.Max(1.0, buffer.MaxMatchTimeSeconds - buffer.MinMatchTimeSeconds);
            double tolerance = Math.Max(0.75, span * 0.025);
            TimelineMilestonePin? matchedPin = null;
            if (buffer.TryFindNearestMilestone(matchTimeSeconds.Value, tolerance, out var pin))
                matchedPin = pin;

            uint? nextPinSeq = matchedPin?.Sequence;
            bool changed = hoveredSampleIndex != nearest || hoveredMilestoneSequence != nextPinSeq;
            hoveredSampleIndex = nearest;
            hoveredMilestoneSequence = nextPinSeq;
            if (changed) MarkDirtyRepaint();
            HoverChanged?.Invoke(hoveredSampleIndex, matchedPin);
            return nearest >= 0;
        }

        public bool TryActivateMilestoneAtTime(double matchTimeSeconds, out TimelineMilestonePin activatedPin)
        {
            activatedPin = default;
            if (buffer == null || buffer.Count == 0) return false;
            double span = Math.Max(1.0, buffer.MaxMatchTimeSeconds - buffer.MinMatchTimeSeconds);
            double tolerance = Math.Max(1.0, span * 0.035);
            if (!buffer.TryFindNearestMilestone(matchTimeSeconds, tolerance, out activatedPin))
                return false;

            selectedMilestoneSequence = activatedPin.Sequence;
            hoveredMilestoneSequence = activatedPin.Sequence;
            hoveredSampleIndex = buffer.FindNearestSampleIndex(activatedPin.MatchTimeSeconds);
            MarkDirtyRepaint();
            HoverChanged?.Invoke(hoveredSampleIndex, activatedPin);
            MilestoneClicked?.Invoke(activatedPin);
            return true;
        }

        public bool TryFindMilestoneBySequence(uint sequence, out TimelineMilestonePin found)
        {
            found = default;
            if (buffer == null) return false;
            var all = buffer.Milestones;
            for (int i = 0; i < all.Count; i++)
            {
                if (all[i].Sequence == sequence)
                {
                    found = all[i];
                    return true;
                }
            }
            return false;
        }

        private Label CreateAxisLabel(string elementName, string modifierClass)
        {
            var label = new Label(string.Empty)
            {
                name = elementName,
                pickingMode = PickingMode.Ignore
            };
            label.AddToClassList("charts-axis-label");
            label.AddToClassList("tabular-num");
            label.AddToClassList(modifierClass);
            Add(label);
            return label;
        }

        private void RecomputeBoundsAndLabels()
        {
            if (buffer == null || buffer.Count == 0)
            {
                cachedMinY = 0;
                cachedMaxY = 1;
                cachedMaxTimingMs = Math.Max(40.0, PerformanceTelemetrySnapshot.TargetFrameBudgetMs * 1.2);
                cachedMaxLoadCount = 10.0;
                visibleMilestones.Clear();
            }
            else
            {
                if (group == TelemetryChartGroup.PerformanceAndLoad)
                {
                    buffer.ComputePerformanceBounds(out cachedMaxTimingMs, out cachedMaxLoadCount);
                    cachedMinY = 0;
                    cachedMaxY = cachedMaxTimingMs;
                }
                else
                {
                    buffer.ComputeYBounds(group, viewMode, subMetric, domainFilter, out cachedMinY, out double rawMax);
                    cachedMaxY = Math.Max(1.0, rawMax * 1.1);
                }
                buffer.GetVisibleMilestones(visibleMilestones);
            }

            RefreshAxisLabels();
        }

        private void RefreshAxisLabels()
        {
            bool hasData = buffer != null && buffer.Count > 0;
            emptyStateLabel.style.display = hasData ? DisplayStyle.None : DisplayStyle.Flex;

            bool isPerf = group == TelemetryChartGroup.PerformanceAndLoad;
            yRightMaxLabel.style.display = isPerf ? DisplayStyle.Flex : DisplayStyle.None;
            yRightMidLabel.style.display = isPerf ? DisplayStyle.Flex : DisplayStyle.None;
            yRightMinLabel.style.display = isPerf ? DisplayStyle.Flex : DisplayStyle.None;
            budgetLineLabel.style.display = isPerf ? DisplayStyle.Flex : DisplayStyle.None;

            if (isPerf)
            {
                yLeftMaxLabel.text = FormatAxisValue(cachedMaxTimingMs, isMs: true);
                yLeftMidLabel.text = FormatAxisValue(cachedMaxTimingMs * 0.5, isMs: true);
                yLeftMinLabel.text = "0 ms";
                yRightMaxLabel.text = FormatAxisValue(cachedMaxLoadCount, isMs: false);
                yRightMidLabel.text = FormatAxisValue(cachedMaxLoadCount * 0.5, isMs: false);
                yRightMinLabel.text = "0";
            }
            else
            {
                yLeftMaxLabel.text = FormatAxisValue(cachedMaxY, isMs: false);
                yLeftMidLabel.text = FormatAxisValue((cachedMinY + cachedMaxY) * 0.5, isMs: false);
                yLeftMinLabel.text = FormatAxisValue(cachedMinY, isMs: false);
            }

            if (hasData)
            {
                double minT = buffer.MinMatchTimeSeconds;
                double maxT = buffer.MaxMatchTimeSeconds;
                xStartLabel.text = SpectatorFormatters.FormatClock(minT);
                xMidLabel.text = SpectatorFormatters.FormatClock((minT + maxT) * 0.5);
                xEndLabel.text = SpectatorFormatters.FormatClock(maxT);
            }
            else
            {
                xStartLabel.text = "00:00";
                xMidLabel.text = "—";
                xEndLabel.text = "00:00";
            }

            PositionAxisLabels();
        }

        private void PositionAxisLabels()
        {
            var rect = contentRect;
            if (rect.width < 16f || rect.height < 16f) return;

            float rightMargin = group == TelemetryChartGroup.PerformanceAndLoad ? RightMarginDual : RightMarginSingle;
            float plotLeft = rect.x + LeftMargin;
            float plotRight = rect.xMax - rightMargin;
            float plotTop = rect.y + TopMargin;
            float plotBottom = rect.yMax - BottomMargin;
            float plotHeight = Mathf.Max(1f, plotBottom - plotTop);

            cachedPlotTop = plotTop;
            cachedPlotHeight = plotHeight;

            yLeftMaxLabel.style.top = plotTop - 6f;
            yLeftMidLabel.style.top = plotTop + plotHeight * 0.5f - 6f;
            yLeftMinLabel.style.top = plotBottom - 10f;

            if (group == TelemetryChartGroup.PerformanceAndLoad)
            {
                yRightMaxLabel.style.top = plotTop - 6f;
                yRightMidLabel.style.top = plotTop + plotHeight * 0.5f - 6f;
                yRightMinLabel.style.top = plotBottom - 10f;

                float budgetY = ValueToY(PerformanceTelemetrySnapshot.TargetFrameBudgetMs, 0, cachedMaxTimingMs, plotTop, plotHeight);
                budgetLineLabel.style.left = plotLeft + 6f;
                budgetLineLabel.style.top = Mathf.Clamp(budgetY - 13f, plotTop, plotBottom - 14f);
            }

            float xLabelTop = plotBottom + 8f;
            xStartLabel.style.left = plotLeft;
            xStartLabel.style.top = xLabelTop;
            xMidLabel.style.left = plotLeft + (plotRight - plotLeft) * 0.5f - 20f;
            xMidLabel.style.top = xLabelTop;
            xEndLabel.style.right = rightMargin;
            xEndLabel.style.top = xLabelTop;
        }

        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (buffer == null || buffer.Count == 0) return;
            if (!TryMapPointerToPlot(evt.localPosition, out float plotLeft, out float plotWidth, out float plotBottom))
                return;

            float tNorm = Mathf.Clamp01((evt.localPosition.x - plotLeft) / plotWidth);
            double minT = buffer.MinMatchTimeSeconds;
            double maxT = buffer.MaxMatchTimeSeconds;
            double targetTime = minT + (maxT - minT) * tNorm;

            int nearest = buffer.FindNearestSampleIndex(targetTime);
            TimelineMilestonePin? hitPin = FindPinNearPixel(evt.localPosition.x, evt.localPosition.y,
                plotLeft, plotWidth, plotBottom);

            uint? nextPinSeq = hitPin?.Sequence;
            if (hoveredSampleIndex == nearest && hoveredMilestoneSequence == nextPinSeq) return;

            hoveredSampleIndex = nearest;
            hoveredMilestoneSequence = nextPinSeq;
            MarkDirtyRepaint();
            HoverChanged?.Invoke(hoveredSampleIndex, hitPin);
        }

        private void OnPointerLeave(PointerLeaveEvent evt)
        {
            if (hoveredSampleIndex < 0 && !hoveredMilestoneSequence.HasValue) return;
            hoveredSampleIndex = -1;
            hoveredMilestoneSequence = null;
            MarkDirtyRepaint();
            HoverChanged?.Invoke(-1, null);
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (evt.button != 0 || buffer == null || buffer.Count == 0) return;
            if (!TryMapPointerToPlot(evt.localPosition, out float plotLeft, out float plotWidth, out float plotBottom))
                return;

            var hitPin = FindPinNearPixel(evt.localPosition.x, evt.localPosition.y, plotLeft, plotWidth, plotBottom, PinHitRadiusPx * 1.4f);
            if (!hitPin.HasValue) return;

            var pin = hitPin.Value;
            selectedMilestoneSequence = pin.Sequence;
            hoveredMilestoneSequence = pin.Sequence;
            hoveredSampleIndex = buffer.FindNearestSampleIndex(pin.MatchTimeSeconds);
            MarkDirtyRepaint();
            HoverChanged?.Invoke(hoveredSampleIndex, pin);
            MilestoneClicked?.Invoke(pin);
            evt.StopPropagation();
        }

        private bool TryMapPointerToPlot(Vector2 localPos, out float plotLeft, out float plotWidth, out float plotBottom)
        {
            var rect = contentRect;
            float rightMargin = group == TelemetryChartGroup.PerformanceAndLoad ? RightMarginDual : RightMarginSingle;
            plotLeft = rect.x + LeftMargin;
            float plotRight = rect.xMax - rightMargin;
            plotWidth = plotRight - plotLeft;
            plotBottom = rect.yMax - BottomMargin;
            return plotWidth > 4f && localPos.x >= plotLeft - 8f && localPos.x <= plotRight + 8f;
        }

        private TimelineMilestonePin? FindPinNearPixel(float px, float py, float plotLeft, float plotWidth,
            float plotBottom, float radiusPx = PinHitRadiusPx)
        {
            if (visibleMilestones.Count == 0 || buffer == null || buffer.Count == 0) return null;

            float pinTrackY = plotBottom + PinTrackOffset;
            bool inPinBand = Mathf.Abs(py - pinTrackY) <= radiusPx + 10f;
            float bestDist = inPinBand ? radiusPx : radiusPx * 0.7f;
            TimelineMilestonePin? best = null;

            for (int i = 0; i < visibleMilestones.Count; i++)
            {
                var pin = visibleMilestones[i];
                float pinX = plotLeft + (float)buffer.NormalizeTime(pin.MatchTimeSeconds) * plotWidth;
                float dx = Mathf.Abs(px - pinX);
                if (dx <= bestDist)
                {
                    bestDist = dx;
                    best = pin;
                }
            }
            return best;
        }

        private void OnGenerateVisualContent(MeshGenerationContext context)
        {
            var rect = contentRect;
            if (rect.width < 16f || rect.height < 16f) return;

            var painter = context.painter2D;
            bool isPerf = group == TelemetryChartGroup.PerformanceAndLoad;
            float rightMargin = isPerf ? RightMarginDual : RightMarginSingle;
            float plotLeft = rect.x + LeftMargin;
            float plotRight = rect.xMax - rightMargin;
            float plotTop = rect.y + TopMargin;
            float plotBottom = rect.yMax - BottomMargin;
            float plotWidth = plotRight - plotLeft;
            float plotHeight = plotBottom - plotTop;
            if (plotWidth < 8f || plotHeight < 8f) return;

            DrawCount++;
            LastDrawnSeriesCount = 0;
            LastDrawnMilestoneCount = 0;

            DrawGridAndAxes(painter, plotLeft, plotTop, plotWidth, plotHeight, isPerf);

            if (buffer == null || buffer.Count == 0)
                return;

            if (isPerf)
            {
                DrawPerformanceSeries(painter, plotLeft, plotTop, plotWidth, plotHeight);
            }
            else if (viewMode == TelemetrySeriesViewMode.TeamAggregate)
            {
                DrawTeamAggregateSeries(painter, plotLeft, plotTop, plotWidth, plotHeight);
            }
            else
            {
                DrawEightSeatSeries(painter, plotLeft, plotTop, plotWidth, plotHeight);
            }

            DrawMilestonePins(painter, plotLeft, plotTop, plotWidth, plotHeight, plotBottom);
            DrawHoverCrosshair(painter, plotLeft, plotTop, plotWidth, plotHeight, plotBottom, isPerf);
        }

        private void DrawGridAndAxes(Painter2D painter, float plotLeft, float plotTop, float plotWidth, float plotHeight, bool isPerf)
        {
            float plotRight = plotLeft + plotWidth;
            float plotBottom = plotTop + plotHeight;
            var gridColor = WithAlpha(Palette.GetColor(PaletteToken.UiBorderSubtle), 145);
            var vertGridColor = WithAlpha(Palette.GetColor(PaletteToken.UiBorderSubtle), 90);
            var axisColor = Palette.GetColor(PaletteToken.UiBorderSubtle);

            painter.lineWidth = 1f;
            painter.lineCap = LineCap.Butt;
            painter.strokeColor = gridColor;

            for (int i = 0; i <= HorizontalGridLines; i++)
            {
                float y = plotTop + (plotHeight * i) / HorizontalGridLines;
                painter.BeginPath();
                painter.MoveTo(new Vector2(plotLeft, y));
                painter.LineTo(new Vector2(plotRight, y));
                painter.Stroke();
            }

            painter.strokeColor = vertGridColor;
            for (int i = 1; i < VerticalGridLines; i++)
            {
                float x = plotLeft + (plotWidth * i) / VerticalGridLines;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, plotTop));
                painter.LineTo(new Vector2(x, plotBottom));
                painter.Stroke();
            }

            // Crisp left Y axis and bottom X axis
            painter.strokeColor = axisColor;
            painter.lineWidth = 1.25f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(plotLeft, plotTop));
            painter.LineTo(new Vector2(plotLeft, plotBottom));
            painter.LineTo(new Vector2(plotRight, plotBottom));
            painter.Stroke();

            if (isPerf)
            {
                // Right Y axis for unit/projectile counts
                painter.BeginPath();
                painter.MoveTo(new Vector2(plotRight, plotTop));
                painter.LineTo(new Vector2(plotRight, plotBottom));
                painter.Stroke();

                // 33.3 ms real-time frame budget dashed threshold line
                float budgetY = ValueToY(PerformanceTelemetrySnapshot.TargetFrameBudgetMs, 0, cachedMaxTimingMs, plotTop, plotHeight);
                DrawDashedHorizontalLine(painter, plotLeft, plotRight, budgetY,
                    WithAlpha(Palette.GetColor(PaletteToken.AlertDanger), 220), 1.8f, 7f, 5f);
            }
        }

        private void DrawTeamAggregateSeries(Painter2D painter, float plotLeft, float plotTop, float plotWidth, float plotHeight)
        {
            var alphaColor = Palette.GetColor(PaletteToken.SeatA1);
            var bravoColor = Palette.GetColor(PaletteToken.SeatB1);

            if (buffer.ObserverTeam != 1) DrawTeamCurve(painter, 0, alphaColor, plotLeft, plotTop, plotWidth, plotHeight);
            if (buffer.ObserverTeam != 0) DrawTeamCurve(painter, 1, bravoColor, plotLeft, plotTop, plotWidth, plotHeight);
            LastDrawnSeriesCount = buffer.ObserverTeam < 0 ? 2 : 1;
        }

        private void DrawTeamCurve(Painter2D painter, byte teamIndex, Color32 color,
            float plotLeft, float plotTop, float plotWidth, float plotHeight)
        {
            int count = buffer.Count;
            float plotBottom = plotTop + plotHeight;

            if (count == 1)
            {
                double val = buffer.ReadTeamValue(0, teamIndex, group, subMetric, domainFilter);
                float x = plotLeft;
                float y = ValueToY(val, cachedMinY, cachedMaxY, plotTop, plotHeight);
                DrawDot(painter, x, y, 3.5f, color, Palette.GetColor(PaletteToken.UnitInkOutline));
                return;
            }

            // Shaded dual-team area fill under curve
            painter.fillColor = WithAlpha(color, 34);
            painter.BeginPath();
            for (int i = 0; i < count; i++)
            {
                ref readonly var sample = ref buffer.GetSample(i);
                float x = plotLeft + (float)buffer.NormalizeTime(sample.MatchTimeSeconds) * plotWidth;
                float y = ValueToY(buffer.ReadTeamValue(i, teamIndex, group, subMetric, domainFilter),
                    cachedMinY, cachedMaxY, plotTop, plotHeight);
                if (i == 0)
                {
                    painter.MoveTo(new Vector2(x, plotBottom));
                    painter.LineTo(new Vector2(x, y));
                }
                else
                {
                    painter.LineTo(new Vector2(x, y));
                }
            }
            float lastX = plotLeft + (float)buffer.NormalizeTime(buffer.GetSample(count - 1).MatchTimeSeconds) * plotWidth;
            painter.LineTo(new Vector2(lastX, plotBottom));
            painter.ClosePath();
            painter.Fill();

            // Crisp 2.4 px vector stroke (per Art Bible §5)
            painter.strokeColor = color;
            painter.lineWidth = 2.4f;
            painter.lineJoin = LineJoin.Round;
            painter.lineCap = LineCap.Round;
            painter.BeginPath();
            for (int i = 0; i < count; i++)
            {
                ref readonly var sample = ref buffer.GetSample(i);
                float x = plotLeft + (float)buffer.NormalizeTime(sample.MatchTimeSeconds) * plotWidth;
                float y = ValueToY(buffer.ReadTeamValue(i, teamIndex, group, subMetric, domainFilter),
                    cachedMinY, cachedMaxY, plotTop, plotHeight);
                if (i == 0) painter.MoveTo(new Vector2(x, y));
                else painter.LineTo(new Vector2(x, y));
            }
            painter.Stroke();
        }

        private void DrawEightSeatSeries(Painter2D painter, float plotLeft, float plotTop, float plotWidth, float plotHeight)
        {
            int count = buffer.Count;
            int drawn = 0;

            for (int seat = 0; seat < MatchLaunchConfig.SeatCount; seat++)
            {
                if (!IsSeatEnabledAnySample(seat)) continue;
                drawn++;
                var color = Palette.GetColor(Palette.ForSeat((byte)seat));

                if (count == 1)
                {
                    double val = buffer.ReadSeatValue(0, seat, group, subMetric, domainFilter);
                    float y = ValueToY(val, cachedMinY, cachedMaxY, plotTop, plotHeight);
                    DrawDot(painter, plotLeft, y, 3f, color, Palette.GetColor(PaletteToken.UnitInkOutline));
                    continue;
                }

                // Crisp 1.7 px per-seat vector stroke (per Art Bible §5)
                painter.strokeColor = color;
                painter.lineWidth = 1.7f;
                painter.lineJoin = LineJoin.Round;
                painter.lineCap = LineCap.Round;
                painter.BeginPath();
                for (int i = 0; i < count; i++)
                {
                    ref readonly var sample = ref buffer.GetSample(i);
                    float x = plotLeft + (float)buffer.NormalizeTime(sample.MatchTimeSeconds) * plotWidth;
                    float y = ValueToY(buffer.ReadSeatValue(i, seat, group, subMetric, domainFilter),
                        cachedMinY, cachedMaxY, plotTop, plotHeight);
                    if (i == 0) painter.MoveTo(new Vector2(x, y));
                    else painter.LineTo(new Vector2(x, y));
                }
                painter.Stroke();
            }

            LastDrawnSeriesCount = drawn;
        }

        private void DrawPerformanceSeries(Painter2D painter, float plotLeft, float plotTop, float plotWidth, float plotHeight)
        {
            var frameColor = Palette.GetColor(PaletteToken.EnergyAccent);
            var ecsColor = Palette.GetColor(PaletteToken.SeatA1);
            var unitsColor = Palette.GetColor(PaletteToken.MassDeposit);
            var projColor = Palette.GetColor(PaletteToken.SeatB4);

            DrawCustomSeries(painter, 0, cachedMaxTimingMs, frameColor, 2.2f, fillAlpha: 26,
                plotLeft, plotTop, plotWidth, plotHeight, i => buffer.GetSample(i).FrameMs);
            DrawCustomSeries(painter, 0, cachedMaxTimingMs, ecsColor, 2.0f, fillAlpha: 0,
                plotLeft, plotTop, plotWidth, plotHeight, i => buffer.GetSample(i).SimEcsMs);
            DrawCustomSeries(painter, 0, cachedMaxLoadCount, unitsColor, 1.8f, fillAlpha: 0,
                plotLeft, plotTop, plotWidth, plotHeight, i => buffer.GetSample(i).ActiveMobileUnits);
            if (buffer.ObserverTeam >= 0) { LastDrawnSeriesCount = 3; return; }
            DrawCustomSeries(painter, 0, cachedMaxLoadCount, projColor, 1.8f, fillAlpha: 0,
                plotLeft, plotTop, plotWidth, plotHeight, i => buffer.GetSample(i).PeakInFlightProjectiles);
            LastDrawnSeriesCount = 4;
        }

        private void DrawCustomSeries(Painter2D painter, double minY, double maxY, Color32 color, float lineWidth,
            byte fillAlpha, float plotLeft, float plotTop, float plotWidth, float plotHeight, Func<int, double> reader)
        {
            int count = buffer.Count;
            float plotBottom = plotTop + plotHeight;

            if (count == 1)
            {
                float y = ValueToY(reader(0), minY, maxY, plotTop, plotHeight);
                DrawDot(painter, plotLeft, y, 3.2f, color, Palette.GetColor(PaletteToken.UnitInkOutline));
                return;
            }

            if (fillAlpha > 0)
            {
                painter.fillColor = WithAlpha(color, fillAlpha);
                painter.BeginPath();
                for (int i = 0; i < count; i++)
                {
                    ref readonly var sample = ref buffer.GetSample(i);
                    float x = plotLeft + (float)buffer.NormalizeTime(sample.MatchTimeSeconds) * plotWidth;
                    float y = ValueToY(reader(i), minY, maxY, plotTop, plotHeight);
                    if (i == 0)
                    {
                        painter.MoveTo(new Vector2(x, plotBottom));
                        painter.LineTo(new Vector2(x, y));
                    }
                    else painter.LineTo(new Vector2(x, y));
                }
                float lastX = plotLeft + (float)buffer.NormalizeTime(buffer.GetSample(count - 1).MatchTimeSeconds) * plotWidth;
                painter.LineTo(new Vector2(lastX, plotBottom));
                painter.ClosePath();
                painter.Fill();
            }

            painter.strokeColor = color;
            painter.lineWidth = lineWidth;
            painter.lineJoin = LineJoin.Round;
            painter.lineCap = LineCap.Round;
            painter.BeginPath();
            for (int i = 0; i < count; i++)
            {
                ref readonly var sample = ref buffer.GetSample(i);
                float x = plotLeft + (float)buffer.NormalizeTime(sample.MatchTimeSeconds) * plotWidth;
                float y = ValueToY(reader(i), minY, maxY, plotTop, plotHeight);
                if (i == 0) painter.MoveTo(new Vector2(x, y));
                else painter.LineTo(new Vector2(x, y));
            }
            painter.Stroke();
        }

        private void DrawMilestonePins(Painter2D painter, float plotLeft, float plotTop, float plotWidth,
            float plotHeight, float plotBottom)
        {
            if (visibleMilestones.Count == 0) return;

            var ink = Palette.GetColor(PaletteToken.UnitInkOutline);
            var highlight = Palette.GetColor(PaletteToken.UiTextPrimary);
            var danger = Palette.GetColor(PaletteToken.AlertDanger);
            float pinY = plotBottom + PinTrackOffset;

            for (int i = 0; i < visibleMilestones.Count; i++)
            {
                var pin = visibleMilestones[i];
                float x = plotLeft + (float)buffer.NormalizeTime(pin.MatchTimeSeconds) * plotWidth;
                var seatColor = Palette.GetColor(Palette.ForSeat((byte)(pin.SeatIndex % MatchLaunchConfig.SeatCount)));
                bool isActive = (selectedMilestoneSequence.HasValue && selectedMilestoneSequence.Value == pin.Sequence) ||
                                (hoveredMilestoneSequence.HasValue && hoveredMilestoneSequence.Value == pin.Sequence);

                // Vertical timeline tick / highlight beam
                painter.strokeColor = WithAlpha(seatColor, isActive ? (byte)185 : (byte)64);
                painter.lineWidth = isActive ? 1.6f : 1f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, isActive ? plotTop : plotBottom - Mathf.Min(18f, plotHeight * 0.22f)));
                painter.LineTo(new Vector2(x, plotBottom));
                painter.Stroke();

                // Crisp diamond pin marker on bottom track
                float r = isActive ? 5.6f : 4.2f;
                painter.fillColor = pin.EventKind == AiEventKind.SeatEliminated ? danger : seatColor;
                painter.strokeColor = isActive ? highlight : ink;
                painter.lineWidth = isActive ? 1.8f : 1.3f;
                painter.lineJoin = LineJoin.Miter;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, pinY - r));
                painter.LineTo(new Vector2(x + r, pinY));
                painter.LineTo(new Vector2(x, pinY + r));
                painter.LineTo(new Vector2(x - r, pinY));
                painter.ClosePath();
                painter.Fill();
                painter.Stroke();

                LastDrawnMilestoneCount++;
            }
        }

        private void DrawHoverCrosshair(Painter2D painter, float plotLeft, float plotTop, float plotWidth,
            float plotHeight, float plotBottom, bool isPerf)
        {
            if (hoveredSampleIndex < 0 || hoveredSampleIndex >= buffer.Count) return;

            ref readonly var sample = ref buffer.GetSample(hoveredSampleIndex);
            float x = plotLeft + (float)buffer.NormalizeTime(sample.MatchTimeSeconds) * plotWidth;

            painter.strokeColor = WithAlpha(Palette.GetColor(PaletteToken.UiTextPrimary), 185);
            painter.lineWidth = 1.2f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(x, plotTop));
            painter.LineTo(new Vector2(x, plotBottom));
            painter.Stroke();

            var ink = Palette.GetColor(PaletteToken.UnitInkOutline);
            if (isPerf)
            {
                DrawDot(painter, x, ValueToY(sample.FrameMs, 0, cachedMaxTimingMs, plotTop, plotHeight),
                    3.6f, Palette.GetColor(PaletteToken.EnergyAccent), ink);
                DrawDot(painter, x, ValueToY(sample.SimEcsMs, 0, cachedMaxTimingMs, plotTop, plotHeight),
                    3.3f, Palette.GetColor(PaletteToken.SeatA1), ink);
                DrawDot(painter, x, ValueToY(sample.ActiveMobileUnits, 0, cachedMaxLoadCount, plotTop, plotHeight),
                    3.2f, Palette.GetColor(PaletteToken.MassDeposit), ink);
                if (buffer.ObserverTeam >= 0) return;
                DrawDot(painter, x, ValueToY(sample.PeakInFlightProjectiles, 0, cachedMaxLoadCount, plotTop, plotHeight),
                    3.2f, Palette.GetColor(PaletteToken.SeatB4), ink);
                return;
            }

            if (viewMode == TelemetrySeriesViewMode.TeamAggregate)
            {
                if (buffer.ObserverTeam != 1) DrawDot(painter, x, ValueToY(buffer.ReadTeamValue(hoveredSampleIndex, 0, group, subMetric, domainFilter),
                    cachedMinY, cachedMaxY, plotTop, plotHeight), 3.8f, Palette.GetColor(PaletteToken.SeatA1), ink);
                if (buffer.ObserverTeam != 0) DrawDot(painter, x, ValueToY(buffer.ReadTeamValue(hoveredSampleIndex, 1, group, subMetric, domainFilter),
                    cachedMinY, cachedMaxY, plotTop, plotHeight), 3.8f, Palette.GetColor(PaletteToken.SeatB1), ink);
            }
            else
            {
                for (int seat = 0; seat < MatchLaunchConfig.SeatCount; seat++)
                {
                    if (!buffer.GetSeatSample(hoveredSampleIndex, seat).Enabled) continue;
                    float y = ValueToY(buffer.ReadSeatValue(hoveredSampleIndex, seat, group, subMetric, domainFilter),
                        cachedMinY, cachedMaxY, plotTop, plotHeight);
                    DrawDot(painter, x, y, 3.2f, Palette.GetColor(Palette.ForSeat((byte)seat)), ink);
                }
            }
        }

        private bool IsSeatEnabledAnySample(int seatIndex)
        {
            if (buffer == null || buffer.Count == 0) return false;
            return buffer.GetSeatSample(0, seatIndex).Enabled ||
                   buffer.GetSeatSample(buffer.Count - 1, seatIndex).Enabled;
        }

        private static float ValueToY(double value, double minY, double maxY, float plotTop, float plotHeight)
        {
            double span = maxY - minY;
            double normalized = span > 0 ? Math.Max(0.0, Math.Min(1.0, (value - minY) / span)) : 0.0;
            return plotTop + plotHeight * (float)(1.0 - normalized);
        }

        private static void DrawDot(Painter2D painter, float x, float y, float radius, Color32 fill, Color32 stroke)
        {
            painter.fillColor = fill;
            painter.strokeColor = stroke;
            painter.lineWidth = 1.4f;
            painter.BeginPath();
            painter.Arc(new Vector2(x, y), radius, 0f, 360f);
            painter.ClosePath();
            painter.Fill();
            painter.Stroke();
        }

        private static void DrawDashedHorizontalLine(Painter2D painter, float xStart, float xEnd, float y,
            Color32 color, float lineWidth, float dashLen, float gapLen)
        {
            painter.strokeColor = color;
            painter.lineWidth = lineWidth;
            painter.lineCap = LineCap.Butt;
            float x = xStart;
            float step = dashLen + gapLen;
            while (x < xEnd)
            {
                float segEnd = Mathf.Min(x + dashLen, xEnd);
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, y));
                painter.LineTo(new Vector2(segEnd, y));
                painter.Stroke();
                x += step;
            }
        }

        private static string FormatAxisValue(double value, bool isMs)
        {
            if (isMs)
                return value.ToString("0.0", CultureInfo.InvariantCulture) + " ms";
            if (value >= 10000.0)
                return (value / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + "k";
            if (value >= 100.0)
                return value.ToString("0", CultureInfo.InvariantCulture);
            if (value >= 10.0)
                return value.ToString("0.#", CultureInfo.InvariantCulture);
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private static Color32 WithAlpha(Color32 color, byte alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}

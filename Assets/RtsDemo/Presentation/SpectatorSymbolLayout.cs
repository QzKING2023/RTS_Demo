using System.Collections.Generic;
using RtsDemo.Units;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Presentation
{
    // In local icon mesh units. Applied only on the billboard plane.
    internal struct IconShift : IComponentData
    {
        public Unity.Mathematics.float2 Value;
    }

    public sealed partial class StrategicZoomController
    {
        private readonly List<Entity> symbolOrder = new();
        private readonly List<Rect> occupied = new();
        private readonly Dictionary<Entity, SpectatorProjection> previousSymbols = new();

        private static readonly Vector2[] Slots =
        {
            new(0, 40), new(0, -40), new(52, 0), new(-52, 0),
            new(52, 40), new(-52, 40), new(52, -40), new(-52, -40)
        };

        private void LayoutSymbols()
        {
            symbolOrder.Clear();
            occupied.Clear();
            foreach (var pair in projections)
                if (pair.Value.SymbolBounds.width > 0 && spectatorCamera.pixelRect.Contains(pair.Value.Anchor))
                    symbolOrder.Add(pair.Key);

            symbolOrder.Sort((a, b) => projections[a].SimId.CompareTo(projections[b].SimId));
            if (TryGetSelection(out _) && symbolOrder.Remove(SelectedUnit))
                symbolOrder.Insert(0, SelectedUnit);

            foreach (var unit in symbolOrder)
            {
                var item = projections[unit];
                var bounds = item.SymbolBounds;
                Vector2 shift = default;
                bool displaced = previousSymbols.TryGetValue(unit, out var last) &&
                    last.Continuity == item.Continuity && last.DisplayCenter != last.Anchor;
                bool fits = Fits(bounds, displaced ? 5 : 2);
                // Do not move a previously shifted target under the second click.
                if (fits && displaced && unit == SelectedUnit)
                {
                    var nearby = new Rect(bounds.min - Vector2.one * 5, bounds.size + Vector2.one * 10);
                    foreach (var other in symbolOrder)
                        if (other != unit && nearby.Overlaps(projections[other].SymbolBounds))
                        {
                            fits = false;
                            break;
                        }
                    if (Time.unscaledTimeAsDouble < clickDeadline) fits = false;
                }

                if (!fits)
                {
                    if (displaced && Fits(Move(bounds, last.DisplayCenter - last.Anchor), 1))
                    {
                        shift = last.DisplayCenter - last.Anchor;
                        fits = true;
                    }
                    else
                    {
                        foreach (var slot in Slots)
                        {
                            if (!Fits(Move(bounds, slot), 2)) continue;
                            shift = slot;
                            fits = true;
                            break;
                        }
                    }
                }

                item.Crowded = !fits;
                item.DisplayCenter += shift;
                item.SymbolBounds = Move(bounds, shift);
                if (item.SideMark.width > 0) item.SideMark = Move(item.SideMark, shift);
                item.HitBounds = item.SymbolBounds;
                projections[unit] = item;
                occupied.Add(item.SymbolBounds);
            }

            previousSymbols.Clear();
            if (projections.Count == 0) return;
            var manager = publishedWorld.EntityManager;
            foreach (var pair in projections)
            {
                var item = pair.Value;
                var icon = manager.GetComponentData<UnitLayerLinks>(pair.Key).IconEntity;
                Vector2 shift = (item.DisplayCenter - item.Anchor) * (TacticalIconMeshLibrary.NominalHeight / iconHeightPixels);
                manager.SetComponentData(icon, new IconShift { Value = shift });
                if (item.SymbolBounds.width > 0) previousSymbols.Add(pair.Key, item);
            }
        }

        private bool Fits(Rect bounds, float gap)
        {
            var margin = Vector2.one * gap;
            var padded = new Rect(bounds.min - margin, bounds.size + margin * 2);
            foreach (var other in occupied)
                if (padded.Overlaps(other)) return false;
            return OnBattlefield(bounds.min) && OnBattlefield(bounds.max) &&
                OnBattlefield(new Vector2(bounds.xMin, bounds.yMax)) &&
                OnBattlefield(new Vector2(bounds.xMax, bounds.yMin)) && OnBattlefield(bounds.center);
        }

        private static Rect Move(Rect rect, Vector2 offset) => new(rect.position + offset, rect.size);
    }
}

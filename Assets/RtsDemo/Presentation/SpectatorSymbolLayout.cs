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
        public bool Folded;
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

        internal sealed class SymbolGroup
        {
            public Vector2 Anchor;
            public Rect Badge;
            public bool Saturated;
            public readonly Dictionary<Entity, uint> Members = new();
        }

        private readonly List<SymbolGroup> groups = new();
        internal IReadOnlyList<SymbolGroup> Groups => groups;

        private SymbolGroup expanded;
        private uint pageEnd;
        private const int PageSize = 18;

        private bool ClickBadge(Vector2 pointer)
        {
            foreach (var group in groups)
            {
                if (!group.Badge.Contains(pointer)) continue;
                // Cycle after the previous page, even when its members have folded
                // back into the remaining count. Never reuse a revoked identity.
                uint after = expanded != null && (group.Anchor - expanded.Anchor).sqrMagnitude <= 80 * 80
                    ? pageEnd : 0;
                expanded = new SymbolGroup { Anchor = group.Anchor, Saturated = group.Saturated };
                int limit = group.Saturated ? 1 : PageSize;
                for (int pass = 0; pass < 2 && expanded.Members.Count < limit; pass++)
                foreach (var unit in symbolOrder)
                {
                    if (!group.Members.TryGetValue(unit, out uint token)) continue;
                    uint id = projections[unit].SimId;
                    if ((id > after) != (pass == 0)) continue;
                    expanded.Members.Add(unit, token);
                    pageEnd = id;
                    if (expanded.Members.Count == limit) break;
                }
                clickDeadline = 0;
                return true;
            }
            return false;
        }

        private void Fold(Entity unit, ref SpectatorProjection item)
        {
            SymbolGroup group = null;
            foreach (var existing in groups)
                if ((existing.Anchor - item.Anchor).sqrMagnitude <= 80 * 80)
                {
                    group = existing;
                    break;
                }

            if (group == null)
            {
                group = new SymbolGroup { Anchor = item.Anchor };
                groups.Add(group);
            }
            group.Members.Add(unit, item.Continuity);
            item.Crowded = true;
            item.SymbolBounds = item.HitBounds = item.SideMark = default;
        }

        // Search outward in 52 x 40 px rings, including inward slots at viewport edges.
        private bool FindSpace(Rect bounds, out Vector2 shift)
        {
            int limit = Mathf.CeilToInt(Mathf.Max(OutputWidth / 52f, OutputHeight / 40f)) + 1;
            for (int ring = 0; ring <= limit; ring++)
            for (int i = -ring; i <= ring; i++)
            for (int side = 0; side < 4; side++)
            {
                shift = side switch
                {
                    0 => new Vector2(i * 52, ring * 40),
                    1 => new Vector2(i * 52, -ring * 40),
                    2 => new Vector2(ring * 52, i * 40),
                    _ => new Vector2(-ring * 52, i * 40)
                };
                if (Fits(Move(bounds, shift), 2)) return true;
            }
            shift = default;
            return false;
        }

        private void PlaceBadges()
        {
            foreach (var group in groups)
            {
                var badge = new Rect(group.Anchor - new Vector2(22, 15), new Vector2(44, 30));
                if (!FindSpace(badge, out var shift))
                {
                    CoalesceBadges();
                    return;
                }
                group.Badge = Move(badge, shift);
                occupied.Add(group.Badge);
            }
        }

        // At saturation one count replaces all local counts. Reclaim ordinary slots
        // only, keeping selection and the current page independently clickable.
        private void CoalesceBadges()
        {
            var count = groups[0];
            count.Saturated = true;
            occupied.Clear();
            foreach (var unit in symbolOrder)
            {
                var item = projections[unit];
                if (!item.Crowded && (unit == SelectedUnit || item.Expanded))
                    occupied.Add(item.SymbolBounds);
            }
            var badge = new Rect(count.Anchor - new Vector2(22, 15), new Vector2(44, 30));
            // If even one page took the last slot, reserve the count before that page.
            if (!FindSpace(badge, out var shift))
            {
                occupied.Clear();
                if (projections.TryGetValue(SelectedUnit, out var selected)) occupied.Add(selected.SymbolBounds);
                if (!FindSpace(badge, out shift))
                {
                    // No usable battlefield remains outside the HUD and selection.
                    groups.Clear();
                    return;
                }
            }

            count.Badge = Move(badge, shift);
            groups.RemoveRange(1, groups.Count - 1);
            count.Members.Clear();
            foreach (var unit in symbolOrder)
            {
                var item = projections[unit];
                if (!item.Crowded && !item.SymbolBounds.Overlaps(count.Badge)) continue;
                count.Members.Add(unit, item.Continuity);
                item.Crowded = true;
                item.SymbolBounds = item.HitBounds = item.SideMark = default;
                projections[unit] = item;
            }
        }

        private void LayoutSymbols()
        {
            symbolOrder.Clear();
            groups.Clear();
            bool open = false;
            occupied.Clear();
            foreach (var pair in projections)
                if (pair.Value.SymbolBounds.width > 0 && spectatorCamera.pixelRect.Contains(pair.Value.Anchor))
                    symbolOrder.Add(pair.Key);

            symbolOrder.Sort((a, b) => projections[a].SimId.CompareTo(projections[b].SimId));
            // A saturated page gets the first free slot after the selection. Otherwise
            // ordinary local slots can consume every available position on every click.
            Entity priority = Entity.Null;
            if (expanded is { Saturated: true })
            {
                foreach (var pair in expanded.Members)
                    if (projections.TryGetValue(pair.Key, out var current) &&
                        current.Continuity == pair.Value && symbolOrder.Remove(pair.Key))
                    {
                        priority = pair.Key;
                        symbolOrder.Insert(0, priority);
                    }
            }
            if (TryGetSelection(out _) && symbolOrder.Remove(SelectedUnit))
                symbolOrder.Insert(0, SelectedUnit);

            foreach (var unit in symbolOrder)
            {
                var item = projections[unit];
                var bounds = item.SymbolBounds;
                Vector2 shift = default;
                bool displaced = previousSymbols.TryGetValue(unit, out var last) &&
                    last.Continuity == item.Continuity && last.DisplayCenter != last.Anchor;
                // Expanded slots belong to a single opening. Never carry them into a closed group.
                if (displaced && unit != SelectedUnit && last.Expanded) displaced = false;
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
                        item.Expanded = last.Expanded;
                        open |= item.Expanded && expanded != null && expanded.Members.ContainsKey(unit);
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

                if (!fits && !InputBlocked)
                {
                    bool member = expanded != null && expanded.Members.TryGetValue(unit, out uint token)
                        && token == item.Continuity;
                    if (member || unit == SelectedUnit)
                    {
                        fits = FindSpace(bounds, out shift);
                        item.Expanded = fits && member;
                        open |= item.Expanded;
                    }
                }
                if (!fits && !InputBlocked && unit != SelectedUnit && HudRoot?.panel != null)
                {
                    Fold(unit, ref item);
                    projections[unit] = item;
                    continue;
                }
                if (unit == priority) open = item.Expanded = true;
                item.DisplayCenter += shift;
                item.SymbolBounds = Move(bounds, shift);
                if (item.SideMark.width > 0) item.SideMark = Move(item.SideMark, shift);
                item.HitBounds = item.SymbolBounds;
                projections[unit] = item;
                occupied.Add(item.SymbolBounds);
            }

            if (!open) expanded = null;
            PlaceBadges();
            previousSymbols.Clear();
            if (projections.Count == 0) return;
            var manager = publishedWorld.EntityManager;
            foreach (var pair in projections)
            {
                var item = pair.Value;
                var icon = manager.GetComponentData<UnitLayerLinks>(pair.Key).IconEntity;
                Vector2 shift = (item.DisplayCenter - item.Anchor) * (TacticalIconMeshLibrary.NominalHeight / iconHeightPixels);
                manager.SetComponentData(icon, new IconShift { Value = shift, Folded = item.Crowded });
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

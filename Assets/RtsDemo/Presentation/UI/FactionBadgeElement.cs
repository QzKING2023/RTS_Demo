using RtsDemo.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation.UI
{
    [UxmlElement]
    public partial class FactionBadgeElement : VisualElement
    {
        private Faction faction = Faction.Atlas;
        private bool eliminated;

        [UxmlAttribute]
        public Faction Faction
        {
            get => faction;
            set
            {
                if (faction == value) return;
                faction = value;
                MarkDirtyRepaint();
            }
        }

        [UxmlAttribute]
        public bool Eliminated
        {
            get => eliminated;
            set
            {
                if (eliminated == value) return;
                eliminated = value;
                MarkDirtyRepaint();
            }
        }

        public FactionBadgeElement()
        {
            pickingMode = PickingMode.Ignore;
            generateVisualContent += OnGenerateVisualContent;
        }

        private void OnGenerateVisualContent(MeshGenerationContext context)
        {
            var rect = contentRect;
            float size = Mathf.Min(rect.width, rect.height);
            if (size <= 2f) return;

            float ox = rect.x + (rect.width - size) * 0.5f;
            float oy = rect.y + (rect.height - size) * 0.5f;
            var fill = Palette.GetColor(eliminated ? PaletteToken.DormantGrey : PaletteToken.UiTextPrimary);
            var ink = Palette.GetColor(PaletteToken.UnitInkOutline);
            var painter = context.painter2D;
            painter.fillColor = fill;
            painter.strokeColor = ink;
            painter.lineWidth = Mathf.Max(1.2f, size * 0.08f);
            painter.lineJoin = LineJoin.Miter;

            switch (faction)
            {
                case Faction.Atlas:
                    DrawAtlas(painter, ox, oy, size, ink);
                    break;
                case Faction.Lattice:
                    DrawLattice(painter, ox, oy, size, ink);
                    break;
                case Faction.Amalgam:
                    DrawAmalgam(painter, ox, oy, size, ink);
                    break;
            }
        }

        // Chamfered industrial armor hull + dual shoulder vents (90° & 45° corners).
        private static void DrawAtlas(Painter2D painter, float x, float y, float s, Color32 ink)
        {
            float c = s * 0.24f;
            float pad = s * 0.08f;
            float left = x + pad, right = x + s - pad;
            float top = y + pad, bottom = y + s - pad;
            painter.BeginPath();
            painter.MoveTo(new Vector2(left + c, top));
            painter.LineTo(new Vector2(right - c, top));
            painter.LineTo(new Vector2(right, top + c));
            painter.LineTo(new Vector2(right, bottom - c));
            painter.LineTo(new Vector2(right - c, bottom));
            painter.LineTo(new Vector2(left + c, bottom));
            painter.LineTo(new Vector2(left, bottom - c));
            painter.LineTo(new Vector2(left, top + c));
            painter.ClosePath();
            painter.Fill();
            painter.Stroke();

            painter.fillColor = ink;
            float barX = x + s * 0.28f;
            float barW = s * 0.44f;
            float barH = Mathf.Max(1.5f, s * 0.12f);
            DrawRect(painter, barX, y + s * 0.34f, barW, barH);
            DrawRect(painter, barX, y + s * 0.56f, barW, barH);
        }

        // Sharp acute 4-point fractal star polyhedron with inner hollow core.
        private static void DrawLattice(Painter2D painter, float x, float y, float s, Color32 ink)
        {
            float cx = x + s * 0.5f, cy = y + s * 0.5f;
            float outer = s * 0.45f;
            float inner = s * 0.17f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(cx, cy - outer));
            painter.LineTo(new Vector2(cx + inner, cy - inner));
            painter.LineTo(new Vector2(cx + outer, cy));
            painter.LineTo(new Vector2(cx + inner, cy + inner));
            painter.LineTo(new Vector2(cx, cy + outer));
            painter.LineTo(new Vector2(cx - inner, cy + inner));
            painter.LineTo(new Vector2(cx - outer, cy));
            painter.LineTo(new Vector2(cx - inner, cy - inner));
            painter.ClosePath();
            painter.Fill();
            painter.Stroke();

            painter.fillColor = ink;
            float core = s * 0.11f;
            painter.BeginPath();
            painter.MoveTo(new Vector2(cx, cy - core));
            painter.LineTo(new Vector2(cx + core, cy));
            painter.LineTo(new Vector2(cx, cy + core));
            painter.LineTo(new Vector2(cx - core, cy));
            painter.ClosePath();
            painter.Fill();
        }

        // Organic curved 3-lobed metaball contour with circular inner nucleus.
        private static void DrawAmalgam(Painter2D painter, float x, float y, float s, Color32 ink)
        {
            float cx = x + s * 0.5f, cy = y + s * 0.52f;
            float r = s * 0.25f;
            float orbit = s * 0.16f;
            var lobes = new[]
            {
                new Vector2(cx, cy - orbit * 1.15f),
                new Vector2(cx - orbit * 1.05f, cy + orbit * 0.72f),
                new Vector2(cx + orbit * 1.05f, cy + orbit * 0.72f)
            };

            foreach (var center in lobes)
            {
                painter.BeginPath();
                painter.Arc(center, r, 0f, 360f);
                painter.ClosePath();
                painter.Fill();
                painter.Stroke();
            }

            painter.BeginPath();
            painter.Arc(new Vector2(cx, cy), r * 0.95f, 0f, 360f);
            painter.ClosePath();
            painter.Fill();

            painter.fillColor = ink;
            painter.BeginPath();
            painter.Arc(new Vector2(cx, cy), s * 0.12f, 0f, 360f);
            painter.ClosePath();
            painter.Fill();
        }

        private static void DrawRect(Painter2D painter, float x, float y, float w, float h)
        {
            painter.BeginPath();
            painter.MoveTo(new Vector2(x, y));
            painter.LineTo(new Vector2(x + w, y));
            painter.LineTo(new Vector2(x + w, y + h));
            painter.LineTo(new Vector2(x, y + h));
            painter.ClosePath();
            painter.Fill();
        }
    }
}

using RtsDemo.Presentation.UI;
using RtsDemo.Units;
using UnityEngine;
using UnityEngine.UIElements;

namespace RtsDemo.Presentation
{
    public static class BenchmarkLayoutAudit
    {
        // Layout bounds survive a corrupt font atlas. Check the rendered ink inside
        // ALPHA and BRAVO, excluding the button outlines. The panel scales by width.
        public static bool ObserverTextVisible(Texture2D image)
        {
            if (!image) return false;
            float scale = image.width / 2560f;
            bool HasText(int left, int right, int top, int bottom)
            {
                int rows = 0, pixels = 0;
                for (int y = Mathf.RoundToInt(top * scale); y < Mathf.RoundToInt(bottom * scale); y++)
                {
                    int before = pixels;
                    for (int x = Mathf.RoundToInt(left * scale); x < Mathf.RoundToInt(right * scale); x++)
                        if (image.GetPixel(x, image.height - y - 1).g > .44f) pixels++;
                    if (pixels > before) rows++;
                }
                // At 2560 width the reference labels cover 12 rows and ~300 pixels.
                return rows >= 7 * scale && rows <= 17 * scale && pixels >= 150 * scale * scale;
            }
            // The seed uses a separate monospace atlas. Check the numeric end
            // independently since a damaged atlas may still render "SEE".
            return HasText(145, 207, 54, 73) && HasText(220, 282, 54, 73) &&
                   HasText(254, 321, 26, 44) && HasDigit();

            bool HasDigit()
            {
                int pixels = 0;
                for (int y = Mathf.RoundToInt(26 * scale); y < Mathf.RoundToInt(44 * scale); y++)
                    for (int x = Mathf.RoundToInt(311 * scale); x < Mathf.RoundToInt(321 * scale); x++)
                        if (image.GetPixel(x, image.height - y - 1).g > .44f) pixels++;
                return pixels >= 12 * scale * scale;
            }
        }

        public static LayoutAuditResult Layout(SpectatorHudController hud, bool victory = false)
        {
            var result = new LayoutAuditResult();
            var root = hud.Root;
            if (root == null) { result.Errors.Add("Missing HUD root"); return result; }
            void Check(string name)
            {
                var e = root.Q(name);
                if (e == null) { result.Errors.Add("Missing " + name); return; }
                var r = e.worldBound;
                if (!(r.width > 0 && r.height > 0)) result.Errors.Add("Empty " + name);
                for (var parent = e; parent != null; parent = parent.parent)
                {
                    var style = parent.resolvedStyle;
                    if (style.display == DisplayStyle.None || style.visibility != Visibility.Visible || style.opacity <= 0)
                    { result.Errors.Add("Hidden " + name); break; }
                    if (parent != root && (parent == e || style.overflow == Overflow.Visible)) continue;
                    var b = parent.worldBound;
                    if (r.xMin < b.xMin || r.yMin < b.yMin || r.xMax > b.xMax || r.yMax > b.yMax)
                    { result.Errors.Add("Clipped " + name); break; }
                }
            }
            if (victory) { Check("victory-banner"); Check("victory-title"); }
            else
            {
                string[] panels = { "observer-capsule", "top-header", "perf-capsule", "left-wing", "right-wing" };
                Check("top-bar"); Check("analytics-pill-btn");
                for (int i = 0; i < panels.Length; i++)
                {
                    Check(panels[i]);
                    for (int j = 0; j < i; j++)
                        if (root.Q(panels[i]) is VisualElement a && root.Q(panels[j]) is VisualElement b && a.worldBound.Overlaps(b.worldBound))
                            result.Errors.Add(panels[i] + " overlaps " + panels[j]);
                }
                foreach (var team in new[] { "alpha", "bravo" })
                    for (int i = 0; i < 4; i++)
                    {
                        string card = $"seat-card-{team}-{i}";
                        Check(card);
                        foreach (var resource in new[] { "-mass", "-secondary" })
                        { Check(card + resource + "-row"); Check(card + resource + "-readout"); }
                    }
            }
            result.Passed = result.Errors.Count == 0;
            return result;
        }

        public static FramingAuditResult Framing(Camera camera, StrategicZoomSingleton zoom, Bounds bounds, bool full)
        {
            Vector3 focus = zoom.CameraFocus;
            Vector3 up = camera.transform.up;
            float scale = (camera.WorldToScreenPoint(focus + up).y - camera.WorldToScreenPoint(focus - up).y) * .5f;
            var r = new FramingAuditResult { PixelsPerWorldUnit = scale, MinimumViewportMargin = 1,
                IconHeightPixels = zoom.IconWorldScale * TacticalIconMeshLibrary.NominalHeight * scale };
            bool depth = true;
            for (int i = 0; i < 8; i++)
            {
                var p = camera.WorldToViewportPoint(bounds.center + Vector3.Scale(bounds.extents,
                    new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                r.MinimumViewportMargin = Mathf.Min(r.MinimumViewportMargin, Mathf.Min(p.x, 1-p.x), Mathf.Min(p.y, 1-p.y));
                depth &= p.z >= camera.nearClipPlane && p.z <= camera.farClipPlane;
            }
            r.Passed = camera.orthographic == full && (full
                ? zoom.ZoomPercent == StrategicZoomMath.MinZoom && zoom.TacticalIconAlpha == 1 && zoom.World25DAlpha == 0 &&
                    depth && r.MinimumViewportMargin > 0 && Mathf.Abs(r.IconHeightPixels - 28) < .5f
                : zoom.ZoomPercent == StrategicZoomMath.MaxZoom && zoom.World25DAlpha == 1 && zoom.TacticalIconAlpha == 0 &&
                    scale >= 2 && scale < camera.pixelHeight / 4f);
            return r;
        }
    }
}

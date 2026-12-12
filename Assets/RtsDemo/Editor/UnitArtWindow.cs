using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Editor
{
    internal sealed class UnitArtWindow : EditorWindow
    {
        private static readonly ushort[] Ids = { 111, 214, 311 };
        private static readonly string[] Tabs = { "Compare", "Linebacker", "Dart", "Lobe Guard" };
        private static readonly string[] Colors = { "A1", "A2", "A3", "A4", "B1", "B2", "B3", "B4", "Common (G)", "Monochrome" };
        private UnitArtPreview preview;
        private Material monochrome;
        private int tab, tint, tick;
        private float motion = 1;
        private bool playing = true, fit;
        private double start;

        [MenuItem("RTS Demo/Unit Art/Preview")]
        public static void Open() => GetWindow<UnitArtWindow>("Unit Art");

        private void OnEnable()
        {
            minSize = new Vector2(780, 480);
            start = EditorApplication.timeSinceStartup;
        }

        private void OnDisable()
        {
            preview?.Dispose();
            preview = null;
            if (monochrome != null) DestroyImmediate(monochrome);
        }

        private void Update()
        {
            if (!playing) return;
            int next = (int)((EditorApplication.timeSinceStartup - start) * MatchState.TickRate) % (UnitArtPreview.LastTick + 1);
            if (tick == next) return;
            tick = next;
            Repaint();
        }

        private void OnGUI()
        {
            preview ??= new UnitArtPreview();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                tab = GUILayout.Toolbar(tab, Tabs, EditorStyles.toolbarButton);
                GUILayout.Space(12);
                tint = EditorGUILayout.Popup(tint, Colors, EditorStyles.toolbarPopup, GUILayout.Width(120));
                fit = GUILayout.Toggle(fit, "Simulation fit", EditorStyles.toolbarButton);
                if (GUILayout.Button("Reload", EditorStyles.toolbarButton))
                {
                    preview.Dispose();
                    preview = new UnitArtPreview();
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                Slide("Orbit", ref preview.Azimuth, 0, 360);
                Slide("Pitch", ref preview.Elevation, 2, 90);
                Slide("Distance", ref preview.Distance, 1.5f, 10);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(playing ? "Pause" : "Play", GUILayout.Width(60)))
                {
                    playing = !playing;
                    start = EditorApplication.timeSinceStartup - tick / (double)MatchState.TickRate;
                }
                EditorGUI.BeginChangeCheck();
                tick = EditorGUILayout.IntSlider(tick, 0, UnitArtPreview.LastTick);
                if (EditorGUI.EndChangeCheck()) playing = false;
                GUILayout.Label(ActionName(tick), EditorStyles.boldLabel, GUILayout.Width(92));
                Slide("Motion ×", ref motion, 0, 2);
            }

            var area = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (Event.current.type != EventType.Repaint) return;

            int columns = tab == 0 ? Ids.Length : 1;
            float width = Mathf.Floor(area.width / columns);
            float height = Mathf.Min(area.height - 64, width * .93f);
            for (int i = 0; i < columns; i++)
            {
                var rect = new Rect(area.x + i * width + 3, area.y + 4, width - 6, height);
                DrawView(rect, Ids[tab == 0 ? i : tab - 1]);
            }
        }

        private static void Slide(string label, ref float value, float min, float max)
        {
            GUILayout.Label(label, GUILayout.Width(58));
            value = EditorGUILayout.Slider(value, min, max, GUILayout.MinWidth(120));
        }

        private static string ActionName(int t) => t switch
        {
            < 11 => "Idle", < 18 => "Moving", < 33 => "Turning", < 38 or >= 51 and < 56 => "Firing",
            < 58 => "Moving", < 64 => "Hit", < 70 => "Settling", < 84 => "Idle", _ => "Destruction"
        };

        private void DrawView(Rect rect, ushort id)
        {
            var target = RenderTexture.GetTemporary((int)rect.width, (int)rect.height, 24);
            try
            {
                preview.Render(id, target, tick, (byte)Mathf.Min(7, tint), tint >= 8, motion);
                if (tint == 9 && monochrome == null)
                    monochrome = new Material(Shader.Find("Hidden/RtsDemo/Monochrome")) { hideFlags = HideFlags.HideAndDontSave };
                EditorGUI.DrawPreviewTexture(rect, target, tint == 9 ? monochrome : null);
            }
            finally { RenderTexture.ReleaseTemporary(target); }

            var def = preview.Definition(id);
            var space = def.Space;
            float radius = def.Chassis.ChassisRadius;
            if (fit) DrawFit(rect, radius, space);
            var line = new Rect(rect.x + 4, rect.yMax + 2, rect.width - 4, 18);
            GUI.Label(line, $"{id}   {def.Faction}   /   {def.DisplayName}", EditorStyles.boldLabel);
            line.y += 18;
            GUI.Label(line, $"{space.Band}    R {radius:0.##}    Height {space.BodyHeight:0.##}    Y {preview.Ground.y + space.HalfHeight:0.##}");
            line.y += 18;
            GUI.Label(line, $"Clearance    Above {space.ClearanceAbove:0.##}    Below {space.ClearanceBelow:0.##}");
        }

        private void DrawFit(Rect rect, float radius, UnitSpace space)
        {
            GUI.BeginGroup(rect);
            const int steps = 32;
            using (new Handles.DrawingScope(Palette.GetColor(PaletteToken.EnergyAccent)))
            {
                for (int i = 0; i < steps; i++)
                {
                    var low = Point(i, 0);
                    var high = Point(i, space.BodyHeight);
                    Handles.DrawLine(low, Point(i + 1, 0));
                    Handles.DrawLine(high, Point(i + 1, space.BodyHeight));
                    if (i % 8 == 0) Handles.DrawLine(low, high);
                }
            }
            GUI.EndGroup();

            Vector3 Point(int i, float height)
            {
                float a = i * (2 * Mathf.PI / steps);
                var p = preview.Camera.WorldToViewportPoint(preview.Ground + new Vector3(radius * Mathf.Cos(a), height, radius * Mathf.Sin(a)));
                return new Vector3(p.x * rect.width, (1 - p.y) * rect.height);
            }
        }
    }
}

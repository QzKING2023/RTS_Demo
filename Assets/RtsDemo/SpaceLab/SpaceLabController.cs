using RtsDemo.Core;
using RtsDemo.Units;
using UnityEngine;
using UnityEngine.UIElements;

namespace RtsDemo.SpaceLab
{
    public sealed class SpaceLabController : MonoBehaviour
    {
        [SerializeField] UnitCatalogAsset catalog;
        [SerializeField] ThemeStyleSheet theme;
        [SerializeField] VisualTreeAsset layout;

        public SpaceTrial Trial { get; private set; }
        public VisualElement Root { get; private set; }
        PanelRenderer panel;
        PanelSettings settings;
        SpacePlot plot;
        bool side;
        float rise = 2;

        void Awake()
        {
            var camera = gameObject.AddComponent<Camera>();
            camera.cullingMask = 0;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Palette.GetColor(PaletteToken.UiSurfaceInset);
            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = theme;
            settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            settings.referenceResolution = new Vector2Int(1280, 720);
            settings.screenMatchMode = PanelScreenMatchMode.Expand;
            panel = gameObject.AddComponent<PanelRenderer>();
            panel.panelSettings = settings;
            panel.visualTreeAsset = layout;
            ResetTrial();
            panel.RegisterUIReloadCallback(Bind);
        }

        void OnDestroy()
        {
            if (panel) panel.UnregisterUIReloadCallback(Bind);
            Trial?.Dispose();
            if (settings) Destroy(settings);
        }

        void Bind(PanelRenderer renderer, VisualElement root, int version)
        {
            if (root == null || Root == root) return;
            Root = root;
            root.style.unityTextGenerator = TextGeneratorType.Standard;
            plot = new SpacePlot(root.Q("plot"));
            Button("plan").clicked += () => SetSide(false);
            Button("side").clicked += () => SetSide(true);
            Button("run").clicked += () => { Trial.Running = !Trial.Running; Refresh(); };
            Button("step").clicked += () => { Trial.Step(); Refresh(); };
            Button("mid").clicked += () => Seek(160);
            Button("reset").clicked += ResetTrial;
            Button("replay").clicked += () => { Seek(0); Trial.Running = true; Refresh(); };
            Button("up").clicked += () => SetRise(rise + .5f);
            Button("down").clicked += () => SetRise(rise - .5f);
            Refresh();
        }

        Button Button(string key) => Root.Q<Button>(key);
        void Text(string key, string text) => Root.Q<Label>(key).text = text;

        public void SetSide(bool value)
        {
            side = value;
            Refresh();
        }

        public void ResetTrial()
        {
            rise = 2;
            Seek(0);
        }

        public void SetRise(float value)
        {
            rise = Mathf.Clamp(value, .5f, 5);
            Seek(Trial.Tick);
        }

        public void Seek(uint tick)
        {
            Trial?.Dispose();
            Trial = new SpaceTrial(catalog, rise);
            for (uint i = 0; i < tick; i++) Trial.Step();
            Refresh();
        }

        void Update()
        {
            if (!Trial.Running) return;
            Trial.Advance(Time.unscaledDeltaTime);
            if (Trial.AtGoal) Trial.Running = false;
            Refresh();
        }

        void Refresh()
        {
            if (Root == null) return;
            Button("plan").EnableInClassList("selected", !side);
            Button("side").EnableInClassList("selected", side);
            Button("up").SetEnabled(rise < 5);
            Button("down").SetEnabled(rise > .5f);
            Button("run").text = Trial.AtGoal ? "Arrived" : Trial.Running ? "Pause" : "Run";
            Button("run").SetEnabled(!Trial.AtGoal);
            Text("axis", side ? $"Z = {Trial.Pose.Position.y:F2}     /     vertical scale 2x" : "North  +Z     /     4 units per cell");
            Text("status", Trial.Running ? "RUNNING" : "PAUSED");
            Text("tick", $"Tick  {Trial.Tick:0000}");
            var pose = Trial.Pose;
            var site = Trial.Site;
            Text("position", $"X   {pose.Position.x:F2}       Z   {pose.Position.y:F2}       /   {site.Space.Band}");
            Text("sim", $"Simulation    {pose.Elevation:F2}     T{Trial.Tick:0000}");
            Text("view", $"View              {plot.Show(Trial, side, site):F2}     T{Trial.Tick:0000}");
            Text("body", $"Body Y       {site.BottomY:F2}  to  {site.TopY:F2}");
            Text("radius", $"Footprint radius      {site.Radius:F2}");
            Text("above", $"Clearance above     {site.Space.ClearanceAbove:F2}");
            Text("below", $"Clearance below     {site.Space.ClearanceBelow:F2}");
            Text("terrain", $"Terrain Y                  {site.TerrainY:F2}");
            Text("rise", $"+ {rise:F1}");
        }
    }
}

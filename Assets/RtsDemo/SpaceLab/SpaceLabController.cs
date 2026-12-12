using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Mathematics;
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
        LabCase scenario;
        LabOptions options;
        LabOptions First => Trial.Encounter ? LabOptions.Same : scenario == LabCase.Coast ? LabOptions.Tight : LabOptions.Deep;
        LabOptions Second => Trial.Encounter ? LabOptions.Tight : scenario == LabCase.Shoal ? LabOptions.Flat : LabOptions.Closed;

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
            foreach (LabCase choice in System.Enum.GetValues(typeof(LabCase)))
                Button(choice.ToString()).clicked += () => Select(choice);
            Button("first").clicked += () => Toggle(First);
            Button("second").clicked += () => Toggle(Second);
            Button("spawn").clicked += () => Toggle(Trial.Encounter ? LabOptions.Spawn : LabOptions.Tight);
            Button("mid").clicked += () => Seek(KeyTick);
            Button("end").clicked += Finish;
            Button("minimum").clicked += SeekMinimum;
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
            options = LabOptions.None;
            Seek(0);
        }

        public void Select(LabCase choice)
        {
            scenario = choice;
            ResetTrial();
        }

        public void Toggle(LabOptions option)
        {
            options ^= option;
            Seek(option == LabOptions.Spawn ? 0 : Trial.Tick);
        }

        uint KeyTick => scenario switch
        {
            LabCase.Ramp => 160,
            LabCase.Coast => Trial.RejectedStep == 0 ? 80u : Trial.RejectedStep,
            LabCase.Channel when options.HasFlag(LabOptions.Deep) && !options.HasFlag(LabOptions.Closed) => 22,
            _ when Trial.Encounter => 1,
            _ => Trial.RejectedStep != 0 ? Trial.RejectedStep : Trial.DirectMinimum.Tick
        };

        void Finish()
        {
            Seek(0);
            while (!Trial.Finished && Trial.Tick < 256) Trial.Step();
            Refresh();
        }

        public void SeekMinimum()
        {
            Finish();
            Seek(Trial.Minimum.Tick);
        }

        public void SetRise(float value)
        {
            rise = Mathf.Clamp(value, .5f, 5);
            Seek(Trial.Tick);
        }

        public void Seek(uint tick)
        {
            Trial?.Dispose();
            Trial = new SpaceTrial(catalog, scenario, options, rise);
            for (uint i = 0; i < tick; i++) Trial.Step();
            Refresh();
        }

        void Update()
        {
            if (!Trial.Running) return;
            Trial.Advance(Time.unscaledDeltaTime);
            if (Trial.Finished) Trial.Running = false;
            Refresh();
        }

        void Refresh()
        {
            if (Root == null) return;
            Button("plan").EnableInClassList("selected", !side);
            Button("side").EnableInClassList("selected", side);
            Button("up").SetEnabled(rise < 5);
            Button("down").SetEnabled(rise > .5f);
            Button("run").text = Trial.Spawn ? "Spawn" : Trial.AtGoal ? "Arrived" :
                Trial.Finished ? "Stopped" : Trial.Running ? "Pause" : "Run";
            Button("run").SetEnabled(!Trial.Finished);
            Button("step").SetEnabled(!Trial.Spawn);
            Button("replay").SetEnabled(!Trial.Spawn);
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
            Text("above", $"Clearance above     {site.Space.ClearanceAbove:0.00#}");
            Text("below", $"Clearance below     {site.Space.ClearanceBelow:F2}");
            Text("terrain", $"Terrain Y                  {site.TerrainY:F2}");
            Text("rise", $"+ {rise:F1}");
            RefreshCase();
        }

        void Visible(string key, bool show) => Root.Q(key).style.display = show ? DisplayStyle.Flex : DisplayStyle.None;

        void RefreshCase()
        {
            foreach (LabCase choice in System.Enum.GetValues(typeof(LabCase)))
                Button(choice.ToString()).EnableInClassList("selected", choice == scenario);
            var t = Trial;
            bool ramp = scenario == LabCase.Ramp;
            bool flight = scenario == LabCase.Coast;
            bool shoal = scenario == LabCase.Shoal;
            Visible("results", !ramp);
            Visible("riseButtons", ramp);
            Visible("choices", !ramp);
            Visible("minimum", !ramp && !t.Encounter);
            Visible("end", !ramp && !t.Encounter);
            Button("mid").SetEnabled(!t.Spawn);
            Button("mid").text = ramp ? "Ramp midpoint" : $"Key tick   {KeyTick}";
            Text("atlas", $"ATLAS     /     {t.UnitId}");
            Text("callsign", ramp ? "Commander" : t.Name);
            Text("variable", ramp ? "TRIAL     /     PLATEAU RISE" : t.Encounter ?
                "TRIAL     /     PAIR  +  SPAWN" : flight ? "TRIAL     /     105 LOWER MARGIN" : "TRIAL     /     BAND  +  CHANNEL");
            Text("hint", t.Spawn ? "Opening positions at tick zero" : "Replays to this tick after each change");
            if (ramp) return;
            Visible("second", !flight);
            Visible("spawn", t.Encounter || scenario == LabCase.Channel);
            Button("spawn").text = t.Encounter ? "Spawn" : "+0.01";
            Button("first").text = t.Encounter ? "Same" : flight ? "Require 1.10 below" : "Deep";
            Button("second").text = t.Encounter ? "Tight" : shoal ? "Flat bed" : "Closed";
            Button("first").EnableInClassList("selected", options.HasFlag(First));
            Button("second").EnableInClassList("selected", options.HasFlag(Second));
            Button("spawn").EnableInClassList("selected", t.Encounter ? t.Spawn : options.HasFlag(LabOptions.Tight));
            Button("first").SetEnabled(!t.Encounter || !options.HasFlag(LabOptions.Tight));
            Button("second").SetEnabled(!options.HasFlag(LabOptions.Same));
            Text("axis", side ? $"Z = {t.Pose.Position.y:F2}     /     Y in world units" : "North  +Z     /     4 units per cell");
            Text("legend", side ? "SECTION     /     Black center     •     Gold limits     •     Red cross at first conflict     •     Current Z only" :
                "PLAN     /     Footprint rings     •     Hatched cells blocked at center     •     Red cross at first conflict");
            static string Point(float2 p) => $"({p.x:F2}, {p.y:F2})";
            var min = t.Minimum;
            Text("actual", $"TRACK     /     Lowest spare below   {min.Gap:F2}     at T{min.Tick}   {Point(min.Position)}");
            var probe = t.DirectMinimum;
            Text("probe", $"DIRECT     /     Lowest sample below   {probe.Gap:F2}     at step {probe.Tick}   {Point(probe.Position)}");
            string sweep = t.RejectedStep == 0 ? "Straight sweep clear" :
                $"Direct rejection    {t.DirectBlock.Reason}    step {t.RejectedStep}    {Point(t.DirectBlock.BlockedAt)}";
            Text("block", sweep);
            string result = t.FirstHold is { } hold ? $"First hold    T{t.HoldTick}    {Point(hold.Position)}" :
                t.AtGoal ? "Arrived" : "Goal    " + Point(t.Center(t.Goal));
            if (!t.HasPartner)
            {
                Text("peer", result + $"     /     Spare above   {t.Site.AvailableAbove - t.Site.Space.ClearanceAbove:F3}");
                return;
            }
            var b = t.PartnerSite;
            string peer = $"{t.PartnerId}   {b.Space.Band}    Y {t.Partner.Elevation:F2}    Body {b.BottomY:F2} – {b.TopY:F2}    Above {b.Space.ClearanceAbove:F2}    Below {b.Space.ClearanceBelow:F2}    R {b.Radius:F2}";
            Text("peer", peer);
            if (flight)
            {
                Text("block", sweep + "    /    " + result);
                Text("peer", peer + $"    Min below {t.PartnerMinimum.Gap:F2}  T{t.PartnerMinimum.Tick}");
                return;
            }
            bool same = options.HasFlag(LabOptions.Same);
            Text("actual", $"TRACK     /     {t.UnitId}   {Point(t.Pose.Position)}      +      {t.PartnerId}   {Point(t.Partner.Position)}");
            Text("probe", (same ? "Same band     /     Horizontal spare" : "Different bands     /     Vertical spare after both margins") + $"    {t.PairMargin:F3}");
            Text("block", t.Spawn ? (math.all(t.Pose.Position == t.Partner.Position) ? "Shared anchor" :
                    "Second spawn displaced from " + Point(t.Pose.Position)) :
                (t.Conflict is { } p ? $"First sweep conflict    {Point(p)}" : "Sweep clear") +
                    (t.Tick == 0 ? "     /     Ready" : t.AtGoal ? "     /     Crossed" : "     /     Stopped short"));
        }
    }
}

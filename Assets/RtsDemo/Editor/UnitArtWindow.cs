using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Editor
{
    internal sealed class UnitArtWindow : EditorWindow
    {
        private static readonly ushort[] Ids = { 111, 214, 311, 113, 123, 124, 106, 175, 108, 107, 109, 170, 171, 172, 173, 174 };
        private static readonly ushort[] Atlas = { 113, 123, 111, 124, 106 };
        private static readonly ushort[] Opening = { 175, 108, 107, 109 };
        private const int Site = 3;
        private static readonly ushort[] Expansion = { 170, 171, 172, 173, 174 };
        private const int ExpansionTab = Site + 1, DefenseTab = ExpansionTab + 1;
        private const int StrategicTab = DefenseTab + 5, FirstSolo = StrategicTab + 4;
        private bool Series => tab >= DefenseTab && tab < FirstSolo;
        private bool Strategic => tab >= StrategicTab && tab < FirstSolo;
        private ushort FamilyId => Strategic ? (ushort)(160 + 2 * (tab - StrategicTab)) : (ushort)(145 + 3 * (tab - DefenseTab));
        private static readonly string[] DefenseViews = { "All", "T1", "T2", "T3" };
        private static readonly string[] StrategicViews = { "Both", "T2", "T3" };
        private static readonly string[] StrategicNames = { "Long Range", "Long Range", "Missile Silo", "Strategic Silo",
            "Missile Defense", "Missile Defense", "Shield Generator", "Shield Generator" };
        private static readonly string[] DefenseNames = { "Point Defense", "Air Defense", "Torpedo Tower", "Radar", "Sonar" };
        private int defenseView, strategicView;
        private int SeriesView => Strategic ? strategicView : defenseView;
        private static readonly (ushort left, ushort right)[] MobilePairs =
            { (102, 125), (115, 126), (116, 127), (168, 169), (125, 118) };
        private static readonly string[] PairViews = { "Both", "Left", "Right" };
        private static readonly int FirstMobile = FirstSolo + Ids.Length;
        private static readonly ushort[][] AirGroups =
        {
            new ushort[] { 105, 131, 137 }, new ushort[] { 128, 132, 138 }, new ushort[] { 129, 133, 139 },
            new ushort[] { 130, 134, 121 }, new ushort[] { 135, 140 }, new ushort[] { 136, 141 }
        };
        private static readonly int FirstAir = FirstMobile + MobilePairs.Length;
        private bool Mobile => tab >= FirstMobile && tab < FirstAir;
        private static readonly int NavalTab = FirstAir + AirGroups.Length;
        private static readonly ushort[] Fleet = { 114, 117, 142, 143, 144, 119, 104, 120 };
        private static readonly string[] Hulls = { "114  Cutter", "117  Depthguard", "142  Bulwark", "143  Mariner",
            "144  Harbormaster", "119  Ironclad", "104  Sounder", "120  Undertow" };
        private bool Aircraft => tab >= FirstAir && tab < NavalTab;
        private bool Naval => tab == NavalTab;
        private bool Colossus => tab == NavalTab + 1;
        private AtlasColossusStudyAppearance.Study colossusStudy;
        private int FrameCount => Colossus ? 12 * MatchState.TickRate : UnitArtPreview.LastTick + 1;
        private int shipView;
        private bool embarked = true;
        private ushort[] AirGroup => AirGroups[tab - FirstAir];
        private int airView;
        private bool airPower = true, byBand;
        private (ushort left, ushort right) Pair => MobilePairs[tab - FirstMobile];
        private int mobileView;
        private bool powered = true;
        private static readonly string[] Tabs = { "Three factions", "Atlas T1", "Atlas M1a", "M1a · Opening site", "Atlas M1b",
            "Atlas M1c · Point Defense", "Atlas M1c · Air Defense", "Atlas M1c · Torpedo Tower",
            "Atlas M1c · Radar", "Atlas M1c · Sonar",
            "Atlas M1d · Long Range", "Atlas M1d · Silos", "Atlas M1d · Missile Defense", "Atlas M1d · Shields",
            "111  Linebacker", "214  Dart",
            "311  Lobe Guard", "113  Surveyor", "123  Lobber (study)", "124  Skipper (study)", "106  Engineer",
            "175  Core Base (study)", "108  Universal Factory", "107  Mass Extractor", "109  Generator",
            "170  T2 Generator", "171  T3 Generator", "172  Mass Storage", "173  Energy Storage", "174  Mass Fabricator",
            "Atlas 01 · Tanks", "Atlas 01 · Artillery", "Atlas 01 · Mobile Air Defense", "Atlas 01 · Engineers",
            "Atlas 01 · Heavy Tank & Walker", "Atlas 02 · Fighters", "Atlas 02 · Bombers", "Atlas 02 · Transports",
            "Atlas 02 · Scouts", "Atlas 02 · Gunships", "Atlas 02 · Torpedo Bombers", "Atlas 03 · Vessels",
            "Atlas 04 · 122 Colossus" };
        private static readonly string[] Tiers = { "T1", "T2", "T3" };
        private static readonly string[] Details = { "LOD 0", "LOD 1", "LOD 2" };
        private static readonly string[] Sites = { "Ground", "Water", "Flight" };
        private static readonly string[] StaticSites = { "Ground", "Water" };
        private int tier, detail, site;
        private FactoryModuleKind module = FactoryModuleKind.Land;
        private AtlasBuildingStudy.CoreForm core;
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
            int next = (int)((EditorApplication.timeSinceStartup - start) * MatchState.TickRate) % FrameCount;
            if (tick == next) return;
            tick = next;
            Repaint();
        }

        private void OnGUI()
        {
            preview ??= new UnitArtPreview();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                int next = EditorGUILayout.Popup(tab, Tabs, EditorStyles.toolbarPopup, GUILayout.Width(195));
                if (tab != next && (next == Site || tab == Site))
                {
                    preview.Azimuth = next == Site ? 161 : 145;
                    preview.Elevation = next == Site ? 38 : 23;
                    preview.Distance = 3.5f;
                }
                if (tab != next)
                {
                    site = 0;
                    mobileView = airView = 0;
                    if (next == NavalTab + 1)
                    {
                        preview.Elevation = 29;
                        preview.Azimuth = 145;
                        preview.Distance = 3.65f;
                    }
                    else if (next == NavalTab)
                    {
                        preview.Elevation = 55;
                        preview.Distance = 3.5f;
                    }
                    else if (next >= FirstAir && !Aircraft)
                    {
                        preview.Elevation = 39;
                        preview.Distance = 3.5f;
                    }
                    else if (next < FirstAir && (Aircraft || Naval || Colossus) && next != Site) preview.Elevation = 23;
                }
                tab = next;
                tick = Mathf.Clamp(tick, 0, FrameCount - 1);
                GUILayout.FlexibleSpace();
                GUILayout.Space(12);
                tint = EditorGUILayout.Popup(tint, Colors, EditorStyles.toolbarPopup, GUILayout.Width(120));
                if (Colossus || Naval || Aircraft || Mobile || Series || tab is Site or ExpansionTab || tab >= FirstSolo && preview.Definition(Ids[tab - FirstSolo]) == null)
                    GUILayout.Label("02B scale study", EditorStyles.miniLabel);
                else fit = GUILayout.Toggle(fit, "Simulation fit", EditorStyles.toolbarButton);
                if (GUILayout.Button("Reload", EditorStyles.toolbarButton))
                {
                    preview.Dispose();
                    preview = new UnitArtPreview();
                }
            }

            if (Colossus)
            {
                using var row = new EditorGUILayout.HorizontalScope(EditorStyles.toolbar);
                colossusStudy = (AtlasColossusStudyAppearance.Study)EditorGUILayout.EnumPopup(colossusStudy,
                    EditorStyles.toolbarPopup, GUILayout.Width(138));
                if (GUILayout.Button("Front", EditorStyles.toolbarButton, GUILayout.Width(56))) preview.Azimuth = 145;
                if (GUILayout.Button("Bay", EditorStyles.toolbarButton, GUILayout.Width(44))) preview.Azimuth = 25;
                GUILayout.FlexibleSpace();
                detail = GUILayout.Toolbar(detail, Details, EditorStyles.toolbarButton, GUILayout.Width(174));
            }
            else if (Naval)
            {
                using var row = new EditorGUILayout.HorizontalScope(EditorStyles.toolbar);
                shipView = EditorGUILayout.Popup(shipView, Hulls, EditorStyles.toolbarPopup, GUILayout.Width(165));
                var vessel = preview.Vessel(Fleet[shipView]);
                if (vessel.ParkedAircraft != 0)
                    embarked = GUILayout.Toggle(embarked, $"Deck {vessel.ParkedAircraft} · {vessel.ParkScale:P0}",
                        EditorStyles.toolbarButton, GUILayout.Width(106));
                if (vessel.Depth > 0) GUILayout.Label("Hull exposed", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                detail = GUILayout.Toolbar(detail, Details, EditorStyles.toolbarButton, GUILayout.Width(174));
            }
            else if (Aircraft)
            {
                using var row = new EditorGUILayout.HorizontalScope(EditorStyles.toolbar);
                airView = GUILayout.Toolbar(airView, AirGroup.Length == 3 ? DefenseViews : StrategicViews,
                    EditorStyles.toolbarButton, GUILayout.Width(176));
                byBand = GUILayout.Toggle(byBand, "Flight bands", EditorStyles.toolbarButton, GUILayout.Width(86));
                if (AirGroup[0] is 129 or 130)
                    airPower = GUILayout.Toggle(airPower, "Power", EditorStyles.toolbarButton, GUILayout.Width(63));
                GUILayout.FlexibleSpace();
                detail = GUILayout.Toolbar(detail, Details, EditorStyles.toolbarButton, GUILayout.Width(174));
            }
            else if (Mobile)
            {
                using var bar = new EditorGUILayout.HorizontalScope(EditorStyles.toolbar);
                mobileView = GUILayout.Toolbar(mobileView, PairViews, EditorStyles.toolbarButton, GUILayout.Width(176));
                GUILayout.Label($"{Pair.left}   /   {Pair.right}", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                if (Pair.left == 168)
                    site = GUILayout.Toolbar(site, StaticSites, EditorStyles.toolbarButton, GUILayout.Width(136));
                detail = GUILayout.Toolbar(detail, Details, EditorStyles.toolbarButton, GUILayout.Width(174));
            }
            else if (Series) Options(FamilyId);
            else if (tab >= FirstSolo && ShowOptions(Ids[tab - FirstSolo])) Options(Ids[tab - FirstSolo]);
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
                tick = EditorGUILayout.IntSlider(tick, 0, FrameCount - 1);
                if (EditorGUI.EndChangeCheck()) playing = false;
                string action = tab switch
                {
                    _ when Colossus => "122 study",
                    _ when Naval => "Vessel study",
                    _ when Aircraft => "Flight study",
                    _ when Mobile => "Art preview",
                    >= DefenseTab and < FirstSolo => !powered && (Strategic || AtlasDefenseAppearance.IsStation(FamilyId))
                        ? "Supply off" : "Site preview",
                    1 => "T1 preview", 2 or Site or ExpansionTab => "Site preview", 0 => ActionName(tick),
                    _ => Ids[tab - FirstSolo] switch
                    {
                        113 => "Scan preview", 106 => "Tool preview",
                        175 or 108 or 107 or 109 or >= 170 and <= 174 => "Site preview", _ => ActionName(tick)
                    }
                };
                GUILayout.Label(action, EditorStyles.boldLabel, GUILayout.Width(96));
                Slide("Motion ×", ref motion, 0, Mobile || Aircraft || Naval || Colossus ? 1 : 2);
            }

            var area = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (Event.current.type != EventType.Repaint) return;

            int columns = Aircraft ? (airView == 0 ? AirGroup.Length : 1) :
                Mobile ? (mobileView == 0 ? 2 : 1) : Series && SeriesView == 0 ? (Strategic ? 2 : 3) : tab switch
                { 0 => 3, 1 => Atlas.Length, 2 => Opening.Length, ExpansionTab => Expansion.Length, _ => 1 };
            float width = Mathf.Floor(area.width / columns);
            float height = Mathf.Min(area.height - 64, width * .93f);
            for (int i = 0; i < columns; i++)
            {
                var rect = new Rect(area.x + i * width + 3, area.y + 4, width - 6, height);
                DrawView(rect, Colossus ? (ushort)122 : Naval ? Fleet[shipView] : Aircraft ? AirGroup[airView == 0 ? i : airView - 1] :
                    Mobile ? (mobileView == 2 || i == 1 ? Pair.right : Pair.left) :
                    Series ? (ushort)(FamilyId + (SeriesView == 0 ? i : SeriesView - 1)) :
                    tab switch { 0 => Ids[i], 1 => Atlas[i], 2 => Opening[i], Site => (ushort)0,
                    ExpansionTab => Expansion[i], _ => Ids[tab - FirstSolo] });
            }
        }

        private bool ShowOptions(ushort id) => preview.SiteCells(id) > 0 && (!fit || preview.Definition(id) == null);

        private void Options(ushort id)
        {
            using var row = new EditorGUILayout.HorizontalScope(EditorStyles.toolbar);
            if (Series)
            {
                if (Strategic) strategicView = GUILayout.Toolbar(strategicView, StrategicViews, EditorStyles.toolbarButton, GUILayout.Width(176));
                else defenseView = GUILayout.Toolbar(defenseView, DefenseViews, EditorStyles.toolbarButton, GUILayout.Width(176));
                if (Strategic || AtlasDefenseAppearance.IsStation(id))
                    powered = GUILayout.Toggle(powered, "Power", EditorStyles.toolbarButton, GUILayout.Width(63));
            }
            if (id is 107 or 108 or 172 or 173 or 175)
                tier = GUILayout.Toolbar(tier, Tiers, EditorStyles.toolbarButton, GUILayout.Width(132));
            if (id == 108) module = (FactoryModuleKind)EditorGUILayout.EnumPopup(module, EditorStyles.toolbarPopup, GUILayout.Width(104));
            if (id == 175) core = (AtlasBuildingStudy.CoreForm)EditorGUILayout.EnumPopup(core, EditorStyles.toolbarPopup, GUILayout.Width(104));
            GUILayout.FlexibleSpace();
            if (Strategic)
            {
                site = (int)AtlasBuildingStudy.Site.Ground;
                GUILayout.Label("Ground only", EditorStyles.miniLabel);
            }
            else if (AtlasDefenseAppearance.IsMarine(id))
            {
                site = (int)AtlasBuildingStudy.Site.Water;
                GUILayout.Label("Water only", EditorStyles.miniLabel);
            }
            else if (id != 107)
                site = GUILayout.Toolbar(site, id is 108 or 175 ? Sites : StaticSites, EditorStyles.toolbarButton, GUILayout.Width(175));
            detail = GUILayout.Toolbar(detail, Details, EditorStyles.toolbarButton, GUILayout.Width(174));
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
                byte seat = (byte)Mathf.Min(7, tint);
                if (Colossus)
                    preview.RenderColossus(target, tick / (float)FrameCount, seat, tint >= 8,
                        (UnitDetail)(detail + 1), colossusStudy, motion);
                else if (Naval)
                    preview.RenderVessel(id, target, tick, seat, tint >= 8, (UnitDetail)(detail + 1), motion, embarked);
                else if (Aircraft)
                    preview.RenderAircraft(id, airView == 0 ? AirGroup : null, target, tick, seat, tint >= 8,
                        (UnitDetail)(detail + 1), motion, airPower, byBand);
                else if (Mobile)
                {
                    ushort other = mobileView != 0 ? id : id == Pair.left ? Pair.right : Pair.left;
                    preview.RenderMobile(id, other, target, tick, seat, tint >= 8, site == 1, (UnitDetail)(detail + 1), motion);
                }
                else if (tab == Site) preview.RenderSite(target, tick, seat, tint >= 8, motion);
                else if (Series || tab >= FirstSolo && ShowOptions(id))
                    preview.RenderStudy(id, target, tick, seat, tint >= 8, id is 107 or 108 or 172 or 173 or 175 ? tier + 1 : 0,
                        id == 108 ? module : FactoryModuleKind.Land, id == 175 ? core : AtlasBuildingStudy.CoreForm.Base,
                        (AtlasBuildingStudy.Site)site, (UnitDetail)(detail + 1), motion, powered);
                else preview.Render(id, target, tick, seat, tint >= 8, motion, fit);
                if (tint == 9 && monochrome == null)
                    monochrome = new Material(Shader.Find("Hidden/RtsDemo/Monochrome")) { hideFlags = HideFlags.HideAndDontSave };
                EditorGUI.DrawPreviewTexture(rect, target, tint == 9 ? monochrome : null);
            }
            finally { RenderTexture.ReleaseTemporary(target); }

            var line = new Rect(rect.x + 4, rect.yMax + 2, rect.width - 4, 18);
            if (Colossus)
            {
                GUI.Label(line, "122   Colossus   ·   Mobile factory", EditorStyles.boldLabel);
                line.y += 18;
                GUI.Label(line, $"Separate study   ·   R 4   ·   {colossusStudy}   ·   LOD {detail}");
                return;
            }
            if (Naval)
            {
                var ship = preview.Vessel(id);
                GUI.Label(line, $"{id}   T{ship.Tier}   {ship.ModelName}   {ship.FinishVersion}", EditorStyles.boldLabel);
                line.y += 18;
                GUI.Label(line, $"Separate study   ·   Length {ship.Length:0.###}   ·   {ship.Details.Length} parts   ·   LOD {detail}");
                return;
            }
            if (Aircraft)
            {
                var study = preview.Aircraft(id);
                GUI.Label(line, $"{id}   T{study.Tier}   {study.ModelName} v{study.Revision}", EditorStyles.boldLabel);
                line.y += 18;
                string layer = byBand ? (study.High ? "High" : "Low") : "Study";
                GUI.Label(line, $"{layer}   ·   R {study.StudyRadius:0.##}   ·   {study.Details.Length} parts   ·   LOD {detail}");
                return;
            }
            if (Mobile)
            {
                var study = preview.Mobile(id);
                GUI.Label(line, $"{id}   T{study.Tier}   {study.ModelName}", EditorStyles.boldLabel);
                line.y += 18;
                GUI.Label(line, $"Separate study   ·   R {study.StudyRadius:0.##}   ·   {study.Details.Length} parts   ·   LOD {detail}");
                return;
            }
            if (tab == Site)
            {
                GUI.Label(line, "175   Core Base     /     108   Universal Factory     /     107   Mass Extractor     /     109   Generator", EditorStyles.boldLabel);
                line.y += 18;
                GUI.Label(line, "02B scale study   ·   5 × 5   /   3 × 3   /   1 × 1   /   1 × 1      ·      Reference vehicles 106 and 111");
                return;
            }
            var def = preview.Definition(id);
            int cells = preview.SiteCells(id);
            if (cells > 0 && (!fit || def == null))
            {
                string title = id switch { >= 145 and <= 159 => $"T{AtlasDefenseAppearance.FixedTier(id)} {DefenseNames[(id - 145) / 3]}",
                    >= 160 and <= 167 => $"T{AtlasStrategicAppearance.FixedTier(id)} {StrategicNames[id - 160]}",
                    170 => "T2 Generator", 171 => "T3 Generator", 172 => "Mass Storage",
                    173 => "Energy Storage", 174 => "Mass Fabricator", 175 => "Core Base", _ => def.DisplayName };
                GUI.Label(line, $"{id}   {title}", EditorStyles.boldLabel);
                line.y += 18;
                GUI.Label(line, $"Study · {cells} × {cells} cells");
                return;
            }
            if (def == null)
            {
                GUI.Label(line, id == 123 ? "123  Lobber" : "124  Skipper", EditorStyles.boldLabel);
                line.y += 18;
                GUI.Label(line, "Art study · 111 scale");
                return;
            }
            var space = def.Space;
            float radius = def.Chassis.ChassisRadius;
            if (fit) DrawFit(rect, radius, space);
            GUI.Label(line, $"{id}   {def.DisplayName}", EditorStyles.boldLabel);
            if (tab is 1 or 2)
            {
                line.y += 18;
                GUI.Label(line, $"R {radius:0.##}    Height {space.BodyHeight:0.##}");
                return;
            }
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

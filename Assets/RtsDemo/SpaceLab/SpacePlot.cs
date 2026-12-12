using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using static RtsDemo.Core.PaletteToken;

namespace RtsDemo.SpaceLab
{
    // Orthographic projections of the same immutable tick sample. No interpolation or hull offsets.
    internal sealed partial class SpacePlot
    {
        const float Cell = 62;
        readonly VisualElement canvas;
        readonly Label[] labels = new Label[15];
        MapBlueprint map;
        UnitSite site;
        float2 start, goal;
        bool side;
        float Scale => Cell / map.CellSize;
        float Y(float height) => 415 - height * Scale * 2;
        Vector2 XZ(float2 p) => new(p.x * Scale, (map.Size.y * map.CellSize - p.y) * Scale);

        public SpacePlot(VisualElement canvas)
        {
            this.canvas = canvas;
            canvas.generateVisualContent += context => Paint(context.painter2D);
            for (var i = 0; i < labels.Length; i++)
            {
                var label = labels[i] = new Label();
                label.style.position = Position.Absolute;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                label.style.fontSize = 15;
                label.style.width = i >= 8 ? 36 : 110;
                label.style.backgroundColor = (Color)Palette.GetColor(UiSurfacePrimary);
                label.style.height = 26;
                label.style.color = (Color)Palette.GetColor(UiTextSecondary);
                canvas.Add(label);
            }
        }

        public float Show(SpaceTrial trial, bool section, UnitSite sample)
        {
            map = trial.Terrain;
            start = trial.Center(trial.Start);
            goal = trial.Center(trial.Goal);
            site = sample;
            side = section;
            run = trial;
            bool ramp = run.Scenario == LabCase.Ramp;
            foreach (var label in labels) label.style.display = ramp ? DisplayStyle.Flex : DisplayStyle.None;
            if (!ramp)
            {
                ConfigureClearance();
                canvas.MarkDirtyRepaint();
                return site.Center.y;
            }
            Caption(0, "DEEP SEA", 1.5f, side ? 352 : 80);
            Caption(1, "SHALLOWS", side ? 4 : 4.5f, side ? 275 : 80);
            Caption(2, "PLAINS", 6.5f, side ? 348 : 80);
            Caption(3, "PLATEAU", 11, side ? 348 : 80);
            Caption(4, "Seabed ramp", 3.5f, side ? 440 : 390);
            Caption(5, "Land ramp", 8.5f, side ? 440 : 290);
            Caption(6, side ? $"Water   Y {map.WaterY:F1}" : "Cliff", side ? 1.5f : 9.7f, side ? Y(map.WaterY)-30 : 390);
            for (int i = 7; i < labels.Length; i++)
                labels[i].style.display = side ? DisplayStyle.Flex : DisplayStyle.None;
            if (side)
            {
                Caption(7, $"Y   {site.Center.y:F2}", 2.5f, Y(site.Center.y)-15);
                labels[7].style.color = (Color)Palette.GetColor(SeatA1);
                for (int n = 0; n <= 6; n++)
                    Caption(n+8, (n*2).ToString(), .3f, Y(n*2)-15);
            }
            canvas.MarkDirtyRepaint();
            return site.Center.y;
        }

        void Caption(int index, string text, float column, float top)
        {
            labels[index].style.left = Cell * column - (index >= 8 ? 18 : 55);
            labels[index].style.top = top;
            labels[index].text = text;
        }

        void Paint(Painter2D p)
        {
            if (map == null) return;
            if (run.Scenario != LabCase.Ramp) Clearance(p);
            else if (side) Section(p);
            else Plan(p);
        }

        void Plan(Painter2D p)
        {
            for (int z = 0; z < map.Size.y; z++)
            for (int x = 0; x < map.Size.x; x++)
            {
                var cell = map[new int2(x, z)];
                float l = Cell * x, t = Cell * (map.Size.y - 1 - z);
                Box(p, Palette.ForTier(cell.Tier), l, t, Cell, Cell);
                if (cell.Ramp != RampDirection.None)
                {
                    Box(p, cell.Tier == ElevationTier.Seabed ? TerrainShallows : TerrainRamp, l, t, Cell, Cell);
                    for (int n = 1; n <= 3; n++)
                    {
                        float dx = l + n * 14;
                        Line(p, RampStripe, 2, new(dx, t+14), new(dx+10, t+31), new(dx, t+48));
                    }
                }
                Line(p, TerrainGridLine, 1, new(l,t+Cell), new(l,t), new(l+Cell,t));
                if (cell.Tier == ElevationTier.Plateau && x > 0 &&
                    map[new int2(x-1,z)].Tier == ElevationTier.Plains && map[new int2(x-1,z)].Ramp == RampDirection.None)
                    Line(p, TerrainCliffRim, 4, new(l,t), new(l,t+Cell));
            }
            Vector2 a = XZ(start), b = XZ(goal), pos = XZ(site.Center.xz);
            Line(p, UiTextSecondary, 2, a, b);
            Line(p, SeatA1, 3, a, pos);
            Ring(p, UiTextPrimary, a, 5);
            Ring(p, UiTextPrimary, b, 8);
            Ring(p, SeatA1, pos, Scale * site.Radius);
            float d = Scale * site.Radius * .62f;
            Box(p, UnitInkOutline, pos.x-d-2, pos.y-d-2, d*2+4, d*2+4);
            Box(p, SeatA1, pos.x-d, pos.y-d, d*2, d*2);
            Line(p, UnitInkOutline, 3, pos + new Vector2(-3,-6), pos + new Vector2(4,0), pos + new Vector2(-3,6));
        }

        void Section(Painter2D p)
        {
            int z = (int)(site.Center.z / map.CellSize);
            for (int y = 0; y <= 12; y += 2)
                Line(p, UiBorderSubtle, 1, new(0, Y(y)), new(Cell*map.Size.x, Y(y)));
            for (int x = 0; x < map.Size.x; x++)
            {
                var cell = map[new int2(x,z)];
                float l = x * Cell, r = l + Cell;
                float a = Y(MapQuery.SurfaceHeight(cell, new float2(0,math.frac(site.Center.z/map.CellSize)), map.Elevations));
                float b = Y(MapQuery.SurfaceHeight(cell, new float2(1,math.frac(site.Center.z/map.CellSize)), map.Elevations));
                if (cell.Tier <= ElevationTier.Shallows)
                {
                    Box(p, TerrainShallows, l, Y(map.WaterY), Cell, 416-Y(map.WaterY));
                    Line(p, SonarContactPulse, 2, new(l,Y(map.WaterY)), new(r,Y(map.WaterY)));
                }
                Fill(p, cell.Tier <= ElevationTier.Shallows ? TerrainCliffShadow : Palette.ForTier(cell.Tier),
                    new(l,a), new(r,b), new(r,415), new(l,415));
                Line(p, a == b ? TerrainCliffRim : UiTextPrimary, 3, new(l,a), new(r,b));
                Line(p, TerrainGridLine, 1, new(l,36), new(l,415));
            }
            float x0 = site.Center.x * Scale;
            float radius = site.Radius * Scale;
            float top = Y(site.TopY), bottom = Y(site.BottomY), center = Y(site.Center.y);
            for (float x = Cell * 3.5f; x < x0-radius-8; x += 12)
                Line(p, EnergyShieldRim, 1.5f, new(x,center), new(x+7,center));
            Box(p, SeatA1, x0-radius, top, radius*2, bottom-top);
            Line(p, UnitInkOutline, 2, new(x0-radius, center), new(x0+radius, center));
            Ring(p, UnitInkOutline, new(x0,center), 5);
            foreach (float bound in new[] { site.TopY + site.Space.ClearanceAbove, site.BottomY - site.Space.ClearanceBelow })
                Line(p, EnergyAccent, 3, new(x0-radius-10,Y(bound)), new(x0+radius+10,Y(bound)));
        }

        static void Ring(Painter2D p, PaletteToken color, Vector2 pos, float radius)
        {
            p.BeginPath();
            p.strokeColor = Palette.GetColor(color);
            p.lineWidth = 3;
            p.Arc(pos, radius, 0, 360);
            p.Stroke();
        }

        static void Line(Painter2D p, PaletteToken color, float width, params Vector2[] points)
        {
            p.BeginPath();
            p.strokeColor = Palette.GetColor(color);
            p.lineWidth = width;
            p.MoveTo(points[0]);
            for (int i = 1; i < points.Length; i++) p.LineTo(points[i]);
            p.Stroke();
        }

        static void Box(Painter2D p, PaletteToken color, float x, float y, float w, float h) =>
            Fill(p, color, new(x,y), new(x+w,y), new(x+w,y+h), new(x,y+h));

        static void Fill(Painter2D p, PaletteToken color, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            p.BeginPath();
            p.fillColor = Palette.GetColor(color);
            p.MoveTo(a);
            p.LineTo(b);
            p.LineTo(c);
            p.LineTo(d);
            p.ClosePath();
            p.Fill();
        }
    }
}

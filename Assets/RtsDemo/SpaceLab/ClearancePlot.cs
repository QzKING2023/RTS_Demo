using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;
using static RtsDemo.Core.PaletteToken;

namespace RtsDemo.SpaceLab
{
    internal sealed partial class SpacePlot
    {
        SpaceTrial run;
        UnitSite peer;
        bool[,] allowed;
        int left, right, south, north;
        float cell, originX, originZ, vertical;
        float X(float x) => originX + x * cell / map.CellSize;
        float Z(float z) => originZ - z * cell / map.CellSize;
        float Height(float y) => 317 - y * vertical;
        bool Slice(float z) => !side || math.abs(z - site.Center.z) < .001f;
        Vector2 Project(float3 point) => new(X(point.x), side ? Height(point.y) : Z(point.z));

        void ConfigureClearance()
        {
            bool air = run.Scenario is LabCase.Coast or LabCase.AirPair;
            bool pair = run.Encounter;
            left = pair ? 4 : 0;
            right = pair ? 8 : map.Size.x;
            south = pair ? 2 : 0;
            north = pair ? 4 : map.Size.y;
            cell = math.min(800f / (right-left), side ? 200 : 320f / (north-south));
            originX = 403 - (right+left) * cell * .5f;
            originZ = 165 + (north+south) * cell * .5f;
            vertical = air ? 30 : 74;
            if (run.HasPartner) peer = run.PartnerSite;
            allowed = new bool[map.Size.x, map.Size.y];
            for (int x = left; x < right; x++)
            for (int z = south; z < north; z++)
                allowed[x,z] = run.Passable(new int2(x,z));

            void Tag(int n, string value, float x, float top)
            {
                labels[n].style.display = DisplayStyle.Flex;
                Caption(n, value, x / Cell, top);
            }

            if (side)
            {
                for (int y = 0; y <= (air ? 10 : 4); y += air ? 2 : 1)
                    Tag(8 + y / (air ? 2 : 1), y.ToString(), 18, Height(y) - 13);
            }
            else if (run.Scenario == LabCase.Channel)
            {
                Tag(0, run.Options.HasFlag(LabOptions.Closed) ? "CLOSED" : "BYPASS", 58, 24);
                Tag(1, "DIRECT", 58, Z(start.y)-13);
            }
            else
            {
                Tag(0, run.Spawn ? "ANCHOR" : "START", X(start.x), 12);
                if (!run.Spawn) Tag(1, "GOAL", X(goal.x), 12);
                if (run.Scenario == LabCase.Coast)
                {
                    Tag(2, "PLATEAU", X(32), 250);
                    Tag(3, "CLIFF", X(50), 250);
                }
            }
        }

        void Clearance(Painter2D p)
        {
            if (side) Profile(p);
            else Overhead(p);
            if (run.HasPartner && Slice(peer.Center.z))
            {
                Trail(p, run.PartnerRoute, SeatA2);
                Body(p, peer, SeatA2);
            }
            Trail(p, run.Route, SeatA1);
            Body(p, site, SeatA1);

            if (!run.Encounter && Slice(start.y))
            {
                Vector2 min = new(X(run.DirectMinimum.Position.x), side ? 322 : Z(start.y) + 21);
                Line(p, EnergyAccent, 3, min + new Vector2(-6,6), min, min + new Vector2(6,6));
            }
            float2? conflict = run.RejectedStep > 0 ? run.DirectBlock.BlockedAt : run.Conflict;
            if (conflict is { } at && Slice(at.y))
            {
                var point = new Vector2(X(at.x), side ? 301 : Z(at.y));
                if (side) Line(p, AlertDanger, 2, point, new(point.x, 14));
                Line(p, AlertDanger, 4, point - new Vector2(7,7), point + new Vector2(7,7));
                Line(p, AlertDanger, 4, point - new Vector2(7,-7), point + new Vector2(7,-7));
            }
        }

        void Profile(Painter2D p)
        {
            int row = (int)(site.Center.z / map.CellSize);
            for (int x = left; x < right; x++)
            {
                var tile = map[new int2(x,row)];
                float l = X(x * map.CellSize), r = l + cell;
                float h(float u) => Height(MapQuery.SurfaceHeight(tile, new float2(u, math.frac(site.Center.z/map.CellSize)), map.Elevations));
                float a = h(0), b = h(1);
                if (tile.Tier <= ElevationTier.Shallows)
                {
                    float w = Height(map.WaterY);
                    Box(p, TerrainShallows, l, w, cell, Height(0)-w);
                    Line(p, SonarContactPulse, 2, new(l,w), new(r,w));
                }
                Fill(p, Palette.ForTier(tile.Tier), new(l,a), new(r,b), new(r,317), new(l,317));
                Line(p, TerrainGridLine, 1, new(l,12), new(l,317));
                Line(p, a == b ? TerrainCliffRim : UiTextPrimary, 3, new(l,a), new(r,b));
            }
            for (int y = 1; Height(y) > 0; y++)
                Line(p, RampStripe, 1, new(36, Height(y)), new(803, Height(y)));
        }

        void Overhead(Painter2D p)
        {
            for (int x = left; x < right; x++)
            for (int z = south; z < north; z++)
            {
                var tile = map[new int2(x,z)];
                float l = X(x * map.CellSize), t = Z((z + 1) * map.CellSize);
                Box(p, Palette.ForTier(tile.Tier), l,t,cell,cell);
                if (tile.Ramp != RampDirection.None)
                {
                    float dx = MapSymmetryTransform.Offset(tile.Ramp).x * cell * .1f;
                    for (int n = 1; n < 4; n++)
                    {
                        float u = l + n * cell * .25f;
                        Line(p, RampStripe, 2, new(u,t+cell*.2f), new(u+dx,t+cell*.5f), new(u,t+cell*.8f));
                    }
                }
                if (!allowed[x,z])
                    for (int n = 1; n <= 6; n++)
                    {
                        float d = n * cell / 6;
                        Line(p, TerrainCliffRim, 2, new(l,t+d), new(l+d,t));
                        if (n < 6) Line(p, TerrainCliffRim, 2, new(l+d,t+cell), new(l+cell,t+d));
                    }
                Line(p, RampStripe, 1, new(l,t+cell), new(l,t), new(l+cell,t));
            }
            float row = Z(start.y);
            for (float x = X(start.x); x < X(goal.x) - 6; x += 12)
                Line(p, UiTextSecondary, 2, new(x,row), new(x+6,row));
            Ring(p, UiTextPrimary, new(X(start.x), row), 5);
            Ring(p, UiTextPrimary, new(X(goal.x), row), 9);
        }

        void Trail(Painter2D p, List<float3> points, PaletteToken color)
        {
            for (int i = 1; i < points.Count; i++)
            {
                var a = points[i-1];
                var b = points[i];
                if (Slice(a.z) && Slice(b.z) && math.any(a != b))
                    Line(p, color, 3, Project(a), Project(b));
            }
        }

        void Body(Painter2D p, UnitSite body, PaletteToken color)
        {
            var center = Project(body.Center);
            float radius = body.Radius * cell / map.CellSize;
            if (!side)
            {
                Ring(p, color, center, radius);
                Ring(p, UnitInkOutline, center, 4);
                Ring(p, color, center, 2);
                return;
            }
            float a = Height(body.TopY), b = Height(body.BottomY);
            float l = center.x - radius, r = center.x + radius;
            Box(p, color, l, a, 2 * radius, b-a);
            Line(p, UnitInkOutline, 2, new(l,center.y), new(r,center.y));
            foreach (var y in new[] { body.TopY + body.Space.ClearanceAbove, body.BottomY - body.Space.ClearanceBelow })
                Line(p, EnergyAccent, 2, new(l-3,Height(y)), new(r+3,Height(y)));
        }
    }
}

using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Rendering;
using Unity.Transforms;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace RtsDemo.Presentation
{
    public sealed class EconomyVisualMeshLibrary : IDisposable
    {
        public const int GantryLandIndex = 3;
        public const int GantryAirIndex = 4;
        public const int GantryNavalIndex = 5;
        public const int ProgressRingIndex = 6;
        public const int FactoryBadgeBgIndex = 7;
        public const int LabelLandIndex = 8;
        public const int LabelAirIndex = 9;
        public const int LabelNavalIndex = 10;
        public const int ProgressFillIndex = 11;
        public const int DigitStartIndex = 12;
        public const int PercentGlyphIndex = DigitStartIndex + 10;
        private const int SphereIndex = PercentGlyphIndex + 1;

        private readonly Mesh[] meshes = BuildMeshes();
        private readonly RenderMeshArray renderMeshes;

        private readonly Material overlayMaterial;
        private readonly MaterialPropertyBlock properties = new();
        private readonly Dictionary<int,Mesh> labels = new();
        private readonly Mesh strip;
        private readonly Mesh degenerationRim, degenerationBadge, feedingParticle;
        private static readonly int SeatColor = Shader.PropertyToID("_SeatColor");
        private static readonly int VisualParams = Shader.PropertyToID("_VisualParams");

        public EconomyVisualMeshLibrary(Material material)
        {
            overlayMaterial = material;
            renderMeshes = new RenderMeshArray(new[] { material }, meshes);
            var builder = new PaletteMeshBuilder(false);
            builder.Rect(0,-.5f,1,.5f,PaletteToken.UiTextPrimary,1);
            strip = builder.Build("Lattice beam strip");

            var rim = new PaletteMeshBuilder(true);
            var outer = PaletteMeshBuilder.Ellipse(Vector2.zero, Vector2.one * 1.12f, 64);
            rim.Ring(outer, PaletteMeshBuilder.Scale(outer, .95f), PaletteToken.AlertDanger);
            degenerationRim = rim.Build("Mother-Mass degeneration rim");
            degenerationBadge = BuildLabel("↓ DEGENERATED", PaletteToken.AlertDanger, accentStart: 0);

            var particle = new PaletteMeshBuilder(false);
            particle.Fill(PaletteMeshBuilder.Ellipse(Vector2.zero, Vector2.one, 12), PaletteToken.AmalgamNucleus);
            feedingParticle = particle.Build("Mother-Mass feeding particle");
        }

        internal void DrawStrip(Camera camera, Vector3 start, Vector3 end, float width, float alpha, PaletteToken tint)
        {
            var axis = end - start;
            var side = Vector3.Cross(camera.transform.forward,axis).normalized;
            if (side.sqrMagnitude == 0) return;
            var matrix = Matrix4x4.identity;
            matrix.SetColumn(0,axis);
            matrix.SetColumn(1,side*width);
            matrix.SetColumn(2,Vector3.Cross(axis.normalized,side));
            matrix.SetColumn(3,new Vector4(start.x,start.y,start.z,1));
            Draw(camera,strip,matrix,Palette.GetColor(tint),alpha);
        }

        internal void DrawBioVein(Camera camera, Vector3 start, Vector3 end, float width, float elapsed, PaletteToken tint)
        {
            const int dashCount = 12;
            float phase = Mathf.Repeat(elapsed * 1.8f, 1f);
            Vector3 offset = Vector3.Cross(Vector3.up, end - start).normalized * 1.2f + Vector3.up * .7f;
            for (int i = -1; i < dashCount; i++)
            {
                float from = Mathf.Clamp01((i + phase) / dashCount);
                float to = Mathf.Clamp01((i + phase + .58f) / dashCount);
                if (from == to) continue;
                Vector3 a = BioVeinPoint(start, end, offset, from);
                Vector3 b = BioVeinPoint(start, end, offset, to);
                DrawStrip(camera, a, b, width, .85f, tint);
            }
        }

        private static Vector3 BioVeinPoint(Vector3 start, Vector3 end, Vector3 offset, float t) =>
            Vector3.LerpUnclamped(start, end, t) + (4f * t * (1f - t)) * offset;

        internal void DrawDegenerationRim(Camera camera, Vector3 position, float radius)
        {
            var matrix = Matrix4x4.TRS(position, Quaternion.identity, Vector3.one * radius);
            Draw(camera, degenerationRim, matrix, Palette.GetColor(PaletteToken.AlertDanger), 1);
        }

        internal void DrawDegenerationBadge(Camera camera, Vector3 position)
        {
            position.x -= degenerationBadge.bounds.center.x;
            Draw(camera, degenerationBadge, Matrix4x4.Translate(position), Palette.GetColor(PaletteToken.AlertDanger), 1);
        }

        internal void DrawFeedingParticles(Camera camera, Vector3 feedPoint, float age, PaletteToken tint)
        {
            var rotation = camera.transform.rotation;
            for (int i = 0; i < 6; i++)
            {
                float angle = i * (2f * Mathf.PI / 6f);
                float spread = .12f + age * (1f + i * .08f);
                Vector3 position = feedPoint + new Vector3(Mathf.Cos(angle) * spread,
                    .22f + 2f * age * (1f - age), Mathf.Sin(angle) * spread);
                float scale = Mathf.Lerp(.13f, .05f, age);
                Draw(camera, feedingParticle, Matrix4x4.TRS(position, rotation, Vector3.one * scale),
                    Palette.GetColor(tint), 1f - .85f * age);
            }
        }

        internal void DrawNetworkBadge(Camera camera, Vector3 position, int hops)
        {
            if (!labels.TryGetValue(hops,out var mesh))
            {
                int percent = Mathf.RoundToInt(100 * LatticeNetwork.Efficiency(hops));
                string label = hops < 0 ? "\u2715 DISCONNECTED" : $"{hops}-HOP \u00b7 {percent}% BP";
                mesh = BuildLabel(label,PaletteToken.UiTextPrimary);
                labels.Add(hops,mesh);
            }
            position.x -= mesh.bounds.center.x;
            Draw(camera,mesh,Matrix4x4.Translate(position),Palette.GetColor(PaletteToken.AmalgamNucleus),1);
        }

        private void Draw(Camera camera, Mesh mesh, Matrix4x4 matrix, Color tint, float alpha)
        {
            properties.SetVector(SeatColor,tint);
            properties.SetVector(VisualParams,new Vector4(alpha,0,0,0));
            var parameters = new RenderParams(overlayMaterial) { camera = camera, matProps = properties,
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderMesh(parameters,mesh,0,matrix);
        }

        public void Attach(EntityManager manager, Entity unit, UnitIdentity identity, bool gantriesInModel = false)
        {
            bool shield = manager.HasComponent<EnergyShield>(unit);
            bool badge = identity.Faction != Faction.Amalgam &&
                (identity.IsCommandCore || (identity.IsStructure && manager.HasComponent<EnergyConsumer>(unit)));
            if (shield || badge)
                manager.AddComponentData(unit, new EconomyVisualLinks
                {
                    Dome = shield ? CreateLayer(manager, identity.UnitId == 139 ? SphereIndex : 0) : Entity.Null,
                    Alarm = shield ? CreateLayer(manager, 1) : Entity.Null,
                    Badge = badge ? CreateLayer(manager, 2) : Entity.Null
                });
            if (identity.IsUniversalFactory || manager.HasComponent<UniversalFactoryState>(unit))
            {
                if (gantriesInModel) manager.AddComponent<FactoryAppearanceState>(unit);
                manager.AddComponentData(unit, new UniversalFactoryVisualLinks
                {
                    GantryLand = CreateLayer(manager, GantryLandIndex, gantriesInModel),
                    GantryAir = CreateLayer(manager, GantryAirIndex, gantriesInModel),
                    GantryNaval = CreateLayer(manager, GantryNavalIndex, gantriesInModel),
                    ProgressRing = CreateLayer(manager, ProgressRingIndex),
                    BadgeBg = CreateLayer(manager, FactoryBadgeBgIndex),
                    LabelLand = CreateLayer(manager, LabelLandIndex),
                    LabelAir = CreateLayer(manager, LabelAirIndex),
                    LabelNaval = CreateLayer(manager, LabelNavalIndex),
                    ProgressFill = CreateLayer(manager, ProgressFillIndex),
                    DigitHundreds = CreateLayer(manager, DigitStartIndex + 1),
                    DigitTens = CreateLayer(manager, DigitStartIndex),
                    DigitOnes = CreateLayer(manager, DigitStartIndex),
                    PercentGlyph = CreateLayer(manager, PercentGlyphIndex)
                });
            }
        }

        public static void Detach(EntityManager manager, Entity unit)
        {
            if (!manager.Exists(unit)) return;
            if (manager.HasComponent<EconomyVisualLinks>(unit))
            {
                var links = manager.GetComponentData<EconomyVisualLinks>(unit);
                DestroyLayer(links.Dome);
                DestroyLayer(links.Alarm);
                DestroyLayer(links.Badge);
                manager.RemoveComponent<EconomyVisualLinks>(unit);
            }
            if (manager.HasComponent<UniversalFactoryVisualLinks>(unit))
            {
                var links = manager.GetComponentData<UniversalFactoryVisualLinks>(unit);
                DestroyLayer(links.GantryLand);
                DestroyLayer(links.GantryAir);
                DestroyLayer(links.GantryNaval);
                DestroyLayer(links.ProgressRing);
                DestroyLayer(links.BadgeBg);
                DestroyLayer(links.LabelLand);
                DestroyLayer(links.LabelAir);
                DestroyLayer(links.LabelNaval);
                DestroyLayer(links.ProgressFill);
                DestroyLayer(links.DigitHundreds);
                DestroyLayer(links.DigitTens);
                DestroyLayer(links.DigitOnes);
                DestroyLayer(links.PercentGlyph);
                manager.RemoveComponent<UniversalFactoryVisualLinks>(unit);
                if (manager.HasComponent<FactoryAppearanceState>(unit)) manager.RemoveComponent<FactoryAppearanceState>(unit);
            }

            void DestroyLayer(Entity layer)
            {
                if (layer != Entity.Null && manager.Exists(layer)) manager.DestroyEntity(layer);
            }
        }

        private Entity CreateLayer(EntityManager manager, int mesh, bool inModel = false)
        {
            var layer = manager.CreateEntity(typeof(LocalTransform), typeof(UnitRenderTransform), typeof(UnitVisualParams));
            // Keep one authorized visibility value for both the flat fallback and the 3D cassette.
            if (inModel) manager.AddComponent<LocalToWorld>(layer);
            else RenderMeshUtility.AddComponents(layer, manager, new RenderMeshDescription(ShadowCastingMode.Off),
                    renderMeshes, MaterialMeshInfo.FromRenderMeshArrayIndices(0, mesh));
            return layer;
        }

        private static Mesh[] BuildMeshes()
        {
            var result = new Mesh[SphereIndex + 1];
            result[SphereIndex] = BuildDome(false, true);
            result[0] = BuildDome(false);
            result[1] = BuildDome(true);
            result[2] = BuildBadge();
            result[GantryLandIndex] = BuildLandGantry();
            result[GantryAirIndex] = BuildAirGantry();
            result[GantryNavalIndex] = BuildNavalGantry();
            result[ProgressRingIndex] = BuildProgressRing();
            result[FactoryBadgeBgIndex] = BuildFactoryBadge();
            result[LabelLandIndex] = BuildLabel("UF:LND", PaletteToken.MassDeposit);
            result[LabelAirIndex] = BuildLabel("UF:AIR", PaletteToken.EnergyAccent);
            result[LabelNavalIndex] = BuildLabel("UF:NAV", PaletteToken.SubmergedHydroRing);
            var fill = new PaletteMeshBuilder(true);
            fill.Rect(0f, -.04f, 1f, .04f, PaletteToken.MassDeposit);
            result[ProgressFillIndex] = fill.Build("Factory progress fill");
            for (int digit = 0; digit < 10; digit++)
                result[DigitStartIndex + digit] = BuildLabel(((char)('0' + digit)).ToString(), PaletteToken.UiTextPrimary);
            result[PercentGlyphIndex] = BuildLabel("%", PaletteToken.UiTextPrimary);
            return result;
        }

        private static Mesh BuildLandGantry()
        {
            var mesh = new PaletteMeshBuilder(true);
            mesh.Outlined(new Vector2[] { new(-.19f, -.43f), new(.91f, -.43f), new(1.12f, -.22f),
                new(1.12f, .22f), new(.91f, .43f), new(-.19f, .43f) },
                .88f, PaletteToken.UnitInkOutline, PaletteToken.AtlasHullBase);
            mesh.Rect(-.15f, -.31f, .96f, -.21f, PaletteToken.TurretHighlight);
            mesh.Rect(-.15f, .21f, .96f, .31f, PaletteToken.TurretHighlight);
            mesh.Rect(.10f, -.33f, .22f, .33f, PaletteToken.UnitInkOutline);
            mesh.Rect(.16f, -.24f, .29f, .24f, PaletteToken.TurretHighlight);
            for (int step = 0; step < 4; step++)
            {
                float x = .40f + step * .14f;
                mesh.Rect(x, -.13f, x + .055f, .13f, PaletteToken.MassDeposit);
            }
            return mesh.Build("Universal Factory track bay");
        }

        private static Mesh BuildAirGantry()
        {
            var mesh = new PaletteMeshBuilder(true);
            mesh.Outlined(new Vector2[] { new(-.20f, -.40f), new(.32f, -.40f), new(1.44f, -.24f),
                new(1.44f, .19f), new(1.15f, .31f), new(-.20f, .31f) },
                .87f, PaletteToken.UnitInkOutline, PaletteToken.AtlasHullBase);
            for (int stripe = 0; stripe < 3; stripe++)
            {
                float x = .08f + stripe * .20f;
                mesh.Fill(new Vector2[] { new(x, -.20f), new(x + .06f, -.20f),
                    new(x + .19f, .16f), new(x + .13f, .16f) }, PaletteToken.UiTextPrimary);
            }
            for (int beacon = 0; beacon < 2; beacon++)
            {
                float x = .82f + beacon * .21f;
                mesh.Fill(new Vector2[] { new(x, -.12f), new(x + .16f, .02f), new(x, .16f) },
                    PaletteToken.EnergyAccent);
            }
            return mesh.Build("Universal Factory flight deck");
        }

        private static Mesh BuildNavalGantry()
        {
            var mesh = new PaletteMeshBuilder(true);
            mesh.Rect(-.20f, -.48f, 1.23f, .48f, PaletteToken.UnitInkOutline);
            mesh.Rect(-.16f, -.43f, 1.16f, .43f, PaletteToken.AtlasHullBase);
            mesh.Rect(.10f, -.27f, 1.23f, .27f, PaletteToken.UiSurfaceInset);
            mesh.Rect(.10f, -.27f, 1.23f, -.22f, PaletteToken.SubmergedHydroRing);
            mesh.Rect(.10f, .22f, 1.23f, .27f, PaletteToken.SubmergedHydroRing);
            mesh.Rect(.30f, .11f, .43f, .40f, PaletteToken.TurretHighlight);
            mesh.Rect(.36f, .07f, .78f, .16f, PaletteToken.TurretHighlight);
            mesh.Rect(.72f, -.04f, .78f, .12f, PaletteToken.SubmergedHydroRing);
            return mesh.Build("Universal Factory slipway");
        }

        private static Mesh BuildProgressRing()
        {
            var mesh = new PaletteMeshBuilder(true);
            var center = new Vector2(.91f, 0);
            mesh.Ring(PaletteMeshBuilder.Ellipse(center, new Vector2(.98f, .67f), 48),
                PaletteMeshBuilder.Ellipse(center, new Vector2(.93f, .63f), 48), PaletteToken.EnergyShield);
            mesh.Ring(PaletteMeshBuilder.Ellipse(center, new Vector2(.93f, .63f), 48),
                PaletteMeshBuilder.Ellipse(center, new Vector2(.90f, .60f), 48), PaletteToken.EnergyAccent);
            return mesh.Build("Universal Factory conversion ring");
        }

        private static Mesh BuildFactoryBadge()
        {
            var mesh = new PaletteMeshBuilder(true);
            mesh.Outlined(new Vector2[] { new(-1.07f, -.29f), new(1.07f, -.29f), new(1.22f, -.15f),
                new(1.22f, .17f), new(1.07f, .30f), new(-1.07f, .30f), new(-1.22f, .17f), new(-1.22f, -.15f) },
                .94f, PaletteToken.UnitInkOutline, PaletteToken.UiSurfacePrimary);
            mesh.Rect(-1.08f, -.21f, 1.08f, -.10f, PaletteToken.UiSurfaceInset);
            return mesh.Build("Universal Factory badge");
        }

        private static Mesh BuildLabel(string label, PaletteToken accent, int accentStart = 3)
        {
            const float pixel = .055f;
            var mesh = new PaletteMeshBuilder(true);
            for (int letter = 0; letter < label.Length; letter++)
            {
                string rows = Glyph(label[letter]);
                var token = letter < accentStart ? PaletteToken.UiTextPrimary : accent;
                for (int index = 0; index < rows.Length; index++)
                {
                    if (rows[index] != '1') continue;
                    float x = (letter * 4 + index % 3) * pixel;
                    float z = (4 - index / 3) * pixel;
                    mesh.Rect(x, z, x + pixel, z + pixel, token);
                }
            }
            var result = mesh.Build("Factory glyph " + label);
            // All digits have the same bounds so mesh swaps preserve correct culling.
            if (label.Length == 1)
                result.bounds = new Bounds(new Vector3(1.5f * pixel, 0, 2.5f * pixel),
                    new Vector3(3f * pixel, 0, 5f * pixel));
            return result;
        }

        private static string Glyph(char character) => character switch
        {
            '0' => "111101101101111", '1' => "010110010010111",
            '2' => "111001111100111", '3' => "111001111001111",
            '4' => "101101111001001", '5' => "111100111001111",
            '6' => "111100111101111", '7' => "111001001001001",
            '8' => "111101111101111", '9' => "111101111001111",
            'U' => "101101101101111", 'F' => "111100110100100",
            ':' => "000010000010000", 'L' => "100100100100111",
            'N' => "101111111111101", 'D' => "110101101101110",
            'A' => "010101111101101", 'I' => "111010010010111",
            'R' => "110101110101101", 'V' => "101101101101010",
            ' ' => "000000000000000", '-' => "000000111000000",
            '\u00b7' => "000000010000000", '\u2715' => "101101010101101",
            'H' => "101101111101101", 'O' => "111101101101111",
            'P' => "110101110100100", 'B' => "110101110101110",
            'S' => "111100111001111", 'C' => "111100100100111",
            'E' => "111100110100111", 'T' => "111010010010010",
            '%' => "101001010100101",
            'G' => "111100101101111", '↓' => "010010010111010",
            _ => throw new ArgumentOutOfRangeException(nameof(character))
        };

        private static Mesh BuildDome(bool alarm, bool sphere = false)
        {
            const int sectors = 48, bands = 8;
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var indices = new List<int>();
            var rim = Palette.GetColor(alarm ? PaletteToken.EnergyAccent : PaletteToken.EnergyShieldRim);
            var fill = Palette.GetColor(PaletteToken.EnergyShieldFill);

            for (int i = 0; i < sectors; i++)
            {
                float a = i * (2 * Mathf.PI / sectors), b = (i + 1) * (2 * Mathf.PI / sectors);
                if (!alarm || i % 4 < 2)
                    Quad(Point(a, .012f), Point(b, .012f), Point(b, .05f), Point(a, .05f), rim);
                if (alarm) continue;
                for (int j = sphere ? -bands : 0; j < bands; j++)
                {
                    float low = j * (Mathf.PI / (2 * bands)), high = (j + 1) * (Mathf.PI / (2 * bands));
                    Quad(Point(a, low), Point(b, low), Point(b, high), Point(a, high), fill);
                }
            }
            var mesh = new Mesh { name = alarm ? "Shield dashed alarm" : sphere ? "Transport shield" : "Energy shield dome" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.uv = new Vector2[vertices.Count];
            mesh.SetTriangles(indices, 0);
            return mesh;

            static Vector3 Point(float angle, float latitude) =>
                new(Mathf.Cos(angle) * Mathf.Cos(latitude), Mathf.Sin(latitude), Mathf.Sin(angle) * Mathf.Cos(latitude));

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
            {
                int first = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                vertices.Add(d);
                for (int i = 0; i < 4; i++) colors.Add(color);
                indices.Add(first);
                indices.Add(first + 1);
                indices.Add(first + 2);
                indices.Add(first);
                indices.Add(first + 2);
                indices.Add(first + 3);
            }
        }

        private static Mesh BuildBadge()
        {
            var mesh = new PaletteMeshBuilder(true);
            mesh.Rect(-1.56f, -.46f, 1.56f, .46f, PaletteToken.UnitInkOutline);
            mesh.Rect(-1.51f, -.41f, 1.51f, .41f, PaletteToken.UiSurfacePrimary);
            var bolt = new[] { new Vector2(-1.12f, .34f), new Vector2(-1.4f, -.04f), new Vector2(-1.16f, -.04f) };
            mesh.Fill(bolt, PaletteToken.EnergyAccent);
            bolt = new[] { new Vector2(-1.25f, .04f), new Vector2(-1.02f, .04f), new Vector2(-1.3f, -.33f) };
            mesh.Fill(bolt, PaletteToken.EnergyAccent);
            string[] glyphs = { "111100111001111", "111010010010010", "010101111101101",
                "100100100100111", "100100100100111" };
            for (int letter = 0; letter < glyphs.Length; letter++)
            for (int pixel = 0; pixel < 15; pixel++)
            {
                if (glyphs[letter][pixel] != '1') continue;
                float x = -.89f + (letter * 4 + pixel % 3) * .12f;
                float z = -.3f + (4 - pixel / 3) * .12f;
                mesh.Rect(x, z, x + .12f, z + .12f, PaletteToken.UiTextPrimary);
            }
            return mesh.Build("Lightning STALL badge");
        }

        public void Dispose()
        {
            foreach (var mesh in meshes) Release(mesh);
            foreach (var mesh in labels.Values) Release(mesh);
            labels.Clear();
            Release(strip);
            Release(degenerationRim);
            Release(degenerationBadge);
            Release(feedingParticle);

            static void Release(Mesh mesh)
            {
                if (Application.isPlaying) Object.Destroy(mesh);
                else Object.DestroyImmediate(mesh);
            }
        }
    }
}

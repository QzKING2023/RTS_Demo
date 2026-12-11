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
        private readonly Mesh[] meshes = { BuildDome(false), BuildDome(true), BuildBadge() };
        private readonly RenderMeshArray renderMeshes;

        public EconomyVisualMeshLibrary(Material material) => renderMeshes = new RenderMeshArray(new[] { material }, meshes);

        public void Attach(EntityManager manager, Entity unit, UnitIdentity identity)
        {
            bool shield = manager.HasComponent<EnergyShield>(unit);
            bool badge = identity.Faction != Faction.Amalgam &&
                (identity.IsCommandCore || (identity.IsStructure && manager.HasComponent<EnergyConsumer>(unit)));
            if (!shield && !badge) return;
            manager.AddComponentData(unit, new EconomyVisualLinks
            {
                Dome = shield ? CreateLayer(manager, 0) : Entity.Null,
                Alarm = shield ? CreateLayer(manager, 1) : Entity.Null,
                Badge = badge ? CreateLayer(manager, 2) : Entity.Null
            });
        }

        public static void Detach(EntityManager manager, Entity unit)
        {
            if (!manager.Exists(unit) || !manager.HasComponent<EconomyVisualLinks>(unit)) return;
            var links = manager.GetComponentData<EconomyVisualLinks>(unit);
            if (links.Dome != Entity.Null && manager.Exists(links.Dome)) manager.DestroyEntity(links.Dome);
            if (links.Alarm != Entity.Null && manager.Exists(links.Alarm)) manager.DestroyEntity(links.Alarm);
            if (links.Badge != Entity.Null && manager.Exists(links.Badge)) manager.DestroyEntity(links.Badge);
            manager.RemoveComponent<EconomyVisualLinks>(unit);
        }

        private Entity CreateLayer(EntityManager manager, int mesh)
        {
            var layer = manager.CreateEntity(typeof(LocalTransform), typeof(UnitRenderTransform), typeof(UnitVisualParams));
            RenderMeshUtility.AddComponents(layer, manager, new RenderMeshDescription(ShadowCastingMode.Off),
                renderMeshes, MaterialMeshInfo.FromRenderMeshArrayIndices(0, mesh));
            return layer;
        }

        private static Mesh BuildDome(bool alarm)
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
                for (int j = 0; j < bands; j++)
                {
                    float low = j * (Mathf.PI / (2 * bands)), high = (j + 1) * (Mathf.PI / (2 * bands));
                    Quad(Point(a, low), Point(b, low), Point(b, high), Point(a, high), fill);
                }
            }
            var mesh = new Mesh { name = alarm ? "Shield dashed alarm" : "Energy shield dome" };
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
                float z = -.3f + (pixel / 3) * .12f;
                mesh.Rect(x, z, x + .12f, z + .12f, PaletteToken.UiTextPrimary);
            }
            return mesh.Build("Lightning STALL badge");
        }

        public void Dispose()
        {
            foreach (var mesh in meshes)
                if (Application.isPlaying) Object.Destroy(mesh);
                else Object.DestroyImmediate(mesh);
        }
    }
}

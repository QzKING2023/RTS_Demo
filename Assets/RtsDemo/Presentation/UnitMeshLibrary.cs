using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Presentation
{
    [MaterialProperty("_SeatColor")]
    public struct UnitSeatColor : IComponentData
    {
        public float4 Value;

        public const PaletteToken CommonTint = PaletteToken.TurretHighlight;

        public static UnitSeatColor FromSeat(byte seatIndex, bool common = false)
        {
            var color = Palette.GetColor(common ? CommonTint : Palette.ForSeat(seatIndex));
            return new UnitSeatColor { Value = Palette.ToFloat4(color) };
        }
    }

    [MaterialProperty("_VisualParams")]
    public struct UnitVisualParams : IComponentData
    {
        public float4 Value; // X is layer opacity.
    }

    /// <summary>Owns the procedural meshes and borrows the supplied material.</summary>
    public sealed class UnitMeshLibrary : IDisposable
    {
        private const int FactionCount = 3;
        private const int DomainCount = 4;
        private const int ChassisStart = FactionCount;
        private const int TurretStart = ChassisStart + FactionCount * DomainCount * 2;
        public const int TacticalIconStart = TurretStart + FactionCount;
        public const int ContactStart = TacticalIconStart + TacticalIconMeshLibrary.MeshCount;
        public const int CrystalStart = ContactStart + 4;
        public const int TreadShadow = CrystalStart + 5;
        public const int LightVehicleShadow = TreadShadow + 1;
        public const int StructureShadow = LightVehicleShadow + 1;
        public const int MeshCount = StructureShadow + 1;
        public const int MaterialIndex = 0;

        private readonly Mesh[] meshes = new Mesh[MeshCount];
        private bool disposed;
        public RenderMeshArray RenderMeshes { get; }

        public UnitMeshLibrary(Material material)
        {
            if (material == null)
                throw new ArgumentNullException(nameof(material));

            for (int factionIndex = 0; factionIndex < FactionCount; factionIndex++)
            {
                var faction = (Faction)factionIndex;
                meshes[GetShadowIndex(faction)] = BuildShadow(faction);
                meshes[GetTurretIndex(faction)] = BuildTurret(faction);
                for (int domainIndex = 0; domainIndex < DomainCount; domainIndex++)
                {
                    var domain = (CombatDomain)domainIndex;
                    meshes[GetChassisIndex(faction, domain, false)] = BuildChassis(faction, domain, false);
                    meshes[GetChassisIndex(faction, domain, true)] = BuildChassis(faction, domain, true);
                }
            }
            TacticalIconMeshLibrary.Fill(meshes, TacticalIconStart);
            var square = new Vector2[] { new(1,1), new(-1,1), new(-1,-1), new(1,-1) };
            var radar = new PaletteMeshBuilder(false);
            radar.Ring(square,PaletteMeshBuilder.Scale(square,.8f),PaletteToken.UiTextPrimary);
            meshes[ContactStart] = radar.Build("Radar contact");
            var heading = new PaletteMeshBuilder(false);
            heading.Rect(0,-.08f,2,.08f,PaletteToken.UiTextPrimary);
            meshes[ContactStart+1] = heading.Build("Radar velocity");
            var sonar = new PaletteMeshBuilder(false);
            var circle = PaletteMeshBuilder.Ellipse(Vector2.zero,Vector2.one,32);
            sonar.Ring(circle,PaletteMeshBuilder.Scale(circle,.91f),PaletteToken.SonarContactPulse);
            sonar.Ring(PaletteMeshBuilder.Scale(circle,.66f),PaletteMeshBuilder.Scale(circle,.58f),PaletteToken.SonarContactPulse);
            meshes[ContactStart+2] = sonar.Build("Sonar pulse");
            var diamond = new PaletteMeshBuilder(false);
            diamond.Fill(new Vector2[] { new(.22f,0),new(0,.22f),new(-.22f,0),new(0,-.22f) },PaletteToken.SonarContactPulse);
            meshes[ContactStart+3] = diamond.Build("Sonar center");
            for (int i = 0; i < 5; i++) meshes[CrystalStart+i] = BuildCrystal(i);
            meshes[TreadShadow] = BuildTreadShadow();
            meshes[LightVehicleShadow] = BuildTreadShadow(.851f, .92f);
            meshes[StructureShadow] = BuildStructureShadow();
            RenderMeshes = new RenderMeshArray(new[] { material }, meshes);
            // 所有单位图层销毁后，网格库仍要为后续单位和残骸提供同一份宿主。
            RenderMeshes.Retain();
        }

        public static int GetShadowIndex(Faction faction) => (int)faction;

        public static int GetChassisIndex(Faction faction, CombatDomain domain, bool isCommandCore) =>
            ChassisStart + ((int)faction * DomainCount + (int)domain) * 2 + (isCommandCore ? 1 : 0);

        public static int GetChassisIndex(UnitIdentity identity)
        {
            if (identity.IsColonizerPod) return CrystalStart;
            return identity.NodeKind switch
            {
                LatticeNodeKind.SubCore => CrystalStart+1,
                LatticeNodeKind.Relay => CrystalStart+2,
                LatticeNodeKind.WarGate => CrystalStart+3,
                LatticeNodeKind.Facility => CrystalStart+4,
                _ => GetChassisIndex(identity.Faction,identity.Domain,identity.IsCommandCore)
            };
        }

        private static Vector2[] Dart() => new Vector2[] { new(0,1.2f),new(-.48f,-.84f),
            new(0,-.45f),new(.48f,-.84f) };

        private static Mesh BuildCrystal(int variant)
        {
            var mesh = new PaletteMeshBuilder(true);
            var contour = variant == 0 ? Dart() : GetFactionSilhouetteContour(Faction.Lattice,true);
            if (variant == 2)
                for (int i = 0; i < contour.Length; i++) contour[i] = Vector2.Scale(contour[i],new Vector2(.33f,1.45f));
            mesh.AddHullSides(contour, PaletteToken.LatticeCoreBase);
            if (variant == 3)
            {
                mesh.Ring(contour,PaletteMeshBuilder.Scale(contour,.66f),PaletteToken.LatticeCoreBase);
                mesh.Ring(PaletteMeshBuilder.Scale(contour,.79f),PaletteMeshBuilder.Scale(contour,.74f),
                    PaletteToken.LatticeCoreBase,1);
            }
            else
            {
                mesh.Outlined(contour,.93f,PaletteToken.UnitInkOutline,PaletteToken.LatticeCoreBase);
                mesh.Fill(PaletteMeshBuilder.Scale(contour,variant == 1 ? .6f : .36f),PaletteToken.LatticeCoreBase,1);
                if (variant == 1) mesh.Fill(PaletteMeshBuilder.Scale(contour,.34f),PaletteToken.LatticeCoreBase);
            }
            return mesh.Build("Lattice " + new[] { "Pod", "Sub-Core", "Relay", "War-Gate", "Facility" }[variant]);
        }

        public static int GetTurretIndex(Faction faction) => TurretStart + (int)faction;

        public static int GetTacticalIconIndex(TacticalIconShape shape, TechTier tier, Faction faction) =>
            TacticalIconStart + TacticalIconMeshLibrary.GetLocalIndex(shape, tier, faction);

        public static MaterialMeshInfo GetMaterialMeshInfo(int meshIndex) =>
            MaterialMeshInfo.FromRenderMeshArrayIndices(MaterialIndex, meshIndex);

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            RenderMeshes.Release();
            for (int i = 0; i < meshes.Length; i++)
            {
                if (Application.isPlaying)
                    Object.Destroy(meshes[i]);
                else
                    Object.DestroyImmediate(meshes[i]);
                meshes[i] = null;
            }
        }

        // Returns a fresh CCW contour in the unit's XZ plane, with +Y in the contour pointing forward (+Z).
        public static Vector2[] GetFactionSilhouetteContour(Faction faction, bool isCommandCore) => faction switch
        {
            Faction.Atlas when isCommandCore => new Vector2[]
            {
                new(.48f, 1f), new(-.48f, 1f), new(-.68f, .8f), new(-.68f, .55f),
                new(-.84f, .55f), new(-.98f, .41f), new(-.98f, -.61f), new(-.79f, -.8f),
                new(.79f, -.8f), new(.98f, -.61f), new(.98f, .41f), new(.84f, .55f),
                new(.68f, .55f), new(.68f, .8f)
            },
            Faction.Atlas => new Vector2[]
            {
                new(.45f, 1f), new(-.45f, 1f), new(-.66f, .79f), new(-.66f, -.66f),
                new(-.45f, -.87f), new(.45f, -.87f), new(.66f, -.66f), new(.66f, .79f)
            },
            Faction.Lattice when isCommandCore => new Vector2[]
            {
                new(0, 1.06f), new(-.17f, .29f), new(-.94f, .42f), new(-.31f, -.22f),
                new(0, -.98f), new(.31f, -.22f), new(.94f, .42f), new(.17f, .29f)
            },
            Faction.Lattice => new Vector2[]
            {
                new(0, 1.06f), new(-.83f, .08f), new(-.39f, .17f), new(-.62f, -.74f),
                new(0, -.37f), new(.62f, -.74f), new(.39f, .17f), new(.83f, .08f)
            },
            Faction.Amalgam => OrganicContour(isCommandCore, 1f),
            _ => throw new ArgumentOutOfRangeException(nameof(faction))
        };

        private static Vector2[] OrganicContour(bool isCommandCore, float size)
        {
            var contour = new Vector2[64];
            int lobes = isCommandCore ? 5 : 3;
            for (int i = 0; i < contour.Length; i++)
            {
                float angle = i * (2f * Mathf.PI / contour.Length);
                float radius = size * (.82f + .09f * Mathf.Sin(angle) +
                    .09f * Mathf.Cos((angle - Mathf.PI / 2f) * lobes));
                contour[i] = new Vector2(Mathf.Cos(angle) * radius * (isCommandCore ? 1.02f : .82f),
                    Mathf.Sin(angle) * radius);
            }
            return contour;
        }

        // A broad track footprint with a soft contact edge. Keep the shared slope and intel layer.
        public static Mesh BuildTreadShadow(float width = 1, float length = 1)
        {
            var footprint = new Vector2[]
            {
                new(.83f, 1.13f), new(-.83f, 1.13f), new(-1.05f, .91f), new(-1.05f, -.91f),
                new(-.83f, -1.13f), new(.83f, -1.13f), new(1.05f, -.91f), new(1.05f, .91f)
            };
            for (int i = 0; i < footprint.Length; i++)
                footprint[i] = Vector2.Scale(footprint[i], new Vector2(width, length));
            var mesh = new PaletteMeshBuilder(onGround: true);
            mesh.Fill(footprint, PaletteToken.UiHardShadow);
            mesh.Ring(PaletteMeshBuilder.Scale(footprint, 1.27f), footprint,
                PaletteToken.UiHardShadow, fadeOuter: true);
            return mesh.Build("Tread contact");
        }

        public static Mesh BuildStructureShadow() => BuildTreadShadow(.945f, .88f);

        public static Mesh BuildShadow(Faction faction)
        {
            var mesh = new PaletteMeshBuilder(onGround: true);
            mesh.Fill(GetFactionSilhouetteContour(faction, false), PaletteToken.UiHardShadow);
            return mesh.Build($"{faction} Shadow");
        }

        private static Mesh BuildChassis(Faction faction, CombatDomain domain, bool isCommandCore)
        {
            var mesh = new PaletteMeshBuilder(onGround: true);
            if (faction == Faction.Amalgam && domain == CombatDomain.SeaSurface)
            {
                var wake = PaletteMeshBuilder.Ellipse(new Vector2(0, -.18f), new Vector2(.92f, 1.15f), 64);
                var innerWake = PaletteMeshBuilder.Ellipse(new Vector2(0, -.18f), new Vector2(.88f, 1.11f), 64);
                mesh.Ring(wake, innerWake, PaletteToken.SubmergedHydroRing, outerY: -1, innerY: -1);
            }
            else if (domain == CombatDomain.SeaSurface)
            {
                mesh.Fill(new Vector2[] { new(-.65f, -1.02f), new(0, -1.32f), new(0, -1.44f), new(-.72f, -1.1f) },
                    PaletteToken.SubmergedHydroRing, y: -1);
                mesh.Fill(new Vector2[] { new(.65f, -1.02f), new(0, -1.32f), new(0, -1.44f), new(.72f, -1.1f) },
                    PaletteToken.SubmergedHydroRing, y: -1);
            }
            else if (domain == CombatDomain.Submerged)
            {
                var ripple = PaletteMeshBuilder.Ellipse(Vector2.zero, new Vector2(1.15f, 1.24f), 48);
                mesh.Ring(ripple, PaletteMeshBuilder.Scale(ripple, .96f), PaletteToken.SubmergedHydroRing);
            }

            var contour = faction == Faction.Lattice && domain == CombatDomain.Air ? Dart() : GetFactionSilhouetteContour(faction, isCommandCore);
            var hullColor = faction switch
            {
                Faction.Atlas => PaletteToken.AtlasHullBase,
                Faction.Lattice => PaletteToken.LatticeCoreBase,
                _ => PaletteToken.DormantGrey
            };
            if (domain == CombatDomain.Submerged && faction != Faction.Lattice) hullColor = PaletteToken.TerrainShallows;
            mesh.AddHullSides(contour, hullColor, closeBottom: domain != CombatDomain.Land);
            mesh.Outlined(contour, .9f, PaletteToken.UnitInkOutline, hullColor);

            switch (faction)
            {
                case Faction.Atlas:
                    float shoulder = isCommandCore ? .62f : .44f;
                    mesh.Rect(-shoulder - .08f, -.48f, -shoulder + .08f, .42f, hullColor, seatMask: 1f);
                    mesh.Rect(shoulder - .08f, -.48f, shoulder + .08f, .42f, hullColor, seatMask: 1f);
                    if (isCommandCore)
                        mesh.Rect(-.23f, .46f, .23f, .59f, PaletteToken.TurretHighlight);
                    break;
                case Faction.Lattice:
                    if (isCommandCore)
                        mesh.Ring(PaletteMeshBuilder.Scale(contour,.78f),PaletteMeshBuilder.Scale(contour,.65f),hullColor,1);
                    mesh.Fill(new Vector2[] { new(0, .78f), new(-.28f, .25f), new(0, .38f) }, hullColor, seatMask: 1f);
                    mesh.Fill(new Vector2[] { new(0, .78f), new(.28f, .25f), new(0, .38f) }, hullColor, seatMask: 1f);
                    mesh.Fill(new Vector2[] { new(0, .18f), new(-.18f, -.16f), new(0, -.08f), new(.18f, -.16f) },
                        hullColor, seatMask: 1f);
                    break;
                case Faction.Amalgam:
                    mesh.Fill(OrganicContour(isCommandCore, .72f), hullColor, seatMask: 1f);
                    mesh.Fill(OrganicContour(isCommandCore, isCommandCore ? .43f : .33f), PaletteToken.AmalgamNucleus);
                    break;
            }
            return mesh.Build($"{faction} {domain} {(isCommandCore ? "Core" : "Chassis")}");
        }

        private static Mesh BuildTurret(Faction faction)
        {
            var mesh = new PaletteMeshBuilder(onGround: true);
            var contour = faction switch
            {
                Faction.Atlas => new Vector2[]
                {
                    new(.09f, .68f), new(-.09f, .68f), new(-.09f, .23f), new(-.24f, .23f),
                    new(-.28f, .19f), new(-.28f, -.16f), new(-.21f, -.23f), new(.21f, -.23f),
                    new(.28f, -.16f), new(.28f, .19f), new(.24f, .23f), new(.09f, .23f)
                },
                Faction.Lattice => new Vector2[]
                {
                    new(0, .7f), new(-.25f, .07f), new(-.12f, -.25f), new(.12f, -.25f), new(.25f, .07f)
                },
                _ => OrganicContour(false, .42f)
            };
            mesh.Outlined(contour, .8f, PaletteToken.UnitInkOutline, PaletteToken.TurretHighlight);
            if (faction == Faction.Amalgam)
                mesh.Fill(OrganicContour(false, .19f), PaletteToken.AmalgamNucleus);
            return mesh.Build($"{faction} Turret");
        }
    }

    internal sealed class PaletteMeshBuilder
    {
        private readonly bool onGround;
        private bool closedHull;
        private readonly List<Vector3> vertices = new();
        private readonly List<Color32> colors = new();
        private readonly List<Vector2> uv = new();
        private readonly List<int> triangles = new();

        public PaletteMeshBuilder(bool onGround) => this.onGround = onGround;

        public static Vector2[] Scale(Vector2[] contour, float scale)
        {
            var result = new Vector2[contour.Length];
            for (int i = 0; i < result.Length; i++)
                result[i] = contour[i] * scale;
            return result;
        }

        public static Vector2[] Ellipse(Vector2 center, Vector2 radii, int count)
        {
            var contour = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                float angle = i * (2f * Mathf.PI / count);
                contour[i] = center + new Vector2(radii.x * Mathf.Cos(angle), radii.y * Mathf.Sin(angle));
            }
            return contour;
        }

        // UnitLayerPose aligns local -1 with the body's lower surface independently
        // of horizontal scale. Leave the ground open under land units and gates.
        public void AddHullSides(Vector2[] contour, PaletteToken hull, bool closeBottom = false)
        {
            var foot = Scale(contour, .84f);
            closedHull = closeBottom;
            if (closeBottom)
            {
                int center = vertices.Count;
                var ink = Palette.GetColor(PaletteToken.UnitInkOutline);
                AddVertex(Vector2.zero, ink, .35f, -1);
                foreach (var point in foot) AddVertex(point, ink, 0, -1);
                for (int i = 0; i < foot.Length; i++)
                    AddTriangle(center, center + 1 + (i + 1) % foot.Length, center + 1 + i);
            }
            Ring(foot, foot, PaletteToken.UnitInkOutline, outerY: -.6f, innerY: -1f);
            Ring(contour, foot, hull, outerY: -.14f, innerY: -.6f);
            Ring(contour, contour, PaletteToken.UnitInkOutline, innerY: -.14f);
        }

        public void Outlined(Vector2[] contour, float innerScale, PaletteToken border, PaletteToken fill, float seatMask = 0f)
        {
            var inside = Scale(contour, innerScale);
            Ring(contour, inside, border);
            Fill(inside, fill, seatMask, Vector2.zero);
        }

        public void Rect(float left, float bottom, float right, float top, PaletteToken token, float seatMask = 0f) =>
            Fill(new Vector2[] { new(right, top), new(left, top), new(left, bottom), new(right, bottom) }, token, seatMask);

        public void Fill(Vector2[] contour, PaletteToken token, float seatMask = 0f, Vector2? center = null, float y = 0)
        {
            int first = vertices.Count;
            var color = Palette.GetColor(token);
            Vector2 pivot = Vector2.zero;
            if (center.HasValue)
                pivot = center.Value;
            else
            {
                foreach (var point in contour)
                    pivot += point;
                pivot /= contour.Length;
            }
            AddVertex(pivot, color, seatMask, y);
            foreach (var point in contour)
                AddVertex(point, color, seatMask, y);
            for (int i = 0; i < contour.Length; i++)
                AddTriangle(first, first + 1 + i, first + 1 + (i + 1) % contour.Length);
        }

        public void Ring(Vector2[] outer, Vector2[] inner, PaletteToken token, float seatMask = 0f,
            float outerY = 0, float innerY = 0, bool fadeOuter = false)
        {
            int first = vertices.Count;
            var color = Palette.GetColor(token);
            var edge = color;
            if (fadeOuter) edge.a = 0;
            for (int i = 0; i < outer.Length; i++)
            {
                AddVertex(outer[i], edge, seatMask, outerY, outerY != innerY);
                AddVertex(inner[i], color, seatMask, innerY, outerY != innerY);
            }
            for (int i = 0; i < outer.Length; i++)
            {
                int current = first + i * 2;
                int next = first + ((i + 1) % outer.Length) * 2;
                if (outerY > innerY)
                {
                    AddTriangle(current, current + 1, next);
                    AddTriangle(current + 1, next + 1, next);
                }
                else
                {
                    AddTriangle(current, next, current + 1);
                    AddTriangle(current + 1, next, next + 1);
                }
            }
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            return mesh;
        }

        private void AddVertex(Vector2 point, Color32 color, float seatMask, float y = 0, bool side = false)
        {
            vertices.Add(onGround ? new Vector3(point.x, y, point.y) : new Vector3(point.x, point.y, 0));
            colors.Add(color);
            uv.Add(new Vector2(seatMask, side || closedHull ? -1 : 0));
        }

        private void AddTriangle(int a, int b, int c)
        {
            triangles.Add(a);
            triangles.Add(onGround ? c : b);
            triangles.Add(onGround ? b : c);
        }
    }
}

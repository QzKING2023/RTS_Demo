using System;
using RtsDemo.Core;
using UnityEngine;

namespace RtsDemo.Presentation
{
    public static class TacticalIconMeshLibrary
    {
        private const int ShapeCount = 7;
        private const int TierCount = 4;
        public const int MeshCount = 3 * ShapeCount * TierCount;
        public const float NominalHeight = 2f;

        public static int GetLocalIndex(TacticalIconShape shape, TechTier tier, Faction faction)
        {
            if ((int)shape >= ShapeCount)
                throw new ArgumentOutOfRangeException(nameof(shape));
            if (tier < TechTier.T1 || tier > TechTier.Experimental)
                throw new ArgumentOutOfRangeException(nameof(tier));
            if (faction > Faction.Amalgam) throw new ArgumentOutOfRangeException(nameof(faction));
            return ((int)faction * ShapeCount + (int)shape) * TierCount + (int)tier - (int)TechTier.T1;
        }

        public static void Fill(Mesh[] target, int offset)
        {
            foreach (Faction faction in Enum.GetValues(typeof(Faction)))
            for (int shape = 0; shape < ShapeCount; shape++)
            {
                for (int tier = (int)TechTier.T1; tier <= (int)TechTier.Experimental; tier++)
                {
                    var iconShape = (TacticalIconShape)shape;
                    var techTier = (TechTier)tier;
                    target[offset + GetLocalIndex(iconShape, techTier, faction)] = BuildMesh(iconShape, techTier, faction);
                }
            }
        }

        // Icons lie in XY, with +X screen-right and +Y screen-up after billboarding.
        public static Mesh BuildMesh(TacticalIconShape shape, TechTier tier, Faction faction)
        {
            var mesh = new PaletteMeshBuilder(onGround: false);
            const PaletteToken border = PaletteToken.TacticalIconBorder;
            const PaletteToken white = PaletteToken.AmalgamNucleus;
            var contour = GetOuterContour(shape, faction);
            if (shape != TacticalIconShape.SurfaceHull)
            {
                // A pair of ears leaves the central role glyph and its tier marks intact.
                foreach (int side in new[] { -1, 1 })
                {
                    var center = new Vector2(side * .85f, 0);
                    var ear = faction switch
                    {
                        Faction.Atlas => new Vector2[] { new(.14f, .25f), new(-.14f, .25f),
                            new(-.14f, -.25f), new(.14f, -.25f) },
                        Faction.Lattice => new Vector2[] { new(side * .29f, 0),
                            new(-side * .19f, side * .34f), new(-side * .19f, -side * .34f) },
                        _ => PaletteMeshBuilder.Ellipse(Vector2.zero, new Vector2(.22f, .24f), 16)
                    };
                    mesh.Fill(Array.ConvertAll(ear, p => p + center), border);
                    mesh.Fill(Array.ConvertAll(ear, p => p * .56f + center), white, seatMask: 1f);
                }
            }
            if (shape == TacticalIconShape.AaCrossbar)
            {
                var opening = PaletteMeshBuilder.Scale(contour, .8f);
                mesh.Ring(contour, opening, border);
                mesh.Ring(opening, PaletteMeshBuilder.Scale(contour, .68f), white, seatMask: 1f);
                mesh.Rect(-.62f, -.13f, .62f, .13f, border);
                mesh.Rect(-.55f, -.07f, .55f, .07f, white, seatMask: 1f);
            }
            else
            {
                mesh.Outlined(contour, .8f, border, white, seatMask: 1f);
            }

            if (shape == TacticalIconShape.CommandCoreStar)
            {
                mesh.Fill(new Vector2[]
                {
                    new(-.31f, .76f), new(-.37f, .98f), new(-.16f, .88f), new(0, 1f),
                    new(.16f, .88f), new(.37f, .98f), new(.31f, .76f)
                }, border, center: new Vector2(0, .81f));
                mesh.Rect(-.24f, .80f, .24f, .85f, white, seatMask: 1f);
            }
            else if (shape == TacticalIconShape.SubmergedKeel)
            {
                mesh.Rect(-.89f, .36f, .89f, .59f, border);
                mesh.Rect(-.81f, .43f, .81f, .52f, white, seatMask: 1f);
            }

            var marks = DescribeTier(tier);
            float halfWidth = marks.HasBar ? .86f : .11f + marks.PipCount * .12f;
            mesh.Rect(-halfWidth, -1f, halfWidth, -.75f, border);
            if (marks.HasBar)
            {
                mesh.Rect(-.79f, -.93f, .79f, -.82f, white);
            }
            else
            {
                for (int i = 0; i < marks.PipCount; i++)
                {
                    float x = (i - (marks.PipCount - 1) * .5f) * .23f;
                    mesh.Rect(x - .055f, -.93f, x + .055f, -.82f, white);
                }
            }

            if (marks.HasInnerRing)
            {
                var outer = PaletteMeshBuilder.Ellipse(Vector2.zero, new Vector2(.21f, .21f), 24);
                mesh.Ring(outer, PaletteMeshBuilder.Scale(outer, .72f), white);
            }
            return mesh.Build($"{faction} {shape} {tier}");
        }

        public static (int PipCount, bool HasBar, bool HasInnerRing) DescribeTier(TechTier tier) =>
            (TacticalIconClassifier.GetTierPipCount(tier), TacticalIconClassifier.HasExperimentalBar(tier),
                TacticalIconClassifier.HasExperimentalInnerRing(tier));

        public static Vector2[] GetOuterContour(TacticalIconShape shape, Faction faction) => shape switch
        {
            TacticalIconShape.CommandCoreStar => Star(),
            TacticalIconShape.AirChevron => new Vector2[]
            {
                new(0, .89f), new(-.9f, -.56f), new(-.48f, -.48f), new(0, -.25f),
                new(.48f, -.48f), new(.9f, -.56f)
            },
            TacticalIconShape.SubmergedKeel => new Vector2[] { new(.73f, .28f), new(-.73f, .28f), new(0, -.72f) },
            TacticalIconShape.SurfaceHull when faction == Faction.Lattice => new Vector2[]
            {
                new(1.1f, 0), new(.34f, .7f), new(0, .43f), new(-.34f, .7f),
                new(-1.1f, 0), new(-.34f, -.7f), new(0, -.43f), new(.34f, -.7f)
            },
            TacticalIconShape.SurfaceHull when faction == Faction.Amalgam => Lobes(),
            TacticalIconShape.SurfaceHull => new Vector2[]
            {
                new(.8f, .48f), new(.6f, .68f), new(-.6f, .68f), new(-.8f, .48f),
                new(-.8f, -.48f), new(-.6f, -.68f), new(.6f, -.68f), new(.8f, -.48f)
            },
            TacticalIconShape.ArtilleryDiamond => new Vector2[] { new(0, .72f), new(-.72f, 0), new(0, -.72f), new(.72f, 0) },
            TacticalIconShape.ReconCircle => PaletteMeshBuilder.Ellipse(Vector2.zero, new Vector2(.71f, .71f), 48),
            TacticalIconShape.AaCrossbar => new Vector2[]
            {
                new(.84f, .48f), new(-.84f, .48f), new(-.84f, -.48f), new(.84f, -.48f)
            },
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };

        private static Vector2[] Lobes()
        {
            var points = PaletteMeshBuilder.Ellipse(Vector2.zero, new Vector2(.77f, .57f), 48);
            for (int i = 0; i < points.Length; ++i)
                points[i] *= 1 + .23f * Mathf.Cos(8 * Mathf.PI * i / points.Length);
            return points;
        }

        private static Vector2[] Star()
        {
            var contour = new Vector2[10];
            for (int i = 0; i < contour.Length; i++)
            {
                float angle = Mathf.PI * (.5f + i * .2f);
                float radius = i % 2 == 0 ? .76f : .36f;
                contour[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            return contour;
        }
    }
}

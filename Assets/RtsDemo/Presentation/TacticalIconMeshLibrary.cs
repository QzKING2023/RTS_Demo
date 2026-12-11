using System;
using RtsDemo.Core;
using UnityEngine;

namespace RtsDemo.Presentation
{
    public static class TacticalIconMeshLibrary
    {
        private const int ShapeCount = 7;
        private const int TierCount = 4;
        public const int MeshCount = ShapeCount * TierCount;
        public const float NominalHeight = 2f;

        public static int GetLocalIndex(TacticalIconShape shape, TechTier tier)
        {
            if ((int)shape >= ShapeCount)
                throw new ArgumentOutOfRangeException(nameof(shape));
            if (tier < TechTier.T1 || tier > TechTier.Experimental)
                throw new ArgumentOutOfRangeException(nameof(tier));
            return (int)shape * TierCount + (int)tier - (int)TechTier.T1;
        }

        public static void Fill(Mesh[] target, int offset)
        {
            for (int shape = 0; shape < ShapeCount; shape++)
            {
                for (int tier = (int)TechTier.T1; tier <= (int)TechTier.Experimental; tier++)
                {
                    var iconShape = (TacticalIconShape)shape;
                    var techTier = (TechTier)tier;
                    target[offset + GetLocalIndex(iconShape, techTier)] = BuildMesh(iconShape, techTier);
                }
            }
        }

        // Icons lie in XY, with +X screen-right and +Y screen-up after billboarding.
        public static Mesh BuildMesh(TacticalIconShape shape, TechTier tier)
        {
            var mesh = new PaletteMeshBuilder(onGround: false);
            const PaletteToken border = PaletteToken.TacticalIconBorder;
            const PaletteToken white = PaletteToken.AmalgamNucleus;
            var contour = GetOuterContour(shape);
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
            return mesh.Build($"{shape} {tier}");
        }

        public static (int PipCount, bool HasBar, bool HasInnerRing) DescribeTier(TechTier tier) =>
            (TacticalIconClassifier.GetTierPipCount(tier), TacticalIconClassifier.HasExperimentalBar(tier),
                TacticalIconClassifier.HasExperimentalInnerRing(tier));

        public static Vector2[] GetOuterContour(TacticalIconShape shape) => shape switch
        {
            TacticalIconShape.CommandCoreStar => Star(),
            TacticalIconShape.AirChevron => new Vector2[]
            {
                new(0, .89f), new(-.9f, -.56f), new(-.48f, -.48f), new(0, -.25f),
                new(.48f, -.48f), new(.9f, -.56f)
            },
            TacticalIconShape.SubmergedKeel => new Vector2[] { new(.73f, .28f), new(-.73f, .28f), new(0, -.72f) },
            TacticalIconShape.SurfaceHull => new Vector2[]
            {
                new(.57f, .68f), new(-.57f, .68f), new(-.82f, 0), new(-.57f, -.68f),
                new(.57f, -.68f), new(.82f, 0)
            },
            TacticalIconShape.ArtilleryDiamond => new Vector2[] { new(0, .72f), new(-.72f, 0), new(0, -.72f), new(.72f, 0) },
            TacticalIconShape.ReconCircle => PaletteMeshBuilder.Ellipse(Vector2.zero, new Vector2(.71f, .71f), 48),
            TacticalIconShape.AaCrossbar => new Vector2[]
            {
                new(.84f, .48f), new(-.84f, .48f), new(-.84f, -.48f), new(.84f, -.48f)
            },
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };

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

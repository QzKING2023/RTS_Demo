using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Rendering;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class FactionSilhouetteDecouplingTests
    {
        [TestCase(Faction.Atlas, 101)]
        [TestCase(Faction.Lattice, 201)]
        [TestCase(Faction.Amalgam, 301)]
        public void AllSeatsShareFactionMeshesAndOnlyChangeSeatColor(Faction faction, int unitId)
        {
            using var fixture = new UnitVisualTestWorld();
            var manager = fixture.Manager;
            var roots = Enumerable.Range(0, 8).Select(seat => fixture.Spawn((ushort)unitId, (byte)seat, default, 0)).ToArray();
            fixture.Update();

            var baseline = manager.GetComponentData<UnitLayerLinks>(roots[0]);
            var silhouette = UnitMeshLibrary.GetFactionSilhouetteContour(faction, true);
            var distinctColors = new System.Collections.Generic.HashSet<float4>();
            for (byte seatIndex = 0; seatIndex < 8; seatIndex++)
            {
                var unit = roots[seatIndex];
                var identity = manager.GetComponentData<UnitIdentity>(unit);
                var seat = manager.GetComponentData<UnitSeatTeam>(unit);
                var layers = manager.GetComponentData<UnitLayerLinks>(unit);
                Assert.That(identity.Faction, Is.EqualTo(faction));
                Assert.That(seat.SeatIndex, Is.EqualTo(seatIndex));
                Assert.That(seat.TeamIndex, Is.EqualTo(seatIndex < 4 ? 0 : 1));
                Assert.That(UnitMeshLibrary.GetFactionSilhouetteContour(identity.Faction, identity.IsCommandCore),
                    Is.EqualTo(silhouette));
                SameMesh(manager, layers.ShadowEntity, baseline.ShadowEntity);
                SameMesh(manager, layers.ChassisEntity, baseline.ChassisEntity);
                SameMesh(manager, layers.TurretEntity, baseline.TurretEntity);
                SameMesh(manager, layers.IconEntity, baseline.IconEntity);

                var palette = Palette.GetColor(Palette.ForSeat(seatIndex));
                var expected = new float4(palette.r, palette.g, palette.b, palette.a) / 255f;
                foreach (var layer in new[] { layers.ShadowEntity, layers.ChassisEntity, layers.TurretEntity, layers.IconEntity })
                    Assert.That(manager.GetComponentData<UnitSeatColor>(layer).Value, Is.EqualTo(expected));
                distinctColors.Add(expected);
            }
            Assert.That(distinctColors.Count, Is.EqualTo(8));

            var originalMesh = manager.GetComponentData<MaterialMeshInfo>(baseline.ChassisEntity);
            manager.SetComponentData(roots[0], new UnitSeatTeam { SeatIndex = 7, TeamIndex = 1 });
            fixture.Update();
            Assert.That(manager.GetComponentData<UnitSeatColor>(baseline.ChassisEntity).Value,
                Is.EqualTo(UnitSeatColor.FromSeat(7).Value));
            Assert.That(manager.GetComponentData<MaterialMeshInfo>(baseline.ChassisEntity), Is.EqualTo(originalMesh));
        }

        [Test]
        public void AtlasEdgesAreRectilinearWithFortyFiveDegreeChamfers()
        {
            var normal = UnitMeshLibrary.GetFactionSilhouetteContour(Faction.Atlas, false);
            var core = UnitMeshLibrary.GetFactionSilhouetteContour(Faction.Atlas, true);
            foreach (var contour in new[] { normal, core })
            {
                var edgeHeadings = Enumerable.Range(0, contour.Length).Select(i =>
                {
                    Vector2 edge = contour[(i + 1) % contour.Length] - contour[i];
                    return Mathf.Atan2(edge.y, edge.x) * Mathf.Rad2Deg / 45f;
                }).ToArray();
                Assert.That(edgeHeadings.All(angle => Mathf.Abs(angle - Mathf.Round(angle)) < .001f), Is.True);
                Assert.That(edgeHeadings.Any(angle => Mathf.Abs(Mathf.RoundToInt(angle) % 2) == 1), Is.True);
                Assert.That(edgeHeadings.Any(angle => Mathf.RoundToInt(angle) % 2 == 0), Is.True);
                Assert.That(CornerAngles(contour).Any(angle => Mathf.Abs(angle - 135f) < .01f), Is.True);
            }
            Assert.That(CornerAngles(core).Any(angle => Mathf.Abs(angle - 90f) < .01f), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LatticeContoursIncludeAcuteTipsAndSweepTowardTheirForwardPoint(bool core)
        {
            var contour = UnitMeshLibrary.GetFactionSilhouetteContour(Faction.Lattice, core);
            var angles = CornerAngles(contour);
            Assert.That(angles.Count(angle => angle < 70f), Is.GreaterThanOrEqualTo(2));
            Assert.That(contour[0].y, Is.EqualTo(contour.Max(point => point.y)));
            Assert.That(contour[0].x, Is.Zero);
            Assert.That(contour[1].x, Is.LessThan(0));
            Assert.That(contour[contour.Length - 1].x, Is.GreaterThan(0));
            Assert.That(contour.Any(point => point.y < 0), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AmalgamContoursHaveSmoothTurnsAndMultipleLobes(bool core)
        {
            var contour = UnitMeshLibrary.GetFactionSilhouetteContour(Faction.Amalgam, core);
            Assert.That(contour.Length, Is.GreaterThanOrEqualTo(32));
            Assert.That(CornerAngles(contour).All(angle => angle > 135f), Is.True);
            int peaks = 0;
            for (int i = 0; i < contour.Length; i++)
            {
                Vector2 point = contour[i];
                // Undo width scaling before counting radial maxima in the sampled organic curve.
                float RadiusSquared(Vector2 sample) => new Vector2(sample.x / (core ? 1.02f : .82f), sample.y).sqrMagnitude;
                if (RadiusSquared(point) > RadiusSquared(contour[(i + contour.Length - 1) % contour.Length]) &&
                    RadiusSquared(point) > RadiusSquared(contour[(i + 1) % contour.Length]))
                    peaks++;
            }
            Assert.That(peaks, Is.EqualTo(core ? 5 : 3));
        }

        private static float[] CornerAngles(Vector2[] contour) =>
            Enumerable.Range(0, contour.Length).Select(i => Vector2.Angle(
                contour[(i + contour.Length - 1) % contour.Length] - contour[i],
                contour[(i + 1) % contour.Length] - contour[i])).ToArray();

        private static void SameMesh(EntityManager manager, Entity layer, Entity baseline)
        {
            var info = manager.GetComponentData<MaterialMeshInfo>(layer);
            Assert.That(info, Is.EqualTo(manager.GetComponentData<MaterialMeshInfo>(baseline)));
            Assert.That(manager.GetSharedComponent<RenderMeshArray>(layer).GetMesh(info),
                Is.SameAs(manager.GetSharedComponent<RenderMeshArray>(baseline).GetMesh(info)));
        }
    }
}

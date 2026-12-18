using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Study = RtsDemo.Presentation.AtlasMobileStudyAppearance;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasMobileArtTests
    {
        private static readonly ushort[] Batch = { 102, 115, 116, 118, 125, 126, 127, 168, 169 };

        [Test]
        public void StableIdsStayInTheStudyFolderEvenWhenTheCatalogAlreadyUsesAnId()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            CollectionAssert.AreEquivalent(new ushort[] { 102, 115, 116, 118 },
                catalog.Definitions.Select(d => d.UnitId).Where(id => Batch.Contains(id)));
            Assert.That(UnitAppearance.LoadDefaults().Any(m => Batch.Contains(m.UnitId)), Is.False);
            CollectionAssert.AreEquivalent(Batch, UnitAppearance.LoadStudies().OfType<Study>().Select(m => m.UnitId));
            foreach (var id in Batch)
            {
                Assert.That(Resources.Load<GameObject>("UnitAppearances/" + id), Is.Null);
                var prefab = Resources.Load<GameObject>("UnitArtStudies/" + id);
                Assert.That(prefab.GetComponent<Study>().UnitId, Is.EqualTo(id));
            }
        }

        [TestCase(102, 2, .85f, 4, 5, 1)]
        [TestCase(115, 2, .90f, 9, 7, 1)]
        [TestCase(116, 2, .75f, 6, 6, 2)]
        [TestCase(118, 3, 1.45f, 16, 9, 1)]
        [TestCase(125, 3, 1.15f, 5, 6, 2)]
        [TestCase(126, 3, 1.25f, 13, 9, 1)]
        [TestCase(127, 3, 1.00f, 7, 12, 8)]
        [TestCase(168, 2, .78f, 7, 6, 1)]
        [TestCase(169, 3, .96f, 12, 7, 2)]
        public void ThreeDetailsPreserveContactSocketsTintAndReversibleMotion(int id, int tier, float radius,
            int parts, int sockets, int tools)
        {
            var model = Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/" + id).GetComponent<Study>());
            try
            {
                Assert.That(model.StudyRadius, Is.EqualTo(radius).Within(.00001f));
                Assert.That(model.Tier, Is.EqualTo(tier));
                Assert.That(model.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(model.Details.Length, Is.EqualTo(parts));
                Assert.That(model.MovingParts.Length, Is.EqualTo(parts));
                Assert.That(model.SeatRegions.Length, Is.EqualTo(parts));
                Assert.That(model.GetComponentsInChildren<Transform>().Length, Is.EqualTo(1 + parts + sockets));
                Assert.That(model.Ground.position.y, Is.EqualTo(-1).Within(.0001f));
                Assert.That(model.Points.Length, Is.EqualTo(tools));
                Assert.That(model.Points[0], Is.SameAs(model.EffectOrigin));
                Assert.That(model.Soles.Length, Is.EqualTo(id == 118 ? 2 : 0));
                Assert.That(model.Draft, Is.EqualTo(id is 168 or 169 ? .364f : 0).Within(.0001f));
                var mat = model.SeatRegions.Select(r => r.sharedMaterial).Distinct().Single();
                Assert.That(mat.shader.name, Is.EqualTo("RtsDemo/Linebacker"));
                var ao = mat.GetTexture("_Occlusion");
                Assert.That(ao.width == 2048 && ao.height == 2048 && mat.GetTexture("_Paints").width == 16);
                var block = new MaterialPropertyBlock();
                for (byte seat = 0; seat < 9; seat++)
                {
                    Vector4 tint = UnitSeatColor.FromSeat((byte)(seat % 8), seat == 8).Value;
                    model.SetColors(tint, new Vector4(1, 0, 0, 0));
                    foreach (var region in model.SeatRegions)
                    {
                        region.GetPropertyBlock(block);
                        Assert.That(block.GetVector("_SeatColor"), Is.EqualTo(tint));
                    }
                }

                Matrix4x4[] Matrices() => model.MovingParts.Select(t => t.localToWorldMatrix).ToArray();
                var rest = Matrices();
                var points = model.Points.Select(p => p.position).ToArray();
                model.Preview(.25f, UnitDetail.Lod0);
                var moving = Matrices();
                CollectionAssert.AreNotEqual(rest, moving);
                long prior = long.MaxValue;
                foreach (var level in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                {
                    model.Preview(.25f, level);
                    CollectionAssert.AreEqual(moving, Matrices());
                    Assert.That(model.Detail, Is.EqualTo(level));
                    long total = CheckMeshes(model, true);
                    Assert.That(total, Is.LessThan(prior));
                    prior = total;
                    foreach (float phase in new[] { .5f, .75f, .125f, .9f })
                    {
                        model.Preview(phase, level);
                        Assert.That(CheckMeshes(model, false), Is.EqualTo(total));
                        if (phase == .5f && model.Waterline)
                            for (int i = 0; i < points.Length; i++)
                                Assert.That(model.Points[i].position.y, Is.GreaterThan(points[i].y + .3f));
                        foreach (var sole in model.Soles)
                            Assert.That(sole.position.y, Is.EqualTo(-1).Within(.0001f));
                    }
                    model.Preview(.25f, level, 0);
                    CollectionAssert.AreEqual(rest, Matrices());
                    model.Preview(0, level);
                    CollectionAssert.AreEqual(rest, Matrices());
                }
                Assert.Throws<ArgumentOutOfRangeException>(() => model.Preview(0, UnitDetail.Symbol));
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        private static long CheckMeshes(Study model, bool checkImport)
        {
            bool stripe = false;
            float min = float.MaxValue;
            long count = 0;
            foreach (var part in model.Details)
            {
                var mesh = part.Filter.sharedMesh;
                var matrix = part.Filter.transform.localToWorldMatrix;
                var vertices = mesh.vertices;
                if (checkImport)
                {
                    Assert.That(mesh.isReadable && mesh.subMeshCount == 1);
                    Assert.That(mesh.uv.Length == vertices.Length && mesh.uv2.Length == vertices.Length);
                    Assert.That(mesh.normals.Length == vertices.Length && mesh.normals.All(n => n.sqrMagnitude > .96f));
                    stripe |= mesh.uv2.Any(p => Mathf.FloorToInt(p.x * 16) == 7);
                    foreach (var point in model.Points.Where(p => (p.name.StartsWith("Pulse", StringComparison.Ordinal)
                        || p.name.StartsWith("Rocket", StringComparison.Ordinal)) && p.parent == part.Filter.transform))
                    {
                        var axis = point.localPosition.normalized;
                        Assert.That(vertices.Max(v => Vector3.Dot(axis, v)), Is.EqualTo(point.localPosition.magnitude).Within(.013f));
                    }
                }
                count += mesh.GetIndexCount(0) / 3;
                foreach (var v in vertices)
                {
                    var p = matrix.MultiplyPoint3x4(v);
                    if (!model.VisualBounds.Contains(p)) Assert.Fail($"Out of bounds {mesh.name} {p:F4}");
                    min = Mathf.Min(min, p.y);
                }
            }
            if (checkImport) Assert.That(stripe);
            Assert.That(min, Is.EqualTo(-1).Within(.0001f));
            return count;
        }

        [TestCase(115, 2, .348f, 28f)]
        [TestCase(126, 4, .405f, 34f)]
        public void OutriggersExtendAndTouchBeforeTheMountCanLift(int id, int count, float reach, float degrees)
        {
            var model = Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/" + id).GetComponent<Study>());
            try
            {
                var pads = model.GetComponentsInChildren<Transform>().Where(t => t.name.StartsWith("Shoe", StringComparison.Ordinal)).ToArray();
                Assert.That(pads.Length, Is.EqualTo(count));
                var barrel = model.MovingParts.Single(p => p.name == "Spine");
                var cradle = barrel.parent;
                var rest = barrel.localPosition;
                var initial = pads.Select(p => p.position).ToArray();
                var baseline = model.Ground.position.y;
                foreach (var level in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                {
                    foreach (float amplitude in new[] { 1f, .25f })
                    for (int i = 0; i <= 200; i++)
                    {
                        model.Preview(i / 200f, level, amplitude);
                        var elapsed = Mathf.Min(i, 200-i);
                        for (int n = 0; n < pads.Length; n++)
                        {
                            var at = pads[n].position;
                            var span = Mathf.Abs(at.x) - Mathf.Abs(initial[n].x);
                            Assert.That(at.z, Is.EqualTo(initial[n].z).Within(.0001f));
                            Assert.That(span, Is.InRange(-.0001f, reach+.0001f));
                            if (elapsed >= 27) Assert.That(span, Is.EqualTo(reach).Within(.0001f));
                            if (elapsed <= 27) Assert.That(at.y, Is.EqualTo(baseline+.239f).Within(.0001f));
                            if (elapsed >= 50) Assert.That(at.y, Is.EqualTo(baseline).Within(.0001f));
                            Assert.That(at.y, Is.GreaterThanOrEqualTo(baseline-.0001f));
                        }
                        float pitch = Quaternion.Angle(Quaternion.identity, cradle.localRotation);
                        if (elapsed <= 50) Assert.That(pitch, Is.LessThan(.001f));
                        if (elapsed >= 88) Assert.That(pitch, Is.EqualTo(degrees*amplitude).Within(.002f));
                        if (elapsed <= 90) Assert.That((barrel.localPosition-rest).magnitude, Is.LessThan(.0001f));
                        if (elapsed == 100)
                        {
                            var delta = barrel.localPosition-rest;
                            Assert.That(delta.y, Is.LessThan(0));
                            Assert.That(delta.z, Is.LessThan(0));
                            var axis = model.Points.Single().localPosition.normalized;
                            Assert.That(Vector3.Dot(axis, delta.normalized), Is.LessThan(-.9999f));
                        }
                    }
                    model.Preview(.5f, level, 0);
                    for(int i=0;i<pads.Length;i++)
                        Assert.That((pads[i].position-initial[i]).magnitude,Is.LessThan(.0001f));
                }
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        [Test]
        public void ShoeContactsFollowTheirMarkersOnARotatedVehicleAndStowWithThePads()
        {
            var model = Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/126").GetComponent<Study>());
            var tread = new Mesh();
            try
            {
                var plane = new Vector3(7, 2.5f, -3);
                var contact = model.CreateContact(tread, model.SeatRegions.First().sharedMaterial);
                model.Place(contact, plane, 204, false);
                Assert.That(contact.childCount, Is.EqualTo(4));
                foreach (float phase in new[] { 0, .135f, .25f, .5f, .75f, 1 })
                {
                    model.Preview(phase, UnitDetail.Lod0);
                    foreach (Transform patch in contact)
                    {
                        bool grounded = phase >= .25f && phase <= .75f;
                        Assert.That(patch.gameObject.activeSelf, Is.EqualTo(grounded));
                        if (!grounded) continue;
                        var shoe = model.GetComponentsInChildren<Transform>().Single(p => patch.name == "Contact " + p.name);
                        Assert.That(patch.position.y, Is.EqualTo(plane.y+.025f).Within(.0001f));
                        Assert.That(shoe.position.y, Is.EqualTo(plane.y).Within(.0001f));
                        Assert.That(patch.position.x, Is.EqualTo(shoe.position.x).Within(.0001f));
                        Assert.That(patch.position.z, Is.EqualTo(shoe.position.z).Within(.0001f));
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(model.gameObject);
                Object.DestroyImmediate(tread);
            }
        }

        [Test]
        public void TwinFlakBarrelsShareElevationAndRecoilIndependently()
        {
            var model = Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/116").GetComponent<Study>());
            try
            {
                var left = model.Points.Single(p => p.parent.name == "TubeL");
                var right = model.Points.Single(p => p.parent.name == "TubeR");
                var cradle = left.parent.parent;
                Assert.That(cradle.name, Is.EqualTo("Flak"));
                Assert.That(right.parent.parent, Is.SameAs(cradle));
                Assert.That(left.name, Is.EqualTo("Pulse"));
                Assert.That(right.name, Is.EqualTo("Pulse"));
                Assert.That(left.localPosition, Is.EqualTo(right.localPosition));
                var a = left.parent.localPosition;
                var b = right.parent.localPosition;
                Assert.That(Mathf.Abs(a.x - b.x), Is.EqualTo(.28f).Within(.0001f));
                var rearward = -.069f * left.localPosition.normalized;
                foreach (var level in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                foreach (var t in new[] { .25f, .5f, .75f, 0f })
                {
                    model.Preview(t, level);
                    var expectedLeft = t == .25f ? rearward : Vector3.zero;
                    var expectedRight = t == .75f ? rearward : Vector3.zero;
                    Assert.That((left.parent.localPosition - a - expectedLeft).magnitude, Is.LessThan(.0001f));
                    Assert.That((right.parent.localPosition - b - expectedRight).magnitude, Is.LessThan(.0001f));
                    var angle = t == .5f ? 26f : t == 0f ? 0f : 13f;
                    Assert.That(Quaternion.Angle(Quaternion.identity, cradle.localRotation), Is.EqualTo(angle).Within(.002f));
                }
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        [Test]
        public void MobileAirDefenceKeepsFourGunPointsAndFourPodPointsOnSeparatePivots()
        {
            var model = Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/127").GetComponent<Study>());
            try
            {
                model.Preview(.5f, UnitDetail.Lod0);
                foreach (var side in new[] { "L", "R" })
                foreach (var mount in new[] { "Pair", "Pod" })
                {
                    var part = model.MovingParts.Single(t => t.name == mount + side);
                    var names = model.Points.Where(p => p.parent == part).Select(p => p.name).ToArray();
                    bool isPod = mount == "Pod";
                    CollectionAssert.AreEquivalent(isPod ? new[] { "RocketHigh", "RocketLow" }
                                                        : new[] { "PulseHigh", "PulseLow" }, names);
                    Assert.That(Quaternion.Angle(Quaternion.identity, part.localRotation),
                        Is.EqualTo(isPod ? 15f : 26f).Within(.002f));
                }
                Assert.That(model.EffectOrigin.name, Does.StartWith("Pulse"));
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        [Test]
        public void WalkerHasOneOffCentreShotAndAnIndependentHand()
        {
            var model = Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/118").GetComponent<Study>());
            try
            {
                var barrel = model.Points.Single().parent;
                var hand = model.MovingParts.Single(t => t.name == "Hand");
                Assert.That(barrel.name, Is.EqualTo("Beam"));
                Assert.That(barrel.parent.name, Is.EqualTo("ForeL"));
                Assert.That(hand.parent.name, Is.EqualTo("ForeR"));
                Assert.That(hand.position.x * barrel.position.x, Is.LessThan(0));
                Assert.That(model.Points.Single().localPosition.z, Is.GreaterThan(2.3f));
                Assert.That(barrel.position.x, Is.GreaterThan(.96f));
                foreach (var side in new[] { "L", "R" })
                {
                    var knee = model.MovingParts.Single(p => p.name == "Shin" + side);
                    var ankle = model.MovingParts.Single(p => p.name == "Boot" + side);
                    Assert.That(knee.position.z, Is.GreaterThan(ankle.position.z + .33f));
                }
                var start = barrel.localPosition;
                model.Preview(.44f, UnitDetail.Lod1);
                Assert.That(barrel.localPosition, Is.EqualTo(start));
                model.Preview(.5f, UnitDetail.Lod2);
                Assert.That(barrel.localPosition.z, Is.EqualTo(start.z-.096f).Within(.0001f));
                Assert.That(Quaternion.Angle(Quaternion.identity, hand.localRotation), Is.EqualTo(17).Within(.002f));
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        [Test]
        public void TheTwoSlidesAlternateAndStayIndependentOfTheParentTurn()
        {
            var model = Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/125").GetComponent<Study>());
            try
            {
                var west = model.MovingParts.Single(p => p.name == "West");
                var east = model.MovingParts.Single(p => p.name == "East");
                var a = west.localPosition;
                var b = east.localPosition;
                model.Preview(.25f, UnitDetail.Lod0);
                Assert.That(west.localPosition.z, Is.EqualTo(a.z - .084f).Within(.0001f));
                Assert.That(east.localPosition, Is.EqualTo(b));
                model.Preview(.75f, UnitDetail.Lod2);
                Assert.That(west.localPosition, Is.EqualTo(a));
                Assert.That(east.localPosition.z, Is.EqualTo(b.z - .084f).Within(.0001f));
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        [Test]
        public void ColumnCanSwitchBetweenTheMechWaterAndAnOlderVehicle()
        {
            using var preview = new UnitArtPreview();
            var old = RenderTexture.active;
            var target = RenderTexture.GetTemporary(512, 384, 24);
            var pixels = new Texture2D(512, 384, TextureFormat.RGB24, false);
            try
            {
                Color32[] Render(ushort id, ushort other, bool sea = false, int tick = 0, byte seat = 0)
                {
                    preview.RenderMobile(id, other, target, tick, seat, false, sea, UnitDetail.Lod0);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 512, 384), 0, 0);
                    var rgb = pixels.GetPixels32();
                    Assert.That(rgb.Any(p => p.r > 248 && p.g < 6 && p.b > 248), Is.False, "Error shader");
                    return rgb;
                }
                var original = Render(118, 125);
                CollectionAssert.AreNotEqual(original, Render(118, 125, false, 45, 4));
                CollectionAssert.AreNotEqual(Render(168, 169), Render(168, 169, true));
                Render(169, 168, true, 45);
                preview.Render(111, target, 0, 0, false);
                CollectionAssert.AreEqual(original, Render(118, 125));
            }
            finally
            {
                RenderTexture.active = old;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
            }
        }
    }
}

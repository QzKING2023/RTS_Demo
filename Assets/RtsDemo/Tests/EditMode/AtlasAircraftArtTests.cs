using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Aircraft = RtsDemo.Presentation.AtlasAircraftStudyAppearance;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasAircraftArtTests
    {
        private static Aircraft Spawn(int id) =>
            Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/" + id).GetComponent<Aircraft>());

        [Test]
        public void AllSixteenRemainIsolatedIncludingTheExistingPicketAndOspreyIds()
        {
            ushort[] batch = { 105, 121, 128, 129, 130, 131, 132, 133, 134, 135, 136, 137, 138, 139, 140, 141 };
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            CollectionAssert.AreEquivalent(new ushort[] { 105, 121 }, catalog.Definitions
                .Select(d => d.UnitId).Where(id => batch.Contains(id)));
            CollectionAssert.AreEquivalent(batch, UnitAppearance.LoadStudies().OfType<Aircraft>().Select(a => a.UnitId));
            Assert.That(UnitAppearance.LoadDefaults().Any(a => batch.Contains(a.UnitId)), Is.False);
            foreach (var id in batch)
            {
                Assert.That(Resources.Load<GameObject>("UnitAppearances/" + id), Is.Null);
                Assert.That(Resources.Load<GameObject>("UnitArtStudies/" + id).GetComponent<Aircraft>().UnitId,
                    Is.EqualTo(id));
            }
        }

        [TestCase(105, 1, .55f, .6f, false, 4, 7, 1, 0)]
        [TestCase(128, 1, .75f, .8f, false, 4, 7, 0, 1)]
        [TestCase(129, 1, .90f, 1.1f, false, 7, 12, 0, 0)]
        [TestCase(130, 1, .45f, .5f, false, 4, 7, 0, 0)]
        [TestCase(131, 2, .75f, .8f, true, 4, 8, 1, 0)]
        [TestCase(132, 2, 1f, 1f, true, 5, 9, 0, 2)]
        [TestCase(133, 2, 1.25f, 1.4f, false, 19, 20, 2, 0)]
        [TestCase(134, 2, .7f, .7f, true, 6, 8, 0, 0)]
        [TestCase(135, 2, .95f, 1.1f, false, 6, 11, 1, 0)]
        [TestCase(136, 2, .95f, .9f, false, 6, 13, 0, 1)]
        [TestCase(137, 3, .95f, 1f, true, 5, 9, 2, 0)]
        [TestCase(138, 3, 1.35f, 1.3f, true, 6, 10, 0, 1)]
        [TestCase(139, 3, 1.65f, 1.8f, false, 30, 28, 2, 0)]
        [TestCase(121, 3, .90f, .9f, true, 6, 9, 0, 0)]
        [TestCase(140, 3, 1.2f, 1.4f, false, 11, 27, 2, 0)]
        [TestCase(141, 3, 1.2f, 1.1f, false, 6, 13, 0, 1)]
        public void ImportPreservesDimensionsRigDetailsTintAndAbsolutePoses(int id, int tier, float radius,
            float height, bool high, int parts, int sockets, int muzzles, int releases)
        {
            var a = Spawn(id);
            try
            {
                Assert.That(a.Tier, Is.EqualTo(tier));
                Assert.That(a.StudyRadius, Is.EqualTo(radius).Within(.00001f));
                Assert.That(a.DesignHeight, Is.EqualTo(height).Within(.00001f));
                Assert.That(a.High, Is.EqualTo(high));
                Assert.That(a.Revision, Is.EqualTo(id switch
                {
                    128 or 132 or 138 => 1,
                    131 or 137 => 3,
                    129 or 133 or 139 => 4,
                    _ => 2
                }));
                Assert.That(a.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(a.transform.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(a.Details.Length, Is.EqualTo(parts));
                Assert.That(a.MovingParts.Length, Is.EqualTo(parts));
                Assert.That(a.SeatRegions.Length, Is.EqualTo(parts));
                Assert.That(a.GetComponentsInChildren<Transform>().Length, Is.EqualTo(1 + parts + sockets));
                Assert.That(a.Center.parent.name, Is.EqualTo("Hull"));
                Assert.That(a.Keel.position.y, Is.EqualTo(-1f).Within(.0001f));
                Assert.That(a.Wreck.parent, Is.SameAs(a.Center.parent));
                Assert.That(a.Muzzles.Length, Is.EqualTo(muzzles));
                Assert.That(a.Releases.Length, Is.EqualTo(releases));
                if (muzzles + releases == 0)
                    Assert.That(a.EffectOrigin == null, Is.True, "No weapon socket on an unarmed aircraft");
                else Assert.That(a.EffectOrigin, Is.SameAs(a.Muzzles.Concat(a.Releases).First()));
                Assert.That(a.Sight != null, Is.EqualTo(id is 121 or 130 or 134));
                Assert.That(a.Radar != null, Is.EqualTo(id is 121 or 134));
                Assert.That(a.Indicator != null, Is.EqualTo(id is 121 or 134 or 139));
                var material = a.SeatRegions.Select(r => r.sharedMaterial).Distinct().Single();
                Assert.That(material.shader.name, Is.EqualTo("RtsDemo/Linebacker"));
                var tex = material.GetTexture("_Occlusion");
                Assert.That(tex.width == 2048 && tex.height == 2048 && material.GetTexture("_Paints").width == 16);
                var block = new MaterialPropertyBlock();
                for (byte seat = 0; seat < 9; seat++)
                {
                    Vector4 tint = UnitSeatColor.FromSeat((byte)(seat % 8), seat == 8).Value;
                    a.SetColors(tint, new Vector4(1, 0, 0, 0));
                    foreach (var region in a.SeatRegions)
                    {
                        region.GetPropertyBlock(block);
                        Assert.That(block.GetVector("_SeatColor"), Is.EqualTo(tint));
                    }
                }
                var shadow = a.BuildShadow();
                try
                {
                    Assert.That(shadow.GetIndexCount(0), Is.GreaterThan(0));
                    Assert.That(shadow.colors32.Any(c => c.a > 0 && c.a < 80));
                    Assert.That(shadow.vertices.All(p => p.y == 0));
                }
                finally { Object.DestroyImmediate(shadow); }
                Matrix4x4[] Matrices() => a.MovingParts.Select(t => t.localToWorldMatrix).ToArray();
                var rest = Matrices();
                a.Preview(.25f, UnitDetail.Lod0);
                var moved = Matrices();
                CollectionAssert.AreNotEqual(rest, moved);
                long prior = long.MaxValue;
                foreach (var level in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                {
                    a.Preview(.25f, level);
                    CollectionAssert.AreEqual(moved, Matrices());
                    a.Preview(0, level);
                    bool stripe = false;
                    float min = float.MaxValue;
                    long count = 0;
                    foreach (var part in a.Details)
                    {
                        var mesh = part.Filter.sharedMesh;
                        var vertices = mesh.vertices;
                        Assert.That(mesh.isReadable && mesh.subMeshCount == 1);
                        Assert.That(mesh.uv.Length == vertices.Length && mesh.uv2.Length == vertices.Length);
                        Assert.That(mesh.normals.Length == vertices.Length && mesh.normals.All(n => n.sqrMagnitude > .96f));
                        stripe |= mesh.uv2.Any(p => Mathf.FloorToInt(p.x * 16) == 7);
                        min = Mathf.Min(min, part.Filter.transform.position.y + mesh.bounds.min.y);
                        count += mesh.GetIndexCount(0) / 3;
                        foreach (var muzzle in a.Muzzles.Where(p => p.parent == part.Filter.transform))
                        {
                            var axis = muzzle.localPosition.normalized;
                            Assert.That(vertices.Max(v => Vector3.Dot(axis, v)),
                                Is.EqualTo(muzzle.localPosition.magnitude).Within(.013f));
                            Assert.That(axis.z, Is.GreaterThan(.98f));
                        }
                    }
                    Assert.That(stripe);
                    Assert.That(min, Is.EqualTo(-1).Within(.002f));
                    Assert.That(count, Is.InRange(1L, prior - 1));
                    prior = count;
                    foreach (float t in new[] { .056f, .106f, .11f, .20f, .265f, .425f, .5f, .75f, .875f })
                    {
                        a.Preview(t, level);
                        foreach (var p in a.Details)
                        {
                            var matrix = p.Filter.transform.localToWorldMatrix;
                            foreach (var v in p.Filter.sharedMesh.vertices)
                                if (!a.VisualBounds.Contains(matrix.MultiplyPoint3x4(v)))
                                    Assert.Fail($"Outside envelope {id} {p.Filter.name} {level} {t}");
                        }
                    }
                    a.Preview(.25f, level, 0);
                    CollectionAssert.AreEqual(rest, Matrices());
                    a.Preview(0, level);
                    CollectionAssert.AreEqual(rest, Matrices());
                }
                Assert.Throws<ArgumentOutOfRangeException>(() => a.Preview(0, UnitDetail.Symbol));
                var floor = new Vector3(4, 2, 3);
                float target = high ? FlightProfile.Default.HighY : floor.y + FlightProfile.Default.LowOffset;
                a.Place(null, floor, 193, target - floor.y);
                Assert.That(a.Center.position.y, Is.EqualTo(target).Within(.0001f));
                Assert.That(a.transform.localScale, Is.EqualTo(radius * Vector3.one));
            }
            finally { Object.DestroyImmediate(a.gameObject); }
        }

        [TestCase(129, 2, .106f, 90)]
        [TestCase(133, 4, .106f, 90)]
        [TestCase(139, 6, .106f, 90)]
        [TestCase(135, 2, .5f, 86)]
        [TestCase(140, 4, .5f, 86)]
        public void NozzlesTurnFromCruiseToVerticalAndResetAtEveryDetail(int id, int count, float hover, int degrees)
        {
            var a = Spawn(id);
            try
            {
                var jets = a.GetComponentsInChildren<Transform>().Where(t =>
                    t.name.StartsWith("Thrust", StringComparison.Ordinal)).ToArray();
                Assert.That(jets.Length, Is.EqualTo(count));
                Assert.That(jets.Select(t => t.parent).Distinct().Count(), Is.EqualTo(count));
                foreach (var jet in jets) Assert.That(jet.parent.name, Is.EqualTo("Vector" + jet.name.Substring(6)));
                float Pitch(Transform jet) => Vector3.Angle(Vector3.back, jet.position - jet.parent.position);
                var cruise = jets.Select(Pitch).ToArray();
                Assert.That(cruise, Is.All.InRange(5f, 40f));
                foreach (var lod in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                {
                    a.Preview(hover / 2, lod);
                    for (int i = 0; i < count; i++)
                        Assert.That(Pitch(jets[i]), Is.EqualTo((cruise[i] + degrees) / 2f).Within(.001f));
                    a.Preview(hover, lod);
                    foreach (var jet in jets)
                    {
                        Assert.That(Pitch(jet), Is.EqualTo(degrees).Within(.001f));
                        Assert.That((jet.position - jet.parent.position).normalized.y, Is.LessThan(-.99f));
                    }
                    a.Preview(.5f, lod, 0);
                    CollectionAssert.AreEqual(cruise, jets.Select(Pitch).ToArray());
                    a.Preview(1, lod);
                    CollectionAssert.AreEqual(cruise, jets.Select(Pitch).ToArray());
                }
            }
            finally { Object.DestroyImmediate(a.gameObject); }
        }

        [Test]
        public void HeavyGunshipHasTwoSixCellPodsIndependentOfItsChinGuns()
        {
            var a = Spawn(140);
            try
            {
                var points = a.GetComponentsInChildren<Transform>().Where(t =>
                    t.name.StartsWith("Rocket", StringComparison.Ordinal)).ToArray();
                Assert.That(points.Length, Is.EqualTo(12));
                Assert.That(a.Muzzles.Length, Is.EqualTo(2));
                Assert.That(a.Muzzles.Intersect(points), Is.Empty);
                foreach (var side in new[] { "L", "R" })
                {
                    var pod = a.MovingParts.Single(t => t.name == "Pod" + side);
                    var cells = points.Where(t => t.parent == pod).ToArray();
                    CollectionAssert.AreEquivalent(Enumerable.Range(1, 6).Select(n => "Rocket" + side + n),
                        cells.Select(t => t.name));
                    Assert.That(cells.Select(t => t.position).Distinct().Count(), Is.EqualTo(6));
                    var home = cells.Select(t => t.position).ToArray();
                    foreach (var lod in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                    {
                        a.Preview(.5f, lod);
                        Assert.That(Quaternion.Angle(pod.localRotation, Quaternion.identity), Is.EqualTo(18f).Within(.001f));
                        for (int i = 0; i < 6; i++) Assert.That(cells[i].position.y, Is.LessThan(home[i].y - .14f));
                        a.Preview(1, lod);
                        CollectionAssert.AreEqual(home, cells.Select(t => t.position));
                    }
                }
            }
            finally { Object.DestroyImmediate(a.gameObject); }
        }

        [TestCase(129, 1)]
        [TestCase(133, 2)]
        [TestCase(139, 4)]
        public void AllHooksClearTheHatchBeforeLoweringAndRetractBeforeLanding(int id, int count)
        {
            var a = Spawn(id);
            try
            {
                Assert.That(a.Hooks.Length, Is.EqualTo(count));
                Assert.That(a.Transfers.Length, Is.EqualTo(count));
                Assert.That(a.Feet.Length, Is.EqualTo(4));
                var ground = new Vector3(144, 4, 34);
                var shade = new GameObject("Contact").transform;
                shade.SetParent(a.transform, false);
                void Step(float t)
                {
                    a.Preview(t, UnitDetail.Lod2);
                    a.Place(shade, ground, 0, 1.5f);
                    Assert.That(shade.position.y, Is.EqualTo(ground.y + .025f).Within(.0001f));
                }
                Step(0);
                var home = a.Hooks.Select(p => p.position).ToArray();
                var gates = a.MovingParts.Where(p => p.name.StartsWith("Gate", StringComparison.Ordinal)).ToArray();
                Assert.That(gates.Length, Is.EqualTo(count));
                float rest = gates[0].localPosition.y;
                Step(.11f);
                Assert.That(gates.All(g => g.localPosition.y > rest + .33f));
                Assert.That((a.Hooks[0].position - home[0]).sqrMagnitude, Is.LessThan(.000001f));
                Step(.215f);
                for (int i = 0; i < count; i++)
                {
                    var hook = a.Hooks[i].position;
                    Assert.That(hook.y, Is.EqualTo(home[i].y).Within(.0001f));
                    Assert.That(Mathf.Abs(hook.x - ground.x), Is.GreaterThan(Mathf.Abs(a.Transfers[i].position.x - ground.x)));
                }
                Step(.265f);
                foreach (var hook in a.Hooks)
                {
                    Assert.That(hook.position.y, Is.EqualTo(home[0].y - .322f * a.StudyRadius).Within(.0001f));
                    Assert.That(hook.position.y, Is.GreaterThan(ground.y));
                }
                Step(.425f);
                Assert.That(gates[0].localPosition.y, Is.EqualTo(rest).Within(.0001f));
                Assert.That((a.Hooks[0].position - home[0]).sqrMagnitude, Is.LessThan(.000001f));
                Assert.That(a.Landing, Is.Zero);
                Step(.5f);
                Assert.That(a.Landing, Is.EqualTo(1));
                foreach (var foot in a.Feet) Assert.That(foot.position.y, Is.EqualTo(ground.y).Within(.0001f));
                Step(0);
                Assert.That(a.Center.position.y, Is.EqualTo(5.5f).Within(.0001f));
                if (id == 139)
                {
                    a.Preview(.265f, UnitDetail.Lod1, 1, false);
                    Assert.That(a.Indicator.enabled, Is.False);
                    Assert.That(a.Muzzles.All(p => p.gameObject.activeInHierarchy));
                }
            }
            finally { Object.DestroyImmediate(a.gameObject); }
        }

        [TestCase(128, .377f)]
        [TestCase(132, .377f)]
        [TestCase(138, .48f)]
        [TestCase(136, .385f)]
        [TestCase(141, .605f)]
        public void OneReleasePerPassAndDoorsBeforePayload(int id, float drop)
        {
            var a = Spawn(id);
            try
            {
                var rest = a.Releases.Select(p => p.position).ToArray();
                var doors = a.MovingParts.Where(t => t.name.StartsWith("Door", StringComparison.Ordinal)
                    || t.name.StartsWith("Latch", StringComparison.Ordinal)).ToArray();
                Assert.That(doors.Length, Is.EqualTo(id is 138 or 136 or 141 ? 2 : 0));
                a.Preview(.2f, UnitDetail.Lod0);
                Assert.That(a.Releases[0].position.y, Is.EqualTo(rest[0].y).Within(.0001f));
                foreach (var door in doors)
                    Assert.That(Quaternion.Angle(Quaternion.identity, door.localRotation),
                        Is.EqualTo(id == 138 ? 92f : id == 141 ? 90f : 51f).Within(.001f));
                a.Preview(.5f, UnitDetail.Lod2);
                Assert.That(a.Releases[0].position.y, Is.EqualTo(rest[0].y - drop).Within(.0001f));
                if (id == 132) Assert.That(a.Releases[1].position, Is.EqualTo(rest[1]));
                a.Preview(.5f, UnitDetail.Lod1, .40f);
                Assert.That(a.Releases[0].position.y, Is.EqualTo(rest[0].y).Within(.0001f));
                a.Preview(1, UnitDetail.Lod0);
                CollectionAssert.AreEqual(rest, a.Releases.Select(p => p.position).ToArray());
            }
            finally { Object.DestroyImmediate(a.gameObject); }
        }

        [TestCase(121)]
        [TestCase(134)]
        public void CuttingRadarPowerLeavesOpticsAndAirframeActive(int id)
        {
            var a = Spawn(id);
            try
            {
                a.Preview(.25f, UnitDetail.Lod0);
                var optic = a.Sight.position;
                Assert.That(Quaternion.Angle(Quaternion.identity, a.Radar.localRotation), Is.EqualTo(90).Within(.001f));
                Assert.That(a.Indicator.enabled);
                a.Preview(.25f, UnitDetail.Lod2, 1, false);
                Assert.That(a.Indicator.enabled, Is.False);
                Assert.That(a.Radar.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(a.Sight.position, Is.EqualTo(optic));
                Assert.That(a.Sight.parent.GetComponent<Renderer>().enabled);
                a.Preview(.25f, UnitDetail.Lod1);
                Assert.That(a.Indicator.enabled);
            }
            finally { Object.DestroyImmediate(a.gameObject); }
        }

        [TestCase(137, .065f)]
        [TestCase(140, .084f)]
        [TestCase(133, .052f)]
        [TestCase(139, .052f)]
        public void PairedBarrelsAlternateOnTheirOwnAxes(int id, float recoil)
        {
            var a = Spawn(id);
            try
            {
                var left = a.Muzzles[0].parent;
                var right = a.Muzzles[1].parent;
                float home = left.localPosition.z;
                a.Preview(.25f, UnitDetail.Lod0);
                Assert.That(left.localPosition.z, Is.EqualTo(home - recoil).Within(.0001f));
                Assert.That(right.localPosition.z, Is.EqualTo(home).Within(.0001f));
                a.Preview(.75f, UnitDetail.Lod1);
                Assert.That(left.localPosition.z, Is.EqualTo(home).Within(.0001f));
                Assert.That(right.localPosition.z, Is.EqualTo(home - recoil).Within(.0001f));
            }
            finally { Object.DestroyImmediate(a.gameObject); }
        }

        [Test]
        public void AircraftColumnsCanSwitchBetweenExistingAndNewModelsWithoutLeavingGhosts()
        {
            using var preview = new UnitArtPreview();
            var old = RenderTexture.active;
            var target = RenderTexture.GetTemporary(512, 384, 24);
            var pixels = new Texture2D(512, 384, TextureFormat.RGB24, false);
            try
            {
                Color32[] Render(ushort id, int tick, byte seat, bool bands = false)
                {
                    preview.RenderAircraft(id, new ushort[] { 130, 134, 121 }, target, tick, seat,
                        false, UnitDetail.Lod0, 1, true, bands);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 512, 384), 0, 0);
                    var rgb = pixels.GetPixels32();
                    Assert.That(rgb.Any(p => p.r > 248 && p.g < 6 && p.b > 248), Is.False);
                    return rgb;
                }
                var original = Render(121, 0, 0);
                var orange = Render(121, 0, 4);
                Assert.That(original.Zip(orange, (p, q) => p.r != q.r || p.g != q.g || p.b != q.b)
                    .Count(different => different), Is.GreaterThan(100));
                CollectionAssert.AreNotEqual(original, Render(121, 22, 0, true));
                Render(130, 45, 0);
                preview.Render(139, target, 45, 0, false);
                preview.Render(111, target, 0, 0, false);
                CollectionAssert.AreEqual(original, Render(121, 0, 0));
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

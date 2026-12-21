using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Site = RtsDemo.Presentation.AtlasBuildingStudy.Site;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasStrategicArtTests
    {
        [Test]
        public void StrategicBuildingsUseTheEightReviewedLandModels()
        {
            var ids = Enumerable.Range(160, 8).Select(i => (ushort)i).ToArray();
            var roster = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            CollectionAssert.AreEquivalent(ids, roster.Definitions.Select(d => d.UnitId).Where(ids.Contains));
            CollectionAssert.AreEquivalent(ids, UnitAppearance.LoadDefaults().Select(m => m.UnitId).Where(ids.Contains));
            var studies = UnitAppearance.LoadStudies().Where(a => ids.Contains(a.UnitId)).ToArray();
            CollectionAssert.AreEquivalent(ids, studies.Select(a => a.UnitId));
            Assert.That(studies.All(a => a is AtlasStrategicAppearance));
            foreach (var id in ids)
            {
                Assert.Throws<ArgumentException>(() => new AtlasBuildingStudy(id, site: Site.Water));
                Assert.Throws<ArgumentException>(() => new AtlasBuildingStudy(id, site: Site.Flight));
                Assert.Throws<ArgumentOutOfRangeException>(() => new AtlasBuildingStudy(id, 1));
                Assert.Throws<ArgumentOutOfRangeException>(() => new AtlasBuildingStudy(id, id % 2 == 0 ? 3 : 2));
            }
        }

        [TestCase(160, 3, 5, 3)] [TestCase(161, 5, 5, 3)]
        [TestCase(162, 3, 5, 5)] [TestCase(163, 5, 5, 5)]
        [TestCase(164, 2, 4, 3)] [TestCase(165, 3, 4, 3)]
        [TestCase(166, 2, 4, 3)] [TestCase(167, 3, 4, 3)]
        public void ImportedStudyRetainsScalePaintAndReversiblePoses(int id, int cells, int parts, int sockets)
        {
            var study = new AtlasBuildingStudy((ushort)id);
            var model = (AtlasStrategicAppearance)study.Model;
            try
            {
                Assert.That(study.Tier, Is.EqualTo(2 + id % 2));
                Assert.That(study.HeightOffset, Is.Zero);
                Assert.That(model.UnitId, Is.EqualTo(id));
                Assert.That(model.SiteCells, Is.EqualTo(cells));
                Assert.That(model.StudyRadius, Is.EqualTo(cells * 2f / 3).Within(.00001f));
                Assert.That(model.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(model.Foundation.localPosition, Is.EqualTo(Vector3.zero));
                Assert.That(model.Upper.localPosition, Is.EqualTo(Vector3.zero));
                Assert.That(model.Details.Length, Is.EqualTo(parts));
                Assert.That(model.MovingParts.Length, Is.EqualTo(parts));
                Assert.That(model.SeatRegions.Length, Is.EqualTo(parts));
                Assert.That(model.GetComponentsInChildren<Transform>().Length, Is.EqualTo(1 + parts + sockets));
                Assert.That(model.EffectOrigin.name, Is.EqualTo("Crest"));
                Assert.That(model.EffectOrigin.IsChildOf(model.Upper));
                Assert.That(model.Beacon.Find("Glow"), Is.Not.Null);
                var material = model.SeatRegions.Select(r => r.sharedMaterial).Distinct().Single();
                Assert.That(material.shader.name, Is.EqualTo("RtsDemo/Linebacker"));
                var ao = material.GetTexture("_Occlusion");
                Assert.That(ao.width == 2048 && ao.height == 2048);
                var block = new MaterialPropertyBlock();
                foreach (byte seat in new byte[] { 0, 4, 8 })
                {
                    Vector4 tint = UnitSeatColor.FromSeat((byte)(seat % 8), seat == 8).Value;
                    model.SetColors(tint, new Vector4(1, 0, 0, 0));
                    foreach (var r in model.SeatRegions)
                    {
                        r.GetPropertyBlock(block);
                        Assert.That(block.GetVector("_SeatColor"), Is.EqualTo(tint));
                    }
                }

                Matrix4x4[] Matrices() => model.MovingParts.Select(p => p.localToWorldMatrix).ToArray();
                var rest = Matrices();
                var sample = new UnitMotion { Time = 1.73f, GroundNormal = Vector3.up };
                study.Pose(sample, 1);
                var active = Matrices();
                CollectionAssert.AreNotEqual(rest, active);
                if (id is 162 or 163)
                {
                    Assert.That(model.West.Part.localPosition.x, Is.GreaterThan(model.West.Rest.x));
                    Assert.That(model.East.Part.localPosition.x, Is.LessThan(model.East.Rest.x));
                }
                if (id is 164 or 165)
                    Assert.That(model.Lantern.Part.localPosition.y - model.Lantern.Rest.y, Is.EqualTo(.12f).Within(.0001f));
                if (id is 166 or 167)
                    Assert.That(model.Beacon.parent, Is.SameAs(model.Halo));

                long last = long.MaxValue;
                foreach (var lod in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                {
                    study.Pose(sample, 1, lod);
                    CollectionAssert.AreEqual(active, Matrices());
                    long count = CheckMeshes(model, lod);
                    Assert.That(count, Is.LessThan(last));
                    last = count;
                    model.Powered = false;
                    study.Pose(sample, 1, lod);
                    Assert.That(model.Beacon.gameObject.activeSelf, Is.False);
                    CollectionAssert.AreEqual(rest, Matrices());
                    Assert.That(CheckMeshes(model, lod), Is.EqualTo(count));
                    model.Powered = true;
                    study.Pose(sample, 1, lod);
                    Assert.That(model.Beacon.gameObject.activeSelf, Is.True);
                    CollectionAssert.AreEqual(active, Matrices());
                }
                study.Pose(new UnitMotion { Hit = 1, Death = 1 }, .5f);
                study.Pose(default, 0);
                CollectionAssert.AreEqual(rest, Matrices());
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        private static long CheckMeshes(AtlasStrategicAppearance model, UnitDetail lod)
        {
            float bottom = float.MaxValue;
            long count = 0;
            bool stripe = false;
            foreach (var detail in model.Details)
            {
                var mesh = detail.Filter.sharedMesh;
                Assert.That(mesh.isReadable && mesh.subMeshCount == 1);
                Assert.That(mesh.name, Is.EqualTo(detail.Filter.name + "_" + ((int)lod - 1)));
                Assert.That(mesh.uv.Length, Is.EqualTo(mesh.vertexCount));
                Assert.That(mesh.uv2.Length, Is.EqualTo(mesh.vertexCount));
                Assert.That(mesh.normals.All(n => n.sqrMagnitude > .96f));
                var t = detail.Filter.transform;
                if (t != model.Beacon)
                {
                    stripe |= mesh.uv2.Any(p => (int)(p.x * 16) == 7);
                    Assert.That(mesh.uv2.Any(p => (int)(p.x * 16) is 9 or 10 or 11), Is.False);
                }
                var matrix = t.localToWorldMatrix;
                foreach (var v in mesh.vertices)
                {
                    var p = matrix.MultiplyPoint3x4(v);
                    if (!model.VisualBounds.Contains(p) || Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) > 1.0002f)
                        Assert.Fail($"{model.UnitId} {mesh.name} vertex {p:F5} outside the art envelope");
                    bottom = Mathf.Min(bottom, p.y);
                }
                count += mesh.GetIndexCount(0) / 3;
            }
            Assert.That(stripe, Is.True);
            Assert.That(bottom, Is.EqualTo(-1).Within(.0001f));
            return count;
        }

        [Test]
        public void PreviewCanSwitchBetweenFamiliesAndRestoreTheFirstColumn()
        {
            using var preview = new UnitArtPreview();
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(512, 384, 24);
            var pixels = new Texture2D(512, 384, TextureFormat.RGB24, false);
            try
            {
                Color32[] Render(ushort id, bool power)
                {
                    preview.RenderStudy(id, target, 28, 0, false, 0, RtsDemo.Simulation.FactoryModuleKind.Land,
                        AtlasBuildingStudy.CoreForm.Base, Site.Ground, UnitDetail.Lod0, powered: power);
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, 512, 384), 0, 0);
                    return pixels.GetPixels32();
                }
                var reference = Render(162, true);
                CollectionAssert.AreNotEqual(reference, Render(162, false));
                foreach (ushort id in new ushort[] { 163, 160, 161, 164, 165, 166, 167, 147, 170 })
                    Render(id, true);
                CollectionAssert.AreEqual(reference, Render(162, true));
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
            }
        }
    }
}

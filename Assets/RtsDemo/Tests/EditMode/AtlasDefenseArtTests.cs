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
    public sealed class AtlasDefenseArtTests
    {
        private static readonly UnitMotion Sample = new() { AimDegrees = 43, Time = .725f, GroundNormal = Vector3.up };

        [Test]
        public void DefenseModelsAreRegisteredAndRejectInvalidSitesOrTiers()
        {
            var ids = Enumerable.Range(145, 15).Select(i => (ushort)i).ToArray();
            var roster = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            CollectionAssert.AreEquivalent(ids, roster.Definitions.Select(d => d.UnitId).Where(ids.Contains));
            CollectionAssert.AreEquivalent(ids, UnitAppearance.LoadDefaults().Select(m => m.UnitId).Where(ids.Contains));
            var studies = UnitAppearance.LoadStudies().Where(a => ids.Contains(a.UnitId)).ToArray();
            CollectionAssert.AreEquivalent(ids, studies.Select(a => a.UnitId));
            Assert.That(studies.All(a => a is AtlasDefenseAppearance));
            foreach (var id in ids)
            {
                Assert.Throws<ArgumentException>(() => new AtlasBuildingStudy(id, site: Site.Flight));
                Assert.Throws<ArgumentOutOfRangeException>(() => new AtlasBuildingStudy(id, 1 + (id - 144) % 3, site: Site.Water));
                if (id is >= 151 and <= 153 or >= 157)
                    Assert.Throws<ArgumentException>(() => new AtlasBuildingStudy(id, site: Site.Ground));
            }
        }

        [TestCase(145, 2, 3)] [TestCase(146, 2, 4)] [TestCase(147, 3, 3)]
        [TestCase(148, 1, 4)] [TestCase(149, 2, 4)] [TestCase(150, 2, 6)]
        [TestCase(151, 2, 4)] [TestCase(152, 2, 5)] [TestCase(153, 3, 6)]
        [TestCase(154, 1, 3)] [TestCase(155, 2, 3)] [TestCase(156, 2, 3)]
        [TestCase(157, 1, 5)] [TestCase(158, 2, 5)] [TestCase(159, 2, 5)]
        public void RigSurvivesDetailSitePowerAndSeatChanges(int id, int cells, int sockets)
        {
            bool marine = id is >= 151 and <= 153 or >= 157;
            bool station = id >= 154;
            foreach (var site in marine ? new[] { Site.Water } : new[] { Site.Ground, Site.Water })
            {
                var study = new AtlasBuildingStudy((ushort)id, site: site);
                var model = (AtlasDefenseAppearance)study.Model;
                bool pontoon = site == Site.Water && !marine;
                try
                {
                    Assert.That(study.Tier, Is.EqualTo(1 + (id - 145) % 3));
                    Assert.That(model.SiteCells, Is.EqualTo(cells));
                    Assert.That(model.transform.localScale, Is.EqualTo(Vector3.one));
                    Assert.That(model.Foundation.localPosition, Is.EqualTo(Vector3.zero));
                    Assert.That(model.Upper.localPosition, Is.EqualTo(Vector3.zero));
                    int count = (id > 156 ? 5 : 4) + (pontoon ? 1 : 0);
                    Assert.That(model.Details.Length, Is.EqualTo(count));
                    Assert.That(model.SeatRegions.Length, Is.EqualTo(count));
                    Assert.That(model.MovingParts.Length, Is.EqualTo(count));
                    Assert.That(model.GetComponentsInChildren<Transform>().Length,
                        Is.EqualTo(1 + count + sockets + (pontoon ? 1 : 0)));
                    Assert.That(model.EffectOrigin && model.EffectOrigin.IsChildOf(model.Upper));
                    Assert.That(model.SeatRegions.All(r => r.sharedMaterial.shader.name == "RtsDemo/Linebacker"));
                    Assert.That(model.SeatRegions[0].sharedMaterial.GetTexture("_Occlusion").width, Is.EqualTo(2048));
                    Assert.That(model.transform.Find("Float") != null, Is.EqualTo(pontoon));
                    if (site == Site.Water)
                    {
                        var datum = marine ? model.Waterline : model.transform.Find("Float/Waterline");
                        Assert.That(datum, Is.Not.Null);
                        float level = (1 + datum.position.y) * model.StudyRadius + study.HeightOffset;
                        Assert.That(level, Is.EqualTo(0).Within(.0001f));
                    }
                    else Assert.That(study.HeightOffset, Is.Zero);

                    var block = new MaterialPropertyBlock();
                    for (byte i = 0; i <= 8; i++)
                    {
                        Vector4 tint = UnitSeatColor.FromSeat((byte)(i % 8), i == 8).Value;
                        model.SetColors(tint, new Vector4(1, 0, 0, 0));
                        foreach (var renderer in model.SeatRegions)
                        {
                            renderer.GetPropertyBlock(block);
                            Assert.That(block.GetVector("_SeatColor"), Is.EqualTo(tint));
                        }
                    }

                    Matrix4x4[] Pose() => model.MovingParts.Select(p => p.localToWorldMatrix).ToArray();
                    var rest = Pose();
                    study.Pose(Sample, 1);
                    var active = Pose();
                    CollectionAssert.AreNotEqual(rest, active);
                    long previous = long.MaxValue;
                    foreach (var lod in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                    {
                        study.Pose(Sample, 1, lod);
                        CollectionAssert.AreEqual(active, Pose());
                        long countNow = VerifyGeometry(model, lod, pontoon);
                        Assert.That(countNow, Is.LessThan(previous));
                        previous = countNow;
                        model.Powered = false;
                        study.Pose(Sample, 1, lod);
                        CollectionAssert.AreEqual(station ? rest : active, Pose());
                        if (station) Assert.That(model.Beacon.gameObject.activeSelf, Is.False);
                        model.Powered = true;
                        study.Pose(Sample, 1, lod);
                        if (station) Assert.That(model.Beacon.gameObject.activeSelf, Is.True);
                        CollectionAssert.AreEqual(active, Pose());
                    }
                    study.Pose(new UnitMotion { Hit = 1, Death = 1 }, .5f);
                    study.Pose(default, 0);
                    CollectionAssert.AreEqual(rest, Pose());
                    VerifyGeometry(model, UnitDetail.Lod0, pontoon);
                }
                finally { Object.DestroyImmediate(model.gameObject); }
            }
        }

        private static long VerifyGeometry(AtlasDefenseAppearance model, UnitDetail lod, bool pontoon)
        {
            float lowest = float.MaxValue;
            bool stripe = false;
            long triangles = 0;
            foreach (var d in model.Details)
            {
                var mesh = d.Filter.sharedMesh;
                Assert.That(mesh.name, Does.EndWith("_" + ((int)lod - 1)));
                Assert.That(mesh.isReadable && mesh.subMeshCount == 1);
                Assert.That(mesh.uv2.Length, Is.EqualTo(mesh.vertexCount));
                stripe |= mesh.uv2.Any(p => (int)(p.x * 16) == 7);
                var matrix = d.Filter.transform.localToWorldMatrix;
                foreach (var v in mesh.vertices)
                {
                    var p = matrix.MultiplyPoint3x4(v);
                    if (!model.VisualBounds.Contains(p) || Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z)) > 1.0002f)
                        Assert.Fail($"{model.UnitId} {mesh.name} vertex {p:F5} outside site or bounds");
                    lowest = Mathf.Min(lowest, p.y);
                }
                triangles += mesh.GetIndexCount(0) / 3;
            }
            Assert.That(stripe, Is.True);
            Assert.That(lowest, Is.EqualTo(pontoon ? -1.2965f : -1).Within(.0001f));
            return triangles;
        }

        [Test]
        public void ThreePreviewColumnsDoNotLeakLightingOrModelsIntoOneAnother()
        {
            using var preview = new UnitArtPreview();
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(512, 384, 24);
            var pixels = new Texture2D(512, 384, TextureFormat.RGB24, false);
            try
            {
                var on = Render(154, true);
                var off = Render(154, false);
                CollectionAssert.AreNotEqual(on, off);
                foreach (ushort id in new ushort[] { 155, 156, 157, 158, 159, 148, 149, 150, 151, 152, 153 })
                    Render(id, true);
                CollectionAssert.AreEqual(on, Render(154, true));
                CollectionAssert.AreEqual(Render(145, true), Render(145, false));
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
            }

            Color32[] Render(ushort id, bool enabled)
            {
                preview.RenderStudy(id, target, 28, 0, false, 0, RtsDemo.Simulation.FactoryModuleKind.Land,
                    AtlasBuildingStudy.CoreForm.Base, Site.Water, UnitDetail.Lod0, powered: enabled);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 512, 384), 0, 0);
                return pixels.GetPixels32();
            }
        }
    }
}

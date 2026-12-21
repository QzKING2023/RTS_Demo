using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Form = RtsDemo.Presentation.AtlasBuildingStudy.CoreForm;
using Module = RtsDemo.Simulation.FactoryModuleKind;
using Site = RtsDemo.Presentation.AtlasBuildingStudy.Site;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasExpansionArtTests
    {
        private static readonly UnitMotion Sample = new() { Time = .721f, GroundNormal = Vector3.up };

        [Test]
        public void IndustryAndCoreHaveOneDefaultModelPerOfficialDefinition()
        {
            var ids = new ushort[] { 170, 171, 172, 173, 174 };
            var definitions = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            var expected = ids.Append((ushort)175).ToArray();
            CollectionAssert.AreEquivalent(expected, definitions.Definitions.Select(d => d.UnitId).Where(expected.Contains));
            Assert.That(definitions.Definitions.Any(d => d.UnitId == 101), Is.False);
            CollectionAssert.AreEquivalent(expected, UnitAppearance.LoadDefaults().Select(a => a.UnitId).Where(expected.Contains));
            CollectionAssert.AreEquivalent(ids, UnitAppearance.LoadStudies().OfType<AtlasIndustryAppearance>().Select(a => a.UnitId));
            CollectionAssert.AreEquivalent(new[] { "172-2", "172-3", "173-2", "173-3" },
                Resources.LoadAll<GameObject>("AtlasVariants").Select(o => o.name));
            Assert.Throws<ArgumentException>(() => new AtlasBuildingStudy(107, site: Site.Water));
            Assert.Throws<ArgumentException>(() => new AtlasBuildingStudy(174, site: Site.Flight));
            Assert.Throws<ArgumentException>(() => new AtlasBuildingStudy(108, form: Form.Radar));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AtlasBuildingStudy(109, 2));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AtlasBuildingStudy(170, 3));
            Assert.Throws<ArgumentOutOfRangeException>(() => new AtlasBuildingStudy(171, 2));
        }

        [TestCase(170, 2, 2, 5, 4)]
        [TestCase(171, 3, 3, 8, 7)]
        [TestCase(172, 1, 1, 3, 2)]
        [TestCase(172, 2, 1, 3, 2)]
        [TestCase(172, 3, 1, 3, 2)]
        [TestCase(173, 1, 1, 3, 2)]
        [TestCase(173, 2, 1, 3, 2)]
        [TestCase(173, 3, 1, 3, 2)]
        [TestCase(174, 3, 2, 6, 5)]
        public void IndustryKeepsRigSeatAndSoleThroughDetailAndPoseChanges(int id, int tier, int cells, int count, int sockets)
        {
            var study = new AtlasBuildingStudy((ushort)id, tier);
            var a = (AtlasIndustryAppearance)study.Model;
            try
            {
                Assert.That(a.SiteCells, Is.EqualTo(cells));
                Assert.That((int)a.Tier, Is.EqualTo(tier));
                Assert.That(a.MovingParts.Length, Is.EqualTo(count));
                Assert.That(a.GetComponentsInChildren<Transform>().Length, Is.EqualTo(1 + count + sockets));
                Assert.That(a.SeatRegions.All(r => r.sharedMaterial.shader.name == "RtsDemo/Linebacker"));
                Assert.That(a.SeatRegions[0].sharedMaterial.GetTexture("_Occlusion").width, Is.EqualTo(2048));
                var first = a.MovingParts.Select(t => t.localToWorldMatrix).ToArray();
                study.Pose(Sample, 1);
                var extended = a.MovingParts.Select(t => t.localToWorldMatrix).ToArray();
                CollectionAssert.AreNotEqual(first, extended);
                if (id == 174)
                {
                    var l = a.Left.Part.Find("DieContactL");
                    var r = a.Right.Part.Find("DieContactR");
                    Assert.That(l.position.x, Is.EqualTo(.231f).Within(.00001f));
                    Assert.That(r.position.x, Is.EqualTo(-.231f).Within(.00001f));
                }
                foreach (var lod in new[] { UnitDetail.Lod2, UnitDetail.Lod1, UnitDetail.Lod0 })
                {
                    study.Pose(Sample, 1, lod);
                    CheckGeometry(a, lod, -1);
                    CollectionAssert.AreEqual(extended, a.MovingParts.Select(t => t.localToWorldMatrix));
                }
                study.Pose(new UnitMotion { Time = 2.1f, Death = 1 }, .3f);
                study.Pose(default, 0);
                CollectionAssert.AreEqual(first, a.MovingParts.Select(t => t.localToWorldMatrix));
            }
            finally { Object.DestroyImmediate(a.gameObject); }
        }

        [Test]
        public void AllFittingsSupportEveryMeshLevelAndFollowTheVisibleSurface()
        {
            var kit = Resources.Load<AtlasRefitLibrary>("AtlasRefit");
            Assert.That(kit.Parts.Length, Is.EqualTo(17));
            foreach (var part in kit.Parts)
            {
                Assert.That(part.Far.GetIndexCount(0), Is.LessThan(part.Middle.GetIndexCount(0)), part.Name);
                Assert.That(part.Middle.GetIndexCount(0), Is.LessThan(part.Near.GetIndexCount(0)), part.Name);
            }
            int checks = 0;
            foreach (var site in new[] { Site.Ground, Site.Water, Site.Flight })
            {
                if (site != Site.Flight)
                    foreach (ushort id in new ushort[] { 109, 170, 171, 174 }) Verify(id);
                for (int tier = 1; tier <= 3; tier++)
                {
                    if (site == Site.Ground) Verify(107, tier);
                    if (site != Site.Flight) { Verify(172, tier); Verify(173, tier); }
                    foreach (Module module in Enum.GetValues(typeof(Module))) Verify(108, tier, module);
                    foreach (Form form in Enum.GetValues(typeof(Form))) Verify(175, tier, form: form);
                }

                void Verify(ushort id, int tier = 0, Module module = Module.Land, Form form = Form.Base)
                {
                    var study = new AtlasBuildingStudy(id, tier, module, form, site);
                    var model = study.Model;
                    bool flying = site == Site.Flight;
                    try
                    {
                        bool On(string part) => model.MovingParts.Any(t => t.name == part && t.gameObject.activeInHierarchy);
                        Assert.That(On("Float"), Is.EqualTo(site == Site.Water));
                        if (site == Site.Water)
                        {
                            var datum = model.transform.Find("Float/Waterline");
                            Assert.That((datum.position.y + 1) * model.StudyRadius + study.HeightOffset, Is.EqualTo(0).Within(.0001f));
                        }
                        Assert.That(model.Foundation.GetComponent<Renderer>().enabled, Is.EqualTo(!flying));
                        Assert.That(On("MineLift"), Is.EqualTo(id == 107 && tier >= 2));
                        Assert.That(On("MineCrown"), Is.EqualTo(id == 107 && tier >= 3));
                        if (id == 108)
                        {
                            Assert.That(On("Gantry"), Is.EqualTo(module == Module.Land));
                            Assert.That(On("AirDeck"), Is.EqualTo(module == Module.Air));
                            Assert.That(On("Slipway"), Is.EqualTo(module == Module.Naval));
                            Assert.That(On("DockLift"), Is.EqualTo(tier >= 2));
                            Assert.That(On("DockSpine"), Is.EqualTo(tier >= 3));
                            Assert.That(On("DockHull"), Is.EqualTo(flying));
                            Assert.That(On("Hoist"), Is.EqualTo(!flying));
                        }
                        if (id == 175)
                        {
                            Assert.That(On("BridgeWings"), Is.EqualTo(tier >= 2));
                            Assert.That(On("BridgeFins"), Is.EqualTo(tier >= 3));
                            Assert.That(On("CoreHull"), Is.EqualTo(flying));
                            Assert.That(On("SealedBay"), Is.EqualTo(form != Form.Base));
                            Assert.That(On("WestDoor") && On("EastDoor"), Is.EqualTo(form == Form.Base));
                            Assert.That(On("Keep"), Is.EqualTo(form == Form.Fortress));
                            Assert.That(On("Scanner"), Is.EqualTo(form == Form.Radar && !flying));
                            Assert.That(On("Parked"), Is.EqualTo(form == Form.Radar && flying));
                        }
                        foreach (UnitDetail level in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                        {
                            study.Pose(Sample, 1, level);
                            CheckGeometry(model, level, site == Site.Water ? -1.2965f : -1);
                        }
                        checks++;
                    }
                    finally { Object.DestroyImmediate(model.gameObject); }
                }
            }
            Assert.That(checks, Is.EqualTo(86));
        }

        [Test]
        public void PreviewReplacesOneStudyAtATimeAndRestoresTheOpeningSite()
        {
            using var preview = new UnitArtPreview();
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(512, 384, 24);
            var pixels = new Texture2D(512, 384, TextureFormat.RGB24, false);
            try
            {
                preview.RenderSite(target, 0, 0, false);
                var opening = Read();
                foreach (ushort id in new ushort[] { 170, 171, 172, 173, 174 })
                {
                    preview.RenderStudy(id, target, 0, 0, false, 0, Module.Land, Form.Base, Site.Ground, UnitDetail.Lod0);
                    var original = Read();
                    preview.RenderStudy(id, target, 0, 4, false, 0, Module.Land, Form.Base, Site.Ground, UnitDetail.Lod0);
                    Assert.That(Difference(original, Read()), Is.GreaterThan(150), $"Seat {id}");
                    preview.RenderStudy(id, target, 37, 0, false, 0, Module.Land, Form.Base, Site.Ground, UnitDetail.Lod0);
                    Assert.That(Difference(original, Read()), Is.GreaterThan(35), $"Pose {id}");
                }
                preview.RenderStudy(175, target, 9, 0, false, 3, Module.Land, Form.Radar, Site.Water, UnitDetail.Lod1);
                var wet = Read();
                preview.RenderStudy(175, target, 9, 0, false, 3, Module.Land, Form.Radar, Site.Flight, UnitDetail.Lod2);
                Assert.That(Difference(wet, Read()), Is.GreaterThan(1000));
                preview.RenderStudy(108, target, 9, 0, false, 3, Module.Naval, Form.Base, Site.Ground, UnitDetail.Lod0);
                preview.RenderSite(target, 0, 0, false);
                Assert.That(Difference(opening, Read()), Is.Zero);
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
            }

            Color32[] Read()
            {
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 512, 384), 0, 0);
                return pixels.GetPixels32();
            }

            static int Difference(Color32[] a, Color32[] b)
            {
                int count = 0;
                for (int i = 0; i < a.Length; i++)
                    if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 20) count++;
                return count;
            }
        }

        private static void CheckGeometry(AtlasStructureAppearance model, UnitDetail lod, float sole)
        {
            Assert.That(model.MovingParts.Length, Is.EqualTo(model.Details.Length));
            Assert.That(model.SeatRegions.Length, Is.EqualTo(model.Details.Length));
            bool stripe = false;
            float lowest = float.MaxValue;
            var bounds = model.VisualBounds;
            bounds.Expand(.002f);
            foreach (var part in model.Details)
            {
                var filter = part.Filter;
                if (!filter.gameObject.activeInHierarchy || !filter.GetComponent<Renderer>().enabled) continue;
                var mesh = filter.sharedMesh;
                Assert.That(mesh.name, Does.EndWith("_" + ((int)lod - 1)));
                Assert.That(mesh.isReadable && mesh.subMeshCount == 1);
                Assert.That(mesh.uv2.Length, Is.EqualTo(mesh.vertexCount));
                stripe |= mesh.uv2.Any(p => (int)(p.x * 16) == 7);
                var matrix = filter.transform.localToWorldMatrix;
                foreach (var v in mesh.vertices)
                {
                    var p = matrix.MultiplyPoint3x4(v);
                    if (!bounds.Contains(p)) Assert.Fail($"{model.UnitId} {mesh.name} vertex {p:F5} outside {bounds}");
                    lowest = Mathf.Min(lowest, p.y);
                }
            }
            Assert.That(stripe, Is.True);
            Assert.That(lowest, Is.EqualTo(sole).Within(.002f), $"{model.UnitId} {lod}");
        }
    }
}

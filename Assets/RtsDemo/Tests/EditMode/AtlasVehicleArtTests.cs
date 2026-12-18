using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.EditMode
{
    public class AtlasVehicleArtTests
    {
        private static readonly ushort[] Order = { 113, 123, 111, 124, 106 };

        [TestCase(113, 6, false)]
        [TestCase(123, 4, true)]
        [TestCase(124, 8, true)]
        [TestCase(106, 7, false)]
        public void ThreeDetailsShareTheSamePivotsFinishAndContactPlane(int id, int count, bool study)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            var registered = UnitAppearance.LoadDefaults().Where(p => p.UnitId == id).ToArray();
            var gallery = UnitAppearance.LoadStudies().Where(p => p.UnitId == id).ToArray();
            Assert.That(registered.Length, Is.EqualTo(study ? 0 : 1));
            Assert.That(gallery.Length, Is.EqualTo(study ? 1 : 0));
            Assert.That(catalog.Definitions.Any(d => d.UnitId == id), Is.EqualTo(!study));
            var model = (AtlasVehicleAppearance)Object.Instantiate(registered.Concat(gallery).Single());
            try
            {
                Assert.That(model.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(model.SeatRegions.Length, Is.EqualTo(count));
                Assert.That(model.Details.Length, Is.EqualTo(count));
                Assert.That(model.MovingParts.Length, Is.EqualTo(count));
                var mat = model.SeatRegions.Select(r => r.sharedMaterial).Distinct().Single();
                Assert.That(mat.shader.name, Is.EqualTo("RtsDemo/Linebacker"));
                Assert.That(mat.GetTexture("_Occlusion").width, Is.EqualTo(2048));
                Assert.That(mat.GetTexture("_Paints").width, Is.EqualTo(16));
                long prior = long.MaxValue;
                for (int level = 0; level < 3; level++)
                {
                    long total = 0;
                    float min = float.MaxValue;
                    bool stripe = false;
                    foreach (var d in model.Details)
                    {
                        var mesh = level switch { 0 => d.Filter.sharedMesh, 1 => d.Simplified, _ => d.Silhouette };
                        Assert.That(mesh.isReadable && mesh.subMeshCount == 1);
                        Assert.That(mesh.uv2.Length, Is.EqualTo(mesh.vertexCount));
                        stripe |= mesh.uv2.Any(v => Mathf.FloorToInt(v.x * 16) == 7);
                        total += mesh.GetIndexCount(0) / 3;
                        min = Mathf.Min(min, d.Filter.transform.position.y + mesh.bounds.min.y);
                    }
                    Assert.That(stripe);
                    Assert.That(total, Is.LessThan(prior));
                    Assert.That(min, Is.EqualTo(-1).Within(.002f));
                    prior = total;
                }

                var action = new UnitMotion { GroundNormal = new Vector3(.11f, 1, .14f).normalized,
                    Time = 1.254f, Speed = .7f, Travel = 1.3f, Hit = .4f, Fire = .6f, AimDegrees = -72, Turn = .9f };
                model.Pose(action);
                var pose = model.MovingParts.Select(p => p.localToWorldMatrix).ToArray();
                model.Pose(new UnitMotion { GroundNormal = Vector3.up, Death = 1 });
                model.Pose(action);
                CollectionAssert.AreEqual(pose, model.MovingParts.Select(p => p.localToWorldMatrix).ToArray());
                foreach (var d in model.Details)
                {
                    var toModel = model.transform.worldToLocalMatrix * d.Filter.transform.localToWorldMatrix;
                    foreach (var mesh in new[] { d.Filter.sharedMesh, d.Simplified, d.Silhouette })
                        Assert.That(mesh.vertices.All(v => model.VisualBounds.Contains(toModel.MultiplyPoint3x4(v))), mesh.name);
                }
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        [TestCase(123)]
        [TestCase(124)]
        public void StudyMarkersStayAtTheEndOfEachDetailMesh(int id)
        {
            var study = UnitAppearance.LoadStudies().Single(m => m.UnitId == id);
            var markers = study is SkipperAppearance escort
                ? new[] { escort.PortLight, escort.StarboardLight }
                : new[] { study.EffectOrigin };
            foreach (var marker in markers)
            {
                Assert.That(marker, Is.Not.Null);
                var part = study.Details.Single(d => d.Filter.transform == marker.parent);
                var tip = marker.localPosition;
                var axis = tip.normalized;
                foreach (var mesh in new[] { part.Filter.sharedMesh, part.Simplified, part.Silhouette })
                {
                    var extent = mesh.vertices.Max(v => Vector3.Dot(v, axis));
                    Assert.That(extent, Is.EqualTo(tip.magnitude).Within(.012f), mesh.name);
                }
            }
        }

        [Test]
        public void WorkStudyRaisesAndOpensGrabWithoutInventingAWorkOrder()
        {
            var model = Object.Instantiate(UnitAppearance.LoadDefaults().OfType<EngineerAppearance>().Single());
            try
            {
                var rest = model.Tool.position;
                model.PreviewTool(1);
                Assert.That(model.Tool.position.y, Is.GreaterThan(rest.y + .2f));
                Assert.That(Quaternion.Angle(model.Left.rotation, model.Right.rotation), Is.GreaterThan(40));
                model.Pose(new UnitMotion { GroundNormal = Vector3.up });
                Assert.That(model.Tool.position, Is.EqualTo(rest));
                Assert.That(model.EffectOrigin, Is.Null);
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        [Test]
        public void AtlasPreviewSupportsSeatChangesAndRepeatableCommonColor()
        {
            using var preview = new UnitArtPreview();
            var folder = Environment.GetEnvironmentVariable("ATLAS_T1_CAPTURE");
            var target = RenderTexture.GetTemporary(512, 384, 24);
            var previous = RenderTexture.active;
            var pixels = new Texture2D(512, 384, TextureFormat.RGB24, false);
            var sheet = string.IsNullOrEmpty(folder) ? null : new Texture2D(2560, 768, TextureFormat.RGB24, false);
            try
            {
                for (int i = 0; i < Order.Length; i++)
                {
                    var id = Order[i];
                    var first = Draw(id, 0, 0, false);
                    var other = Draw(id, 0, 4, false);
                    Assert.That(Different(first, other), Is.GreaterThan(200), $"Seat {id}");
                    var common = Draw(id, 39, 4, true);
                    Assert.That(Different(common, Draw(id, 39, 0, true)), Is.Zero, $"Neutral {id}");
                    var moving = Draw(id, 39, 4, false);
                    Assert.That(Different(other, moving), Is.GreaterThan(200), $"Movement {id}");
                    sheet?.SetPixels32(i * 512, 384, 512, 384, first);
                    sheet?.SetPixels32(i * 512, 0, 512, 384, moving);
                }
                if (sheet != null)
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllBytes(Path.Combine(folder, "editor.png"), sheet.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
                if (sheet != null) Object.DestroyImmediate(sheet);
            }

            Color32[] Draw(ushort id, int tick, byte seat, bool common)
            {
                preview.Render(id, target, tick, seat, common);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 512, 384), 0, 0);
                return pixels.GetPixels32();
            }

            static int Different(Color32[] a, Color32[] b)
            {
                int count = 0;
                for (int i = 0; i < a.Length; i++)
                    if (Math.Abs(a[i].r - b[i].r) + Math.Abs(a[i].g - b[i].g) + Math.Abs(a[i].b - b[i].b) > 20) count++;
                return count;
            }
        }
    }
}

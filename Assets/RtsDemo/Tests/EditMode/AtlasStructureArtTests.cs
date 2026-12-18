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
    public sealed class AtlasStructureArtTests
    {
        [TestCase(175, 5, 10)]
        [TestCase(108, 3, 10)]
        [TestCase(107, 1, 4)]
        [TestCase(109, 1, 4)]
        public void EachDetailRetainsItsContactSeatColorAndMovingEnvelope(int id, int cells, int parts)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            var live = UnitAppearance.LoadDefaults().OfType<AtlasStructureAppearance>().ToArray();
            var studies = UnitAppearance.LoadStudies().OfType<AtlasStructureAppearance>().ToArray();
            Assert.That(live.Any(p => p.UnitId == 101 || p.UnitId == 175), Is.False);
            Assert.That(live.Count(p => p.UnitId == id), Is.EqualTo(id == 175 ? 0 : 1));
            Assert.That(studies.Count(p => p.UnitId == id), Is.EqualTo(id == 175 ? 1 : 0));
            Assert.That(catalog.Definitions.Any(d => d.UnitId == id), Is.EqualTo(id != 175));
            var model = Object.Instantiate(live.Concat(studies).Single(p => p.UnitId == id));
            try
            {
                Assert.That(model.SiteCells, Is.EqualTo(cells));
                Assert.That(model.StudyRadius, Is.EqualTo(cells * 2f / 3f).Within(.00001f));
                Assert.That(model.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(model.Foundation.localPosition, Is.EqualTo(Vector3.zero));
                Assert.That(model.Upper.localPosition, Is.EqualTo(Vector3.zero));
                Assert.That(model.Details.Length, Is.EqualTo(parts));
                Assert.That(model.MovingParts.Length, Is.EqualTo(parts));
                Assert.That(model.SeatRegions.Length, Is.EqualTo(parts));
                var materials = model.SeatRegions.Select(r => r.sharedMaterial).Distinct().ToArray();
                Assert.That(materials.Length, Is.EqualTo(id == 108 ? 2 : 1));
                foreach (var mat in materials)
                {
                    Assert.That(mat.shader.name, Is.EqualTo("RtsDemo/Linebacker"));
                    Assert.That(mat.GetTexture("_Occlusion").width, Is.EqualTo(2048));
                    Assert.That(mat.GetTexture("_Paints").width, Is.EqualTo(16));
                }
                long previous = long.MaxValue;
                for (int level = 0; level < 3; level++)
                {
                    long count = 0;
                    float lowest = float.MaxValue;
                    bool stripe = false;
                    foreach (var d in model.Details)
                    {
                        var mesh = level switch { 0 => d.Filter.sharedMesh, 1 => d.Simplified, _ => d.Silhouette };
                        Assert.That(mesh.isReadable && mesh.subMeshCount == 1);
                        Assert.That(mesh.uv2.Length, Is.EqualTo(mesh.vertexCount));
                        stripe |= mesh.uv2.Any(v => Mathf.FloorToInt(v.x * 16) == 7);
                        count += mesh.GetIndexCount(0) / 3;
                        lowest = Mathf.Min(lowest, d.Filter.transform.position.y + mesh.bounds.min.y);
                    }
                    Assert.That(stripe, Is.True, $"Seat stripe {id}/{level}");
                    Assert.That(lowest, Is.EqualTo(-1).Within(.002f));
                    Assert.That(count, Is.LessThan(previous));
                    previous = count;
                }
                var sample = new UnitMotion { Time = .827f, Hit = .4f, GroundNormal = Vector3.up };
                model.Pose(sample);
                var rest = model.MovingParts.Select(t => t.localToWorldMatrix).ToArray();
                foreach (var fraction in new[] { 0f, .5f, 1f })
                {
                    model.PreviewCycle(fraction);
                    foreach (var d in model.Details)
                    {
                        var matrix = model.transform.worldToLocalMatrix * d.Filter.transform.localToWorldMatrix;
                        foreach (var mesh in new[] { d.Filter.sharedMesh, d.Simplified, d.Silhouette })
                            Assert.That(mesh.vertices.All(v => model.VisualBounds.Contains(matrix.MultiplyPoint3x4(v))),
                                Is.True, $"{id} {mesh.name} at {fraction}");
                    }
                }
                model.Pose(new UnitMotion { GroundNormal = new Vector3(.15f, 1, .1f).normalized, Death = 1 });
                model.Pose(sample);
                CollectionAssert.AreEqual(rest, model.MovingParts.Select(t => t.localToWorldMatrix).ToArray());
            }
            finally { Object.DestroyImmediate(model.gameObject); }
        }

        [Test]
        public void BayStrokesAreReversibleAndConfinedToStudies()
        {
            var core = Object.Instantiate(UnitAppearance.LoadStudies().OfType<CoreBaseAppearance>().Single());
            var factory = Object.Instantiate(UnitAppearance.LoadDefaults().OfType<UniversalFactoryAppearance>().Single());
            try
            {
                var original = factory.HoistTip.position;
                var beacon = core.Beacon.position;
                core.PreviewCycle(1);
                factory.PreviewCycle(1);
                Assert.That(core.Beacon.position.y, Is.GreaterThan(beacon.y));
                Assert.That(core.Dispatch.position.z, Is.GreaterThan(.9f));
                foreach (var door in new[] { core.WestDoor, core.EastDoor })
                {
                    float open = Mathf.Abs(door.Part.localPosition.x);
                    Assert.That(open - Mathf.Abs(door.Rest.x), Is.EqualTo(.249f).Within(.0001f));
                }
                Assert.That(factory.Exit.position.z, Is.GreaterThan(.9f));
                var stroke = factory.HoistTip.position - original;
                Assert.That(stroke.y, Is.EqualTo(-.073f).Within(.0001f));
                Assert.That(stroke.z, Is.GreaterThan(.38f));
                Assert.That(stroke.x, Is.GreaterThan(.34f));
                var ordinary = new UnitMotion { Time = 5, GroundNormal = Vector3.up, Speed = 1, Travel = 4 };
                factory.Pose(ordinary);
                core.Pose(ordinary);
                Assert.That(factory.HoistTip.position, Is.EqualTo(original));
                Assert.That(core.Beacon.position, Is.EqualTo(beacon));
                Assert.That(core.WestDoor.Part.localPosition, Is.EqualTo(core.WestDoor.Rest));
                Assert.That(core.EastDoor.Part.localPosition, Is.EqualTo(core.EastDoor.Rest));
            }
            finally
            {
                Object.DestroyImmediate(core.gameObject);
                Object.DestroyImmediate(factory.gameObject);
            }
        }

        [Test]
        public void EditorRepaintsSeatsAndKeepsTheUnregisteredCoreAtStudySize()
        {
            using var preview = new UnitArtPreview();
            var folder = Environment.GetEnvironmentVariable("ATLAS_M1A_CAPTURE");
            const int width = 512, height = 384;
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(width, height, 24);
            var pixels = new Texture2D(width, height, TextureFormat.RGB24, false);
            var sheet = string.IsNullOrEmpty(folder) ? null : new Texture2D(4 * width, 2 * height, TextureFormat.RGB24, false);
            try
            {
                int column = 0;
                foreach (ushort id in new ushort[] { 175, 108, 107, 109 })
                {
                    var first = Draw(id, 0, 0);
                    var other = Draw(id, 0, 4);
                    var active = Draw(id, 37, 4);
                    Assert.That(Different(first, other), Is.GreaterThan(200), $"Seat {id}");
                    Assert.That(Different(other, active), Is.GreaterThan(100), $"Pose {id}");
                    Assert.That(Different(Draw(id, 37, 0, true), Draw(id, 37, 4, true)), Is.Zero, $"Common {id}");
                    Assert.That(Different(first, Draw(id, 0, 0, fit: true)) == 0, Is.EqualTo(id == 175));
                    sheet?.SetPixels32(column, height, width, height, first);
                    sheet?.SetPixels32(column, 0, width, height, active);
                    column += width;
                }
                var engineer = Draw(106, 0, 0);
                preview.RenderSite(target, 37, 0, false);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                var site = pixels.GetPixels32();
                preview.RenderSite(target, 37, 4, false);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                Assert.That(Different(site, pixels.GetPixels32()), Is.GreaterThan(500));
                Assert.That(Different(engineer, Draw(106, 0, 0)), Is.Zero, "Studio rotation must not affect later poses");
                if (sheet != null)
                {
                    Directory.CreateDirectory(folder);
                    File.WriteAllBytes(Path.Combine(folder, "editor.png"), sheet.EncodeToPNG());
                    pixels.SetPixels32(site);
                    File.WriteAllBytes(Path.Combine(folder, "editor-site.png"), pixels.EncodeToPNG());
                }
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixels);
                if (sheet != null) Object.DestroyImmediate(sheet);
            }

            Color32[] Draw(ushort id, int tick, byte seat, bool neutral = false, bool fit = false)
            {
                preview.Render(id, target, tick, seat, neutral, simulationFit: fit);
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, width, height), 0, 0);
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

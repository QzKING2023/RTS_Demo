using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;
using Vessel = RtsDemo.Presentation.AtlasVesselStudyAppearance;
using Air = RtsDemo.Presentation.AtlasAircraftStudyAppearance;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasVesselArtTests
    {
        static T Spawn<T>(int id) where T : UnitAppearance =>
            Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/" + id).GetComponent<T>());

        [Test]
        public void DestroyerSampleRestoresPaintAndLightsOnlyTheFiringMount()
        {
            var ship = Spawn<Vessel>(114);
            try
            {
                ship.Place(Vector3.zero, 35);
                var keel = ship.Keel.position;
                var block = new MaterialPropertyBlock();
                var shot = new UnitMotion { Battlefield = true };
                shot.Additional.Add(new MountMotion { Fire = 1, AimDegrees = 45 });
                shot.Additional.Add(default);
                foreach (var sky in new[] { Daylight.Dawn, Daylight.Noon, Daylight.Afternoon, Daylight.Dusk, Daylight.Night })
                for (byte seat = 0; seat < 8; ++seat)
                foreach (bool silhouette in new[] { true, false })
                {
                    Phase2DestroyerSample.Apply(ship, UnitDetail.Lod0, 240, sky, seat, shot, silhouette);
                    Assert.That(ship.Keel.position, Is.EqualTo(keel));
                    foreach (var part in ship.SeatRegions)
                    {
                        part.GetPropertyBlock(block);
                        Assert.That(block.GetVector("_SeatColor"), Is.EqualTo((Vector4)UnitSeatColor.FromSeat(seat).Value));
                        Assert.That(block.GetFloat("_RtsCutterSilhouette"), Is.EqualTo(silhouette ? 1f : 0f));
                        Assert.That(block.GetFloat("_RtsLampBoost"), Is.EqualTo(
                            SpectatorDaylight.LampBoost(!silhouette && sky == Daylight.Night, false, 0)));
                        Assert.That(part.shadowCastingMode, Is.EqualTo(silhouette ?
                            UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On));
                        if (silhouette) Assert.That(block.GetVector("_VisualParams"), Is.EqualTo(new Vector4(1, 0, 0, 0)));
                    }
                }

                Vector4 State(string name)
                {
                    ship.SeatRegions.Single(r => r.name == name).GetPropertyBlock(block);
                    return block.GetVector("_RtsCutterState");
                }
                Assert.That(State("Barrel").z, Is.EqualTo(1f));
                Assert.That(State("AAElev").z, Is.Zero);
                Assert.That(State("Hull"), Is.EqualTo(new Vector4(1, 0, 0, 0)));
                shot.Additional[0] = default;
                shot.Additional[1] = new MountMotion { Fire = 1 };
                ship.Pose(shot);
                Assert.That(State("Barrel").z, Is.Zero);
                Assert.That(State("AAElev").z, Is.EqualTo(1f));
                // 同样强度的反潜与受击连续出现时也要更新缓存。两者同时发生时保留舷侧。
                for (uint number = 1; number <= 4; number++)
                {
                    ship.Pose(new UnitMotion { Battlefield = true, ShotNumber = number, Fire = 1 });
                    float side = Mathf.Sign(ship.Muzzle(0, 0).localPosition.x);
                    Assert.That(State("Hull"), Is.EqualTo(new Vector4(1, 0, 0, side)));
                    Assert.That(State("AAElev"), Is.EqualTo(new Vector4(1, 0, 0, 0)));
                    ship.Pose(new UnitMotion { Battlefield = true, ShotNumber = number, Fire = 1, Hit = .5f });
                    Assert.That(State("Hull"), Is.EqualTo(new Vector4(1, .5f, 0, side)));
                }
                ship.Pose(new UnitMotion { Battlefield = true, Hit = 1 });
                Assert.That(State("Hull"), Is.EqualTo(new Vector4(1, 1, 0, 0)));
                Assert.That(State("Barrel"), Is.EqualTo(new Vector4(1, 0, 0, 0)));
                ship.Pose(new UnitMotion { Battlefield = true });
                Assert.That(State("Hull"), Is.EqualTo(new Vector4(1, 0, 0, 0)));
            }
            finally { Object.DestroyImmediate(ship.gameObject); }
        }

        [Test]
        public void ShipyardAndMatchesShareAllEightVessels()
        {
            ushort[] ids = { 114, 117, 142, 143, 144, 119, 104, 120 };
            CollectionAssert.AreEquivalent(ids,
                UnitAppearance.LoadStudies().OfType<Vessel>().Select(a => a.UnitId));
            CollectionAssert.AreEquivalent(ids, UnitAppearance.LoadDefaults().Select(m => m.UnitId).Where(ids.Contains));
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            CollectionAssert.AreEquivalent(ids, catalog.Definitions
                .Select(d => d.UnitId).Where(ids.Contains));
            foreach (var id in ids) Assert.That(Resources.Load<GameObject>("UnitAppearances/" + id), Is.Null);
            using var inspector = new UnitArtPreview();
        }

        [TestCase(114, "v03-p02", 1, .9f, .148f, 8, 32)]
        [TestCase(117, "v03-p01", 2, 1.2f, .21f, 9, 35)]
        [TestCase(142, "v03-p01", 3, 1.6f, .279f, 19, 45)]
        [TestCase(143, "v02-p01", 2, 1.7f, .279f, 6, 16)]
        [TestCase(144, "v02-p01", 3, 2.1f, .349f, 20, 27)]
        [TestCase(119, "v02-p01", 3, 2.3f, .387f, 17, 26)]
        [TestCase(104, "v03-p01", 2, .85f, 0f, 7, 17)]
        [TestCase(120, "v03-p01", 3, 1.1f, 0f, 8, 23)]
        public void AbsoluteRigAndImportAreStableAtEveryDetail(int id, string version, int tier,
            float radius, float draft, int parts, int sockets)
        {
            var ship = Spawn<Vessel>(id);
            try
            {
                Assert.That(ship.FinishVersion, Is.EqualTo(version));
                Assert.That(ship.DesignVersion, Is.EqualTo(version.Split('-')[0]));
                Assert.That(ship.Tier, Is.EqualTo(tier));
                Assert.That(ship.StudyRadius, Is.EqualTo(radius).Within(.00001f));
                Assert.That(ship.Draft, Is.EqualTo(draft).Within(.00001f));
                Assert.That(ship.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(ship.transform.rotation, Is.EqualTo(Quaternion.identity));
                Assert.That(ship.transform.position, Is.EqualTo(Vector3.zero));
                Assert.That(ship.Keel.position.y, Is.EqualTo(-1).Within(.001f));
                Assert.That(ship.Bow.position.z - ship.Stern.position.z, Is.EqualTo(ship.Length / radius).Within(.001f));
                Assert.That(ship.Sockets.Select(t => t.name).Distinct().Count(), Is.EqualTo(sockets));
                Assert.That(ship.GetComponentsInChildren<Transform>().Length, Is.EqualTo(1 + parts + sockets));
                Assert.That(ship.Details.Length, Is.EqualTo(parts));
                Assert.That(ship.SeatRegions.Length, Is.EqualTo(parts));
                Assert.That(ship.Gestures.Length, Is.EqualTo(parts - 1));
                Assert.That(ship.SeatRegions.Select(r => r.sharedMaterial).Distinct().Count(), Is.EqualTo(1));
                var mat = ship.SeatRegions[0].sharedMaterial;
                Assert.That(mat.GetTexture("_Occlusion").width, Is.EqualTo(2048));
                for (byte seat = 0; seat < 9; seat++)
                {
                    Vector4 tint = UnitSeatColor.FromSeat((byte)(seat % 8), seat == 8).Value;
                    ship.SetColors(tint, new Vector4(1, 0, 0, 0));
                    var block = new MaterialPropertyBlock();
                    foreach (var r in ship.SeatRegions)
                    {
                        r.GetPropertyBlock(block);
                        Assert.That(block.GetVector("_SeatColor"), Is.EqualTo(tint));
                    }
                }
                Matrix4x4[] Matrices() => ship.MovingParts.Select(t => t.localToWorldMatrix).ToArray();
                var neutral = Matrices();
                ship.Preview(1, UnitDetail.Lod0);
                var active = Matrices();
                CollectionAssert.AreNotEqual(neutral, active);
                long last = long.MaxValue;
                foreach (var level in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                {
                    ship.Preview(1, level);
                    CollectionAssert.AreEqual(active, Matrices());
                    ship.Preview(0, level);
                    CollectionAssert.AreEqual(neutral, Matrices());
                    long count = 0;
                    bool seat = false, bevel = false;
                    float bottom = float.PositiveInfinity;
                    foreach (var part in ship.Details)
                    {
                        var mesh = part.Filter.sharedMesh;
                        Assert.That(mesh.isReadable && mesh.subMeshCount == 1 && mesh.vertexCount > 0, mesh.name);
                        Assert.That(mesh.uv.Length == mesh.vertexCount && mesh.uv2.Length == mesh.vertexCount, mesh.name);
                        Assert.That(mesh.normals.Length == mesh.vertexCount && mesh.normals.All(n => n.sqrMagnitude > .96f));
                        Assert.That(mesh.uv2.All(uv => uv.x is > 0 and < .875f &&
                            (level == UnitDetail.Lod0 ? uv.y == 1 || uv.y == 2 : uv.y == 0)), mesh.name);
                        seat |= mesh.uv2.Any(uv => Mathf.FloorToInt(uv.x * 16) == 7);
                        bevel |= mesh.uv2.Any(uv => uv.y == 2);
                        count += mesh.GetIndexCount(0) / 3;
                        bottom = Mathf.Min(bottom, part.Filter.transform.position.y + mesh.bounds.min.y);
                    }
                    Assert.That(bottom, Is.EqualTo(-1).Within(.0011f));
                    Assert.That(count, Is.LessThan(last));
                    Assert.That(seat, Is.True);
                    Assert.That(bevel, Is.EqualTo(level == UnitDetail.Lod0));
                    last = count;
                    for (int j = 0; j <= 8; j++)
                    {
                        ship.Preview(j / 8f, level);
                        foreach (var part in ship.Details)
                        {
                            var matrix = part.Filter.transform.localToWorldMatrix;
                            foreach (var v in part.Filter.sharedMesh.vertices)
                                if (!ship.VisualBounds.Contains(matrix.MultiplyPoint3x4(v)))
                                    Assert.Fail($"Out of bounds {id}/{part.Filter.name}/{level}/{j}.");
                        }
                    }
                }
                Assert.Throws<ArgumentOutOfRangeException>(() => ship.Preview(0, UnitDetail.Symbol));
                var sea = new Vector3(10, 3, 4);
                ship.Preview(0, UnitDetail.Lod0);
                ship.Place(sea, 123);
                var datum = ship.Sockets.Single(t => t.name == (draft > 0 ? "Waterline" : "Axis"));
                Assert.That(Vector3.Distance(datum.position, sea - ship.Depth * Vector3.up), Is.LessThan(.001f));
                Assert.That(ship.Keel.position.y,
                    Is.EqualTo(sea.y - (draft > 0 ? draft : ship.Depth + ship.Height / 2)).Within(.001f));
            }
            finally { Object.DestroyImmediate(ship.gameObject); }
        }


        [Test]
        public void ShipyardDrawsAllEightAndRestoresTheAircraftBetweenPreviews()
        {
            using var preview = new UnitArtPreview();
            var old = RenderTexture.active;
            var target = RenderTexture.GetTemporary(448, 320, 24);
            var pixels = new Texture2D(448, 320, TextureFormat.RGB24, false);
            try
            {
                Color32[] Frame()
                {
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    var rgb = pixels.GetPixels32();
                    Assert.That(rgb.Any(p => p.r > 248 && p.g < 6 && p.b > 248), Is.False);
                    return rgb;
                }
                foreach (ushort id in new ushort[] { 114, 117, 142, 143, 144, 119, 104, 120 })
                {
                    preview.RenderVessel(id, target, 0, 0, false, UnitDetail.Lod0);
                    var baseImage = Frame();
                    preview.RenderVessel(id, target, 0, 4, false, UnitDetail.Lod0);
                    var alternate = Frame();
                    Assert.That(baseImage.Zip(alternate, (a, b) => a.r != b.r || a.g != b.g || a.b != b.b)
                        .Count(different => different), Is.GreaterThan(12), id.ToString());
                    preview.RenderVessel(id, target, 45, 4, false, UnitDetail.Lod2);
                    CollectionAssert.AreNotEqual(alternate, Frame());
                    if (id is not (143 or 144)) continue;
                    var air = (ushort)(id == 143 ? 131 : 138);
                    preview.RenderVessel(id, target, 0, 0, false, UnitDetail.Lod0, 1, false);
                    CollectionAssert.AreNotEqual(baseImage, Frame());
                    preview.RenderAircraft(air, null, target, 0, 0, false, UnitDetail.Lod0);
                    var independent = Frame();
                    preview.RenderVessel(id, target, 11, 4, false, UnitDetail.Lod1);
                    preview.RenderAircraft(air, null, target, 0, 0, false, UnitDetail.Lod0);
                    CollectionAssert.AreEqual(independent, Frame());
                }
            }
            finally
            {
                RenderTexture.active = old;
                Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [TestCase(114, 4)]
        [TestCase(117, 6)]
        [TestCase(142, 6)]
        public void DestroyersHaveDeckLaunchersAndTwoPassages(int id, int count)
        {
            var ship = Spawn<Vessel>(id);
            try
            {
                ship.Place(Vector3.zero);
                var tubes = ship.Sockets.Where(t => t.name.StartsWith("Tube.", StringComparison.Ordinal)).ToArray();
                Assert.That(tubes.Length, Is.EqualTo(count));
                Assert.That(tubes.All(t => t.position.y > 0));
                Assert.That(ship.BridgeEye.position.y, Is.GreaterThan(0));
                foreach (var flank in new[] { "L", "R" })
                {
                    var pass = ship.Sockets.Where(t => t.name.StartsWith("Pass." + flank, StringComparison.Ordinal)).ToArray();
                    Assert.That(pass.Length, Is.GreaterThanOrEqualTo(2));
                    Assert.That(pass.All(t => t.position.y > 0));
                }
            }
            finally { Object.DestroyImmediate(ship.gameObject); }
        }

        [Test]
        public void IroncladCarriesNineMuzzlesOnThreeMounts()
        {
            var ship = Spawn<Vessel>(119);
            try
            {
                foreach (var name in new[] { "A", "B", "Y" })
                {
                    var tips = ship.Sockets.Where(t => t.name.StartsWith(name + ".Muzzle.", StringComparison.Ordinal)).ToArray();
                    Assert.That(tips.Length, Is.EqualTo(3));
                    Assert.That(tips.Select(t => t.position).Distinct().Count(), Is.EqualTo(3));
                }
            }
            finally { Object.DestroyImmediate(ship.gameObject); }
        }

        [TestCase(143, 131)]
        [TestCase(144, 138)]
        public void EmbarkedAircraftFollowTheDeckLineAtTheReviewedDisplaySize(int id, int aircraft)
        {
            var carrier = Spawn<Vessel>(id);
            var air = Spawn<Air>(aircraft);
            var independent = Spawn<Air>(aircraft);
            try
            {
                carrier.Place(new Vector3(5, 3, -7), 214);
                Assert.That(carrier.ParkedAircraft, Is.EqualTo(aircraft));
                Assert.That(carrier.ParkScale, Is.EqualTo(.55f));
                float size = air.StudyRadius * .55f;
                foreach (float step in new[] { 0f, .5f, 1f })
                {
                    carrier.Preview(0, UnitDetail.Lod0);
                    carrier.Embark(air, UnitDetail.Lod0, step);
                    var spot = Vector3.Lerp(carrier.Stop.position, carrier.Launch.position, step);
                    var expected = spot + Vector3.up * (size + (step == 0 ? .022f : .040f));
                    Assert.That(Vector3.Distance(air.transform.position, expected), Is.LessThan(.0001f));
                    var lane = (carrier.Launch.position - carrier.Approach.position).normalized;
                    Assert.That(Vector3.Dot(air.transform.forward, lane), Is.GreaterThan(.999f));
                    Assert.That(air.transform.localScale, Is.EqualTo(Vector3.one * size));
                }
                Assert.That(independent.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(independent.StudyRadius, Is.EqualTo(air.StudyRadius));
            }
            finally
            {
                Object.DestroyImmediate(independent.gameObject);
                Object.DestroyImmediate(air.gameObject);
                Object.DestroyImmediate(carrier.gameObject);
            }
        }

        // Intersect an axial sight line with the imported shutter triangles, including back faces.
        static bool OccludedByDoor(Vessel ship, Transform port)
        {
            foreach (var detail in ship.Details)
            {
                var t = detail.Filter.transform;
                if (!t.name.StartsWith("Shutter", StringComparison.Ordinal)) continue;
                var mesh = detail.Filter.sharedMesh;
                var vs = mesh.vertices;
                var tris = mesh.triangles;
                Vector3 Vertex(int i) => t.TransformPoint(vs[tris[i]]) - port.position;
                for (int i = 0; i < tris.Length; i += 3)
                {
                    var a = Vertex(i);
                    var b = Vertex(i + 1);
                    var c = Vertex(i + 2);
                    float s = Vector3.Cross(b, c).z, u = Vector3.Cross(c, a).z, v = Vector3.Cross(a, b).z;
                    float d = s + u + v;
                    if (Mathf.Abs(d) < 1e-10f) continue;
                    if (s / d < -.0001f || u / d < -.0001f || v / d < -.0001f) continue;
                    if ((s * a.z + u * b.z + v * c.z) / d > 0) return true;
                }
            }
            return false;
        }

        [TestCase(104, 2.5f, 4)]
        [TestCase(120, 9f, 6)]
        public void SubmergedAxisPropulsorPortVisibilityAndDorsalCover(int id, float depth, int count)
        {
            var ship = Spawn<Vessel>(id);
            try
            {
                ship.Place(Vector3.zero);
                Assert.That(ship.Center.position.y, Is.EqualTo(-depth).Within(.001f));
                var ports = ship.Sockets.Where(s => s.name.StartsWith("Port.", StringComparison.Ordinal)).ToArray();
                Assert.That(ports.Length, Is.EqualTo(count));
                Assert.That(ship.Sockets.Count(t => t.name.StartsWith("Tube.", StringComparison.Ordinal)), Is.EqualTo(count));
                Assert.That(ship.MovingParts.Single(t => t.name.StartsWith("Jet", StringComparison.Ordinal)).name, Is.EqualTo("JetC"));
                Assert.That(ship.Sockets.Single(t => t.name == "Wake.C").position.z, Is.LessThan(ship.Stern.position.z));
                Assert.That(ship.Sockets.Count(t => t.name == "Strategic"), Is.EqualTo(id == 120 ? 1 : 0));
                Assert.That(ship.MovingParts.Any(t => t.name == "Hatch"), Is.EqualTo(id == 120));
                foreach (var lod in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                {
                    ship.Preview(0, lod);
                    foreach (var port in ports) Assert.That(OccludedByDoor(ship, port), Is.True, port.name + "/" + lod);
                    ship.Preview(1, lod);
                    foreach (var port in ports) Assert.That(OccludedByDoor(ship, port), Is.False, port.name + "/" + lod);
                    if (id == 120)
                    {
                        var edge = ship.Sockets.Single(t => t.name == "DoorEnd");
                        var center = ship.Sockets.Single(t => t.name == "Strategic");
                        Assert.That(edge.position.y, Is.GreaterThan(center.position.y + .11f));
                    }
                }
            }
            finally { Object.DestroyImmediate(ship.gameObject); }
        }
    }
}

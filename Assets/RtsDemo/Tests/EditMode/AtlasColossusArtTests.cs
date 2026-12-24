using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using RtsDemo.Editor;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using Object = UnityEngine.Object;
using Study = RtsDemo.Presentation.AtlasColossusStudyAppearance;

namespace RtsDemo.Tests.EditMode
{
    public sealed class AtlasColossusArtTests
    {
        static Study Spawn() => Object.Instantiate(Resources.Load<GameObject>("UnitArtStudies/122").GetComponent<Study>());

        [Test]
        public void CanalCrestFitsBothEndsOfEveryTrackAndClearsTheBelly()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            Assert.IsTrue(catalog.Value.TryGetById(122, out var def));
            var blueprint = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(blueprint, Unity.Collections.Allocator.Persistent);
            ref var map = ref blob.Value;
            var unit = Spawn();
            try
            {
                foreach (bool northeast in new[] { false, true })
                foreach (int lane in new[] { 108, 120 })
                {
                    var point = new float2(146, lane);
                    if (northeast) point = (float2)map.HeightField.Size - point;
                    var pose = new UnitPose { Position = point, HeadingRadians = (northeast ? 1 : -1) * math.PI * .5f };
                    Assert.IsTrue(MovementSupport.TryGet(ref map, def, pose, out var support) && support.Allowed);
                    Assert.That(support.Height, Is.EqualTo(2.85f).Within(.0001f));
                    Quaternion rotation = MovementSupport.Rotation(pose.HeadingRadians, support.Normal);
                    Vector3 root = new Vector3(point.x, support.Height, point.y) + rotation * Vector3.up * def.ChassisRadius;
                    unit.transform.localScale = Vector3.one * def.ChassisRadius;
                    unit.transform.SetPositionAndRotation(root, rotation);
                    unit.Apply(new Study.PoseInput { Travel = 38 }, UnitDetail.Lod0);
                    Vector3 muzzle = unit.FrontLeft.Muzzles[0].position;
                    unit.FitLanding(ref map.HeightField);
                    unit.FitLanding(ref map.HeightField);
                    Assert.That(unit.transform.position, Is.EqualTo(root));
                    Assert.That(unit.FrontLeft.Muzzles[0].position, Is.EqualTo(muzzle));
                    foreach (var track in unit.Tracks)
                    {
                        CheckContact(track, ref map.HeightField, -1);
                        CheckContact(track, ref map.HeightField, 1);
                        CheckContact(track.transform.parent.GetComponent<MeshFilter>(), ref map.HeightField, 0);
                    }

                    // 两条纵梁和生产舱底板横跨坡顶。整个网格都必须处在过坡顶、平行车底的平面上方。
                    foreach (var part in new[] { unit.Ground.parent, unit.Ramp.parent })
                    {
                        var bounds = part.GetComponent<MeshFilter>().sharedMesh.bounds;
                        Vector3 bottom = part.TransformPoint(bounds.min);
                        Assert.That(Vector3.Dot(bottom - new Vector3(point.x, 4, point.y), unit.transform.up),
                            Is.InRange(0f, .05f), part.name);
                    }
                }
            }
            finally { Object.DestroyImmediate(unit.gameObject); }
        }

        static void CheckContact(MeshFilter part, ref TerrainHeightField field, int end)
        {
            float gap = float.PositiveInfinity;
            foreach (var vertex in part.sharedMesh.vertices)
            {
                if (end != 0 && vertex.z * end < .45f) continue;
                var world = part.transform.TransformPoint(vertex);
                if (!field.TryHeight(new float2(world.x, world.z), out float ground))
                    Assert.Fail(part.name);
                gap = Mathf.Min(gap, world.y - ground);
            }
            if (end == 0) Assert.That(gap, Is.GreaterThanOrEqualTo(0), part.name);
            else Assert.That(gap, Is.InRange(-.005f, .015f), part.name);
        }

        [Test]
        public void CanalSuspensionRestoresSharedMeshesAndJointsOnFlatAndLegacyGround()
        {
            var blueprint = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(blueprint, Unity.Collections.Allocator.Persistent);
            var unit = Spawn();
            try
            {
                var frame = unit.Ground.parent.GetComponent<MeshFilter>();
                var floor = unit.Ramp.parent.GetComponent<MeshFilter>();
                var rest = unit.Tracks.Select(track => track.transform.parent.localPosition).ToArray();
                var hinge = unit.Ramp.localPosition;
                var oldMap = new MapBlueprint(new int2(1), 4, MapElevations.Default, MapSymmetry.MirrorX,
                    new[] { new MapCell(RtsDemo.Core.ElevationTier.Plains) }, Array.Empty<int2>());
                using var legacy = MapBlueprintBlob.Create(oldMap, Unity.Collections.Allocator.Persistent);
                foreach (var detail in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                {
                    unit.Apply(default, detail);
                    var hullMesh = frame.sharedMesh;
                    var floorMesh = floor.sharedMesh;
                    unit.Place(new Vector3(146, 2.85f, 108), -90);
                    unit.transform.RotateAround(unit.Ground.position, Vector3.forward, -14.706f);
                    unit.FitLanding(ref blob.Value.HeightField);
                    Assert.That(frame.sharedMesh, Is.Not.SameAs(hullMesh));
                    Assert.That(floor.sharedMesh, Is.Not.SameAs(floorMesh));
                    if (detail == UnitDetail.Lod1) unit.FitLanding(ref legacy.Value.HeightField);
                    else
                    {
                        unit.transform.SetPositionAndRotation(new Vector3(138, 8, 108), Quaternion.Euler(0, -90, 0));
                        unit.FitLanding(ref blob.Value.HeightField);
                    }
                    Assert.That(frame.sharedMesh, Is.SameAs(hullMesh));
                    Assert.That(floor.sharedMesh, Is.SameAs(floorMesh));
                    Assert.That(unit.Ramp.localPosition, Is.EqualTo(hinge));
                    Assert.That(unit.Ramp.localScale, Is.EqualTo(Vector3.one));
                    for (int i = 0; i < rest.Length; i++)
                    {
                        Assert.That(unit.Tracks[i].transform.parent.localPosition, Is.EqualTo(rest[i]));
                        Assert.That(unit.Tracks[i].transform.parent.localRotation, Is.EqualTo(Quaternion.identity));
                    }
                }
            }
            finally { Object.DestroyImmediate(unit.gameObject); }
        }

        [Test]
        public void ColossusSampleRestoresPaintAndLightsOnlyVisibleGuns()
        {
            var unit = Spawn();
            try
            {
                unit.Place(Vector3.zero, 35);
                var ground = unit.Ground.position;
                var block = new MaterialPropertyBlock();
                var shot = new UnitMotion { Battlefield = true, Fire = 1, AimDegrees = 35 };
                foreach (var sky in new[] { Daylight.Dawn, Daylight.Noon, Daylight.Afternoon, Daylight.Dusk, Daylight.Night })
                for (byte seat = 0; seat < 8; seat++)
                foreach (bool silhouette in new[] { true, false })
                {
                    Phase2ColossusSample.Apply(unit, UnitDetail.Lod0, 240, sky, seat, shot, silhouette);
                    Assert.That(unit.Ground.position, Is.EqualTo(ground));
                    foreach (var part in unit.SeatRegions)
                    {
                        part.GetPropertyBlock(block);
                        Assert.That(block.GetVector("_SeatColor"), Is.EqualTo((Vector4)UnitSeatColor.FromSeat(seat).Value));
                        Assert.That(block.GetFloat("_RtsColossusSilhouette"), Is.EqualTo(silhouette ? 1f : 0f));
                        Assert.That(block.GetFloat("_RtsLampBoost"), Is.EqualTo(
                            SpectatorDaylight.LampBoost(!silhouette && sky == Daylight.Night, false, 1)));
                        Assert.That(part.shadowCastingMode, Is.EqualTo(silhouette ?
                            UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On));
                        var ink = silhouette ? Vector2.zero : StrategicZoomController.OutlineFor(UnitDetail.Lod0, 240);
                        Assert.That(block.GetVector("_VisualParams"), Is.EqualTo(new Vector4(1, 0, ink.x, ink.y)));
                    }
                }

                Vector4 State(Transform pivot)
                {
                    pivot.GetComponent<Renderer>().GetPropertyBlock(block);
                    return block.GetVector("_RtsColossusState");
                }
                var mounts = new[] { unit.FrontLeft, unit.FrontRight, unit.RearLeft, unit.RearRight, unit.LeftAA, unit.RightAA };
                for (int i = 0; i < mounts.Length; i++)
                {
                    if (i > 0)
                    {
                        shot = new UnitMotion { Battlefield = true };
                        for (int j = 1; j < i; j++) shot.Additional.Add(default);
                        shot.Additional.Add(new MountMotion { Fire = 1, ShotNumber = 2 });
                        unit.Pose(shot);
                    }
                    for (int j = 0; j < mounts.Length; j++)
                    {
                        Assert.That(State(mounts[j].Slide).z, Is.EqualTo(i == j && i < 4 ? 1f : 0f));
                        if (j >= 4) Assert.That(State(mounts[j].OtherSlide).z, Is.EqualTo(i == j ? 1f : 0f));
                    }
                    Assert.That(State(unit.Ramp), Is.EqualTo(new Vector4(1, 1, 0, 0)));
                }
                shot.TransportPose = true;
                shot.BayDoor = shot.BayRoof = 1;
                unit.Pose(shot);
                Assert.That(State(unit.RightAA.OtherSlide), Is.EqualTo(new Vector4(1, 0, 0, 0)));
                Assert.That(unit.Ramp.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(unit.LeafL.localPosition, Is.EqualTo(unit.LeftClosed));
                unit.Pose(new UnitMotion { Battlefield = true, BayDoor = 1, BayRoof = 1, Working = true });
                Assert.That(State(unit.Ramp), Is.EqualTo(new Vector4(1, 0, 0, 0)));
                unit.Pose(new UnitMotion { Battlefield = true, Hit = .5f });
                Assert.That(State(unit.Ramp), Is.EqualTo(new Vector4(1, .5f, 0, 0)));
                var hull = unit.SeatRegions.Single(r => r.name == "Hull").transform;
                var plant = unit.SeatRegions.Single(r => r.name == "Plant").transform;
                Assert.That(State(hull).w, Is.EqualTo(.5f));
                Assert.That(State(plant).w, Is.InRange(.01f, .49f));
                Assert.That(State(unit.FrontLeft.Slide).w, Is.Zero);
                unit.Pose(new UnitMotion { Battlefield = true, Fire = .5f });
                Assert.That(State(hull).w, Is.Zero);
                Assert.That(State(unit.FrontLeft.Slide).z, Is.EqualTo(.5f));
            }
            finally { Object.DestroyImmediate(unit.gameObject); }
        }

        [Test]
        public void BakedColossusMountsMatchTheRestingPrefab()
        {
            var model = Resources.Load<GameObject>("UnitArtStudies/122").GetComponent<Study>();
            var mounts = new[] { model.FrontLeft, model.FrontRight, model.RearLeft, model.RearRight, model.LeftAA, model.RightAA };
            Assert.That(ColossusMounts.BodyHeight, Is.EqualTo(model.Height));
            Assert.That(ColossusMounts.Count, Is.EqualTo(mounts.Length));
            for (int i = 0; i < mounts.Length; i++)
            {
                var mount = mounts[i];
                var baked = ColossusMounts.Get(i);
                Vector3 muzzle = mount.Muzzles.Length == 3 ? mount.Muzzles[1].position :
                    (mount.Muzzles[0].position + mount.Muzzles[1].position) * .5f;
                Check(baked.Ring, mount.Ring.position - model.Ground.position);
                Check(baked.TrunnionOffset, mount.Trunnion.position - mount.Ring.position);
                Check(baked.MuzzleOffset, muzzle - mount.Trunnion.position);
            }

            void Check(Vector3 offset, Vector3 delta) =>
                Assert.That(Vector3.Distance(offset, delta * model.StudyRadius), Is.LessThan(.00001f));
        }

        [Test]
        public void MatchAndArtWindowUseTheReviewedColossusAtItsOfficialScale()
        {
            Assert.That(UnitAppearance.LoadStudies().OfType<Study>().Single().UnitId, Is.EqualTo(122));
            var model = UnitAppearance.LoadDefaults().OfType<Study>().Single();
            Assert.That(model.UnitId, Is.EqualTo(122));
            Assert.That(model.FinishVersion, Is.EqualTo("v03-p02"));
            Assert.That(Resources.Load<GameObject>("UnitAppearances/122"), Is.Null);
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog.Definitions.Single(d => d.UnitId == 122).Chassis.ChassisRadius, Is.EqualTo(4).Within(.001));
            using var inspector = new UnitArtPreview();
        }

        [Test]
        public void ArtWindowCanReturnFromOtherStudiesAndDisplaysEveryMotionAndFinish()
        {
            using var preview = new UnitArtPreview();
            var old = RenderTexture.active;
            var target = RenderTexture.GetTemporary(480, 320, 24);
            var pixels = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                Color32[] Read()
                {
                    RenderTexture.active = target;
                    pixels.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                    var rgb = pixels.GetPixels32();
                    Assert.That(rgb.Any(p => p.r > 248 && p.g < 6 && p.b > 248), Is.False);
                    return rgb;
                }
                void Draw(Study.Study mode, byte seat = 0, UnitDetail detail = UnitDetail.Lod0)
                    => preview.RenderColossus(target, .381f, seat, false, detail, mode);
                Draw(Study.Study.Formation);
                var formation = Read();
                Draw(Study.Study.Formation, 4);
                Assert.That(formation.Zip(Read(), (a, b) => !a.Equals(b)).Count(c => c), Is.GreaterThan(100));
                foreach (Study.Study mode in Enum.GetValues(typeof(Study.Study)))
                {
                    Draw(mode);
                    var reference = Read();
                    if (mode == Study.Study.Sealed || mode == Study.Study.Launch)
                        CollectionAssert.AreNotEqual(formation, reference);
                    foreach (var detail in new[] { UnitDetail.Lod1, UnitDetail.Lod2 })
                    {
                        Draw(mode, 0, detail);
                        CollectionAssert.AreNotEqual(reference, Read());
                    }
                    preview.RenderVessel(114, target, 12, 4, false, UnitDetail.Lod0);
                    Draw(mode);
                    CollectionAssert.AreEqual(reference, Read());
                }
            }
            finally
            {
                RenderTexture.active = old;
                Object.DestroyImmediate(pixels);
                RenderTexture.ReleaseTemporary(target);
            }
        }

        [Test]
        public void ThreeLevelsKeepTheSameOriginMaterialAndWorkingJoints()
        {
            var unit = Spawn();
            try
            {
                Assert.That(unit.StudyRadius, Is.EqualTo(4));
                Assert.That(unit.Height, Is.EqualTo(5.72f));
                Assert.That(unit.DesignVersion, Is.EqualTo("v03"));
                Assert.That(unit.transform.localScale, Is.EqualTo(Vector3.one));
                Assert.That(unit.transform.position, Is.EqualTo(Vector3.zero));
                Assert.That(unit.Details.Length, Is.EqualTo(40));
                Assert.That(unit.MovingParts.Distinct().Count(), Is.EqualTo(40));
                Assert.That(unit.SeatRegions.Length, Is.EqualTo(40));
                Assert.That(unit.Sockets.Select(s => s.name).Distinct().Count(), Is.EqualTo(32));
                var mat = unit.SeatRegions.Select(r => r.sharedMaterial).Distinct().Single();
                Assert.That(mat.GetTexture("_Occlusion").width, Is.EqualTo(2048));
                Assert.That(unit.Ground.position.y, Is.EqualTo(-1).Within(1e-5));
                Assert.That(unit.Crown.position.y, Is.EqualTo(.43f).Within(1e-5));
                var basePositions = unit.MovingParts.Select(t => t.localPosition).ToArray();
                for (int i = 0; i < 3; i++)
                {
                    unit.Apply(default, (UnitDetail)(i + 1));
                    CollectionAssert.AreEqual(basePositions, unit.MovingParts.Select(t => t.localPosition).ToArray());
                    long triangles = 0;
                    float min = float.MaxValue, max = float.MinValue;
                    bool seat = false, light = false;
                    foreach (var d in unit.Details)
                    {
                        var mesh = d.Filter.sharedMesh;
                        Assert.That(mesh.isReadable && mesh.subMeshCount == 1);
                        Assert.That(mesh.name, Is.EqualTo(d.Filter.name + "_" + i));
                        Assert.That(mesh.uv2.Length, Is.EqualTo(mesh.vertexCount));
                        Assert.That(mesh.uv.Length, Is.EqualTo(mesh.vertexCount));
                        Assert.That(mesh.normals.All(n => n.sqrMagnitude > .98f));
                        foreach (var uv in mesh.uv2)
                        {
                            seat |= Mathf.FloorToInt(uv.x * 16) == 7;
                            light |= Mathf.FloorToInt(uv.x * 16) == 10;
                        }
                        min = Mathf.Min(min, mesh.bounds.min.y + d.Filter.transform.position.y);
                        max = Mathf.Max(max, mesh.bounds.max.y + d.Filter.transform.position.y);
                        triangles += mesh.GetIndexCount(0) / 3;
                        if (d.Filter.name.StartsWith("Tread", StringComparison.Ordinal) && i < 2)
                            Assert.That(mesh.uv3.Select(v => Mathf.FloorToInt(v.x * 64)).Distinct().Count(), Is.EqualTo(44));
                    }
                    Assert.That(min, Is.EqualTo(-1).Within(.002));
                    Assert.That(max, Is.EqualTo(.43f).Within(.002));
                    Assert.That(seat && light, Is.True);
                    Assert.That(triangles, Is.InRange(new[] {40000, 10000, 2000}[i], new[] {80000, 20000, 4000}[i]));
                }
            }
            finally { Object.DestroyImmediate(unit.gameObject); }
        }

        [TestCase(UnitDetail.Lod0)]
        [TestCase(UnitDetail.Lod1)]
        [TestCase(UnitDetail.Lod2)]
        public void SixMountsSixteenMuzzlesAndHatchReturnExactlyAfterSeeking(UnitDetail level)
        {
            var unit = Spawn();
            try
            {
                var plane = new Vector3(12, 1.5f, -10);
                unit.Place(plane, 41);
                Assert.That(Vector3.Distance(unit.Ground.position, plane), Is.LessThan(.00001));
                Assert.That(unit.Crown.position.y - plane.y, Is.EqualTo(5.72f).Within(.0001));
                var mounts = new[] { unit.FrontLeft, unit.FrontRight, unit.RearLeft, unit.RearRight, unit.LeftAA, unit.RightAA };
                var muzzle = mounts.SelectMany(b => b.Muzzles).ToArray();
                Assert.That(muzzle.Distinct().Count(), Is.EqualTo(16));
                Assert.That(unit.EffectOrigin, Is.SameAs(unit.FrontLeft.Muzzles[1]));
                var p = new Study.PoseInput { FL = new Study.Aim(-35, 8), FR = new Study.Aim(96, -3),
                    RL = new Study.Aim(179, 7), RR = new Study.Aim(-105, 17),
                    LeftAA = new Study.Aim(9, 30), RightAA = new Study.Aim(83, 65), Door = 1, Roof = 1, Trolley = .5f };
                unit.Apply(p, level);
                var before = muzzle.Select(x => x.position).ToArray();
                Assert.That(unit.Ramp.TransformPoint(0, 1.472f / 4, 0).y - plane.y, Is.InRange(0f, .02f));
                Assert.That(Quaternion.Angle(unit.Hatch.localRotation, Quaternion.Euler(-90, 0, 0)), Is.LessThan(.01));
                Assert.That(Vector3.Distance(unit.LeafL.localPosition, unit.LeftClosed) * 4, Is.EqualTo(.866f).Within(.0001));
                p.FL = new Study.Aim(-35, 8, 1);
                unit.Apply(p, level);
                for (int i = 0; i < muzzle.Length; i++)
                {
                    Vector3 delta = muzzle[i].position - before[i];
                    Assert.That(delta.magnitude, Is.EqualTo(i < 3 ? .135 : 0).Within(.00002));
                    if (i < 3) Assert.That(Vector3.Dot(muzzle[i].forward, delta.normalized), Is.LessThan(-.9999));
                }
                p.Sealed = true;
                p.Tool = 1;
                unit.Apply(p, level);
                Assert.That(unit.Ramp.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(unit.Hatch.localRotation, Is.EqualTo(Quaternion.identity));
                Assert.That(unit.LeafL.localPosition, Is.EqualTo(unit.LeftClosed));
                Assert.That(unit.Crane.localPosition, Is.EqualTo(unit.Parked));
                Assert.That(unit.FrontLeft.Slide.localPosition, Is.EqualTo(unit.FrontLeft.Rest));
                Assert.That(Quaternion.Angle(unit.RearRight.Ring.localRotation, Quaternion.Euler(0,180,0)), Is.LessThan(.01));
                p.Sealed = false;
                p.FL = new Study.Aim(-35, 8);
                unit.Apply(p, level);
                for (int i = 0; i < muzzle.Length; i++)
                    Assert.That(Vector3.Distance(muzzle[i].position,before[i]), Is.LessThan(.00001));
            }
            finally { Object.DestroyImmediate(unit.gameObject); }
        }

        [TestCase(UnitDetail.Lod0)]
        [TestCase(UnitDetail.Lod1)]
        [TestCase(UnitDetail.Lod2)]
        public void TwinFlakPivotsAreMidshipsWithIndependentSlides(UnitDetail level)
        {
            var unit = Spawn();
            try
            {
                unit.Place(Vector3.zero, 0);
                unit.Apply(default, level);
                foreach (bool left in new[] {true, false})
                {
                    var aa = left ? unit.LeftAA : unit.RightAA;
                    var fore = left ? unit.FrontLeft : unit.FrontRight;
                    var aft = left ? unit.RearLeft : unit.RearRight;
                    var at = aa.Ring.position;
                    Assert.That(Mathf.Abs(at.x), Is.EqualTo(3.35f).Within(.0001));
                    Assert.That(Mathf.Sign(at.x), Is.EqualTo(Mathf.Sign(fore.Ring.position.x)));
                    Assert.That(Mathf.Sign(at.x), Is.EqualTo(Mathf.Sign(aft.Ring.position.x)));
                    Assert.That(fore.Ring.position.z - aft.Ring.position.z, Is.EqualTo(8.4f).Within(.0001));
                    Assert.That(at.z, Is.EqualTo((fore.Ring.position.z + aft.Ring.position.z) / 2).Within(.0001));
                    Assert.That(aa.Muzzles.Length, Is.EqualTo(2));
                    Assert.That(aa.Muzzles[0].parent, Is.SameAs(aa.Slide));
                    Assert.That(aa.Muzzles[1].parent, Is.SameAs(aa.OtherSlide));
                    Assert.That(aa.Slide, Is.Not.SameAs(aa.OtherSlide));
                    Assert.That(Vector3.Distance(aa.Muzzles[0].position, aa.Muzzles[1].position),
                                Is.EqualTo(1.034f * .747f).Within(.0001));
                    var sample = new Study.PoseInput();
                    for (int shot = 0; shot < 2; shot++)
                    {
                        var aim = new Study.Aim(63, 48);
                        if (left) sample.LeftAA = aim;
                        else sample.RightAA = aim;
                        unit.Apply(sample,level);
                        var initial = aa.Muzzles.Select(m => m.position).ToArray();
                        aim = new Study.Aim(63, 48, 1 - shot, shot);
                        if (left) sample.LeftAA = aim;
                        else sample.RightAA = aim;
                        unit.Apply(sample,level);
                        for (int i = 0; i < 2; i++)
                        {
                            var change = aa.Muzzles[i].position - initial[i];
                            Assert.That(change.magnitude, Is.EqualTo(shot == i ? .05f : 0).Within(.00001));
                            if (i == shot) Assert.That(Vector3.Dot(change.normalized, aa.Muzzles[i].forward), Is.LessThan(-.9999));
                        }
                    }
                    sample.Sealed = true;
                    unit.Apply(sample,level);
                    Assert.That(aa.Slide.localPosition, Is.EqualTo(aa.Rest));
                    Assert.That(aa.OtherSlide.localPosition, Is.EqualTo(aa.OtherRest));
                }
            }
            finally { Object.DestroyImmediate(unit.gameObject); }
        }

        [Test]
        public void MotionSamplesStaggerTheTwoAutocannonsAndParkDuringLaunch()
        {
            bool one = false, two = false;
            for (int i = 0; i <= 360; i++)
            {
                var p = Study.Sample(i / 360f, Study.Study.Operation);
                Assert.That(p.Travel, Is.Zero);
                Assert.That(p.TurnRadians, Is.Zero);
                Assert.That(p.LeftAA.Recoil * p.LeftAA.OtherRecoil, Is.Zero);
                Assert.That(p.RightAA.Recoil * p.RightAA.OtherRecoil, Is.Zero);
                one |= p.LeftAA.Recoil > .8f;
                two |= p.LeftAA.OtherRecoil > .8f;
                if (p.Door > 0) Assert.That(p.Tool, Is.Zero);
            }
            Assert.That(one && two, Is.True);
        }

        [Test]
        public void TreadsAreRigidReversibleInstanceLocalAndSurviveLodChanges()
        {
            var unit = Spawn();
            var still = Spawn();
            try
            {
                for (int level = 0; level < 2; level++)
                {
                    var lod = (UnitDetail)(level+1);
                    still.Apply(default, lod);
                    unit.Apply(default, lod);
                    var original = still.Tracks[0].sharedMesh;
                    var points = original.vertices;
                    var links = original.uv3;
                    var p = new Study.PoseInput { Travel=.074f, TurnRadians=.003f };
                    unit.Apply(p, lod);
                    Assert.That(unit.Tracks[0].sharedMesh, Is.Not.SameAs(original));
                    var pose = unit.Tracks[0].sharedMesh.vertices;
                    Assert.That(Vector3.Distance(points[0],pose[0]), Is.GreaterThan(.009));
                    Assert.That(Vector3.Distance(points[0],pose[0]), Is.LessThan(.03));
                    for (int i = 1; i < pose.Length; i++)
                        if (links[i] == links[i-1])
                            Assert.That(Vector3.Distance(pose[i],pose[i-1]),
                                Is.EqualTo(Vector3.Distance(points[i],points[i-1])).Within(.00001));
                    unit.Preview(.77f, UnitDetail.Lod2, Study.Study.Sealed);
                    unit.Apply(p,lod);
                    CollectionAssert.AreEqual(pose,unit.Tracks[0].sharedMesh.vertices);
                    CollectionAssert.AreEqual(points,original.vertices);
                }
                foreach (var detail in new[] { UnitDetail.Lod0, UnitDetail.Lod1, UnitDetail.Lod2 })
                {
                    for (int i = 0; i <= 120; i++)
                    {
                        unit.Preview(i / 120f,detail);
                        foreach (var t in unit.Tracks)
                        {
                            float sole = t.transform.position.y + t.sharedMesh.bounds.min.y;
                            Assert.That(sole, Is.EqualTo(-1).Within(.002));
                        }
                    }
                }
            }
            finally { Object.DestroyImmediate(still.gameObject); Object.DestroyImmediate(unit.gameObject); }
        }
    }
}

using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Rendering;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.EditMode
{
    public class AtlasVehicleArtTests
    {
        private static readonly ushort[] Order = { 113, 123, 111, 124, 106 };

        [Test]
        public void SampleCaptureRejectsOrdinaryTestAndLoadsFourModels()
        {
            Assert.Throws<InvalidOperationException>(() => Phase2VisualCapture.Capture());
            foreach (int id in new[] { 111, 108, 114, 122 })
            {
                var model = Phase2SampleCapture.Prefab(id);
                Assert.That(model.UnitId, Is.EqualTo(id));
                Assert.That(model.SeatRegions, Is.Not.Empty);
                if (id is 114 or 122)
                {
                    var aa = Phase2SampleCapture.Battle(model, 2);
                    Assert.That(aa.Mount(id == 114 ? 2 : 5).Fire, Is.EqualTo(1f));
                    Assert.That(aa.Mount(1).Fire, Is.Zero);
                    Assert.That(Phase2SampleCapture.Battle(model, 3).Hit, Is.EqualTo(1f));
                }
            }
            Assert.Throws<ArgumentOutOfRangeException>(() => Phase2SampleCapture.Prefab(0));
        }

        [Test]
        public void DaylightCaptureRejectsOrdinaryTestAndHasBothModels()
        {
            Assert.Throws<InvalidOperationException>(() => Phase2VisualCapture.Capture());
            Assert.That(Resources.Load<GameObject>("UnitAppearances/111").GetComponent<UnitAppearance>().UnitId,
                Is.EqualTo(111));
            Assert.That(Resources.Load<GameObject>("UnitAppearances/108").GetComponent<UniversalFactoryAppearance>().UnitId,
                Is.EqualTo(108));
            Assert.That(Shader.Find("Universal Render Pipeline/Unlit"), Is.Not.Null);
        }

        [Test]
        public void ShadowCaptureUsesFactoryPassageAndTankOutline()
        {
            Assert.Throws<InvalidOperationException>(() => Phase2VisualCapture.Capture());
            Assert.That(Shader.Find("RtsDemo/UnitDotsUnlit"), Is.Not.Null);
            var factory = Object.Instantiate(Resources.Load<GameObject>("UnitAppearances/108"))
                .GetComponent<UniversalFactoryAppearance>();
            var tank = Object.Instantiate(Resources.Load<GameObject>("UnitAppearances/111"))
                .GetComponent<UnitAppearance>();
            try
            {
                var block = new MaterialPropertyBlock();
                Phase2ShadowCapture.ApplyModel(factory, UnitDetail.Lod0, 400);
                var wall = factory.Upper.GetComponent<Renderer>();
                var lane = factory.Foundation.GetComponent<Renderer>();
                Assert.That(wall.sharedMaterial.FindPass("ShadowCaster"), Is.GreaterThanOrEqualTo(0));
                Assert.That(wall.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.On));
                foreach (bool open in new[] { false, true, false })
                {
                    Phase2ShadowCapture.OpenGate(factory, open);
                    wall.GetPropertyBlock(block);
                    Assert.That(block.GetVector("_PassageMin").w, Is.EqualTo(open ? 1f : 0f));
                    lane.GetPropertyBlock(block);
                    Assert.That(block.GetVector("_PassageMin").w, Is.Zero);
                    Assert.That(lane.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.On));
                }

                Assert.That(tank.Details, Is.Not.Empty);
                var hull = tank.SeatRegions.First(r => r.sharedMaterial.shader.name == "RtsDemo/Linebacker");
                Assert.That(hull.sharedMaterial.FindPass("SpectatorOutline"), Is.GreaterThanOrEqualTo(0));
                Phase2ShadowCapture.ApplyModel(tank, UnitDetail.Lod0, 240);
                hull.GetPropertyBlock(block);
                float near = block.GetVector("_VisualParams").z;
                Phase2ShadowCapture.ApplyModel(tank, UnitDetail.Lod2, 40);
                hull.GetPropertyBlock(block);
                Assert.That(tank.Detail, Is.EqualTo(UnitDetail.Lod2));
                Assert.That(block.GetVector("_VisualParams").z, Is.GreaterThan(near));
            }
            finally
            {
                Object.DestroyImmediate(factory.gameObject);
                Object.DestroyImmediate(tank.gameObject);
            }
        }

        [Test]
        public void LinebackerIsSrpBatcherCompatible()
        {
            var shader = Shader.Find("RtsDemo/Linebacker");
            Assert.That(shader, Is.Not.Null);
            foreach (string name in new[] { "_Damage", "_PassageMin", "_PassageMax", "_RtsTankState", "_RtsArmyFlags" })
            {
                int index = shader.FindPropertyIndex(name);
                Assert.That(index, Is.GreaterThanOrEqualTo(0), name);
                Assert.That(shader.GetPropertyType(index), Is.EqualTo(UnityEngine.Rendering.ShaderPropertyType.Vector), name);
                Assert.That(shader.GetPropertyDefaultVectorValue(index), Is.EqualTo(Vector4.zero), name);
            }

            // 沿用 Unity 6.7 着色器检查器的兼容性判定。Linebacker 只有一个 SubShader。
            var material = new Material(shader);
            try
            {
                Assert.That(material.SetPass(0), Is.True);
                const System.Reflection.BindingFlags flags =
                    System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
                var check = typeof(ShaderUtil).GetMethod("GetSRPBatcherCompatibilityCode", flags);
                Assert.That(check, Is.Not.Null, "Unity 编辑器的 SRP Batcher 检查接口已变更");
                int code = (int)check.Invoke(null, new object[] { shader, 0 });
                Assert.That(code, Is.Zero, () => typeof(ShaderUtil)
                    .GetMethod("GetSRPBatcherCompatibilityIssueReason", flags)
                    ?.Invoke(null, new object[] { shader, 0, code }) as string);
            }
            finally
            {
                Object.DestroyImmediate(material);
            }
        }

        [Test]
        public void TankMainLightSwitchPreservesPaletteOcclusionAndCamera()
        {
            var tank = Resources.Load<GameObject>("UnitAppearances/111").GetComponent<LinebackerAppearance>();
            var material = tank.SeatRegions.First().sharedMaterial;
            var paints = material.GetTexture("_Paints");
            var occlusion = material.GetTexture("_Occlusion");
            Assert.That(paints.width, Is.EqualTo(16));
            Assert.That(occlusion, Is.Not.Null);
            int pass = material.FindPass("SpectatorBody");
            Assert.That(pass, Is.GreaterThanOrEqualTo(0));
            ShaderUtil.CompilePass(material, pass, true);
            Assert.That(ShaderUtil.ShaderHasError(material.shader), Is.False);
            Assert.That(ShaderUtil.IsPassCompiled(material, pass), Is.True);
            var key = new GameObject("Main light comparison");
            var view = new GameObject("Fixed camera");
            float original = Shader.GetGlobalFloat("_RtsLegacyUnitLight");
            try
            {
                var light = key.AddComponent<Light>();
                light.type = LightType.Directional;
                var camera = view.AddComponent<Camera>();
                camera.orthographic = true;
                camera.transform.SetPositionAndRotation(new Vector3(8, 20, -10), Quaternion.Euler(60, -20, 0));
                var matrix = camera.worldToCameraMatrix;
                foreach (var preset in new[] { Daylight.Dawn, Daylight.Noon, Daylight.Afternoon, Daylight.Dusk, Daylight.Night })
                {
                    using var grade = new SpectatorDaylight(light, preset);
                    Assert.That(grade.UseLegacyUnitLight, Is.False);
                    foreach (var legacy in new[] { true, false })
                    {
                        grade.UseLegacyUnitLight = legacy;
                        Assert.That(Shader.GetGlobalFloat("_RtsLegacyUnitLight"), Is.EqualTo(legacy ? 1f : 0f));
                        Assert.That(camera.worldToCameraMatrix, Is.EqualTo(matrix));
                        Assert.That(material.GetTexture("_Paints"), Is.SameAs(paints));
                        Assert.That(material.GetTexture("_Occlusion"), Is.SameAs(occlusion));
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(view);
                Object.DestroyImmediate(key);
            }
            Assert.That(Shader.GetGlobalFloat("_RtsLegacyUnitLight"), Is.EqualTo(original));
        }

        [Test]
        public void TankNearBarrelKeepsAllTwelveSpineWalls()
        {
            var tank = Resources.Load<GameObject>("UnitAppearances/111").GetComponent<LinebackerAppearance>();
            var mesh = tank.Slide.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var finish = mesh.uv2;
            var indices = mesh.triangles;
            var walls = new int[12];
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = vertices[indices[i]];
                var b = vertices[indices[i + 1]];
                var c = vertices[indices[i + 2]];
                // 只有炮管主体跨过两端护套，沿局部前轴长 1.191 米。散热环和顶轨不计入管壁。
                float length = Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - Mathf.Min(a.z, Mathf.Min(b.z, c.z));
                if (Mathf.Abs(length - 1.191f) > .001f) continue;
                var normal = Vector3.Cross(b - a, c - a).normalized;
                int sector = Mathf.RoundToInt(Mathf.Atan2(normal.y, normal.x) * Mathf.Rad2Deg / 30f);
                walls[(sector + 12) % 12]++;
                for (int j = 0; j < 3; ++j)
                    Assert.That(Mathf.FloorToInt(finish[indices[i + j]].x * 16), Is.EqualTo(13));
            }
            Assert.That(walls, Is.All.EqualTo(2), "炮管十二个侧面应各保留两个三角形。");
        }

        [Test]
        public void TankSampleKeepsEightSeatColorsAndRestoresPaintAfterSilhouette()
        {
            var tank = Object.Instantiate(Resources.Load<GameObject>("UnitAppearances/111")).GetComponent<LinebackerAppearance>();
            try
            {
                var block = new MaterialPropertyBlock();
                for (byte seat = 0; seat < 8; ++seat)
                foreach (bool silhouette in new[] { true, false })
                {
                    Phase2TankSample.Apply(tank, UnitDetail.Lod0, 240, Daylight.Night, seat, default, silhouette);
                    foreach (var part in tank.SeatRegions)
                    {
                        part.GetPropertyBlock(block);
                        Assert.That(block.GetVector("_SeatColor"), Is.EqualTo((Vector4)UnitSeatColor.FromSeat(seat).Value));
                        Assert.That(block.GetFloat("_RtsTankSilhouette"), Is.EqualTo(silhouette ? 1f : 0f));
                        Assert.That(block.GetFloat("_RtsLampBoost"), Is.EqualTo(SpectatorDaylight.LampBoost(true, false, 0)));
                        Assert.That(block.GetVector("_Damage"), Is.EqualTo(new Vector4(0, 0, 1, 0)));
                        if (silhouette) Assert.That(block.GetVector("_VisualParams").z, Is.Zero);
                    }
                }
            }
            finally { Object.DestroyImmediate(tank.gameObject); }
        }

        [Test]
        public void TankVisibleNightShotMatchesInstancedPartsAndVanishesOnLostSight()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175),
                CombatTestWorld.Funded(4, 24, 6, 175, 111)
            }, width: 32, height: 16);
            using var view = new AtlasBattlefieldAppearanceTests.View(game, 1);
            var unit = game.Units[2];
            var manager = game.Manager;
            view.Attach(unit);
            var system = manager.World.GetOrCreateSystemManaged<UnitAppearanceSystem>();
            typeof(UnitAppearanceSystem).GetProperty("Moonlit",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(system, true);
            var motion = manager.World.GetOrCreateSystemManaged<UnitMotionSystem>();
            motion.Update();
            var state = game.State;
            ++state.Tick;
            manager.SetComponentData(game.Match, state);
            manager.SetComponentData(unit, new WeaponState { ShotCount = 1, LastFireTick = state.Tick });
            motion.Update();
            StrategicZoomController.PublishDetail(manager, unit, 240, true, false, true);
            view.Draw();
            var tank = (LinebackerAppearance)view.Model(unit);
            Assert.That(tank.Motion.Fire, Is.EqualTo(1f));
            var block = new MaterialPropertyBlock();
            float boost = SpectatorDaylight.LampBoost(true, false, 1);
            foreach (var part in tank.SeatRegions)
            {
                part.GetPropertyBlock(block);
                Assert.That(block.GetFloat("_RtsLampBoost"), Is.EqualTo(boost));
                Assert.That(block.GetVector("_Damage").w, Is.EqualTo(
                    part.transform == tank.Slide ? 1f : part.transform == tank.Turret ? .38f : 0f));
            }
            StrategicZoomController.PublishDetail(manager, unit, 128, true, false, true);
            view.Draw();
            using var parts = manager.CreateEntityQuery(typeof(TankLightState), typeof(MaterialMeshInfo));
            using (var entities = parts.ToEntityArray(Unity.Collections.Allocator.Temp))
            {
                Assert.That(entities.Length, Is.EqualTo(4));
                foreach (var entity in entities)
                {
                    var array = manager.GetSharedComponent<RenderMeshArray>(entity);
                    var mesh = array.GetMesh(manager.GetComponentData<MaterialMeshInfo>(entity));
                    var part = tank.Details.Single(p => p.Simplified == mesh);
                    part.Filter.GetComponent<Renderer>().GetPropertyBlock(block);
                    var light = manager.GetComponentData<TankLightState>(entity).Value;
                    Assert.That(light.y, Is.EqualTo(boost));
                    Assert.That(light.w, Is.EqualTo(block.GetVector("_Damage").w));
                }
            }
            manager.SetComponentData(unit, new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Radar } });
            new SpectatorPlaybackState { IsPaused = true, ObserverTeamIndex = 0 }.ApplyObserverIntel(manager);
            Assert.That(parts.CalculateEntityCount(), Is.Zero);
            view.Draw();
            Assert.That(view.Model(unit), Is.Null);
        }

        [TestCase(113, 6, false)]
        [TestCase(123, 4, true)]
        [TestCase(124, 8, true)]
        [TestCase(106, 7, false)]
        public void ThreeDetailsShareTheSamePivotsFinishAndContactPlane(int id, int count, bool study)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            var registered = UnitAppearance.LoadDefaults().Where(p => p.UnitId == id).ToArray();
            var gallery = UnitAppearance.LoadStudies().Where(p => p.UnitId == id).ToArray();
            Assert.That(registered.Length, Is.EqualTo(1));
            Assert.That(gallery.Length, Is.EqualTo(study ? 1 : 0));
            Assert.That(catalog.Definitions.Any(d => d.UnitId == id), Is.True);
            var model = (AtlasVehicleAppearance)Object.Instantiate(registered.Single());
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

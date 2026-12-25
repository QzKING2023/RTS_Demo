using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Editor;
using RtsDemo.Presentation;
using RtsDemo.Units;
using Unity.Entities;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests
{
    public class StrategicZoomAndTacticalIconTests
    {
        [Test]
        public void CanalSkyTracksKeyLightAndRestoresPreviousAtmosphere() => CheckSky(MapPreset.CrossfireCanal);

        [Test]
        public void FjordSkyTracksKeyLightAndRestoresPreviousAtmosphere()
        {
            Assert.AreEqual(Daylight.Dawn, SpectatorDaylight.Resolve(MapPreset.CanisFjord, Daylight.MapDefault));
            CheckSky(MapPreset.CanisFjord);
        }

        [Test]
        public void IsisSkyTracksKeyLightAndRestoresPreviousAtmosphere()
        {
            Assert.IsTrue(MapPresetSpec.UsesCompetitiveEnvironment(MapPreset.IsisCaldera));
            Assert.AreEqual(Daylight.Afternoon, SpectatorDaylight.Resolve(MapPreset.IsisCaldera, Daylight.MapDefault));
            CheckSky(MapPreset.IsisCaldera);
        }

        [Test]
        public void SetonsDuskSkyTracksKeyLightAndRestoresPreviousAtmosphere()
        {
            Assert.IsTrue(MapPresetSpec.UsesCompetitiveEnvironment(MapPreset.SetonsIsthmus));
            Assert.AreEqual(Daylight.Dusk, SpectatorDaylight.Resolve(MapPreset.SetonsIsthmus, Daylight.MapDefault));
            CheckSky(MapPreset.SetonsIsthmus);
        }

        static void CheckSky(MapPreset map)
        {
            const string lightKey = "_RtsSkyLight", sourceKey = "_RtsSkySource";
            var originalLight = Shader.GetGlobalVector(lightKey);
            var originalSource = Shader.GetGlobalVector(sourceKey);
            var key = new GameObject("Canal sky");
            try
            {
                var sun = key.AddComponent<Light>();
                sun.type = LightType.Directional;
                var fogLimits = new HashSet<float>();
                var thresholds = new HashSet<float>();
                foreach (var preset in new[] { Daylight.Dawn, Daylight.Noon, Daylight.Afternoon,
                                              Daylight.Dusk, Daylight.Night })
                {
                    using var sky = new SpectatorDaylight(sun, preset, map);
                    var light = Shader.GetGlobalVector(lightKey);
                    var source = Shader.GetGlobalVector(sourceKey);
                    Assert.That(Vector3.Distance((Vector3)light, -sun.transform.forward), Is.LessThan(.0001f));
                    Assert.That(light.y, Is.Positive);
                    Assert.That(light.w, Is.InRange(.01f, .64f));
                    Assert.That(source.w, Is.InRange(.01f, .76f));
                    if (preset == Daylight.Night)
                    {
                        Assert.That(light.w, Is.LessThan(fogLimits.Min()));
                        Assert.That(source.z, Is.GreaterThan(source.x));
                    }
                    fogLimits.Add(light.w);
                    thresholds.Add(source.w);
                    using (new SpectatorDaylight(sun, preset, MapPreset.TwinStraits))
                        Assert.That(Shader.GetGlobalVector(lightKey), Is.EqualTo(Vector4.zero));
                    Assert.That(Shader.GetGlobalVector(lightKey), Is.EqualTo(light));
                    Assert.That(Shader.GetGlobalVector(sourceKey), Is.EqualTo(source));
                }
                Assert.That(fogLimits.Count, Is.EqualTo(5));
                Assert.That(thresholds.Count, Is.EqualTo(5));
                Assert.That(Shader.GetGlobalVector(lightKey), Is.EqualTo(originalLight));
                Assert.That(Shader.GetGlobalVector(sourceKey), Is.EqualTo(originalSource));
            }
            finally { Object.DestroyImmediate(key); }
        }

        [Test]
        public void CanalAtmosphereShadersUseAProjectionThatFadesToFullMap()
        {
            foreach (var name in new[] { "CoastSky", "BattlefieldUnlitOpaque", "BattlefieldUnlitOverlay", "Linebacker" })
            {
                var shader = Shader.Find("RtsDemo/" + name);
                Assert.That(shader, Is.Not.Null, name);
                Assert.That(ShaderUtil.ShaderHasError(shader), Is.False, name);
            }
            // Coast.hlsl 从投影矩阵读取正交混合权重，战术视角为零，全图为一。
            foreach (float blend in new[] { 0f, .25f, .5f, .75f, 1f })
                Assert.That(StrategicZoomMath.Projection(13, 1.6f, 40, .1f, 500, blend).m33,
                    Is.EqualTo(blend).Within(.0001f));
        }

        [Test]
        public void TankIconFollowsHullAtBothZoomThresholdsAndResetsOnFullMap()
        {
            var heading = Quaternion.Euler(0, 145, 0);
            var camera = Quaternion.Euler(44, 0, 0);
            Vector3 Icon(float pixels, bool fullMap = false) =>
                StrategicZoomController.TankIconPose(pixels, fullMap, heading, camera, 28);

            Assert.That(Icon(47, true), Is.EqualTo(Vector3.zero));
            Assert.That(Icon(24), Is.EqualTo(Vector3.zero));
            Assert.That(Icon(32).x, Is.InRange(-.99f, -.01f));
            var outward = Icon(39);
            var inward = Icon(47);
            Assert.That(outward.y, Is.Negative);
            Assert.That(inward.magnitude, Is.GreaterThan(outward.magnitude));
            Assert.That(Vector3.Distance(outward.normalized, inward.normalized), Is.LessThan(.0001f));
            var orbit = Quaternion.Euler(0, 60, 0);
            var rotated = StrategicZoomController.TankIconPose(47, false, orbit * heading, orbit * camera, 28);
            Assert.That(Vector3.Distance(inward, rotated), Is.LessThan(.0001f));
            Assert.That(Icon(48), Is.EqualTo(Vector3.zero));

            var first = StrategicZoomController.OutlineFor(UnitDetail.Lod2, 48, true);
            var last = StrategicZoomController.OutlineFor(UnitDetail.Lod2, 40, true);
            Assert.That(first.y, Is.GreaterThan(.94f));
            Assert.That(last.y - first.y, Is.InRange(0f, .06f));
            Assert.That(StrategicZoomController.OutlineFor(UnitDetail.Lod2, 60, true).y, Is.GreaterThan(.7f));
            Assert.That(StrategicZoomController.OutlineFor(UnitDetail.Lod2, 48).y, Is.EqualTo(.55f));
        }

        [Test]
        public void TankIconStaysInsideHitBoxAndClearsTierWhenTurningSideways()
        {
            var corners = TacticalIconMeshLibrary.GetOuterContour(TacticalIconShape.SurfaceHull, Faction.Atlas);
            foreach (float pitch in new[] { 15f, 44f, 55f, 65f, 85f })
            foreach (float pixels in new[] { 24.1f, 30f, 35f, 39f, 47f, 47.99f })
            {
                var camera = Quaternion.Euler(pitch, 0, 0);
                Vector3 Pose(float yaw) => StrategicZoomController.TankIconPose(pixels, false,
                    Quaternion.Euler(0, yaw, 0), camera, 28);
                foreach (float side in new[] { -90f, 90f })
                    Assert.That(Vector3.Distance(Pose(side - .01f), Pose(side + .01f)), Is.LessThan(.001f));
                float maxX = 0, maxY = 0;
                for (int yaw = 0; yaw < 180; yaw += 5)
                {
                    var m = Pose(yaw);
                    float h = Mathf.Max(.8f * Mathf.Abs(m.y) + .48f * m.z, .6f * Mathf.Abs(m.y) + .68f * m.z);
                    float drop = Mathf.Clamp(.679f - h, 0, .13f);
                    foreach (var p in corners)
                    {
                        maxX = Mathf.Max(maxX, Mathf.Abs(-m.x * p.x + m.y * p.y));
                        maxY = Mathf.Max(maxY, Mathf.Abs(m.y * p.x + m.z * p.y - drop));
                    }
                }
                Assert.That(maxX, Is.LessThanOrEqualTo(.8f));
                Assert.That(maxY, Is.LessThanOrEqualTo(.68f));
            }
        }

        [Test]
        public void OutlineAndSeatTintGrowTowardsOneExclusiveIcon()
        {
            var previous = UnitDetail.Lod0;
            var last = Vector2.zero;
            foreach (float pixels in new[] { 240f, 160f, 90f, 48f, 46f, 44f, 42f, 40f })
            {
                previous = StrategicZoomController.ChooseDetail(previous, pixels);
                Assert.That(previous, Is.Not.EqualTo(UnitDetail.Symbol));
                var style = StrategicZoomController.OutlineFor(previous, pixels);
                Assert.That(style.x, Is.GreaterThan(last.x));
                Assert.That(style.y, Is.InRange(last.y, 1f));
                last = style;
            }
            previous = StrategicZoomController.ChooseDetail(previous, 39.9f);
            foreach (float pixels in new[] { 39.9f, 40f, 44f, 47.9f })
            {
                previous = StrategicZoomController.ChooseDetail(previous, pixels);
                Assert.That(previous, Is.EqualTo(UnitDetail.Symbol));
                Assert.That(StrategicZoomController.OutlineFor(previous, pixels), Is.EqualTo(Vector2.zero));
            }
            Assert.That(StrategicZoomController.ChooseDetail(previous, 48f), Is.EqualTo(UnitDetail.Lod2));
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/Settings/PC_Renderer.asset");
            var feature = data.rendererFeatures.OfType<RenderObjects>()
                .Single(f => f.settings.passTag == "Spectator Outline");
            Assert.That(feature.isActive, Is.True);
            CollectionAssert.AreEqual(new[] { "SpectatorOutline" }, feature.settings.filterSettings.PassNames);
            Assert.That(feature.settings.Event, Is.EqualTo(RenderPassEvent.AfterRenderingOpaques));
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/RtsDemo/Presentation/Linebacker/Atlas.mat");
            int pass = mat.FindPass("SpectatorOutline");
            Assert.That(pass, Is.GreaterThanOrEqualTo(0));
            ShaderUtil.CompilePass(mat, pass, true);
            Assert.That(ShaderUtil.ShaderHasError(mat.shader), Is.False);
            Assert.That(ShaderUtil.IsPassCompiled(mat, pass), Is.True);
        }

        [Test]
        public void SpectatorSunAndGradeSurviveSetupAndSameCameraComparison()
        {
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(SpectatorSceneSetup.ScenePath);
            bool opened = !scene.isLoaded;
            if (opened) scene = EditorSceneManager.OpenScene(SpectatorSceneSetup.ScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var camera = SceneComponents<Camera>(scene).Single();
                var key = SceneComponents<Light>(scene).Single();
                var volume = SceneComponents<Volume>(scene).Single();
                void Validate()
                {
                    Assert.That(GraphicsSettings.currentRenderPipeline, Is.InstanceOf<UniversalRenderPipelineAsset>());
                    Assert.That(((UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline).supportsHDR, Is.True);
                    Assert.That(RenderSettings.sun, Is.SameAs(key));
                    Assert.That(key.isActiveAndEnabled && key.type == LightType.Directional && key.intensity > 0);
                    Assert.That(camera.allowHDR && camera.orthographic);
                    var data = camera.GetComponent<UniversalAdditionalCameraData>();
                    Assert.That(data.renderPostProcessing && (data.volumeLayerMask.value & (1 << volume.gameObject.layer)) != 0);
                    Assert.That(volume.isActiveAndEnabled && volume.isGlobal && volume.weight == 1);
                    Assert.That(volume.sharedProfile.TryGet<Tonemapping>(out var tone));
                    Assert.That(tone.active && tone.mode.overrideState && tone.mode.value == TonemappingMode.AgX);
                }
                Validate();
                SpectatorSceneSetup.ConfigureDaylight(scene, camera);
                Assert.That(SceneComponents<Volume>(scene).Single(), Is.SameAs(volume));
                Assert.That(SceneComponents<Light>(scene).Single(), Is.SameAs(key));
                var view = camera.worldToCameraMatrix;
                foreach (var mode in new[] { TonemappingMode.ACES, TonemappingMode.Neutral, TonemappingMode.AgX })
                {
                    SpectatorGrade.Select(volume, mode);
                    Assert.That(volume.profile.TryGet<Tonemapping>(out var tone));
                    Assert.That(tone.mode.value, Is.EqualTo(mode));
                    Assert.That(camera.worldToCameraMatrix, Is.EqualTo(view));
                    Validate();
                }
            }
            finally
            {
                SceneManager.SetActiveScene(previous);
                if (opened) EditorSceneManager.CloseScene(scene, true);
            }
        }

        [TestCase(1f, 0f, true)]
        [TestCase(.6201f, 0f, true)]
        [TestCase(.62f, 0f, true)]
        [TestCase(.6199f, .000625f, true)]
        [TestCase(.54f, .5f, true)]
        [TestCase(.4601f, .999375f, true)]
        [TestCase(.46f, 1f, true)]
        [TestCase(.4599f, 1f, true)]
        [TestCase(.4201f, 1f, true)]
        [TestCase(.42f, 1f, false)]
        [TestCase(.4199f, 1f, false)]
        [TestCase(.15f, 1f, false)]
        public void ZoomWeightsMatchBandAndBadgeBoundaries(float zoom, float iconAlpha, bool badgeVisible)
        {
            var weights = StrategicZoomMath.ComputeWeights(zoom);
            Assert.That(weights.TacticalIconAlpha, Is.EqualTo(iconAlpha).Within(1e-6f));
            Assert.That(weights.World25DAlpha, Is.EqualTo(1f - iconAlpha).Within(1e-6f));
            Assert.That(weights.World25DAlpha + weights.TacticalIconAlpha, Is.EqualTo(1f));
            Assert.That(weights.DiegeticBadgesVisible, Is.EqualTo(badgeVisible));
        }

        [Test]
        public void CrossFadeIsStrictlyMonotonicAndComplementary()
        {
            var previous = StrategicZoomMath.ComputeWeights(.62f);
            for (int i = 1; i <= 159; i++)
            {
                var current = StrategicZoomMath.ComputeWeights(.62f - i * .001f);
                Assert.That(current.TacticalIconAlpha, Is.GreaterThan(previous.TacticalIconAlpha).And.LessThan(1f));
                Assert.That(current.World25DAlpha, Is.LessThan(previous.World25DAlpha).And.GreaterThan(0f));
                Assert.That(current.World25DAlpha + current.TacticalIconAlpha, Is.EqualTo(1f));
                previous = current;
            }
        }

        [Test]
        public void ReversingZoomAtTheMapEdgePreservesLocationAndProjectionContinuity()
        {
            using var world = new World("Zoom path");
            var rig = new GameObject("Camera", typeof(Camera), typeof(StrategicZoomController));
            try
            {
                var camera = rig.GetComponent<Camera>();
                camera.aspect = 1.6f;
                rig.transform.rotation = Quaternion.Euler(74, 0, 0);
                var zoom = rig.GetComponent<StrategicZoomController>();
                zoom.ConfigureBounds(288, 208, 10, world);
                zoom.SetView(SpectatorView.Near, new Vector2(2, 2));
                var start = camera.worldToCameraMatrix;
                for (int i = 0; i < 34; ++i) zoom.ZoomBy(-.025f);
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.FullMap));
                for (int i = 0; i < 34; ++i) zoom.ZoomBy(.025f);
                Assert.That(zoom.CurrentView, Is.EqualTo(SpectatorView.Near));
                Assert.That(camera.worldToCameraMatrix, Is.EqualTo(start));
                var anchor = zoom.FocusPoint;
                Vector2 screen = camera.WorldToViewportPoint(anchor);
                float width = Span();
                for (int i = 1; i <= 1700; i++)
                {
                    zoom.SetZoom(Mathf.Lerp(1, .15f, (850 - Mathf.Abs(850 - i)) / 850f));
                    Vector2 next = camera.WorldToViewportPoint(anchor);
                    Assert.That(Vector2.Distance(next, screen), Is.LessThan(.01f), $"step {i}");
                    Assert.That(Span() / width, Is.InRange(.98f, 1.02f), $"step {i}");
                    Assert.That(camera.orthographic, Is.EqualTo(i == 850), $"step {i}");
                    var ray = zoom.ScreenPointToRay(camera.ViewportToScreenPoint(next));
                    Assert.That(Vector3.Cross(anchor - ray.origin, ray.direction).magnitude,
                        Is.LessThan(.02f), $"pick at {i}");
                    screen = next;
                    width = Span();
                }
                Assert.That(camera.worldToCameraMatrix, Is.EqualTo(start));

                float Span() => camera.WorldToViewportPoint(anchor + Vector3.right).x -
                                camera.WorldToViewportPoint(anchor).x;
            }
            finally { Object.DestroyImmediate(rig); }
        }

        [Test]
        public void ControllerFramesBothViewportsAndPublishesConstantPixelScale()
        {
            using var world = new World("Strategic zoom EditMode");
            using var query = world.EntityManager.CreateEntityQuery(ComponentType.ReadOnly<StrategicZoomSingleton>());
            var cameraObject = new GameObject("Strategic zoom test camera");
            var wide = new RenderTexture(1600, 900, 0);
            var tall = new RenderTexture(1280, 800, 0);
            try
            {
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false;
                cameraObject.transform.rotation = Quaternion.Euler(74f, 19f, 0f);
                var controller = cameraObject.AddComponent<StrategicZoomController>();
                var bounds = new Bounds(new Vector3(68f, 4.5f, 52f), new Vector3(136f, 9f, 104f));
                camera.targetTexture = wide;
                camera.aspect = (float)wide.width / wide.height;
                controller.ConfigureBounds(bounds, world);
                Assert.That(query.CalculateEntityCount(), Is.EqualTo(1));
                var singleton = query.GetSingletonEntity();

                foreach (var viewport in new[] { wide, tall })
                {
                    camera.targetTexture = viewport;
                    camera.aspect = (float)viewport.width / viewport.height;
                    controller.ApplyAndSync();
                    Assert.That(camera.pixelHeight, Is.EqualTo(viewport.height));
                    if (controller.ZoomPercent == StrategicZoomMath.MinZoom)
                        AssertStrictFraming(camera, bounds);
                    controller.SetZoom(StrategicZoomMath.MaxZoom);
                    Vector3 oldFocus = controller.FocusPoint;
                    controller.Pan(new Vector2(14f, -8f));
                    Assert.That(Vector3.Distance(controller.FocusPoint, oldFocus), Is.GreaterThan(1f));

                    foreach (float zoom in new[] { 1f, .62f, .54f, .46f, .15f })
                    {
                        controller.SetZoom(zoom);
                        var published = query.GetSingleton<StrategicZoomSingleton>();
                        var weights = StrategicZoomMath.ComputeWeights(zoom);
                        Assert.That(query.GetSingletonEntity(), Is.EqualTo(singleton));
                        Assert.That(published.ZoomPercent, Is.EqualTo(zoom));
                        Assert.That(published.OrthographicSize, Is.EqualTo(camera.orthographicSize));
                        Assert.That(published.World25DAlpha, Is.EqualTo(weights.World25DAlpha));
                        Assert.That(published.TacticalIconAlpha, Is.EqualTo(weights.TacticalIconAlpha));
                        Assert.That(published.DiegeticBadgesVisible, Is.EqualTo(weights.DiegeticBadgesVisible ? 1 : 0));
                        float worldHeight = published.IconWorldScale * TacticalIconMeshLibrary.NominalHeight;
                        Vector3 focus = controller.FocusPoint;
                        float pixelHeight = camera.WorldToScreenPoint(focus + camera.transform.up * worldHeight).y -
                            camera.WorldToScreenPoint(focus).y;
                        Assert.That(pixelHeight, Is.EqualTo(28f).Within(.001f));
                        // A dormant orthographic setting must not determine perspective measurements.
                        if (!camera.orthographic) camera.orthographicSize = 100;
                        var audit = BenchmarkLayoutAudit.Framing(camera, published, bounds, camera.orthographic);
                        Assert.That(audit.IconHeightPixels, Is.EqualTo(pixelHeight).Within(.01f));
                    }

                    controller.Pan(new Vector2(1000f, -1000f));
                    Assert.That(controller.FocusPoint, Is.EqualTo(bounds.center));
                    AssertStrictFraming(camera, bounds);
                }

                controller.enabled = false;
                Assert.That(query.CalculateEntityCount(), Is.Zero);
            }
            finally
            {
                Object.DestroyImmediate(cameraObject);
                Object.DestroyImmediate(wide);
                Object.DestroyImmediate(tall);
            }
        }

        [Test]
        public void IconClassificationCoversAllDomainsRolesAndCommandCores()
        {
            var domains = (CombatDomain[])Enum.GetValues(typeof(CombatDomain));
            var roles = (TacticalRole[])Enum.GetValues(typeof(TacticalRole));
            var roster = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                var cores = roster.Definitions.Where(unit => unit.Chassis.IsCommandCore).ToArray();
                Assert.That(cores.Select(core => core.Faction), Is.EquivalentTo(Enum.GetValues(typeof(Faction))));
                foreach (var domain in domains)
                foreach (var role in roles)
                {
                    var expected = domain switch
                    {
                        CombatDomain.Air => TacticalIconShape.AirChevron,
                        CombatDomain.Submerged => TacticalIconShape.SubmergedKeel,
                        _ => role switch
                        {
                            TacticalRole.IndirectArtillery => TacticalIconShape.ArtilleryDiamond,
                            TacticalRole.ReconSensor => TacticalIconShape.ReconCircle,
                            TacticalRole.AAInterceptor => TacticalIconShape.AaCrossbar,
                            _ => TacticalIconShape.SurfaceHull
                        }
                    };
                    Assert.That(TacticalIconClassifier.Classify(domain, role, false), Is.EqualTo(expected));
                    foreach (var core in cores)
                    {
                        Assert.That(TacticalIconClassifier.Classify(domain, role, core.Chassis.IsCommandCore),
                            Is.EqualTo(TacticalIconShape.CommandCoreStar), core.DisplayName);
                    }
                }
            }
            finally
            {
                foreach (var definition in roster.Definitions)
                    Object.DestroyImmediate(definition);
                Object.DestroyImmediate(roster);
            }
        }

        [Test]
        public void EveryShapeAndTierBuildsUniqueSlotWithPaletteBorderAndTierGeometry()
        {
            var border = Palette.GetColor(PaletteToken.TacticalIconBorder);
            var white = Palette.GetColor(PaletteToken.AmalgamNucleus);
            const int offset = 2;
            var meshes = new Mesh[offset + TacticalIconMeshLibrary.MeshCount];
            try
            {
                TacticalIconMeshLibrary.Fill(meshes, offset);
                var slots = new HashSet<int>();
                foreach (Faction faction in Enum.GetValues(typeof(Faction)))
                foreach (TacticalIconShape shape in Enum.GetValues(typeof(TacticalIconShape)))
                foreach (TechTier tier in Enum.GetValues(typeof(TechTier)))
                {
                    int slot = TacticalIconMeshLibrary.GetLocalIndex(shape, tier, faction);
                    Assert.That(slots.Add(slot), Is.True);
                    Assert.That(UnitMeshLibrary.GetTacticalIconIndex(shape, tier, faction), Is.EqualTo(UnitMeshLibrary.TacticalIconStart + slot));
                    Mesh mesh = meshes[offset + slot];
                    Assert.That(mesh.name, Is.EqualTo($"{faction} {shape} {tier}"));
                    Assert.That(mesh.GetIndexCount(0), Is.GreaterThan(0));
                    var points = mesh.vertices;
                    var colors = mesh.colors32;
                    var uv = mesh.uv;
                    Assert.That(points.All(point => point.z == 0f), Is.True);
                    foreach (var outline in TacticalIconMeshLibrary.GetOuterContour(shape, faction))
                    {
                        Assert.That(Enumerable.Range(0, points.Length).Any(i =>
                            (Vector2)points[i] == outline && colors[i].Equals(border) && uv[i].x == 0f), Is.True);
                    }
                    Assert.That(Enumerable.Range(0, points.Length).Any(i => colors[i].Equals(white) && uv[i].x == 1f), Is.True);

                    bool experimental = tier == TechTier.Experimental;
                    int pips = experimental ? 0 : (int)tier;
                    Assert.That(TacticalIconMeshLibrary.DescribeTier(tier), Is.EqualTo((pips, experimental, experimental)));
                    var marks = Enumerable.Range(0, points.Length)
                        .Where(i => colors[i].Equals(white) && uv[i].x == 0f).ToArray();
                    var bottomMarks = marks.Where(i => points[i].y < -.75f).ToArray();
                    Assert.That(CountConnectedParts(mesh.triangles, bottomMarks), Is.EqualTo(experimental ? 1 : pips));
                    var innerMarks = marks.Except(bottomMarks).ToArray();
                    if (experimental)
                    {
                        float width = bottomMarks.Max(i => points[i].x) - bottomMarks.Min(i => points[i].x);
                        Assert.That(width, Is.GreaterThan(1.5f));
                        Assert.That(CountConnectedParts(mesh.triangles, innerMarks), Is.EqualTo(1));
                        Assert.That(innerMarks.Min(i => ((Vector2)points[i]).magnitude), Is.GreaterThan(.1f));
                        Assert.That(innerMarks.Max(i => ((Vector2)points[i]).magnitude), Is.LessThan(.3f));
                    }
                    else
                        Assert.That(innerMarks, Is.Empty);
                }
                Assert.That(slots, Is.EquivalentTo(Enumerable.Range(0, 84)));
                Assert.That(meshes.Take(offset).All(mesh => mesh == null), Is.True);
            }
            finally
            {
                foreach (var mesh in meshes)
                    if (mesh != null)
                        Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void SpectatorSetupIsIdempotentAndPassesBattlefieldAudit()
        {
            const string materialPath = "Assets/RtsDemo/Presentation/UnitDotsUnlit.mat";
            const string catalogPath = "Assets/RtsDemo/Units/DefaultUnitCatalog.asset";
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(SpectatorSceneSetup.ScenePath);
            bool opened = !scene.isLoaded;
            if (opened && AssetDatabase.LoadAssetAtPath<SceneAsset>(SpectatorSceneSetup.ScenePath) != null)
                scene = EditorSceneManager.OpenScene(SpectatorSceneSetup.ScenePath, OpenSceneMode.Additive);
            try
            {
                SpectatorSceneSetup.SetupAll();
                if (!scene.isLoaded)
                    scene = EditorSceneManager.OpenScene(SpectatorSceneSetup.ScenePath, OpenSceneMode.Additive);

                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(catalogPath);
                Assert.That(material, Is.Not.Null);
                Assert.That(material.shader.name, Is.EqualTo(SpectatorBootstrap.UnitShaderName));
                Assert.That(catalog, Is.Not.Null);
                Assert.That(catalog.Definitions, Is.Not.Empty);
                var definitions = catalog.Definitions.ToArray();
                Assert.That(definitions.All(definition => AssetDatabase.IsSubAsset(definition) &&
                    AssetDatabase.GetAssetPath(definition) == catalogPath), Is.True);

                var bootstrap = SceneComponents<SpectatorBootstrap>(scene).Single();
                var zoom = SceneComponents<StrategicZoomController>(scene).Single();
                SpectatorSceneSetup.SetupAll();
                Assert.That(AssetDatabase.LoadAssetAtPath<Material>(materialPath), Is.SameAs(material));
                Assert.That(AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>(catalogPath), Is.SameAs(catalog));
                Assert.That(AssetDatabase.LoadAllAssetsAtPath(catalogPath).OfType<UnitDefinitionAsset>(),
                    Is.EquivalentTo(definitions));
                Assert.That(SceneComponents<SpectatorBootstrap>(scene).Single(), Is.SameAs(bootstrap));
                Assert.That(SceneComponents<StrategicZoomController>(scene).Single(), Is.SameAs(zoom));
                Assert.That(zoom.GetComponent<Camera>(), Is.SameAs(SceneComponents<Camera>(scene).Single()));
                var serialized = new SerializedObject(bootstrap);
                Assert.That(serialized.FindProperty("unitMaterial").objectReferenceValue, Is.SameAs(material));
                Assert.That(serialized.FindProperty("unitCatalog").objectReferenceValue, Is.SameAs(catalog));
                Assert.That(BattlefieldAudit.Validate(), Is.Empty);
            }
            finally
            {
                if (previous.IsValid() && previous.isLoaded)
                    SceneManager.SetActiveScene(previous);
                if (opened && scene.isLoaded)
                    EditorSceneManager.CloseScene(scene, true);
            }
        }

        private static void AssertStrictFraming(Camera camera, Bounds bounds)
        {
            for (int x = 0; x < 2; x++)
            for (int y = 0; y < 2; y++)
            for (int z = 0; z < 2; z++)
            {
                var corner = new Vector3(x == 0 ? bounds.min.x : bounds.max.x,
                    y == 0 ? bounds.min.y : bounds.max.y, z == 0 ? bounds.min.z : bounds.max.z);
                var point = camera.WorldToViewportPoint(corner);
                Assert.That(point.x, Is.GreaterThan(0f).And.LessThan(1f), corner.ToString());
                Assert.That(point.y, Is.GreaterThan(0f).And.LessThan(1f), corner.ToString());
                Assert.That(point.z, Is.GreaterThan(camera.nearClipPlane).And.LessThan(camera.farClipPlane), corner.ToString());
            }
        }

        private static IEnumerable<T> SceneComponents<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));

        private static int CountConnectedParts(int[] triangles, int[] selected)
        {
            var components = selected.ToDictionary(index => index, index => index);

            int Find(int vertex)
            {
                while (components[vertex] != vertex)
                    vertex = components[vertex];
                return vertex;
            }

            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                if (!components.ContainsKey(a) || !components.ContainsKey(b) || !components.ContainsKey(c))
                    continue;
                components[Find(b)] = Find(a);
                components[Find(c)] = Find(a);
            }
            return selected.Select(Find).Distinct().Count();
        }
    }
}

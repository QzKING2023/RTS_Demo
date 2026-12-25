using System;
using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests
{
    public class TerrainPresentationTests
    {
        private static MapBlueprint Ramp(bool continuous = true)
        {
            var low = new MapCell(ElevationTier.Plains);
            var east = new MapCell(ElevationTier.Plains, RampDirection.PositiveX);
            var west = new MapCell(ElevationTier.Plains, RampDirection.NegativeX);
            return new MapBlueprint(new int2(2), 4, MapElevations.Default, MapSymmetry.MirrorX,
                new[] { east, west, low, low }, Array.Empty<int2>(), bakeCliffs: continuous);
        }

        [Test]
        public void CrossfireCanalBuildsEveryGroundAndWallFace()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            int triangles = field.Size.x * field.Size.y * 2;
            Assert.Greater(field.Walls.Length, 0);
            for (int i = 0; i < field.Walls.Length; i++)
            {
                var wall = field.Walls[i];
                if (wall.NegativeStart != wall.PositiveStart) triangles++;
                if (wall.NegativeEnd != wall.PositiveEnd) triangles++;
            }
            var go = new GameObject();
            try
            {
                var renderer = go.AddComponent<BattlefieldRenderer>();
                renderer.Build(map, false, blob);
                var mesh = go.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(0, mesh.GetIndexCount(0));
                Assert.Greater(mesh.GetIndexCount(1), 0);
                Assert.Greater(go.transform.childCount, 1);
                renderer.SetMatchTime(2);
                var seams = new Dictionary<Vector3, (Vector3 normal, Color weights)>();
                var block = new MaterialPropertyBlock();
                int indices = 0, sharedEdges = 0;
                Color coverage = default;
                foreach (Transform child in go.transform)
                {
                    var ground = child.GetComponent<MeshFilter>().sharedMesh;
                    child.GetComponent<MeshRenderer>().GetPropertyBlock(block);
                    Assert.AreEqual(1, block.GetFloat("_ContinuousGround"));
                    Assert.AreEqual(2, block.GetFloat("_CoastSeconds"));
                    indices += (int)ground.GetIndexCount(0);
                    var bounds = ground.bounds;
                    var positions = ground.vertices;
                    var normals = ground.normals;
                    var weights = ground.colors;
                    var unique = new HashSet<Vector3>();
                    for (int i = 0; i < positions.Length; i++)
                    {
                        var v = positions[i];
                        var n = normals[i];
                        var w = weights[i];
                        if (Mathf.Abs(n.sqrMagnitude - 1) > .0001f ||
                            Mathf.Abs(w.r + w.g + w.b + w.a - 1) > .00001f ||
                            w.r < 0 || w.g < 0 || w.b < 0 || w.a < 0)
                            Assert.Fail($"地表法线或权重异常 {v} {n} {w}");
                        coverage += w;
                        if (n.y == 0)
                        {
                            if (w != new Color(0, 0, 1, 0)) Assert.Fail($"断崖材质异常 {v}");
                            continue;
                        }
                        if (!unique.Add(v)) Assert.Fail($"块内重复地表顶点 {v}");
                        if (v.x != bounds.min.x && v.x != bounds.max.x &&
                            v.z != bounds.min.z && v.z != bounds.max.z) continue;
                        if (seams.TryGetValue(v, out var other))
                        {
                            if (other.normal != n || other.weights != w) Assert.Fail($"分块接缝异常 {v}");
                            sharedEdges++;
                        }
                        else seams.Add(v, (n, w));
                    }
                }
                Assert.AreEqual(triangles * 3, indices);
                Assert.Greater(sharedEdges, 0);
                Assert.Greater(Mathf.Min(coverage.r, coverage.g, coverage.b, coverage.a), 0);
                renderer.SetMarkersVisible(false);
                var properties = new MaterialPropertyBlock();
                go.GetComponent<MeshRenderer>().GetPropertyBlock(properties);
                Assert.AreEqual(1, properties.GetFloat("_ContinuousGround"));
                Assert.AreEqual(1, properties.GetFloat("_HideMarkers"));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void CanalWaterFollowsBedTrianglesAndReleasesMaterialOnMapChange() =>
            CheckWater(CompetitiveMapId.CrossfireCanal3v3);

        [Test]
        public void FjordWaterFollowsBedTrianglesAndReleasesMaterialOnMapChange() =>
            CheckWater(CompetitiveMapId.CanisFjord1v1);

        [Test]
        public void IsisWaterFollowsBedTrianglesAndReleasesMaterialOnMapChange() =>
            CheckWater(CompetitiveMapId.IsisCaldera2v2);

        [Test]
        public void SetonsWaterFollowsBedTrianglesAndReleasesMaterialOnMapChange() =>
            CheckWater(CompetitiveMapId.SetonsIsthmus4v4);

        static void CheckWater(CompetitiveMapId id)
        {
            var map = CompetitiveMaps.Get(id).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            var go = new GameObject();
            try
            {
                var renderer = go.AddComponent<BattlefieldRenderer>();
                renderer.Build(map, false, blob);
                var water = go.GetComponent<MeshRenderer>().sharedMaterials[2];
                Assert.AreEqual("RtsDemo/CanalWater", water.shader.name);
                Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(water.shader));
                Assert.That(water.GetFloat("_Extinction"), Is.GreaterThan(0));
                Assert.That(water.GetFloat("_MaxOpacity"), Is.InRange(.5f, .95f));
                var mesh = go.GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                var uv = mesh.uv;
                var indices = mesh.GetTriangles(2);
                bool shallows = false, channel = false, slope = false;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    int a = indices[i], b = indices[i + 1], c = indices[i + 2];
                    // 大图远端的 1/3 米坐标会舍入，陡坡会放大取样位置差异。
                    // 用三个不共线内点，轮流给一个顶点 1/2 权重，其余各 1/4。
                    var sum = vertices[a] + vertices[b] + vertices[c];
                    float depths = uv[a].x + uv[b].x + uv[c].x;
                    for (int j = 0; j < 3; j++)
                    {
                        int k = indices[i + j];
                        var sample = (sum + vertices[k]) * .25f;
                        var p = new float2(sample.x, sample.z);
                        float depth = (depths + uv[k].x) * .25f;
                        if (sample.y != map.WaterY || math.abs(depth - (map.WaterY - field.FaceHeight((int2)p, p))) > .0001f)
                            Assert.Fail($"水面插值与河床不符 {sample} {depth}");
                        shallows |= depth == map.WaterY - map.Elevations.ShallowsY;
                        channel |= depth == map.WaterY - map.Elevations.SeabedY;
                    }
                    slope |= uv[a].x != uv[b].x || uv[a].x != uv[c].x;
                }
                Assert.IsTrue(shallows && channel && slope);
                renderer.Build(Ramp());
                Assert.IsTrue(water == null);
                Assert.AreEqual(2, go.GetComponent<MeshRenderer>().sharedMaterials.Length);
                Assert.AreEqual(2, go.GetComponent<MeshFilter>().sharedMesh.subMeshCount);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void SelectedBrightOutlineRequiresFullyOpaqueBody()
        {
            foreach (float pixels in new[] { 40f, 120f, 240f })
            {
                float width = StrategicZoomController.OutlineFor(UnitDetail.Lod0, pixels).x;
                foreach (float alpha in new[] { .58f, .99999994f })
                {
                    float selected = UnitAppearanceSystem.OutlineWidth(width, alpha, true);
                    Assert.AreEqual(width + .85f, selected);
                    Assert.Less(selected, 2.5f);
                    Assert.AreEqual(width, UnitAppearanceSystem.OutlineWidth(width, alpha, false));
                }
                Assert.AreEqual(2.5f, UnitAppearanceSystem.OutlineWidth(width, 1f, true));
                Assert.AreEqual(width, UnitAppearanceSystem.OutlineWidth(width, 1f, false));
            }
        }

        [Test]
        public void CanalSelectionOnlyHighlightsIdentifiedFriendlySubmergedHull()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            using var fixture = new UnitVisualTestWorld();
            var manager = fixture.Manager;
            var terrain = manager.CreateEntity(typeof(MapBlueprintSingleton));
            manager.SetComponentData(terrain, new MapBlueprintSingleton { Blueprint = blob });
            var observer = manager.CreateEntity(typeof(IntelObserverSingleton));
            var pose = new UnitPose { Position = new float2(176, 114), Elevation = map.WaterY - 4 };
            var unit = fixture.Spawn(104, 0, pose, 0);
            var links = manager.GetComponentData<UnitLayerLinks>(unit);
            using var cameras = manager.CreateEntityQuery(typeof(StrategicZoomSingleton));
            var zoom = UnitVisualSystem.DefaultZoom;
            var samples = new UnitPoseSamples { Sight = new ObserverSight(0, 0, 1, default) };
            manager.SetComponentData(unit, samples);
            float4 Draw()
            {
                manager.SetComponentData(cameras.GetSingletonEntity(), zoom);
                fixture.Update();
                return manager.GetComponentData<UnitVisualParams>(links.ChassisEntity).Value;
            }
            var normal = Draw();
            Assert.AreEqual(0, normal.w);
            zoom.SelectedUnit = unit;
            var selected = Draw();
            Assert.AreEqual(1, selected.w);
            Assert.AreEqual(normal.x, selected.x);
            manager.SetComponentData(unit, default(UnitPoseSamples));
            Assert.AreEqual(0, Draw().w);
            manager.SetComponentData(unit, samples);
            var display = manager.CreateEntity(typeof(SpectatorDisplay));
            manager.SetComponentData(display, new SpectatorDisplay { CleanView = true });
            Assert.AreEqual(0, Draw().w);
            manager.SetComponentData(display, default(SpectatorDisplay));
            zoom.SelectionContinuity++;
            Assert.AreEqual(0, Draw().w);
            zoom.SelectionContinuity--;
            pose.Surfaced = true;
            manager.SetComponentData(unit, pose);
            Assert.AreEqual(0, Draw().w);
            pose.Surfaced = false;
            manager.SetComponentData(unit, pose);
            manager.SetComponentData(observer, new IntelObserverSingleton { TeamIndex = 1 });
            var intel = new TeamIntel { Team1 = new IntelEcho { Mask = IntelMask.Optical, Position = pose.Position } };
            manager.AddComponentData(unit, intel);
            samples.Sight = new ObserverSight(0, 1, 3, intel);
            manager.SetComponentData(unit, samples);
            var enemy = Draw();
            Assert.Greater(enemy.x, 0);
            Assert.AreEqual(0, enemy.w);
            intel.Team1.Mask = IntelMask.Sonar;
            manager.SetComponentData(unit, intel);
            Assert.AreEqual(float4.zero, Draw());
            Assert.AreEqual(default(float4x4), manager.GetComponentData<LocalToWorld>(links.ChassisEntity).Value);
            Assert.Greater(manager.GetComponentData<UnitVisualParams>(links.SonarDiamond).Value.x, 0);
            manager.SetComponentData(unit, default(TeamIntel));
            Assert.AreEqual(float4.zero, Draw());
            Assert.AreEqual(0, manager.GetComponentData<UnitVisualParams>(links.SonarDiamond).Value.x);
        }

        [Test]
        public void MeshMatchesBothDiagonalsAndCliffCorners()
        {
            var map = Ramp();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            ref var field = ref blob.Value.HeightField;
            var go = new GameObject();
            try
            {
                var renderer = go.AddComponent<BattlefieldRenderer>();
                renderer.Build(map, false, blob);
                Assert.AreEqual(1, go.transform.childCount);
                var mesh = go.transform.GetChild(0).GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                var indices = mesh.GetTriangles(0);
                int faces = 0, walls = 0;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
                    var n = Vector3.Cross(b - a, c - a);
                    if (n.y == 0)
                    {
                        Assert.Greater(n.z, 0);
                        Assert.AreEqual(4, a.z);
                        walls++;
                        continue;
                    }
                    Assert.AreEqual(1, n.y);
                    var p = new float2(a.x + b.x + c.x, a.z + b.z + c.z) / 3;
                    int2 cell = (int2)p;
                    Assert.That((a.y + b.y + c.y) / 3, Is.EqualTo(field.FaceHeight(cell, p)).Within(.00001f));
                    bool rising = TerrainHeightField.SouthWestToNorthEast(cell);
                    foreach (var v in new[] { a, b, c })
                        Assert.AreEqual(field.FaceVertex(cell, new int2((int)v.x, (int)v.z)), v.y);
                    var diagonal = (b - a).sqrMagnitude >= 2 ? b - a :
                        (c - a).sqrMagnitude >= 2 ? c - a : c - b;
                    Assert.AreEqual(rising ? 1 : -1, diagonal.x * diagonal.z);
                    faces++;
                }
                Assert.AreEqual(128, faces);
                Assert.AreEqual(14, walls);
                Assert.IsTrue(UnitLayerPose.TryFace(ref field, new float2(4), out float y, out float3 normal));
                Assert.AreEqual(6, y);
                Assert.That(normal.y, Is.EqualTo(math.rsqrt(1.25f)).Within(.00001f));
                Assert.IsTrue(UnitLayerPose.TryFace(ref field, new float2(4, 4.01f), out y, out normal));
                Assert.AreEqual(4, y);
                Assert.AreEqual(math.up(), normal);
                renderer.Build(Ramp(false));
                var properties = new MaterialPropertyBlock();
                go.GetComponent<MeshRenderer>().GetPropertyBlock(properties);
                Assert.AreEqual(0, properties.GetFloat("_ContinuousGround"));
                Assert.AreEqual(0, go.transform.childCount);
                Assert.IsTrue(mesh == null);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void CrossingWallSplitsAtZeroGapOnBothAxes()
        {
            for (int axis = 0; axis <= 1; axis++)
            {
                var wall = new TerrainWall
                {
                    Axis = axis, Start = new int2(4),
                    NegativeStart = 512, NegativeEnd = 576, PositiveStart = 576, PositiveEnd = 512
                };
                var mesh = new BattlefieldRenderer.Geometry();
                mesh.Wall(wall);
                Assert.AreEqual(6, mesh.Indices.Count);
                var cross = new Vector3(axis == 0 ? 4.5f : 4, 4.25f, axis == 0 ? 4 : 4.5f);
                for (int i = 0; i < 6; i += 3)
                {
                    var a = mesh.Vertices[i];
                    var b = mesh.Vertices[i + 1];
                    var c = mesh.Vertices[i + 2];
                    Assert.Contains(cross, new[] { a, b, c });
                    var n = Vector3.Cross(b - a, c - a);
                    Assert.AreEqual(i == 0 ? -.25f : .25f, axis == 0 ? n.z : n.x);
                    for (int k = 0; k < 3; k++) Assert.AreEqual(n.normalized, mesh.Normals[i + k]);
                }
            }
        }

        [Test]
        public void ChassisPitchesAndRollsAroundItsGroundContact()
        {
            using var blob = MapBlueprintBlob.Create(Ramp(), Allocator.Persistent);
            var map = new MapBlueprintSingleton { Blueprint = blob };
            var definition = new UnitDefinitionBlob { ChassisRadius = 2, Space = new UnitSpace { BodyHeight = 1 } };
            var pose = new UnitPose { Position = new float2(1.5f, 2.5f), Elevation = 18 };
            foreach (float yaw in new[] { 0f, math.PI * .5f })
            {
                pose.HeadingRadians = yaw;
                var body = new UnitLayerPose(definition, pose, default, new UnitVisualState { VisualScale = 1 },
                    UnitVisualSystem.DefaultZoom, map);
                var layer = body.Get(UnitLayerKind.Chassis);
                var matrix = UnitLayerPose.RenderMatrix(layer, body.HullDepth).Value;
                Assert.Less(math.distance(matrix.c3.xyz - matrix.c1.xyz, new float3(1.5f, 4.75f, 2.5f)), .00001f);
                Assert.Greater(yaw == 0 ? matrix.c0.y : matrix.c2.y, .8f);
                Assert.Less(math.abs(math.dot(matrix.c1.xyz, matrix.c2.xyz)), .00001f);
                Assert.AreEqual(18, pose.Elevation);
            }
        }

        [Test]
        public void PrefabUsesItsOwnPivotAndKeepsTheBaseOnTheSlope()
        {
            using var blob = MapBlueprintBlob.Create(Ramp(), Allocator.Persistent);
            var map = new MapBlueprintSingleton { Blueprint = blob };
            var definition = new UnitDefinitionBlob { ChassisRadius = 1.2f, Space = new UnitSpace { BodyHeight = 1 } };
            var pose = new UnitPose { Position = new float2(1.5f, 2.5f), Elevation = 18 };
            var visual = new UnitVisualState { VisualScale = 1, Flags = UnitPresentationSpawner.PrefabBody };
            var body = new UnitLayerPose(definition, pose, default, visual, UnitVisualSystem.DefaultZoom, map);
            var frame = body.Get(UnitLayerKind.Chassis).Transform;
            var go = new GameObject();
            try
            {
                var model = go.AddComponent<AtlasMobileStudyAppearance>();
                model.StudyRadius = 1.7f;
                AtlasModelPose.Align(ref frame, model, definition.Identity, definition, default, map);
                var contact = frame.Position - math.rotate(frame.Rotation, math.up()) * frame.Scale;
                Assert.AreEqual(1.7f, frame.Scale);
                Assert.Less(math.distance(contact, new float3(1.5f, 4.75f, 2.5f)), .00001f);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [Test]
        public void LobeGuardPrefabTiltsAroundItsBaseOnlyOnContinuousTerrain()
        {
            using var fixture = new UnitVisualTestWorld();
            using var blob = MapBlueprintBlob.Create(Ramp(), Allocator.Persistent);
            using var legacy = MapBlueprintBlob.Create(Ramp(false), Allocator.Persistent);
            var definition = fixture.GetDefinition(311);
            var pose = new UnitPose { Position = new float2(1.5f, 2.5f), Elevation = 18 };
            var visual = new UnitVisualState { VisualScale = 1, Flags = UnitPresentationSpawner.PrefabBody };
            var body = new UnitLayerPose(definition, pose, default, visual, UnitVisualSystem.DefaultZoom,
                new MapBlueprintSingleton { Blueprint = blob });
            var frame = body.Get(UnitLayerKind.Chassis).Transform;
            var up = math.rotate(frame.Rotation, math.up());
            Assert.Less(up.x, -.4f);
            Assert.Less(math.distance(frame.Position - up * frame.Scale, new float3(1.5f, 4.75f, 2.5f)), .00001f);
            Assert.AreEqual(pose.Position, body.IconAnchor.xz);

            var old = new UnitLayerPose(definition, pose, default, visual, UnitVisualSystem.DefaultZoom,
                new MapBlueprintSingleton { Blueprint = legacy });
            var original = old.Get(UnitLayerKind.Chassis).Transform;
            Assert.AreEqual(pose.Center, original.Position);
            Assert.AreEqual(quaternion.identity, original.Rotation);
        }

        [Test]
        public void LegacyMapStructuresAndOtherDomainsKeepTheirElevation()
        {
            using var blob = MapBlueprintBlob.Create(Ramp(), Allocator.Persistent);
            using var legacy = MapBlueprintBlob.Create(Ramp(false), Allocator.Persistent);
            var pose = new UnitPose { Position = new float2(1.5f, 2.5f), Elevation = 18 };
            foreach (var domain in new[] { CombatDomain.Land, CombatDomain.Air, CombatDomain.SeaSurface, CombatDomain.Submerged })
            {
                var id = new UnitIdentity { Domain = domain };
                Check(id, new MapBlueprintSingleton { Blueprint = legacy });
                if (domain == CombatDomain.Land) id.Flags = UnitIdentity.StructureFlag;
                Check(id, new MapBlueprintSingleton { Blueprint = blob });
            }

            void Check(UnitIdentity identity, MapBlueprintSingleton map)
            {
                var def = new UnitDefinitionBlob { Identity = identity, ChassisRadius = 1 };
                var body = new UnitLayerPose(def, pose, default, new UnitVisualState { VisualScale = 1 },
                    UnitVisualSystem.DefaultZoom, map);
                Assert.AreEqual(pose.Center, body.IconAnchor);
                Assert.AreEqual(quaternion.identity, body.Get(UnitLayerKind.Chassis).Transform.Rotation);
            }
        }

        [Test]
        public void RadarOnlyContactClearsPreviouslyVisibleSlopePose()
        {
            using var blob = MapBlueprintBlob.Create(Ramp(), Allocator.Persistent);
            using var fixture = new UnitVisualTestWorld();
            var manager = fixture.Manager;
            manager.CreateEntity(typeof(IntelObserverSingleton));
            manager.SetComponentData(manager.CreateEntity(typeof(MapBlueprintSingleton)),
                new MapBlueprintSingleton { Blueprint = blob });
            var unit = fixture.Spawn(111, 4, new UnitPose { Position = new float2(1.5f, 2.5f) }, 0);
            var links = manager.GetComponentData<UnitLayerLinks>(unit);
            manager.AddComponentData(unit, new TeamIntel { Team0 = new IntelEcho { Mask = IntelMask.Optical } });
            fixture.Update();
            var visible = manager.GetComponentData<LocalTransform>(links.ChassisEntity);
            Assert.Less(math.rotate(visible.Rotation, math.up()).x, -.4f);
            var echo = new IntelEcho { Mask = IntelMask.Radar, Position = new float2(4) };
            manager.SetComponentData(unit, new TeamIntel { Team0 = echo });
            fixture.Update();
            foreach (var entity in new[] { links.ChassisEntity, links.ShadowEntity, links.IconEntity })
            {
                Assert.AreEqual(default(LocalTransform), manager.GetComponentData<LocalTransform>(entity));
                Assert.AreEqual(default(float4x4), manager.GetComponentData<LocalToWorld>(entity).Value);
            }
            Assert.AreEqual(new float3(4, 6.15f, 4), manager.GetComponentData<LocalTransform>(links.RadarSquare).Position);
        }
    }
}

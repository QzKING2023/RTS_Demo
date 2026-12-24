using System;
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
                Assert.AreEqual(triangles * 3, mesh.GetIndexCount(0));
                Assert.Greater(mesh.GetIndexCount(1), 0);
                renderer.SetMarkersVisible(false);
                var properties = new MaterialPropertyBlock();
                go.GetComponent<MeshRenderer>().GetPropertyBlock(properties);
                Assert.AreEqual(1, properties.GetFloat("_ShowTerrainFaces"));
                Assert.AreEqual(1, properties.GetFloat("_HideMarkers"));
            }
            finally { Object.DestroyImmediate(go); }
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
                var mesh = go.GetComponent<MeshFilter>().sharedMesh;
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
                Assert.AreEqual(0, properties.GetFloat("_ShowTerrainFaces"));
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

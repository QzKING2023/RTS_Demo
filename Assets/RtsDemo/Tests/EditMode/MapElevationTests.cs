using System.IO;
using System.Security.Cryptography;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Editor;
using RtsDemo.Map;
using RtsDemo.Presentation;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace RtsDemo.Tests
{
    public class MapElevationTests
    {
        [TestCase(float.NegativeInfinity, 2, 3, 4, 6, "Seabed")]
        [TestCase(0, float.NaN, 3, 4, 6, "Shallows")]
        [TestCase(0, 2, float.PositiveInfinity, 4, 6, "Water")]
        [TestCase(0, 2, 3, float.NaN, 6, "Plains")]
        [TestCase(0, 2, 3, 4, float.PositiveInfinity, "Plateau")]
        [TestCase(2, 1, 3, 4, 6, "Shallows")]
        [TestCase(0, 3, 3, 4, 6, "Water")]
        [TestCase(0, 2, 4, 4, 6, "Plains")]
        [TestCase(0, 2, 3, 7, 6, "Plateau")]
        public void InvalidElevationIdentifiesField(float bottom, float shelf, float water, float plain,
            float plateau, string field)
        {
            var heights = new MapElevations(bottom, shelf, water, plain, plateau);
            var error = Assert.Throws<System.InvalidOperationException>(() =>
                SymmetricMapGenerator.Generate(new int2(34, 26), 42, MapSymmetry.Rotational180, heights));
            Assert.That(error.Message, Does.Contain(field));
        }

        [TestCase(MapSymmetry.MirrorX)]
        [TestCase(MapSymmetry.MirrorZ)]
        public void NonUniformRampsJoinBothEndsAndKeepEdgesBlocked(MapSymmetry symmetry)
        {
            var heights = new MapElevations(-60, 1.1f, 3, 4, 10);
            var map = SymmetricMapGenerator.Generate(new int2(34, 26), 42, symmetry, heights);
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            int ramps = 0;
            for (int z = 0; z < map.Size.y; z++)
            for (int x = 0; x < map.Size.x; x++)
            {
                var p = new int2(x, z);
                var cell = map[p];
                if (cell.Ramp == RampDirection.None) continue;
                ramps++;
                var step = cell.Ramp switch
                {
                    RampDirection.PositiveX => new int2(1, 0),
                    RampDirection.NegativeX => new int2(-1, 0),
                    RampDirection.PositiveZ => new int2(0, 1),
                    _ => new int2(0, -1)
                };
                var side = new int2(step.y, -step.x);
                Assert.That(MapQuery.CanTraverse(ref blob.Value, p - step, p), Is.True);
                Assert.That(MapQuery.CanTraverse(ref blob.Value, p + step, p), Is.True);
                Assert.That(MapQuery.CanTraverse(ref blob.Value, p, p + side), Is.False);
                Assert.That(MapQuery.CanTraverse(ref blob.Value, p + side, p + step + side), Is.False);

                float low = heights[map[p - step].Tier], high = heights[map[p + step].Tier];
                float2 axis = step;
                float2 start = ((float2)p + .5f - .5f * axis) * 4;
                Assert.That(MapQuery.SurfaceHeight(cell, .5f - .5f * axis, heights), Is.EqualTo(low));
                Assert.That(MapQuery.SurfaceHeight(cell, .5f + .5f * axis, heights), Is.EqualTo(high));
                for (int i = -1; i <= 5; i++)
                {
                    float expected = i <= 0 ? low : i >= 4 ? high : low + (high - low) * i / 4;
                    Assert.That(MapQuery.TryGetSurfaceHeight(ref blob.Value, start + i * axis, out var y), Is.True);
                    Assert.That(y, Is.EqualTo(expected).Within(1e-5f));
                }

                var origin = new float3(start.x, (low + high) / 2, start.y);
                var velocity = new float3(axis.x, 0, axis.y);
                Assert.That(MapQuery.TryGetBallisticTerrainHit(ref blob.Value, origin, velocity, 0, 4, out var t), Is.True);
                Assert.That(t, Is.EqualTo(2).Within(1e-5f));
            }
            Assert.That(ramps, Is.EqualTo(4));
        }

        [TestCase(RampDirection.NegativeX, ElevationTier.Plateau)]
        [TestCase(RampDirection.PositiveX, ElevationTier.Plains)]
        [TestCase((RampDirection)255, ElevationTier.Plateau)]
        public void InvalidRampReportsItsLocation(RampDirection direction, ElevationTier landing)
        {
            var cells = new[] { new MapCell(ElevationTier.Plains),
                new MapCell(ElevationTier.Plains, direction), new MapCell(landing) };
            var map = new MapBlueprint(new int2(3, 1), 4, MapElevations.Default, MapSymmetry.MirrorZ,
                cells, System.Array.Empty<int2>());
            Assert.That(MapValidator.Validate(map), Has.Some.Contains(new int2(1, 0).ToString()));
        }

        [Test]
        public void OverviewIncludesDeepBasinAndRaisedPlateau()
        {
            var heights = new MapElevations(-60, 1, 3, 4, 10);
            var map = SymmetricMapGenerator.Generate(new int2(34, 26), 42, MapSymmetry.Rotational180, heights);
            var field = new GameObject("Terrain");
            var view = new GameObject("Overview");
            try
            {
                var bootstrap = field.AddComponent<SpectatorBootstrap>();
                field.GetComponent<BattlefieldRenderer>().Build(map);
                var camera = view.AddComponent<Camera>();
                camera.enabled = false;
                camera.aspect = 16f / 9;
                camera.transform.rotation = Quaternion.Euler(35, 0, 0);
                bootstrap.ConfigureCameraBounds(view.AddComponent<StrategicZoomController>(), map);
                var mesh = field.GetComponent<MeshFilter>().sharedMesh;
                Assert.That(mesh.bounds.min.y, Is.EqualTo(-60).Within(.001f));
                Assert.That(mesh.bounds.max.y, Is.InRange(10f, 10.1f));
                foreach (Vector3 p in mesh.vertices)
                {
                    var v = camera.WorldToViewportPoint(p);
                    if (v.x < 0 || v.x > 1 || v.y < 0 || v.y > 1 ||
                        v.z < camera.nearClipPlane || v.z > camera.farClipPlane)
                        Assert.Fail($"Terrain at {p} outside overview at {v}");
                }
            }
            finally
            {
                Object.DestroyImmediate(view);
                Object.DestroyImmediate(field);
            }
        }

        [TestCase(1)]
        [TestCase(4)]
        public void LaunchCloneIncludesIndependentElevations(int seats)
        {
            var config = MatchLaunchConfig.CreateDefault(seats);
            config.Elevations = new MapElevations(-3, 1, 3, 4, 10);
            var map = config.Clone().BuildMap();
            Assert.That(map.Elevations, Is.EqualTo(config.Elevations));
            Assert.That(map.MassDeposits.Length, Is.EqualTo(seats == 4 ? 76 : 12));
            if (seats == 1)
            {
                using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
                for (int x = 0; x < map.Size.x; x++)
                {
                    var p = new int2(x, 15);
                    if (map[p].Ramp != RampDirection.NegativeX) continue;
                    float[] expected = map[p].Tier == ElevationTier.Seabed
                        ? new float[] { -3, -2, -1, 0, 1 } : new float[] { 4, 5.5f, 7, 8.5f, 10 };
                    for (int i = 0; i <= 4; i++)
                    {
                        var xz = new float2(4 * x + 4 - i, 62);
                        Assert.That(MapQuery.TryGetSurfaceHeight(ref blob.Value, xz, out var y), Is.True);
                        Assert.That(y, Is.EqualTo(expected[i]));
                        TestContext.WriteLine($"{map[p].Tier} ramp at {p}, xz {xz}, y {y}");
                    }
                }
            }
            if (seats == 1 && System.Environment.GetEnvironmentVariable("RTS_MAP_CAPTURE") == "1")
                CaptureRamps(map);
            config.Elevations = default;
            Assert.That(config.Validate(out _), Is.False);
        }

        private static void CaptureRamps(MapBlueprint map)
        {
            var field = new GameObject("Ramps");
            var view = new GameObject("Capture");
            var target = new RenderTexture(1280, 720, 24);
            var image = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var opaque = new Material(Shader.Find(SpectatorSceneSetup.OpaqueShader));
            var overlay = new Material(Shader.Find(SpectatorSceneSetup.OverlayShader));
            try
            {
                field.layer = 30;
                var terrain = field.AddComponent<BattlefieldRenderer>();
                terrain.SetMaterials(opaque, overlay);
                terrain.Build(map);
                var camera = view.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << field.layer;
                camera.orthographic = true;
                camera.orthographicSize = 15;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Palette.GetColor(PaletteToken.TerrainSeabed);
                camera.allowHDR = camera.allowMSAA = false;
                camera.targetTexture = target;
                var rotation = Quaternion.Euler(39, -10, 0);
                var focus = new Vector3(24, 3, 62);
                view.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * 80, rotation);
                target.Create();
                RenderPipeline.SubmitRenderRequest(camera, new RenderPipeline.StandardRequest { destination = target });
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                Directory.CreateDirectory("Logs/Temp");
                File.WriteAllBytes("Logs/Temp/ramps.png", image.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                Object.DestroyImmediate(view);
                Object.DestroyImmediate(field);
                Object.DestroyImmediate(opaque);
                Object.DestroyImmediate(overlay);
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(image);
            }
        }

        [TestCase(-3, 2, 6)]
        [TestCase(0, 1, 6)]
        [TestCase(0, 2, 10)]
        public void GeneratedAndBakedHeightsChangeOneTier(float seabed, float shallows, float plateau)
        {
            var elevations = new MapElevations(seabed, shallows, 3, 4, plateau);
            var map = SymmetricMapGenerator.Generate(new int2(34, 26), 42, MapSymmetry.Rotational180, elevations);
            Assert.That(MapValidator.Validate(map), Is.Empty);
            Assert.That(map.WaterY, Is.EqualTo(3));
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            Assert.That(blob.Value.WaterY, Is.EqualTo(3));
            float[] expected = { seabed, shallows, 4, plateau };
            for (int z = 0; z < map.Size.y; z++)
            for (int x = 0; x < map.Size.x; x++)
            {
                var p = new int2(x, z);
                if (map[p].Ramp != RampDirection.None) continue;
                float height = expected[(int)map[p].Tier];
                Assert.That(map.Elevations[map[p].Tier], Is.EqualTo(height));
                Assert.That(MapQuery.TryGetSurfaceHeight(ref blob.Value, ((float2)p + .5f) * 4, out var y), Is.True);
                Assert.That(y, Is.EqualTo(height));
            }
        }

        [Test]
        public void LegacyTwinStraitsMatchesRecordedTerrainAndPassage()
        {
            var map = SymmetricMapGenerator.Generate(new int2(34, 26), 42, MapSymmetry.Rotational180);
            Assert.That(map.CellSize, Is.EqualTo(4));
            Assert.That(map.WaterY, Is.EqualTo(3));
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            using var buffer = new MemoryStream();
            using var writer = new BinaryWriter(buffer);
            for (int z = 0; z < map.Size.y; z++)
            for (int x = 0; x < map.Size.x; x++)
            {
                var p = new int2(x, z);
                writer.Write((byte)map[p].Tier);
                writer.Write((byte)map[p].Ramp);
                MapQuery.TryGetSurfaceHeight(ref blob.Value, ((float2)p + .5f) * map.CellSize, out var y);
                writer.Write(y);
                writer.Write(MapQuery.CanTraverse(ref blob.Value, p, p + new int2(1, 0)));
                writer.Write(MapQuery.CanTraverse(ref blob.Value, p, p + new int2(0, 1)));
            }
            foreach (var p in map.MassDeposits)
            {
                writer.Write(p.x);
                writer.Write(p.y);
            }
            using var sha = SHA256.Create();
            var hash = System.BitConverter.ToString(sha.ComputeHash(buffer.ToArray())).Replace("-", "");
            Assert.That(hash, Is.EqualTo("F2B3B3CEC84FFAE83ED8D82053BF01114B7253835C64E5801FFA6A5E0AF96F8D"));
        }
    }
}

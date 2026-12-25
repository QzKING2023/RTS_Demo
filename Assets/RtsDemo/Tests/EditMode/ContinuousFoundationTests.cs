using System;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests
{
    public class ContinuousFoundationTests
    {
        BlobAssetReference<UnitCatalogBlob> catalog;

        [SetUp]
        public void SetUp()
        {
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            try { catalog = UnitCatalogBlob.Create(asset, Allocator.Persistent); }
            finally { UnitVisualTestWorld.DestroyCatalog(asset); }
        }

        [TearDown]
        public void TearDown() => catalog.Dispose();

        UnitDefinitionBlob Unit(ushort id)
        {
            Assert.IsTrue(catalog.Value.TryGetById(id, out var def));
            return def;
        }

        static BlobAssetReference<MapBlueprintBlob> Terrain(Func<int, int, MapCell> tile,
            bool continuous = true, float plateau = 6)
        {
            var cells = new MapCell[9 * 9];
            for (int i = 0; i < cells.Length; i++) cells[i] = tile(i % 9, i / 9);
            return MapBlueprintBlob.Create(new MapBlueprint(new int2(9), 4,
                new MapElevations(-11, -3, 3, 4, plateau), MapSymmetry.MirrorX,
                cells, Array.Empty<int2>(), bakeCliffs: continuous), Allocator.Persistent);
        }

        static MapCell Ramp(int x, int z) => new(ElevationTier.Plains,
            x < 4 ? RampDirection.PositiveX : x > 4 ? RampDirection.NegativeX : RampDirection.None);

        [Test]
        public void ClippedRampHasLevelBodyAndOneStaticSkirtWithoutEditingHeights()
        {
            using var blob = Terrain(Ramp);
            ref var map = ref blob.Value;
            var def = Unit(109);
            var center = new float2(2);
            Assert.IsTrue(map.HeightField.TryHeight(center, out var before));
            var site = UnitPlacement.At(ref map, def, center);
            Assert.IsTrue(site.Allowed);
            Assert.AreEqual(5, before);
            Assert.AreEqual(4 + 4f / 3, site.BottomY, .00001f);
            var model = Object.Instantiate(Resources.Load<GameObject>("UnitAppearances/109"))
                .GetComponent<AtlasStructureAppearance>();
            try
            {
                int count = model.SeatRegions.Length;
                for (int i = 0; i < 2; i++)
                {
                    var frame = LocalTransform.FromPositionRotationScale(site.Center, quaternion.identity, def.ChassisRadius);
                    AtlasModelPose.Align(ref frame, model, def.Identity, def, default,
                        new MapBlueprintSingleton { Blueprint = blob });
                    Assert.AreEqual(math.up(), math.rotate(frame.Rotation, math.up()));
                    Assert.AreEqual(count + 1, model.SeatRegions.Length);
                    var skirt = model.SeatRegions[^1].transform;
                    Assert.IsNotNull(skirt.GetComponent<MeshFilter>().sharedMesh);
                    Assert.IsNull(skirt.GetComponent<Collider>());
                    Assert.AreEqual(4 + 2f / 3 - .02f, frame.Position.y +
                        (skirt.localPosition.y - skirt.localScale.y * .5f) * frame.Scale, .00001f);
                    Assert.IsTrue(skirt.gameObject.activeSelf);
                    model.SetInstanced(true);
                    Assert.IsFalse(model.Skirt.forceRenderingOff);
                    Assert.IsTrue(model.Foundation.GetComponent<Renderer>().forceRenderingOff);
                    model.ResetArmyModel();
                    Assert.IsFalse(model.Skirt.gameObject.activeSelf);
                }
            }
            finally { Object.DestroyImmediate(model.gameObject); }
            Assert.IsTrue(map.HeightField.TryHeight(center, out var after));
            Assert.AreEqual(before, after);
            Assert.IsFalse(UnitPlacement.At(ref map, Unit(108), center).Allowed);
            using var legacy = Terrain(Ramp, false);
            Assert.IsFalse(UnitPlacement.At(ref legacy.Value, def, center).Allowed);
        }

        [Test]
        public void NarrowWallInsideEdgeRejectsEvenWhenCenterAndCornersAreFlat()
        {
            using var blob = Terrain((x, z) => new MapCell(x == 4 && z == 3
                ? ElevationTier.Plateau : ElevationTier.Plains), plateau: 4.5f);
            ref var map = ref blob.Value;
            // 核心中心和四角都在平原，南边中段跨到半米高的独立崖面。
            var site = UnitPlacement.At(ref map, Unit(175), new float2(18));
            Assert.AreEqual(PlacementBlock.Terrain, site.Reason);
            // 母厂恰好贴边，不能把占地外的高台算进基座。
            Assert.IsTrue(UnitPlacement.At(ref map, Unit(108), new float2(18)).Allowed);
        }

        [Test]
        public void CanalFactoryMayStraddleEitherSideButGeneratorAndCoreCannot()
        {
            using var blob = MapBlueprintBlob.Create(
                CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint(), Allocator.Persistent);
            ref var map = ref blob.Value;
            foreach (float x in new[] { 147.33333f, 148.66667f })
            {
                var center = new float2(x, 114);
                var site = UnitPlacement.At(ref map, Unit(108), center);
                Assert.IsTrue(site.Allowed);
                Assert.AreEqual(x < 148 ? HeightBand.Ground : HeightBand.SeaSurface, site.Space.Band);
                Assert.Greater(site.BottomY, map.WaterY);
                Assert.IsTrue(AtlasFactoryExit.HasSiteExit(ref map, ref catalog.Value, 108, center));
                Assert.IsFalse(UnitPlacement.At(ref map, Unit(171), center).Allowed);
                Assert.IsFalse(UnitPlacement.At(ref map, Unit(175), center).Allowed);
            }
            // 一格储仓贴水线两侧都可建，不把水下坡度当作浮台坡度。
            Assert.IsTrue(UnitPlacement.At(ref map, Unit(172), new float2(147.33333f, 114)).Allowed);
            Assert.IsTrue(UnitPlacement.At(ref map, Unit(172), new float2(148.66667f, 114)).Allowed);
        }

        [Test]
        public void IsolatedPlateauFitsFactoryButHasNoEngineerExit()
        {
            using var blob = Terrain((x, z) => new MapCell(x == 4 && z == 4
                ? ElevationTier.Plateau : ElevationTier.Plains));
            ref var map = ref blob.Value;
            var p = new float2(18);
            Assert.IsTrue(UnitPlacement.At(ref map, Unit(108), p).Allowed);
            Assert.IsFalse(AtlasFactoryExit.HasSiteExit(ref map, ref catalog.Value, 108, p));
            Assert.IsTrue(AtlasFactoryExit.HasSiteExit(ref map, ref catalog.Value, 108, new float2(6)));
            Assert.IsFalse(AtlasFactoryExit.CanStart(ref map, 108, new float2(6), Unit(114)));
        }

        [Test]
        public void ShoreFactoryNeedsConnectedWaterForActualShipOrder()
        {
            using var coast = Terrain((x, z) => new MapCell(z >= 5 ? ElevationTier.Seabed : ElevationTier.Plains));
            using var inland = Terrain((x, z) => new MapCell(z >= 6 ? ElevationTier.Seabed : ElevationTier.Plains));
            var ship = Unit(114);
            var center = new float2(18);
            Assert.IsTrue(AtlasFactoryExit.CanStart(ref coast.Value, 108, center, ship));
            Assert.IsFalse(AtlasFactoryExit.CanStart(ref inland.Value, 108, center, ship));
            Assert.IsTrue(AtlasFactoryExit.HasSiteExit(ref inland.Value, ref catalog.Value, 108, center));
        }

        [Test]
        public void OnlyConnectedSameSeatRingGrantsPassageAndQuoteIgnoresOccupants()
        {
            using var blob = Terrain((x, z) => new MapCell(ElevationTier.Plains));
            ref var map = ref blob.Value;
            using var buildings = new NativeList<AtlasFactoryExit.Obstacle>(Allocator.Temp);
            var center = new float2(18);
            var tank = Unit(111);
            buildings.Add(new AtlasFactoryExit.Obstacle(1, 0, Unit(108), new UnitPose { Position = center }, 4));
            var store = Unit(172);
            for (int z = -2; z <= 2; z++)
            for (int x = -2; x <= 2; x++)
                if (math.max(math.abs(x), math.abs(z)) == 2)
                    buildings.Add(new AtlasFactoryExit.Obstacle((uint)buildings.Length + 1, 0, store,
                        new UnitPose { Position = center + new float2(x, z) * (4f / 3) }, 4));
            Assert.IsTrue(AtlasFactoryExit.HasBuildingExit(ref map, buildings, 0, tank));
            for (int i = 1; i < buildings.Length; i++) buildings.ElementAt(i).Seat = 4;
            Assert.IsFalse(AtlasFactoryExit.HasBuildingExit(ref map, buildings, 0, tank));
            Assert.IsTrue(AtlasFactoryExit.CanStart(ref map, 108, center, tank));
        }
    }
}

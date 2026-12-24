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

namespace RtsDemo.Tests
{
    public class MovementSupportTests
    {
        static UnitDefinitionBlob Vehicle(ushort id = 122, float radius = 4) => new()
        {
            Identity = new UnitIdentity { UnitId = id, Faction = Faction.Atlas, Domain = CombatDomain.Land },
            ChassisRadius = radius,
            Space = new UnitSpace { BodyHeight = 2, Band = HeightBand.Ground }
        };

        // 两个四米坡在 X=32 相接。改变折坡高度即可隔离底盘间隙和悬挂余量。
        static BlobAssetReference<MapBlueprintBlob> Fold(float rise, bool valley = false, bool bake = true)
        {
            var cells = new MapCell[16 * 16];
            for (int i = 0; i < cells.Length; i++)
            {
                int x = i % 16;
                cells[i] = x is 7 or 8
                    ? new MapCell(ElevationTier.Plains, (x == 7) != valley ? RampDirection.PositiveX : RampDirection.NegativeX)
                    : new MapCell(valley ? ElevationTier.Plateau : ElevationTier.Plains);
            }
            var map = new MapBlueprint(new int2(16), 4, new MapElevations(-11, -3, 3, 4, 4 + rise),
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: bake);
            return MapBlueprintBlob.Create(map, Allocator.Persistent);
        }

        static UnitPose East(float x) => new() { Position = new float2(x, 34), HeadingRadians = math.PI * .5f };

        static UnitLayerPose Visual(BlobAssetReference<MapBlueprintBlob> blob, UnitDefinitionBlob def, UnitPose pose) =>
            new(def, pose, default, new UnitVisualState { VisualScale = 1 }, UnitVisualSystem.DefaultZoom,
                new MapBlueprintSingleton { Blueprint = blob });

        [Test]
        public void LowWallWithinClearanceFallsBackToCenterFace()
        {
            // 原姿态样图及向右平移四米的同一处低落差，排除地图外边界的影响。
            foreach (int padding in new[] { 0, 1 })
            {
                int width = 2 + 2 * padding;
                var cells = new MapCell[width * 2];
                for (int i = 0; i < cells.Length; i++) cells[i] = new MapCell(ElevationTier.Plains);
                cells[padding] = new MapCell(ElevationTier.Plains, RampDirection.PositiveX);
                cells[padding + 1] = new MapCell(ElevationTier.Plains, RampDirection.NegativeX);
                var map = new MapBlueprint(new int2(width, 2), 4, MapElevations.Default, MapSymmetry.MirrorX,
                    cells, Array.Empty<int2>(), bakeCliffs: true);
                using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
                var pose = new UnitPose { Position = new float2(1 + 4 * padding, 2.5f) };
                var def = Vehicle(0, 2);
                Assert.IsFalse(MovementSupport.TryGet(ref blob.Value, def, pose, out _));
                var body = Visual(blob, def, pose);
                var layer = body.Get(UnitLayerKind.Chassis);
                var matrix = UnitLayerPose.RenderMatrix(layer, body.HullDepth).Value;
                float3 contact = new float3(pose.Position.x, 4.5f, pose.Position.y);
                Assert.Less(math.distance(contact, matrix.c3.xyz - matrix.c1.xyz), .00001f);
                Assert.Less(math.distance(math.normalize(matrix.c1.xyz), math.normalize(new float3(-.5f, 1, 0))), .00001f);
            }
        }

        [Test]
        public void LongChassisRejectsCrestThatShortChassisClears()
        {
            using var blob = Fold(2);
            var pose = East(32);
            Assert.IsTrue(MovementSupport.TryGet(ref blob.Value, Vehicle(), pose, out var longBody));
            Assert.IsFalse(longBody.Allowed);
            Assert.AreEqual(6, Visual(blob, Vehicle(), pose).IconAnchor.y - Vehicle().Space.HalfHeight, .0001f);
            Assert.IsTrue(MovementSupport.TryGet(ref blob.Value, Vehicle(111, .6f), pose, out var tank));
            Assert.IsTrue(tank.Allowed);
        }

        [Test]
        public void SuspensionRaisesBodyOnlyBeyondClearance()
        {
            using var blob = Fold(1.5f);
            var def = Vehicle();
            var pose = East(32);
            Assert.IsTrue(MovementSupport.TryGet(ref blob.Value, def, pose, out var support));
            Assert.IsTrue(support.Allowed);
            Assert.AreEqual(4.35f, support.Height, .0001f);
            Assert.AreEqual(.1f, support.ClearanceRemaining, .0001f);
            var site = DomainMovement.Sweep(ref blob.Value, def, pose, pose.Position, pose.HeadingRadians);
            Assert.IsTrue(site.Allowed);
            Assert.AreEqual(5.5f, site.TerrainY, .0001f);
            Assert.AreEqual(support.Height, site.BottomY, .0001f);
            Assert.AreEqual(site.Center.y, Visual(blob, def, pose).IconAnchor.y, .0001f);
        }

        [Test]
        public void SharpValleyBlocksBothDirectionsBeforeTheFoot()
        {
            using var blob = Fold(2, valley: true);
            foreach (float x in new[] { 16f, 48f })
            {
                var site = UnitPlacement.Sweep(ref blob.Value, Vehicle(), East(x).Position, East(64 - x).Position);
                Assert.AreEqual(PlacementBlock.GroundClearance, site.Reason);
                Assert.Greater((site.BlockedAt.x - 32) * (x - 32), 0);
            }
        }

        [Test]
        public void TraversalRejectsInteriorCrestBetweenLegalEndpoints()
        {
            using var blob = Fold(1.6875f);
            var def = Vehicle();
            foreach (float x in new[] { 30f, 34f })
            {
                var pose = East(x);
                Assert.IsTrue(DomainMovement.Sweep(ref blob.Value, def, pose, pose.Position, pose.HeadingRadians).Allowed);
            }
            var left = TraversalCell.Evaluate(ref blob.Value, def, new int2(7, 8));
            var right = TraversalCell.Evaluate(ref blob.Value, def, new int2(8, 8));
            Assert.IsTrue(left.Allowed && right.Allowed);
            Assert.IsFalse(left.CanCross(0) || right.CanCross(2));
            Assert.IsTrue(left.CanCross(1) && right.CanCross(1));
        }

        [Test]
        public void TurnChecksIntermediateSupportEvenWithoutTranslation()
        {
            using var blob = Fold(2);
            var def = Vehicle();
            var pose = new UnitPose { Position = East(32).Position };
            Assert.IsTrue(DomainMovement.Sweep(ref blob.Value, def, pose, pose.Position, 0).Allowed);
            Assert.AreEqual(PlacementBlock.GroundClearance,
                DomainMovement.Sweep(ref blob.Value, def, pose, pose.Position, math.PI).Reason);
        }

        [Test]
        public void SupportNormalIsContinuousAcrossTriangleEdge()
        {
            using var blob = Fold(2);
            var def = Vehicle(111, .6f);
            Assert.IsTrue(MovementSupport.TryGet(ref blob.Value, def, East(29.999f), out var a));
            Assert.IsTrue(MovementSupport.TryGet(ref blob.Value, def, East(30.001f), out var b));
            Assert.Less(math.distance(a.Normal, math.normalize(new float3(-.5f, 1, 0))), .0001f);
            Assert.Less(math.distance(a.Normal, b.Normal), .0001f);
            Assert.AreEqual(.001f, b.Height - a.Height, .00001f);
            var rotation = MovementSupport.Rotation(East(30).HeadingRadians, a.Normal);
            Assert.Less(math.distance(a.Normal, math.rotate(rotation, math.up())), .0001f);
            Assert.Greater(math.forward(rotation).y, .4f);
        }

        [Test]
        public void CanalShouldersAndFootKeepClearanceOnBothBanks()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            foreach (int z in new[] { 108, 120 })
            for (int bank = 0; bank < 2; bank++)
            {
                float2 from = new float2(184, z), to = new float2(140, z);
                if (bank == 1)
                {
                    from = (float2)blob.Value.HeightField.Size - from;
                    to = (float2)blob.Value.HeightField.Size - to;
                }
                var site = UnitPlacement.Sweep(ref blob.Value, Vehicle(), from, to);
                Assert.IsTrue(site.Allowed, $"{site.Reason} {site.BlockedAt}");
                Assert.AreEqual(4, site.BottomY, .0001f);
            }
        }

        [Test]
        public void LegacyMapKeepsTierHeightAndDiskRules()
        {
            using var blob = Fold(2, bake: false);
            var def = Vehicle();
            var pose = East(32);
            Assert.IsFalse(MovementSupport.TryGet(ref blob.Value, def, pose, out _));
            var site = DomainMovement.Sweep(ref blob.Value, def, pose, pose.Position, 0);
            Assert.AreEqual(UnitPlacement.At(ref blob.Value, def, pose.Position).Reason, site.Reason);
            Assert.AreEqual(6, site.BottomY, .0001f);
        }
    }
}

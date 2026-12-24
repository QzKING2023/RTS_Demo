using System;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class OrientedFootprintTests
    {
        static UnitDefinitionBlob Unit(ushort id, float radius, CombatDomain domain = CombatDomain.Land) => new()
        {
            Identity = new UnitIdentity { Faction = Faction.Atlas, UnitId = id, Domain = domain },
            ChassisRadius = radius,
            Space = new UnitSpace
            {
                Band = domain == CombatDomain.Submerged ? HeightBand.Deep :
                    domain == CombatDomain.SeaSurface ? HeightBand.SeaSurface : HeightBand.Ground,
                BodyHeight = domain == CombatDomain.Submerged ? .8f : 1.8f
            }
        };

        static BlobAssetReference<MapBlueprintBlob> Sample(Func<int, int, ElevationTier> tier, bool bake = true)
        {
            var cells = new MapCell[121];
            for (int z = 0; z < 11; z++)
            for (int x = 0; x < 11; x++)
                cells[z * 11 + x] = new MapCell(tier(x, z));
            var map = new MapBlueprint(new int2(11), 4, MapElevations.Default, MapSymmetry.Rotational180,
                cells, Array.Empty<int2>(), bakeCliffs: bake);
            return MapBlueprintBlob.Create(map, Allocator.Persistent);
        }

        static ElevationTier Corridor(int x, int z) =>
            x >= 4 && x <= 6 ? ElevationTier.Plains : ElevationTier.Plateau;

        static ElevationTier Pillar(int x, int z) =>
            x == 5 && z == 5 ? ElevationTier.Plateau : ElevationTier.Plains;

        static bool Pass(ref MapBlueprintBlob map, UnitDefinitionBlob def, float2 from, float2 to,
            float start, float end) => DomainMovement.Sweep(ref map, def,
                new UnitPose { Position = from, HeadingRadians = math.radians(start) }, to, math.radians(end)).Allowed;

        [Test]
        public void ColossusCanDriveButCannotReverseHeadingInTwelveMetreGap()
        {
            using var blob = Sample(Corridor);
            var unit = Unit(122, 4);
            var p = new float2(22, 16);
            Assert.IsTrue(Pass(ref blob.Value, unit, p, new float2(22, 28), 0, 0));
            Assert.IsTrue(Pass(ref blob.Value, unit, p, p, 180, 180));
            Assert.IsFalse(Pass(ref blob.Value, unit, p, p, 0, 180));
            Assert.IsFalse(Pass(ref blob.Value, unit, p, p - new float2(0, .1f), 0, -180));
            Assert.IsTrue(Pass(ref blob.Value, unit, p, p, 179, -179));
        }

        [Test]
        public void TurningWhileMovingClipsPillarOnBothRotatedRoutes()
        {
            using var blob = Sample(Pillar);
            var unit = Unit(122, 4);
            var a = new float2(10, 14);
            var b = new float2(34, 14);
            Assert.IsTrue(Pass(ref blob.Value, unit, a, a, -45, -45));
            Assert.IsTrue(Pass(ref blob.Value, unit, b, b, 45, 45));
            Assert.IsTrue(Pass(ref blob.Value, unit, a, b, 90, 90));
            Assert.IsFalse(Pass(ref blob.Value, unit, a, b, -45, 45));
            Assert.IsFalse(Pass(ref blob.Value, unit, 44f - a, 44f - b, 135, 225));

            // 仅一个方向的半周会擦到高台。长段和单步都不能因旋转地图或镜像而放行。
            a = new float2(14.1f, 18);
            b = new float2(14.1f, 14);
            CheckHalfTurn(ref blob.Value, unit, a, b);
            CheckHalfTurn(ref blob.Value, unit, new float2(14.48f, 15.88f), new float2(14.48f, 15.8267f));
            // 明确偏向一侧时仍只检查较短的弧。
            Assert.IsTrue(Pass(ref blob.Value, unit, a, b, 0, -179));
            Assert.IsFalse(Pass(ref blob.Value, unit, a, b, 0, 179));
            Assert.IsTrue(Pass(ref blob.Value, unit, new float2(10, 18), new float2(10, 14), 0, 180));
        }

        static void CheckHalfTurn(ref MapBlueprintBlob map, UnitDefinitionBlob unit, float2 a, float2 b)
        {
            Assert.IsFalse(Pass(ref map, unit, a, b, 0, 180));
            Assert.IsFalse(Pass(ref map, unit, a, b, 0, -180));
            Assert.IsFalse(Pass(ref map, unit, 44f - a, 44f - b, 180, 0));
            Assert.IsFalse(Pass(ref map, unit, new float2(44f - a.x, a.y), new float2(44f - b.x, b.y), 0, 180));
            Assert.IsFalse(Pass(ref map, unit, a, b, 0, -179.99997f));
        }

        [Test]
        public void ArcBetweenClearChordEndsStillTouchesWall()
        {
            using var blob = Sample(Pillar);
            var unit = Unit(122, 4);
            var p = new float2(22, 13.102f);
            Assert.IsTrue(Pass(ref blob.Value, unit, p, p, -3.9f, -3.9f));
            Assert.IsTrue(Pass(ref blob.Value, unit, p, p, 3.9f, 3.9f));
            Assert.IsFalse(Pass(ref blob.Value, unit, p, p, -3.9f, 3.9f));
        }

        [Test]
        public void LightTankDiskCanSkimCornerButCannotCrossIt()
        {
            using var blob = Sample(Pillar);
            var unit = Unit(111, .6f);
            var a = new float2(10, 29);
            Assert.IsTrue(Pass(ref blob.Value, unit, a, a.yx, 0, 180));
            a.y += .2f;
            Assert.IsFalse(Pass(ref blob.Value, unit, a, a.yx, 0, 180));
        }

        [Test]
        public void ArtilleryBarrelDoesNotExtendTrackFootprint()
        {
            using var blob = Sample(Pillar);
            var unit = Unit(126, 1.25f);
            var a = new float2(22, 18.1f);
            var b = new float2(22, 18.4f);
            Assert.IsTrue(Pass(ref blob.Value, unit, a, a, 0, 0));
            Assert.IsFalse(Pass(ref blob.Value, unit, a, b, 0, 0));
            Assert.IsTrue(Pass(ref blob.Value, unit, b, b, 90, 90));
        }

        [Test]
        public void SurfaceShipAndSubmarineNeedRoomToSwingTheirBows()
        {
            using var blob = Sample((x, z) => x == 5 ? ElevationTier.Seabed : ElevationTier.Plains);
            var p = new float2(22);
            foreach (var unit in new[] { Unit(117, 1.2f, CombatDomain.SeaSurface), Unit(120, 1.1f, CombatDomain.Submerged) })
            {
                Assert.IsTrue(Pass(ref blob.Value, unit, p, new float2(22, 28), 0, 0));
                Assert.IsFalse(Pass(ref blob.Value, unit, p, p, 0, 180));
                Assert.IsFalse(Pass(ref blob.Value, unit, p, p, 90, 90));
            }
        }

        [Test]
        public void CrossfireCanalMapEdgeBlocksTurnAndItsRotatedCounterpart()
        {
            var canal = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(canal, Allocator.Persistent);
            var unit = Unit(122, 4);
            var a = new float2(80, 6);
            var b = (float2)canal.Size * canal.CellSize - a;
            Assert.IsTrue(Pass(ref blob.Value, unit, a, a + new float2(4, 0), 90, 90));
            Assert.IsTrue(Pass(ref blob.Value, unit, b, b - new float2(4, 0), -90, -90));
            Assert.IsFalse(Pass(ref blob.Value, unit, a, a, 90, -90));
            Assert.IsFalse(Pass(ref blob.Value, unit, b, b, -90, 90));
        }

        [Test]
        public void MovementCommitRejectsColossusReversalButAcceptsForwardOrder()
        {
            var cells = new MapCell[21 * 21];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i % 21 is 8 or 12 ? ElevationTier.Plateau : ElevationTier.Plains);
            var map = new MapBlueprint(new int2(21), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, Array.Empty<int2>(), bakeCliffs: true);
            using var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 3, 3, 175, 122), CombatTestWorld.Funded(4, 17, 17, 175)
            } });
            var host = game.Units[1];
            game.Place(host, 42, 42);
            var pose = game.Pose(1);
            pose.HeadingRadians = 0;
            game.Manager.SetComponentData(host, pose);
            var order = new LandOrder { HasGoal = true, GoalCell = new int2(10), HasDestination = true,
                Destination = new float2(42, 41) };
            game.Manager.SetComponentData(host, order);
            game.Step();
            Assert.AreEqual(pose.Position, game.Pose(1).Position);
            Assert.AreEqual(0f, game.Pose(1).HeadingRadians);
            order.Destination.y = 43;
            game.Manager.SetComponentData(host, order);
            game.Step();
            Assert.Greater(game.Pose(1).Position.y, 42f);
        }

        [Test]
        public void DestroyerCannotTurnInPlaceThroughShore()
        {
            var cells = new MapCell[400];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i % 20 < 3 || i % 20 >= 17 ? ElevationTier.Plains : ElevationTier.Seabed);
            var map = new MapBlueprint(new int2(20), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, Array.Empty<int2>(), bakeCliffs: true);
            using var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 1, 2, 175, 117), CombatTestWorld.Funded(4, 18, 17, 175)
            } });
            var ship = game.Units[1];
            game.Place(ship, 14, 42);
            var pose = game.Pose(1);
            // 岸线在 X=12，朝西偏转到 50 度时舰艏越过岸线。
            pose.HeadingRadians = math.radians(-48f);
            game.Manager.SetComponentData(ship, pose);
            var order = new LandOrder { HasGoal = true, GoalCell = new int2(3, 10), HasDestination = true,
                Destination = new float2(13.5f, 42) };
            game.Manager.SetComponentData(ship, order);
            game.Step();
            Assert.AreEqual(pose.Position, game.Pose(1).Position);
            Assert.AreEqual(pose.HeadingRadians, game.Pose(1).HeadingRadians);
            order.Destination.x = 15;
            game.Manager.SetComponentData(ship, order);
            game.Step();
            Assert.Greater(game.Pose(1).HeadingRadians, pose.HeadingRadians);
        }

        [Test]
        public void MapWithoutHeightFieldKeepsLegacyDisk()
        {
            using var blob = Sample(Corridor, false);
            var p = new float2(22);
            Assert.IsTrue(Pass(ref blob.Value, Unit(122, 4), p, p, 0, 180));
        }
    }
}

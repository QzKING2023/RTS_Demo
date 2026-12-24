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
    public class DirectionalSlopeTests
    {
        static BlobAssetReference<MapBlueprintBlob> Ridge(float rise, bool bake = true)
        {
            var cells = new MapCell[8 * 4];
            for (int i = 0; i < cells.Length; i++)
            {
                int x = i % 8;
                cells[i] = new MapCell(ElevationTier.Plains, x == 3 ? RampDirection.PositiveX :
                    x == 4 ? RampDirection.NegativeX : RampDirection.None);
            }
            var map = new MapBlueprint(new int2(8, 4), 4, new MapElevations(-11, -3, 3, 4, 4 + rise),
                MapSymmetry.MirrorX, cells, Array.Empty<int2>(), bakeCliffs: bake);
            return MapBlueprintBlob.Create(map, Allocator.Persistent);
        }

        static Body Vehicle(ushort id = 111, int facing = 1)
        {
            float heading = facing * math.PI * .5f;
            return new Body
            {
                Def = new UnitDefinitionBlob
                {
                    Identity = new UnitIdentity { UnitId = id, Domain = CombatDomain.Land, Faction = Faction.Atlas },
                    ChassisRadius = .6f,
                    Space = new UnitSpace { BodyHeight = 2, Band = HeightBand.Ground },
                    Combat = new UnitCombatStats { MoveSpeed = .25f * MatchState.TickRate }
                },
                Pose = new UnitPose { Position = new float2(14, 6), HeadingRadians = heading },
                StartHeading = heading
            };
        }

        static float Step(ref MapBlueprintBlob map, ref Body body, int direction, float lateral = 0)
        {
            var grid = new SpatialGrid();
            grid.Reset(map.Size, 1, map.CellSize, 1);
            try
            {
                float2 from = body.Pose.Position;
                bool advanced = LandMovement.Advance(ref map, ref grid, default, 0, ref body,
                    from + new float2(direction, lateral));
                float moved = (body.Pose.Position.x - from.x) * direction;
                Assert.AreEqual(advanced, moved > 0);
                return moved;
            }
            finally { grid.Dispose(); }
        }

        [Test]
        public void UphillAndDownhillLimitsUseTravelEvenInReverse()
        {
            using var slope = Ridge(2.5f);
            var tank = Vehicle();
            Assert.AreEqual(0, Step(ref slope.Value, ref tank, 1));
            Assert.Greater(Step(ref slope.Value, ref tank, -1), 0);
            var mech = Vehicle(118);
            Assert.Greater(Step(ref slope.Value, ref mech, 1), 0);
            using var cliff = Ridge(3);
            tank = Vehicle();
            Assert.AreEqual(0, Step(ref cliff.Value, ref tank, -1));
        }

        [Test]
        public void HalfTurnRejectsIntermediateRollButAllowsReverse()
        {
            using var slope = Ridge(2);
            var mech = Vehicle(118);
            float heading = mech.Pose.HeadingRadians;
            Assert.IsTrue(DomainMovement.Sweep(ref slope.Value, mech.Def, Vehicle(118, -1).Pose,
                mech.Pose.Position, -heading).Allowed);
            Assert.IsFalse(LandMovement.TryTurn(ref slope.Value, ref mech, -heading));
            Assert.IsFalse(mech.MovementRequested);
            mech.MovementRequested = true;
            Assert.IsFalse(LandMovement.TryTurn(ref slope.Value, ref mech, -heading));
            Assert.IsTrue(mech.MovementRequested);
            Assert.AreEqual(heading, mech.Pose.HeadingRadians);
            Assert.Greater(Step(ref slope.Value, ref mech, -1), 0);
            Assert.AreEqual(heading, mech.Pose.HeadingRadians, .0001f);
        }

        [Test]
        public void ReverseRechecksRollAndCanBackOutAlongCanalWall()
        {
            using var slope = Ridge(2);
            var tank = Vehicle();
            // 倒车方向偏转约 42 度，横坡超过轻型坦克侧倾上限。
            Assert.AreEqual(0, Step(ref slope.Value, ref tank, -1, .9f));
            Assert.AreEqual(tank.StartHeading, tank.Pose.HeadingRadians);
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            var giant = Vehicle(122, -1);
            giant.Def.ChassisRadius = 4;
            giant.Def.Identity.Domain = CombatDomain.Submerged;
            giant.Pose.Position = new float2(162, 108);
            Assert.IsFalse(LandMovement.TryTurn(ref blob.Value, ref giant, math.PI * .5f));
            Assert.Greater(Step(ref blob.Value, ref giant, 1), 0);
            Assert.AreEqual(giant.StartHeading, giant.Pose.HeadingRadians, .0001f);

            // 再向南靠近岸壁，明确覆盖转弯圆盘先触壁、尚未检查侧倾的分支。
            giant.Pose.Position = new float2(166, 105.5f);
            var turn = DomainMovement.Sweep(ref blob.Value, giant.Def, giant.Pose, giant.Pose.Position, math.PI * .5f);
            Assert.AreEqual(PlacementBlock.Edge, turn.Reason);
            Assert.Greater(Step(ref blob.Value, ref giant, 1), 0);
            Assert.AreEqual(giant.StartHeading, giant.Pose.HeadingRadians, .0001f);
        }

        [Test]
        public void SubmergedDepartureUsesActualDistanceAndDirectionalTime()
        {
            using var slope = Ridge(2);
            var mech = Vehicle(118).Def;
            mech.Identity.Domain = CombatDomain.Submerged;
            var edges = TraversalCell.Departure(ref slope.Value, mech, new float2(5, 6));
            Assert.IsTrue(edges.Timed && !edges.Allowed && edges.CanCross(0) && edges.CanCross(2));
            Assert.AreEqual(80, edges.Cost(0));
            Assert.AreEqual(48, edges.Cost(2));
            using var field = new NativeList<int>(Allocator.Temp);
            for (int i = 0; i < 32; i++) field.Add(i == 8 || i == 10 ? 64 : -1);
            Assert.AreEqual(112, LandCombatSystem.EntryCost(field, 0, new int2(1, 1), edges, 8));
            Assert.IsTrue(LandMovement.FollowsField(edges, 2, 112, 64, 0));
            Assert.IsFalse(LandMovement.FollowsField(edges, 0, 112, 64, 0));
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            var giant = Vehicle(122).Def;
            giant.ChassisRadius = 4;
            giant.Identity.Domain = CombatDomain.Submerged;
            var uphill = TraversalCell.Departure(ref blob.Value, giant, new float2(163.99f, 110));
            Assert.IsTrue(uphill.CanCross(2) && uphill.CanCross(0));
            Assert.Greater(uphill.Cost(2), 255);
            Assert.Greater(uphill.Cost(0), 0);
            Assert.Less(uphill.Cost(0), TraversalCell.FlatCost);
        }

        [Test]
        public void UnorientedPlacementPreservesRotatedOneWaySlopes()
        {
            var cells = new MapCell[4 * 8];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(ElevationTier.Plains, i / 4 == 3 ? RampDirection.PositiveZ :
                    i / 4 == 4 ? RampDirection.NegativeZ : RampDirection.None);
            var map = new MapBlueprint(new int2(4, 8), 4, new MapElevations(-11, -3, 3, 4, 6.4f),
                MapSymmetry.Rotational180, cells, Array.Empty<int2>(), bakeCliffs: true);
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            var tank = Vehicle().Def;
            foreach (int sign in new[] { 1, -1 })
            {
                float2 p = sign > 0 ? new float2(6, 14) : new float2(10, 18);
                Assert.IsTrue(UnitPlacement.At(ref blob.Value, tank, p).Allowed);
                var pose = new UnitPose { Position = p, HeadingRadians = sign > 0 ? 0 : math.PI };
                Assert.IsFalse(DomainMovement.Sweep(ref blob.Value, tank, pose, p, pose.HeadingRadians).Allowed);
                Assert.IsFalse(UnitPlacement.Sweep(ref blob.Value, tank, p, p + new float2(0, sign)).Allowed);
                Assert.IsTrue(UnitPlacement.Sweep(ref blob.Value, tank, p, p - new float2(0, sign)).Allowed);
            }
        }

        [Test]
        public void ActualStepsSlowClimbBoostGentleDescentAndBrakeSteepDescent()
        {
            using var gentle = Ridge(.5f);
            using var steep = Ridge(2);
            using var legacy = Ridge(2, false);
            var up = Vehicle();
            var down = Vehicle(111, -1);
            var brake = down;
            var old = up;
            float climb = Step(ref gentle.Value, ref up, 1);
            float descent = Step(ref gentle.Value, ref down, -1);
            float limited = Step(ref steep.Value, ref brake, -1);
            Assert.That(climb, Is.InRange(.01f, .249f));
            Assert.Greater(descent, .25f);
            Assert.That(limited, Is.InRange(.01f, .249f));
            Assert.AreEqual(.25f, Step(ref legacy.Value, ref old, 1), .0001f);
        }

        [Test]
        public void CachedEdgesKeepDirectionAndChassisLimits()
        {
            using var slope = Ridge(2.5f);
            var tank = Vehicle().Def;
            var low = TraversalCell.Evaluate(ref slope.Value, tank, new int2(2, 1));
            var high = TraversalCell.Evaluate(ref slope.Value, tank, new int2(3, 1));
            Assert.IsFalse(low.CanCross(0));
            Assert.IsTrue(high.CanCross(2));
            Assert.Greater(high.Cost(2), TraversalCell.FlatCost);
            var mech = TraversalCell.Evaluate(ref slope.Value, Vehicle(118).Def, new int2(2, 1));
            Assert.IsTrue(mech.CanCross(0));
            Assert.Greater(mech.Cost(0), high.Cost(2));
        }

        [Test]
        public void CanalRampHasMatchingTimesOnRotatedBanks()
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint();
            using var blob = MapBlueprintBlob.Create(map, Allocator.Persistent);
            var giant = Vehicle(122).Def;
            giant.ChassisRadius = 4;
            int2 cell = new int2(40, 27);
            float2 center = ((float2)cell + .5f) * map.CellSize;
            Assert.IsTrue(UnitPlacement.At(ref blob.Value, giant, center).Allowed);
            Assert.IsTrue(MapReachability.Check(ref blob.Value, giant, center, cell - new int2(1, 0)).Reachable);
            Assert.IsFalse(DomainMovement.Sweep(ref blob.Value, giant, new UnitPose { Position = center },
                center, 0).Allowed);
            var west = TraversalCell.Evaluate(ref blob.Value, giant, cell);
            var east = TraversalCell.Evaluate(ref blob.Value, giant, blob.Value.Size - 1 - cell);
            Assert.IsTrue(west.CanCross(2) && west.CanCross(0) && east.CanCross(0) && east.CanCross(2));
            Assert.Greater(west.Cost(2), west.Cost(0));
            Assert.Greater(west.Cost(0), TraversalCell.FlatCost);
            Assert.AreEqual(west.Cost(2), east.Cost(0));
            Assert.AreEqual(west.Cost(0), east.Cost(2));
        }

        [Test]
        public void ReverseIntegrationChoosesLongerFasterRouteAndRejectsWrongWay()
        {
            using var blob = Ridge(2);
            // 两格陡坡与四格平路。目标仅向东开放，不能沿来路返回。
            var cells = new TraversalCell[32];
            float slow = 1 / MovementSupport.SpeedFactor(.5f, MovementSupport.Limits(111));
            cells[0].AllowTimed(0, slow);
            cells[1].AllowTimed(0, slow);
            cells[0].AllowTimed(1, 1);
            cells[8].AllowTimed(0, 1);
            cells[9].AllowTimed(0, 1);
            cells[10].AllowTimed(3, 1);
            cells[2].AllowTimed(0, 1);
            using var terrain = new NativeArray<TraversalCell>(cells, Allocator.Temp);
            using var fields = new NativeList<int>(Allocator.Temp);
            using var queue = new NativeList<int2>(Allocator.Temp);
            LandMovement.Integrate(ref blob.Value, new int2(2, 0), fields, 0, queue, terrain);
            Assert.AreEqual(4 * TraversalCell.FlatCost, fields[0]);
            Assert.IsTrue(LandMovement.FollowsField(cells[0], 1, fields[0], fields[8], 0));
            Assert.IsFalse(LandMovement.FollowsField(cells[0], 0, fields[0], fields[1], 0));
            Assert.IsFalse(LandMovement.FollowsField(cells[0], 0, fields[0], -1, 0));
            LandMovement.Integrate(ref blob.Value, int2.zero, fields, 32, queue, terrain);
            Assert.AreEqual(-1, fields[34]);
            Assert.AreEqual(4 * TraversalCell.FlatCost, fields[0]);
        }
    }
}

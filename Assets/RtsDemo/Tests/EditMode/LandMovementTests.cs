using NUnit.Framework;
using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class LandMovementTests
    {
        [BurstCompile(CompileSynchronously = true)]
        private struct LandProbe : IJob
        {
            public Unity.Entities.BlobAssetReference<MapBlueprintBlob> Blueprint;
            public NativeArray<int> Result;
            public void Execute()
            {
                ref var map = ref Blueprint.Value;
                int compiled = 1;
                MarkManaged(ref compiled);
                Result[0] = LandMovement.Clear(ref map,new float2(2),new float2(6,2),.25f) &&
                    DomainMovement.Clear(ref map,new float2(2),new float2(6,2),.25f,CombatDomain.Air) &&
                    !DomainMovement.Clear(ref map,new float2(2),new float2(6,2),.25f,CombatDomain.Submerged) &&
                    Ballistics.Solve(new float3(4,0,0),new WeaponProfile
                    { Mode = WeaponMode.Direct, Speed = 10, Gravity = 1 },out _,out _) ? compiled : 0;
            }
            [BurstDiscard] private static void MarkManaged(ref int compiled) => compiled = 0;
        }

        [Test]
        public void TerrainSweepAndWeaponSolverExecuteUnderBurst()
        {
            var cells = new[]{ new MapCell(ElevationTier.Plains),new MapCell(ElevationTier.Plains) };
            using var blob = MapBlueprintBlob.Create(new MapBlueprint(new int2(2,1),4,2,3,
                MapSymmetry.MirrorX,cells,Array.Empty<int2>()),Allocator.Persistent);
            using var result = new NativeArray<int>(1,Allocator.TempJob);
            new LandProbe { Blueprint = blob, Result = result }.Schedule().Complete();
            Assert.That(result[0],Is.EqualTo(1));
        }

        [Test]
        public void ResourceTelemetryCountsOnlyRequestedFields()
        {
            var seats = new[]{CombatTestWorld.Seat(0,1,1,troops:0),CombatTestWorld.Seat(4,14,1,troops:0)};
            using var f = new CombatTestWorld(seats,configure:a => a.Weapon.Mode = WeaponMode.None);
            f.Manager.AddComponentData(f.Match, new FlowFieldMetrics());
            var first = f.Manager.GetComponentData<FlowFieldMetrics>(f.Match);
            Assert.That(first.HitRate, Is.EqualTo(-1));
            foreach (var unit in f.Units)
                f.Manager.SetComponentData(unit,new LandOrder { HasGoal = true, GoalCell = new int2(8,1) });
            f.Step(2);
            var sample = f.Manager.GetComponentData<FlowFieldMetrics>(f.Match);
            Assert.That(sample.Queries, Is.EqualTo(4));
            Assert.That(sample.Hits, Is.EqualTo(3));
            Assert.That(sample.Misses, Is.EqualTo(1));
            Assert.That(sample.Rebuilds, Is.EqualTo(1));
            Assert.That(sample.Clears, Is.EqualTo(1));
            Assert.That(sample.HitRate, Is.EqualTo(.75));
            Assert.That(sample.UsedBytes, Is.EqualTo(512));
            Assert.That(sample.CapacityBytes, Is.GreaterThanOrEqualTo(512));
        }

        [Test]
        public void WarmMovementTicksAllocateNoManagedMemory()
        {
            var seats = new[]{CombatTestWorld.Seat(0,1,1),CombatTestWorld.Seat(4,14,1)};
            using var f = new CombatTestWorld(seats,configure:a => a.Weapon.Mode = WeaponMode.None);
            f.Step(10);
            long before = GC.GetAllocatedBytesForCurrentThread();
            f.Step(20);
            long allocated = GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.That(allocated,Is.Zero);
        }

        [TestCase(true,false,false)] [TestCase(true,false,true)]
        [TestCase(false,false,false)] [TestCase(true,true,false)]
        public void OrderedLandMovementHonorsEveryCrossedEdge(bool ramp,bool water,bool reverse)
        {
            int start = reverse ? 5 : 1, goal = reverse ? 1 : 5;
            var seats = new[]{CombatTestWorld.Seat(0,start,0,troops:0),CombatTestWorld.Seat(4,7,0,201,troops:0)};
            var low = water ? ElevationTier.Seabed : ElevationTier.Plains;
            var high = water ? ElevationTier.Shallows : ElevationTier.Plateau;
            using var f = new CombatTestWorld(seats,8,1,(x,z) => x == 3 ?
                new MapCell(low,ramp ? RampDirection.PositiveX : RampDirection.None) :
                new MapCell(x < 3 ? (water ? high : low) : high),a =>
                { a.Weapon.Mode = WeaponMode.None; a.Combat.MoveSpeed = 300; });
            f.Manager.SetComponentData(f.Units[0],new LandOrder { HasGoal = true, GoalCell = new int2(goal,0) });
            f.Step(15);
            int cell = (int)math.floor(f.Pose(0).Position.x/4);
            Assert.That(cell,Is.EqualTo(ramp && !water ? goal : start));
        }

        [Test]
        public void CrowdAdvancesThroughSingleRampWithoutOverlapping()
        {
            var seats = new[]{CombatTestWorld.Seat(0,2,3,troops:14),CombatTestWorld.Seat(4,14,3,201,troops:0)};
            using var f = new CombatTestWorld(seats,16,7,(x,z) => x == 7 && z == 3 ?
                new MapCell(ElevationTier.Plains,RampDirection.PositiveX) :
                new MapCell(x <= 7 ? ElevationTier.Plains : ElevationTier.Plateau),
                a => { a.Weapon.Mode = WeaponMode.None; a.Combat.MoveSpeed = 12; });
            bool crossed = false;
            for (int tick = 0; tick < 220; tick++)
            {
                f.Step();
                for (int i = 0; i < f.Units.Length; i++)
                {
                    if (i < f.Units.Length-1 && f.Pose(i).Position.x > 34) crossed = true;
                    for (int j = 0; j < i; j++)
                    {
                        float r = i == f.Units.Length-1 ? 1.3f : .75f;
                        float s = j == 0 ? 1.3f : .75f;
                        Assert.That(math.distance(f.Pose(i).Position,f.Pose(j).Position),Is.GreaterThanOrEqualTo(r+s-.0001f));
                    }
                }
            }
            Assert.That(crossed,Is.True);
        }
    }
}

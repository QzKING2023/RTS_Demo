using System;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class CombatDomainMovementTests
    {
        [Test]
        public void SlopedBedDepthAndWaterborneTerrainHitUseTheActualMap()
        {
            var cells=new[]{new MapCell(ElevationTier.Seabed,RampDirection.PositiveX),
                new MapCell(ElevationTier.Plains),new MapCell(ElevationTier.Seabed)};
            using var blob=MapBlueprintBlob.Create(new MapBlueprint(new int2(3,1),4,2,3,MapSymmetry.MirrorX,
                cells,Array.Empty<int2>()),Allocator.Persistent);
            ref var map=ref blob.Value;
            Assert.That(DomainMovement.TryGetElevation(ref map,new float2(3,2),CombatDomain.Submerged,out float elevation),Is.True);
            Assert.That(elevation,Is.EqualTo(2.25f));
            var origin=new float3(2,6,2);
            var velocity=new float3(8,0,0);
            Assert.That(MapQuery.TryGetBallisticTerrainHit(ref map,origin,velocity,0,1,false,out _),Is.False);
            Assert.That(MapQuery.TryGetBallisticTerrainHit(ref map,origin,velocity,0,1,true,out float entry),Is.True);
            Assert.That(entry,Is.EqualTo(.25f));
        }

        [Test]
        public void ShipClosesOnDryCommandCoreAcrossDeepWater()
        {
            var seats = new[]{StreamingEconomyTests.Seat(0,103),CombatTestWorld.Seat(4,8,3,201,troops:0)};
            using var f = new CombatTestWorld(seats,terrain:(x,z)=>new MapCell(x==0 || x>=8 ?
                ElevationTier.Plains : ElevationTier.Seabed),configure:a=>
            {
                if (a.UnitId != 103) { a.Combat.MoveSpeed=0; a.Weapon.Mode=WeaponMode.None; }
            });
            f.Step(280);
            Assert.That(f.Pose(1).Position.x,Is.InRange(24f,32f));
            Assert.That(f.Pose(1).Elevation,Is.EqualTo(3));
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[2]).Current,Is.LessThan(2240));
        }

        [Test]
        public void FootprintUsesDomainCellsAndEdges([Values] CombatDomain domain, [Values] ElevationTier tier)
        {
            var cells = new[]{new MapCell(ElevationTier.Seabed),new MapCell(tier)};
            using var blob = MapBlueprintBlob.Create(new MapBlueprint(new int2(2,1),4,2,3,MapSymmetry.MirrorX,
                cells,Array.Empty<int2>()),Allocator.Persistent);
            ref var map = ref blob.Value;
            bool occupied = domain == CombatDomain.Air || (domain == CombatDomain.Land ? tier != ElevationTier.Seabed :
                domain == CombatDomain.Submerged ? tier == ElevationTier.Seabed : tier <= ElevationTier.Shallows);
            var center = new float2(6,2);
            Assert.That(DomainMovement.Clear(ref map,center,center,.4f,domain),Is.EqualTo(occupied));
            foreach (bool reverse in new[]{false,true})
                Assert.That(DomainMovement.Clear(ref map,reverse ? center : new float2(2),reverse ? new float2(2) : center,.4f,domain),
                    Is.EqualTo(occupied && domain != CombatDomain.Land));
            Assert.That(DomainMovement.Clear(ref map,center,new float2(8,2),.4f,domain),Is.False);
        }

        [Test]
        public void CoLocatedUnitsMoveIndependentlyAcrossTheirOwnTerrain()
        {
            var seats = new[]{StreamingEconomyTests.Seat(0,103,104,105),StreamingEconomyTests.Seat(4)};
            using var f = new CombatTestWorld(seats,terrain:(x,z)=>new MapCell(x==0 || x>7 ?
                ElevationTier.Plains : x==5 ? ElevationTier.Shallows : ElevationTier.Seabed),configure:a=>a.Weapon.Mode=WeaponMode.None);
            float2 start = f.Pose(1).Position;
            Assert.That(f.Pose(2).Position,Is.EqualTo(start));
            Assert.That(f.Pose(3).Position,Is.EqualTo(start));
            Assert.That(f.Pose(1).Elevation,Is.EqualTo(3));
            Assert.That(f.Pose(2).Elevation,Is.EqualTo(1.5f));
            for (int i=1;i<=3;i++) f.Manager.SetComponentData(f.Units[i],new LandOrder {HasGoal=true,GoalCell=new int2(6,4)});
            f.Step(180);
            Assert.That(f.Pose(1).Position.x,Is.GreaterThan(22));
            Assert.That(f.Pose(2).Position.x,Is.LessThan(20));
            Assert.That(f.Pose(3).Position,Is.EqualTo(new float2(26,18)));
            f.Manager.SetComponentData(f.Units[3],new LandOrder {HasGoal=true,GoalCell=new int2(9,5)});
            f.Step();
            Assert.That(math.all(f.Pose(3).Position > new float2(26,18)),Is.True);
            f.Step(16);
            long before=GC.GetAllocatedBytesForCurrentThread();
            f.Step(16);
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.That(allocated,Is.Zero);
        }

        [Test]
        public void ProductionExitSharesSpaceAcrossPlanesButReservesSamePlane()
        {
            var seats = new[]{StreamingEconomyTests.Seat(0,108,108),StreamingEconomyTests.Seat(4)};
            using var f = new CombatTestWorld(seats,configure:a=>
            {
                StreamingEconomyTests.Quiet(a);
                a.Combat.BuildTime=.01f;
                a.Combat.EnergyCost=a.Combat.MassCost=0;
            });
            var exit=f.Pose(1).Position;
            for (int i=1;i<=2;i++)
            {
                StreamingEconomyTests.AddOrder(f,(uint)i,WorkKind.Production,105,exit);
                StreamingEconomyTests.Assign(f,i,(uint)i);
            }
            f.StepEconomy(2);
            Assert.That(f.Orders[0].Status,Is.EqualTo(WorkStatus.Complete));
            Assert.That(f.Orders[1].Progress,Is.EqualTo(1));
            Assert.That(f.Orders[1].Status,Is.EqualTo(WorkStatus.Active));
            f.Place(f.Find(5),40,20);
            f.StepEconomy();
            Assert.That(f.Orders[1].Status,Is.EqualTo(WorkStatus.Complete));
        }
    }
}

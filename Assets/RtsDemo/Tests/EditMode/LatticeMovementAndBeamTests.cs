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
    public class LatticeMovementAndBeamTests
    {
        [TestCase(RampDirection.PositiveX,true)]
        [TestCase(RampDirection.NegativeX,false)]
        [TestCase((RampDirection)0,false)]
        public void HoverCrossesWaterAndRequiresTheUphillRamp(RampDirection ramp,bool climbs)
        {
            var cells = new[] { new MapCell(ElevationTier.Seabed), new MapCell(ElevationTier.Shallows),
                new MapCell(ElevationTier.Plains,ramp), new MapCell(ElevationTier.Plateau) };
            using var blob = MapBlueprintBlob.Create(new MapBlueprint(new int2(4,1),4,2,3,
                MapSymmetry.MirrorX,cells,Array.Empty<int2>()),Allocator.Persistent);
            ref var map = ref blob.Value;
            for (int x = 0; x < 3; x++)
            {
                var a = new float2(4*x+2,2);
                var b = a + new float2(4,0);
                bool pass = x < 2 || climbs;
                Assert.That(DomainMovement.Clear(ref map,a,b,.4f,CombatDomain.Land,true),Is.EqualTo(pass));
                Assert.That(DomainMovement.Clear(ref map,b,a,.4f,CombatDomain.Land,true),Is.EqualTo(pass));
            }
            Assert.That(DomainMovement.Clear(ref map,new float2(2),new float2(6,2),2.1f,CombatDomain.Land,true),Is.False);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SharedGoalKeepsLandAndHoverRoutesSeparate(bool reverse)
        {
            var home = CombatTestWorld.Seat(0,1,3,201,troops:0);
            home.Loadout = new[] { new StartingUnit {UnitId=201,Count=1},
                new StartingUnit {UnitId=206,Count=1}, new StartingUnit {UnitId=214,Count=1} };
            using var f = new CombatTestWorld(new[] {home,CombatTestWorld.Seat(4,12,3,troops:0)},
                terrain:(x,z) => new MapCell(x == 6 ? ElevationTier.Seabed : ElevationTier.Plains),
                configure:a =>
                {
                    a.Weapon = default;
                    if (a.UnitId == 206) a.Chassis.Hover = false;
                    a.Combat.MoveSpeed = a.UnitId == 206 || a.UnitId == 214 ? 8 : 0;
                    a.Combat.OpticalRange = 100;
                },reverseAllocation:reverse);
            f.Place(f.Units[1],10,12);
            f.Place(f.Units[2],10,16);
            f.Step(300);
            Assert.That(f.Pose(1).Position.x,Is.LessThan(24));
            Assert.That(f.Pose(2).Position.x,Is.GreaterThan(28));
        }

        private static CombatTestWorld Arena(ushort shooter,int count = 1,bool reverse = false,
            Func<int,int,MapCell> terrain = null, Action<UnitDefinitionAsset> configure = null, int escorts = 0)
        {
            var home = CombatTestWorld.Seat(0,1,3,201,troops:0);
            home.Loadout = new[] {new StartingUnit {UnitId=201,Count=1},
                new StartingUnit {UnitId=shooter,Count=count}};
            home.StartingEnergy = home.EnergyStorageCap = 10000;
            var f = new CombatTestWorld(new[] {home,CombatTestWorld.Seat(4,10,3,troops:escorts)},
                terrain:terrain,configure:a =>
                {
                    a.Combat.MoveSpeed = 0;
                    a.Combat.OpticalRange = a.Combat.SonarRange = 100;
                    if (a.UnitId == shooter)
                    {
                        a.Weapon.Range = 50;
                        a.Weapon.TurnRate = 1000;
                        a.Weapon.ReloadTicks = 4;
                        a.Weapon.Damage = 7;
                        a.Weapon.MuzzleHeight = 1;
                    }
                    else a.Weapon = default;
                    configure?.Invoke(a);
                },reverseAllocation:reverse);
            for (int i = 1; i <= count; i++) f.Place(f.Units[i],14,14+3*(i-1));
            f.Place(f.Units[count+1],34,14);
            return f;
        }

        [TestCase(214,1)] [TestCase(215,2)] [TestCase(216,3)] [TestCase(217,4)]
        public void BeamDebitsAndHitsOnFireTickThenReloads(int unit,int rank)
        {
            using var f = Arena((ushort)unit);
            var target = f.Units[2];
            float hp = f.Manager.GetComponentData<Health>(target).Current;
            float energy = f.Economy[0].EnergyStored;
            f.Step();
            var shots = f.Manager.GetBuffer<LaserLance>(f.Match);
            Assert.That(shots.Length,Is.EqualTo(1));
            var shot = shots[0];
            Assert.That(shot.Tick,Is.EqualTo(f.State.Tick));
            Assert.That(shot.HitId,Is.EqualTo(f.Manager.GetComponentData<SimId>(target).Value));
            Assert.That(shot.Start,Is.EqualTo(new float3(14,f.Pose(1).Elevation+1,14)));
            using var catalogQuery = f.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var catalog = catalogQuery.GetSingleton<UnitCatalogSingleton>().Catalog;
            Assert.That(catalog.Value.TryGetById(101,out var victim),Is.True);
            Assert.That(shot.End,Is.EqualTo(new float3(34,f.Pose(2).Elevation+victim.ChassisRadius,14)));
            Assert.That(f.Manager.GetComponentData<Health>(target).Current,Is.EqualTo(hp-7));
            Assert.That(f.Economy[0].EnergyStored,Is.EqualTo(energy-5*rank));
            f.Step(2);
            Assert.That(f.Manager.GetBuffer<LaserLance>(f.Match).Length,Is.EqualTo(1));
            f.Step();
            Assert.That(f.Manager.GetBuffer<LaserLance>(f.Match).Length,Is.Zero);
            Assert.That(f.Manager.GetComponentData<Health>(target).Current,Is.EqualTo(hp-7));
            f.Step();
            Assert.That(f.Manager.GetComponentData<Health>(target).Current,Is.EqualTo(hp-14));
            Assert.That(f.Manager.GetBuffer<Projectile>(f.Match).Length,Is.Zero);
        }

        [TestCase(false,5,false,1)] [TestCase(true,5,false,1)]
        [TestCase(false,4,false,0)] [TestCase(false,50,true,0)]
        public void SharedSeatEnergyFundsEligibleShootersInSimIdOrder(bool reverse,int energy,bool stalled,int count)
        {
            using var f = Arena(214,2,reverse);
            var economies = f.Economy;
            var seat = economies[0];
            seat.EnergyStored = energy;
            seat.EnergyStalled = stalled;
            economies[0] = seat;
            f.Step();
            var shots = f.Manager.GetBuffer<LaserLance>(f.Match);
            Assert.That(shots.Length,Is.EqualTo(count));
            if (count == 1)
                Assert.That(shots[0].SourceId,Is.EqualTo(f.Manager.GetComponentData<SimId>(f.Units[1]).Value));
            Assert.That(f.Economy[0].EnergyStored,Is.EqualTo(energy-count*5));
            Assert.That(f.Manager.GetBuffer<Projectile>(f.Match).Length,Is.Zero);
        }

        [TestCase(true,false)] [TestCase(false,true)]
        public void CliffOrExcludedDomainBlocksTheShot(bool cliff,bool excludeLand)
        {
            using var f = Arena(214,terrain:(x,z) => new MapCell(cliff && x == 5 ?
                ElevationTier.Plateau : ElevationTier.Plains),configure:a =>
                {
                    if (excludeLand) a.Weapon.TargetDomains = (CombatDomainMask)(1 << (int)CombatDomain.Air);
                });
            float energy = f.Economy[0].EnergyStored;
            f.Step();
            Assert.That(f.Manager.GetBuffer<LaserLance>(f.Match).Length,Is.Zero);
            Assert.That(f.Economy[0].EnergyStored,Is.EqualTo(energy));
        }

        [Test]
        public void NearestHostileDomeInterceptsAtEntryAndCollapseExposesNextDome()
        {
            using var f = Arena(214,escorts:2);
            // Both generators are farther from the shooter than the target itself.
            for (int i = 3; i <= 4; i++)
            {
                f.Place(f.Units[i],36,14);
                f.Manager.AddComponentData(f.Units[i],new EnergyShield { Current = 5, Max = 5,
                    Radius = i == 3 ? 6 : 10, PoweredSeconds = 10, Mode = ShieldMode.Active });
            }
            using var query = f.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var catalog = query.GetSingleton<UnitCatalogSingleton>().Catalog;
            Assert.That(catalog.Value.TryGetById(101,out var victim),Is.True);
            float hp = f.Manager.GetComponentData<Health>(f.Units[2]).Current;
            for (int index = 4; index >= 3; index--)
            {
                f.Step(index == 4 ? 1 : 4);
                var shots = f.Manager.GetBuffer<LaserLance>(f.Match);
                Assert.That(shots.Length,Is.EqualTo(1));
                var shot = shots[0];
                Assert.That(shot.HitId,Is.EqualTo(f.Manager.GetComponentData<SimId>(f.Units[index]).Value));
                var end = new float3(34,f.Pose(2).Elevation+victim.ChassisRadius,14);
                var center = new float3(f.Pose(index).Position.x,f.Pose(index).Elevation,f.Pose(index).Position.y);
                var shield = f.Manager.GetComponentData<EnergyShield>(f.Units[index]);
                Assert.That(Ballistics.DomeEntry(shot.Start,end-shot.Start,0,1,center,shield.Radius,out float t),Is.True);
                Assert.That(math.distance(shot.End,shot.Start+(end-shot.Start)*t),Is.LessThan(.0001f));
                Assert.That(shield.Current,Is.Zero);
                Assert.That(f.Manager.GetComponentData<Health>(f.Units[2]).Current,Is.EqualTo(hp));
            }
            f.Step(4);
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[2]).Current,Is.EqualTo(hp-7));
            Assert.That(f.Manager.GetBuffer<Projectile>(f.Match).Length,Is.Zero);
        }

        [TestCase(false,1)] [TestCase(true,0)]
        public void VectorNeedsAnUnbrokenWaterCorridor(bool island,int count)
        {
            using var f = Arena(204,terrain:(x,z) => new MapCell(x < 3 || x > 8 || island && x == 5
                ? ElevationTier.Plains : ElevationTier.Seabed),configure:a =>
                {
                    if (a.UnitId == 101) CombatTestWorld.SetDomain(a, CombatDomain.SeaSurface);
                });
            f.Step();
            Assert.That(f.Manager.GetBuffer<LaserLance>(f.Match).Length,Is.EqualTo(count));
            Assert.That(f.Manager.GetBuffer<Projectile>(f.Match).Length,Is.Zero);
        }

        [Test]
        public void WarmBeamSimulationAllocatesNoManagedMemory()
        {
            using var f = Arena(214,2);
            f.Step(12);
            long before = GC.GetAllocatedBytesForCurrentThread();
            f.Step(20);
            long allocated = GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.That(allocated,Is.Zero);
            Assert.That(f.Manager.GetBuffer<Projectile>(f.Match).Length,Is.Zero);
        }
    }
}

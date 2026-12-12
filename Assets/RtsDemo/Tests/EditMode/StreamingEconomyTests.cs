using System;
using NUnit.Framework;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class StreamingEconomyTests
    {
        internal static SeatSetup Seat(byte index, params ushort[] ids)
        {
            var seat = CombatTestWorld.Seat(index, index == 0 ? 2 : 12, 3, troops: 0);
            seat.MassStorageCap = seat.EnergyStorageCap = 100;
            foreach (ushort id in ids)
            {
                Array.Resize(ref seat.Loadout, seat.Loadout.Length + 1);
                seat.Loadout[^1] = new StartingUnit { UnitId = id, Count = 1 };
            }
            return seat;
        }

        internal static void Quiet(UnitDefinitionAsset a)
        {
            a.Weapon = default;
            a.Combat.MoveSpeed = 0;
        }

        internal static void Assign(CombatTestWorld f, int index, uint order) =>
            f.Manager.SetComponentData(f.Units[index], new WorkAssignment { OrderId = order });

        internal static void AddOrder(CombatTestWorld f, uint order, WorkKind kind, ushort unit, float2 position) =>
            f.Orders.Add(new WorkOrder { Id = order, Kind = kind, UnitId = unit, Position = position });

        [TestCase(false)] [TestCase(true)]
        public void DepositsCreditOnlyStableClaimantAndClampStorage(bool reverse)
        {
            var seats = new[] { Seat(0,107), Seat(4,107) };
            seats[0].StartingMass = 199;
            using var f = new CombatTestWorld(seats, configure: Quiet, reverseAllocation: reverse,
                deposits: new[] { new int2(5,3), new int2(7,3) });
            f.Place(f.Units[1], 22, 14);
            f.Place(f.Units[3], 22, 14);
            f.StepEconomy(30);
            Assert.That(f.Economy[0].MassStored, Is.EqualTo(200));
            Assert.That(f.Economy[0].TotalMassGenerated, Is.EqualTo(4).Within(.0001));
            Assert.That(f.Economy[1].MassStored, Is.Zero);
            f.Place(f.Units[1], 30, 14);
            f.StepEconomy(30);
            Assert.That(f.Economy[1].MassStored, Is.EqualTo(4).Within(.0001));
        }

        [TestCase(12000f, 6.1f, false)] // More than one catalog-sized bucket away.
        [TestCase(2240f, 2.8f, false)]
        [TestCase(280f, 1.7f, true)]
        public void ConstructionUsesTheLiveMotherFootprint(float mass, float distance, bool fits)
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3),
                CombatTestWorld.Seat(4, 12, 3, 301, troops: 0) }, configure: unit =>
            {
                Quiet(unit);
                if (unit.UnitId == 107) unit.Combat.BuildTime = .01f;
            });
            var site = new float2(14, 14);
            var mother = world.Units[1];
            world.Place(mother, site.x + distance, site.y);
            world.Manager.SetComponentData(mother, new Health { Current = mass });
            world.Manager.SetComponentData(mother, new MotherMassState { CurrentMass = mass });
            AddOrder(world, 1, WorkKind.Construction, 107, site);
            Assign(world, 0, 1);
            world.StepEconomy();
            Assert.That(world.Orders[0].Progress, Is.EqualTo(1));
            Assert.That(world.Orders[0].Status, Is.EqualTo(fits ? WorkStatus.Complete : WorkStatus.Active));
        }

        [Test]
        public void ReclaimDepletesWreckOnceAndFundsWorkInSameTick()
        {
            using var f = new CombatTestWorld(new[] { Seat(0,106,106), Seat(4) }, configure: a =>
            {
                Quiet(a);
                if (a.UnitId == 107)
                {
                    a.Combat.MassCost = 30;
                    a.Combat.EnergyCost = 0;
                    a.Combat.BuildTime = 1;
                }
            });
            var wreck = f.Manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(Wreckage));
            f.Manager.SetComponentData(wreck, new SimId { Value = 100 });
            f.Manager.SetComponentData(wreck, f.Pose(0));
            f.Manager.SetComponentData(wreck, new Wreckage { MassValue = .3f });
            for (int i = 1; i <= 2; i++)
                f.Manager.SetComponentData(f.Units[i], new WorkAssignment { WreckId = 100 });
            AddOrder(f, 1, WorkKind.Construction, 107, f.Pose(0).Position + new float2(0, 4));
            Assign(f, 0, 1);
            f.StepEconomy();
            Assert.That(f.Manager.Exists(wreck), Is.False);
            Assert.That(f.Economy[0].TotalMassReclaimed, Is.EqualTo(.3).Within(.00001));
            Assert.That(f.Orders[0].Progress, Is.EqualTo(.01).Within(.00001));
            Assert.That(f.Economy[0].MassStored, Is.Zero.Within(.00001));
        }

        [TestCase(false)] [TestCase(true)]
        public void CommanderAndEngineerStackAndCompleteConstructionOnce(bool reverse)
        {
            var seats = new[] { Seat(0,106), Seat(4) };
            seats[0].StartingMass = 35;
            seats[0].StartingEnergy = 120;
            seats[0].EnergyStorageCap = 120;
            using var f = new CombatTestWorld(seats, configure: Quiet, reverseAllocation: reverse);
            f.Place(f.Units[0], 10, 14);
            f.Place(f.Units[1], 14, 14);
            AddOrder(f, 1, WorkKind.Construction, 107, new float2(14,18));
            Assign(f,0,1);
            Assign(f,1,1);
            f.StepEconomy(30);
            Assert.That(f.Orders[0].Progress, Is.EqualTo(.5).Within(.0001));
            f.StepEconomy(32);
            Assert.That(f.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(f.Manager.GetComponentData<UnitIdentity>(f.Find(4)).UnitId, Is.EqualTo(107));
            Assert.That(f.State.NextSimId, Is.EqualTo(4));
        }

        [Test]
        public void PaidProductionWaitsForClearExitWithoutChargingAgain()
        {
            var seats = new[] { Seat(0,108,106), Seat(4) };
            seats[0].StartingMass = 50;
            using var f = new CombatTestWorld(seats, configure: a =>
            {
                Quiet(a);
                if (a.UnitId == 106)
                {
                    a.Combat.BuildTime = .05f;
                    a.Combat.EnergyCost = 0;
                }
            });
            f.Place(f.Units[1], 14,14);
            f.Place(f.Units[2], 14,18);
            AddOrder(f, 1, WorkKind.Production, 106, new float2(14,18));
            Assign(f,1,1);
            Assign(f,2,1);
            f.StepEconomy(3);
            Assert.That(f.Orders[0].Progress, Is.EqualTo(1));
            Assert.That(f.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(f.Economy[0].MassStored, Is.EqualTo(15).Within(.00001));
            f.Place(f.Units[2], 18,18);
            f.StepEconomy();
            Assert.That(f.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(f.Find(5), Is.Not.EqualTo(Entity.Null));
            Assert.That(f.Economy[0].MassStored, Is.EqualTo(15).Within(.00001));
        }

        [Test]
        public void StackedRepairClampsHealthAndChargesOnlyMissingFraction()
        {
            var seats = new[] { Seat(0,106,106), Seat(4) };
            seats[0].StartingMass = 20;
            seats[0].StartingEnergy = 70;
            using var f = new CombatTestWorld(seats, configure: Quiet);
            var target = f.Units[1];
            f.Manager.SetComponentData(target, new Health { Current = 70 });
            f.Orders.Add(new WorkOrder { Id = 1, Kind = WorkKind.Repair, TargetId = 2 });
            Assign(f,0,1);
            Assign(f,2,1);
            f.StepEconomy(32);
            Assert.That(f.Manager.GetComponentData<Health>(target).Current, Is.EqualTo(140));
            Assert.That(f.Economy[0].MassStored, Is.EqualTo(2.5).Within(.0001));
            Assert.That(f.Economy[0].EnergyStored, Is.EqualTo(10).Within(.0001));
        }

        [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)] [TestCase(-1f)]
        public void InvalidEconomyProfileIsRejected(float rate)
        {
            var asset = UnitRosterFactory.CreateDefaultCatalog();
            try
            {
                asset.Definitions[0].Economy.ReclaimRate = rate;
                Assert.Throws<ArgumentException>(() => UnitCatalogBlob.Create(asset, Allocator.Temp));
            }
            finally { UnitVisualTestWorld.DestroyCatalog(asset); }
        }
    }
}

using NUnit.Framework;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using static RtsDemo.Tests.StreamingEconomyTests;

namespace RtsDemo.Tests
{
    public class EnergyStallTests
    {
        [Test]
        public void MassThrottleIsSharedAndReducesOnlyProgressLinkedEnergy()
        {
            var seats = new[] { Seat(0,106,106,110), Seat(4) };
            seats[0].StartingMass = 1;
            using var f = new CombatTestWorld(seats, configure: a =>
            {
                Quiet(a);
                if (a.UnitId == 101) a.Economy.EnergyGeneration = 41;
                if (a.UnitId == 107) a.Combat = new UnitCombatStats { MaxHealth = 100, BuildTime = 1, MassCost = 30, EnergyCost = 30 };
            });
            f.Place(f.Units[0], 22,14);
            f.Place(f.Units[1], 22,18);
            f.Place(f.Units[2], 26,18);
            f.Place(f.Units[3], 22,15);
            AddOrder(f, 2, WorkKind.Construction, 107, new float2(26,22));
            AddOrder(f, 1, WorkKind.Construction, 107, new float2(22,22));
            Assign(f,1,1);
            Assign(f,2,2);
            EnergyShieldTests.Shoot(f, 1, 10);
            f.StepEconomy();
            Assert.That(f.Economy[0].ShieldDamageIntercepted, Is.EqualTo(10));
            Assert.That(f.Economy[0].MassThrottle, Is.EqualTo(.5f).Within(.00001));
            Assert.That(f.Orders[0].Progress, Is.EqualTo(1f/60).Within(.00001));
            Assert.That(f.Orders[1].Progress, Is.EqualTo(1f/60).Within(.00001));
            Assert.That(f.Economy[0].EnergySpent, Is.EqualTo(40f/30).Within(.00001));
            Assert.That(f.Economy[0].EnergyStalled, Is.False);
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[3]).Mode, Is.EqualTo(ShieldMode.Active));
        }

        [TestCase("generation")] [TestCase("pause")] [TestCase("cancel")]
        public void StorageRefillsWithoutPartialRestartAndRecoveryResumesTogether(string recovery)
        {
            var seats = new[] { Seat(0,106,110,109,108), Seat(4) };
            seats[0].StartingMass = 100;
            using var f = new CombatTestWorld(seats, configure: a =>
            {
                Quiet(a);
                if (a.UnitId == 101) a.Economy.EnergyGeneration = 80;
                if (a.UnitId == 109) a.Economy.EnergyGeneration = 20;
                if (a.UnitId == 108) a.Economy.EnergyUpkeep = 60;
                if (a.UnitId == 107)
                {
                    a.Combat.BuildTime = 1;
                    a.Combat.EnergyCost = 30;
                }
            });
            f.Place(f.Units[1], 14,14);
            f.Place(f.Units[3], 18,14);
            var generatorHp = f.Manager.GetComponentData<Health>(f.Units[3]);
            // Stage the added generator outside land combat until the recovery command.
            f.Manager.RemoveComponent<Health>(f.Units[3]);
            AddOrder(f, 1, WorkKind.Construction, 107, new float2(14,18));
            Assign(f,1,1);
            f.StepEconomy(40);
            Assert.That(f.Economy[0].EnergyStored, Is.EqualTo(100));
            Assert.That(f.Economy[0].EnergyStalled, Is.True);
            Assert.That(f.Economy[0].PendingRecoveryEnergyDemand, Is.EqualTo(100).Within(.001));
            Assert.That(f.Economy[0].EnergyStallTicks, Is.EqualTo(40));
            Assert.That(f.Orders[0].Progress, Is.Zero);
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[2]).Mode, Is.EqualTo(ShieldMode.EnergyStalled));
            Assert.That(f.Manager.GetComponentData<EnergyConsumer>(f.Units[4]).Stalled, Is.True);
            Assert.That(f.Economy[1].EnergyStalled, Is.False);
            if (recovery == "generation")
            {
                f.Manager.AddComponentData(f.Units[3], generatorHp);
            }
            else
            {
                var orders = f.Orders;
                var order = orders[0];
                order.Status = recovery == "pause" ? WorkStatus.Paused : WorkStatus.Canceled;
                orders[0] = order;
            }
            f.StepEconomy();
            Assert.That(f.Economy[0].EnergyStalled, Is.False);
            Assert.That(f.Manager.GetComponentData<EnergyConsumer>(f.Units[4]).Stalled, Is.False);
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[2]).Mode, Is.EqualTo(ShieldMode.Active));
            Assert.That(f.Orders[0].Progress, Is.EqualTo(recovery == "generation" ? 1f/30 : 0).Within(.00001));
        }

        [Test]
        public void AmalgamWorkUsesMassAndNeverUsesEnergy()
        {
            var home = CombatTestWorld.Seat(0,2,3,301,troops:0);
            home.MassStorageCap = 100;
            home.StartingMass = 30;
            home.StartingEnergy = home.EnergyStorageCap = 100;
            using var f = new CombatTestWorld(new[] { home, Seat(4) }, configure: a =>
            {
                Quiet(a);
                if (a.UnitId == 301) a.Economy.EnergyGeneration = 30;
                if (a.UnitId == 307) a.Combat.EnergyCost = 500;
            });
            AddOrder(f, 1, WorkKind.Construction, 307, f.Pose(0).Position + new float2(0,4));
            Assign(f,0,1);
            f.StepEconomy(30);
            Assert.That(f.Orders[0].Progress, Is.EqualTo(1f/3).Within(.0001));
            Assert.That(f.Economy[0].EnergyStalled, Is.False);
            Assert.That(f.Economy[0].EnergyStored, Is.Zero);
            Assert.That(f.Economy[0].EnergySpent, Is.Zero);
            Assert.That(f.Economy[0].TotalEnergyGenerated, Is.Zero);
        }
    }
}

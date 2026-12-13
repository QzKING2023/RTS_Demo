using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFactoryUpgradeTests
    {
        static CombatTestWorld World(float power = 2)
        {
            var seat = StreamingEconomyTests.Seat(0, 108, 108);
            seat.StartingMass = seat.MassStorageCap = 1200;
            seat.StartingEnergy = seat.EnergyStorageCap = 4000;
            return new CombatTestWorld(new[] { seat, StreamingEconomyTests.Seat(4) }, configure: a =>
            {
                StreamingEconomyTests.Quiet(a);
                if (a.UnitId == 108) a.Economy.BuildPower = power;
            });
        }

        static UniversalFactoryState Factory(CombatTestWorld w, int index = 1) =>
            w.Manager.GetComponentData<UniversalFactoryState>(w.Units[index]);

        static void Upgrade(CombatTestWorld w, uint order, TechTier tier, uint producer = 2) =>
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
                { NewOrderId = order, FactorySimId = producer, UpgradeBaseTier = tier });

        static void Produce(CombatTestWorld w, uint order, ushort unit, uint producer = 2, TechTier tier = 0) =>
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
            {
                NewOrderId = order, FactorySimId = producer, TargetUnitId = unit, UpgradeBaseTier = tier,
                ExitPosition = producer == 2 ? new float2(14, 10) : new float2(6, 18)
            });

        [Test]
        public void MassThrottleAndPowerLossReplayThroughRecoveryAndSpectatorUnlock()
        {
            List<TickDigest> Run(bool reverse)
            {
                var seat = CombatTestWorld.Funded(0, 2, 3, 101, 108, 109, 107);
                seat.StartingMass = 0;
                seat.StartingEnergy = 120;
                using var w = new CombatTestWorld(new[] { seat, StreamingEconomyTests.Seat(4) },
                    deposits: new[] { new int2(5, 3) }, reverseAllocation: reverse, configure: a =>
                    {
                        StreamingEconomyTests.Quiet(a);
                        if (a.UnitId == 107) a.Economy.ExtractionRate = 35f / 3;
                        if (a.UnitId == 109) a.Economy.EnergyGeneration = 90;
                    });
                w.Place(w.Units[3], 22, 14);
                var generator = w.Units[2];
                var hp = w.Manager.GetComponentData<Health>(generator);
                w.Manager.RemoveComponent<Health>(generator);
                var trace = new List<TickDigest>();
                var collector = new SpectatorTelemetryCollector(8);
                var snapshot = new SpectatorTelemetrySnapshot();
                SeatTelemetrySnapshot Advance(int ticks)
                {
                    for (int i = 0; i < ticks; i++)
                    {
                        w.StepEconomy();
                        trace.Add(TickDigest.Capture(w.Manager, w.Match));
                    }
                    collector.Sample(w.Manager, w.Match, null, snapshot, 1);
                    return snapshot.Seats[0];
                }

                Upgrade(w, 1, TechTier.T2);
                var limited = Advance(45);
                Assert.That(limited.Anomalies, Is.EqualTo(SeatAnomalyFlags.MassStall));
                Assert.That(limited.Economy.MassThrottle, Is.EqualTo(.5).Within(.001));
                Assert.That(limited.Economy.EnergyStored, Is.EqualTo(60).Within(.001));
                Assert.That(w.Orders[0].Progress, Is.EqualTo(.125).Within(.001));
                var stalled = Advance(47);
                Assert.That(stalled.Anomalies, Is.EqualTo(SeatAnomalyFlags.EnergyStall));
                Assert.That(stalled.Economy.PendingRecoveryEnergyDemand, Is.EqualTo(80).Within(.001));
                Assert.That(stalled.FactoryTier, Is.EqualTo(TechTier.T1));
                var held = w.Orders[0];
                Assert.That(held.Progress, Is.EqualTo(.25).Within(.001));
                Advance(15);
                Assert.That(w.Orders[0], Is.EqualTo(held));

                w.Manager.AddComponentData(generator, hp);
                var resumed = Advance(1);
                Assert.That(resumed.Economy.EnergyStalled, Is.False);
                Assert.That(w.Orders[0].Progress, Is.GreaterThan(held.Progress));
                var completed = Advance(254);
                Assert.That(completed.FactoryTier, Is.EqualTo(TechTier.T2));
                Assert.That(completed.Factories, Is.EqualTo(1));
                Assert.That(completed.Ledger.Land.Built, Is.Zero);
                Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(140).Within(.001));
                Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(480).Within(.001));
                Assert.That(Factory(w).RetoolProgress, Is.Zero, "No upgrade credit carries over to production.");
                return trace;
            }

            Assert.That(TickDigest.FirstDifference(Run(false), Run(true)), Is.Null);
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void LosingTheFactoryOrItsSeatEndsPaidWorkEvenWhilePaused(bool eliminate, bool paused)
        {
            using var w = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 101, 108), CombatTestWorld.Funded(1, 6, 3),
                CombatTestWorld.Funded(4, 12, 3), CombatTestWorld.Funded(5, 14, 3)
            }, configure: StreamingEconomyTests.Quiet);
            Upgrade(w, 1, TechTier.T2);
            w.StepEconomy(179);
            var before = w.Economy[0];
            var orders = w.Orders;
            if (paused) orders.ElementAt(0).Status = WorkStatus.Paused;
            w.Kill(eliminate ? 0 : 1);
            w.Step();
            Upgrade(w, 2, TechTier.T2);
            w.StepEconomy(5);
            Assert.That(w.State.Finished, Is.False);
            Assert.That(w.Manager.HasComponent<UniversalFactoryState>(w.Units[1]), Is.False);
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(w.Orders[0].Progress, Is.LessThan(1));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(before.MassStored));
            Assert.That(w.Economy[0].EnergyStored, Is.EqualTo(before.EnergyStored));
        }

        [Test]
        public void PausedProductionBlocksUpgradesButCarriesNoCreditIntoANewProduct()
        {
            using var w = World();
            Produce(w, 1, 111);
            w.StepEconomy(45);
            var orders = w.Orders;
            orders.ElementAt(0).Status = WorkStatus.Paused;
            var held = orders[0];
            Assert.That(held.InvestedMass, Is.EqualTo(17.5).Within(.001));
            Upgrade(w, 2, TechTier.T2);
            w.StepEconomy();
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            var before = w.Economy[0];
            Produce(w, 3, 112);
            w.StepEconomy(90);
            Assert.That(w.Orders[0], Is.EqualTo(held));
            Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(before.MassStored - w.Economy[0].MassStored, Is.EqualTo(35).Within(.01));
            Assert.That(before.EnergyStored - w.Economy[0].EnergyStored, Is.EqualTo(120).Within(.02));
        }

        [Test]
        public void AnUnassignedOrderCannotUnlockAnIdleFactory()
        {
            using var w = World();
            w.Orders.Add(new WorkOrder
                { Kind = WorkKind.FactoryUpgrade, ProducerId = 2, UpgradeTier = TechTier.T2, Progress = 1 });
            w.StepEconomy();
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(Factory(w).BaseTier, Is.EqualTo(TechTier.T1));
            Assert.That(w.Economy[0].MassSpent, Is.Zero);
            Assert.That(w.Economy[0].EnergySpent, Is.Zero);
        }

        [Test]
        public void OnlyAnIdleFactoryCanUpgradeAndOnlyThatFactoryUnlocksTheNewUnit()
        {
            using var w = World();
            Upgrade(w, 0, TechTier.T2);
            Upgrade(w, 1, TechTier.T2, 1); // Commander
            Upgrade(w, 1, TechTier.T2, 999);
            Upgrade(w, 1, TechTier.T3);
            Produce(w, 1, 102, tier: TechTier.T2);
            Produce(w, 1, 102);
            w.StepEconomy();
            Assert.That(w.Orders.Length, Is.Zero);
            Assert.That(w.Economy[0].MassSpent, Is.Zero);

            Produce(w, 1, 111);
            w.StepEconomy(45);
            Upgrade(w, 2, TechTier.T2);
            w.StepEconomy(45);
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(35).Within(.001));
            Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(120).Within(.001));
            w.Place(w.Find(5), 20, 10);

            Upgrade(w, 1, TechTier.T2); // Reused ID
            Upgrade(w, 2, TechTier.T2);
            Upgrade(w, 3, TechTier.T2);
            Produce(w, 3, 105);
            Produce(w, 3, 111, 3);
            w.StepEconomy(90);
            Assert.That(w.Orders.Length, Is.EqualTo(3));
            Assert.That(w.Orders[1].Kind, Is.EqualTo(WorkKind.FactoryUpgrade));
            Assert.That(w.Orders[1].ProducerId, Is.EqualTo(2));
            Assert.That(w.Orders[1].Progress, Is.EqualTo(.5).Within(.0001));
            Assert.That(w.Orders[2].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Find(6)).UnitId, Is.EqualTo(111));

            var orders = w.Orders;
            orders.ElementAt(1).Status = WorkStatus.Paused;
            w.StepEconomy();
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
                { FactorySimId = 2, TargetModule = FactoryModuleKind.Air });
            Upgrade(w, 4, TechTier.T2);
            Produce(w, 4, 105);
            w.StepEconomy();
            Assert.That(Factory(w).ActiveOrderId, Is.EqualTo(2));
            Assert.That(Factory(w).ActiveModule, Is.EqualTo(FactoryModuleKind.Land));
            Assert.That(w.Orders.Length, Is.EqualTo(3));
            Assert.That(w.Economy[0].MassSpent, Is.Zero);
            orders = w.Orders;
            orders.ElementAt(1).Status = WorkStatus.Active;
            Produce(w, 4, 102);
            w.StepEconomy(90);
            Assert.That(Factory(w).BaseTier, Is.EqualTo(TechTier.T2));
            Assert.That(w.Orders.Length, Is.EqualTo(3));

            Upgrade(w, 4, TechTier.T2);
            Produce(w, 4, 102, 3);
            Produce(w, 4, 102);
            w.StepEconomy();
            Assert.That(w.Orders[3].InvestedMass, Is.LessThan(1));
            w.StepEconomy(179);
            Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Find(7)).UnitId, Is.EqualTo(102));
            Assert.That(w.Economy[0].TotalMassRetoolLoss, Is.Zero);
            Assert.That(w.Economy[0].TotalEnergyRetoolLoss, Is.Zero);
        }

        [TestCase(2, 180, 270, 360)]
        [TestCase(6, 60, 90, 120)]
        public void EachTierConsumesRealBuildPowerAndBothResourcesBeforeUnlock(int power, int t2, int t3, int experimental)
        {
            using var w = World(power);
            Advance(1, TechTier.T2, t2, 140, 480);
            Advance(2, TechTier.T3, t3, 315, 1080);
            Advance(3, TechTier.Experimental, experimental, 560, 1920);

            void Advance(int id, TechTier target, int ticks, int mass, int energy)
            {
                var before = w.Economy[0];
                var tier = Factory(w).BaseTier;
                Upgrade(w, (uint)id, target);
                w.StepEconomy(ticks / 2);
                Assert.That(Factory(w).BaseTier, Is.EqualTo(tier));
                Assert.That(Factory(w).ActiveOrderId, Is.EqualTo(id));
                Assert.That(Factory(w).RetoolProgress, Is.EqualTo(.5).Within(.00001));
                Assert.That(w.Orders[id - 1].InvestedMass, Is.EqualTo(mass / 2f).Within(.01));
                Assert.That(w.Orders[id - 1].InvestedEnergy, Is.EqualTo(energy / 2f).Within(.01));
                w.StepEconomy(ticks / 2 - 1);
                Assert.That(Factory(w).BaseTier, Is.EqualTo(tier));
                w.StepEconomy();
                Assert.That(Factory(w).BaseTier, Is.EqualTo(target));
                Assert.That(Factory(w, 2).BaseTier, Is.EqualTo(TechTier.T1));
                Assert.That(Factory(w).ActiveOrderId, Is.Zero);
                Assert.That(w.Orders[id - 1].Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(before.MassStored - w.Economy[0].MassStored, Is.EqualTo(mass).Within(.03));
                Assert.That(before.EnergyStored - w.Economy[0].EnergyStored, Is.EqualTo(energy).Within(.05));
            }
        }
    }
}

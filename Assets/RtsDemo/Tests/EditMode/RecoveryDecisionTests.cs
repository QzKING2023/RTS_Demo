using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class RecoveryDecisionTests
    {
        static void Produce(CombatTestWorld w, int index, uint order, ushort product, float2 exit)
        {
            w.Orders.Add(new WorkOrder
            {
                Id = order, SeatIndex = 0, Kind = WorkKind.Production, UnitId = product,
                ProducerId = (uint)index + 1, Position = exit
            });
            StreamingEconomyTests.Assign(w, index, order);
            if (w.Manager.HasComponent<UniversalFactoryState>(w.Units[index]))
                w.Manager.SetComponentData(w.Units[index], new UniversalFactoryState
                    { BaseTier = TechTier.T1, ActiveOrderId = order, ActiveModule = FactoryModuleKind.Land });
        }

        static void Run(CombatTestWorld w, int ticks)
        {
            for (int i = 0; i < ticks; i++) w.StepAiFull();
        }

        [TestCase(Faction.Atlas)]
        [TestCase(Faction.Lattice)]
        public void RestoredGenerationClearsTheStallWithoutOrderingAnExtraGenerator(Faction faction)
        {
            bool atlas = faction == Faction.Atlas;
            var seat = CombatTestWorld.Funded(0, 4, 4, atlas ? new ushort[] { 101, 108, 109, 106 }
                : new ushort[] { 201, 208, 209 });
            seat.Faction = faction;
            seat.StartingEnergy = 0;
            seat.StartingMass = 70;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10,
                configure: a => { if (a.UnitId is 109 or 209) a.Economy.EnergyGeneration = 100; });
            w.Place(w.Units[1], 22, 18);
            var generator = w.Units[2];
            var hp = w.Manager.GetComponentData<Health>(generator);
            w.Manager.RemoveComponent<Health>(generator);
            Produce(w, 1, 1, atlas ? (ushort)111 : (ushort)214, new float2(26, 18));
            w.StepFull();
            Assert.That(w.Economy[0].EnergyStalled, Is.True);
            w.Manager.AddComponentData(generator, hp);
            w.EnableAi(42, 0);
            w.StepAiFull();
            Assert.That(w.Economy[0].EnergyStalled, Is.False);
            Assert.That(w.Orders[0].Progress, Is.Positive);
            w.StepFull(95);
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(35).Within(.001));
        }

        [TestCase(14, false)]
        [TestCase(15, true)]
        public void OnlyTheFedMotherCanResumeFissionAtHerOwnFloor(int recovered, bool cyst)
        {
            var seat = CombatTestWorld.Seat(0, 3, 3, 301, cores: 2, troops: 0);
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10,
                deposits: new[] { new int2(5, 3) });
            w.Place(w.Units[1], 14, 22);
            for (int i = 0; i < 2; i++)
            {
                var state = w.Manager.GetComponentData<MotherMassState>(w.Units[i]);
                state.CurrentMass = 540;
                w.Manager.SetComponentData(w.Units[i], state);
                w.Manager.SetComponentData(w.Units[i], new Health { Current = 540 });
            }
            w.EnableAi(42, 0);
            w.StepAiFull();
            Assert.That(w.State.NextSimId, Is.EqualTo(3));
            var wreck = w.Manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(UnitIdentity), typeof(Wreckage));
            w.Manager.SetComponentData(wreck, new SimId { Value = 500 });
            w.Manager.SetComponentData(wreck, w.Pose(0));
            w.Manager.SetComponentData(wreck, w.Manager.GetComponentData<UnitIdentity>(w.Units[0]));
            w.Manager.SetComponentData(wreck, new Wreckage { MassValue = recovered });
            Run(w, 30);
            var economy = w.Economy[0];
            Assert.That(economy.TotalMassReclaimed, Is.EqualTo(recovered));
            Assert.That(economy.MassGeneration, Is.EqualTo(cyst ? 4 : 0));
            Assert.That(economy.EnergySpent, Is.Zero);
            Assert.That(economy.MassStored, Is.Zero);
            Assert.That(economy.DegenerationCount, Is.Zero);
            Assert.That(w.State.NextSimId, Is.EqualTo(cyst ? 4 : 3));
            if (cyst) Assert.That(w.Manager.GetComponentData<SiphonCystState>(w.Find(4)).ParentMotherId, Is.EqualTo(1));
            Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[0]).CurrentMass,
                Is.EqualTo(cyst ? 520 + economy.TotalMassGenerated : 554).Within(.001));
            Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[1]).CurrentMass, Is.EqualTo(540));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SmallerSubnetCanResumeAtTheSameGeneration(bool loseSubCore)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 201, 208, 209, 211);
            seat.Faction = Faction.Lattice;
            seat.StartingEnergy = 1;
            seat.StartingMass = 35;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10,
                configure: a => { if (a.UnitId == 209) a.Economy.EnergyGeneration = 80; });
            w.Place(w.Units[1], 22, 18);
            w.Place(w.Units[2], 18, 22);
            w.Place(w.Units[3], 18, 14);
            Produce(w, 1, 1, 214, new float2(26, 18));
            w.EnableAi(42, 0);
            Run(w, 60);
            Assert.That(w.Economy[0].EnergyStalled, Is.True);
            Assert.That(w.Economy[0].EnergyStored, Is.GreaterThan(120));
            Assert.That(w.Economy[0].PendingRecoveryEnergyDemand, Is.EqualTo(120).Within(.001));
            float progress = w.Orders[0].Progress;
            if (loseSubCore) w.Kill(3);
            w.StepAiFull();
            Assert.That(w.Economy[0].EnergyGeneration, Is.EqualTo(80));
            Assert.That(w.Economy[0].PendingRecoveryEnergyDemand, Is.EqualTo(loseSubCore ? 80 : 120).Within(.001));
            Run(w, 60);
            Assert.That(w.Economy[0].EnergyStalled, Is.EqualTo(!loseSubCore));
            Assert.That(w.Orders[0].Progress, Is.EqualTo(loseSubCore ? 1 : progress));
            Assert.That(w.State.NextSimId, Is.EqualTo(loseSubCore ? 6 : 5));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        public void BrokenBridgeUsesLocalSubCoreOrRepairsBridgeBeforeReplacingGate(bool subCore, bool unanchoredDeposit)
        {
            var seat = CombatTestWorld.Funded(0, 2, 3, subCore ? new ushort[] { 201, 208, 209, 213, 211 }
                : new ushort[] { 201, 208, 209, 213 });
            seat.Faction = Faction.Lattice;
            seat.StartingMass = subCore ? 35 : 70;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10,
                deposits: unanchoredDeposit ? new[] { new int2(5, 4) } : null,
                configure: a =>
                {
                    if (a.UnitId == 209) a.Economy.EnergyGeneration = 200;
                    if (a.UnitId == 201) a.Combat.OpticalRange = 20;
                });
            w.Place(w.Units[1], 30, 14);
            w.Place(w.Units[2], 10, 18);
            w.Place(w.Units[3], 18, 14);
            if (subCore) w.Place(w.Units[4], 26, 18);
            Produce(w, 1, 1, 214, new float2(34, 14));
            w.StepFull(15);
            float before = w.Orders[0].Progress;
            Assert.That(before, Is.Positive);
            w.Kill(3);
            w.EnableAi(42, 0);
            w.StepAiFull();
            var connection = w.Manager.GetComponentData<LatticeConnection>(w.Units[1]);
            Assert.That(connection.Disconnected, Is.EqualTo(!subCore));
            Assert.That(w.Orders[0].Progress, Is.EqualTo(before + (subCore ? 4f / 180 : 0)).Within(.0001));
            if (subCore) Assert.That(connection.RootId, Is.EqualTo(5));
            else
            {
                Run(w, 30);
                Assert.That(w.Orders[0].Progress, Is.EqualTo(before));
            }
            for (int i = 0; i < 160 && w.Orders[0].Status != WorkStatus.Complete; i++) w.StepAiFull();
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete), "Stock " + w.Economy[0].MassStored +
                " network " + w.Manager.GetComponentData<LatticeConnection>(w.Units[1]).Hops + " orders " +
                string.Join(" ", w.Orders.AsNativeArray().ToArray().Select(o => $"{o.UnitId}/{o.Position}/{o.Status}/{o.Progress}")));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(35).Within(.001));
            Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(120).Within(.001));
            Assert.That(w.Manager.GetComponentData<LatticeConnection>(w.Units[1]).Disconnected, Is.False);
            Assert.That(w.Orders.Length, Is.EqualTo(subCore ? 1 : 2));
            if (!subCore)
            {
                Assert.That(w.Orders[1].UnitId, Is.EqualTo(213));
                Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
            }
            Assert.That(w.Economy[0].EnergyStallTicks, Is.Zero);
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(0).Within(.002));
        }

        [TestCase(Faction.Atlas, 36, true)]
        [TestCase(Faction.Atlas, 35, false)]
        [TestCase(Faction.Lattice, 35, true)]
        [TestCase(Faction.Lattice, 34, false)]
        public void LastExtractorCanDeferExistingWorkThenFeedBothLinesProportionally(
            Faction faction, int mass, bool recoverable)
        {
            if (faction == Faction.Atlas)
            {
                RestoreAtlasExtractorBeforeRestartingOneLine(mass, recoverable);
                return;
            }
            const ushort extractor = 207, product = 214;
            var seat = CombatTestWorld.Funded(0, 4, 4, 201, 208, 208, 209);
            seat.Faction = faction;
            var deposit = new int2(4, 3);
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10,
                deposits: new[] { deposit }, configure: a =>
                { if (a.UnitId is 109 or 209) a.Economy.EnergyGeneration = 200; });
            w.Place(w.Units[1], 22, 18);
            w.Place(w.Units[2], 14, 18);
            w.Place(w.Units[3], 18, 22);
            Produce(w, 1, 1, product, new float2(26, 18));
            Produce(w, 2, 2, product, new float2(10, 18));
            w.StepFull(15);
            float paid = w.Orders[0].InvestedMass;
            Assert.That(paid, Is.Positive);
            var economy = w.Economy;
            var row = economy[0];
            row.MassStored = mass;
            economy[0] = row;
            w.EnableAi(42, 0);
            Run(w, 120);
            Assert.That(w.Economy[0].EnergyStallTicks, Is.Zero);
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(recoverable ? 4 : 0));
            Assert.That(w.Orders.Length, Is.EqualTo(recoverable ? 3 : 2));
            Assert.That(w.Orders[0].InvestedMass, Is.GreaterThan(paid));
            Assert.That(w.Orders[1].Progress, Is.EqualTo(w.Orders[0].Progress).Within(.0001));
            if (!recoverable)
            {
                Assert.That(w.Economy[0].MassThrottle, Is.Zero);
                Assert.That(w.Events.Any(e => e.EventKind is AiEventKind.DemandPaused or AiEventKind.DemandResumed), Is.False);
                return;
            }
            Assert.That(w.Orders[2].UnitId, Is.EqualTo(extractor));
            Assert.That(w.Orders[2].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Economy[0].MassThrottle, Is.InRange(.01f, .99f));
            for (int i = 0; i < 500 && w.Orders[0].Status != WorkStatus.Complete; i++) w.StepAiFull();
            foreach (var order in w.Orders)
            {
                Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(order.InvestedMass, Is.EqualTo(35).Within(.001));
                Assert.That(order.InvestedEnergy, Is.EqualTo(120).Within(.002));
            }
            Assert.That(w.Economy[0].TotalMassGenerated + mass + 2 * paid - w.Economy[0].MassStored,
                Is.EqualTo(105).Within(.002));
        }

        static void RestoreAtlasExtractorBeforeRestartingOneLine(int mass, bool recoverable)
        {
            var home = CombatTestWorld.Funded(0, 2, 3, 175, 108, 108, 171, 106);
            home.StartingMass = .4f;
            using var w = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 28, 4) }, 32, 10,
                deposits: new[] { new int2(5, 3) });
            w.Place(w.Units[1], 30, 10);
            w.Place(w.Units[2], 30, 26);
            w.Place(w.Units[3], 46, 18);
            w.Place(w.Units[4], 18, 14);
            Produce(w, 1, 1, 111, new float2(36, 10));
            Produce(w, 2, 2, 111, new float2(36, 26));
            w.StepFull(15);
            float paid = w.Orders[0].InvestedMass;
            Assert.That(paid, Is.Positive);
            Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(paid));
            Assert.That(w.Economy[0].MassStalled, Is.True);
            Assert.That(w.Economy[0].EnergyStalled, Is.False);
            double generated = w.Economy[0].TotalMassGenerated;
            w.Economy.ElementAt(0).MassStored = mass;
            w.EnableAi(42, 0);
            w.StepAiFull();
            Assert.That(w.Orders.Length, Is.EqualTo(recoverable ? 3 : 2));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(paid));
            Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(paid));
            Assert.That(w.Economy[0].EnergyStallTicks, Is.Zero);
            if (!recoverable)
            {
                Assert.That(w.Economy[0].MassSpent, Is.Zero);
                Assert.That(w.Economy[0].MassStored, Is.GreaterThan(mass));
                Assert.That(w.Events.Any(e => e.EventKind == AiEventKind.DemandResumed), Is.False);
                return;
            }

            Assert.That(w.Orders[2].UnitId, Is.EqualTo(107));
            Assert.That(w.Orders[2].InvestedMass, Is.Positive);
            w.StepEconomy(179);
            Assert.That(w.Orders[2].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders[2].InvestedMass, Is.EqualTo(36));
            Assert.That(w.Orders[2].InvestedEnergy, Is.EqualTo(120));
            // 矿点和基地每秒合计 5 物质。一条产线每秒消耗 12，积累 71 物质只够补齐一条。
            w.StepEconomy(390);
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(5));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(71).Within(.002));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(paid));
            Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(paid));
            w.StepAiFull();
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(w.Orders[0].InvestedMass, Is.GreaterThan(paid));
            Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(paid));
            w.StepEconomy(299);
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(120));
            Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(400));
            Assert.That(w.Economy[0].EnergyStallTicks, Is.Zero);
            Assert.That(w.Economy[0].TotalMassGenerated - generated + mass + paid - w.Economy[0].MassStored,
                Is.EqualTo(156).Within(.002));
            w.StepEconomy(420);
            Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(paid));
            w.StepAiFull();
            w.StepEconomy(299);
            Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(120));
            Assert.That(w.Orders[1].InvestedEnergy, Is.EqualTo(400));
            Assert.That(w.Economy[0].TotalMassGenerated - generated + mass + 2 * paid - w.Economy[0].MassStored,
                Is.EqualTo(276).Within(.003));
        }

        [Test]
        public void AGeneratorTakesPriorityOverStorageAndOnlyOneGeneratorRestarts()
        {
            var home = CombatTestWorld.Funded(0, 1, 3, 175, 106, 106, 106, 171);
            home.StartingMass = .1f;
            using var w = new CombatTestWorld(new[] { home, CombatTestWorld.Funded(4, 14, 3) });
            w.Place(w.Units[4], 38, 14);
            for (int i = 1; i <= 3; i++)
            {
                w.Place(w.Units[i], 14, 6 + i * 4);
                w.Orders.Add(new WorkOrder
                {
                    Id = (uint)i, Kind = WorkKind.Construction, UnitId = i == 1 ? (ushort)172 : (ushort)109,
                    ProducerId = (uint)i + 1, Position = new float2(18, 6 + i * 4)
                });
                StreamingEconomyTests.Assign(w, i, (uint)i);
            }
            w.StepEconomy(15);
            Assert.That(w.Economy[0].MassStalled, Is.True);
            Assert.That(w.Economy[0].EnergyStalled, Is.False);
            float storage = w.Orders[0].InvestedMass;
            float plant = w.Orders[1].InvestedMass;
            w.Economy.ElementAt(0).MassStored = 29;
            w.EnableAi(42, 0);
            w.StepAiFull();
            Assert.That(w.Orders[1].InvestedMass, Is.GreaterThan(plant));
            w.StepEconomy(14);
            w.StepAiFull();
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(storage));
            Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(w.Orders[2].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(w.Orders[2].InvestedMass, Is.EqualTo(plant));
        }

        [TestCase(Faction.Atlas, 3)]
        [TestCase(Faction.Lattice, 6)]
        public void RecoveryBuildsEnoughGenerationBeforeResumingInterruptedProduction(Faction faction, int added)
        {
            bool atlas = faction == Faction.Atlas;
            var seat = CombatTestWorld.Funded(0, 4, 4, atlas ? new ushort[] { 101, 108, 109 }
                : new ushort[] { 201, 208, 209 });
            seat.Faction = faction;
            seat.StartingEnergy = 5;
            seat.StartingMass = seat.MassStorageCap = (1 + added) * 35;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10);
            w.Place(w.Units[1], 22, 18);
            w.Place(w.Units[2], 18, 22);
            Produce(w, 1, 1, atlas ? (ushort)111 : (ushort)214, new float2(26, 18));
            w.EnableAi(42, 0);
            Run(w, 10);
            float interrupted = w.Orders[0].Progress;
            Assert.That(interrupted, Is.Positive);
            uint stalledTicks = w.Economy[0].EnergyStallTicks;
            for (int tick = 0; tick < 1100 && w.Orders[0].Status != WorkStatus.Complete; tick++)
            {
                w.StepAiFull();
                if (w.Economy[0].EnergyGeneration < (atlas ? 40 : 80))
                    Assert.That(w.Orders[0].Progress, Is.EqualTo(interrupted));
            }
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Economy[0].EnergyStallTicks, Is.EqualTo(stalledTicks));
            Assert.That(w.Orders.AsNativeArray().ToArray().Count(o => o.Kind == WorkKind.Construction &&
                o.Status == WorkStatus.Complete && o.UnitId == (atlas ? 109 : 209)), Is.EqualTo(added));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(35).Within(.001));
            Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(120).Within(.001));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(0).Within(.002));
            Assert.That(w.Events.Count(e => e.EventKind == AiEventKind.DemandPaused && e.OrderId == 1), Is.EqualTo(1));
            Assert.That(w.Events.Count(e => e.EventKind == AiEventKind.DemandResumed && e.OrderId == 1), Is.EqualTo(1));
        }

        [TestCase(Faction.Atlas, 40)]
        [TestCase(Faction.Lattice, 80)]
        public void ProductionUsesStockUntilExhaustedAndWaitsForFullGeneration(Faction faction, int draw)
        {
            bool atlas = faction == Faction.Atlas;
            var seat = CombatTestWorld.Funded(0, 4, 4, atlas ? new ushort[] { 101, 108, 109, 107 }
                : new ushort[] { 201, 208, 209, 207 });
            seat.Faction = faction;
            seat.StartingEnergy = 19;
            seat.StartingMass = 35;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10,
                configure: a => { if (a.UnitId is 107 or 207) a.Economy.EnergyGeneration = draw - 12; });
            var extra = w.Units[3];
            var hp = w.Manager.GetComponentData<Health>(extra);
            w.Manager.RemoveComponent<Health>(extra);
            w.Place(w.Units[1], 22, 18);
            w.Place(w.Units[2], 18, 22);
            w.Place(extra, 18, 14);
            Produce(w, 1, 1, atlas ? (ushort)111 : (ushort)214, new float2(26, 18));
            w.EnableAi(42, 0);
            Run(w, 5);
            Assert.That(w.Economy[0].EnergyStalled, Is.False);
            Assert.That(w.Orders[0].Progress, Is.Positive);
            Assert.That(w.Economy[0].EnergyStored, Is.InRange(.1f, 18.9f));
            for (int i = 0; i < 30 && !w.Economy[0].EnergyStalled; i++) w.StepAiFull();
            Assert.That(w.Economy[0].EnergyStalled, Is.True);
            float progress = w.Orders[0].Progress;
            Run(w, 240);
            Assert.That(w.Economy[0].EnergyStored, Is.GreaterThan(80));
            Assert.That(w.Economy[0].EnergyGeneration, Is.EqualTo(12));
            Assert.That(w.Orders[0].Progress, Is.EqualTo(progress));
            Assert.That(w.Events.Count(e => e.EventKind == AiEventKind.DemandResumed), Is.Zero);
            w.Manager.AddComponentData(extra, hp);
            Run(w, 110);
            Assert.That(w.Economy[0].EnergyStalled, Is.False);
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(35).Within(.001));
            Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(120).Within(.001));
            Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Find(w.State.NextSimId)).UnitId,
                Is.EqualTo(w.Orders[0].UnitId));
        }
    }
}

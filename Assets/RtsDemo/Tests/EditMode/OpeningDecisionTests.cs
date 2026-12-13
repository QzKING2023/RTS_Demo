using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class OpeningDecisionTests
    {
        static CombatTestWorld TwoFactories(float mass)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 101, 106, 108, 108, 109, 109, 109, 109);
            seat.StartingMass = mass;
            var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10);
            w.EnableAi(42, 0);
            w.StepFull(15);
            return w;
        }

        [TestCase(35, 1), TestCase(70, 2)]
        public void IdleFactoriesOnlyStartWorkTheyCanFinish(int mass, int products)
        {
            using var w = TwoFactories(mass);
            uint initial = w.State.NextSimId;
            for (int tick = 0; tick < 100; tick++) w.StepAiFull();
            var production = w.Orders.AsNativeArray().ToArray().Where(o => o.Kind == WorkKind.Production).ToArray();
            Assert.That(production, Has.Length.EqualTo(products));
            Assert.That(production.All(o => o.Status == WorkStatus.Complete), Is.True);
            Assert.That(w.State.NextSimId - initial, Is.EqualTo(products));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(0).Within(.001f));
        }

        [TestCase(101, 107, 108), TestCase(201, 207, 208), TestCase(301, 307, 301)]
        public void ACoreWithOpeningReservesEstablishesIncomeThenFieldsAMobileCombatant(
            int core, int extractor, int producer)
        {
            var seat = CombatTestWorld.Seat(0, 3, 3, (ushort)core, troops: 0);
            if (core != 301)
            {
                seat.StartingMass = seat.MassStorageCap = 210;
                seat.StartingEnergy = seat.EnergyStorageCap = 720;
            }
            var deposit = new int2(3, 2);
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 24, 3) },
                28, 10, deposits: new[] { deposit });
            w.EnableAi(42, 0);
            w.StepAiFull();
            if (core == 301)
            {
                Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[0]).CurrentMass, Is.EqualTo(525));
                Assert.That(w.State.NextSimId, Is.EqualTo(3));
            }
            else
            {
                var first = w.Orders[0];
                Assert.That(first.UnitId, Is.EqualTo(extractor));
                Assert.That(first.Progress, Is.InRange(.001f, .99f));
                Assert.That(first.InvestedMass, Is.Positive);
                Assert.That(first.InvestedEnergy, Is.Positive);
            }

            bool connectedProducer = core == 301;
            uint next = 3;
            for (int tick = 0; tick < 750; tick++)
            {
                w.StepAiFull();
                while (next <= w.State.NextSimId)
                {
                    var entity = w.Find(next++);
                    var id = w.Manager.GetComponentData<UnitIdentity>(entity);
                    var def = w.Catalog.GetByIndex(id.CatalogIndex);
                    var pos = w.Manager.GetComponentData<UnitPose>(entity).Position;
                    if (id.UnitId == extractor)
                    {
                        Assert.That(pos, Is.EqualTo(((float2)deposit + .5f) * 4));
                        if (core == 301)
                            Assert.That(w.Manager.GetComponentData<SiphonCystState>(entity).ParentMotherId, Is.EqualTo(1));
                    }
                    if (id.UnitId == producer) connectedProducer = true;
                    if (id.IsStructure || def.Weapon.Mode == WeaponMode.None) continue;
                    Assert.That(connectedProducer, Is.True);
                    Assert.That(def.Combat.MoveSpeed, Is.Positive);
                    Assert.That(UnitPlacement.At(ref w.Map, def, pos).Allowed, Is.True);
                    Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(4));
                    Assert.That(w.Economy[0].TotalMassGenerated, Is.Positive);
                    if (core == 301)
                    {
                        Assert.That(w.Economy[0].TotalMassGenerated, Is.GreaterThanOrEqualTo(29.99));
                        Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[0]).CurrentMass,
                            Is.EqualTo(560 - 70 + w.Economy[0].TotalMassGenerated).Within(.01));
                    }
                    else
                    {
                        var order = w.Orders.AsNativeArray().ToArray().Single(o =>
                            o.UnitId == id.UnitId && o.Status == WorkStatus.Complete);
                        Assert.That(order.InvestedMass, Is.EqualTo(def.Combat.MassCost).Within(.001));
                        Assert.That(order.InvestedEnergy, Is.EqualTo(def.Combat.EnergyCost).Within(.001));
                        if (core == 201)
                            Assert.That(w.Manager.GetComponentData<LatticeConnection>(w.Find(order.ProducerId)).Disconnected, Is.False);
                    }
                    return;
                }
            }
            Assert.Fail("No mobile combat unit completed.");
        }

        [TestCase(560, 520, false, 1), TestCase(520, 560, false, 2)]
        [TestCase(540, 540, false, 0), TestCase(560, 520, true, 0)]
        public void FissionUsesOnlyTheIssuingMothersUncommittedMass(
            int firstMass, int secondMass, bool alreadySplitting, int expectedParent)
        {
            var seat = CombatTestWorld.Seat(0, 4, 4, 301, cores: 2, troops: 0);
            var deposit = new int2(5, 4);
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 24, 3) },
                28, 10, deposits: new[] { deposit });
            for (int i = 0; i < 2; i++)
            {
                var mother = w.Manager.GetComponentData<MotherMassState>(w.Units[i]);
                mother.CurrentMass = i == 0 ? firstMass : secondMass;
                w.Manager.SetComponentData(w.Units[i], mother);
                w.Manager.SetComponentData(w.Units[i], new Health { Current = mother.CurrentMass });
            }
            if (alreadySplitting)
                w.Manager.GetBuffer<AmalgamFissionCommand>(w.Match).Add(new AmalgamFissionCommand
                {
                    MotherSimId = 1, Sequence = 1, UnitId = 311, SpawnCell = new int2(4, 5), ProtectTierFloor = 1
                });
            w.EnableAi(42, 0);
            for (int tick = 0; tick < 31; tick++) w.StepAiFull();
            using var cysts = w.Manager.CreateEntityQuery(typeof(SiphonCystState));
            Assert.That(cysts.CalculateEntityCount(), Is.EqualTo(expectedParent == 0 ? 0 : 1));
            if (expectedParent != 0)
            {
                Assert.That(cysts.GetSingleton<SiphonCystState>().ParentMotherId, Is.EqualTo(expectedParent));
                Assert.That(w.Economy[0].TotalMassGenerated, Is.EqualTo(4).Within(.001));
            }
            Assert.That(w.State.NextSimId, Is.EqualTo(expectedParent != 0 || alreadySplitting ? 4 : 3));
            if (alreadySplitting)
                Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Find(4)).UnitId, Is.EqualTo(311));
            for (int i = 0; i < 2; i++)
            {
                float expected = i == 0 ? firstMass : secondMass;
                if (i == 0 && alreadySplitting) expected -= 35;
                if (expectedParent == i + 1) expected += 4 - 35;
                var mother = w.Manager.GetComponentData<MotherMassState>(w.Units[i]);
                Assert.That(mother.CurrentMass, Is.EqualTo(expected).Within(.01));
                Assert.That(mother.CurrentTier, Is.EqualTo(TechTier.Experimental));
            }
            Assert.That(w.Economy[0].EnergySpent, Is.Zero);
            Assert.That(w.Economy[0].UsesEnergy, Is.False);
        }

        [TestCase(52, 1), TestCase(53, 2)]
        public void APartlyPaidPausedOrderAndItsAssistantReserveOnlyItsRemainingCost(int mass, int products)
        {
            using var w = TwoFactories(mass);
            uint initial = w.State.NextSimId;
            // Also cover an order identified only by its WorkAssignment.
            w.Orders.Add(new WorkOrder
            {
                Id = 9, SeatIndex = 0, Kind = WorkKind.Production, Status = WorkStatus.Paused,
                UnitId = 111, Position = new float2(14, 10), Progress = .5f, InvestedMass = 17.5f, InvestedEnergy = 60
            });
            StreamingEconomyTests.Assign(w, 1, 9);
            StreamingEconomyTests.Assign(w, 2, 9);
            w.Manager.SetComponentData(w.Units[2], new UniversalFactoryState
                { BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land });
            w.StepAiFull();
            w.StepFull(100);
            Assert.That(w.State.NextSimId - initial, Is.EqualTo(products));
            Assert.That(w.Orders.Length, Is.EqualTo(products));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(35).Within(.001));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(mass - 17.5 - (products - 1) * 35).Within(.001));
        }

        [TestCase(Faction.Atlas, false), TestCase(Faction.Lattice, false)]
        [TestCase(Faction.Atlas, true), TestCase(Faction.Lattice, true)]
        public void MobileRepairTargetMustRemainInRangeOfAnAssignedBuilder(Faction faction, bool assistant)
        {
            ushort core = faction == Faction.Atlas ? (ushort)101 : (ushort)201;
            ushort mobile = faction == Faction.Atlas ? (ushort)111 : (ushort)214;
            var seat = CombatTestWorld.Funded(0, 3, 5, assistant ?
                new[] { core, mobile, (ushort)(core + 5) } : new[] { core, mobile });
            seat.Faction = faction;
            seat.StartingMass = 42;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 12,
                deposits: new[] { new int2(3, 7) });
            w.Place(w.Units[1], 18, 22);
            w.Manager.SetComponentData(w.Units[1], new Health { Current = 70 });
            w.Orders.Add(new WorkOrder
            {
                Id = 1, ProducerId = 1, UnitId = mobile, TargetId = 2,
                Kind = WorkKind.Repair, Position = w.Pose(1).Position
            });
            StreamingEconomyTests.Assign(w, 0, 1);
            if (assistant)
            {
                w.Place(w.Units[2], 22, 22);
                StreamingEconomyTests.Assign(w, 2, 1);
            }
            w.StepFull(15);
            float paid = w.Orders[0].InvestedMass;
            Assert.That(paid, Is.Positive);
            w.Place(w.Units[1], 30, 22);
            w.EnableAi(42, 0);
            w.Ai.Update();
            w.Manager.SetComponentData(w.Units[1], new LandOrder());
            w.StepFull(120);
            Assert.That(w.Orders[0].Status, Is.EqualTo(assistant ? WorkStatus.Complete : WorkStatus.Canceled));
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(assistant ? 17.5f : paid).Within(.001));
            if (assistant) Assert.That(w.Manager.GetComponentData<Health>(w.Units[1]).Current, Is.EqualTo(140));
            else Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(4));
        }

        [TestCase(WorkStatus.Active, false), TestCase(WorkStatus.Paused, false)]
        [TestCase(WorkStatus.Active, true), TestCase(WorkStatus.Canceled, false)]
        public void LosingOrCancelingTheBuilderReleasesItsSiteAndResources(WorkStatus status, bool detached)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 101, 106, 109);
            seat.StartingMass = 35;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 24, 3) }, 28, 10,
                deposits: new[] { new int2(5, 4) });
            w.Orders.Add(new WorkOrder
            {
                Id = 9, SeatIndex = 0, ProducerId = 2, UnitId = 107, Kind = WorkKind.Construction,
                Position = new float2(22, 18), Status = status
            });
            if (!detached)
            {
                StreamingEconomyTests.Assign(w, 1, 9);
                if (status != WorkStatus.Canceled) w.Kill(1);
            }
            w.EnableAi(42, 0);
            for (int tick = 0; tick < 120; tick++) w.StepAiFull();
            var completed = w.Orders.AsNativeArray().ToArray()
                .Single(o => o.UnitId == 107 && o.Status == WorkStatus.Complete);
            Assert.That(completed.Id, Is.Not.EqualTo(9));
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(4));
            Assert.That(w.Economy[0].TotalMassGenerated, Is.Positive);
        }

        [TestCase(true, 1), TestCase(false, 0)]
        public void OnlyLiveSustainedIncomeCanFinanceWorkBeyondStock(bool extractorSurvives, int products)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 101, 106, 108, 108, 109, 109, 109, 109, 107);
            seat.StartingMass = 24;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 24, 3) }, 28, 10,
                deposits: new[] { new int2(4, 6) });
            w.Place(w.Units[8], 18, 26);
            w.EnableAi(42, 0);
            w.StepFull(15);
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(26).Within(.001));
            if (!extractorSurvives) w.Kill(8);
            uint initial = w.State.NextSimId;
            w.StepAiFull();
            w.StepFull(100);
            Assert.That(w.Orders.Length, Is.EqualTo(products));
            Assert.That(w.State.NextSimId - initial, Is.EqualTo(products));
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(extractorSurvives ? 4 : 0));
        }

        [TestCase(WorkStatus.Active, 2)]
        [TestCase(WorkStatus.Paused, 1)]
        public void DeferredRetoolBudgetsOnlyTheCreditSettlementWillGive(WorkStatus prior, int products)
        {
            using var w = TwoFactories(53);
            var initial = w.State.NextSimId;
            w.Orders.Add(new WorkOrder
            {
                Id = 1, ProducerId = 3, UnitId = 111, Progress = .5f,
                Kind = WorkKind.Production, Status = prior, Position = new float2(14, 10)
            });
            StreamingEconomyTests.Assign(w, 2, 1);
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 3, NewOrderId = 2, TargetUnitId = 112, ExitPosition = new float2(14, 10)
            });
            w.StepAiFull();
            w.StepFull(100);
            Assert.That(w.State.NextSimId - initial, Is.EqualTo(products));
            Assert.That(w.Orders.Length, Is.EqualTo(products + 1));
            Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(products == 2 ? .5f : 18f).Within(.001));
        }

        [TestCase(14, true), TestCase(-10, false), TestCase(94, false)]
        public void QueuedRetoolConsumesOneCommitmentAndRejectionReleasesIt(int x, bool legalExit)
        {
            using var w = TwoFactories(35);
            uint initial = w.State.NextSimId;
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 3, NewOrderId = 7, TargetModule = FactoryModuleKind.Land, TargetUnitId = 111,
                ExitPosition = new float2(x, 10)
            });
            for (int tick = 0; tick < 120; tick++) w.StepAiFull();
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            Assert.That(w.Orders[0].Id == 7, Is.EqualTo(legalExit));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.State.NextSimId, Is.EqualTo(initial + 1));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(0).Within(.001));
        }

        [Test]
        public void DistantExitCannotReplaceAPartlyPaidProduct()
        {
            using var w = TwoFactories(35);
            void Queue(uint order, ushort product, float x) =>
                w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = 3, NewOrderId = order, TargetUnitId = product, ExitPosition = new float2(x, 10)
                });
            Queue(7, 111, 14);
            w.StepFull(45);
            Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(17.5).Within(.001));
            Queue(8, 112, 94);
            w.StepFull(45);
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Find(w.State.NextSimId)).UnitId, Is.EqualTo(111));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(0).Within(.001));
        }

        [TestCase(Faction.Atlas, 140, 0), TestCase(Faction.Atlas, 175, 1)]
        [TestCase(Faction.Lattice, 140, 0), TestCase(Faction.Lattice, 175, 1)]
        public void UpgradesAndProductionShareTheSameBudget(Faction faction, int mass, int extraUnits)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, faction == Faction.Atlas
                ? new ushort[] { 101, 106, 108, 108, 109, 109, 109, 109, 111, 112 }
                : new ushort[] { 201, 206, 208, 208, 209, 209, 209, 209, 214, 214 });
            seat.Faction = faction;
            seat.StartingMass = mass;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10);
            w.EnableAi(42, 0);
            w.StepFull(15);
            uint initial = w.State.NextSimId;
            // Isolate execution of an authorized investment from the development policy.
            IFactionDoctrine doctrine = faction == Faction.Atlas ? new AtlasFactionDoctrine() : new LatticeFactionDoctrine();
            w.Ai.Registry.Register(new StrategicIntelTests.PlanOverride(faction, doctrine, p => p.TargetTier = TechTier.T2));
            w.StepAiFull();
            w.StepFull(200);
            var orders = w.Orders.AsNativeArray().ToArray();
            Assert.That(orders, Has.Length.EqualTo(extraUnits + 1));
            Assert.That(orders.All(o => o.Status == WorkStatus.Complete), Is.True);
            var upgrade = orders.Single(o => o.UpgradeTier == TechTier.T2);
            Assert.That(upgrade.InvestedMass, Is.EqualTo(140).Within(.01));
            Assert.That(upgrade.InvestedEnergy, Is.EqualTo(480).Within(.01));
            Assert.That(w.State.NextSimId - initial, Is.EqualTo(extraUnits));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(0).Within(.01));
        }
    }
}

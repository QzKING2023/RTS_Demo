using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class DevelopmentDecisionTests
    {
        static CombatTestWorld Base(Faction faction, float extraction, float generation)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, faction == Faction.Atlas
                ? new ushort[] { 101, 108, 106, 107, 109, 111, 113 }
                : new ushort[] { 201, 208, 206, 207, 209, 214, 202 });
            seat.Faction = faction;
            var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4, 101, 102) },
                32, 10, deposits: new[] { new int2(4, 6) }, configure: def =>
                {
                    if (def.Economy.ExtractionRate > 0) def.Economy.ExtractionRate = extraction;
                    if (def.Economy.EnergyGeneration > 0) def.Economy.EnergyGeneration = generation;
                });
            w.Place(w.Units[1], 22, 18);
            w.Place(w.Units[3], 18, 26);
            w.EnableAi(42, 0);
            return w;
        }

        static void Identify(CombatTestWorld w)
        {
            w.Manager.SetComponentData(w.Units.Last(), new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = w.Pose(w.Units.Length - 1).Position }
            });
        }

        [TestCase(false), TestCase(true)]
        public void LosingIncomeWhileTheFirstUnitIsUnderwayChangesTheNextConstruction(bool lost)
        {
            using var w = Base(Faction.Atlas, 24, 84);
            w.StepAiFull();
            w.StepFull(14);
            Assert.That(w.Orders[0].Kind, Is.EqualTo(WorkKind.Production));
            Assert.That(w.Orders[0].Progress, Is.Positive);
            if (lost) w.Kill(3);
            w.StepAiFull();
            w.StepFull(150);
            var build = w.Orders.AsNativeArray().ToArray().Single(o => o.Kind == WorkKind.Construction);
            Assert.That(build.UnitId, Is.EqualTo(lost ? 107 : 108));
            Assert.That(build.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(24));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
        }

        [TestCase(111, true), TestCase(102, false)]
        public void RestartingAQuarterPaidOrderReservesItsLoadOnce(int product, bool expand)
        {
            using var w = Base(Faction.Atlas, 24, 84);
            float mass = product == 111 ? 35 : 140;
            float energy = product == 111 ? 120 : 480;
            w.Manager.SetComponentData(w.Units[1], new UniversalFactoryState
                { BaseTier = TechTier.T2, ActiveModule = FactoryModuleKind.Land, ActiveOrderId = 9 });
            w.Orders.Add(new WorkOrder
            {
                Id = 9, ProducerId = 2, SeatIndex = 0, UnitId = (ushort)product, Kind = WorkKind.Production,
                Status = WorkStatus.Paused, Position = new float2(30, 18), Progress = .25f,
                InvestedMass = .25f * mass, InvestedEnergy = .25f * energy
            });
            StreamingEconomyTests.Assign(w, 1, 9);
            w.StepAiFull();
            w.StepFull(150);
            var orders = w.Orders.AsNativeArray().ToArray();
            var resumed = orders.Single(o => o.Id == 9);
            Assert.That(resumed.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(resumed.InvestedMass, Is.EqualTo(mass).Within(.01));
            Assert.That(resumed.InvestedEnergy, Is.EqualTo(energy).Within(.01));
            Assert.That(orders.Count(o => o.UnitId == 108 && o.Status == WorkStatus.Complete),
                Is.EqualTo(expand ? 1 : 0));
        }

        [TestCase(714, false), TestCase(715, true)]
        public void ASecondMotherCanFundAChildAndItsOwnFirstCyst(int stock, bool splits)
        {
            var seat = CombatTestWorld.Seat(0, 4, 4, 301, cores: 2, troops: 0);
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10);
            var issuer = w.Units[1];
            var mother = w.Manager.GetComponentData<MotherMassState>(issuer);
            mother.CurrentMass = stock;
            w.Manager.SetComponentData(issuer, mother);
            w.Manager.SetComponentData(issuer, new Health { Current = stock });
            w.EnableAi(42, 0);
            w.StepAiFull();
            Assert.That(w.Manager.GetBuffer<SeatState>(w.Match)[0].LiveCores, Is.EqualTo(splits ? 3 : 2));
            if (!splits) return;
            var child = w.Manager.GetComponentData<MotherMassState>(w.Find(w.State.NextSimId));
            Assert.That(child.CurrentTier, Is.EqualTo(TechTier.T2));
            Assert.That(child.CurrentMass, Is.EqualTo(195));
            Assert.That(w.Manager.GetComponentData<MotherMassState>(issuer).CurrentMass, Is.EqualTo(520));
            Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[0]).CurrentMass, Is.EqualTo(560));
        }

        [TestCase(155), TestCase(300)]
        public void AFeedingMotherCanGrowIntoItsCounterWithoutBuyingTechnology(int initialMass)
        {
            using var w = new CombatTestWorld(new[] { CombatTestWorld.Seat(0, 4, 4, 301, troops: 0),
                CombatTestWorld.Funded(4, 28, 4) }, 32, 10,
                terrain: (x,y) => new MapCell(y >= 5 ? ElevationTier.Seabed : ElevationTier.Plains),
                deposits: new[] { new int2(3, 4) }, configure: def =>
                {
                    if (def.Chassis.IsSiphonCyst) def.Economy.ExtractionRate = 15;
                    if (def.UnitId == 301) def.Combat.MoveSpeed = 0;
                });
            w.EnableAi(42, 0);
            w.StepAiFull();
            w.StepFull(14);
            Assert.That(w.Economy[0].MassGeneration, Is.EqualTo(15));
            var tier = MotherMassRules.TierFor(initialMass);
            w.Manager.SetComponentData(w.Units[0], new MotherMassState
                { CurrentMass = initialMass, CurrentTier = tier, PeakTier = tier });
            w.Manager.SetComponentData(w.Units[0], new Health { Current = initialMass });
            uint initial = w.State.NextSimId;
            double before = w.Economy[0].TotalMassGenerated;
            for (int i = 0; i <= 300 && w.State.NextSimId == initial; i++)
            {
                if (i % 15 == 0) w.Manager.SetComponentData(w.Units.Last(), new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = IntelMask.Sonar, Position = new float2(94, 22) }
                });
                w.StepAiFull();
            }
            Assert.That(w.State.NextSimId, Is.EqualTo(initial + 1));
            Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Find(initial + 1)).Role, Is.EqualTo(TacticalRole.AntiSub));
            var mother = w.Manager.GetComponentData<MotherMassState>(w.Units[0]);
            Assert.That(mother.CurrentTier, Is.EqualTo(TechTier.T2));
            Assert.That(mother.CurrentMass,
                Is.EqualTo(initialMass + w.Economy[0].TotalMassGenerated - before - 140).Within(.01));
            Assert.That(w.Orders.Length, Is.Zero);
            Assert.That(w.Economy[0].EnergySpent, Is.Zero);
        }

        [TestCase(3, 0), TestCase(6, 1)]
        public void DefaultFacilitiesCanFinanceAdditionalCapacityWhenPowerIsTheLastConstraint(
            int mines, int expectedLines)
        {
            var roster = new ushort[] { 101, 108, 106, 109, 109, 109, 109, 111, 113 };
            var seat = CombatTestWorld.Funded(0, 5, 4,
                roster.Concat(Enumerable.Repeat((ushort)107, mines)).ToArray());
            var deposits = Enumerable.Range(0, mines).Select(i => new int2(i + 2, 7)).ToArray();
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 42, 4) },
                48, 12, deposits: deposits);
            for (int i = 0; i < mines; i++) w.Place(w.Units[roster.Length + i], 10 + 4 * i, 30);
            w.EnableAi(42, 0);
            uint initial = w.State.NextSimId;
            for (int i = 0; i < 550; i++)
            {
                w.StepAiFull();
                if (w.Economy[0].EnergyGeneration < 80)
                    Assert.That(w.Orders.AsNativeArray().ToArray().Any(o => o.UnitId == 108), Is.False);
            }
            var orders = w.Orders.AsNativeArray().ToArray();
            Assert.That(orders.Count(o => o.UnitId == 108 && o.Status == WorkStatus.Complete), Is.EqualTo(expectedLines));
            Assert.That(orders.Count(o => o.UnitId == 109 && o.Status == WorkStatus.Complete), Is.EqualTo(3 * expectedLines));
            Assert.That(orders.Any(o => o.ProducerId > initial && o.Kind == WorkKind.Production &&
                o.Status == WorkStatus.Complete), Is.EqualTo(expectedLines > 0));
        }

        [TestCase(Faction.Atlas, 35, false), TestCase(Faction.Atlas, 70, true)]
        [TestCase(Faction.Lattice, 140, false), TestCase(Faction.Lattice, 175, true)]
        public void RespondToAircraftBeforeSpendingOnOptionalConstructionOrOtherProduction(
            Faction faction, int stock, bool shield)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, faction == Faction.Atlas
                ? new ushort[] { 101, 108, 108, 106, 109 }
                : new ushort[] { 201, 208, 208, 206, 209 });
            seat.Faction = faction;
            seat.StartingMass = stock;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4, 101, 105) },
                32, 10, configure: def => { if (def.Economy.EnergyGeneration > 0) def.Economy.EnergyGeneration = 48; });
            if (faction == Faction.Lattice)
                w.Manager.SetComponentData(w.Units[2], new WarGateState { Tier = TechTier.T2 });
            w.EnableAi(42, 0);
            w.Manager.SetComponentData(w.Units.Last(), new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = w.Pose(0).Position + new float2(16, 0) }
            });
            uint initial = w.State.NextSimId;
            w.StepAiFull();
            w.StepFull(120);
            var orders = w.Orders.AsNativeArray().ToArray();
            Assert.That(orders.Count(o => o.Status == WorkStatus.Complete &&
                o.UnitId == (faction == Faction.Atlas ? 105 : 205)), Is.EqualTo(1));
            Assert.That(orders.Count(o => o.Status == WorkStatus.Complete &&
                o.UnitId == (faction == Faction.Atlas ? 110 : 210)), Is.EqualTo(shield ? 1 : 0));
            Assert.That(w.State.NextSimId - initial, Is.EqualTo(shield ? 2 : 1));
            Assert.That(w.Economy[0].MassStored, Is.Zero.Within(.001));
        }

        [TestCase(Faction.Atlas, 4, 84, false), TestCase(Faction.Atlas, 24, 48, false)]
        [TestCase(Faction.Atlas, 24, 84, true)]
        [TestCase(Faction.Lattice, 4, 124, false), TestCase(Faction.Lattice, 36, 84, false)]
        [TestCase(Faction.Lattice, 36, 124, true)]
        public void SustainedIncomeAddsOnlyUsableProductionCapacity(
            Faction faction, int extraction, int generation, bool expand)
        {
            using var w = Base(faction, extraction, generation);
            uint initial = w.State.NextSimId;
            // At 90 ticks a replacement generator cannot yet have come online.
            int ticks = generation < (faction == Faction.Atlas ? 80 : 120) ? 90 : 240;
            for (int i = 0; i < ticks; i++) w.StepAiFull();
            var orders = w.Orders.AsNativeArray().ToArray();
            Assert.That(orders.Any(o => o.Kind == WorkKind.Production && o.ProducerId == 2 &&
                o.Status == WorkStatus.Complete), Is.True);
            var additions = orders.Where(o => o.Kind == WorkKind.Construction &&
                o.UnitId == (faction == Faction.Atlas ? 108 : 208)).ToArray();
            Assert.That(additions, Has.Length.EqualTo(expand ? 1 : 0));
            Assert.That(w.Economy[0].EnergyStallTicks, Is.Zero);
            if (!expand) return;
            var added = additions.Single();
            Assert.That(added.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(added.InvestedMass, Is.EqualTo(35).Within(.001));
            Assert.That(added.InvestedEnergy, Is.EqualTo(120).Within(.001));
            var product = orders.First(o => o.ProducerId > initial && o.Kind == WorkKind.Production);
            Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Find(product.ProducerId)).UnitId,
                Is.EqualTo(added.UnitId));
            Assert.That(product.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(product.InvestedMass, Is.EqualTo(35).Within(.001));
        }

        [TestCase(true), TestCase(false)]
        public void OnlyAnExistingNavalExitCanCoverAnAntiSubRequest(bool highTierOnCoast)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 101, 108, 108, 106, 107, 109);
            seat.StartingMass = seat.MassStorageCap = 500;
            seat.StartingEnergy = seat.EnergyStorageCap = 1800;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) },
                32, 16, terrain: (_, y) => new MapCell(y >= 9 ? ElevationTier.Seabed : ElevationTier.Plains),
                deposits: new[] { new int2(4, 6) }, configure: def =>
                {
                    if (def.UnitId == 107) def.Economy.ExtractionRate = 60;
                    if (def.UnitId == 109) def.Economy.EnergyGeneration = 220;
                });
            w.Place(w.Units[1], 22, highTierOnCoast ? 34 : 18);
            w.Place(w.Units[2], 34, 34);
            w.Place(w.Units[4], 18, 26);
            w.Manager.SetComponentData(w.Units[1], new UniversalFactoryState { BaseTier = TechTier.T2 });
            w.EnableAi(42, 0);
            for (int i = 0; i < (highTierOnCoast ? 1 : 2); i++)
            {
                w.Manager.SetComponentData(w.Units.Last(), new TeamIntel
                    { Team0 = new IntelEcho { Mask = IntelMask.Sonar, Position = new float2(94, 42) } });
                w.StepAiFull();
                w.StepFull(179);
            }
            var orders = w.Orders.AsNativeArray().ToArray();
            var upgrades = orders.Where(o => o.Kind == WorkKind.FactoryUpgrade).ToArray();
            Assert.That(upgrades, Has.Length.EqualTo(highTierOnCoast ? 0 : 1));
            if (!highTierOnCoast)
            {
                Assert.That(upgrades[0].ProducerId, Is.EqualTo(3));
                Assert.That(upgrades[0].InvestedMass, Is.EqualTo(140).Within(.01));
                Assert.That(upgrades[0].InvestedEnergy, Is.EqualTo(480).Within(.01));
            }
            var naval = orders.Single(o => o.Kind == WorkKind.Production &&
                w.Catalog.TryGetById(o.UnitId, out var def) && def.Identity.Role == TacticalRole.AntiSub);
            Assert.That(naval.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(naval.ProducerId, Is.EqualTo(highTierOnCoast ? 2 : 3));
            Assert.That(naval.Position.y, Is.GreaterThan(36));
        }

        [TestCase(Faction.Atlas, 4, 84, false), TestCase(Faction.Atlas, 24, 84, false)]
        [TestCase(Faction.Atlas, 24, 84, true), TestCase(Faction.Atlas, 12, 48, false)]
        [TestCase(Faction.Lattice, 4, 168, false), TestCase(Faction.Lattice, 48, 168, false)]
        [TestCase(Faction.Lattice, 48, 168, true), TestCase(Faction.Lattice, 24, 84, false)]
        public void UnlockOnlyMissingSupportAndActuallyFieldIt(Faction faction, int extraction, int generation, bool unlocked)
        {
            bool atlas = faction == Faction.Atlas;
            using var w = Base(faction, extraction, generation);
            if (unlocked)
            {
                if (atlas) w.Manager.SetComponentData(w.Units[1], new UniversalFactoryState { BaseTier = TechTier.T2 });
                else w.Manager.SetComponentData(w.Units[1], new WarGateState { Tier = TechTier.T2 });
            }
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(210));
            Assert.That(w.Economy[0].EnergyStored, Is.EqualTo(720));
            bool invest = !unlocked && extraction > 4;
            uint initial = w.State.NextSimId;
            int ticks = atlas ? 180 : 90;
            Identify(w);
            w.StepAiFull();
            w.StepFull(ticks - 1);
            var first = w.Orders.AsNativeArray().ToArray().Single(o => o.ProducerId == 2);
            Assert.That(first.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(first.UpgradeTier, Is.EqualTo(invest ? TechTier.T2 : (TechTier)0));
            if (invest)
            {
                Assert.That(w.State.NextSimId, Is.EqualTo(initial));
                Assert.That(first.InvestedMass, Is.EqualTo(140).Within(.01));
                Assert.That(first.InvestedEnergy, Is.EqualTo(480).Within(.01));
                Assert.That(w.Economy[0].MassStored, Is.EqualTo(70 + extraction * ticks / 30f).Within(.01));
                Assert.That(w.Economy[0].EnergyStored, Is.EqualTo(240 + generation * ticks / 30f).Within(.01));
                Identify(w);
                w.StepAiFull();
                w.StepFull(ticks - 1);
            }
            var product = w.Orders.AsNativeArray().ToArray().Single(o => o.ProducerId == 2 && o.Kind == WorkKind.Production);
            Assert.That(product.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(product.InvestedMass, Is.EqualTo(extraction > 4 ? 140 : 35).Within(.01));
            Assert.That(product.InvestedEnergy, Is.EqualTo(extraction > 4 ? 480 : 120).Within(.01));
            Assert.That(w.State.NextSimId, Is.EqualTo(initial + 1));
            var id = w.Manager.GetComponentData<UnitIdentity>(w.Find(initial + 1));
            Assert.That(id.Tier, Is.EqualTo(extraction > 4 ? TechTier.T2 : TechTier.T1));
            if (extraction > 4)
                Assert.That(id.Role, Is.EqualTo(TacticalRole.HeavyBreacher).Or.EqualTo(TacticalRole.IndirectArtillery));
        }
    }
}

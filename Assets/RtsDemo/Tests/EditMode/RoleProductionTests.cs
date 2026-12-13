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
    public class RoleProductionTests
    {
        static CombatTestWorld Atlas(float mass, params ushort[] reinforcements)
        {
            var roster = new ushort[] { 101, 106, 108, 108, 109, 109, 109, 109 };
            var seat = CombatTestWorld.Funded(0, 4, 4, roster.Concat(reinforcements).ToArray());
            seat.StartingMass = mass;
            var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4, 101, 105) }, 32, 10);
            w.EnableAi(42, 0);
            return w;
        }

        static void Observe(CombatTestWorld w, IntelMask mask)
        {
            w.Manager.SetComponentData(w.Units.Last(), new TeamIntel
            {
                Team0 = new IntelEcho { Mask = mask, Position = w.Pose(w.Units.Length - 1).Position }
            });
        }

        static TacticalRole[] Products(CombatTestWorld w, uint initial)
        {
            return Enumerable.Range(1, (int)(w.State.NextSimId - initial))
                .Select(i => w.Manager.GetComponentData<UnitIdentity>(w.Find(initial + (uint)i)).Role).ToArray();
        }

        [TestCase(Faction.Atlas, TechTier.T1, 35, TacticalRole.AAInterceptor)]
        [TestCase(Faction.Lattice, TechTier.T2, 140, TacticalRole.AAInterceptor)]
        [TestCase(Faction.Amalgam, TechTier.Experimental, 35, TacticalRole.AAInterceptor)]
        [TestCase(Faction.Lattice, TechTier.T1, 140, TacticalRole.DirectFrontline)]
        [TestCase(Faction.Lattice, TechTier.T2, 35, TacticalRole.DirectFrontline)]
        public void EachDoctrineFieldsTheCounterOrAnAffordableLocalAlternative(
            Faction faction, TechTier tier, int mass, TacticalRole expected)
        {
            var roster = faction switch
            {
                Faction.Atlas => new ushort[] { 101, 108, 106, 109, 109, 109, 109 },
                Faction.Lattice => new ushort[] { 201, 208, 206, 209, 209, 209, 209 },
                _ => new ushort[] { 301 }
            };
            var seat = CombatTestWorld.Funded(0, 4, 4, roster);
            seat.Faction = faction;
            seat.StartingMass = faction == Faction.Amalgam ? 0 : mass;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4, 101, 105) }, 32, 10);
            if (faction == Faction.Lattice)
                w.Manager.SetComponentData(w.Units[1], new WarGateState { Tier = tier });
            if (faction == Faction.Amalgam)
            {
                var mother = w.Manager.GetComponentData<MotherMassState>(w.Units[0]);
                mother.CurrentMass = 590; // Keep 520 for the current tier and 35 for a cyst.
                w.Manager.SetComponentData(w.Units[0], mother);
                w.Manager.SetComponentData(w.Units[0], new Health { Current = mother.CurrentMass });
            }
            w.EnableAi(42, 0);
            Observe(w, IntelMask.Optical);
            uint initial = w.State.NextSimId;
            w.StepAiFull();
            w.StepFull(190);
            Assert.That(Products(w, initial), Is.EqualTo(new[] { expected }));
            if (faction == Faction.Amalgam)
            {
                Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[0]).CurrentMass, Is.EqualTo(555));
                Assert.That(w.Economy[0].EnergySpent, Is.Zero);
            }
            else
            {
                var order = w.Orders.AsNativeArray().ToArray().Single(o => o.Kind == WorkKind.Production);
                Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(order.InvestedMass, Is.EqualTo(expected == TacticalRole.AAInterceptor ? mass : 35).Within(.001));
            }
        }

        [TestCase(Faction.Atlas), TestCase(Faction.Lattice)]
        public void UnarmedReconIsEligibleForAReconnaissanceRequest(Faction faction)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, faction == Faction.Atlas
                ? new ushort[] { 101, 108, 106, 109, 109, 109, 109 }
                : new ushort[] { 201, 208, 206, 209, 209, 209, 209 });
            seat.Faction = faction;
            seat.StartingMass = 35;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10,
                configure: def => { if (def.Role == TacticalRole.ReconSensor) def.Weapon = default; });
            w.EnableAi(42, 0);
            uint initial = w.State.NextSimId;
            w.StepAiFull();
            w.StepFull(120);
            Assert.That(Products(w, initial), Is.EqualTo(new[] { TacticalRole.ReconSensor }));
        }

        [TestCase(false, false), TestCase(true, false), TestCase(false, true), TestCase(true, true)]
        public void OnlyTheUncoveredLossGetsAnInterceptorAcrossTwoFactories(bool lost, bool formed)
        {
            using var w = Atlas(70, formed
                ? new ushort[] { 105, 111, 111, 111, 111, 112, 112, 112, 113, 113, 113 }
                : new ushort[] { 105 });
            if (lost) w.Kill(8);
            Observe(w, IntelMask.Optical);
            uint initial = w.State.NextSimId;
            w.StepAiFull();
            w.StepFull(100);
            var products = Products(w, initial);
            Assert.That(products, Has.Length.EqualTo(2));
            Assert.That(products.Count(role => role == TacticalRole.AAInterceptor), Is.EqualTo(lost ? 1 : 0));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(0).Within(.001));
        }

        public enum GateOrder { Active, Canceled, ProducerLost, Disconnected, InvalidExit }

        [TestCase(GateOrder.Active), TestCase(GateOrder.Canceled), TestCase(GateOrder.ProducerLost)]
        [TestCase(GateOrder.Disconnected), TestCase(GateOrder.InvalidExit)]
        public void OnlyADeliverableGateOrderCoversTheThreat(GateOrder state)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 201, 208, 208, 206, 209, 209, 209, 209);
            seat.Faction = Faction.Lattice;
            seat.StartingMass = seat.MassStorageCap = 420;
            seat.StartingEnergy = seat.EnergyStorageCap = 1440;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 44, 4, 101, 105) }, 48, 10);
            w.Place(w.Units[1], 22, 18);
            w.Place(w.Units[2], state == GateOrder.Disconnected ? 98 : 26, 18);
            for (int i = 1; i <= 2; i++)
                w.Manager.SetComponentData(w.Units[i], new WarGateState { Tier = TechTier.T2 });
            w.Orders.Add(new WorkOrder
            {
                Id = 9, SeatIndex = 0, ProducerId = 3, Kind = WorkKind.Production, UnitId = 205,
                Position = w.Pose(2).Position + new float2(0, state == GateOrder.InvalidExit ? 16 : 4),
                Status = state == GateOrder.Canceled ? WorkStatus.Canceled : WorkStatus.Active
            });
            StreamingEconomyTests.Assign(w, 2, 9);
            if (state == GateOrder.ProducerLost) w.Kill(2);
            w.EnableAi(42, 0);
            Observe(w, IntelMask.Optical);
            uint initial = w.State.NextSimId;
            w.StepAiFull();
            w.StepFull(250);
            var orders = w.Orders.AsNativeArray().ToArray();
            var completed = orders.Where(o => o.UnitId == 205 && o.Status == WorkStatus.Complete).ToArray();
            Assert.That(completed, Has.Length.EqualTo(1));
            var counter = completed.Single();
            Assert.That(counter.ProducerId, Is.EqualTo(state == GateOrder.Active ? 3 : 2));
            Assert.That(Products(w, initial).Count(r => r == TacticalRole.AAInterceptor), Is.EqualTo(1));
        }

        [TestCase(Faction.Atlas), TestCase(Faction.Lattice)]
        public void TwoPaidProductsChooseSeparateExitsWithoutAnotherPayment(Faction faction)
        {
            bool atlas = faction == Faction.Atlas;
            var seat = CombatTestWorld.Funded(0, 4, 4, atlas
                ? new ushort[] { 101, 108, 108, 106, 106, 109 }
                : new ushort[] { 201, 208, 208, 206, 206, 209 });
            seat.Faction = faction;
            seat.StartingMass = 0;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4) }, 32, 10);
            w.Place(w.Units[0], 14, 18);
            w.Place(w.Units[5], 14, 22);
            for (int i = 1; i <= 2; i++)
            {
                int x = 10 + 8 * i;
                w.Place(w.Units[i], x, 18);
                w.Place(w.Units[i + 2], x, 14);
                w.Orders.Add(new WorkOrder
                {
                    Id = (uint)i, SeatIndex = 0, ProducerId = (uint)i + 1, Kind = WorkKind.Production,
                    UnitId = atlas ? (ushort)111 : (ushort)214, Position = new float2(x, 14),
                    Progress = 1, InvestedMass = 35, InvestedEnergy = 120
                });
                StreamingEconomyTests.Assign(w, i, (uint)i);
            }
            w.EnableAi(42, 0);
            uint initial = w.State.NextSimId;
            w.StepFull(15);
            Assert.That(w.State.NextSimId, Is.EqualTo(initial));
            w.StepAiFull();
            var completed = w.Orders.AsNativeArray().ToArray().Where(o => o.Status == WorkStatus.Complete).ToArray();
            Assert.That(completed, Has.Length.EqualTo(2));
            Assert.That(completed[0].Position, Is.Not.EqualTo(completed[1].Position));
            Assert.That(Products(w, initial), Is.EqualTo(new[] { TacticalRole.DirectFrontline, TacticalRole.DirectFrontline }));
            Assert.That(w.Economy[0].MassSpent, Is.Zero);
            Assert.That(w.Economy[0].EnergySpent, Is.Zero);
            Assert.That(w.Economy[0].TotalMassRetoolLoss, Is.Zero);
            Assert.That(w.Economy[0].TotalEnergyRetoolLoss, Is.Zero);
        }

        [TestCase(Faction.Atlas), TestCase(Faction.Lattice)]
        public void PaidWorkWaitingOnAnUnseenObstacleCanUseItsOwnCompletionFeedback(Faction faction)
        {
            bool atlas = faction == Faction.Atlas;
            var seat = CombatTestWorld.Funded(0, 4, 4, atlas
                ? new ushort[] { 101, 108, 106, 109 }
                : new ushort[] { 201, 208, 206, 209 });
            seat.Faction = faction;
            seat.StartingMass = 0;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4, 101, 109) },
                32, 10, configure: def => def.Combat.OpticalRange = 0);
            w.EnableAi(42, 0);
            w.Place(w.Units[1], 22, 18);
            w.Place(w.Units.Last(), 22, 14);
            w.Orders.Add(new WorkOrder
            {
                Id = 7, SeatIndex = 0, ProducerId = 2, Kind = WorkKind.Production,
                UnitId = atlas ? (ushort)111 : (ushort)214, Position = new float2(22, 14),
                Progress = 1, InvestedMass = 35, InvestedEnergy = 120
            });
            StreamingEconomyTests.Assign(w, 1, 7);
            uint initial = w.State.NextSimId;
            w.StepFull(15);
            Assert.That(w.State.NextSimId, Is.EqualTo(initial));
            Assert.That(w.Manager.GetComponentData<TeamIntel>(w.Units.Last()).Team0.Mask & IntelMask.Optical,
                Is.EqualTo((IntelMask)0));
            w.StepAiFull();
            Assert.That(Products(w, initial), Is.EqualTo(new[] { TacticalRole.DirectFrontline }));
            Assert.That(w.Economy[0].MassSpent, Is.Zero);
            Assert.That(w.Economy[0].EnergySpent, Is.Zero);
        }

        [TestCase((IntelMask)0, TacticalRole.ReconSensor)]
        [TestCase(IntelMask.Radar, TacticalRole.DirectFrontline)]
        [TestCase(IntelMask.Optical, TacticalRole.AAInterceptor)]
        public void ALocalEchoChangesPreparednessButOnlyIdentificationRevealsAir(
            IntelMask mask, TacticalRole expected)
        {
            using var w = Atlas(35, 110);
            uint initial = w.State.NextSimId;
            w.Manager.SetComponentData(w.Units.Last(), new TeamIntel
            {
                Team0 = new IntelEcho { Mask = mask, Position = w.Pose(0).Position + new float2(16, 0) }
            });
            w.StepAiFull();
            w.StepFull(100);
            Assert.That(Products(w, initial), Is.EqualTo(new[] { expected }));
            Assert.That(w.Orders.AsNativeArray().ToArray().Single(o => o.Kind == WorkKind.Production).Status,
                Is.EqualTo(WorkStatus.Complete));
        }

        [TestCase((IntelMask)0, TacticalRole.ReconSensor)]
        [TestCase(IntelMask.Radar, TacticalRole.ReconSensor)]
        [TestCase(IntelMask.Sonar, TacticalRole.AntiSub)]
        public void DifferentUnidentifiedRostersProduceTheSameOrderAndCompletion(IntelMask mask, TacticalRole expected)
        {
            var baseline = Run(false);
            var variant = Run(true);
            Assert.That(variant, Is.EqualTo(baseline));

            (ushort, float2, float, float) Run(bool extra)
            {
                var own = CombatTestWorld.Funded(0, 4, 4, 101, 108, 106, 109, 109, 109, 109);
                own.StartingMass = 140;
                var enemy = CombatTestWorld.Funded(4, 28, 4, extra
                    ? new ushort[] { 101, 105, 112, 102, 120 } : new ushort[] { 101, 111, 104 });
                using var w = new CombatTestWorld(new[] { own, enemy }, 32, 12,
                    terrain: (x, y) => new MapCell(y >= 6 ? ElevationTier.Seabed : ElevationTier.Plains));
                w.EnableAi(42, 0);
                w.Manager.SetComponentData(w.Units[1], new UniversalFactoryState { BaseTier = TechTier.T2 });
                bool sonar = mask == IntelMask.Sonar;
                var contact = sonar ? w.Units.Last() : w.Units[8];
                w.Manager.SetComponentData(contact, new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = mask, Position = new float2(114, sonar ? 30 : 18) }
                });
                uint initial = w.State.NextSimId;
                w.StepAiFull();
                w.StepFull(200);
                var order = w.Orders.AsNativeArray().ToArray().Single(o => o.Kind == WorkKind.Production);
                Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(Products(w, initial), Is.EqualTo(new[] { expected }));
                return (order.UnitId, order.Position, order.InvestedMass, order.InvestedEnergy);
            }
        }

        [TestCase(false, TacticalRole.ReconSensor, 0)]
        [TestCase(true, TacticalRole.AAInterceptor, 1)]
        public void OnlyAConfirmedThreatInterruptsAnEarlyOrder(bool sustained, TacticalRole expected, int swaps)
        {
            using var w = Atlas(50);
            uint initial = w.State.NextSimId;
            for (int decision = 0; decision < 7; decision++)
            {
                // See the same aircraft on alternate samples, or twice in a row.
                bool visible = decision % 2 == 1 || sustained && decision == 2;
                Observe(w, visible ? IntelMask.Optical : 0);
                w.StepAiFull();
                w.StepFull(14);
            }
            var orders = w.Orders.AsNativeArray().ToArray();
            Assert.That(Products(w, initial), Is.EqualTo(new[] { expected }));
            Assert.That(orders.Count(o => o.Status == WorkStatus.Canceled), Is.EqualTo(swaps));
            Assert.That(orders.Single(o => o.Status == WorkStatus.Complete).InvestedMass, Is.EqualTo(35).Within(.001));
            Assert.That(w.Economy[0].MassStored, Is.EqualTo(15).Within(.001));
            Assert.That(w.Economy[0].TotalMassRetoolLoss, Is.Zero.Within(.001));
            Assert.That(w.Economy[0].TotalEnergyRetoolLoss, Is.Zero.Within(.001));
        }
    }
}

using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class LatticeNetworkEconomyTests
    {
        private static CombatTestWorld World(ushort[] roster, Func<int,int,MapCell> terrain = null,
            bool reverse = false, bool teams = false, Action<UnitDefinitionAsset> configure = null, int2[] deposits = null)
        {
            var home = CombatTestWorld.Seat(0,2,3,201,troops:0);
            home.Loadout = home.Loadout.Concat(roster.Select(id => new StartingUnit { UnitId = id, Count = 1 })).ToArray();
            home.StartingEnergy = home.StartingMass = home.EnergyStorageCap = home.MassStorageCap = 100000;
            var enemy = CombatTestWorld.Seat(4,36,3,troops:0);
            var seats = teams ? new[] { home, CombatTestWorld.Seat(1,30,3,201,troops:0),enemy,
                CombatTestWorld.Seat(5,38,6,troops:0) } : new[] { home,enemy };
            return new CombatTestWorld(seats,40,12,terrain, a =>
            {
                a.Weapon = default;
                a.Combat.MoveSpeed = 0;
                configure?.Invoke(a);
            }, reverseAllocation:reverse,deposits:deposits);
        }

        private static void Line(CombatTestWorld f, params float[] coordinates)
        {
            for (int i = 0; i < coordinates.Length; i++) f.Place(f.Units[i],coordinates[i],14);
        }

        private static T Read<T>(CombatTestWorld f,int index) where T : unmanaged,IComponentData =>
            f.Manager.GetComponentData<T>(f.Units[index]);
        private static uint Id(CombatTestWorld f,int index) => Read<SimId>(f,index).Value;
        private static int Hops(CombatTestWorld f,int index) => Read<LatticeConnection>(f,index).Hops;
        private static void Produce(CombatTestWorld f,int gate,uint order,ushort unit)
        {
            f.Orders.Add(new WorkOrder { Id = order, Kind = WorkKind.Production, ProducerId = Id(f,gate),
                UnitId = unit, Position = f.Pose(gate).Position + new float2(0,4) });
        }
        private static void Near(float actual,float expected) =>
            Assert.That(actual,Is.EqualTo(expected).Within(.0001f));

        [TestCase(false)] [TestCase(true)]
        public void NearestRootAndParentTiesUseStableIds(bool reverse)
        {
            using var f = World(new ushort[] {211,213,213,208},reverse:reverse);
            Line(f,10,10,20,20,30);
            f.Place(f.Units[1],10,16);
            f.Place(f.Units[3],20,16);
            f.StepFull();
            var gate = Read<LatticeConnection>(f,4);
            Assert.That(gate.Hops,Is.EqualTo(1));
            Assert.That(gate.RootId,Is.EqualTo(Id(f,0)));
            Assert.That(gate.ParentId,Is.EqualTo(Id(f,2)));
        }

        [TestCase(ElevationTier.Seabed,true)] [TestCase(ElevationTier.Plateau,false)]
        public void LinkRangeAndTerrain(ElevationTier obstruction,bool clear)
        {
            using var f = World(new ushort[] {213},(x,z) => new MapCell(x == 3 ? obstruction : ElevationTier.Plains));
            Line(f,10,22);
            f.StepFull();
            Assert.That(Hops(f,1),Is.EqualTo(clear ? 1 : -1));
            f.Place(f.Units[1],22.01f,14);
            f.StepFull();
            Assert.That(Hops(f,1),Is.EqualTo(-1));
        }

        [Test]
        public void CornerTouchingCliffBlocksDiagonalLink()
        {
            using var f = World(new ushort[] {208},(x,z) => new MapCell(x == 3 && z == 2 ? ElevationTier.Plateau : ElevationTier.Plains));
            f.Place(f.Units[0],10,10);
            f.Place(f.Units[1],18,18);
            f.StepFull();
            Assert.That(Hops(f,1),Is.EqualTo(-1));
        }

        [Test]
        public void FacilityCannotBridgeAndAlliedPrimeCannotPowerGate()
        {
            using var f = World(new ushort[] {209,208},teams:true);
            Line(f,10,22,34,36);
            f.StepFull();
            Assert.That(Hops(f,1),Is.Zero);
            Assert.That(Hops(f,2),Is.EqualTo(-1));
        }

        [Test]
        public void ConstructionNeedsAnchorAtAdmissionDuringWorkAndAtCompletion()
        {
            using var f = World(new ushort[] {213,206});
            Line(f,10,22,34);
            f.Manager.SetComponentData(f.Units[2],new WorkAssignment { OrderId = 1 });
            f.Orders.Add(new WorkOrder { Id = 1,Kind = WorkKind.Construction,UnitId = 209,Position = new float2(32,16) });
            f.Orders.Add(new WorkOrder { Id = 2,Kind = WorkKind.Construction,UnitId = 209,Position = new float2(60,18) });
            f.StepFull();
            Assert.That(f.Orders[1].Status,Is.EqualTo(WorkStatus.Canceled));
            var accepted = f.Orders[0];
            Assert.That(accepted.Progress,Is.Positive);
            f.Place(f.Units[1],80,14);
            f.StepFull();
            Assert.That(f.Orders[0].Progress,Is.EqualTo(accepted.Progress));
            Assert.That(f.Orders[0].InvestedMass,Is.EqualTo(accepted.InvestedMass));
            accepted.Progress = 1;
            var orders = f.Orders;
            orders[0] = accepted;
            uint last = f.State.NextSimId;
            f.StepFull();
            Assert.That(f.State.NextSimId,Is.EqualTo(last));
            f.Place(f.Units[1],22,14);
            f.StepFull();
            Assert.That(f.Orders[0].Status,Is.EqualTo(WorkStatus.Complete));
            Assert.That(f.State.NextSimId,Is.EqualTo(last+1));
        }

        private static void Deploy(CombatTestWorld f,int index,byte seat = 0) =>
            f.Manager.GetBuffer<DeploySubCoreCommand>(f.Match).Add(new DeploySubCoreCommand { PodId = Id(f,index),SeatIndex = seat });

        [Test]
        public void PodDeploysRenumberedSubCoreAndRecordsItsDefinition()
        {
            using var f = World(new ushort[] {212}, configure: asset =>
            {
                if (asset.UnitId == 211) asset.UnitId = 811;
            });
            Line(f,10,66);
            f.Manager.AddBuffer<DoctrineOutcome>(f.Match);
            Deploy(f,1);
            f.StepFull();
            var identity = f.Manager.GetComponentData<UnitIdentity>(f.Find(f.State.NextSimId));
            Assert.That(identity.NodeKind,Is.EqualTo(LatticeNodeKind.SubCore));
            Assert.That(identity.UnitId,Is.EqualTo(811));
            var outcome = f.Manager.GetBuffer<DoctrineOutcome>(f.Match).AsNativeArray().ToArray()
                .Single(entry => entry.Kind == DoctrineOutcomeKind.Deployment);
            Assert.That(outcome.Product,Is.EqualTo(811));
        }

        [TestCase("remote")] [TestCase("occupied")] [TestCase("water")] [TestCase("foreign")] [TestCase("overlap")]
        public void DeploymentIsAtomicAndConsumesOnlySuccessfulPod(string scenario)
        {
            using var f = World(new ushort[] {212,212},(x,z) => new MapCell(scenario == "water" && x == 16 ?
                ElevationTier.Shallows : ElevationTier.Plains));
            Line(f,10,scenario == "occupied" ? 10 : 66,scenario == "overlap" ? 66 : 90);
            uint last = f.State.NextSimId;
            Deploy(f,1,(byte)(scenario == "foreign" ? 4 : 0));
            if (scenario == "remote") Deploy(f,1);
            if (scenario == "overlap") Deploy(f,2);
            f.StepFull();
            bool success = scenario == "remote";
            Assert.That(f.Manager.Exists(f.Units[1]),Is.EqualTo(!success));
            Assert.That(f.Manager.Exists(f.Units[2]),Is.True);
            Assert.That(f.State.NextSimId,Is.EqualTo(last+(success ? 1u : 0u)));
            if (!success) return;
            var root = f.Find(last+1);
            Assert.That(f.Manager.GetComponentData<UnitIdentity>(root).UnitId,Is.EqualTo(211));
            Assert.That(f.Manager.GetComponentData<LatticeConnection>(root).Hops,Is.Zero);
            Assert.That(f.Manager.GetBuffer<SeatState>(f.Match)[0].LiveCores,Is.EqualTo(1));
        }

        [TestCase(false)] [TestCase(true)]
        public void OnlyPrimeLossEliminatesItsSeatInTwoVersusTwo(bool prime)
        {
            using var f = World(new ushort[] {211,208,212},teams:true);
            f.Kill(prime ? 0 : 1);
            f.StepFull();
            var seat = f.Manager.GetBuffer<SeatState>(f.Match)[0];
            Assert.That(seat.LiveCores,Is.EqualTo(prime ? 0 : 1));
            for (int i = 0; i < 4; i++)
                Assert.That(f.Manager.HasComponent<Wreckage>(f.Units[i]),Is.EqualTo(prime || i == 1));
            Assert.That(Read<Health>(f,4).Current,Is.Positive);
            Assert.That(f.State.Finished,Is.False);
        }

        [Test]
        public void SharedPoolAndAssignedEngineerAreAttenuatedOnceAndBothOutputsPayFullCost()
        {
            using var f = World(new ushort[] {213,213,213,208,208,206});
            Line(f,10,22,34,46,22,58,60);
            f.Place(f.Units[4],22,18);
            Produce(f,4,1,214);
            Produce(f,5,2,214);
            f.StepFull();
            Assert.That(Hops(f,4),Is.EqualTo(1));
            Assert.That(Hops(f,5),Is.EqualTo(3));
            Near(f.Orders[0].Progress*180,3);
            Near(f.Orders[1].Progress*180,2);
            float before = f.Orders[1].Progress;
            f.Manager.SetComponentData(f.Units[6],new WorkAssignment { OrderId = 2 });
            f.StepFull();
            Near((f.Orders[1].Progress-before)*180,8f/3);
            f.StepFull(120);
            for (int i = 0; i < 2; i++)
            {
                Assert.That(f.Orders[i].Status,Is.EqualTo(WorkStatus.Complete));
                Near(f.Orders[i].InvestedMass,35);
                Near(f.Orders[i].InvestedEnergy,120);
            }
        }

        [TestCase(false)] [TestCase(true)]
        public void LossOfNearRootOrBridgeReallocatesOnlyFutureWork(bool cutBridge)
        {
            using var f = World(new ushort[] {213,213,213,208,211});
            Line(f,10,22,34,46,58,46);
            f.Place(f.Units[5],46,24);
            f.Manager.SetComponentData(f.Units[4],new WarGateState { Tier = TechTier.T2 });
            Produce(f,4,1,214);
            f.StepFull();
            Assert.That(Hops(f,4),Is.EqualTo(1));
            Near(f.Orders[0].Progress*180,6);
            var before = f.Orders[0];
            f.Kill(cutBridge ? 2 : 5);
            f.StepFull();
            float bp = cutBridge ? 4 : 8f/3;
            Assert.That(Hops(f,4),Is.EqualTo(cutBridge ? 1 : 3));
            Assert.That(Read<WarGateState>(f,4).ActiveOrderId,Is.EqualTo(1));
            Assert.That(Read<WarGateState>(f,4).Tier,Is.EqualTo(TechTier.T2));
            Near(f.Orders[0].Progress,before.Progress+bp/180);
            Near(f.Orders[0].InvestedEnergy,before.InvestedEnergy+120*bp/180);
            Near(f.Economy[0].EnergySpent,120*bp/180);
            Assert.That(f.Manager.GetBuffer<SeatState>(f.Match)[0].LiveCores,Is.EqualTo(1));
        }

        [Test]
        public void GateUpgradesUnlockProductionOnlyAtTheUpgradedGate()
        {
            using var f = World(new ushort[] {208,208});
            Line(f,10,18,6);
            uint order = 0;
            for (int rank = 1; rank <= 4; rank++)
            {
                var tier = (TechTier)rank;
                ushort unit = (ushort)(213 + rank);
                if (rank > 1)
                {
                    Produce(f,1,++order,unit);
                    f.StepFull();
                    Assert.That(f.Orders[(int)order-1].Status,Is.EqualTo(WorkStatus.Canceled));
                    f.Orders.Add(new WorkOrder { Id = ++order, Kind = WorkKind.GateUpgrade,
                        ProducerId = Id(f,1), UpgradeTier = tier });
                    Finish(f,(int)order-1);
                    Produce(f,2,++order,unit);
                    f.StepFull();
                    Assert.That(f.Orders[(int)order-1].Status,Is.EqualTo(WorkStatus.Canceled));
                }
                Assert.That(Read<WarGateState>(f,1).Tier,Is.EqualTo(tier));
                Assert.That(Read<WarGateState>(f,2).Tier,Is.EqualTo(TechTier.T1));
                uint next = f.State.NextSimId+1;
                Produce(f,1,++order,unit);
                Finish(f,(int)order-1);
                var produced = f.Find(next);
                Assert.That(f.Manager.GetComponentData<UnitIdentity>(produced).UnitId,Is.EqualTo(unit));
                f.Place(produced,6+5*rank,24);
            }
        }

        private static void Finish(CombatTestWorld f,int index)
        {
            for (int i = 0; i < 1000 && f.Orders[index].Status == WorkStatus.Active; i++)
                f.StepFull();
            Assert.That(f.Orders[index].Status,Is.EqualTo(WorkStatus.Complete));
        }

        [Test]
        public void SeveredRelayCannotShootAndItsShieldCannotIntercept()
        {
            using var f = World(new ushort[] {213,210},configure:a =>
            {
                if (a.UnitId != 213 && a.UnitId != 101) return;
                a.Combat.OpticalRange = 80;
                a.Weapon.Mode = WeaponMode.Beam;
                a.Weapon.TargetDomains = (CombatDomainMask)(1 << (int)CombatDomain.Land);
                a.Weapon.Range = 30;
                a.Weapon.TurnRate = 1000;
                a.Weapon.ReloadTicks = 1;
                a.Weapon.MuzzleHeight = 1;
                a.Weapon.Damage = 1;
                a.Weapon.EnergyPerShot = 1;
            });
            Line(f,10,22,20,38);
            var economies = f.Economy;
            var enemy = economies[1];
            enemy.UsesEnergy = true;
            enemy.BaseEnergyCap = enemy.EnergyStorageCap = enemy.EnergyStored = 1000;
            economies[1] = enemy;
            f.StepFull();
            uint relay = Id(f,1);
            bool RelayFired()
            {
                foreach (var shot in f.Manager.GetBuffer<LaserLance>(f.Match))
                    if (shot.Tick == f.State.Tick && shot.SourceId == relay) return true;
                return false;
            }
            Assert.That(RelayFired(),Is.True);
            Assert.That(f.Economy[0].ShieldDamageIntercepted,Is.Positive);
            f.Place(f.Units[0],92,14);
            float health = Read<Health>(f,1).Current;
            double intercepted = f.Economy[0].ShieldDamageIntercepted;
            f.StepFull();
            Assert.That(RelayFired(),Is.False);
            Assert.That(Read<Health>(f,1).Current,Is.LessThan(health));
            Assert.That(f.Economy[0].ShieldDamageIntercepted,Is.EqualTo(intercepted));
            f.Place(f.Units[0],10,14);
            f.StepFull();
            Assert.That(RelayFired(),Is.True);
        }

        [Test]
        public void IsolatedFacilitiesPreserveStocksAndOrdersUntilTheirPathReturns()
        {
            using var f = World(new ushort[] {213,207,209,210,208},deposits:new[] {new int2(8,3)});
            Line(f,10,22,34,30,32,34);
            Produce(f,5,1,214);
            f.StepFull();
            var partial = f.Orders[0];
            Assert.That(partial.Progress,Is.Positive);
            Assert.That(f.Economy[0].MassGeneration,Is.Positive);
            Assert.That(f.Economy[0].EnergyGeneration,Is.Positive);
            var stock = f.Economy[0];
            var shield = Read<EnergyShield>(f,4);
            shield.Current *= .5f;
            f.Manager.SetComponentData(f.Units[4],shield);
            f.Place(f.Units[0],94,14);
            f.StepFull(4);
            for (int i = 1; i <= 5; i++) Assert.That(Hops(f,i),Is.EqualTo(-1));
            var idle = f.Economy[0];
            Near(idle.MassGeneration,0);
            Near(idle.EnergyGeneration,0);
            Near(idle.MassSpent,0);
            Near(idle.EnergySpent,0);
            Near(idle.MassStored,stock.MassStored);
            Near(idle.EnergyStored,stock.EnergyStored);
            Near(f.Orders[0].Progress,partial.Progress);
            Near(f.Orders[0].InvestedMass,partial.InvestedMass);
            Near(f.Orders[0].InvestedEnergy,partial.InvestedEnergy);
            Assert.That(Read<EnergyShield>(f,4).Mode,Is.EqualTo(ShieldMode.Offline));
            Near(Read<EnergyShield>(f,4).PoweredSeconds,0);
            Near(Read<EnergyShield>(f,4).Current,shield.Current);
            partial.Progress = 1;
            partial.InvestedMass = 35;
            partial.InvestedEnergy = 120;
            var orders = f.Orders;
            orders[0] = partial;
            uint last = f.State.NextSimId;
            f.StepFull();
            Assert.That(f.State.NextSimId,Is.EqualTo(last));
            f.Place(f.Units[0],10,14);
            f.StepFull();
            Assert.That(f.Orders[0].Status,Is.EqualTo(WorkStatus.Complete));
            Assert.That(f.State.NextSimId,Is.EqualTo(last+1));
            Assert.That(f.Economy[0].MassGeneration,Is.Positive);
            Assert.That(f.Economy[0].EnergyGeneration,Is.Positive);
            Assert.That(Read<EnergyShield>(f,4).Current,Is.GreaterThan(shield.Current));
        }
    }
}

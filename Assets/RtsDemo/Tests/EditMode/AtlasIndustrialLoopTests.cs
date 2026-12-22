using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasIndustrialLoopTests
    {
        sealed class Probe : IFactionDoctrine
        {
            readonly AtlasFactionDoctrine doctrine = new();
            public Faction Faction => Faction.Atlas;
            public uint Reserved;
            public int VisibleWrecks;

            public void Apply(in StrategicPlan plan, DoctrineContext c)
            {
                doctrine.Apply(plan, c);
                Reserved = c.Observation.Influence.PendingFactoryUpgrade;
                VisibleWrecks = c.Wrecks.Count;
            }
        }

        static CombatTestWorld Base(float rate, bool giant = false)
        {
            var seat = CombatTestWorld.Funded(0, 4, 6, 175, 106, 106, 106, 106, 107, 107, 109, 108, 108, 108, 169);
            seat.StartingMass = 80;
            var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 6, 175) },
                40, 16, deposits: new[] { new int2(8, 2), new int2(8, 10) },
                configure: unit =>
                {
                    if (unit.UnitId == 107) unit.Economy.ExtractionRate = rate;
                    if (unit.UnitId == 109) unit.Economy.EnergyGeneration = 600;
                });
            w.Place(w.Units[1], 94, 20);
            w.Place(w.Units[2], 94, 32);
            w.Place(w.Units[3], 50, 8);
            w.Place(w.Units[4], 50, 20);
            w.Place(w.Units[5], 34, 10);
            w.Place(w.Units[6], 34, 42);
            w.Place(w.Units[7], 18, 46);
            w.Place(w.Units[8], 50, 14);
            w.Place(w.Units[9], 50, 42);
            w.Place(w.Units[10], 70, 42);
            w.Place(w.Units[11], 88, 26);
            uint seed = Enumerable.Range(1, 200).Select(x => (uint)x).First(x =>
            {
                var profile = AtlasSeatProfile.Resolve(x, 0);
                return !profile.ProactiveBaseDefense && profile.TechHoldSeconds < 4;
            });
            w.EnableAi(seed, 0);
            if (giant)
            {
                w.Orders.Add(new WorkOrder { Id = 1, ProducerId = 12, Kind = WorkKind.Construction,
                    UnitId = 122, Position = new float2(94, 26) });
                w.Manager.SetComponentData(w.Units[11], new WorkAssignment { OrderId = 1 });
            }
            return w;
        }

        static WorkOrder[] Orders(CombatTestWorld w) => w.Orders.AsNativeArray().ToArray();

        [Test]
        public void StickyFactoryUpgradeThrottlesExtraFactoriesAndCompletesTier2()
        {
            using var w = Base(14);
            var probe = new Probe();
            w.Ai.Registry.Register(probe);
            // 两辆轻型坦克需要十秒，第三座母厂的侦察车五秒后先出厂。
            for (int i = 8; i <= 10; i++)
                w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = (uint)i + 1, NewOrderId = (uint)i - 7,
                    TargetUnitId = (ushort)(i == 10 ? 113 : 111), TargetModule = FactoryModuleKind.Land,
                    ExitPosition = w.Pose(i).Position + new float2(8, 0)
                });
            w.StepEconomy(15);
            Assert.That(w.Economy[0].MassDemand, Is.GreaterThan(w.Economy[0].MassGeneration));
            for (int round = 0; round < 9; round++)
            {
                w.StepAiFull();
                w.StepEconomy(14);
            }
            Assert.That(probe.Reserved, Is.EqualTo(9));
            w.StepAiFull();
            Assert.That(probe.Reserved, Is.EqualTo(9));
            Assert.That(Orders(w).Single(o => o.Id == 3).Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(Orders(w).Count(o => o.Kind == WorkKind.Production), Is.EqualTo(3));
            w.StepEconomy(149);
            w.StepAiFull();
            var upgrade = Orders(w).Single(o => o.Kind == WorkKind.FactoryUpgrade);
            Assert.That(upgrade.ProducerId, Is.EqualTo(9));
            Assert.That(upgrade.InvestedMass, Is.Positive);
            w.StepEconomy(40 * MatchState.TickRate);
            Assert.That(Orders(w).Single(o => o.Id == upgrade.Id).Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Manager.GetComponentData<UniversalFactoryState>(w.Units[8]).BaseTier, Is.EqualTo(TechTier.T2));
        }

        [Test]
        public void MultipleEngineersAssistFactoryUpgradeAndColossusSite()
        {
            using var w = Base(50, giant: true);
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
                { FactorySimId = 9, NewOrderId = 2, UpgradeBaseTier = TechTier.T2 });
            w.StepEconomy(15);
            var before = Orders(w);
            Assert.That(before.Single(o => o.Id == 1).SiteId, Is.Positive);
            w.StepAiFull();
            for (int i = 1; i <= 4; i++)
                Assert.That(w.Manager.GetComponentData<WorkAssignment>(w.Units[i]).OrderId, Is.EqualTo(i <= 2 ? 1 : 2));
            foreach (var order in before)
            {
                var current = Orders(w).Single(o => o.Id == order.Id);
                double speed = (current.CompletedWork - order.CompletedWork) * MatchState.TickRate;
                Assert.That(speed, Is.EqualTo(order.Id == 1 ? 12 : 4).Within(.001));
            }
        }

        [Test]
        public void IdleEngineerReclaimsVisibleWreckAndIgnoresHiddenOrGuardedWreck()
        {
            var seat = CombatTestWorld.Funded(0, 4, 6, 175, 106);
            seat.StartingMass = 0;
            using var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 6, 175) }, 40, 16);
            var wreck = w.Manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(Wreckage));
            w.Manager.SetComponentData(wreck, new SimId { Value = 500 });
            w.Manager.SetComponentData(wreck, new Wreckage { MassValue = 30 });
            w.Place(w.Units[1], 62, 26);
            w.Place(wreck, 94, 26);
            w.EnableAi(73, 0);
            var probe = new Probe();
            w.Ai.Registry.Register(probe);
            w.StepEconomy(15);
            uint Assigned() => w.Manager.GetComponentData<WorkAssignment>(w.Units[1]).WreckId;
            w.Ai.Update();
            Assert.That(probe.VisibleWrecks, Is.Zero);
            Assert.That(Assigned(), Is.Zero);
            w.Place(wreck, 66, 26);
            w.Manager.SetComponentData(w.Units[2], new TeamIntel
                { Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(70, 26) } });
            w.Ai.Update();
            Assert.That(probe.VisibleWrecks, Is.EqualTo(1));
            Assert.That(Assigned(), Is.Zero);
            w.Manager.SetComponentData(w.Units[2], default(TeamIntel));
            w.Ai.Update();
            Assert.That(Assigned(), Is.EqualTo(500));
            w.StepEconomy(15);
            w.Ai.Update();
            Assert.That(Assigned(), Is.EqualTo(500));
            Assert.That(w.Economy[0].TotalMassReclaimed, Is.Positive);
        }

        [Test]
        public void ColossusConstructionThrottlesLowTierProductionWhenMassIsTight()
        {
            using var w = Base(10, giant: true);
            w.StepEconomy(15);
            Assert.That(w.Economy[0].MassStored, Is.LessThan(80));
            for (int round = 0; round < 3; round++)
            {
                float paid = w.Orders[0].InvestedMass;
                w.StepAiFull();
                w.StepEconomy(14);
                Assert.That(w.Orders[0].InvestedMass, Is.GreaterThan(paid));
                Assert.That(Orders(w).Any(o => o.Kind == WorkKind.Production), Is.False);
            }

            // 在制轻型坦克遇到物质停滞时暂停，恢复后沿用原订单。
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 10, NewOrderId = 2, TargetModule = FactoryModuleKind.Land,
                TargetUnitId = 111, ExitPosition = new float2(58, 42)
            });
            w.StepEconomy(15);
            w.Economy.ElementAt(0).MassStalled = true;
            w.StepAiFull();
            Assert.That(Orders(w).Single(o => o.Id == 2).Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(Orders(w).Single(o => o.Id == 1).Status, Is.EqualTo(WorkStatus.Active));
            w.StepEconomy(14);
            Assert.That(w.Economy[0].MassStalled, Is.False);
            w.StepAiFull();
            Assert.That(Orders(w).Single(o => o.Id == 2).Status, Is.EqualTo(WorkStatus.Active));
        }
    }
}

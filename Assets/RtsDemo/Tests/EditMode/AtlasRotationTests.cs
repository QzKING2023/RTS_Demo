using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;

namespace RtsDemo.Tests
{
    public class AtlasRotationTests
    {
        sealed class FactoryOnly : IFactionDoctrine
        {
            public Faction Faction => Faction.Atlas;
            public bool NeedEngineer;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                foreach (var unit in context.Allies)
                    if (unit.Definition.Identity.IsUniversalFactory)
                        AtlasRotation.TryProduce(context, unit, NeedEngineer);
            }
        }

        [Test]
        public void NavalOrderResumesAfterPowerLossAndDeliversOnceWhenTheExitClears()
        {
            var owner = CombatTestWorld.Funded(0, 2, 3, 175, 108, 119);
            owner.StartingEnergy = 60;
            using var world = new CombatTestWorld(new[] { owner, CombatTestWorld.Funded(4, 20, 3) }, 24, 10,
                (x, z) => new MapCell(x >= 6 && x <= 13 ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: unit =>
                {
                    if (unit.UnitId == 108) unit.Economy.BuildPower = 100;
                });
            var manager = world.Manager;
            manager.AddBuffer<ProductionDelivery>(world.Match);
            var factory = world.Units[1];
            world.Place(factory, 22, 14);
            world.Place(world.Units[2], 27, 14);
            var line = manager.GetComponentData<UniversalFactoryState>(factory);
            line.ActiveModule = FactoryModuleKind.Naval;
            manager.SetComponentData(factory, line);
            world.EnableAi(17, 0);
            var policy = new FactoryOnly();
            world.Ai.Registry.Register(policy);
            world.Ai.Update();
            world.StepEconomy(15);
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            var started = world.Orders[0];
            Assert.That(started.UnitId, Is.EqualTo(114));
            Assert.That(started.InvestedEnergy, Is.Positive);

            // 缺工程兵也不能覆盖已经扣过费的舰艇订单。
            policy.NeedEngineer = true;
            world.Economy.ElementAt(0).EnergyStored = 720;
            world.Ai.Update();
            Assert.That(manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
            world.StepEconomy(15);
            var paid = world.Orders[0];
            Assert.That(paid.Id, Is.EqualTo(started.Id));
            Assert.That(paid.ExitBlocked, Is.True);
            Assert.That(paid.InvestedMass, Is.EqualTo(180));
            Assert.That(paid.InvestedEnergy, Is.EqualTo(600));
            world.Ai.Update();
            Assert.That(manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
            world.StepEconomy(15);
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(world.Orders[0].PaidTick, Is.EqualTo(paid.PaidTick));
            Assert.That(world.Orders[0].DeliveredTick, Is.Zero);

            world.Place(world.Units[2], 46, 26);
            world.StepEconomy();
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            var deliveries = manager.GetBuffer<ProductionDelivery>(world.Match);
            Assert.That(deliveries.Length, Is.EqualTo(1));
            Assert.That(deliveries[0].OrderId, Is.EqualTo(started.Id));
            Assert.That(manager.GetComponentData<UnitIdentity>(deliveries[0].Unit).UnitId, Is.EqualTo(114));
            world.StepEconomy();
            Assert.That(manager.GetBuffer<ProductionDelivery>(world.Match).Length, Is.Zero);
            Assert.That(manager.GetBuffer<SeatLedger>(world.Match)[0].SeaSurface.Built, Is.EqualTo(1));
        }

        [Test]
        public void SeededLandPatternRepeatsAcrossRoundsAndRestarts()
        {
            ushort[][] patterns =
            {
                new ushort[] { 111, 113, 111, 124, 111, 123 },
                new ushort[] { 111, 123, 111, 113, 123, 124 },
                new ushort[] { 111, 111, 113, 111, 123, 124 },
                new ushort[] { 113, 111, 124, 111, 123, 111 }
            };
            byte first = AtlasSeatProfile.Resolve(17, 0).LandT1Pattern;
            uint other = 0;
            while (other < 200 && AtlasSeatProfile.Resolve(other, 0).LandT1Pattern == first) other++;
            Assert.That(other, Is.LessThan(200u));
            Check(17, 0);
            Check(other, 0);
            Check(17, 0);

            void Check(uint seed, byte seat)
            {
                var expected = patterns[AtlasSeatProfile.Resolve(seed, seat).LandT1Pattern];
                var owner = CombatTestWorld.Funded(seat, 2, 3, 175, 108);
                owner.StartingMass = owner.MassStorageCap = 2000;
                owner.StartingEnergy = owner.EnergyStorageCap = 8000;
                var opponent = CombatTestWorld.Funded((byte)(seat ^ 4), 29, 3);
                using var world = new CombatTestWorld(new[] { owner, opponent }, 32, 12, configure: unit =>
                {
                    if (unit.UnitId == 175)
                    {
                        unit.Economy.MassStorage = 2000;
                        unit.Economy.EnergyStorage = 8000;
                    }
                    if (unit.UnitId == 108) unit.Economy.BuildPower = 100;
                });
                // 出生单位按席位排序，母厂始终放在同一坐标。
                world.Place(world.Units[seat == 0 ? 1 : 2], 22, 22);
                world.EnableAi(seed, seat);
                world.Ai.Registry.Register(new FactoryOnly());
                for (int i = 0; i < 2 * expected.Length; i++)
                {
                    string label = $"种子 {seed}，席位 {seat}，第 {i + 1} 单";
                    world.Ai.Update();
                    var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
                    Assert.That(commands.Length, Is.EqualTo(1), label);
                    var command = commands[0];
                    Assert.That(command.TargetUnitId, Is.EqualTo(expected[i % expected.Length]), label);
                    world.StepEconomy(15);
                    var order = world.Orders[i];
                    Assert.That(order.Id, Is.EqualTo(command.NewOrderId), label);
                    Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete), label);
                    var unit = world.Find(order.DeliveredSimId);
                    Assert.That(world.Manager.GetComponentData<UnitIdentity>(unit).UnitId, Is.EqualTo(expected[i % expected.Length]), label);
                    // 将成品移走，避免出口拥堵影响下一单。
                    world.Place(unit, 40 + i * 5, 38);
                }
            }
        }

        [Test]
        public void AirAndNavalCyclesSkipHeavyTransportsAndCarriers()
        {
            Check(FactoryModuleKind.Air, TechTier.T3, 137, 138, 137, 140, 137);
            Check(FactoryModuleKind.Naval, TechTier.T2, 117, 104, 117, 117, 104);

            void Check(FactoryModuleKind module, TechTier tier, params ushort[] expected)
            {
                using var world = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 2, 3, 175, 108), CombatTestWorld.Funded(4, 20, 3)
                }, 24, 10, (x, z) => new MapCell(x >= 6 && x <= 13 ? ElevationTier.Seabed : ElevationTier.Plains));
                var factory = world.Units[1];
                world.Place(factory, 22, 14);
                var identity = world.Manager.GetComponentData<UnitIdentity>(factory);
                identity.Tier = tier;
                world.Manager.SetComponentData(factory, identity);
                world.Manager.SetComponentData(factory, new UniversalFactoryState { ActiveModule = module, BaseTier = tier });
                world.EnableAi(17, 0);
                world.Ai.Registry.Register(new FactoryOnly());
                foreach (var product in expected)
                {
                    world.Ai.Update();
                    var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
                    Assert.That(commands.Length, Is.EqualTo(1));
                    Assert.That(commands[0].TargetUnitId, Is.EqualTo(product));
                    // 只检查轮转发出的生产请求，不让成品占用出口。
                    commands.Clear();
                    world.Step(15);
                }
            }
        }

        [Test]
        public void EachFactoryRotatesIndependentlyAndUsesItsInstalledModule()
        {
            var owner = CombatTestWorld.Funded(0, 2, 3, 175, 108, 108);
            owner.StartingMass = owner.MassStorageCap = 2000;
            owner.StartingEnergy = owner.EnergyStorageCap = 8000;
            using var world = new CombatTestWorld(new[] { owner, CombatTestWorld.Funded(4, 29, 3) },
                32, 12, configure: unit =>
                {
                    if (unit.UnitId == 175)
                    {
                        unit.Economy.MassStorage = 2000;
                        unit.Economy.EnergyStorage = 8000;
                    }
                    if (unit.UnitId == 108) unit.Economy.BuildPower = 100;
                });
            world.Place(world.Units[1], 22, 22);
            world.Place(world.Units[2], 46, 22);
            var air = world.Manager.GetComponentData<UniversalFactoryState>(world.Units[2]);
            air.ActiveModule = FactoryModuleKind.Air;
            world.Manager.SetComponentData(world.Units[2], air);
            world.EnableAi(17, 0);
            world.Manager.AddComponentData(world.Match, new AtlasProfilePolicy { DefaultMode = AtlasProfileMode.Standard });
            world.Ai.Registry.Register(new FactoryOnly());

            foreach (var (landProduct, airProduct) in new[] { (111, 128), (113, 105), (111, 128), (124, 130) })
            {
                world.Ai.Update();
                var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
                Assert.That(commands.Length, Is.EqualTo(2));
                Assert.That(commands[0].TargetUnitId, Is.EqualTo(landProduct));
                Assert.That(commands[1].TargetUnitId, Is.EqualTo(airProduct));
                world.StepEconomy(15);
            }

            SetTier(1, TechTier.T2);
            SetTier(2, TechTier.T3);
            world.Ai.Update();
            var upgraded = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            Assert.That(upgraded.Length, Is.EqualTo(2));
            Assert.That(upgraded[0].TargetUnitId, Is.EqualTo(102));
            Assert.That(upgraded[1].TargetUnitId, Is.EqualTo(137));

            void SetTier(int index, TechTier tier)
            {
                var factory = world.Units[index];
                var identity = world.Manager.GetComponentData<UnitIdentity>(factory);
                identity.Tier = tier;
                world.Manager.SetComponentData(factory, identity);
                var state = world.Manager.GetComponentData<UniversalFactoryState>(factory);
                state.BaseTier = tier;
                world.Manager.SetComponentData(factory, state);
            }
        }
    }
}

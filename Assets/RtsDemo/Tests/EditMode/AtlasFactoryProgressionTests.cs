using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFactoryProgressionTests
    {
        static CombatTestWorld ConstructionWorld()
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 106), CombatTestWorld.Funded(4, 13, 3)
            });
            world.Place(world.Units[1], 18, 14);
            return world;
        }

        static void Build(CombatTestWorld world, uint id, FactoryModuleKind module, TechTier tier = 0)
        {
            world.Orders.Add(new WorkOrder
            {
                Id = id, Kind = WorkKind.Construction, UnitId = 108, Position = new float2(24, 14),
                InitialModule = module, UpgradeTier = tier
            });
            world.Manager.SetComponentData(world.Units[1], new WorkAssignment { OrderId = id });
        }

        static void Upgrade(CombatTestWorld world, uint factory, uint id, TechTier tier) =>
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factory, NewOrderId = id, UpgradeBaseTier = tier
            });

        static void Produce(CombatTestWorld world, uint factory, uint id, ushort product, float2 exit) =>
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = factory, NewOrderId = id, TargetUnitId = product, ExitPosition = exit
            });

        [Test]
        public void NewFactoriesRequireAValidModuleAndCannotSkipConstructionTiers()
        {
            using var world = ConstructionWorld();
            Build(world, 1, FactoryModuleKind.None);
            world.StepEconomy();
            Build(world, 2, (FactoryModuleKind)255);
            world.StepEconomy();
            Build(world, 3, FactoryModuleKind.Land, TechTier.T2);
            world.StepEconomy();
            Build(world, 4, FactoryModuleKind.Air, TechTier.T3);
            world.StepEconomy();
            foreach (var order in world.Orders)
            {
                Assert.That(order.Status, Is.EqualTo(WorkStatus.Canceled));
                Assert.That(order.SiteId, Is.Zero);
                Assert.That(order.InvestedMass, Is.Zero);
                Assert.That(order.InvestedEnergy, Is.Zero);
            }
            Assert.That(world.State.NextSimId, Is.EqualTo(3));
        }

        [Test]
        public void FirstPaymentLocksAnyInitialModuleAtTheSamePriceAndConstructionTime()
        {
            foreach (var module in new[] { FactoryModuleKind.Land, FactoryModuleKind.Air, FactoryModuleKind.Naval })
            {
                using var world = ConstructionWorld();
                var other = module == FactoryModuleKind.Land ? FactoryModuleKind.Air : FactoryModuleKind.Land;
                world.Place(world.Units[1], 14, 14);
                Build(world, 1, other);
                world.StepEconomy();
                Assert.That(world.Orders[0].SiteId, Is.Zero);

                // 到场前可调整方案。开工后，即使再改工单也不能改变已经付款的工地。
                world.Orders.ElementAt(0).InitialModule = module;
                world.Place(world.Units[1], 18, 14);
                world.StepEconomy();
                var site = world.Find(world.Orders[0].SiteId);
                Assert.That(site, Is.Not.EqualTo(Entity.Null));
                Assert.That(world.Manager.GetComponentData<AtlasBuilding>(site).InitialModule, Is.EqualTo(module));
                Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(7f / 30f).Within(.00001));
                world.Orders.ElementAt(0).InitialModule = other;
                world.StepEconomy(30 * MatchState.TickRate - 2);
                Assert.That(world.Manager.HasComponent<UniversalFactoryState>(site), Is.False);
                world.StepEconomy();

                var order = world.Orders[0];
                Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(order.InitialModule, Is.EqualTo(module));
                Assert.That(order.InvestedMass, Is.EqualTo(210));
                Assert.That(order.InvestedEnergy, Is.EqualTo(700));
                Assert.That(order.CompletedWork, Is.EqualTo(30));
                var factory = world.Manager.GetComponentData<UniversalFactoryState>(site);
                Assert.That(factory.ActiveModule, Is.EqualTo(module));
                Assert.That(factory.BaseTier, Is.EqualTo(TechTier.T1));
                Assert.That(factory.Retooling, Is.False);

                // 内陆也可以预装海军挂件，落成后立即生产两栖工程兵。
                world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = order.SiteId, TargetModule = module, TargetUnitId = 106, NewOrderId = 2,
                    ExitPosition = order.Position + new float2(6, 0)
                });
                world.StepEconomy();
                Assert.That(world.Orders[1].CompletedWork, Is.EqualTo(2d / 30).Within(.00001));
                Assert.That(world.Manager.GetComponentData<UniversalFactoryState>(site).ActiveModule, Is.EqualTo(module));
            }
        }

        [Test]
        public void OnlyTheUpgradedFactoryUnlocksProductsAtFortyAndOneHundredSeconds()
        {
            // 仅在受控场景增加库存与仓容，不改造价、生产速度、工程协助或邻接。
            var seat = CombatTestWorld.Funded(0, 2, 3, 175, 106, 108);
            seat.StartingMass = 8000;
            seat.StartingEnergy = 26000;
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 13, 3) },
                configure: unit =>
                {
                    if (unit.UnitId != 175) return;
                    unit.Economy.MassStorage = 8000;
                    unit.Economy.EnergyStorage = 26000;
                });
            world.Manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            world.Place(world.Units[1], 18, 14);
            world.Place(world.Units[2], 38, 14);
            Build(world, 1, FactoryModuleKind.Air);
            world.StepEconomy(30 * MatchState.TickRate);
            uint id = world.Orders[0].SiteId;
            var factory = world.Find(id);
            var exit = world.Orders[0].Position + new float2(6, 0);
            UniversalFactoryState State() => world.Manager.GetComponentData<UniversalFactoryState>(factory);

            Upgrade(world, id, 2, TechTier.T3);
            world.StepEconomy();
            Assert.That(world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match)[0].Rejection,
                Is.EqualTo(FactoryRetoolRejection.InvalidUpgrade));
            Assert.That(world.Orders.Length, Is.EqualTo(1));

            void Advance(uint orderId, TechTier from, TechTier to, int seconds, ushort product,
                int mass, int energy, int work, int remainingHealth)
            {
                int index = world.Orders.Length;
                Upgrade(world, id, orderId, to);
                double paidMass = 0, paidEnergy = 0;
                for (int i = 1; i < seconds * MatchState.TickRate; i++)
                {
                    world.StepEconomy();
                    paidMass += world.Economy[0].MassSpent;
                    paidEnergy += world.Economy[0].EnergySpent;
                }
                Assert.That(world.Orders[index].Status, Is.EqualTo(WorkStatus.Active));
                Assert.That(world.Orders[index].Progress, Is.LessThan(1));
                Assert.That(State().BaseTier, Is.EqualTo(from));
                Assert.That(world.Manager.GetComponentData<UnitIdentity>(factory).Tier, Is.EqualTo(from));

                // 完工前最后一刻受到的伤害也要带到新阶梯，且本步发出的生产请求仍不能抢占产线。
                world.Manager.SetComponentData(factory, new Health { Current = from == TechTier.T1 ? 400 : 600 });
                Produce(world, id, orderId + 1, product, exit);
                world.StepEconomy();
                paidMass += world.Economy[0].MassSpent;
                paidEnergy += world.Economy[0].EnergySpent;
                Assert.That(world.Orders.Length, Is.EqualTo(index + 1));
                var order = world.Orders[index];
                Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(order.InvestedMass, Is.EqualTo(mass));
                Assert.That(order.InvestedEnergy, Is.EqualTo(energy));
                Assert.That(order.CompletedWork, Is.EqualTo(work));
                Assert.That(paidMass, Is.EqualTo(mass).Within(.001));
                Assert.That(paidEnergy, Is.EqualTo(energy).Within(.001));
                Assert.That(State().BaseTier, Is.EqualTo(to));
                Assert.That(State().ActiveModule, Is.EqualTo(FactoryModuleKind.Air));
                Assert.That(State().ActiveOrderId, Is.Zero);
                Assert.That(world.Manager.GetComponentData<UnitIdentity>(factory).Tier, Is.EqualTo(to));
                Assert.That(world.Manager.GetComponentData<Health>(factory).Current, Is.EqualTo(remainingHealth).Within(.001));

                Produce(world, id, orderId + 2, product, exit);
                Produce(world, 3, orderId + 3, 102, new float2(44, 14));
                world.StepEconomy();
                Assert.That(world.Orders.Length, Is.EqualTo(index + 2));
                Assert.That(world.Orders[index + 1].UnitId, Is.EqualTo(product));
                Assert.That(world.Orders[index + 1].InvestedMass, Is.Positive);
                Assert.That(world.Manager.GetComponentData<UniversalFactoryState>(world.Units[2]).BaseTier,
                    Is.EqualTo(TechTier.T1));
                Assert.That(world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match)[1].Rejection,
                    Is.EqualTo(FactoryRetoolRejection.InvalidProduct));
            }

            Advance(3, TechTier.T1, TechTier.T2, 40, 131, 800, 2880, 80, 1200);
            var building = world.Manager.GetComponentData<AtlasBuilding>(factory);
            Assert.That(building.Mass, Is.EqualTo(1010));
            Assert.That(building.Energy, Is.EqualTo(3580));
            Assert.That(building.Work, Is.EqualTo(110));
            world.Orders.ElementAt(2).Status = WorkStatus.Canceled;
            Advance(7, TechTier.T2, TechTier.T3, 100, 137, 3600, 12000, 600, 1800);
            building = world.Manager.GetComponentData<AtlasBuilding>(factory);
            Assert.That(building.Mass, Is.EqualTo(4610));
            Assert.That(building.Energy, Is.EqualTo(15580));
            Assert.That(building.Work, Is.EqualTo(710));
        }

        [Test]
        public void PausedAndPowerStarvedUpgradesKeepTheirLineAndPaidWorkUntilDestruction()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108), CombatTestWorld.Funded(4, 13, 3)
            });
            world.Place(world.Units[1], 22, 14);
            world.Manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            Upgrade(world, 2, 1, TechTier.T2);
            world.StepEconomy(MatchState.TickRate);
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(20));
            Assert.That(world.Orders[0].InvestedEnergy, Is.EqualTo(72));
            world.Orders.ElementAt(0).Status = WorkStatus.Paused;
            Upgrade(world, 2, 2, TechTier.T2);
            Produce(world, 2, 3, 111, new float2(28, 14));
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetModule = FactoryModuleKind.Air
            });
            world.StepEconomy();
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            var receipts = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match);
            Assert.That(receipts.Length, Is.EqualTo(3));
            foreach (var receipt in receipts)
                Assert.That(receipt.Rejection, Is.EqualTo(FactoryRetoolRejection.LineOccupied));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);

            world.Orders.ElementAt(0).Status = WorkStatus.Active;
            world.Economy.ElementAt(0).EnergyStored = 0;
            world.StepEconomy(MatchState.TickRate);
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            Assert.That(world.Orders[0].CompletedWork, Is.EqualTo(2).Within(.00001));
            var factory = world.Manager.GetComponentData<UniversalFactoryState>(world.Units[1]);
            Assert.That(factory.ActiveOrderId, Is.EqualTo(1));
            Assert.That(factory.ActiveModule, Is.EqualTo(FactoryModuleKind.Land));
            Assert.That(factory.BaseTier, Is.EqualTo(TechTier.T1));
            world.Orders.ElementAt(0).ResumeRequested = true;
            world.StepEconomy();
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(20 + 2d / 3).Within(.00001));

            world.Kill(1);
            world.Step();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Manager.GetComponentData<Wreckage>(world.Units[1]).MassValue,
                Is.EqualTo(115 + 1d / 3).Within(.00001));
        }

        [Test]
        public void UpgradesCannotDisplacePaidProductionEvenWhenNoWorkIsAssigned()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108), CombatTestWorld.Funded(4, 13, 3)
            });
            world.Place(world.Units[1], 22, 14);
            world.Manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            world.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.Production, ProducerId = 2, UnitId = 111, Position = new float2(28, 14),
                Progress = .5f, CompletedWork = 10, InvestedMass = 60, InvestedEnergy = 200
            });
            void CheckOccupied(uint id)
            {
                Upgrade(world, 2, id, TechTier.T2);
                world.StepEconomy();
                Assert.That(world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match)[0].Rejection,
                    Is.EqualTo(FactoryRetoolRejection.LineOccupied));
                Assert.That(world.Orders.Length, Is.EqualTo(1));
                Assert.That(world.Economy[0].MassSpent, Is.Zero);
            }

            CheckOccupied(2);
            world.Orders.ElementAt(0).Status = WorkStatus.Paused;
            CheckOccupied(3);
            var ready = world.Orders[0];
            ready.Status = WorkStatus.Active;
            ready.Progress = 1;
            ready.CompletedWork = 20;
            ready.InvestedMass = 120;
            ready.InvestedEnergy = 400;
            ready.ExitBlocked = true;
            world.Orders.ElementAt(0) = ready;
            CheckOccupied(4);
        }
    }
}

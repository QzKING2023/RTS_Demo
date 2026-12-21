using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFactoryRetoolTests
    {
        sealed class UseOtherLine : IFactionDoctrine
        {
            public Faction Faction => Faction.Atlas;
            readonly ushort unitId;

            public UseOtherLine(ushort unitId = 111) => this.unitId = unitId;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                foreach (var actor in context.Allies)
                    if (actor.Id == 3 && context.Catalog.Value.TryGetById(unitId, out var product))
                        context.Commands.Retool(actor, product, new float2(40, 14));
            }
        }

        [Test]
        public void AiOrdersEngineersWithoutChangingTheProducingFactoryModule()
        {
            foreach (var module in new[] { FactoryModuleKind.Air, FactoryModuleKind.Naval })
            {
                using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108, 108),
                    CombatTestWorld.Funded(4, 13, 3) });
                world.Place(world.Units[1], 22, 14);
                world.Place(world.Units[2], 34, 14);
                world.EnableAi(1, 0);
                world.Ai.Registry.Register(new UseOtherLine(106));
                world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = 3, TargetModule = module
                });
                world.StepEconomy(90);
                world.Ai.Update();
                var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
                Assert.That(commands.Length, Is.EqualTo(1));
                Assert.That(commands[0].TargetModule, Is.EqualTo(module));
                world.StepEconomy();
                var factory = world.Manager.GetComponentData<UniversalFactoryState>(world.Units[2]);
                Assert.That(factory.ActiveModule, Is.EqualTo(module));
                Assert.That(factory.Retooling, Is.False);
                Assert.That(world.Orders[0].UnitId, Is.EqualTo(106));
                Assert.That(world.Orders[0].InvestedMass, Is.Positive);
            }
        }

        [Test]
        public void CommandsOnAnotherLineCannotReuseTheIdHeldByAPendingConversion()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 108, 108),
                CombatTestWorld.Funded(4, 13, 3) });
            world.Place(world.Units[1], 22, 14);
            world.Place(world.Units[2], 34, 14);
            world.EnableAi(1, 0);
            world.Ai.Registry.Register(new UseOtherLine());
            Produce(world, 1, 105);
            world.StepEconomy(15);
            Assert.That(world.Orders.Length, Is.Zero);

            // 指令已经从缓冲区取走，改装中的新订单还没有插入全局工单表。
            world.Ai.Update();
            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            Assert.That(commands.Length, Is.EqualTo(1));
            Assert.That(commands[0].NewOrderId, Is.EqualTo(2));
            world.StepEconomy(75);
            Assert.That(world.Orders.Length, Is.EqualTo(2));
            Assert.That(world.Orders[0].ProducerId, Is.EqualTo(2));
            Assert.That(world.Orders[1].ProducerId, Is.EqualTo(3));
        }

        static CombatTestWorld FactoryWorld(TechTier tier = TechTier.T1, bool secondFactory = false)
        {
            var seat = CombatTestWorld.Funded(0, 2, 3, 175, 108);
            seat.StartingMass = 1000;
            seat.StartingEnergy = 4000;
            var other = secondFactory ? CombatTestWorld.Funded(4, 13, 3, 175, 108) : CombatTestWorld.Funded(4, 13, 3);
            var world = new CombatTestWorld(new[] { seat, other },
                configure: unit =>
                {
                    if (unit.UnitId != 175) return;
                    unit.Economy.MassStorage = 1000;
                    unit.Economy.EnergyStorage = 4000;
                });
            world.Manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            if (secondFactory) world.Place(world.Units[3], 42, 14);
            var factory = world.Units[1];
            world.Place(factory, 22, 14);
            var identity = world.Manager.GetComponentData<UnitIdentity>(factory);
            identity.Tier = tier;
            world.Manager.SetComponentData(factory, identity);
            var state = State(world);
            state.BaseTier = tier;
            world.Manager.SetComponentData(factory, state);
            return world;
        }

        static UniversalFactoryState State(CombatTestWorld world) =>
            world.Manager.GetComponentData<UniversalFactoryState>(world.Units[1]);

        static void Produce(CombatTestWorld world, uint id, ushort product) =>
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = id, TargetUnitId = product, ExitPosition = new float2(28, 14)
            });

        [Test]
        public void InvalidTargetsLeaveTheLineRunningAndFullPaymentForbidsAnySwitch()
        {
            using var world = FactoryWorld();
            Produce(world, 1, 111);
            world.StepEconomy(30);
            var paid = world.Orders[0];
            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            var air = new FactoryRetoolCommand { FactorySimId = 2, TargetModule = FactoryModuleKind.Air };
            commands.Add(air);
            commands.Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetModule = FactoryModuleKind.Air, TargetUnitId = 111, NewOrderId = 2
            });
            Produce(world, 3, 114);
            Produce(world, 4, 131);
            world.StepEconomy();
            var refused = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match);
            Assert.That(refused[0].Rejection, Is.EqualTo(FactoryRetoolRejection.LineOccupied));
            Assert.That(refused[1].Rejection, Is.EqualTo(FactoryRetoolRejection.ModuleMismatch));
            Assert.That(refused[2].Rejection, Is.EqualTo(FactoryRetoolRejection.InvalidPlacement));
            Assert.That(refused[3].Rejection, Is.EqualTo(FactoryRetoolRejection.InvalidProduct));
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].CompletedWork, Is.GreaterThan(paid.CompletedWork));
            Assert.That(State(world).Retooling, Is.False);

            // 满付等待交付，即使没有任务指派也不能借同型号的新订单绕过占线。
            paid.Progress = 1;
            paid.CompletedWork = 20;
            paid.InvestedMass = 120;
            paid.InvestedEnergy = 400;
            paid.ExitBlocked = true;
            world.Orders.ElementAt(0) = paid;
            world.Manager.SetComponentData(world.Units[1], default(WorkAssignment));
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(air);
            Produce(world, 5, 111);
            Produce(world, 6, 105);
            world.StepEconomy();
            refused = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match);
            Assert.That(refused.Length, Is.EqualTo(3));
            foreach (var receipt in refused)
                Assert.That(receipt.Rejection, Is.EqualTo(FactoryRetoolRejection.LineOccupied));
            Assert.That(world.Orders[0], Is.EqualTo(paid));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
        }

        [Test]
        public void FullyCoveredAircraftDeliversOnTheLastRetoolTickWithoutAnotherPayment()
        {
            using var world = FactoryWorld(TechTier.T2);
            world.Manager.AddBuffer<ProductionDelivery>(world.Match);
            Produce(world, 1, 102);
            world.StepEconomy(180);
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(120));
            Assert.That(world.Orders[0].InvestedEnergy, Is.EqualTo(432));
            uint before = world.State.NextSimId;
            Produce(world, 2, 105);
            world.StepEconomy(89);
            Assert.That(world.State.NextSimId, Is.EqualTo(before));
            world.StepEconomy();
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Orders[1].CompletedWork, Is.EqualTo(20));
            Assert.That(world.Orders[1].PaidTick, Is.EqualTo(world.State.Tick));
            Assert.That(world.Orders[1].DeliveredTick, Is.EqualTo(world.State.Tick));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(world.Economy[0].TotalEnergyRetoolLoss, Is.EqualTo(32));
            var deliveries = world.Manager.GetBuffer<ProductionDelivery>(world.Match);
            Assert.That(deliveries.Length, Is.EqualTo(1));
            Assert.That(deliveries[0].OrderId, Is.EqualTo(2));
            world.StepEconomy();
            Assert.That(world.State.NextSimId, Is.EqualTo(before + 1));
            Assert.That(world.Manager.GetBuffer<ProductionDelivery>(world.Match).Length, Is.Zero);
        }

        [Test]
        public void PowerStarvedLineChangesModuleButNeedsSustainableIncomeOrManualRestart()
        {
            using var world = FactoryWorld();
            Produce(world, 1, 111);
            world.StepEconomy(30);
            world.Economy.ElementAt(0).EnergyStored = 0;
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            var paid = world.Orders[0];
            world.Economy.ElementAt(0).MassStored = 0;
            world.Economy.ElementAt(0).EnergyStored = 0;
            Produce(world, 2, 105);
            world.StepEconomy(90);
            Assert.That(State(world).ActiveModule, Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(world.Orders[1].CompletedWork, Is.EqualTo(paid.CompletedWork).Within(.000001));
            Assert.That(world.Economy[0].EnergyStored, Is.EqualTo(12).Within(.0001));
            world.StepEconomy();
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(world.Economy[0].PendingRecoveryEnergyDemand, Is.EqualTo(40).Within(.00001));

            world.Orders.ElementAt(1).ResumeRequested = true;
            world.StepEconomy();
            Assert.That(world.Orders[1].CompletedWork, Is.GreaterThan(paid.CompletedWork));
            Produce(world, 3, 106);
            world.StepEconomy();
            Assert.That(State(world).Retooling, Is.False);
            Assert.That(State(world).ActiveModule, Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(world.Orders[2].UnitId, Is.EqualTo(106));
            Assert.That(world.Orders[2].InvestedMass, Is.Positive);
        }

        [Test]
        public void ModuleOnlyChangeDropsAnAssignedUnpaidPlanWhenRetoolingFinishes()
        {
            using var world = FactoryWorld();
            // 同一步先指派轻型坦克，再要求只换挂件。生产尚未来得及扣款。
            Produce(world, 1, 111);
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetModule = FactoryModuleKind.Air
            });
            world.StepEconomy();
            Assert.That(world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match)[1].Rejection,
                Is.EqualTo(FactoryRetoolRejection.None));
            world.StepEconomy(88);
            Assert.That(State(world).ActiveModule, Is.EqualTo(FactoryModuleKind.Land));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[0].InvestedMass + world.Orders[0].InvestedEnergy, Is.Zero);
            world.StepEconomy();
            Assert.That(State(world).ActiveModule, Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(State(world).ActiveOrderId, Is.Zero);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Orders[0].InvestedMass + world.Orders[0].InvestedEnergy, Is.Zero);
        }

        [Test]
        public void ModuleOnlyChangeKeepsPausedEngineerAndRunsCompatiblePlansInOrder()
        {
            using var world = FactoryWorld();
            Produce(world, 1, 106);
            world.StepEconomy(30);
            void Plan(uint id, ushort product) => world.Orders.Add(new WorkOrder
            {
                Id = id, ProducerId = 2, Kind = WorkKind.Production, UnitId = product
            });

            Plan(2, 111);
            Plan(3, 106);
            Plan(4, 123);
            world.Orders.Add(new WorkOrder
            {
                Id = 5, ProducerId = 2, UnitId = 108, Kind = WorkKind.FactoryUpgrade, UpgradeTier = TechTier.T2
            });
            Plan(6, 105);
            world.StepEconomy();
            Assert.That(world.Orders[5].Status, Is.EqualTo(WorkStatus.Canceled));
            world.Orders.ElementAt(0).Status = WorkStatus.Paused;
            var engineer = world.Orders[0];
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetModule = FactoryModuleKind.Naval
            });
            world.StepEconomy(89);
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[3].Status, Is.EqualTo(WorkStatus.Active));
            world.StepEconomy();
            Assert.That(State(world).ActiveModule, Is.EqualTo(FactoryModuleKind.Naval));
            Assert.That(world.Orders[0], Is.EqualTo(engineer));
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Orders[2].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[3].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Orders[4].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Economy[0].TotalMassRetoolLoss, Is.Zero);
            Assert.That(world.Economy[0].TotalEnergyRetoolLoss, Is.Zero);

            world.Orders.ElementAt(0).Status = WorkStatus.Active;
            world.StepEconomy(59);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Orders[2].InvestedMass, Is.Zero);
            world.StepEconomy();
            Assert.That(State(world).ActiveOrderId, Is.EqualTo(3));
            Assert.That(world.Orders[2].InvestedMass, Is.Positive);
            Assert.That(world.Orders[4].InvestedMass, Is.Zero);
            world.Orders.ElementAt(2).Status = WorkStatus.Canceled;
            world.StepEconomy();
            Assert.That(State(world).ActiveOrderId, Is.EqualTo(5));
            Assert.That(world.Orders[4].InvestedMass, Is.Positive);
        }

        [Test]
        public void CrossModuleSwitchFreezesNinetyTicksAndPaysOnlyAfterConversion()
        {
            using var world = FactoryWorld(TechTier.T2, secondFactory: true);
            Produce(world, 1, 111);
            world.StepEconomy(50);
            var original = world.Orders[0];
            Assert.That(original.CompletedWork, Is.EqualTo(10).Within(.000001));

            // 集结方向可以远离厂区。战斗机的开工地形在母厂处核验。
            var rally = new float2(54, 26);
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = 2, TargetUnitId = 131, ExitPosition = rally
            });
            world.StepEconomy();
            var accepted = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match)[0];
            Assert.That(accepted.Rejection, Is.EqualTo(FactoryRetoolRejection.None));
            Assert.That(accepted.Order.Id, Is.Zero);
            Assert.That(State(world).RetoolTicksRemaining, Is.EqualTo(89));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);

            // 其他母厂不能抢用改装期间保留的编号，本厂也不能取消原单、转向或升级。
            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            commands.Add(new FactoryRetoolCommand { FactorySimId = 4, NewOrderId = 2, TargetUnitId = 111 });
            commands.Add(new FactoryRetoolCommand { FactorySimId = 2, TargetModule = FactoryModuleKind.Naval });
            commands.Add(new FactoryRetoolCommand { FactorySimId = 2, UpgradeBaseTier = TechTier.T3, NewOrderId = 3 });
            world.Orders.ElementAt(0).Status = WorkStatus.Canceled;
            world.StepEconomy();
            var refused = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match);
            Assert.That(refused[0].Rejection, Is.EqualTo(FactoryRetoolRejection.DuplicateOrder));
            Assert.That(refused[1].Rejection, Is.EqualTo(FactoryRetoolRejection.LineOccupied));
            Assert.That(refused[2].Rejection, Is.EqualTo(FactoryRetoolRejection.LineOccupied));
            world.StepEconomy(87);
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[0].CompletedWork, Is.EqualTo(original.CompletedWork));
            Assert.That(State(world).ActiveModule, Is.EqualTo(FactoryModuleKind.Land));
            Assert.That(State(world).RetoolTicksRemaining, Is.EqualTo(1));
            Assert.That(world.Economy[0].TotalMassRetoolLoss, Is.Zero);
            Assert.That(world.Economy[0].TotalEnergyRetoolLoss, Is.Zero);

            Produce(world, 3, 106);
            world.StepEconomy();
            var finished = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match);
            Assert.That(finished.Length, Is.EqualTo(2));
            Assert.That(finished[0].Rejection, Is.EqualTo(FactoryRetoolRejection.LineOccupied));
            Assert.That(finished[1].Order.Id, Is.EqualTo(2));
            Assert.That(world.Orders.Length, Is.EqualTo(2));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            var replacement = world.Orders[1];
            Assert.That(replacement.UnitId, Is.EqualTo(131));
            Assert.That(replacement.Position, Is.EqualTo(rally));
            Assert.That(replacement.CompletedWork, Is.EqualTo(10).Within(.000001));
            Assert.That(replacement.InvestedMass, Is.EqualTo(100d / 3).Within(.00001));
            Assert.That(replacement.InvestedEnergy, Is.EqualTo(120));
            Assert.That(world.Economy[0].TotalMassRetoolLoss, Is.EqualTo(80d / 3).Within(.00001));
            Assert.That(world.Economy[0].TotalEnergyRetoolLoss, Is.EqualTo(80));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(State(world).ActiveModule, Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(State(world).Retooling, Is.False);
            Assert.That(State(world).ActiveOrderId, Is.EqualTo(2));

            world.StepEconomy();
            Assert.That(world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match).Length, Is.Zero);
            Assert.That(world.Orders[1].CompletedWork, Is.EqualTo(10.2).Within(.000001));
            Assert.That(world.Economy[0].MassSpent, Is.EqualTo(2d / 3).Within(.00001));
            Assert.That(world.Economy[0].EnergySpent, Is.EqualTo(2.4).Within(.00001));
            Assert.That(world.Economy[0].TotalEnergyRetoolLoss, Is.EqualTo(80));
        }

        [Test]
        public void PausedTankSwitchKeepsOnlyPaidResourcesAndCompletedWorkAcrossRepeatedChanges()
        {
            using var world = FactoryWorld(TechTier.T3);
            Produce(world, 1, 102);
            world.StepEconomy(243);
            Assert.That(world.Orders[0].Progress, Is.EqualTo(.9).Within(.000001));
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(540));
            Assert.That(world.Orders[0].InvestedEnergy, Is.EqualTo(1944));
            world.Orders.ElementAt(0).Status = WorkStatus.Paused;

            void Switch(int index, ushort unit, double progress, double mass, double energy, double work)
            {
                Produce(world, (uint)index + 1, unit);
                world.StepEconomy();
                Assert.That(world.Orders.Length, Is.EqualTo(index + 1));
                Assert.That(world.Orders[index - 1].Status, Is.EqualTo(WorkStatus.Canceled));
                var order = world.Orders[index];
                Assert.That(order.Status, Is.EqualTo(WorkStatus.Paused));
                Assert.That(order.Progress, Is.EqualTo(progress).Within(.000001));
                Assert.That(order.InvestedMass, Is.EqualTo(mass).Within(.001));
                Assert.That(order.InvestedEnergy, Is.EqualTo(energy).Within(.001));
                Assert.That(order.CompletedWork, Is.EqualTo(work).Within(.000001));
                Assert.That(world.Economy[0].MassSpent, Is.Zero);
                Assert.That(world.Economy[0].EnergySpent, Is.Zero);
                Assert.That(State(world).Retooling, Is.False);
            }

            Switch(1, 125, .135, 291.6, 972, 162);
            Switch(2, 102, .45, 270, 972, 81);
            Switch(3, 125, .0675, 145.8, 486, 81);
            Assert.That(world.Economy[0].TotalMassRetoolLoss, Is.EqualTo(394.2).Within(.001));
            Assert.That(world.Economy[0].TotalEnergyRetoolLoss, Is.EqualTo(1458).Within(.001));
            world.Orders.ElementAt(3).Status = WorkStatus.Active;
            world.StepEconomy();
            Assert.That(world.Orders[3].CompletedWork, Is.EqualTo(81 + 2d / 3).Within(.000001));
            Assert.That(world.Economy[0].MassSpent, Is.EqualTo(1.2).Within(.00001));
            Assert.That(world.Economy[0].EnergySpent, Is.EqualTo(4).Within(.00001));
        }
    }
}

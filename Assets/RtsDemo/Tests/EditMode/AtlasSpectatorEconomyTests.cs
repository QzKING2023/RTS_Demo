using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSpectatorEconomyTests
    {
        [Test]
        public void EnergyStallPausesProductionFundsPowerAndResumesThePaidOrder()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 106, 107, 108),
                CombatTestWorld.Funded(4, 13, 3, 175) }, deposits: new[] { new int2(3, 3) });
            world.Place(world.Units[1], 14, 10);
            world.Place(world.Units[3], 22, 14);
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 4, NewOrderId = 1, TargetUnitId = 111,
                TargetModule = FactoryModuleKind.Land, ExitPosition = new float2(26, 14)
            });
            world.StepEconomy(15);
            world.Economy.ElementAt(0).EnergyStored = 0;
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            var paid = world.Orders[0].InvestedMass;
            Assert.That(paid, Is.GreaterThan(0));
            world.EnableAi(17, 0);
            world.StepAiFull();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(paid));

            world.StepEconomy(13);
            world.Economy.ElementAt(0).EnergyStored = 100;
            world.StepAiFull();
            Assert.That(world.Orders.Length, Is.EqualTo(2));
            Assert.That(world.Orders[1].UnitId, Is.EqualTo(109));
            Assert.That(world.Orders[1].SiteId, Is.Not.Zero);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Paused));
            world.StepEconomy(194);
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Economy[0].EnergyGeneration, Is.EqualTo(16));
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(paid));

            // 普通核心基地（175）正在生产 T1 两栖工程兵（106）。库存只够这笔工作时，原订单继续等待。
            world.Orders.Add(new WorkOrder { Id = 3, ProducerId = 1, Kind = WorkKind.Production, UnitId = 106 });
            world.Manager.SetComponentData(world.Units[0], new WorkAssignment { OrderId = 3 });
            world.Economy.ElementAt(0).EnergyStored = 100;
            world.StepAiFull();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(world.Orders[2].InvestedMass, Is.Positive);

            // 电厂的持续产出仍低于产线负荷，库存能补足两笔余款时应主动恢复原订单。
            world.StepEconomy(74);
            var engineerPaid = world.Orders[2].InvestedMass;
            world.Economy.ElementAt(0).EnergyStored = 250;
            world.StepAiFull();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[0].InvestedMass, Is.GreaterThan(paid));
            Assert.That(world.Manager.GetComponentData<WorkAssignment>(world.Units[3]).OrderId, Is.EqualTo(1));
            Assert.That(world.Orders[2].InvestedMass, Is.GreaterThan(engineerPaid));
        }

        [Test]
        public void WorkingMineFundsGeneratorThenFactoryOnSeparateBuildingCells()
        {
            using var world = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 106, 107),
                CombatTestWorld.Funded(4, 13, 3, 175) }, deposits: new[] { new int2(3, 3) });
            world.Place(world.Units[1], 14, 10);
            world.StepEconomy(15);
            world.EnableAi(17, 0);
            world.StepAiFull();
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            var generator = world.Orders[0];
            Assert.That(generator.UnitId, Is.EqualTo(109));
            Assert.That(generator.SiteId, Is.Not.Zero);
            Assert.That(generator.ProducerId, Is.EqualTo(2));

            // 让电厂完工并结算实际收入。母厂施工十五秒期间仍可收到 75 物质和 240 能量。
            world.StepEconomy(194);
            Assert.That(world.Economy[0].EnergyGeneration, Is.EqualTo(16));
            world.Economy.ElementAt(0).MassStored = 20;
            world.Economy.ElementAt(0).EnergyStored = 75;
            world.StepAiFull();
            Assert.That(world.Orders.Length, Is.EqualTo(2));
            var factory = world.Orders[1];
            Assert.That(factory.UnitId, Is.EqualTo(108));
            Assert.That(factory.ProducerId, Is.EqualTo(2));
            Assert.That(factory.InitialModule, Is.EqualTo(FactoryModuleKind.Land));
            Assert.That(factory.SiteId, Is.Not.Zero);
            Assert.That(factory.InvestedMass, Is.EqualTo(.2f).Within(.00001f));
            Assert.That(factory.InvestedEnergy, Is.EqualTo(2f / 3).Within(.00001f));
            float size = world.Map.CellSize;
            var area = BuildingGrid.At(108, factory.Position, size);
            Assert.That(area.Overlaps(BuildingGrid.At(175, world.Pose(0).Position, size)), Is.False);
            Assert.That(area.Overlaps(BuildingGrid.At(107, world.Pose(2).Position, size)), Is.False);
            Assert.That(area.Overlaps(BuildingGrid.At(109, generator.Position, size)), Is.False);
        }

        [Test]
        public void EngineerScoutsWithoutHiddenDepositKnowledgeAndStartsMiningWithCoreIncome()
        {
            using var world = Opening(8);
            using var hiddenElsewhere = Opening(9);
            var goal = Scout(world);
            var otherGoal = Scout(hiddenElsewhere);
            Assert.That(otherGoal, Is.EqualTo(goal), "移动尚未发现的矿点不能改变侦察路线");

            // 现场看到矿心时，库存不足以一次付清。普通核心在六秒施工期间还会产出 6 物质和 24 能量。
            world.StepEconomy(14);
            world.Place(world.Units[1], 26, 14);
            world.Economy.ElementAt(0).MassStored = 31;
            world.Economy.ElementAt(0).EnergyStored = 100;
            world.StepAiFull();
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            var mine = world.Orders[0];
            Assert.That(mine.UnitId, Is.EqualTo(107));
            Assert.That(mine.ProducerId, Is.EqualTo(2));
            Assert.That(mine.Position, Is.EqualTo(new float2(34, 14)));
            Assert.That(mine.SiteId, Is.Not.Zero);
            Assert.That(mine.InvestedMass, Is.EqualTo(.2f).Within(.00001f));
            Assert.That(mine.InvestedEnergy, Is.EqualTo(2f / 3).Within(.00001f));
        }

        static CombatTestWorld Opening(int x) =>
            new(new[] { CombatTestWorld.Funded(0, 2, 3, 175, 106),
                CombatTestWorld.Funded(4, 13, 3, 175) }, deposits: new[] { new int2(x, 3) });

        static int2 Scout(CombatTestWorld world)
        {
            world.EnableAi(17, 0);
            world.StepAiFull();
            Assert.That(world.Orders.Length, Is.Zero);
            Assert.That(world.Events.Any(e => e.EventKind == AiEventKind.ObjectiveAssigned &&
                e.ActorSimId == 2 && e.Objective == AiObjectiveKind.Scout), Is.True);
            return world.Manager.GetComponentData<LandOrder>(world.Units[1]).GoalCell;
        }
    }
}

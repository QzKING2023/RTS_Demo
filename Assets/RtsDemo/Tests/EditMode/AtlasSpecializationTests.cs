using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSpecializationTests
    {
        static void Assign(CombatTestWorld world, uint order) =>
            world.Manager.SetComponentData(world.Units[0], new WorkAssignment { OrderId = order });

        static WorkOrder Specialize(uint id, AtlasCoreForm form) => new()
        {
            Id = id, ProducerId = 1, Kind = WorkKind.CoreSpecialization, UnitId = 175, Specialization = form
        };

        [Test]
        public void OnlyACompletedOrdinaryCoreCanSpecializeAtItsCurrentTier()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 169), CombatTestWorld.Funded(4, 13, 3)
            });
            world.Place(world.Units[1], 24, 14);
            world.Orders.Add(new WorkOrder
            {
                Id = 1, Kind = WorkKind.Construction, UnitId = 175, Position = new float2(30, 14),
                UpgradeTier = TechTier.T3, Specialization = AtlasCoreForm.Radar
            });
            world.Manager.SetComponentData(world.Units[1], new WorkAssignment { OrderId = 1 });
            var wrongTier = Specialize(2, AtlasCoreForm.Fortress);
            wrongTier.UpgradeTier = TechTier.T2;
            world.Orders.Add(wrongTier);
            Assign(world, 2);
            world.StepEconomy();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Orders[1].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Economy[0].MassSpent, Is.Zero);

            // 同一名 T3 两栖工程兵可以直建普通基地，未完工的工地仍不能执行专精。
            world.Orders.Add(new WorkOrder
            {
                Id = 3, Kind = WorkKind.Construction, UnitId = 175,
                Position = new float2(30, 14), UpgradeTier = TechTier.T3
            });
            world.Manager.SetComponentData(world.Units[1], new WorkAssignment { OrderId = 3 });
            world.StepEconomy();
            var attempt = Specialize(4, AtlasCoreForm.Radar);
            attempt.ProducerId = world.Orders[2].SiteId;
            Assert.That(attempt.ProducerId, Is.Not.Zero);
            world.Orders.Add(attempt);
            world.StepEconomy();
            Assert.That(world.Orders[3].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Manager.GetBuffer<SeatState>(world.Match)[0].LiveCores, Is.EqualTo(1));
        }

        [Test]
        public void CancelingSpecializationRestoresProductionWithoutRefundingOrTransferringPayment()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 13, 3)
            });
            var core = world.Units[0];
            world.Orders.Add(Specialize(1, AtlasCoreForm.Fortress));
            Assign(world, 1);
            world.Orders.ElementAt(0).Status = WorkStatus.Paused;
            world.StepEconomy();
            Assert.That(world.Economy[0].CoreMassGeneration, Is.EqualTo(1));

            world.Orders.ElementAt(0).Status = WorkStatus.Active;
            world.StepEconomy(30);
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(8).Within(.0001));
            Assert.That(world.Economy[0].CoreMassGeneration, Is.Zero);
            Assert.That(world.Economy[0].CoreEnergyGeneration, Is.Zero);
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(210));
            Assert.That(world.Economy[0].EnergyStorageCap, Is.EqualTo(720));
            Assert.That(world.Manager.GetBuffer<SeatState>(world.Match)[0].LiveCores, Is.EqualTo(1));

            // 已经扣过费用的改造即便暂停，也继续占用唯一的工程兵产线。
            world.Orders.ElementAt(0).Status = WorkStatus.Paused;
            world.Orders.Add(new WorkOrder
            {
                Id = 2, ProducerId = 1, Kind = WorkKind.Production, UnitId = 106,
                Position = world.Pose(0).Position + new float2(6, 0)
            });
            Assign(world, 2);
            world.StepEconomy();
            Assert.That(world.Orders[1].CompletedWork, Is.Zero);
            Assert.That(world.Economy[0].CoreMassGeneration, Is.Zero);
            Assert.That(world.Economy[0].MassStored, Is.EqualTo(202).Within(.001));
            Assert.That(world.Manager.GetComponentData<AtlasBuilding>(core).CoreForm, Is.EqualTo(AtlasCoreForm.Ordinary));

            world.Orders.ElementAt(0).Status = WorkStatus.Canceled;
            world.StepEconomy(30);
            var building = world.Manager.GetComponentData<AtlasBuilding>(core);
            Assert.That(building.Mass, Is.EqualTo(360));
            Assert.That(building.UpgradeMass, Is.Zero);
            Assert.That(world.Economy[0].CoreMassGeneration, Is.EqualTo(1));
            Assert.That(world.Economy[0].CoreEnergyGeneration, Is.EqualTo(4));
            Assert.That(world.Orders[1].CompletedWork, Is.EqualTo(2).Within(.00001));
            Assert.That(world.Economy[0].EnergyStored, Is.EqualTo(657.3333).Within(.01));
            Assert.That(world.State.NextSimId, Is.EqualTo(2));
        }

        [Test]
        public void TheLastFortressKeepsItsSeatDamageAndInvestmentThroughAnIrreversibleUpgrade()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 109), CombatTestWorld.Funded(4, 13, 3)
            });
            var core = world.Units[0];
            world.Place(core, 10, 14);
            world.Place(world.Units[1], 14, 14);
            world.Manager.SetComponentData(core, new Health { Current = 1280 });
            // 剩下 3 工作量。贴边的发电厂既不能加快改造，也不能加快后续要塞升阶。
            var order = Specialize(1, AtlasCoreForm.Fortress);
            order.CompletedWork = 57;
            order.Progress = .95f;
            order.InvestedMass = 228;
            order.InvestedEnergy = 760;
            world.Orders.Add(order);
            Assign(world, 1);
            world.StepEconomy(30);
            Assert.That(world.Orders[0].CompletedWork, Is.EqualTo(59).Within(.00001));
            Assert.That(world.Manager.GetComponentData<Health>(core).Current, Is.EqualTo(1280));
            world.StepEconomy(15);
            var building = world.Manager.GetComponentData<AtlasBuilding>(core);
            Assert.That(building.CoreForm, Is.EqualTo(AtlasCoreForm.Fortress));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(core).Tier, Is.EqualTo(TechTier.T1));
            Assert.That(world.Manager.GetComponentData<Health>(core).Current, Is.EqualTo(1920).Within(.001));
            Assert.That(building.Mass, Is.EqualTo(600));
            Assert.That(building.Energy, Is.EqualTo(2000));
            Assert.That(building.Work, Is.EqualTo(120));
            Assert.That(world.Manager.GetBuffer<SeatState>(world.Match)[0].LiveCores, Is.EqualTo(1));

            world.Orders.Add(new WorkOrder
            {
                Id = 2, ProducerId = 1, Kind = WorkKind.Production, UnitId = 106, Position = new float2(10, 20)
            });
            world.Orders.Add(Specialize(3, AtlasCoreForm.Radar));
            world.Orders.Add(Specialize(4, AtlasCoreForm.Ordinary));
            Assign(world, 2);
            world.StepEconomy();
            for (int i = 1; i <= 3; i++) Assert.That(world.Orders[i].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Economy[0].CoreMassGeneration, Is.Zero);
            Assert.That(world.Economy[0].CoreEnergyGeneration, Is.Zero);
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(12).Within(.001));

            // T1 行星要塞升 T2 需要 264 工作量，继续支付最后的 1/128。
            world.Orders.Add(new WorkOrder
            {
                Id = 5, ProducerId = 1, Kind = WorkKind.BuildingUpgrade, UnitId = 175, UpgradeTier = TechTier.T2,
                CompletedWork = 261.9375, Progress = .9921875f, InvestedMass = 992.1875f, InvestedEnergy = 3333.75f
            });
            Assign(world, 5);
            world.StepEconomy(30);
            Assert.That(world.Orders[4].CompletedWork, Is.EqualTo(263.9375).Within(.00001));
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(25.45455).Within(.001));
            world.StepEconomy(2);
            building = world.Manager.GetComponentData<AtlasBuilding>(core);
            Assert.That(building.CoreForm, Is.EqualTo(AtlasCoreForm.Fortress));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(core).Tier, Is.EqualTo(TechTier.T2));
            Assert.That(world.Manager.GetComponentData<Health>(core).Current, Is.EqualTo(4800).Within(.001));
            Assert.That(building.Mass, Is.EqualTo(1600));
            Assert.That(building.Energy, Is.EqualTo(5360));
            Assert.That(building.Work, Is.EqualTo(384));
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(48).Within(.001));
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(210));
            Assert.That(world.State.Finished, Is.False);
            world.Kill(0);
            world.Step();
            Assert.That(world.State.WinningTeam, Is.EqualTo(1));
            Assert.That(world.Manager.GetComponentData<Wreckage>(core).MassValue, Is.EqualTo(800));
        }

        [Test]
        public void RadarRequiresPowerAndStopsOnlyOnceTheUpgradeIsPaid()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 26, 3, 175, 175)
            }, width: 32);
            var core = world.Units[0];
            world.Place(core, 10, 14);
            world.Place(world.Units[1], 28, 14);
            world.Place(world.Units[2], 106, 14);
            IntelMask Contact(int target) => world.Manager.GetComponentData<TeamIntel>(world.Units[target]).Team0.Mask;
            var order = Specialize(1, AtlasCoreForm.Radar);
            order.CompletedWork = 39.8;
            order.Progress = .995f;
            order.InvestedMass = 119.4f;
            order.InvestedEnergy = 398;
            world.Orders.Add(order);
            Assign(world, 1);
            world.StepEconomy(2);
            Assert.That(Contact(1), Is.EqualTo(IntelMask.Optical));
            Assert.That(Contact(2), Is.EqualTo(IntelMask.None));
            world.StepEconomy(2);
            Assert.That(Contact(2), Is.EqualTo(IntelMask.Radar));
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(8).Within(.001));
            Assert.That(world.Economy[0].CoreEnergyGeneration, Is.Zero);

            // 没有物质付升阶首款时仍用库存供电，远处只能收到匿名信号。
            world.Economy.ElementAt(0).MassStored = 0;
            world.Orders.Add(new WorkOrder
            {
                Id = 2, ProducerId = 1, Kind = WorkKind.BuildingUpgrade, UnitId = 175, UpgradeTier = TechTier.T2
            });
            Assign(world, 2);
            world.StepEconomy();
            Assert.That(world.Orders[1].CompletedWork, Is.Zero);
            Assert.That(Contact(2), Is.EqualTo(IntelMask.Radar));
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(8).Within(.001));
            world.Economy.ElementAt(0).MassStored = 20;
            world.Orders.ElementAt(1).ResumeRequested = true;
            world.StepEconomy();
            Assert.That(world.Orders[1].InvestedMass, Is.Positive);
            Assert.That(world.Economy[0].EnergySpent, Is.EqualTo(world.Orders[1].InvestedEnergy).Within(.0001));
            Assert.That(Contact(2), Is.EqualTo(IntelMask.None));
            Assert.That(Contact(1), Is.EqualTo(IntelMask.Optical));
            world.Orders.ElementAt(1).Status = WorkStatus.Paused;
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(Contact(2), Is.EqualTo(IntelMask.None));
            world.Orders.ElementAt(1).Status = WorkStatus.Canceled;
            world.StepEconomy();
            Assert.That(Contact(2), Is.EqualTo(IntelMask.Radar));

            world.Manager.SetComponentData(core, new EnergyConsumer { Paused = true });
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            Assert.That(world.Economy[0].CoreMassGeneration, Is.Zero);
            Assert.That(Contact(1), Is.EqualTo(IntelMask.Optical));
            Assert.That(Contact(2), Is.EqualTo(IntelMask.None));
            world.Manager.SetComponentData(core, new EnergyConsumer());
            world.Economy.ElementAt(0).EnergyStored = 0;
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            Assert.That(world.Economy[0].MassStorageCap, Is.EqualTo(210));
            Assert.That(world.Economy[0].EnergyStorageCap, Is.EqualTo(720));
            Assert.That(world.Manager.GetBuffer<SeatState>(world.Match)[0].LiveCores, Is.EqualTo(1));
            Assert.That(Contact(1), Is.EqualTo(IntelMask.Optical));
            Assert.That(Contact(2), Is.EqualTo(IntelMask.None));
        }

        [Test]
        public void BothRoutesToTierThreeRadarHaveEqualCostAndCoverage()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3), CombatTestWorld.Funded(4, 38, 3)
            }, width: 54);
            var first = world.Units[0];
            var second = world.Units[1];
            // 两席从同样的 T1 普通核心基地出发，每次从已付 99.9% 的施工进度继续。
            void Complete(Entity core, TechTier tier, AtlasCoreForm form, float mass, float energy, double work)
            {
                int index = world.Orders.Length;
                uint id = (uint)index + 1;
                world.Orders.Add(new WorkOrder
                {
                    Id = id, UnitId = 175, ProducerId = world.Manager.GetComponentData<SimId>(core).Value,
                    SeatIndex = world.Manager.GetComponentData<UnitSeatTeam>(core).SeatIndex,
                    Kind = form == AtlasCoreForm.Ordinary ? WorkKind.BuildingUpgrade : WorkKind.CoreSpecialization,
                    UpgradeTier = tier, Specialization = form, Progress = .999f, CompletedWork = .999 * work,
                    InvestedMass = .999f * mass, InvestedEnergy = .999f * energy
                });
                world.Manager.SetComponentData(core, new WorkAssignment { OrderId = id });
                world.StepEconomy(6);
                Assert.That(world.Orders[index].Status, Is.EqualTo(WorkStatus.Complete));
            }

            Complete(first, TechTier.T1, AtlasCoreForm.Radar, 120, 400, 40);
            Complete(second, TechTier.T2, AtlasCoreForm.Ordinary, 640, 2160, 144);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(second).Team0.Mask, Is.EqualTo(IntelMask.None));
            Complete(first, TechTier.T2, AtlasCoreForm.Ordinary, 820, 2760, 224);
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(36).Within(.001));
            Assert.That(world.Manager.GetComponentData<TeamIntel>(second).Team0.Mask, Is.EqualTo(IntelMask.Radar));

            world.Place(second, 202, 14);
            Complete(second, TechTier.T3, AtlasCoreForm.Ordinary, 1400, 4800, 720);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(second).Team0.Mask, Is.EqualTo(IntelMask.None));
            Complete(first, TechTier.T3, AtlasCoreForm.Ordinary, 1820, 6200, 1000);
            Complete(second, TechTier.T3, AtlasCoreForm.Radar, 720, 2400, 400);
            foreach (var core in world.Units)
            {
                var building = world.Manager.GetComponentData<AtlasBuilding>(core);
                Assert.That(building.CoreForm, Is.EqualTo(AtlasCoreForm.Radar));
                Assert.That(building.Mass, Is.EqualTo(3120));
                Assert.That(building.Energy, Is.EqualTo(10560));
                Assert.That(building.Work, Is.EqualTo(1324));
            }
            Assert.That(world.Economy[0].EnergyDemand, Is.EqualTo(90).Within(.001));
            Assert.That(world.Manager.GetComponentData<TeamIntel>(second).Team0.Mask, Is.EqualTo(IntelMask.Radar));
            Assert.That(world.Manager.GetComponentData<TeamIntel>(first).Team1.Mask, Is.EqualTo(IntelMask.Radar));
        }
    }
}

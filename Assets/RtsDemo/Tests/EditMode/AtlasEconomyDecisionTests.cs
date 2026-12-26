using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasEconomyDecisionTests
    {
        static CombatTestWorld Shortage()
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 106, 106, 108, 109),
                CombatTestWorld.Funded(4, 13, 3, 175)
            });
            world.Place(world.Units[1], 14, 10);
            world.Place(world.Units[2], 14, 22);
            world.Place(world.Units[3], 22, 14);
            world.Place(world.Units[4], 22, 22);
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 4, NewOrderId = 1, TargetUnitId = 111,
                TargetModule = FactoryModuleKind.Land, ExitPosition = new float2(26, 14)
            });
            world.StepEconomy(15);
            world.Economy.ElementAt(0).EnergyStored = 0;
            world.StepEconomy();
            Assert.That(world.Economy[0].EnergyStalled, Is.True);
            Assert.That(world.Orders[0].InvestedMass, Is.Positive);
            world.EnableAi(17, 0);
            return world;
        }

        static void CheckUnchanged(CombatTestWorld world)
        {
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[0].ResumeRequested, Is.False);
            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
            Assert.That(world.Manager.GetComponentData<WorkAssignment>(world.Units[1]).OrderId, Is.Zero);
            Assert.That(world.Manager.GetComponentData<WorkAssignment>(world.Units[2]).OrderId, Is.Zero);
        }

        [Test]
        public void NoExtraStallDecision()
        {
            using var world = Shortage();
            int calls = 0;
            world.Ai.SetEconomyDecision(0, view => { calls++; return 0; });
            // 固定缺电状态，只推进时钟。首次短缺和随后两个五刻边界都不应安排额外工作。
            foreach (uint tick in new uint[] { 16, 20, 25 })
            {
                world.Step((int)(tick - world.State.Tick));
                world.Ai.Update();
                Assert.That(calls, Is.Zero);
                Assert.That(world.Ai.LastEconomyDecisions(0), Is.Empty);
                CheckUnchanged(world);
            }
            world.Step(5);
            world.Ai.Update();
            Assert.That(calls, Is.Positive);
            Assert.That(world.Ai.LastEconomyDecisions(0).Count, Is.EqualTo(calls));
            CheckUnchanged(world);
        }

        [Test]
        public void HoldBlocksFallback()
        {
            using var world = Shortage();
            world.Step(14);
            world.Ai.SetEconomyDecision(0, view => 0);
            world.Ai.Update();
            var results = world.Ai.LastEconomyDecisions(0);
            Assert.That(results.Any(r => r.View.Candidates.Any(o => o.Action == AtlasEconomyAction.Power)), Is.True);
            Assert.That(results.Any(r => r.View.Order.Id == 1 &&
                r.View.Candidates.Any(o => o.Action == AtlasEconomyAction.Pause)), Is.True);
            Assert.That(results.All(r => r.Status == AtlasEconomyStatus.Held), Is.True);
            CheckUnchanged(world);

            world.Step(15);
            world.Ai.SetEconomyDecision(0, view => view.Candidates.Count);
            world.Ai.Update();
            Assert.That(world.Ai.LastEconomyDecisions(0).Any(r => r.Status == AtlasEconomyStatus.Rejected), Is.True);
            CheckUnchanged(world);
        }

        static int Choose(AtlasEconomyView view, AtlasEconomyAction action)
        {
            for (int i = 1; i < view.Candidates.Count; i++)
                if (view.Candidates[i].Action == action) return i;
            return 0;
        }

        [Test]
        public void SelectedWorkReachesSimulation()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175, 106, 108),
                CombatTestWorld.Funded(4, 38, 6, 175)
            }, width: 44, height: 16);
            world.Place(world.Units[1], 62, 26);
            world.Place(world.Units[2], 30, 38);
            world.StepEconomy(15);
            world.EnableAi(17, 0);
            var stock = new float2(world.Economy[0].MassStored, world.Economy[0].EnergyStored);
            Assert.That(world.Catalog.TryGetById(109, out var generator), Is.True);
            var cost = new float2(generator.Combat.MassCost, generator.Combat.EnergyCost);
            world.Ai.SetEconomyDecision(0, view => Choose(view, AtlasEconomyAction.Power));
            int schedules = 0;
            world.Ai.SetProductionSchedule(0, (lines, available) =>
            {
                schedules++;
                Assert.That(available, Is.EqualTo(stock - cost));
                return default;
            });
            world.Ai.Update();
            Assert.That(schedules, Is.EqualTo(1));
            var submitted = world.Ai.LastEconomyDecisions(0).Single(r => r.Status == AtlasEconomyStatus.Submitted);
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].Id, Is.EqualTo(submitted.OrderId));
            Assert.That(world.Orders[0].UnitId, Is.EqualTo(109));
            Assert.That(world.Orders[0].SiteId, Is.Zero);
            Assert.That(world.Orders[0].InvestedMass, Is.Zero);
            world.StepEconomy();
            Assert.That(world.Orders[0].SiteId, Is.Positive);
            Assert.That(world.Orders[0].InvestedMass, Is.Positive);

            world.Ai.SetProductionSchedule(0, (lines, available) => default);
            world.StepEconomy(14);
            world.Ai.SetEconomyDecision(0, view => view.Order.Id == submitted.OrderId ?
                Choose(view, AtlasEconomyAction.Pause) : 0);
            world.Ai.Update();
            float paid = world.Orders[0].InvestedMass;
            world.StepEconomy(15);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(world.Orders[0].InvestedMass, Is.EqualTo(paid));
            world.Ai.SetEconomyDecision(0, view => view.Order.Id == submitted.OrderId ?
                Choose(view, AtlasEconomyAction.Resume) : 0);
            world.Ai.Update();
            Assert.That(world.Orders[0].ResumeRequested, Is.True);
            world.StepEconomy();
            Assert.That(world.Orders[0].InvestedMass, Is.GreaterThan(paid));
        }

        static CombatTestWorld Field(params ushort[] roster)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, roster),
                CombatTestWorld.Funded(4, 38, 6, 175)
            }, width: 44, height: 16, deposits: new[] { new int2(15, 6) });
            world.Place(world.Units[1], 58, 26);
            if (roster.Length > 2) world.Place(world.Units[2], 66, 26);
            world.EnableAi(17, 0);
            return world;
        }

        static AtlasBuilding StartSite(CombatTestWorld world, ushort product)
        {
            world.Ai.Update();
            var submitted = world.Ai.LastEconomyDecisions(0).Single(r => r.Status == AtlasEconomyStatus.Submitted);
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].UnitId, Is.EqualTo(product));
            Assert.That(world.Orders[0].Id, Is.EqualTo(submitted.OrderId));
            Assert.That(world.Orders[0].SiteId, Is.Zero);
            world.StepEconomy();
            var order = world.Orders[0];
            Assert.That(order.InvestedMass, Is.Positive);
            Assert.That(order.SiteId, Is.Positive);
            var site = world.Manager.GetComponentData<AtlasBuilding>(world.Find(order.SiteId));
            Assert.That(site.SiteOrderId, Is.EqualTo(order.Id));
            return site;
        }

        [Test]
        public void TwoEngineersCannotClaimOneDeposit()
        {
            using var world = Field(175, 106, 106);
            world.Ai.SetEconomyDecision(0, view => Choose(view, AtlasEconomyAction.Expand));
            StartSite(world, 107);
            var builders = world.Ai.LastEconomyDecisions(0).Where(r => r.View.Order.Id == 0).ToArray();
            Assert.That(builders.Length, Is.EqualTo(2));
            Assert.That(builders[0].Status, Is.EqualTo(AtlasEconomyStatus.Submitted));
            Assert.That(builders[1].View.Candidates.Any(o => o.Action == AtlasEconomyAction.Expand), Is.False);
            Assert.That(world.Manager.GetComponentData<WorkAssignment>(world.Units[2]).OrderId, Is.Zero);
        }

        [Test]
        public void ExpansionStartsAtSelectedDeposit()
        {
            using var world = Field(175, 106);
            world.Ai.SetEconomyDecision(0, view => Choose(view, AtlasEconomyAction.Expand));
            StartSite(world, 107);
            Assert.That(world.Orders[0].Position, Is.EqualTo(new float2(62, 26)));
        }

        static int Building(AtlasEconomyView view, ushort product, FactoryModuleKind module = FactoryModuleKind.None)
        {
            for (int i = 1; i < view.Candidates.Count; i++)
            {
                var option = view.Candidates[i];
                if (option.Action == AtlasEconomyAction.Build && option.UnitId == product && option.Module == module)
                    return i;
            }
            return 0;
        }

        [Test]
        public void StorageConstructionCreatesSite()
        {
            using var world = Field(175, 106);
            world.Ai.SetEconomyDecision(0, view => Building(view, 172));
            Assert.That(StartSite(world, 172).InitialModule, Is.EqualTo(FactoryModuleKind.None));
        }

        [Test]
        public void FactorySiteKeepsSelectedAirModule()
        {
            using var world = Field(175, 106);
            world.Ai.SetEconomyDecision(0, view => Building(view, 108, FactoryModuleKind.Air));
            Assert.That(StartSite(world, 108).InitialModule, Is.EqualTo(FactoryModuleKind.Air));
        }

        [Test]
        public void RepairRestoresHealthWithoutDuplicateOrders()
        {
            using var world = Field(175, 106, 106, 111);
            var target = world.Units[3];
            world.Place(target, 62, 26);
            world.Manager.SetComponentData(target, new Health { Current = 100 });
            world.Ai.SetEconomyDecision(0, view => Choose(view, AtlasEconomyAction.Repair));
            world.Ai.Update();
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].TargetId, Is.EqualTo(4));
            world.StepEconomy();
            Assert.That(world.Orders[0].InvestedMass, Is.Positive);
            Assert.That(world.Manager.GetComponentData<Health>(target).Current, Is.GreaterThan(100));
        }

        [Test]
        public void ReclaimTransfersVisibleWreckMass()
        {
            using var world = Field(175, 106);
            world.Economy.ElementAt(0).MassStored = 0;
            var wreck = world.Manager.CreateEntity(typeof(SimId), typeof(UnitPose), typeof(Wreckage));
            world.Manager.SetComponentData(wreck, new SimId { Value = 100 });
            world.Manager.SetComponentData(wreck, new UnitPose { Position = new float2(62, 26) });
            world.Manager.SetComponentData(wreck, new Wreckage { MassValue = 1 });
            world.Ai.SetEconomyDecision(0, view => Choose(view, AtlasEconomyAction.Reclaim));
            world.Ai.Update();
            Assert.That(world.Manager.GetComponentData<WorkAssignment>(world.Units[1]).WreckId, Is.EqualTo(100));
            world.StepEconomy();
            Assert.That(world.Economy[0].TotalMassReclaimed, Is.EqualTo(.2).Within(.00001));
            Assert.That(world.Manager.GetComponentData<Wreckage>(wreck).MassValue, Is.EqualTo(.8).Within(.00001));
        }

        [Test]
        public void FabricatorPauseAndResumeChangePowerUse()
        {
            using var world = Field(175, 174);
            world.Ai.SetEconomyDecision(0, view => Choose(view, AtlasEconomyAction.Pause));
            world.Ai.Update();
            world.StepEconomy(15);
            Assert.That(world.Manager.GetComponentData<EnergyConsumer>(world.Units[1]).Paused, Is.True);
            Assert.That(world.Economy[0].FabricationRate, Is.Zero);
            Assert.That(world.Economy[0].EnergySpent, Is.Zero);
            world.Ai.SetEconomyDecision(0, view => Choose(view, AtlasEconomyAction.Resume));
            world.Ai.Update();
            world.StepEconomy();
            Assert.That(world.Manager.GetComponentData<EnergyConsumer>(world.Units[1]).Paused, Is.False);
            Assert.That(world.Economy[0].FabricationRate, Is.Positive);
            Assert.That(world.Economy[0].EnergySpent, Is.Positive);
        }

        [Test]
        public void RejectedChoiceLeavesDepositForNextEngineer()
        {
            using var world = Field(175, 106, 106);
            world.Ai.SetEconomyDecision(0, view => view.ActorId == 2 ? -1 : Choose(view, AtlasEconomyAction.Expand));
            StartSite(world, 107);
            Assert.That(world.Ai.LastEconomyDecisions(0)[0].Status, Is.EqualTo(AtlasEconomyStatus.Rejected));
            Assert.That(world.Orders[0].ProducerId, Is.EqualTo(3));
        }

        [Test]
        public void GroundedTransportCanBeRepairedUntilTakeoff()
        {
            using var world = Field(175, 106, 129);
            var transport = world.Units[2];
            world.Place(transport, 62, 26);
            world.Manager.SetComponentData(transport, new Health { Current = 90 });
            void Request(AtlasTransportCommandKind kind) =>
                world.Manager.GetBuffer<AtlasTransportCommand>(world.Match).Add(new AtlasTransportCommand
                {
                    TransportSimId = 3, Kind = kind, TargetPosition = world.Pose(2).Position
                });
            world.Ai.SetEconomyDecision(0, view => Choose(view, AtlasEconomyAction.Repair));
            world.Ai.Update();
            Assert.That(world.Orders.Length, Is.Zero);
            Request(AtlasTransportCommandKind.LandForRepair);
            world.StepEconomy(30);
            Assert.That(world.Manager.GetComponentData<AtlasTransportLandingState>(transport).ReadyForGroundRepair, Is.True);
            world.Ai.Update();
            Assert.That(world.Orders[0].TargetId, Is.EqualTo(3));
            world.StepEconomy();
            float repaired = world.Manager.GetComponentData<Health>(transport).Current;
            Assert.That(repaired, Is.GreaterThan(90));
            Request(AtlasTransportCommandKind.TakeOff);
            world.StepEconomy();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Manager.GetComponentData<Health>(transport).Current, Is.EqualTo(repaired));
        }

        [Test]
        public void DestroyedFactoryDoesNotOfferOrderControls()
        {
            using var world = Shortage();
            world.Step(14);
            world.Kill(3);
            world.Ai.SetEconomyDecision(0, view => Choose(view, AtlasEconomyAction.Pause));
            world.Ai.Update();
            var results = world.Ai.LastEconomyDecisions(0);
            Assert.That(results, Is.Not.Empty);
            Assert.That(results.Any(r => r.View.Order.Id == 1 || r.View.ActorUnitId == 0), Is.False);
            world.StepEconomy();
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
        }

        [Test]
        public void UnboundKeepsBaseline()
        {
            using var world = Shortage();
            world.Ai.SetEconomyDecision(0, view => 0);
            world.Ai.SetEconomyDecision(0, null);
            world.StepAiFull();
            Assert.That(world.Ai.LastEconomyDecisions(0), Is.Empty);
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(world.Orders.Length, Is.EqualTo(2));
            Assert.That(world.Orders[1].UnitId, Is.EqualTo(109));
        }
    }
}

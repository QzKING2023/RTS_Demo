using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasProductionTeacherTests
    {
        const uint Factory = 2;
        const ushort Tank = 111, Scout = 113;

        sealed class Probe : IAtlasProductionPolicy
        {
            readonly AtlasProductionTeacher teacher = new();
            internal int Calls;
            internal ushort? Override;

            public ushort Choose(in AtlasProductionView view)
            {
                Calls++;
                return Override ?? teacher.Choose(in view);
            }
        }

        sealed class Rules : IFactionDoctrine
        {
            readonly AtlasFactionDoctrine atlas = new();
            public Faction Faction => Faction.Atlas;
            internal int Calls;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                Calls++;
                atlas.Apply(plan, context);
            }
        }

        static CombatTestWorld Start(IAtlasProductionPolicy policy, ushort hidden = Tank)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175, 108, 106, 109),
                CombatTestWorld.Funded(4, 38, 6, 175, 108, 106, 109, hidden)
            }, width: 44, height: 16);
            world.Place(world.Units[1], 30, 14);
            world.Place(world.Units[5], 146, 14);
            world.EnableAi(17, 0);
            world.Manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            world.Ai.SetProductionPolicy(0, Factory, policy);
            return world;
        }

        [Test]
        public void StableChoiceFromLegalView()
        {
            var teacher = new AtlasProductionTeacher();
            foreach (ushort hidden in new[] { Tank, Scout })
            {
                using var world = Start(teacher, hidden);
                world.Economy.ElementAt(0).MassSpent = world.Economy[0].MassGeneration + 1;
                world.Ai.Update();
                var result = world.Ai.LastProductionResult.Value;
                var view = result.Input.Value;
                CollectionAssert.AreEqual(new ushort[] { Tank, Scout, 123, 124 }, view.Candidates);
                Assert.That(result.Selected, Is.EqualTo(Scout));
                Assert.That(teacher.Choose(in view), Is.EqualTo(result.Selected));
                CollectionAssert.AreEqual(new ushort[] { Tank, Scout, 123, 124 }, result.Candidates);
            }

            var stock = new SeatEconomy { MassStored = 20, EnergyStored = 40 };
            var line = new UniversalFactoryState { BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land };
            Assert.That(teacher.Choose(new AtlasProductionView(stock, line, new ushort[] { 123, 124 })),
                Is.EqualTo(123));
            stock.EnergyStored = 0;
            Assert.That(teacher.Choose(new AtlasProductionView(stock, line, new[] { Tank })), Is.Zero);
        }

        [Test]
        public void OwnershipOutcomesRemainDistinct()
        {
            var probe = new Probe { Override = 0 };
            using var world = Start(probe);
            var ai = world.Ai;
            int lines = 0;
            var action = AtlasLineAction.Keep;
            ai.SetLineDecision(0, input => { lines++; return (action, 0); });
            void Check(AtlasProductionStatus line, AtlasProductionStatus production, int calls)
            {
                ai.Update();
                ai.Update();
                Assert.That(ai.LastLineDecisions(0).Single().Status, Is.EqualTo(line));
                var result = ai.LastProductionResult.Value;
                Assert.That(result.Status, Is.EqualTo(production));
                Assert.That(probe.Calls, Is.EqualTo(calls));
                Assert.That(result.OrderId, Is.Zero);
                Assert.That(result.Reserved, Is.EqualTo(float2.zero));
                Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
                world.Step(15);
            }

            Check(AtlasProductionStatus.ContinueRotation, AtlasProductionStatus.Waiting, 1);
            probe.Override = ushort.MaxValue;
            Check(AtlasProductionStatus.ContinueRotation, AtlasProductionStatus.Rejected, 2);
            action = AtlasLineAction.Wait;
            Check(AtlasProductionStatus.Waiting, AtlasProductionStatus.UpstreamBusy, 2);
            Assert.That(ai.LastProductionResult.Value.HadOpportunity, Is.False);
            action = AtlasLineAction.Switch;
            Check(AtlasProductionStatus.Rejected, AtlasProductionStatus.UpstreamBusy, 2);

            action = AtlasLineAction.Keep;
            int schedules = 0;
            ai.SetProductionSchedule(0, (options, available) => { schedules++; return default; });
            ai.Update();
            Assert.That(schedules, Is.EqualTo(1));
            Assert.That(ai.LastProductionSchedule(0).Single().Status, Is.EqualTo(AtlasProductionStatus.Waiting));
            Assert.That(ai.LastProductionResult.Value.Status, Is.EqualTo(AtlasProductionStatus.UpstreamBusy));
            Assert.That(ai.LastProductionResult.Value.HadOpportunity, Is.False);
            Assert.That(probe.Calls, Is.EqualTo(2));
            Assert.That(lines, Is.EqualTo(5));
            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
        }

        [Test]
        public void ProductionOnlyStallCadence()
        {
            CheckCadence(false);

            // 有可见空袭时，原规则仍可在缺电首刻换装防空，不能记作教师选择。
            var probe = new Probe();
            using var world = Start(probe, 128);
            world.Step();
            world.Economy.ElementAt(0).EnergyStalled = true;
            world.Manager.SetComponentData(world.Units[8], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(70, 22) }
            });
            world.Ai.Update();
            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            Assert.That(commands.Length, Is.EqualTo(1));
            Assert.That(commands[0].FactorySimId, Is.EqualTo(Factory));
            Assert.That(commands[0].TargetModule, Is.EqualTo(FactoryModuleKind.Air));
            Assert.That(probe.Calls, Is.Zero);
            Assert.That(world.Ai.LastProductionResult.Value.Status, Is.EqualTo(AtlasProductionStatus.NotDue));
        }

        [Test]
        public void EconomyAndProductionStallCadence() => CheckCadence(true);

        static void CheckCadence(bool economy)
        {
            foreach (var (depleted, scheduled) in new[] { (false, false), (true, false), (true, true) })
            {
                var probe = new Probe();
                using var world = Start(probe);
                var rules = new Rules();
                var ai = world.Ai;
                ai.Registry.Register(rules);
                int decisions = 0;
                if (economy) ai.SetEconomyDecision(0, input => { decisions++; return 0; });
                int lines = 0, schedules = 0;
                if (scheduled)
                {
                    ai.SetLineDecision(0, input => { lines++; return default; });
                    ai.SetProductionSchedule(0, (options, available) => { schedules++; return default; });
                }
                // 固定缺电标记。高库存对照排除供电门槛本身挡住普通轮转的可能。
                world.Economy.ElementAt(0).EnergyStalled = true;
                if (depleted) world.Economy.ElementAt(0).EnergyStored = 0;
                foreach (uint tick in new uint[] { 1, 5, 10 })
                {
                    world.Step((int)(tick - world.State.Tick));
                    ai.Update();
                    Assert.That(ai.LastProductionResult.Value.Status, Is.EqualTo(AtlasProductionStatus.NotDue));
                    Assert.That(probe.Calls, Is.Zero);
                    Assert.That(decisions, Is.Zero);
                    Assert.That(lines, Is.Zero);
                    Assert.That(schedules, Is.Zero);
                    Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
                }
                Assert.That(rules.Calls, Is.EqualTo(economy ? 0 : 3));
                world.Step(5);
                ai.Update();
                Assert.That(rules.Calls, Is.EqualTo(economy ? 1 : 4));
                Assert.That(probe.Calls, Is.EqualTo(depleted ? 0 : 1));
                if (scheduled)
                {
                    Assert.That(lines, Is.EqualTo(1));
                    Assert.That(schedules, Is.EqualTo(1));
                    Assert.That(ai.LastProductionResult.Value.HadOpportunity, Is.False);
                }
                else Assert.That(ai.LastProductionResult.Value.Status, Is.EqualTo(depleted
                    ? AtlasProductionStatus.PowerShortage : AtlasProductionStatus.Submitted));
                if (economy && depleted) Assert.That(decisions, Is.Positive);
            }
        }

        [Test]
        public void TeacherOrderMatchesReceipt()
        {
            using var world = Start(new AtlasProductionTeacher());
            world.Ai.Update();
            var result = world.Ai.LastProductionResult.Value;
            Assert.That(result.Source, Is.EqualTo(typeof(AtlasProductionTeacher).FullName));
            Assert.That(result.Status, Is.EqualTo(AtlasProductionStatus.Submitted));
            Assert.That(result.Selected, Is.EqualTo(Tank));
            Assert.That(result.OrderId, Is.Positive);
            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            Assert.That(commands.Length, Is.EqualTo(1));
            var command = commands[0];
            Assert.That(command.FactorySimId, Is.EqualTo(Factory));
            Assert.That(command.TargetUnitId, Is.EqualTo(result.Selected));
            Assert.That(command.NewOrderId, Is.EqualTo(result.OrderId));
            world.StepEconomy();
            var receipts = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match);
            Assert.That(receipts.Length, Is.EqualTo(1));
            var receipt = receipts[0];
            Assert.That(receipt.Tick, Is.EqualTo(result.Tick));
            Assert.That(receipt.Command, Is.EqualTo(command));
            Assert.That(receipt.Rejection, Is.EqualTo(FactoryRetoolRejection.None));
            var order = world.Orders.AsNativeArray().ToArray().Single(o => o.ProducerId == Factory);
            foreach (var actual in new[] { receipt.Order, order })
            {
                Assert.That(actual.Kind, Is.EqualTo(WorkKind.Production));
                Assert.That(actual.SeatIndex, Is.EqualTo(result.Seat));
                Assert.That(actual.ProducerId, Is.EqualTo(Factory));
                Assert.That(actual.Id, Is.EqualTo(result.OrderId));
                Assert.That(actual.UnitId, Is.EqualTo(result.Selected));
            }
            Assert.That(order.Status, Is.EqualTo(WorkStatus.Active));
            world.StepEconomy(14);
            world.Ai.SetLineDecision(0, input => default);
            world.Ai.Update();
            var kept = world.Ai.LastLineDecisions(0).Single();
            Assert.That(kept.Status, Is.EqualTo(AtlasProductionStatus.Kept));
            Assert.That(kept.Input.Current.Id, Is.EqualTo(result.OrderId));
            Assert.That(world.Ai.LastProductionResult.Value.HadOpportunity, Is.False);
            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
        }
    }
}

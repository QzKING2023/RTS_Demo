using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasColossusCommandTests
    {
        const ushort Tank = 111, Engineer = 106, Scout = 113;
        static readonly int2 East = new(25, 10);
        static readonly int2 West = new(5, 10);

        sealed class Probe : IFactionDoctrine, IAtlasColossusPolicy
        {
            readonly AtlasColossusCommand command = new();
            AtlasSquadSnapshot snapshot;
            public Faction Faction => Faction.Atlas;
            public AtlasColossusCommandFrame Frame, Repeat;
            public AtlasColossusView View;
            public bool RepeatCallback;
            public int Calls;
            public Func<AtlasColossusView, AtlasColossusOrder[]> Issue =
                v => new[] { new AtlasColossusOrder(v, Tank), new AtlasColossusOrder(v, East) };

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                snapshot = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, 60), snapshot);
                Frame = command.Decide(context, snapshot, this);
                if (RepeatCallback) Repeat = command.Decide(context, snapshot, this);
            }

            public IReadOnlyList<AtlasColossusOrder> Headquarters(AtlasColossusView view)
            {
                Calls++;
                View = view;
                return Issue(view);
            }
        }

        static CombatTestWorld Start(Probe probe)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 3, 175, 122),
                CombatTestWorld.Funded(4, 37, 3, 175)
            }, 42, 22);
            world.Place(world.Units[1], 62, 42);
            world.EnableAi(73, 0);
            world.Ai.Registry.Register(probe);
            world.Ai.Update();
            return world;
        }

        static LandOrder March(CombatTestWorld world) =>
            world.Manager.GetComponentData<LandOrder>(world.Units[1]);

        static WorkOrder OnlyOrder(CombatTestWorld world)
        {
            Assert.AreEqual(1, world.Orders.Length);
            var order = world.Orders[0];
            Assert.AreEqual(WorkKind.Production, order.Kind);
            Assert.AreEqual(world.Manager.GetComponentData<SimId>(world.Units[1]).Value, order.ProducerId);
            Assert.AreEqual(Tank, order.UnitId);
            return order;
        }

        static void AssertInvestment(CombatTestWorld world, WorkOrder before)
        {
            var after = OnlyOrder(world);
            Assert.Positive(before.InvestedMass);
            Assert.Positive(before.InvestedEnergy);
            Assert.AreEqual(before.Id, after.Id);
            Assert.AreEqual(before.Id, world.Manager.GetComponentData<WorkAssignment>(world.Units[1]).OrderId);
            Assert.AreEqual(before.InvestedMass, after.InvestedMass);
            Assert.AreEqual(before.InvestedEnergy, after.InvestedEnergy);
            Assert.AreEqual(before.CompletedWork, after.CompletedWork);
            Assert.AreEqual(WorkStatus.Active, after.Status);
        }

        [Test]
        public void HeadquartersMovesAndProducesInOneDecision()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var frame = probe.Frame;
            Assert.AreEqual(typeof(Probe).FullName, frame.Selector);
            Assert.AreEqual(world.State.Tick + 1, frame.Tick);
            Assert.AreEqual(2, frame.Receipts.Count);
            Assert.AreEqual(7, probe.View.Products.Count);
            var order = OnlyOrder(world);
            Assert.Positive(order.Id);
            foreach (var receipt in frame.Receipts)
            {
                Assert.AreEqual(AtlasCommandLevel.Headquarters, receipt.Request.Source);
                Assert.AreEqual(frame.Tick, receipt.Request.Tick);
                Assert.AreEqual(AtlasCommandResult.Changed, receipt.Result);
                Assert.AreEqual(order.Id, receipt.OrderId);
            }
            Assert.IsTrue(world.Catalog.TryGetById(Tank, out var tank));
            Assert.AreEqual(new float2(tank.Combat.MassCost, tank.Combat.EnergyCost), frame.Receipts[0].Reserved);
            Assert.AreEqual(March(world), frame.Receipts[1].March);
            Assert.AreEqual(East, March(world).GoalCell);
            float start = world.Pose(1).Position.x;
            world.StepEconomy(15);
            Assert.Greater(world.Pose(1).Position.x, start);
            Assert.Positive(OnlyOrder(world).InvestedMass);
            CheckSharedBudget();
        }

        // 使用正式阵营策略，观察通用母厂在巨像开工、继续生产和转产时实际拿到的余额。
        static void CheckSharedBudget()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175, 108, 122, 109),
                CombatTestWorld.Funded(4, 38, 6, 175)
            }, 44, 22);
            world.Place(world.Units[1], 30, 14);
            world.Place(world.Units[2], 62, 42);
            world.EnableAi(73, 0);
            world.StepEconomy(15);
            var probe = new Probe();
            world.Ai.SetColossusPolicy(0, probe);
            int schedules = 0;
            float2 balance = default;
            world.Ai.SetProductionSchedule(0, (lines, available) =>
            {
                Assert.AreEqual(world.Manager.GetComponentData<SimId>(world.Units[1]).Value, lines.Single().FactoryId);
                schedules++;
                balance = available;
                return default;
            });

            void Check(int turn, ushort product, float progress)
            {
                var money = world.Economy[0];
                Assert.IsTrue(world.Catalog.TryGetById(product, out var definition));
                var cost = new float2(definition.Combat.MassCost, definition.Combat.EnergyCost);
                world.Ai.Update();
                Assert.AreEqual(turn, probe.Calls);
                Assert.AreEqual(turn, schedules);
                Assert.Less(math.distance(new float2(money.MassStored, money.EnergyStored) -
                    cost * (1 - progress), balance), .001f);
            }

            Check(1, Tank, 0);
            var frame = world.Ai.LastColossusCommand(0);
            Assert.AreEqual(world.Manager.GetComponentData<SimId>(world.Units[2]).Value, frame.Receipts[1].Member);
            Assert.AreEqual(East, world.Manager.GetComponentData<LandOrder>(world.Units[2]).GoalCell);
            probe.Issue = v => new[] { new AtlasColossusOrder(v, West) };
            world.StepEconomy(15);
            var paid = world.Orders[0];
            Assert.AreEqual(frame.Receipts[0].OrderId, paid.Id);
            Assert.Positive(paid.InvestedMass);
            Check(2, Tank, paid.Progress);
            Assert.AreEqual(West, world.Manager.GetComponentData<LandOrder>(world.Units[2]).GoalCell);

            world.Step(15);
            const ushort heavy = 102;
            Assert.IsTrue(world.Catalog.TryGetById(heavy, out var target));
            var retained = UniversalFactoryMath.QuoteRetool(paid, target, world.Economy[0].UsesEnergy);
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = paid.ProducerId, NewOrderId = 81, TargetModule = FactoryModuleKind.Land,
                TargetUnitId = heavy, ExitPosition = AtlasColossusFactory.BayExit(world.Pose(2), target.ChassisRadius)
            });
            probe.Issue = v => new[] { new AtlasColossusOrder(v, Tank), new AtlasColossusOrder(v, East) };
            Check(3, heavy, retained.Progress);
            Assert.AreEqual(AtlasCommandResult.Unavailable, world.Ai.LastColossusCommand(0).Receipts[0].Result);
            Assert.AreEqual(East, world.Manager.GetComponentData<LandOrder>(world.Units[2]).GoalCell);
            world.StepEconomy();
            Assert.AreEqual(WorkStatus.Canceled, world.Orders[0].Status);
            Assert.AreEqual(81u, world.Orders[1].Id);
            Assert.AreEqual(heavy, world.Orders[1].UnitId);
        }

        [Test]
        public void RedirectPreservesPaidOrderAndDeliversOnce()
        {
            var probe = new Probe();
            using var world = Start(probe);
            world.StepEconomy(15);
            var paid = OnlyOrder(world);
            probe.Issue = v => new[] { new AtlasColossusOrder(v, West) };
            world.Ai.Update();
            Assert.AreEqual(AtlasCommandResult.Changed, probe.Frame.Receipts.Single().Result);
            Assert.AreEqual(West, March(world).GoalCell);
            Assert.AreEqual(paid.Id, probe.View.Production.Value.Id);
            Assert.IsTrue(world.Catalog.TryGetById(Tank, out var tank));
            var stored = new float2(world.Economy[0].MassStored, world.Economy[0].EnergyStored);
            var unpaid = new float2(tank.Combat.MassCost, tank.Combat.EnergyCost) * (1 - paid.Progress);
            Assert.Less(math.distance(stored - unpaid, probe.View.Available), .001f);
            AssertInvestment(world, paid);

            uint prior = world.State.NextSimId;
            probe.Issue = _ => Array.Empty<AtlasColossusOrder>();
            world.StepEconomy(45);
            world.Ai.Update();
            var delivered = probe.Frame.Settled.Single();
            Assert.AreEqual(paid.Id, delivered.Id);
            Assert.AreEqual(WorkStatus.Complete, delivered.Status);
            Assert.Positive(delivered.DeliveredTick);
            Assert.AreEqual(prior + 1, delivered.DeliveredSimId);
            var unit = world.Find(delivered.DeliveredSimId);
            Assert.AreEqual(Tank, world.Manager.GetComponentData<UnitIdentity>(unit).UnitId);
            world.StepEconomy(30);
            world.Ai.Update();
            Assert.IsEmpty(probe.Frame.Settled);
            Assert.AreEqual(delivered.DeliveredSimId, world.State.NextSimId);
            Assert.AreEqual(delivered.DeliveredSimId, OnlyOrder(world).DeliveredSimId);
        }

        [Test]
        public void DuplicateAndSubordinateCommandsCannotOverride()
        {
            var probe = new Probe
            {
                RepeatCallback = true,
                Issue = v => new[]
                {
                    new AtlasColossusOrder(v, West, AtlasCommandLevel.Theater),
                    new AtlasColossusOrder(v, Scout, AtlasCommandLevel.Local),
                    new AtlasColossusOrder(v, East), new AtlasColossusOrder(v, Tank),
                    new AtlasColossusOrder(v, West), new AtlasColossusOrder(v, Scout)
                }
            };
            using var world = Start(probe);
            Assert.AreEqual(1, probe.Calls);
            Assert.AreEqual(AtlasCommandResult.Duplicate, probe.Repeat.Rejection);
            CollectionAssert.AreEqual(new[]
            {
                AtlasCommandResult.SkippedLevel, AtlasCommandResult.SkippedLevel,
                AtlasCommandResult.Changed, AtlasCommandResult.Changed,
                AtlasCommandResult.Duplicate, AtlasCommandResult.Duplicate
            }, probe.Frame.Receipts.Select(r => r.Result));
            var first = probe.View;
            var id = OnlyOrder(world).Id;
            Assert.AreEqual(East, March(world).GoalCell);
            world.StepEconomy(15);
            probe.Issue = v => new[]
            {
                new AtlasColossusOrder(first, West), new AtlasColossusOrder(first, Scout),
                new AtlasColossusOrder(v, West, AtlasCommandLevel.Local)
            };
            world.Ai.Update();
            Assert.AreNotEqual(first.Unit.Key.Version, probe.View.Unit.Key.Version);
            CollectionAssert.AreEqual(new[]
            {
                AtlasCommandResult.Stale, AtlasCommandResult.Stale, AtlasCommandResult.SkippedLevel
            }, probe.Frame.Receipts.Select(r => r.Result));
            Assert.AreEqual(East, March(world).GoalCell);
            Assert.AreEqual(id, OnlyOrder(world).Id);
            CheckChainAfterUnbinding();
        }

        sealed class ChainProbe : IFactionDoctrine, IAtlasCommandPolicy
        {
            readonly AtlasCommandChain chain = new();
            AtlasSquadSnapshot snapshot;
            public Faction Faction => Faction.Atlas;
            public IReadOnlyList<AtlasCommandReceipt> Receipts;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                snapshot = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, 60), snapshot);
                Receipts = chain.Decide(context, snapshot, this);
            }

            public int2 Headquarters(AtlasTheaterSummary theater) => West;

            public (uint Commander, int2 Target) Theater(int2 intent, IReadOnlyList<AtlasCommandSummary> reports,
                AtlasCommandSummary recipient) => (1, intent);

            public IReadOnlyList<AtlasMarchOrder> Local(int2 assignment, AtlasMarchAuthority authority,
                AtlasSquad squad) => new[]
            {
                new AtlasMarchOrder(authority, AtlasCommandAction.Change, assignment, AiObjectiveKind.Contest)
            };
        }

        static void CheckChainAfterUnbinding()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 3, 175, 122, Tank),
                CombatTestWorld.Funded(4, 37, 3, 175)
            }, 42, 22);
            world.Place(world.Units[1], 62, 42);
            world.Place(world.Units[2], 62, 58);
            world.EnableAi(73, 0);
            var chain = new ChainProbe();
            var probe = new Probe { Issue = v => new[] { new AtlasColossusOrder(v, East) } };
            world.Ai.Registry.Register(chain);
            world.Ai.SetColossusPolicy(0, probe);
            world.Ai.Update();
            uint giant = world.Manager.GetComponentData<SimId>(world.Units[1]).Value;
            uint tank = world.Manager.GetComponentData<SimId>(world.Units[2]).Value;
            Assert.AreEqual(tank, chain.Receipts.Single().Execution.Single().Member);
            Assert.AreEqual(giant, world.Ai.LastColossusCommand(0).Receipts.Single().Member);
            Assert.AreEqual(East, March(world).GoalCell);
            world.StepEconomy(15);
            world.Ai.SetColossusPolicy(0, null);
            world.Ai.Update();
            Assert.AreEqual(1, probe.Calls);
            Assert.IsNull(world.Ai.LastColossusCommand(0));
            var executed = chain.Receipts.SelectMany(r => r.Execution).Single(row => row.Member == giant);
            Assert.AreEqual(East, executed.Before.GoalCell);
            Assert.AreEqual(West, executed.After.GoalCell);
            Assert.AreEqual(West, March(world).GoalCell);
        }

        [Test]
        public void RejectedProductionLeavesMarchAndInvestmentIntact()
        {
            var probe = new Probe();
            using var world = Start(probe);
            world.StepEconomy(15);
            var march = March(world);
            var paid = OnlyOrder(world);
            probe.Issue = v => new[] { new AtlasColossusOrder(v, Engineer) };
            world.Ai.Update();
            var rejected = probe.Frame.Receipts.Single();
            Assert.AreEqual(AtlasCommandResult.InvalidTarget, rejected.Result);
            Assert.AreEqual(float2.zero, rejected.Reserved);
            Assert.AreEqual(march, March(world));
            Assert.AreEqual(paid.Id, rejected.OrderId);
            AssertInvestment(world, paid);

            // 只推进战斗到下一次决策，保持这笔一秒完工的订单仍在生产。
            world.Step(15);
            probe.Issue = v => new[] { new AtlasColossusOrder(v, Scout), new AtlasColossusOrder(v, West) };
            world.Ai.Update();
            Assert.AreEqual(AtlasCommandResult.Unavailable, probe.Frame.Receipts[0].Result);
            Assert.AreEqual(AtlasCommandResult.Changed, probe.Frame.Receipts[1].Result);
            Assert.AreEqual(West, March(world).GoalCell);
            AssertInvestment(world, paid);
        }
    }
}

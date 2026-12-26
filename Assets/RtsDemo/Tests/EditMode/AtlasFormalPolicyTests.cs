using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFormalPolicyTests
    {
        sealed class ProductionChoice : IAtlasProductionPolicy
        {
            readonly ushort product;
            internal int Calls;
            internal AtlasProductionView Input;

            internal ProductionChoice(ushort product) => this.product = product;

            public ushort Choose(in AtlasProductionView view)
            {
                Calls++;
                Input = view;
                return product;
            }
        }

        [Test]
        public void ProductionPolicyControlsOnlyEligibleLine()
        {
            const uint factory = 2, otherFactory = 6;
            CombatTestWorld Start(ushort hidden = 111, bool both = false)
            {
                var world = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 4, 6, 175, 108, 106, 109),
                    CombatTestWorld.Funded(4, 38, 6, 175, 108, 106, 109, hidden)
                }, width: 44, height: 16);
                world.Place(world.Units[1], 30, 14);
                world.Place(world.Units[5], 146, 14);
                world.EnableAi(17, both ? new byte[] { 0, 4 } : new byte[] { 0 });
                world.Manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
                world.Manager.AddBuffer<AtlasFactoryDecision>(world.Match);
                world.Manager.AddBuffer<AtlasFactoryOption>(world.Match);
                return world;
            }

            FactoryRetoolCommand[] Commands(CombatTestWorld world) =>
                world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).AsNativeArray().ToArray();

            void CheckOrder(WorkOrder order, AtlasProductionResult result)
            {
                Assert.That(order.SeatIndex, Is.EqualTo(result.Seat));
                Assert.That(order.ProducerId, Is.EqualTo(result.FactoryId));
                Assert.That(order.Id, Is.EqualTo(result.OrderId));
                Assert.That(order.Kind, Is.EqualTo(WorkKind.Production));
                Assert.That(order.UnitId, Is.EqualTo(result.Selected));
            }

            AtlasProductionView Run(ushort product, AtlasProductionStatus expected, ushort hidden = 111)
            {
                using var world = Start(hidden);
                var policy = new ProductionChoice(product);
                world.Ai.SetProductionPolicy(0, factory, policy);
                Assert.That(Commands(world), Is.Empty);
                world.Ai.Update();
                var result = world.Ai.LastProductionResult.Value;
                Assert.That(result.Seat, Is.Zero);
                Assert.That(result.FactoryId, Is.EqualTo(factory));
                Assert.That(result.Tick, Is.EqualTo(1));
                Assert.That(result.Source, Is.EqualTo(typeof(ProductionChoice).FullName));
                Assert.That(result.HadOpportunity, Is.True);
                Assert.That(result.Status, Is.EqualTo(expected));
                Assert.That(policy.Calls, Is.EqualTo(1));
                Assert.That(result.Selected, Is.EqualTo(product));
                CollectionAssert.AreEqual(new ushort[] { 111, 113, 123, 124 }, policy.Input.Candidates);
                CollectionAssert.AreEqual(policy.Input.Candidates, result.Candidates);
                var submitted = expected == AtlasProductionStatus.Submitted;
                var commands = Commands(world);
                Assert.That(commands.Length, Is.EqualTo(submitted ? 1 : 0));
                var decisions = world.Manager.GetBuffer<AtlasFactoryDecision>(world.Match);
                Assert.That(decisions.Length, Is.EqualTo(commands.Length));
                if (submitted)
                {
                    Assert.That(result.OrderId, Is.Positive);
                    Assert.That(commands[0].NewOrderId, Is.EqualTo(result.OrderId));
                    Assert.That(commands[0].FactorySimId, Is.EqualTo(factory));
                    Assert.That(commands[0].TargetUnitId, Is.EqualTo(product));
                    Assert.That(decisions[0].Command, Is.EqualTo(commands[0]));
                    Assert.That(world.Catalog.TryGetById(product, out var unit), Is.True);
                    Assert.That(result.Reserved, Is.EqualTo(new float2(unit.Combat.MassCost, unit.Combat.EnergyCost)));
                }
                else
                {
                    Assert.That(result.OrderId, Is.Zero);
                    Assert.That(result.Reserved, Is.EqualTo(float2.zero));
                }

                world.StepEconomy();
                var receipts = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match);
                Assert.That(receipts.Length, Is.EqualTo(commands.Length));
                var jobs = world.Orders.AsNativeArray().ToArray().Where(o => o.ProducerId == factory).ToArray();
                Assert.That(jobs.Length, Is.EqualTo(commands.Length));
                if (submitted)
                {
                    Assert.That(receipts[0].Tick, Is.EqualTo(result.Tick));
                    Assert.That(receipts[0].Command, Is.EqualTo(commands[0]));
                    Assert.That(receipts[0].Rejection, Is.EqualTo(FactoryRetoolRejection.None));
                    CheckOrder(receipts[0].Order, result);
                    CheckOrder(jobs[0], result);
                    Assert.That(jobs[0].Status, Is.EqualTo(WorkStatus.Active));
                    world.StepEconomy(14);
                    world.Ai.Update();
                    var busy = world.Ai.LastProductionResult.Value;
                    Assert.That(busy.Status, Is.EqualTo(AtlasProductionStatus.Occupied));
                    Assert.That(busy.HadOpportunity, Is.False);
                    Assert.That(policy.Calls, Is.EqualTo(1));
                    Assert.That(Commands(world), Is.Empty);
                    CheckOrder(world.Orders.AsNativeArray().ToArray().Single(o => o.ProducerId == factory), result);
                }
                return policy.Input;
            }

            var tank = Run(111, AtlasProductionStatus.Submitted);
            var scout = Run(113, AtlasProductionStatus.Submitted);
            CollectionAssert.AreEqual(tank.Candidates, scout.Candidates);
            Run(0, AtlasProductionStatus.Waiting);
            Run(ushort.MaxValue, AtlasProductionStatus.Rejected);
            var changed = Run(111, AtlasProductionStatus.Submitted, hidden: 113);
            CollectionAssert.AreEqual(tank.Candidates, changed.Candidates);
            Assert.That((changed.MassGeneration, changed.EnergyGeneration, changed.MassSpent, changed.EnergySpent,
                    changed.MassStored, changed.EnergyStored, changed.Tier, changed.Module),
                Is.EqualTo((tank.MassGeneration, tank.EnergyGeneration, tank.MassSpent, tank.EnergySpent,
                    tank.MassStored, tank.EnergyStored, tank.Tier, tank.Module)));

            foreach (bool upgrade in new[] { true, false })
            {
                using var world = Start();
                var policy = new ProductionChoice(0);
                world.Ai.SetProductionPolicy(0, factory, policy);
                var prior = upgrade
                    ? new FactoryRetoolCommand { FactorySimId = factory, NewOrderId = 81, UpgradeBaseTier = TechTier.T2 }
                    : new FactoryRetoolCommand { FactorySimId = otherFactory, NewOrderId = 82,
                        TargetUnitId = 113, TargetModule = FactoryModuleKind.Land, ExitPosition = new float2(130, 14) };
                world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(prior);
                world.Ai.Update();
                var result = world.Ai.LastProductionResult.Value;
                Assert.That(result.Status, Is.EqualTo(upgrade ? AtlasProductionStatus.UpgradePending : AtlasProductionStatus.Waiting));
                Assert.That(result.HadOpportunity, Is.EqualTo(!upgrade));
                Assert.That(policy.Calls, Is.EqualTo(upgrade ? 0 : 1));
                Assert.That(result.OrderId, Is.Zero);
                Assert.That(result.Reserved, Is.EqualTo(float2.zero));
                CollectionAssert.AreEqual(new[] { prior }, Commands(world));
            }

            using var baseline = Start(both: true);
            baseline.Ai.Update();
            var normal = Commands(baseline);
            using var bound = Start(both: true);
            var wait = new ProductionChoice(0);
            bound.Ai.SetProductionPolicy(0, factory, wait);
            bound.Ai.Update();
            Assert.That(Commands(bound).Single().TargetUnitId,
                Is.EqualTo(normal.Single(x => x.FactorySimId == otherFactory).TargetUnitId));
            Assert.That(Commands(bound).Single().FactorySimId, Is.EqualTo(otherFactory));
            bound.Ai.SetProductionPolicy(0, factory, null);
            bound.StepEconomy(15);
            bound.Ai.Update();
            Assert.That(wait.Calls, Is.EqualTo(1));
            Assert.That(bound.Ai.LastProductionResult, Is.Null);
            Assert.That(Commands(bound).Single(x => x.FactorySimId == factory).TargetUnitId,
                Is.EqualTo(normal.Single(x => x.FactorySimId == factory).TargetUnitId));
        }

        static void Report(CombatTestWorld world, int index, int x, IntelMask mask = IntelMask.Optical)
        {
            world.Manager.SetComponentData(world.Units[index], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = mask, Position = new float2(x * 4 + 2, 26) }
            });
        }

        static LandOrder Order(CombatTestWorld world, int index) =>
            world.Manager.GetComponentData<LandOrder>(world.Units[index]);

        [Test]
        public void LoneTankAdvancesOnVisibleCoreImmediately()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 175, 111),
                CombatTestWorld.Funded(4, 32, 6, 175)
            }, width: 40, height: 14);
            world.EnableAi(17, 0);
            Report(world, 2, 32);
            world.Ai.Update();

            var order = Order(world, 1);
            Assert.That(order.HasGoal, Is.True);
            Assert.That(order.GoalCell, Is.EqualTo(new int2(32, 6)));
            Assert.That(order.FocusVisibleCore, Is.True);
            foreach (var entry in world.Events)
                Assert.That(entry.EventKind, Is.Not.EqualTo(AiEventKind.TacticalAssignment));
        }

        [Test]
        public void TankSkipsIsolatedCoreForReachableEnemy()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 175, 111),
                CombatTestWorld.Funded(4, 30, 6, 175, 111)
            }, width: 40, height: 14,
                terrain: (x, y) => new MapCell(x >= 20 && x <= 26 ? ElevationTier.Seabed : ElevationTier.Plains));
            world.EnableAi(17, 0);
            world.Place(world.Units[1], 70, 26);
            world.Place(world.Units[3], 34, 26);
            Report(world, 2, 30);
            Report(world, 3, 8);
            world.Ai.Update();

            var order = Order(world, 1);
            Assert.That(order.HasGoal, Is.True);
            Assert.That(order.GoalCell, Is.EqualTo(new int2(8, 6)));
            Assert.That(order.FocusVisibleCore, Is.False);
        }

        [TestCase(true)]
        [TestCase(false)]
        public void OnlyNearbyOwnerReturnsWhileAllyAndDistantTankAdvance(bool controlAlly)
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 175, 111, 111),
                CombatTestWorld.Funded(1, 18, 6, 175, 111),
                CombatTestWorld.Funded(4, 37, 6, 175, 111),
                CombatTestWorld.Funded(5, 37, 12, 175)
            }, width: 42, height: 18);
            world.EnableAi(17, controlAlly ? new byte[] { 0, 1 } : new byte[] { 0 });
            world.Place(world.Units[1], 42, 26);
            world.Place(world.Units[2], 90, 26);
            world.Place(world.Units[4], 34, 26);
            world.Place(world.Units[6], 22, 26);
            var standingOrder = new LandOrder { HasGoal = true, GoalCell = new int2(9, 12) };
            world.Manager.SetComponentData(world.Units[4], standingOrder);
            AtlasTacticalTrace.Attach(world.Manager, world.Match);
            Report(world, 5, 37);
            Report(world, 6, 5);
            world.Ai.Update();

            var moves = world.Events.Where(e => e.EventKind == AiEventKind.ObjectiveAssigned).ToArray();
            void Expect(int index, byte seat, int goal, AiObjectiveKind objective)
            {
                var actor = world.Manager.GetComponentData<SimId>(world.Units[index]).Value;
                var move = moves.Single(e => e.ActorSimId == actor);
                Assert.That(move.SeatIndex, Is.EqualTo(seat));
                Assert.That(move.Objective, Is.EqualTo(objective));
                Assert.That(move.TargetCell, Is.EqualTo(new int2(goal, 6)));
                var command = Order(world, index);
                Assert.That(command.HasGoal, Is.True);
                Assert.That(command.GoalCell, Is.EqualTo(move.TargetCell));
            }

            Expect(1, 0, 5, AiObjectiveKind.Defend);
            Expect(2, 0, 37, AiObjectiveKind.Assault);
            if (controlAlly) Expect(4, 1, 37, AiObjectiveKind.Assault);
            else Assert.That(Order(world, 4), Is.EqualTo(standingOrder));
            Assert.That(moves.Length, Is.EqualTo(controlAlly ? 3 : 2));
            Assert.That(world.Manager.GetBuffer<AtlasSupportEvent>(world.Match).Length, Is.Zero);
            foreach (var entry in world.Events)
                Assert.That(entry.EventKind, Is.Not.EqualTo(AiEventKind.Support));
        }

        [Test]
        public void AlliedEngineersCanBothRequestTheSamePublicDepositBeforeSettlement()
        {
            var deposit = new int2(14, 8);
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 4, 175, 106),
                CombatTestWorld.Funded(1, 4, 14, 175, 106),
                CombatTestWorld.Funded(4, 37, 4, 175),
                CombatTestWorld.Funded(5, 37, 14, 175)
            }, 42, 20, deposits: new[] { deposit });
            world.EnableAi(17, 0, 1);
            world.Place(world.Units[1], 50, 34);
            world.Place(world.Units[3], 66, 34);

            // 两名工程兵均已到场。首笔付款前，队友的私人订单不能占用公共矿点。
            world.Ai.Update();
            var requests = world.Orders.AsNativeArray().ToArray()
                .Where(o => o.Kind == WorkKind.Construction && o.UnitId == 107).ToArray();
            Assert.That(requests.Select(o => o.SeatIndex), Is.EquivalentTo(new byte[] { 0, 1 }));
            foreach (var order in requests)
            {
                var worker = world.Units[order.SeatIndex == 0 ? 1 : 3];
                Assert.That(order.ProducerId, Is.EqualTo(world.Manager.GetComponentData<SimId>(worker).Value));
                Assert.That(order.Position, Is.EqualTo(new float2(58, 34)));
                Assert.That(order.HasInvestment, Is.False);
            }
        }

        [Test]
        public void RadarOrderDoesNotDependOnHiddenCoreIdentity()
        {
            foreach (int emitter in new[] { 2, 3 })
            {
                using var world = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 3, 6, 175, 111),
                    CombatTestWorld.Funded(4, 32, 6, 175, 111)
                }, width: 40, height: 14);
                world.EnableAi(17, 0);
                Report(world, emitter, 24, IntelMask.Radar);
                world.Ai.Update();

                var order = Order(world, 1);
                Assert.That(order.HasGoal, Is.True);
                Assert.That(order.GoalCell, Is.EqualTo(new int2(24, 6)));
                Assert.That(order.FocusVisibleCore, Is.False);
                Assert.That(world.Manager.GetComponentData<ContactTargetingRules>(world.Match).AnonymousTieSeats,
                    Is.EqualTo(1));
            }
        }

        [Test]
        public void TwoFactoriesKeepTheirOwnOrdersWhileEngineersExpandWithoutEscorts()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175, 108, 108, 106, 106, 109, 109),
                CombatTestWorld.Funded(4, 38, 6, 175)
            }, width: 44, height: 16, deposits: new[] { new int2(16, 4), new int2(16, 9) });
            world.Place(world.Units[1], 30, 14);
            world.Place(world.Units[2], 30, 38);
            world.EnableAi(17, 0);
            world.StepAiFull();

            // 无护卫、无采矿收入。两座母厂仍可开工，工程兵也能同时出发。
            var orders = new System.Collections.Generic.Dictionary<uint, uint>();
            foreach (var job in world.Orders)
            {
                if (job.Kind != WorkKind.Production) continue;
                Assert.That(AtlasBuilding.IsEngineer(job.UnitId), Is.False);
                Assert.That(job.Status, Is.EqualTo(WorkStatus.Active));
                orders.Add(job.ProducerId, job.Id);
            }
            CollectionAssert.AreEquivalent(new uint[] { 2, 3 }, orders.Keys);
            foreach (int index in new[] { 3, 4 })
                Assert.That(world.Manager.GetComponentData<LandOrder>(world.Units[index]).HasGoal, Is.True);

            world.StepEconomy(14);
            world.StepAiFull();
            int retained = 0;
            foreach (var job in world.Orders)
            {
                if (job.Kind != WorkKind.Production) continue;
                Assert.That(job.Id, Is.EqualTo(orders[job.ProducerId]));
                Assert.That(job.InvestedMass, Is.Positive);
                retained++;
            }
            Assert.That(retained, Is.EqualTo(2));
            foreach (var action in world.Events)
                Assert.That(action.EventKind is AiEventKind.TierRequested or AiEventKind.FactoryRetooled or
                    AiEventKind.MineExpansionDeferred, Is.False);
        }

        [Test]
        public void PublicDepositsFollowMapOrderWithoutSightOrDiscoveryEvents()
        {
            var far = new int2(24, 5);
            var near = new int2(9, 3);
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 106),
                CombatTestWorld.Funded(4, 33, 3, 175)
            }, width: 40, deposits: new[] { far, near, far });
            var cells = new System.Collections.Generic.List<int2>();
            IntelQuery.CollectDeposits(ref world.Map, cells);
            CollectionAssert.AreEqual(new[] { far, near }, cells);
            Assert.That(world.Map.PossibleStarts.Length, Is.Zero);

            world.EnableAi(17, 0);
            var observer = new DepositExpansionTests.MineObserver();
            world.Ai.Registry.Register(observer);
            world.Ai.Update();
            CollectionAssert.AreEqual(new[] { near, far }, observer.Candidates.ConvertAll(x => x.cell));
            CollectionAssert.DoesNotContain(observer.VisibleDeposits, far);
            foreach (var decision in world.Events)
                Assert.That(decision.EventKind, Is.Not.EqualTo(AiEventKind.DepositDiscovered));
        }

        [Test]
        public void FormalFactoryCannotBeOverriddenOrUpgradedPastTierThree()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108, 106),
                CombatTestWorld.Funded(4, 13, 3)
            });
            var manager = world.Manager;
            var factory = world.Units[1];
            world.Place(factory, 22, 14);
            var identity = manager.GetComponentData<UnitIdentity>(factory);
            identity.Tier = TechTier.T3;
            manager.SetComponentData(factory, identity);
            var line = manager.GetComponentData<UniversalFactoryState>(factory);
            line.BaseTier = TechTier.T3;
            manager.SetComponentData(factory, line);
            world.EnableAi(17, 0);
            manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            manager.AddBuffer<AtlasFactoryDecision>(world.Match);
            manager.AddBuffer<AtlasFactoryOption>(world.Match);

            // 旧实验不得向正式对局注入另一套选项，连受理记录也不应提前挂上。
            Assert.Throws<InvalidOperationException>(() => AtlasFirstOrders.Attach(manager, world.Match,
                "archived", FirstOrderPolicy.UpgradeT2, 1, 0, 2));
            Assert.That(manager.HasBuffer<FactoryRetoolReceipt>(world.Match), Is.False);
            world.Ai.Update();
            var decisions = manager.GetBuffer<AtlasFactoryDecision>(world.Match);
            Assert.That(decisions.Length, Is.EqualTo(1));
            var decision = decisions[0];
            Assert.That(decision.CandidateCount, Is.Positive);
            var options = manager.GetBuffer<AtlasFactoryOption>(world.Match);
            for (int i = 0; i < decision.CandidateCount; i++)
            {
                var candidate = options[decision.Start + i];
                Assert.That(candidate.Action, Is.Not.EqualTo(AtlasFactoryAction.Upgrade));
                Assert.That(candidate.Product, Is.Not.EqualTo(122));
            }
        }
    }
}

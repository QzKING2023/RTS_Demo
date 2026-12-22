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

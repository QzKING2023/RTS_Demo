using System;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFormalPolicyTests
    {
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

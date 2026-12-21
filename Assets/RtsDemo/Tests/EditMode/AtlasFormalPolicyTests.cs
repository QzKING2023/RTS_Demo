using System;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;

namespace RtsDemo.Tests
{
    public class AtlasFormalPolicyTests
    {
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

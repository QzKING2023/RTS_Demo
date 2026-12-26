using System;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasLocalEnvironmentTests
    {
        readonly MatchLaunchConfig config = MatchLaunchConfig.CreateAtlasDuel(17);
        EntityManager manager;
        Entity match;
        WorkOrder[] orders;
        uint releasedTick;

        // 沿用生产记录判例的真实开局，让第一刻就有一座可用的陆军母厂。
        AtlasLocalEnvironment Create(bool destroyEnemyCore = false) => new(1, (runtime, launch, entities) =>
        {
            runtime.Launch(launch, CombatTestWorld.Blueprint(44, 16, null, null), new MatchSetup
            {
                Seed = launch.Seed,
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 4, 6, 175, 108, 106, 109),
                    CombatTestWorld.Funded(4, 38, 6, 175, 108, 106, 109, 111)
                }
            });
            orders = null;
            manager = entities;
            match = runtime.Match;
            using var query = manager.CreateEntityQuery(typeof(SimId));
            using var units = query.ToEntityArray(Allocator.Temp);
            foreach (var unit in units)
            {
                uint id = manager.GetComponentData<SimId>(unit).Value;
                if (id == 5 && destroyEnemyCore) manager.SetComponentData(unit, new Health());
                if (id != 2 && id != 6) continue;
                var pose = manager.GetComponentData<UnitPose>(unit);
                pose.Position = new float2(id == 2 ? 30 : 146, 14);
                manager.SetComponentData(unit, pose);
            }
            runtime.Releasing += () =>
            {
                releasedTick = manager.GetComponentData<MatchState>(match).Tick;
                orders = manager.GetBuffer<WorkOrder>(match, true).AsNativeArray().ToArray()
                    .Where(order => order.ProducerId == 2).ToArray();
            };
        });

        void AssertBeforeProduction()
        {
            Assert.That(manager.GetComponentData<MatchState>(match).Tick, Is.Zero);
            foreach (var cmd in manager.GetBuffer<FactoryRetoolCommand>(match, true))
                Assert.That(cmd.FactorySimId, Is.Not.EqualTo(2));
            foreach (var order in manager.GetBuffer<WorkOrder>(match, true))
                Assert.That(order.ProducerId, Is.Not.EqualTo(2));
        }

        const uint OpeningLimit = 180 * MatchState.TickRate;

        static void AssertOpening(AtlasLocalEnvironment.Result result, FactoryModuleKind expected)
        {
            var trace = result.Trace;
            string details = $"第 {result.Tick} 刻，已部署母厂 {trace.DeployedFactory}，AI 绑定母厂 {trace.BoundFactory}，" +
                $"部署时挂件 {trace.Module}，有合法候选的机会 {trace.Opportunities} 次，最近决策状态 {trace.LastStatus}。";
            Assert.That(result.Tick, Is.EqualTo(OpeningLimit), details);
            Assert.That(result.Truncated, Is.True, details);
            // 两席各以核心和工程兵开局，母厂必须是后来生成的实体。
            Assert.That(trace.DeployedFactory, Is.GreaterThan(4u), details);
            Assert.That(trace.BoundFactory, Is.EqualTo(trace.DeployedFactory), details);
            Assert.That(trace.Module, Is.EqualTo(expected), details);
            Assert.That(trace.Opportunities > 0, Is.EqualTo(expected == FactoryModuleKind.Land), details);
            Assert.That(result.Steps, Is.EqualTo(trace.Opportunities), details);
        }

        [Test]
        public void SeededDuelBindsAirFactoryWithoutLandOpportunity()
        {
            var env = new AtlasLocalEnvironment(OpeningLimit);
            var result = env.Reset(MatchLaunchConfig.CreateAtlasDuel(17), 0, 0,
                d => env.Step(d.Episode, d.Step, 0));
            AssertOpening(result, FactoryModuleKind.Air);
            Assert.That(result.Steps, Is.Zero);
        }

        [Test]
        public void StandardDuelBindsLandFactoryAndReceivesDecision()
        {
            var launch = MatchLaunchConfig.CreateAtlasDuel(17);
            launch.SetSeatProfileMode(0, AtlasProfileMode.Standard);
            var env = new AtlasLocalEnvironment(OpeningLimit);
            uint factory = 0;
            var result = env.Reset(launch, 0, 0, d =>
            {
                if (d.Step == 1)
                {
                    Assert.That(d.Input.Tier, Is.EqualTo(TechTier.T1));
                    Assert.That(d.Input.Module, Is.EqualTo(FactoryModuleKind.Land));
                    factory = d.FactoryId;
                }
                Assert.That(d.FactoryId, Is.EqualTo(factory));
                Assert.That(env.Step(d.Episode, d.Step, d.Input.Candidates[0]), Is.True);
            });
            AssertOpening(result, FactoryModuleKind.Land);
            Assert.That(result.Steps, Is.Positive);
            Assert.That(factory, Is.EqualTo(result.Trace.BoundFactory));
        }

        [Test]
        public void ExplicitEnemyFactoryDoesNotFallBackToOwnFactory()
        {
            var env = Create();
            var result = env.Reset(config, 0, 6, _ => Assert.Fail("不能接管另一席的母厂或改绑本席。"));
            Assert.That(result.Steps, Is.Zero);
        }

        [Test]
        public void NullCallbackDoesNotConsumeEpisode()
        {
            var env = Create();
            Assert.Throws<ArgumentNullException>(() => env.Reset(config, 0, 0, null));
            var result = env.Reset(config, 0, 0, d =>
            {
                Assert.That(d.FactoryId, Is.EqualTo(2u));
                Assert.That(env.Step(d.Episode, d.Step, 0), Is.True);
            });
            Assert.That(result.Episode, Is.EqualTo(1));
            Assert.That(result.Steps, Is.EqualTo(1));
        }

        [Test]
        public void FirstDecisionDefersOneTankOrderAndRejectsRetries()
        {
            var env = Create();
            var result = env.Reset(config, 0, 2, decision =>
            {
                AssertBeforeProduction();
                Assert.That(decision.FactoryId, Is.EqualTo(2u));
                Assert.That(decision.Input.Candidates, Does.Contain((ushort)111));
                Assert.That(env.Step(decision.Episode, decision.Step + 1, 113), Is.False);
                Assert.That(env.Step(decision.Episode, decision.Step, 111), Is.True);
                Assert.That(env.Step(decision.Episode, decision.Step, 113), Is.False);
                Assert.That(env.Step(decision.Episode, decision.Step, 113), Is.False);
                AssertBeforeProduction();
            });
            Assert.That(result.Steps, Is.EqualTo(1));
            Assert.That(result.Tick, Is.EqualTo(1));
            Assert.That(result.Truncated, Is.True);
            Assert.That(result.Terminated, Is.False);
            Assert.That(env.Step(result.Episode, result.Steps, 111), Is.False);
            Assert.That(orders.Single().UnitId, Is.EqualTo(111));
        }

        [Test]
        public void ResetRejectsPreviousEpisodeAndAcceptsExplicitWait()
        {
            var env = Create();
            AtlasLocalEnvironment.Decision first = default;
            var previous = env.Reset(config, 0, 2, d =>
            {
                first = d;
                Assert.That(env.Step(d.Episode, d.Step, 111), Is.True);
            });
            var current = env.Reset(config, 0, 2, d =>
            {
                Assert.That(d.Step, Is.EqualTo(first.Step));
                Assert.That(d.Input.Candidates, Is.EqualTo(first.Input.Candidates));
                Assert.That(env.Step(first.Episode, first.Step, 111), Is.False);
                Assert.That(env.Step(d.Episode, d.Step, 0), Is.True);
            });
            Assert.That(current.Episode, Is.GreaterThan(previous.Episode));
            Assert.That(current.Steps, Is.EqualTo(1));
            Assert.That(orders, Is.Empty);
        }

        [Test]
        public void MissingReplyAbortsBeforeEconomyAndReleasesWorld()
        {
            var env = Create();
            Assert.Throws<InvalidOperationException>(() => env.Reset(config, 0, 2, d =>
            {
                Assert.Throws<InvalidOperationException>(() => env.Reset(config, 0, 2, null));
                Assert.That(env.Step(d.Episode, d.Step + 1, 111), Is.False);
            }));
            Assert.That(releasedTick, Is.Zero);
            Assert.That(orders, Is.Empty);
            var next = env.Reset(config, 0, 2, d => env.Step(d.Episode, d.Step, 111));
            Assert.That(next.Tick, Is.EqualTo(1));
            Assert.That(orders.Single().UnitId, Is.EqualTo(111));
        }

        [Test]
        public void CallbackFailureDiscardsAcceptedReply()
        {
            var env = Create();
            var failure = new ApplicationException("决策回调失败");
            var error = Assert.Throws<ApplicationException>(() => env.Reset(config, 0, 2, d =>
            {
                Assert.That(env.Step(d.Episode, d.Step, 111), Is.True);
                throw failure;
            }));
            Assert.That(error, Is.SameAs(failure));
            Assert.That(releasedTick, Is.Zero);
            Assert.That(orders, Is.Empty);
        }

        [Test]
        public void CoreLossOnTickLimitTerminatesWithoutTruncation()
        {
            var env = Create(destroyEnemyCore: true);
            var result = env.Reset(config, 0, 2, d => env.Step(d.Episode, d.Step, 0));
            Assert.That(result.Tick, Is.EqualTo(1));
            Assert.That(result.Terminated, Is.True);
            Assert.That(result.Truncated, Is.False);
        }
    }
}

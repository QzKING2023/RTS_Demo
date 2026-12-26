#if UNITY_EDITOR_WIN
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using Probe = RtsDemo.Presentation.AtlasPythonStep.Probe;

namespace RtsDemo.Tests
{
    public class AtlasPythonStepTests
    {
        readonly MatchLaunchConfig config = MatchLaunchConfig.CreateAtlasDuel(17);
        AtlasPythonStep session;
        WorkOrder[] orders;
        uint releasedTick;

        [SetUp]
        public void Open()
        {
            session = new AtlasPythonStep(new AtlasLocalEnvironment(1, Launch));
        }

        void Launch(SpectatorMatchRuntime runtime, MatchLaunchConfig launch, EntityManager manager)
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
            var match = runtime.Match;
            using var query = manager.CreateEntityQuery(typeof(SimId));
            using var units = query.ToEntityArray(Allocator.Temp);
            foreach (var unit in units)
            {
                uint id = manager.GetComponentData<SimId>(unit).Value;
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
        }

        void AssertOrder()
        {
            var result = session.Reset(config, 0, 2);
            Assert.That(result.Steps, Is.EqualTo(1));
            Assert.That(result.Tick, Is.EqualTo(1u));
            Assert.That(result.Trace.LastStatus, Is.EqualTo(AtlasProductionStatus.Submitted));
            Assert.That(orders.Single().UnitId, Is.EqualTo(111));
        }

        void AssertAbort<T>(Probe probe, byte[] replay = null) where T : Exception
        {
            releasedTick = uint.MaxValue;
            orders = null;
            Process interpreter = null;
            try
            {
                Assert.Throws<T>(() => session.Reset(config, 0, 2, probe, replay, started: pid =>
                {
                    interpreter = Process.GetProcessById(pid);
                    // 退出前取得句柄，避免只检查虚拟环境启动器或复用后的进程号。
                    _ = interpreter.Handle;
                }), probe.ToString());
                Assert.That(interpreter.HasExited, Is.True, probe.ToString());
            }
            finally
            {
                interpreter?.Dispose();
            }
            Assert.That(releasedTick, Is.Zero, probe.ToString());
            Assert.That(orders, Is.Empty, probe.ToString());
        }

        [Test]
        public void PythonRepliesDriveRealOrders()
        {
            AssertOrder();
            var wait = session.Reset(config, 0, 2, Probe.Wait);
            Assert.That(wait.Steps, Is.EqualTo(1));
            Assert.That(wait.Trace.LastStatus, Is.EqualTo(AtlasProductionStatus.Waiting));
            Assert.That(orders, Is.Empty);
        }

        [Test]
        public void WrongEpisodeSeatOrStepAborts()
        {
            foreach (var probe in new[] { Probe.Episode, Probe.Seat, Probe.Step, Probe.Factory })
                AssertAbort<InvalidDataException>(probe);
            AssertOrder();
        }

        [Test]
        public void DisconnectAndTimeoutAbort()
        {
            AssertAbort<EndOfStreamException>(Probe.Disconnect);
            AssertAbort<TimeoutException>(Probe.Timeout);
            AssertOrder();
        }

        [Test]
        public void ResetRejectsLateReply()
        {
            byte[] prior = null;
            var first = session.Reset(config, 0, 2, Probe.Normal, capture: bytes => prior = bytes);
            Assert.That(orders.Single().UnitId, Is.EqualTo(111));
            AssertAbort<InvalidDataException>(Probe.Replay, prior);
            var next = session.Reset(config, 0, 2, Probe.Wait);
            Assert.That(next.Episode, Is.EqualTo(first.Episode + 2));
            Assert.That(next.Steps, Is.EqualTo(1));
            Assert.That(orders, Is.Empty);
        }

        [Test]
        public void MalformedVersionAndIllegalActionAbort()
        {
            AssertAbort<InvalidDataException>(Probe.Version);
            AssertAbort<InvalidDataException>(Probe.Illegal);
            AssertOrder();
        }
    }
}
#endif

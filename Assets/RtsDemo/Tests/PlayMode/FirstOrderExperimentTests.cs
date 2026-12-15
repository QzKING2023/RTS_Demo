#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace RtsDemo.Tests.PlayMode
{
    public class FirstOrderExperimentTests
    {
        static string Argument(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, name);
            if (index < 0) return null;
            if (index + 1 >= args.Length || args[index + 1].StartsWith("-"))
                throw new ArgumentException($"Missing path for {name}.");
            return args[index + 1];
        }

        [UnityTest, Timeout(1200000)]
        public IEnumerator ReproduceDiagnostic()
        {
            string config = Argument("-rts03aConfig");
            string directory = Argument("-rts03aOutput");
            if (config == null && directory == null)
                Assert.Ignore("Use -rts03aConfig and -rts03aOutput for the full eight-run diagnostic.");
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null));
            using var game = new FixedEngagement();
            yield return null;
            FirstOrderDiagnostic.Run(game, config, directory);
            var result = JsonUtility.FromJson<FirstOrderDiagnostic>(File.ReadAllText(Path.Combine(directory, "summary.json")));
            Assert.That(result.Preference, Is.Not.EqualTo("Invalid"), string.Join("\n", result.Errors));
            Assert.That(result.Branches, Has.Count.EqualTo(4));
            Assert.That(result.Observation.Candidates, Has.Count.EqualTo(2));
            Assert.That(result.Branches.All(b => b.SpectatorSha256 == b.BatchSha256), Is.True);
            if (result.Configuration.NeedsTarget)
            {
                var produce = result.Branches.Single(b => b.Policy == "Produce111");
                var upgrade = result.Branches.Single(b => b.Policy == "UpgradeT2");
                Assert.That(result.CommandsBefore, Is.EqualTo(16));
                Assert.That(result.Observation.Candidates[1].Funded, Is.False);
                Assert.That(produce.Command.TargetUnitId, Is.EqualTo(111));
                Assert.That(upgrade.Command.NewOrderId, Is.EqualTo(13));
                Assert.That(upgrade.FinalOrder.Status, Is.EqualTo(WorkStatus.Canceled));
                CollectionAssert.AreEqual(new uint[] { 451, 506, 1316, 2616 }, upgrade.Events.Select(e => e.Tick));
                Assert.That(produce.DeliveryTick, Is.EqualTo(540));
                Assert.That(produce.UnitSimId, Is.EqualTo(15));
                Assert.That(upgrade.FactoryLostTick, Is.EqualTo(2616));
                Assert.That(upgrade.LastEvent, Is.EqualTo("Canceled"));
                Assert.That(upgrade.At60.EnergyStallTicks, Is.EqualTo(811));
                Assert.That(produce.At60.Tick, Is.EqualTo(2250));
                Assert.That(result.Preference, Is.EqualTo("None"));
                Assert.That(result.NegativeControl.Tick, Is.EqualTo(451));
                Assert.That(result.Branches.Sum(b => b.Snapshots), Is.EqualTo(3 * 17587 + 4725));
            }
        }

        [UnityTest]
        public IEnumerator FirstPairCanBeAddressedInAnIndependentBatch()
        {
            var config = FirstOrderExperiment.FromJson(File.ReadAllText("docs/ai/03a/diagnostic.json"));
            using var game = new FixedEngagement();
            var opening = config.Launch(game.Spectator, FirstOrderPolicy.C0);
            yield return null;
            Assert.Throws<InvalidOperationException>(() => config.Resolve(opening.Trace));
            while (game.Tick < 600) game.Step();
            var exact = config.Resolve(opening.Trace);
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            using var batch = BatchMatchRunner.Start(exact, FirstOrderPolicy.EqualAuthority,
                Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json"), catalog);
            batch.Advance(540);
            Assert.That(batch.Error, Is.Null);
            var run = batch.FirstOrders;
            Assert.That((run.Target.Tick, run.Target.Seat, run.Target.FactoryId), Is.EqualTo((451u, (byte)0, 9u)));
            Assert.That(run.Target.Actual, Is.EqualTo(FirstOrderPolicy.EqualAuthority));
            Assert.That(run.Report.Orders.Single().DeliveryTick, Is.EqualTo(540));
            Assert.That(opening.Target, Is.Null);
            Assert.That(game.Tick, Is.EqualTo(600));
            Assert.That(JsonUtility.ToJson(run.Target.Input), Is.EqualTo(JsonUtility.ToJson(
                opening.Trace.Decisions[FirstOrderOpportunities.Summarize(opening.Trace).FirstPairIndex].Input)));
        }

        [UnityTest]
        public IEnumerator OnlyTheOptedInLaunchUpgradesTheFactory()
        {
            var experiment = FirstOrderExperiment.FromJson(@"{
                ""Map"":""TwinStraits"", ""Seed"":42, ""Purpose"":""DiagnosticOnly"",
                ""Target"":""Exact"", ""Tick"":451, ""Seat"":0, ""FactoryId"":9
            }");
            using var game = new FixedEngagement();
            var upgrade = experiment.Launch(game.Spectator, FirstOrderPolicy.UpgradeT2);
            yield return null;
            Assert.That(game.Tick, Is.Zero);
            while (game.Tick < 480) game.Step();
            var order = upgrade.Target.Order;
            Assert.That(order.Kind, Is.EqualTo(WorkKind.FactoryUpgrade));
            Assert.That(upgrade.Target.Status, Is.EqualTo(FirstOrderStatus.Accepted));
            Assert.That(upgrade.Trace.Decisions.Count(d => d.Intended != FirstOrderPolicy.C0), Is.EqualTo(1));

            game.Spectator.LaunchMatch(game.Spectator.CurrentConfig.Clone());
            yield return null;
            Assert.That(game.Tick, Is.Zero);
            while (game.Tick < 540) game.Step();
            var ordinary = game.Manager.GetBuffer<WorkOrder>(game.Match, true).AsNativeArray().ToArray()
                .Single(o => o.Id == order.Id);
            Assert.That((ordinary.ProducerId, ordinary.UnitId, ordinary.Status),
                Is.EqualTo((order.ProducerId, (ushort)111, WorkStatus.Complete)));
            Assert.That(upgrade.Report.Latest.Tick, Is.EqualTo(480));
        }
    }
}
#endif

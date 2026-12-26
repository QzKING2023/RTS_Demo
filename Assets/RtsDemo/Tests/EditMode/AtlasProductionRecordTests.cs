using System;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasProductionRecordTests
    {
        sealed class Choice : IAtlasProductionPolicy
        {
            public ushort Product;
            public AtlasProductionView Input;

            public ushort Choose(in AtlasProductionView view)
            {
                Input = view;
                return Product;
            }
        }

        static AtlasProductionRecord Capture(AtlasProductionResult result, uint sequence,
            FactoryRetoolCommand? cmd = null, FactoryRetoolReceipt? receipt = null) =>
            new AtlasProductionRecord(result, "test-r1", "test-44x16", "test", "choice-v1",
                "match-17", 3, sequence, cmd, receipt);

        [TestCase(111, AtlasProductionStatus.Submitted)]
        [TestCase(113, AtlasProductionStatus.Submitted)]
        [TestCase(0, AtlasProductionStatus.Waiting)]
        [TestCase(65535, AtlasProductionStatus.Rejected)]
        public void ReadBackProduction(int product, AtlasProductionStatus status)
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 175, 108, 106, 109),
                CombatTestWorld.Funded(4, 38, 6, 175, 108, 106, 109, 111)
            }, width: 44, height: 16);
            world.Place(world.Units[1], 30, 14);
            world.Place(world.Units[5], 146, 14);
            world.EnableAi(17, 0);
            world.Manager.AddBuffer<FactoryRetoolReceipt>(world.Match);
            var policy = new Choice { Product = (ushort)product };
            world.Ai.SetProductionPolicy(0, 2, policy);
            world.Ai.Update();
            var result = world.Ai.LastProductionResult.Value;
            Assert.That(result.Status, Is.EqualTo(status));
            Assert.That(result.Input.Value, Is.EqualTo(policy.Input));
            Assert.That(result.Selected, Is.EqualTo(product));
            var v = policy.Input;
            // 独立输出策略实收值和缓冲区原文，供 Python 从同一测试的输出逐字段核对。
            TestContext.WriteLine(FormattableString.Invariant(
                $"input {v.MassGeneration:R} {v.EnergyGeneration:R} {v.MassSpent:R} {v.EnergySpent:R} {v.MassStored:R} {v.EnergyStored:R} {(int)v.Tier} {(int)v.Module}"));
            TestContext.WriteLine(FormattableString.Invariant(
                $"choice {product} {status} {result.Reserved.x:R} {result.Reserved.y:R}"));
            var commands = world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match);
            if (status != AtlasProductionStatus.Submitted)
            {
                Assert.That(commands.Length, Is.Zero);
                TestContext.WriteLine("decision " + Capture(result, 1).Encode());
                return;
            }

            Assert.That(commands.Length, Is.EqualTo(1));
            var cmd = commands[0];
            TestContext.WriteLine("command " + JsonUtility.ToJson(cmd));
            TestContext.WriteLine("decision " + Capture(result, 1, cmd).Encode());
            world.StepEconomy();
            var receipts = world.Manager.GetBuffer<FactoryRetoolReceipt>(world.Match);
            Assert.That(receipts.Length, Is.EqualTo(1));
            var response = receipts[0];
            Assert.That(response.Rejection, Is.EqualTo(FactoryRetoolRejection.None));
            Assert.That(response.Order.Id, Is.EqualTo(cmd.NewOrderId));
            TestContext.WriteLine($"economy {response.Tick} {response.Order.ProducerId} {response.Order.Id} {response.Order.UnitId} {response.Rejection}");
            TestContext.WriteLine("settled " + Capture(result, 1, cmd, response).Encode());

            var wrong = cmd;
            wrong.NewOrderId++;
            Assert.Throws<ArgumentException>(() => Capture(result, 1, wrong));
            wrong = cmd;
            wrong.ExitPosition.x++;
            Assert.Throws<ArgumentException>(() => Capture(result, 1, wrong, response));
            world.StepEconomy(14);
            world.Ai.Update();
            var busy = world.Ai.LastProductionResult.Value;
            Assert.That(busy.Status, Is.EqualTo(AtlasProductionStatus.Occupied));
            Assert.That(busy.Input, Is.Null);
            TestContext.WriteLine($"busyTick {busy.Tick}");
            TestContext.WriteLine("busy " + Capture(busy, 2).Encode());
        }
    }
}

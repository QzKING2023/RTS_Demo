using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasProductionDemoTests
    {
        [Serializable]
        sealed class Approval
        {
            public string manifest, rules, map, split, teacher;
        }

        [Serializable]
        sealed class OrderProof
        {
            public string manifest, match, split, sha256, kind;
            public uint firstTick, rows, tick, factory, order;
            public int product, seat;
        }

        [Test]
        public void CollectApprovedOpenings()
        {
            if (Environment.GetEnvironmentVariable("RTS_ATLAS_DEMO_CHECK") != "1")
                Assert.Ignore("仅在受管生产示范专项中采集。");
            string output = Environment.GetEnvironmentVariable("RTS_ATLAS_DEMO_OUT");
            if (string.IsNullOrEmpty(output) || !Path.IsPathFullyQualified(output) ||
                !Directory.Exists(output) || Directory.EnumerateFileSystemEntries(output).Any())
                Assert.Fail("生产示范需要已创建的绝对空目录。");

            var clock = Stopwatch.StartNew();
            var approval = JsonUtility.FromJson<Approval>(DemoPython.Run("preflight"));
            foreach (byte seat in new byte[] { 0, 4 })
            {
                Collect(approval, output, clock, "train", 17, AtlasProfileMode.Standard, seat);
                Collect(approval, output, clock, "validation", 73, AtlasProfileMode.Defense, seat);
            }
        }

        static void Collect(Approval approval, string output, Stopwatch clock, string split,
            uint seed, AtlasProfileMode opponent, byte seat)
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(seed);
            config.AtlasProfileMode = AtlasProfileMode.Standard;
            config.SetSeatProfileMode(seat == 0 ? 4 : 0, opponent);
            string name = $"CanisFjord1v1-{seed}-{opponent}-S{seat + 1}";
            string path = Path.Combine(output, name);
            using var world = new World(name);
            using var runtime = new SpectatorMatchRuntime(world);
            runtime.Launch(config);
            Entity match = runtime.Match;
            var manager = world.EntityManager;
            manager.AddBuffer<FactoryRetoolReceipt>(match);
            manager.AddComponentData(match, new FlowFieldMetrics());
            var topology = world.CreateSystem(typeof(LatticeTopologySystem));
            var ai = world.GetOrCreateSystemManaged<StrategicAiSystem>();
            var economy = world.CreateSystem(typeof(EconomySystem));
            var combat = world.CreateSystem(typeof(LandCombatSystem));
            var outcomes = world.GetOrCreateSystemManaged<DoctrineOutcomeSystem>();
            using var lines = manager.CreateEntityQuery(typeof(UniversalFactoryState),
                typeof(UnitSeatTeam), typeof(UnitIdentity), typeof(SimId));
            using var stream = new FileStream(path + ".jsonl", FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            var proof = new OrderProof { manifest = approval.manifest, match = name, split = split };
            Entity factory = Entity.Null;
            var state = manager.GetComponentData<MatchState>(match);
            // 受管入口另计 Unity 启停、读回及清理。四局共享本段时间。
            while (!state.Finished && clock.Elapsed < TimeSpan.FromMinutes(10))
            {
                uint tick = state.Tick + 1;
                world.SetTime(new TimeData((double)tick / MatchState.TickRate, 1f / MatchState.TickRate));
                topology.Update(world.Unmanaged);
                if (factory == Entity.Null)
                {
                    factory = FirstLandFactory(manager, lines, seat);
                    if (factory != Entity.Null)
                    {
                        proof.firstTick = tick;
                        proof.factory = manager.GetComponentData<SimId>(factory).Value;
                        ai.SetProductionPolicy(seat, proof.factory, new AtlasProductionTeacher());
                    }
                }

                ai.Update();
                var result = ai.LastProductionResult;
                FactoryRetoolCommand? command = null;
                if (factory != Entity.Null)
                {
                    var decision = result.Value;
                    if (manager.GetComponentData<UnitSeatTeam>(factory).SeatIndex != seat ||
                        manager.GetComponentData<SimId>(factory).Value != proof.factory ||
                        decision.FactoryId != proof.factory || decision.Seat != seat || decision.Tick != tick)
                        Assert.Fail("教师绑定与本刻工厂归属不一致。");
                    if (decision.Status == AtlasProductionStatus.Submitted)
                        command = manager.GetBuffer<FactoryRetoolCommand>(match, true).AsNativeArray().ToArray()
                            .Single(c => c.FactorySimId == proof.factory && c.NewOrderId == decision.OrderId &&
                                c.TargetUnitId == decision.Selected);
                }
                economy.Update(world.Unmanaged);
                if (result.HasValue)
                {
                    FactoryRetoolReceipt? response = null;
                    if (command.HasValue)
                        response = manager.GetBuffer<FactoryRetoolReceipt>(match, true).AsNativeArray().ToArray()
                            .Single(r => r.Tick == tick && r.Command.Equals(command.Value));

                    var row = new AtlasProductionRecord(result.Value, approval.rules, approval.map,
                        approval.split, approval.teacher, name, 1, ++proof.rows, command, response);
                    writer.WriteLine(row.Encode());
                    if (response.HasValue && response.Value.Rejection == FactoryRetoolRejection.None)
                    {
                        var order = manager.GetBuffer<WorkOrder>(match, true).AsNativeArray().ToArray()
                            .Single(o => o.Id == result.Value.OrderId);
                        if (response.Value.Order.Id != order.Id || order.Kind != WorkKind.Production ||
                            order.SeatIndex != seat || order.ProducerId != proof.factory ||
                            order.UnitId != result.Value.Selected)
                            Assert.Fail("实际订单与经济回执不匹配。");
                        proof.order = order.Id;
                        proof.seat = order.SeatIndex;
                        proof.product = order.UnitId;
                        proof.kind = order.Kind.ToString();
                        proof.tick = tick;
                        writer.Close();
                        using var hash = SHA256.Create();
                        proof.sha256 = BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path + ".jsonl")))
                            .Replace("-", "").ToLowerInvariant();
                        File.WriteAllText(path + ".json", JsonUtility.ToJson(proof), new UTF8Encoding(false));
                        return;
                    }
                }
                combat.Update(world.Unmanaged);
                outcomes.Update();
                state = manager.GetComponentData<MatchState>(match);
            }
            Assert.Fail($"{name} 在结算或采集限时前没有取得真实生产订单。");
        }

        static Entity FirstLandFactory(EntityManager manager, EntityQuery lines, byte seat)
        {
            using var entities = lines.ToEntityArray(Allocator.Temp);
            Entity first = Entity.Null;
            uint lowest = uint.MaxValue;
            foreach (var entity in entities)
            {
                if (manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex != seat ||
                    manager.GetComponentData<UnitIdentity>(entity).UnitId != 108 ||
                    manager.GetComponentData<Health>(entity).Current <= 0) continue;
                var building = manager.GetComponentData<AtlasBuilding>(entity);
                if (building.IsSite || !building.IsDeployed) continue;
                var line = manager.GetComponentData<UniversalFactoryState>(entity);
                if (line.BaseTier != TechTier.T1 || line.ActiveModule != FactoryModuleKind.Land) continue;
                uint id = manager.GetComponentData<SimId>(entity).Value;
                if (id >= lowest) continue;
                first = entity;
                lowest = id;
            }
            return first;
        }
    }

    internal static class DemoPython
    {
        // 工作树与主仓库共用同一份批准解释器配置。只调用本项目固定入口。
        internal static string Run(string check)
        {
            string root = Directory.GetParent(Application.dataPath).FullName;
            string git = Path.Combine(root, ".git");
            if (File.Exists(git))
            {
                string folder = File.ReadAllText(git).Substring("gitdir: ".Length).Trim();
                string admin = Path.Combine(root, folder);
                git = Path.GetFullPath(Path.Combine(admin, File.ReadAllText(Path.Combine(admin, "commondir")).Trim()));
            }
            string config = Path.Combine(git, "phase3-ml-python.txt");
            string python = File.ReadAllText(config).Trim();
            if (!Path.IsPathFullyQualified(python)) throw new InvalidDataException("缺少批准解释器的绝对路径。");
            var start = new ProcessStartInfo(python,
                $"-I -B -X utf8 ml/phase3/production_demo_checks.py {check} \"{config}\"")
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            using var process = Process.Start(start);
            var error = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd().Trim();
            process.WaitForExit();
            Assert.That(process.ExitCode, Is.Zero, error.GetAwaiter().GetResult());
            return output;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class AtlasAlliedReplayTests
    {
        const int Limit = 216000;

        [Test, Timeout(86400000)]
        public void CompareBothEntries()
        {
            var root = Environment.GetEnvironmentVariable("RTS_ALLIES_OUT");
            var scale = Environment.GetEnvironmentVariable("RTS_ALLIES_SCALE");
            var seed = Environment.GetEnvironmentVariable("RTS_ALLIES_SEED");
            var bound = Environment.GetEnvironmentVariable("RTS_ALLIES_LIMIT");
            if (root != null || scale != null || seed != null || bound != null)
            {
                Assert.That(root, Is.Not.Null.And.Not.Empty);
                Run(root, int.Parse(scale), uint.Parse(seed), bound == null ? Limit : int.Parse(bound));
                return;
            }

            // 全量回归核对开局和观察开关。指定一场和独立输出路径后再运行完整多人对局。
            root = Path.GetFullPath(Path.Combine("Temp", $"allied-{Guid.NewGuid():N}"));
            try
            {
                Run(root, 2, 17, 600);
                string[] Rows(string name) => File.ReadAllLines(Path.Combine(root, name + ".csv"));
                var live = Rows("ordinary");
                Assert.That(live, Has.Length.EqualTo(602));
                Assert.That(live[1], Does.StartWith("0,"));
                Assert.That(live.Last(), Does.StartWith("600,"));
                CollectionAssert.AreEqual(live, Rows("batch"));
                Assert.That(Rows("candidate").Last(), Is.EqualTo("end,600,False,-1"));
                Assert.That(Rows("summary").Skip(1).Count(), Is.EqualTo(4));
                Assert.That(Rows("actions").Any(s => s.Contains(",DepositDiscovered,")), Is.False);
                var active = Rows("activeOptions").Skip(1).Select(s => s.Split(',')).ToArray();
                Assert.That(active.Any(o => o[6] == "Keep" && o[10] == "ChangeProduct" && o[14] == "None"), Is.True);
                Assert.That(active.Any(o => o[10] == "Upgrade" && o[14] == "Occupied"), Is.True);
                var groups = active.Concat(Rows("waits").Skip(1).Select(s => s.Split(',')))
                    .ToLookup(o => (o[0], o[1], o[2]));
                foreach (var decision in Rows("factory").Skip(1).Select(s => s.Split(',')))
                {
                    var options = groups[(decision[0], decision[1], decision[2])].ToArray();
                    int legal = int.Parse(decision[8]);
                    Assert.That(options.Count(o => o[14] != "None"), Is.EqualTo(int.Parse(decision[9])));
                    Assert.That(options.Where(o => o[14] == "None").Select(o => int.Parse(o[29])),
                        Is.EqualTo(Enumerable.Range(0, legal)));
                    Assert.That(options.Count(o => bool.Parse(o[30])), Is.EqualTo(legal == 0 ? 0 : 1));
                    if (legal == 0) continue;
                    var chosen = options.Single(o => bool.Parse(o[30]));
                    Assert.That((chosen[10], chosen[11], chosen[22], chosen[29]),
                        Is.EqualTo((decision[6], decision[7], decision[10], "0")));
                }
                Assert.That(File.Exists(Path.Combine(root, "batch.json")), Is.False);
            }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Test]
        public void FourPerTeamKeepsAllEightOrdinaryAtlasSeatsOnSetons()
        {
            var config = ReplayConfig(4, 42);
            Assert.That(config.MapPreset, Is.EqualTo(MapPreset.SetonsIsthmus));
            Assert.That(config.GetAiControlledSeatIndices(), Is.EqualTo(new byte[] { 0, 1, 2, 3, 4, 5, 6, 7 }));
            foreach (var seat in config.Seats)
            {
                Assert.That(seat.Faction, Is.EqualTo(Faction.Atlas));
                Assert.That(seat.TeamIndex, Is.EqualTo(seat.SeatIndex / 4));
            }
        }

        internal static MatchLaunchConfig ReplayConfig(int scale, uint seed)
        {
            Assert.That(scale, Is.InRange(2, 4));
            Assert.That(new[] { 17u, 73u, 42u, 20261218u }, Does.Contain(seed));
            var map = MapPresetSpec.RecommendedCompetitiveForSeats(scale);
            var opening = MatchLaunchConfig.CreateDefault(scale, map, seed).AtlasOpening;
            Assert.That(opening, Is.EqualTo(AtlasOpeningVersion.Encounters));
            // 沿用原图出生点、矿点坐标和普通席位安排，西顿地峡也不启用加速场景。
            var config = AtlasOpeningFixture.Config(scale, seed, opening);
            Assert.That(config.MapPreset, Is.EqualTo(map));
            Assert.That(config.Scenario, Is.Null);
            Assert.That(config.TestMapOverride, Is.Null);
            Assert.That(config.Validate(out var error), Is.True, error);
            return config;
        }

        static void Run(string root, int scale, uint seed, int limit)
        {
            var config = ReplayConfig(scale, seed);
            Assert.That(limit, Is.InRange(1, Limit));
            Assert.That(Directory.Exists(root), Is.False, "请指定新的单局记录目录。");
            Directory.CreateDirectory(root);
            MatchState end;
            try
            {
                var map = config.MapPreset;
                var opening = config.AtlasOpening;
                var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
                Assert.That(catalog, Is.Not.Null);
                TestContext.WriteLine($"allies,{map},{seed},{scale},{opening},{AtlasSupport.Version},{limit}");
                end = Ordinary(root, config, catalog, limit);
                CompareFixedBatch(root, config, catalog, limit, end);
                string status = limit < Limit ? "diagnostic" : end.Finished ? "official" : "unresolved";
                File.WriteAllLines(Path.Combine(root, "result.csv"), new[]
                {
                    "map,seed,scale,opening,version,limit,tick,finished,winner,compared,status",
                    $"{map},{seed},{scale},{opening},{AtlasSupport.Version},{limit},{end.Tick},{end.Finished},{end.WinningTeam},{end.Tick + 1},{status}"
                });
                TestContext.WriteLine($"alliedReplay,{map},{seed},0,{end.Tick},{end.Tick + 1},{status},{end.WinningTeam}");
            }
            catch (Exception ex)
            {
                File.WriteAllText(Path.Combine(root, "error.txt"), ex.ToString());
                throw;
            }
            if (limit == Limit) Assert.That(end.Finished, Is.True, $"第 {end.Tick} 刻仍未决，种子 {seed}。");
        }

        static MatchState Ordinary(string root, MatchLaunchConfig config, UnitCatalogAsset catalog, int limit)
        {
            using var game = new SpectatorEntryFixture(config, catalog);
            using var plain = new SpectatorEntryFixture(config, catalog);
            using var files = new AlliedReplayFiles(root);
            var digest = files.Table("ordinary", TickDigest.CsvHeader);
            var history = new TickDigest.BattleHistory();
            var plainState = new TickDigest.BattleHistory();
            using var record = new AlliedReplay(game.Manager, game.Match, config, limit, files);
            while (true)
            {
                var state = game.State;
                record.Sample(state);
                TickDigest battle;
                if (state.Tick <= 600)
                {
                    if (state.Tick != 0) plain.Step();
                    var expected = TickDigest.Capture(plain.Manager, plain.Match, plainState);
                    battle = TickDigest.CaptureBattle(game.Manager, game.Match, history, out var recorded);
                    string difference = TickDigest.FirstDifference(new[] { expected }, new[] { recorded });
                    if (difference != null) Assert.Fail("记录开关改变了仿真结果。" + difference);
                }
                else battle = TickDigest.CaptureBattle(game.Manager, game.Match, history);
                digest.WriteLine(battle.CsvRow());
                if (state.Tick % 300 == 0) files.Flush();
                if (state.Finished || state.Tick == limit)
                {
                    record.Finish(state);
                    if (state.Finished) game.AssertAssassination();
                    else Assert.That(state.WinningTeam, Is.EqualTo(-1));
                    return state;
                }
                game.Step();
            }
        }

        // 批量入口不保留第二份整局事件。只暂存最近三秒的命令，首次分歧时立即写出并继续观察三秒。
        sealed class CommandWindow
        {
            const uint Span = 3 * MatchState.TickRate;
            readonly Queue<AiDoctrineEvent> recent = new();
            int emitted;
            StreamWriter after;
            internal string Error { get; private set; }
            internal uint Until { get; private set; }

            static bool Command(AiEventKind kind) => kind is AiEventKind.ConstructionOrdered or
                AiEventKind.ProductionOrdered or AiEventKind.RepairOrdered or AiEventKind.ReclaimAssigned or
                AiEventKind.TierRequested or AiEventKind.FactoryRetooled or AiEventKind.DemandPaused or
                AiEventKind.DemandResumed or AiEventKind.ObjectiveAssigned or AiEventKind.ExitRelocated;

            internal void Observe(EntityManager manager, Entity match, uint tick)
            {
                var feed = manager.GetBuffer<AiDoctrineEvent>(match, true);
                while (recent.Count != 0 && recent.Peek().Tick + Span < tick) recent.Dequeue();
                while (emitted < feed.Length)
                {
                    var e = feed[emitted++];
                    if (!Command(e.EventKind)) continue;
                    if (after == null) recent.Enqueue(e);
                    else after.WriteLine(AlliedReplay.ActionRow(e));
                }
            }

            internal void Save(string root, AlliedReplayFiles files, uint tick, string wanted, string actual)
            {
                Error = $"两条入口首次在第 {tick} 刻不一致。普通入口 {wanted ?? "缺少记录"}。批量入口 {actual}。";
                Until = tick + Span;
                var difference = files.Table("firstDifference", "entry," + TickDigest.CsvHeader);
                difference.WriteLine("ordinary," + (wanted ?? tick.ToString()));
                difference.WriteLine("batch," + actual);
                after = files.Table("batchCommands", AlliedReplay.ActionFields);
                foreach (var e in recent) after.WriteLine(AlliedReplay.ActionRow(e));
                recent.Clear();
                var ordinary = files.Table("ordinaryCommands", AlliedReplay.ActionFields);
                foreach (var line in File.ReadLines(Path.Combine(root, "actions.csv")).Skip(1))
                {
                    var fields = line.Split(new[] { ',' }, 5);
                    uint at = uint.Parse(fields[0]);
                    if (at > Until) break;
                    if (at + Span >= tick && Command(Enum.Parse<AiEventKind>(fields[3]))) ordinary.WriteLine(line);
                }
                files.Flush();
            }
        }

        static void CompareFixedBatch(string root, MatchLaunchConfig config, UnitCatalogAsset catalog, int limit, MatchState end)
        {
            using var expected = File.OpenText(Path.Combine(root, "ordinary.csv"));
            using var files = new AlliedReplayFiles(root);
            var actual = files.Table("batch", TickDigest.CsvHeader);
            Assert.That(expected.ReadLine(), Is.EqualTo(TickDigest.CsvHeader));
            var history = new TickDigest.BattleHistory();
            var window = new CommandWindow();
            uint count = 0;
            void Compare(EntityManager manager, Entity match)
            {
                var row = TickDigest.CaptureBattle(manager, match, history).CsvRow();
                actual.WriteLine(row);
                if (count % 300 == 0) actual.Flush();
                var wanted = expected.ReadLine();
                window.Observe(manager, match, count);
                if (row != wanted && window.Error == null) window.Save(root, files, count, wanted, row);
                if (window.Error != null && count >= window.Until) throw new InvalidDataException(window.Error);
                count++;
            }

            var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed);
            using var batch = BatchMatchRunner.Start(request, Path.Combine(root, "batch.json"), catalog);
            batch.MatchStarted += new AtlasSettlementObserver().Attach;
            batch.MatchStarted += AtlasEncounterExport.Attach;
            batch.MatchStarted += Compare;
            batch.TickCompleted += Compare;
            batch.Advance(limit);
            if (window.Error != null) throw new InvalidDataException(window.Error, batch.Error);
            if (batch.Error != null) throw new InvalidDataException("固定批量入口核对失败。", batch.Error);
            Assert.That(batch.FirstOrders, Is.Null);
            Assert.That(count, Is.EqualTo(end.Tick + 1));
            Assert.That(expected.ReadLine(), Is.Null);
            Assert.That(batch.Status, Is.EqualTo(end.Finished ? BatchRunStatus.Completed : BatchRunStatus.Running));
            if (!end.Finished) return;
            var result = BatchMatchLedger.Load(Path.Combine(root, "batch.json")).Records.Single();
            Assert.That((result.MapPreset, result.LaunchSeed, result.AtlasOpening, result.DurationTicks, result.WinningTeam),
                Is.EqualTo((config.MapPreset, config.Seed, config.AtlasOpening, end.Tick, end.WinningTeam)));
        }

        [Test]
        public void FirstDisagreementKeepsCommandsOnBothSidesOfTheTick()
        {
            var root = Path.GetFullPath(Path.Combine("Temp", $"allied-mismatch-{Guid.NewGuid():N}"));
            Directory.CreateDirectory(root);
            try
            {
                var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
                var config = AtlasOpeningFixture.Config(2, 17, AtlasOpeningVersion.Encounters);
                var end = Ordinary(root, config, catalog, 150);
                var path = Path.Combine(root, "ordinary.csv");
                var rows = File.ReadAllLines(path);
                // 只破坏已保存的两行摘要。应报第一处差异，仍能看到两端在前后实际提交的命令。
                rows[47] += "X";
                rows[52] += "Y";
                File.WriteAllLines(path, rows);
                Assert.Throws<InvalidDataException>(() => CompareFixedBatch(root, config, catalog, 150, end));
                var difference = File.ReadAllLines(Path.Combine(root, "firstDifference.csv"));
                Assert.That(difference, Has.Length.EqualTo(3));
                Assert.That(difference[1], Is.EqualTo("ordinary," + rows[47]));
                Assert.That(difference[2], Is.EqualTo("batch," + rows[47].TrimEnd('X')));
                string[] Commands(string entry) => File.ReadAllLines(Path.Combine(root, entry + "Commands.csv"));
                var before = Commands("ordinary");
                CollectionAssert.AreEqual(before, Commands("batch"));
                Assert.That(before.Any(s => s.StartsWith("1,") && s.Contains(",ConstructionOrdered,")), Is.True);
                Assert.That(before.Any(s => s.StartsWith("91,") && s.Contains(",ProductionOrdered,")), Is.True);
                Assert.That(File.Exists(Path.Combine(root, "result.csv")), Is.False);
            }
            finally { Directory.Delete(root, true); }
        }

        [TestCase("unchanged")]
        [TestCase("wrongWinner")]
        [TestCase("earlyVictory")]
        [TestCase("missingCoreLoss")]
        public void EliminationNeedsTheLastCoreAndTheSurvivingTeam(string change)
        {
            var root = Path.GetFullPath(Path.Combine("Temp", $"allied-end-{Guid.NewGuid():N}"));
            Directory.CreateDirectory(root);
            try
            {
                using var game = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 3, 3, 101), CombatTestWorld.Funded(1, 3, 12, 101),
                    CombatTestWorld.Funded(4, 37, 3, 101), CombatTestWorld.Funded(5, 37, 12, 101)
                }, 42, 18);
                game.EnableAi(17, 0, 1, 4, 5);
                using var files = new AlliedReplayFiles(root);
                using var record = new AlliedReplay(game.Manager, game.Match,
                    AtlasOpeningFixture.Config(2, 17, AtlasOpeningVersion.Encounters), 10, files);
                record.Sample(game.State);
                game.Kill(2);
                game.StepEconomy();
                var state = game.State;
                Assert.That(state.Finished, Is.False);
                if (change == "earlyVictory")
                {
                    state.Finished = true;
                    state.WinningTeam = 0;
                    Assert.Throws<InvalidDataException>(() => record.Sample(state));
                    return;
                }
                record.Sample(state);
                game.Kill(3);
                game.StepEconomy();
                state = game.State;
                Assert.That(state.Finished, Is.True);
                Assert.That(state.WinningTeam, Is.Zero);
                if (change == "missingCoreLoss") game.Manager.GetBuffer<BattlefieldLoss>(game.Match).Clear();
                if (change == "wrongWinner") state.WinningTeam = 1;
                if (change != "unchanged")
                {
                    Assert.Throws<InvalidDataException>(() => record.Sample(state));
                    return;
                }
                record.Sample(state);
                record.Finish(state);
                files.Dispose();
                var lines = File.ReadAllLines(Path.Combine(root, "candidate.csv"));
                Assert.That(lines, Does.Contain("eliminated,1,4,0"));
                Assert.That(lines, Does.Contain("eliminated,2,5,0"));
                Assert.That(lines.Last(), Is.EqualTo("end,2,True,0"));
            }
            finally { Directory.Delete(root, true); }
        }

        [TestCase("threeMines")]
        [TestCase("duplicate")]
        [TestCase("wrongYield")]
        [TestCase("wrongTotal")]
        public void MiningReconcilesEachExtractorAndTheRateCreditedToTheSeat(string change)
        {
            var root = Path.GetFullPath(Path.Combine("Temp", $"allied-mines-{Guid.NewGuid():N}"));
            Directory.CreateDirectory(root);
            try
            {
                // 只在受控对局中放大单矿速率，让逐矿取整和合计后取整在 300 刻内拉开可见差距。
                var mines = new[] { new int2(6, 6), new int2(8, 6), new int2(10, 6) };
                using var game = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 3, 3, 101, 107, 107, 107),
                    CombatTestWorld.Funded(1, 3, 12, 101),
                    CombatTestWorld.Funded(4, 37, 3, 101),
                    CombatTestWorld.Funded(5, 37, 12, 101)
                }, 42, 18, deposits: mines, configure: u => { if (u.UnitId == 107) u.Economy.ExtractionRate = 1024; });
                game.EnableAi(17, 0, 1);
                for (int i = 0; i < mines.Length; i++) game.Place(game.Units[i + 1], 4 * mines[i].x + 2, 26);
                using var files = new AlliedReplayFiles(root);
                using var record = new AlliedReplay(game.Manager, game.Match,
                    AtlasOpeningFixture.Config(2, 17, AtlasOpeningVersion.Encounters), 300, files);
                record.Sample(game.State);
                for (int tick = 1; tick <= 300; tick++)
                {
                    game.StepEconomy();
                    var entries = game.Manager.GetBuffer<DepositSettlement>(game.Match);
                    Assert.That(entries.Length, Is.EqualTo(3));
                    if (change == "duplicate")
                    {
                        entries.Add(entries[0]);
                        Assert.Throws<InvalidOperationException>(() => record.Sample(game.State));
                        return;
                    }
                    if (change == "wrongYield") entries.ElementAt(0).Mass += 0.000004f;
                    if (change == "wrongTotal") game.Economy.ElementAt(0).TotalMassGenerated += 0.0000001;
                    if (change != "threeMines")
                    {
                        Assert.Throws<InvalidDataException>(() => record.Sample(game.State));
                        return;
                    }
                    record.Sample(game.State);
                }
                record.Finish(game.State);
                files.Dispose();
                var income = File.ReadAllLines(Path.Combine(root, "income.csv")).Skip(1).ToArray();
                Assert.That(income, Has.Length.EqualTo(3));
                foreach (var row in income)
                    Assert.That(double.Parse(row.Split(',')[9], System.Globalization.CultureInfo.InvariantCulture),
                        Is.EqualTo(300d * (1024 * (1f / 30))));
                Assert.That(game.Economy[0].TotalMassGenerated, Is.EqualTo(300d * (3072 * (1f / 30))));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void AFactoryWithoutAnyDecisionKeepsEveryUnexplainedIdleTick()
        {
            var root = Path.GetFullPath(Path.Combine("Temp", $"allied-idle-{Guid.NewGuid():N}"));
            Directory.CreateDirectory(root);
            try
            {
                using var game = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 3, 3, 101, 108), CombatTestWorld.Funded(1, 3, 12, 101),
                    CombatTestWorld.Funded(4, 37, 3, 101), CombatTestWorld.Funded(5, 37, 12, 101)
                }, 42, 18);
                game.EnableAi(17, 0, 1);
                using var files = new AlliedReplayFiles(root);
                using var record = new AlliedReplay(game.Manager, game.Match,
                    AtlasOpeningFixture.Config(2, 17, AtlasOpeningVersion.Encounters), 450, files);
                record.Sample(game.State);
                for (uint tick = 1; tick <= 450; tick++)
                {
                    game.StepEconomy();
                    record.Sample(game.State);
                }
                record.Finish(game.State);
                files.Dispose();
                var idle = File.ReadAllLines(Path.Combine(root, "idle.csv"));
                Assert.That(idle, Has.Length.EqualTo(451));
                Assert.That(idle[1], Does.StartWith("1,0,2,Unexplained,"));
                Assert.That(idle.Last(), Does.StartWith("450,0,2,Unexplained,"));
            }
            finally { Directory.Delete(root, true); }
        }

        [Test]
        public void MovingAPaidExitDoesNotChargeTwiceOrPretendThatTheNewTankLeft()
        {
            var root = Path.GetFullPath(Path.Combine("Temp", $"allied-paid-{Guid.NewGuid():N}"));
            Directory.CreateDirectory(root);
            try
            {
                using var game = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 3, 3, 101, 108, 106),
                    CombatTestWorld.Funded(1, 3, 12, 101),
                    CombatTestWorld.Funded(4, 37, 3, 101),
                    CombatTestWorld.Funded(5, 37, 12, 101)
                }, 42, 18, configure: u => u.Combat.MoveSpeed = 0);
                game.EnableAi(17, 0, 1);
                game.Place(game.Units[0], 6, 14);
                game.Place(game.Units[1], 14, 14);
                game.Place(game.Units[2], 18, 14);
                using var files = new AlliedReplayFiles(root);
                var config = AtlasOpeningFixture.Config(2, 17, AtlasOpeningVersion.Encounters);
                using var record = new AlliedReplay(game.Manager, game.Match, config, 96, files);
                record.Sample(game.State);
                for (uint t = 1; t <= 96; t++)
                {
                    if (t == 1 || t == 96)
                        game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
                        {
                            FactorySimId = 2, NewOrderId = t == 1 ? 1u : 2u, TargetUnitId = 111,
                            ExitPosition = new float2(t == 1 ? 18 : 22, 14)
                        });
                    game.StepEconomy();
                    record.Sample(game.State);
                }
                record.Finish(game.State);
                files.Dispose();
                string[] Read(string name) => File.ReadAllLines(Path.Combine(root, name + ".csv"));
                var work = Read("work");
                Assert.That(work, Has.Length.EqualTo(3));
                Assert.That(work[1], Does.StartWith("0,1,2,111,Production,Canceled,1,90,0,0,"));
                Assert.That(work[2], Does.StartWith("0,2,2,111,Production,Complete,96,96,96,"));
                Assert.That(work[2], Does.EndWith(",35,120,0,0,0,True,False,0"));
                Assert.That(Read("payments"), Has.Length.EqualTo(91));
                Assert.That(Read("delivered"), Has.Length.EqualTo(2));
                Assert.That(Read("egress")[1], Does.EndWith(",0,0,0,0"));
            }
            finally { Directory.Delete(root, true); }
        }

        [TestCase("updated")]
        [TestCase("takeover")]
        [TestCase("wrongOwner")]
        [TestCase("wrongAvailable")]
        [TestCase("wrongRetained")]
        [TestCase("wrongDeclinedRetained")]
        [TestCase("wrongHud")]
        [TestCase("summaryDigest")]
        [TestCase("overstaffed")]
        public void RequestHistoryTracksNewDemandAndTheOriginalSeat(string change)
        {
            var root = Path.GetFullPath(Path.Combine("Temp", $"allied-history-{Guid.NewGuid():N}"));
            Directory.CreateDirectory(root);
            try
            {
                using var game = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 3, 6, 101, 111, 111, 112),
                    CombatTestWorld.Funded(1, 18, 6, 101),
                    CombatTestWorld.Funded(2, 29, 6, 101),
                    CombatTestWorld.Funded(4, 47, 6, 101, 111, 111),
                    CombatTestWorld.Funded(5, 47, 12, 101),
                    CombatTestWorld.Funded(6, 47, 18, 101)
                }, 52, 24);
                game.EnableAi(17, 0, 1, 2);
                game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
                game.Place(game.Units[1], 18, 26);
                game.Place(game.Units[2], 30, 26);
                game.Place(game.Units[3], 30, 30);
                void See(int slot, float y) => game.Manager.SetComponentData(game.Units[slot], new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(126, y) }
                });
                See(7, 26);
                See(8, 30);
                using var files = new AlliedReplayFiles(root);
                using var record = new AlliedReplay(game.Manager, game.Match,
                    AtlasOpeningFixture.Config(3, 17, AtlasOpeningVersion.Encounters), 16, files);
                record.Sample(game.State);
                game.StepAiFull();
                var rows = game.Manager.GetBuffer<AtlasSupportEvent>(game.Match);
                Assert.That(rows.AsNativeArray().ToArray().Count(e => e.Phase == AtlasSupportPhase.Accepted), Is.EqualTo(2));
                if (change is "overstaffed" or "wrongRetained" or "wrongAvailable" or "wrongDeclinedRetained")
                {
                    for (int i = 0; i < rows.Length; i++)
                    {
                        var e = rows[i];
                        if (change == "overstaffed") e.Needed = 1;
                        if (change == "wrongRetained" && e.Phase == AtlasSupportPhase.Accepted) e.Retained++;
                        if (change == "wrongDeclinedRetained" && e.Phase == AtlasSupportPhase.Declined) e.Retained++;
                        if (change == "wrongAvailable" && e.Phase == AtlasSupportPhase.Accepted) e.Available++;
                        rows[i] = e;
                    }
                    var failure = Assert.Throws<InvalidDataException>(() => record.Sample(game.State));
                    if (change == "wrongDeclinedRetained") Assert.That(failure.Message, Does.Contain("留守人数"));
                    return;
                }
                if (change is "wrongHud" or "summaryDigest")
                {
                    // 保留原有公开字段，只去掉普通观战使用的支援摘要属性。
                    var feed = game.Manager.GetBuffer<AiDoctrineEvent>(game.Match);
                    int request = Array.FindIndex(game.Events, e => e.EventKind == AiEventKind.Support);
                    var before = TickDigest.CaptureBattle(game.Manager, game.Match);
                    object copy = new AiDoctrineEvent();
                    foreach (var field in typeof(AiDoctrineEvent).GetFields()) field.SetValue(copy, field.GetValue(feed[request]));
                    feed[request] = (AiDoctrineEvent)copy;
                    if (change == "wrongHud") Assert.Throws<InvalidDataException>(() => record.Sample(game.State));
                    else Assert.That(TickDigest.FirstDifference(new[] { before },
                        new[] { TickDigest.CaptureBattle(game.Manager, game.Match) }), Does.StartWith("Tick 1 Events"));
                    return;
                }
                record.Sample(game.State);
                if (change != "updated") game.Kill(5);
                for (int tick = 2; tick <= 15; tick++)
                {
                    game.StepAiFull();
                    record.Sample(game.State);
                }
                if (change == "updated") See(7, 26);
                game.StepAiFull();
                rows = game.Manager.GetBuffer<AtlasSupportEvent>(game.Match);
                var index = Array.FindIndex(rows.AsNativeArray().ToArray(), e => change == "updated" ?
                    e.Phase == AtlasSupportPhase.Updated :
                    e.Phase == AtlasSupportPhase.Requested && e.Kind == AtlasSupportKind.Takeover);
                Assert.That(index, Is.GreaterThanOrEqualTo(0));
                var next = rows[index];
                Assert.That(next.PreviousOwner, Is.EqualTo(2));
                if (change == "wrongOwner")
                {
                    next.PreviousOwner = 1;
                    rows[index] = next;
                    Assert.Throws<InvalidDataException>(() => record.Sample(game.State));
                    return;
                }
                record.Sample(game.State);
                files.Dispose();
                var saved = File.ReadAllLines(Path.Combine(root, "support.csv"));
                Assert.That(saved[0], Does.EndWith(",previous_owner"));
                Assert.That(saved.Any(s => s.Contains($",{next.Kind},{next.Phase},") && s.StartsWith("16,")
                    && s.EndsWith(",2")), Is.True);
            }
            finally { Directory.Delete(root, true); }
        }

        [TestCase("victory")]
        [TestCase("defeat")]
        [TestCase("noMember")]
        [TestCase("missingEnd")]
        [TestCase("earlyStop")]
        [TestCase("sameTurn")]
        public void OnlyAnOfficialResultClosesOutstandingSupportAfterTheLastVolley(string change)
        {
            var root = Path.GetFullPath(Path.Combine("Temp", $"allied-final-{Guid.NewGuid():N}"));
            Directory.CreateDirectory(root);
            try
            {
                bool staffed = change != "noMember";
                using var game = new CombatTestWorld(new[]
                {
                    staffed ? CombatTestWorld.Funded(0, 3, 6, 101, 111, 111) : CombatTestWorld.Funded(0, 3, 6, 101, 111),
                    CombatTestWorld.Funded(1, 18, 6, 101),
                    CombatTestWorld.Funded(4, 37, 6, 101, 111),
                    CombatTestWorld.Funded(5, 37, 12, 101)
                }, 42, 18);
                game.EnableAi(17, 0, 1);
                game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
                game.Manager.SetComponentData(game.Units[^2], new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(82, 26) }
                });
                using var files = new AlliedReplayFiles(root);
                using var record = new AlliedReplay(game.Manager, game.Match,
                    AtlasOpeningFixture.Config(2, 17, AtlasOpeningVersion.Encounters), 2, files);
                AtlasSupportEvent[] Calls() => game.Manager.GetBuffer<AtlasSupportEvent>(game.Match).AsNativeArray().ToArray();
                record.Sample(game.State);
                if (change != "sameTurn")
                {
                    game.StepAiFull();
                    Assert.That(Calls().Any(e => e.Phase == AtlasSupportPhase.Accepted), Is.EqualTo(staffed));
                    record.Sample(game.State);
                }
                if (change != "earlyStop")
                {
                    game.Kill(change == "defeat" ? 0 : game.Units.Length - 3);
                    game.Kill(change == "defeat" ? 3 : game.Units.Length - 1);
                }
                game.StepAiFull();
                var state = game.State;
                Assert.That(state.Finished, Is.EqualTo(change != "earlyStop"));
                if (change == "earlyStop")
                {
                    Assert.That(Calls(), Is.Empty);
                    record.Sample(state);
                    record.Finish(state);
                    return;
                }
                if (change == "missingEnd")
                {
                    game.Manager.GetBuffer<AtlasSupportEvent>(game.Match).Clear();
                    var events = game.Manager.GetBuffer<AiDoctrineEvent>(game.Match);
                    for (int i = events.Length - 1; i >= 0; i--)
                        if (events[i].Tick == state.Tick && events[i].EventKind == AiEventKind.Support) events.RemoveAt(i);
                    Assert.Throws<InvalidDataException>(() => { record.Sample(state); record.Finish(state); });
                    return;
                }
                var end = Calls().Where(e => e.Phase is AtlasSupportPhase.Released or AtlasSupportPhase.Closed).ToArray();
                Assert.That(end.Select(e => e.Phase), Is.EqualTo(staffed
                    ? new[] { AtlasSupportPhase.Released, AtlasSupportPhase.Closed }
                    : new[] { AtlasSupportPhase.Closed }), "正式判胜后仍有未结束的请求。");
                Assert.That(end.All(e => e.Tick == state.Tick && e.RequestId == 1 &&
                    e.Reason == AtlasTacticalReason.MatchFinished), Is.True);
                if (change == "sameTurn")
                    game.Manager.GetBuffer<ProjectileEvidence>(game.Match).Add(new ProjectileEvidence
                    {
                        Kind = ProjectileEvent.Launch, Tick = state.Tick, Seat = 0, Source = end[0].Actor, Shot = 900001, Target = 6
                    });
                else Assert.That(game.Events.Any(e => e.Tick == state.Tick &&
                    e.EventKind is AiEventKind.ObjectiveAssigned or AiEventKind.TacticalAssignment), Is.False);
                var final = game.Events.Last(e => e.EventKind == AiEventKind.Support);
                Assert.That(SpectatorFormatters.FormatDoctrineSummary(final), Does.Contain("Match finished"));
                record.Sample(state);
                record.Finish(state);
                files.Dispose();
                Assert.That(File.ReadAllLines(Path.Combine(root, "support.csv")).Last(), Does.Contain(",Closed,MatchFinished,"));
                if (change == "sameTurn")
                    Assert.That(File.ReadAllLines(Path.Combine(root, "shots.csv")).Any(s => s.Contains(",900001,") &&
                        s.EndsWith(",Support,1,1")), Is.True, "终局当刻的发射仍属于解除前的任务。");
            }
            finally { Directory.Delete(root, true); }
        }

        [TestCase("missing")]
        [TestCase("choice")]
        [TestCase("command")]
        [TestCase("duplicate")]
        [TestCase("arrival")]
        [TestCase("falsePosition")]
        [TestCase("falseDeparture")]
        [TestCase("missingEvent")]
        [TestCase("sameDestination")]
        [TestCase("inventedMovement")]
        [TestCase("unchanged")]
        [TestCase("flight")]
        public void SupportRequiresTheOfferAndTheRealCommand(string change)
        {
            var root = Path.GetFullPath(Path.Combine("Temp", $"allied-orders-{Guid.NewGuid():N}"));
            Directory.CreateDirectory(root);
            try
            {
                using var game = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 3, 6, 101, 111, 111),
                    CombatTestWorld.Funded(1, 18, 6, 101),
                    CombatTestWorld.Funded(4, 37, 6, 101, 111),
                    CombatTestWorld.Funded(5, 37, 12, 101)
                }, 42, 18);
                game.EnableAi(17, 0, 1);
                game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
                game.Place(game.Units[1], 18, 26);
                game.Place(game.Units[2], 30, 26);
                game.Place(game.Units[5], 82, 26);
                bool same = change is "sameDestination" or "inventedMovement";
                if (same)
                    game.Manager.SetComponentData(game.Units[2], new LandOrder
                    {
                        HasGoal = true, GoalCell = new int2(15, 6), HasDestination = true, Destination = new float2(62, 26)
                    });
                game.Manager.SetComponentData(game.Units[5], new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(82, 26) }
                });
                using var files = new AlliedReplayFiles(root);
                var config = AtlasOpeningFixture.Config(2, 17, AtlasOpeningVersion.Encounters);
                using var record = new AlliedReplay(game.Manager, game.Match, config, 1, files);
                record.Sample(game.State);
                game.StepAiFull();
                var decisions = game.Manager.GetBuffer<AtlasTacticalDecision>(game.Match);
                var events = game.Manager.GetBuffer<AtlasSupportEvent>(game.Match);
                var accepted = events.AsNativeArray().ToArray().Single(r => r.Phase == AtlasSupportPhase.Accepted);
                var index = Array.FindIndex(decisions.AsNativeArray().ToArray(), d => d.Actor == accepted.Actor);
                var order = decisions[index];
                if (same)
                {
                    Assert.That(order.Written, Is.False);
                    Assert.That(order.Previous, Is.EqualTo(order.Command));
                    Assert.That(game.Events.Any(e => e.EventKind == AiEventKind.TacticalAssignment &&
                        e.ActorSimId == accepted.Actor && e.Wave == accepted.RequestId), Is.True);
                    bool moved = game.Events.Any(e => e.EventKind == AiEventKind.ObjectiveAssigned &&
                        e.ActorSimId == accepted.Actor);
                    if (change == "sameDestination")
                    {
                        Assert.That(moved, Is.False, "改派任务不等于改写移动命令。");
                        record.Sample(game.State);
                        return;
                    }
                    if (!moved) game.Manager.GetBuffer<AiDoctrineEvent>(game.Match).Add(new AiDoctrineEvent
                    {
                        EventKind = AiEventKind.ObjectiveAssigned, Task = AtlasTacticalTask.Support, Tick = 1,
                        SeatIndex = accepted.Seat, TeamIndex = accepted.Team, Wave = accepted.RequestId,
                        ActorSimId = accepted.Actor, TargetCell = order.Command.GoalCell
                    });
                    Assert.Throws<InvalidDataException>(() => record.Sample(game.State));
                    return;
                }
                switch (change)
                {
                    case "missing": events.Clear(); break;
                    case "choice": order.Choice.Ordinal++; decisions[index] = order; break;
                    case "command": order.Command.GoalCell.x++; decisions[index] = order; break;
                    case "duplicate": decisions.Add(order); break;
                    case "arrival": accepted.Phase = AtlasSupportPhase.OnSite; events.Add(accepted); break;
                    case "falsePosition":
                        accepted.Phase = AtlasSupportPhase.OnSite;
                        accepted.Position = accepted.Site;
                        events.Add(accepted);
                        break;
                    case "falseDeparture":
                        record.Sample(game.State);
                        game.StepAiFull();
                        accepted.Tick = 2;
                        accepted.PositionTick = 1;
                        accepted.Phase = AtlasSupportPhase.Departed;
                        accepted.Position.x += 10;
                        game.Manager.GetBuffer<AtlasSupportEvent>(game.Match).Add(accepted);
                        break;
                    case "missingEvent":
                        var feed = game.Manager.GetBuffer<AiDoctrineEvent>(game.Match);
                        feed.RemoveAt(Array.FindIndex(feed.AsNativeArray().ToArray(), e => e.EventKind == AiEventKind.Support));
                        break;
                    case "flight":
                        // 受控记录同时保留未受领者开火和任务结束后才命中的两发弹。
                        var trace = game.Manager.GetBuffer<ProjectileEvidence>(game.Match);
                        var launch = new ProjectileEvidence { Tick = 1, Shot = 900001, Source = accepted.Actor, Seat = 0,
                            Target = 6, Kind = ProjectileEvent.Launch };
                        trace.Add(launch);
                        launch.Shot++;
                        launch.Source = 2;
                        trace.Add(launch);
                        record.Sample(game.State);
                        game.Kill(5);
                        for (int tick = 2; tick <= 16; tick++)
                        {
                            game.StepAiFull();
                            if (tick == 16)
                            {
                                Assert.That(game.Manager.GetBuffer<AtlasSupportEvent>(game.Match).AsNativeArray().ToArray()
                                    .Any(e => e.Phase == AtlasSupportPhase.Released && e.Actor == accepted.Actor), Is.True);
                                game.Manager.GetBuffer<ProjectileEvidence>(game.Match).Add(new ProjectileEvidence
                                {
                                    Tick = 16, Shot = 900001, Source = accepted.Actor, Seat = 0, Target = 7,
                                    Kind = ProjectileEvent.Hit, Damage = 3
                                });
                            }
                            record.Sample(game.State);
                        }
                        files.Dispose();
                        var shots = File.ReadAllLines(Path.Combine(root, "shots.csv"));
                        Assert.That(shots.Any(s => s.StartsWith("1,0,Launch,900001,3,6,") && s.EndsWith(",Support,1,1")), Is.True);
                        Assert.That(shots.Any(s => s.StartsWith("1,0,Launch,900002,2,6,") && !s.Contains(",Support,")), Is.True);
                        Assert.That(shots.Any(s => s.StartsWith("16,0,Hit,900001,3,7,") && s.EndsWith(",Support,1,1")), Is.True);
                        return;
                    default:
                        record.Sample(game.State);
                        files.Dispose();
                        string[] Read(string name) => File.ReadAllLines(Path.Combine(root, name + ".csv"));
                        Assert.That(Read("support").Any(s => s.Contains(",Accepted,")), Is.True);
                        Assert.That(Read("routes").Any(s => s.Contains(",Support,")), Is.True);
                        Assert.That(Read("options").Any(s => s.Contains(",Support,")), Is.True);
                        Assert.That(Read("supportPositions").Any(s => s.StartsWith("1,0,1,0,3,1,")), Is.True);
                        return;
                }
                Assert.Throws<InvalidDataException>(() => record.Sample(game.State));
            }
            finally { Directory.Delete(root, true); }
        }

        [TestCase("remove")]
        [TestCase("reorder")]
        [TestCase("rewrite")]
        public void AppendedEventsCannotChangeTheirHistory(string change)
        {
            using var game = new SpectatorEntryFixture(MatchLaunchConfig.CreateDefault(2, MapPreset.IsisCaldera, 17));
            var manager = game.Manager;
            var match = game.Match;
            var history = new TickDigest.BattleHistory();
            TickDigest.CaptureBattle(manager, match, history);
            game.Step();
            TickDigest.CaptureBattle(manager, match, history);
            game.Step();
            var events = manager.GetBuffer<AiDoctrineEvent>(match);
            Assert.That(events.Length, Is.GreaterThanOrEqualTo(2));
            if (change == "remove") events.RemoveAt(events.Length - 1);
            else if (change == "reorder") (events[0], events[1]) = (events[1], events[0]);
            else
            {
                var first = events[0];
                first.Wave++;
                events[0] = first;
            }
            Assert.Throws<InvalidOperationException>(() => TickDigest.CaptureBattle(manager, match, history));
        }

        [Test]
        public void MissingSettlementRecordsChangeTheBattleDigest()
        {
            using var game = new SpectatorEntryFixture(MatchLaunchConfig.CreateDefault(3, MapPreset.CrossfireCanal, 73));
            var manager = game.Manager;
            var match = game.Match;
            new AtlasSettlementObserver().Attach(manager, match);
            AtlasEncounterExport.Attach(manager, match);
            game.Step();
            void Check<T>(T row) where T : unmanaged, Unity.Entities.IBufferElementData
            {
                var before = TickDigest.CaptureBattle(manager, match);
                manager.GetBuffer<T>(match).Add(row);
                Assert.That(TickDigest.FirstDifference(new[] { before }, new[] { TickDigest.CaptureBattle(manager, match) }),
                    Does.StartWith("Tick 1 "), typeof(T).Name);
            }
            Check(new DepositSettlement { Mass = 1 });
            Check(new AtlasFactoryDecision { Tick = 1 });
            Check(new AtlasFactoryOption { Action = AtlasFactoryAction.Wait });
            Check(new FactoryRetoolReceipt { Tick = 1 });
            Check(new ProductionDelivery { OrderId = 1, SimId = 2 });
        }

        [Test]
        public void BattleDigestDetectsMissingSupportWhenTheSimulationAgrees()
        {
            var config = MatchLaunchConfig.CreateDefault(2, MapPreset.IsisCaldera, 17);
            using var game = new SpectatorEntryFixture(config);
            var manager = game.Manager;
            var match = game.Match;
            AtlasEncounterExport.Attach(manager, match);
            game.Step();
            var state = TickDigest.Capture(manager, match);
            var before = TickDigest.CaptureBattle(manager, match);
            manager.GetBuffer<AtlasSupportEvent>(match).Add(new AtlasSupportEvent
            {
                Tick = 1, Team = 0, Requester = 0, Seat = 0, RequestId = 1, Phase = AtlasSupportPhase.Requested
            });
            Assert.That(TickDigest.FirstDifference(new[] { state }, new[] { TickDigest.Capture(manager, match) }), Is.Null);
            Assert.That(TickDigest.FirstDifference(new[] { before }, new[] { TickDigest.CaptureBattle(manager, match) }),
                Does.StartWith("Tick 1 "));
        }
    }
}

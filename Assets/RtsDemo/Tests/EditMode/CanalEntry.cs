using System;
using System.Diagnostics;
using System.IO;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using Unity.Entities;
using static RtsDemo.Tests.CanalValidationBenchmark;
using static System.Diagnostics.Stopwatch;

namespace RtsDemo.Tests
{
    [Serializable]
    internal sealed class CanalTiming
    {
        public double TotalMs, SetupMs, WarmupMs, WindowMs, FinishMs, CloseMs;
        public double SimulationMs, DigestMs, ReplayMs, LoadMs, FlushMs, FileMs;
        public uint LastTick;
        public CanalLoadReport Load;
        public StageTime[] Stages;

        [Serializable]
        public struct StageTime
        {
            public string Name;
            public double Ms;
        }
    }

    // 两条入口使用同一个结算后回调。每次独立创建世界、部队、战报、核对历史和计时器。
    internal sealed class CanalEntry : IDisposable
    {
        readonly string path;
        readonly MatchLaunchConfig config;
        readonly bool reference, batch;
        readonly CanalTiming timing;
        readonly TickDigest.BattleHistory history;
        readonly StreamReader expected;
        readonly AlliedReplayFiles files;
        readonly StreamWriter states, observed;
        readonly Stopwatch writes = new();
        readonly long start = GetTimestamp();

        World world;
        AlliedReplay replay;
        CanalLoad load;
        long ready, window, step;
        MatchState lastState;
        uint count;
        uint? firstDifference;
        bool measuring;

        public CanalEntry(string path, MatchLaunchConfig config, bool reference, CanalTiming timing,
            string compareTo, bool batch)
        {
            this.path = path;
            this.config = config;
            this.reference = reference;
            this.timing = timing;
            this.batch = batch;
            history = new TickDigest.BattleHistory(reference);
            expected = File.OpenText(Path.Combine(compareTo, "states.csv"));
            if (expected.ReadLine() != TickDigest.CsvHeader) throw new InvalidDataException("逐刻摘要列不符。");
            files = new AlliedReplayFiles(path, p => new TimedFile(p, writes));
            states = files.Table("states", TickDigest.CsvHeader);
            if (!batch) observed = files.Table("observed", TickDigest.CsvHeader);
        }

        public void Start(EntityManager manager, Entity match)
        {
            world = manager.World;
            CanalDeployment.Deploy(manager, match);
            replay = new AlliedReplay(manager, match, config, Last, files, reference);
            load = new CanalLoad(manager, match);
            ready = GetTimestamp();
            timing.SetupMs = Ms(ready - start);
            Sample(manager, match);
        }

        public void Sample(EntityManager manager, Entity match)
        {
            long now = GetTimestamp();
            var state = manager.GetComponentData<MatchState>(match);
            if (state.Tick != count || state.Finished || state.WinningTeam != -1)
            {
                RecordDifference(count);
                throw new InvalidDataException($"第 {state.Tick} 刻未能保持完整的连续交战窗口。");
            }
            count++;
            if (measuring) timing.SimulationMs += Ms(now - step);
            replay.Sample(state);
            long recorded = GetTimestamp();

            var checkObserver = !batch && state.Tick <= Warmup;
            TickDigest core = null;
            var battle = checkObserver
                ? TickDigest.CaptureBattle(manager, match, history, out core)
                : TickDigest.CaptureBattle(manager, match, history);
            var row = battle.CsvRow();
            states.WriteLine(row);
            if (checkObserver)
            {
                row = core.CsvRow();
                observed.WriteLine(row);
            }
            if ((batch || checkObserver) && expected.ReadLine() != row)
                RecordDifference(state.Tick);
            long checkedAt = GetTimestamp();
            load.Sample(state);
            long measured = GetTimestamp();
            if (state.Tick % 300 == 0) files.Flush();
            step = GetTimestamp();
            if (measuring)
            {
                timing.ReplayMs += Ms(recorded - now);
                timing.DigestMs += Ms(checkedAt - recorded);
                timing.LoadMs += Ms(measured - checkedAt);
                timing.FlushMs += Ms(step - measured);
            }
            lastState = state;
            timing.LastTick = state.Tick;
            // 仅补齐分歧后三秒内的实际命令，由离线检查从两份原始记录提取上下文。
            if (firstDifference.HasValue && state.Tick >= firstDifference.Value + 3 * MatchState.TickRate)
                FailDifference();
            if (state.Tick == Warmup)
            {
                timing.WarmupMs = Ms(step - ready);
                writes.Reset();
                StageDiagnostics.Begin();
                measuring = true;
                window = step = GetTimestamp();
            }
        }

        void RecordDifference(uint tick)
        {
            // 补齐命令期间仍可能提前判胜或抛错，先保留已经发现的分歧。
            if (firstDifference.HasValue) return;
            firstDifference = tick;
            File.WriteAllText(Path.Combine(path, "difference.txt"), tick.ToString());
            files.Flush();
        }

        void FailDifference()
        {
            throw new InvalidDataException($"{path} 第 {firstDifference} 刻与对照不一致。");
        }

        public void Complete()
        {
            if (firstDifference.HasValue) FailDifference();
            if (count != Last + 1 || expected.ReadLine() != null || !measuring)
                throw new InvalidDataException("逐刻核对长度不符。");
            timing.WindowMs = Ms(step - window);
            timing.FileMs = writes.Elapsed.TotalMilliseconds;
            timing.Stages = new CanalTiming.StageTime[(int)Stage.Count];
            for (int i = 0; i < timing.Stages.Length; i++)
            {
                var stage = (Stage)i;
                timing.Stages[i] = new CanalTiming.StageTime { Name = stage.ToString(), Ms = StageDiagnostics.ConsumeMs(stage) };
            }
            StageDiagnostics.End();
            measuring = false;
            long finish = GetTimestamp();
            timing.Load = load.Finish();
            replay.Finish(lastState);
            files.Flush();
            timing.FinishMs = Ms(GetTimestamp() - finish);
        }

        public void Dispose()
        {
            long close = GetTimestamp();
            if (measuring) StageDiagnostics.End();
            try
            {
                if (world != null && world.IsCreated)
                {
                    load?.Dispose();
                    replay?.Dispose();
                }
            }
            finally
            {
                expected.Dispose();
                files.Dispose();
                timing.CloseMs = Ms(GetTimestamp() - close);
            }
        }

        // 只统计移交给文件流和刷新的时间，属于上面的各段，不能再加到总耗时中。
        sealed class TimedFile : FileStream
        {
            readonly Stopwatch clock;
            public TimedFile(string path, Stopwatch clock)
                : base(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read) => this.clock = clock;

            public override void Write(byte[] buffer, int offset, int count)
            {
                clock.Start();
                base.Write(buffer, offset, count);
                clock.Stop();
            }

            public override void Flush()
            {
                clock.Start();
                base.Flush();
                clock.Stop();
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace RtsDemo.AI
{
    internal enum DecisionModule
    {
        AssignBuilders, Expand, Construct, ExtraFactory, CoastalSite, ApproachConstruction, Assist,
        Reclaim, Mine, Defend, DefenseSite, TrainEngineers, Response, Technology, PlanFactory,
        ColossusSite, RotateFactories, RotationProduct,
        // 以下入口在绑定经济策略后仍会执行，或由规则与模型共用同一套合法性判断。
        Apply, ColossusControl, Mobility, ElasticTeacher, FrontCombat, Advance, FiringPosition,
        FrontSearch, Travel, DirectedRegion, Site, BuildingSite, PreservesExits, CanLaunch, KnownExit, Stance,
        Count
    }

    internal enum DecisionReject
    {
        WrongSeat, Site, NotEngineer, Active, Egress, Reclaim, WrongPass, NotDeployed, Busy,
        Tier, Retooling, MissingProduct, CannotLaunch, Range, Blocked, Traffic, Rank, Exit,
        NoWater, Outside, Dive, Stationary, Sweep, Aim, Dead, Hold, Priority, NoPosition,
        Unreachable, Retry, Guarded, Footprint, AlreadyFound, Deposit,
        Clearance, Explored, Recent, NoCoverage, Ineligible, Order, Capacity, Impassable, GoalFilter, Count
    }

    // 仅在受管探针档的主线程 Apply 范围内计数。整段复用数组，内层不启停分配记录器。
    internal static class DecisionProbe
    {
        [Serializable]
        internal sealed class Row
        {
            public int seat, calls, candidates, rejected;
            public string module, reason, scope;
            public double ms;
        }

        internal sealed class Counter
        {
            internal long elapsed;
            internal int calls, candidates;
            internal readonly int[] rejected = new int[(int)DecisionReject.Count];

            internal void Candidate() => candidates++;
            internal void Reject(DecisionReject reason) => rejected[(int)reason]++;
        }

        static Counter[][] seats;
        static Counter[] current;

        internal static void Begin()
        {
            seats = new Counter[8][];
            foreach (int seat in new[] { 0, 1, 4, 5 })
            {
                var modules = seats[seat] = new Counter[(int)DecisionModule.Count];
                for (int i = 0; i < modules.Length; i++) modules[i] = new Counter();
            }
        }

        internal static void End()
        {
            current = null;
            seats = null;
        }

        internal static Scope Apply(byte seat)
        {
            if (seats == null) return default;
            current = seats[seat];
            return Measure(DecisionModule.Apply);
        }

        internal static Scope Measure(DecisionModule module) =>
            current == null ? default : new Scope(current[(int)module], module);

        internal readonly struct Scope : IDisposable
        {
            readonly long start;
            readonly DecisionModule module;
            internal readonly Counter counter;

            internal Scope(Counter counter, DecisionModule module)
            {
                this.counter = counter;
                this.module = module;
                start = Stopwatch.GetTimestamp();
            }

            public void Dispose()
            {
                if (counter == null) return;
                counter.elapsed += Stopwatch.GetTimestamp() - start;
                counter.calls++;
                if (module == DecisionModule.Apply) current = null;
            }
        }

        // reason 为 Total 的主行给出包含子调用的耗时与候选次数，父子耗时不可相加。
        // 原因行仅记各候选遇到的首个拒绝原因，其他数值为零。通过筛选也可能被后续更优项替换。
        // Travel 按出队后参与目标筛选的格子计，FiringPosition 按实际检查的射位计，两者可能指同一格。
        // 同一单位、工单或格子跨轮次、跨优先级再次检查时重新计数，不能据此推算唯一对象数。
        // 未插入候选计数的模块只读调用与耗时。无调用不出行，未启用时不提供细分数据。
        internal static List<Row> Consume()
        {
            if (seats == null) return null;
            var rows = new List<Row>();
            for (int seat = 0; seat < seats.Length; seat++)
            {
                var modules = seats[seat];
                if (modules == null) continue;
                for (DecisionModule module = 0; module < DecisionModule.Count; module++)
                {
                    var value = modules[(int)module];
                    if (value.calls == 0) continue;
                    string name = module.ToString();
                    string scope = module < DecisionModule.Apply ? "rule" : "shared";
                    rows.Add(new Row { seat = seat, module = name, reason = "Total", scope = scope,
                        calls = value.calls, ms = value.elapsed * 1000d / Stopwatch.Frequency,
                        candidates = value.candidates });
                    for (int i = 0; i < value.rejected.Length; i++)
                    {
                        if (value.rejected[i] == 0) continue;
                        rows.Add(new Row { seat = seat, module = name, scope = scope,
                            reason = ((DecisionReject)i).ToString(), rejected = value.rejected[i] });
                        value.rejected[i] = 0;
                    }
                    value.calls = value.candidates = 0;
                    value.elapsed = 0;
                }
            }
            return rows;
        }
    }
}

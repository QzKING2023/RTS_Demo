using System;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Core;
using Unity.Entities;

namespace RtsDemo.Presentation
{
    // Reset 在主线程同步运行一局。只有 onDecision 返回后，AI 才会消费本步回复。
    public sealed class AtlasLocalEnvironment
    {
        public readonly struct Decision
        {
            public readonly long Episode;
            public readonly int Step;
            public readonly uint FactoryId;
            public readonly AtlasProductionView Input;

            internal Decision(long episode, int step, uint factoryId, AtlasProductionView input) =>
                (Episode, Step, FactoryId, Input) = (episode, step, factoryId, input);
        }

        // 只供结束后的开局核对使用，不传给决策回调。
        internal struct Opening
        {
            internal uint DeployedFactory, BoundFactory;
            internal FactoryModuleKind Module;
            internal int Opportunities;
            internal AtlasProductionStatus? LastStatus;
        }

        public readonly struct Result
        {
            public readonly long Episode;
            public readonly int Steps;
            public readonly uint Tick;
            public readonly bool Terminated, Truncated;

            internal readonly Opening Trace;

            internal Result(long episode, int steps, MatchState state, Opening trace)
            {
                Trace = trace;
                Episode = episode;
                Steps = steps;
                Tick = state.Tick;
                Terminated = state.Finished;
                Truncated = !state.Finished;
            }
        }

        readonly uint maxTicks;
        readonly Action<SpectatorMatchRuntime, MatchLaunchConfig, EntityManager> launch;
        long episode;
        Policy active;

        public AtlasLocalEnvironment(uint maxTicks)
            : this(maxTicks, (runtime, config, _) => runtime.Launch(config)) { }

        internal AtlasLocalEnvironment(uint maxTicks,
            Action<SpectatorMatchRuntime, MatchLaunchConfig, EntityManager> launch)
        {
            if (maxTicks == 0) throw new ArgumentOutOfRangeException(nameof(maxTicks));
            this.maxTicks = maxTicks;
            this.launch = launch;
        }

        public Result Reset(MatchLaunchConfig config, byte seat, uint factory, Action<Decision> onDecision)
        {
            if (active != null) throw new InvalidOperationException("不能在对局运行中重置环境。");
            if (onDecision == null) throw new ArgumentNullException(nameof(onDecision));
            active = new Policy(++episode, onDecision);
            try
            {
                using var world = new World("Atlas Local Match");
                using var runtime = new SpectatorMatchRuntime(world);
                var manager = world.EntityManager;
                launch(runtime, config, manager);
                var match = runtime.Match;
                var topology = world.CreateSystem(typeof(LatticeTopologySystem));
                var ai = world.GetOrCreateSystemManaged<StrategicAiSystem>();
                var economy = world.CreateSystem(typeof(EconomySystem));
                var combat = world.CreateSystem(typeof(LandCombatSystem));
                var outcomes = world.GetOrCreateSystemManaged<DoctrineOutcomeSystem>();
                manager.AddComponentData(match, new FlowFieldMetrics());
                using var factories = manager.CreateEntityQuery(typeof(UniversalFactoryState));
                var opening = new Opening();
                if (factory != 0) active.Bind(ai, seat, factory);

                // 与 BatchMatchRunner 保持相同的时钟和系统顺序，整刻结束后再判断上限。
                var state = manager.GetComponentData<MatchState>(match);
                while (!state.Finished && state.Tick < maxTicks)
                {
                    world.SetTime(new TimeData((state.Tick + 1d) / MatchState.TickRate, 1f / MatchState.TickRate));
                    topology.Update(world.Unmanaged);
                    if (active.FactoryId == 0 && !factories.IsEmptyIgnoreFilter)
                    {
                        opening.DeployedFactory = FirstDeployedFactory(manager, factories, seat, out opening.Module);
                        if (opening.DeployedFactory != 0) active.Bind(ai, seat, opening.DeployedFactory);
                    }
                    ai.Update();
                    if (ai.LastProductionResult is { } production && production.Seat == seat &&
                        production.Status is not (AtlasProductionStatus.SeatUnavailable or AtlasProductionStatus.NotDue))
                    {
                        opening.BoundFactory = production.FactoryId;
                        opening.LastStatus = production.Status;
                        if (production.HadOpportunity && production.Candidates.Count > 0) opening.Opportunities++;
                    }
                    economy.Update(world.Unmanaged);
                    combat.Update(world.Unmanaged);
                    outcomes.Update();
                    state = manager.GetComponentData<MatchState>(match);
                }
                return new Result(episode, active.Steps, state, opening);
            }
            finally
            {
                active = null;
            }
        }

        // 只绑定一次。同一刻部署多座时按仿真编号选择，避免依赖实体遍历顺序。
        static uint FirstDeployedFactory(EntityManager manager, EntityQuery factories, byte seat,
            out FactoryModuleKind module)
        {
            uint first = 0;
            module = FactoryModuleKind.None;
            using var entities = factories.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                if (manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex != seat ||
                    manager.GetComponentData<UnitIdentity>(entity).UnitId != 108 ||
                    manager.GetComponentData<UniversalFactoryState>(entity).BaseTier != TechTier.T1 ||
                    manager.GetComponentData<Health>(entity).Current <= 0) continue;
                var building = manager.GetComponentData<AtlasBuilding>(entity);
                if (building.IsSite || !building.IsDeployed) continue;
                uint id = manager.GetComponentData<SimId>(entity).Value;
                if (first != 0 && id >= first) continue;
                first = id;
                module = manager.GetComponentData<UniversalFactoryState>(entity).ActiveModule;
            }
            return first;
        }

        // true 只表示收到了回复，产品是否合法仍由原生产策略判断。
        public bool Step(long episode, int step, ushort product) =>
            active != null && this.episode == episode && active.Reply(step, product);

        sealed class Policy : IAtlasProductionPolicy
        {
            readonly long episode;
            readonly Action<Decision> onDecision;
            bool pending;
            ushort? reply;
            public int Steps { get; private set; }
            public uint FactoryId { get; private set; }

            public Policy(long episode, Action<Decision> onDecision) =>
                (this.episode, this.onDecision) = (episode, onDecision);

            public void Bind(StrategicAiSystem ai, byte seat, uint factory)
            {
                FactoryId = factory;
                ai.SetProductionPolicy(seat, factory, this);
            }

            public bool Reply(int step, ushort product)
            {
                if (!pending || Steps != step || reply.HasValue) return false;
                reply = product;
                return true;
            }

            public ushort Choose(in AtlasProductionView view)
            {
                reply = null;
                pending = true;
                try
                {
                    onDecision(new Decision(episode, ++Steps, FactoryId, view));
                    return reply ?? throw new InvalidOperationException("生产决策未收到当前局当前步的回复，已中止本局。");
                }
                finally
                {
                    pending = false;
                }
            }
        }
    }
}

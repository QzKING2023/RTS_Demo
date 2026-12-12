using System.Diagnostics;
using Unity.Collections;
using Unity.Entities;

namespace RtsDemo.Simulation
{
    public struct SimulationStepTiming : IComponentData
    {
        public Entity Match;
        public int PeakInFlightProjectiles;
        public int IntervalPeakInFlightProjectiles;
        internal long StartedAt, AllocationStart;
        public long LastMainThreadBytes;
        internal long AccumulatedTicks;
        public double LastStepMs;
    }

    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderFirst = true)]
    public partial class SimulationStepTimingBeginSystem : SystemBase
    {
        private Entity timing;
        private EntityQuery matches;

        protected override void OnCreate()
        {
            timing = EntityManager.CreateEntity(typeof(SimulationStepTiming));
            matches = GetEntityQuery(ComponentType.ReadOnly<MatchState>());
        }

        protected override void OnUpdate()
        {
            var match = matches.TryGetSingletonEntity<MatchState>(out var entity) ? entity : Entity.Null;
            var metrics = EntityManager.GetComponentData<SimulationStepTiming>(timing);
            if (metrics.Match != match)
                metrics = new SimulationStepTiming { Match = match };

            metrics.AllocationStart = match != Entity.Null && EntityManager.HasComponent<FlowFieldMetrics>(match)
                ? System.GC.GetAllocatedBytesForCurrentThread() : -1;
            metrics.StartedAt = match == Entity.Null ? 0 : Stopwatch.GetTimestamp();
            EntityManager.SetComponentData(timing, metrics);
        }
    }

    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderLast = true)]
    public partial class SimulationStepTimingEndSystem : SystemBase
    {
        protected override void OnCreate() => RequireForUpdate<SimulationStepTiming>();

        protected override void OnUpdate()
        {
            var entity = SystemAPI.GetSingletonEntity<SimulationStepTiming>();
            var metrics = EntityManager.GetComponentData<SimulationStepTiming>(entity);
            if (metrics.StartedAt == 0)
                return;

            long elapsed = Stopwatch.GetTimestamp() - metrics.StartedAt;
            metrics.LastMainThreadBytes = metrics.AllocationStart < 0 ? -1 :
                System.GC.GetAllocatedBytesForCurrentThread() - metrics.AllocationStart;
            metrics.AccumulatedTicks += elapsed;
            metrics.LastStepMs = elapsed * (1000.0 / Stopwatch.Frequency);
            metrics.StartedAt = 0;
            if (EntityManager.HasBuffer<Projectile>(metrics.Match))
            {
                int count = EntityManager.GetBuffer<Projectile>(metrics.Match, true).Length;
                metrics.PeakInFlightProjectiles = System.Math.Max(metrics.PeakInFlightProjectiles, count);
                metrics.IntervalPeakInFlightProjectiles = System.Math.Max(metrics.IntervalPeakInFlightProjectiles, count);
            }
            EntityManager.SetComponentData(entity, metrics);
        }
    }

    public static class SimulationStepTimingUtility
    {
        public static void ConsumeFrameMetrics(EntityManager manager, Entity match,
            out double simEcsMs, out int peakInFlightProjectiles) =>
            ConsumeFrameMetrics(manager, match, out simEcsMs, out peakInFlightProjectiles, out _);

        public static void ConsumeFrameMetrics(EntityManager manager, Entity match,
            out double simEcsMs, out int peakInFlightProjectiles, out int intervalPeakInFlightProjectiles)
        {
            simEcsMs = 0;
            peakInFlightProjectiles = 0;
            intervalPeakInFlightProjectiles = 0;
            using var builder = new EntityQueryBuilder(Allocator.Temp).WithAllRW<SimulationStepTiming>();
            using var query = manager.CreateEntityQuery(builder);
            if (!query.TryGetSingletonEntity<SimulationStepTiming>(out var entity))
                return;

            var metrics = manager.GetComponentData<SimulationStepTiming>(entity);
            if (metrics.Match != match)
                return;

            simEcsMs = metrics.AccumulatedTicks * (1000.0 / Stopwatch.Frequency);
            peakInFlightProjectiles = metrics.PeakInFlightProjectiles;
            intervalPeakInFlightProjectiles = metrics.IntervalPeakInFlightProjectiles;
            metrics.AccumulatedTicks = 0;
            metrics.IntervalPeakInFlightProjectiles = 0;
            manager.SetComponentData(entity, metrics);
        }

        public static void ResetPeak(EntityManager manager, Entity match)
        {
            using var builder = new EntityQueryBuilder(Allocator.Temp).WithAllRW<SimulationStepTiming>();
            using var query = manager.CreateEntityQuery(builder);
            if (!query.TryGetSingletonEntity<SimulationStepTiming>(out var entity))
                return;

            var metrics = manager.GetComponentData<SimulationStepTiming>(entity);
            if (metrics.Match != match)
                metrics = new SimulationStepTiming { Match = match };
            metrics.PeakInFlightProjectiles = 0;
            metrics.IntervalPeakInFlightProjectiles = 0;
            manager.SetComponentData(entity, metrics);
        }
    }
}

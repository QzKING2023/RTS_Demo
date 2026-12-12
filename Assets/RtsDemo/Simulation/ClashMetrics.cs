using System;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public struct ClashTickSample
    {
        public uint Tick, ShotsFired;
        public double DurationMs;
        public long MainThreadBytes, AllocationEvents;
        public FlowFieldMetrics Flow;
        public int LiveMobileUnits, LiveStructures, WreckageCount, LiveSeats;
        public FixedList64Bytes<int> MobileUnitsBySeat;
        // Bit n represents faction n with at least one surviving mobile unit.
        public int MobileFactionMask, MovedUnits, CellCrossings, RampUnits, NearGoalUnits, LatticeLinks;
        public int4 DomainCounts;
        public int InFlightProjectiles, TickPeakInFlightProjectiles, PeakInFlightProjectiles;
        public double2 DamageDealtByTeam;
    }

    // Construct at a tick boundary; sample after each subsequent combat update and ECB playback.
    // Each sampler covers one continuous measurement window in one match world.
    public sealed class ClashMetricsSampler : IDisposable
    {
        readonly EntityManager manager;
        readonly Entity match;
        readonly EntityQuery units, wrecks;
        uint previousTick, previousShot;
        int previousInFlight, peak;
        double2 previousDamage;

        public ClashMetricsSampler(EntityManager manager, Entity match)
        {
            this.manager = manager;
            this.match = match;
            var state = manager.GetComponentData<MatchState>(match);
            previousTick = state.Tick;
            previousShot = state.NextShotId;
            previousInFlight = peak = manager.GetBuffer<Projectile>(match, true).Length;
            previousDamage = TeamDamage(out _);
            units = manager.CreateEntityQuery(new EntityQueryDesc
            {
                All = new[] { ComponentType.ReadOnly<UnitIdentity>(), ComponentType.ReadOnly<UnitSeatTeam>(),
                    ComponentType.ReadOnly<Health>() },
                None = new[] { ComponentType.ReadOnly<Wreckage>() }
            });
            wrecks = manager.CreateEntityQuery(ComponentType.ReadOnly<Wreckage>());
        }

        public ClashTickSample Sample()
        {
            var state = manager.GetComponentData<MatchState>(match);
            if (state.Tick != previousTick + 1)
                throw new InvalidOperationException("Clash metrics require consecutive completed simulation ticks.");
            var damage = TeamDamage(out int liveSeats);
            var result = new ClashTickSample
            {
                Tick = state.Tick, ShotsFired = state.NextShotId - previousShot,
                WreckageCount = wrecks.CalculateEntityCount(), LiveSeats = liveSeats,
                DamageDealtByTeam = damage - previousDamage,
                InFlightProjectiles = manager.GetBuffer<Projectile>(match, true).Length
            };
            result.MobileUnitsBySeat.Length = 8;
            if (manager.HasComponent<ScriptedOrders>(match))
            {
                var evidence = manager.GetComponentData<ScriptedOrders>(match);
                result.MovedUnits = evidence.Moved;
                result.CellCrossings = evidence.CellCrossings;
                result.RampUnits = evidence.RampUnits;
                result.NearGoalUnits = evidence.NearGoalUnits;
            }
            if (manager.HasBuffer<LatticeLink>(match))
                result.LatticeLinks = manager.GetBuffer<LatticeLink>(match,true).Length;
            // Combat appends all shots before resolving impacts. Each lance consumes one shot ID
            // but never enters the projectile buffer. Same-tick launches and removals count here.
            int launches = checked((int)result.ShotsFired);
            foreach (var lance in manager.GetBuffer<LaserLance>(match, true))
                if (lance.Tick == state.Tick) launches--;
            result.TickPeakInFlightProjectiles = previousInFlight + launches;
            result.PeakInFlightProjectiles = math.max(peak, result.TickPeakInFlightProjectiles);

            units.CompleteDependency();
            var health = manager.GetComponentTypeHandle<Health>(true);
            var identities = manager.GetComponentTypeHandle<UnitIdentity>(true);
            var owners = manager.GetComponentTypeHandle<UnitSeatTeam>(true);
            using var chunks = units.ToArchetypeChunkArray(Allocator.Temp);
            foreach (var chunk in chunks)
            {
                var hp = chunk.GetNativeArray(ref health);
                var identity = chunk.GetNativeArray(ref identities);
                var owner = chunk.GetNativeArray(ref owners);
                for (int i = 0; i < chunk.Count; i++)
                {
                    if (!(hp[i].Current > 0)) continue;
                    if (identity[i].IsStructure) { result.LiveStructures++; continue; }
                    result.LiveMobileUnits++;
                    result.DomainCounts[(int)identity[i].Domain]++;
                    result.MobileUnitsBySeat[owner[i].SeatIndex]++;
                    result.MobileFactionMask |= 1 << (int)identity[i].Faction;
                }
            }
            previousTick = state.Tick;
            previousShot = state.NextShotId;
            previousInFlight = result.InFlightProjectiles;
            previousDamage = damage;
            peak = result.PeakInFlightProjectiles;
            return result;
        }

        double2 TeamDamage(out int liveSeats)
        {
            liveSeats = 0;
            int bravoSeats = 0;
            foreach (var seat in manager.GetBuffer<SeatState>(match, true))
            {
                if (seat.LiveCores > 0) liveSeats++;
                if (seat.TeamIndex == 1) bravoSeats |= 1 << seat.SeatIndex;
            }
            double2 totals = default;
            foreach (var row in manager.GetBuffer<SeatLedger>(match, true))
            {
                if ((bravoSeats & (1 << row.SeatIndex)) != 0) totals.y += row.TotalDamageDealt;
                else totals.x += row.TotalDamageDealt;
            }
            return totals;
        }

        public void Dispose()
        {
            units.Dispose();
            wrecks.Dispose();
        }
    }
}

namespace RtsDemo.Simulation
{
    [DisableAutoCreation]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup), OrderLast = true)]
    [UpdateAfter(typeof(LandCombatSystem))]
    [UpdateAfter(typeof(SimulationStepTimingEndSystem))]
    public partial class ClashTickRecorderSystem : SystemBase
    {
        Entity match;
        uint lastTick;
        ClashMetricsSampler sampler;
        Action<ClashTickSample> callback;
        public void Bind(Entity entity, Action<ClashTickSample> record)
        {
            Unbind();
            match = entity;
            lastTick = EntityManager.GetComponentData<MatchState>(match).Tick;
            sampler = new ClashMetricsSampler(EntityManager, match);
            callback = record;
        }
        public void Unbind()
        {
            callback = null;
            sampler?.Dispose();
            sampler = null;
        }
        protected override void OnUpdate()
        {
            if (callback == null) return;
            uint tick = EntityManager.GetComponentData<MatchState>(match).Tick;
            if (tick == lastTick) return;
            var sample = sampler.Sample();
            var timing = SystemAPI.GetSingleton<SimulationStepTiming>();
            sample.DurationMs = timing.LastStepMs;
            sample.MainThreadBytes = timing.LastMainThreadBytes;
            sample.AllocationEvents = timing.LastAllocationEvents;
            if (EntityManager.HasComponent<FlowFieldMetrics>(match))
                sample.Flow = EntityManager.GetComponentData<FlowFieldMetrics>(match);
            callback(sample);
            lastTick = tick;
        }
        protected override void OnDestroy() => Unbind();
    }
}

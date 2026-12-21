using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    internal sealed class AtlasFactoryActivity : IDisposable
    {
        struct Interval
        {
            public uint Start, LowMass, LowEnergy, Committed, Other;
            public readonly uint Length => LowMass + LowEnergy + Committed + Other;
        }

        sealed class Line
        {
            public byte Seat;
            public uint Factory, PreviousOrder, Restarts, Paused, Blocked, NoProgress;
            public uint Unexplained, LongestUnexplained, UnexplainedEnd;
            public float PreviousProgress;
            public Interval Idle, Longest;

            public void Busy(WorkOrder order)
            {
                if (Idle.Length > 0) Restarts++;
                Unexplained = 0;
                Idle = default;
                if (order.Status == WorkStatus.Paused) Paused++;
                else if (order.ExitBlocked && order.Progress >= 1) Blocked++;
                else if (order.Id == PreviousOrder && order.Progress <= PreviousProgress) NoProgress++;
                PreviousOrder = order.Id;
                PreviousProgress = order.Progress;
            }

            public (string Reason, float2 Funds) ObserveIdle(uint tick, SeatEconomy seat, float2 committed, float2 minimumCost)
            {
                if (Idle.Length == 0) Idle.Start = tick;
                // Credit the full three seconds of generation even when upkeep uses part
                // of it. A merely suspected exit blockage never excuses an idle line.
                var funds = new float2(seat.MassStored, seat.EnergyStored) +
                    3 * new float2(seat.MassGeneration, seat.EnergyGeneration) + .001f;
                uint before = Idle.Other;
                string reason;
                if (seat.EnergyStalled || funds.y < minimumCost.y) { Idle.LowEnergy++; reason = "LowEnergy"; }
                else if (funds.x < minimumCost.x) { Idle.LowMass++; reason = "LowMass"; }
                else if (math.any(funds - committed < minimumCost)) { Idle.Committed++; reason = "Committed"; }
                else
                {
                    reason = "Unexplained";
                    Idle.Other++;
                    if (++Unexplained > LongestUnexplained)
                    {
                        LongestUnexplained = Unexplained;
                        UnexplainedEnd = tick;
                    }
                }
                if (before == Idle.Other) Unexplained = 0;
                if (Idle.Length > Longest.Length) Longest = Idle;
                return (reason, funds);
            }
        }

        readonly EntityManager manager;
        readonly Entity match;
        readonly EntityQuery factories, assignments;
        readonly BlobAssetReference<UnitCatalogBlob> catalog;
        readonly float2 minimumCost;
        readonly SeatEconomy[] economy = new SeatEconomy[MatchLaunchConfig.SeatCount];
        readonly float2[] commitments = new float2[MatchLaunchConfig.SeatCount];
        readonly HashSet<uint> assigned = new();
        readonly Dictionary<uint, WorkOrder> work = new();
        readonly Dictionary<uint, Line> lines = new();
        uint lastTick;
        internal event Action<uint, byte, uint, string, float2, float2, float2> IdleTick;

        public AtlasFactoryActivity(EntityManager manager, Entity match)
        {
            this.manager = manager;
            this.match = match;
            factories = manager.CreateEntityQuery(typeof(UniversalFactoryState), typeof(SimId), typeof(UnitSeatTeam), typeof(Health));
            assignments = manager.CreateEntityQuery(typeof(WorkAssignment), typeof(Health));
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            minimumCost = new float2(float.PositiveInfinity);
            for (int i = 0; i < catalog.Value.Count; i++)
            {
                var d = catalog.Value.GetByIndex(i);
                if (d.Identity.Faction == Faction.Atlas && !d.Identity.IsStructure && !d.Identity.IsCommandCore)
                    minimumCost = math.min(minimumCost, new float2(d.Combat.MassCost, d.Combat.EnergyCost));
            }
        }

        public void Dispose()
        {
            factories.Dispose();
            assignments.Dispose();
        }

        void ReadCommitments(AtlasReplayOrders current)
        {
            Array.Clear(commitments, 0, commitments.Length);
            work.Clear();
            assigned.Clear();
            foreach (var seat in manager.GetBuffer<SeatEconomy>(match, true)) economy[seat.SeatIndex] = seat;
            using var jobs = assignments.ToComponentDataArray<WorkAssignment>(Allocator.Temp);
            using var health = assignments.ToComponentDataArray<Health>(Allocator.Temp);
            for (int i = 0; i < jobs.Length; i++)
                if (jobs[i].OrderId != 0 && health[i].Current > 0) assigned.Add(jobs[i].OrderId);

            if (current == null)
            {
                foreach (var order in manager.GetBuffer<WorkOrder>(match, true))
                    if (order.Status <= WorkStatus.Paused) Commit(order);
            }
            else
            {
                foreach (var order in current.ActiveOrPaused) Commit(order);
            }
        }

        void Commit(in WorkOrder order)
        {
            if (!assigned.Contains(order.Id)) return;
            work.Add(order.Id, order);
            if (order.Kind == WorkKind.Repair || !catalog.Value.TryGetById(order.UnitId, out var d)) return;
            var price = WorkCosts.ForUpgrade(order.Kind, order.UpgradeTier, out float mass, out float energy, out _)
                ? new float2(mass, energy) : new float2(d.Combat.MassCost, d.Combat.EnergyCost);
            commitments[order.SeatIndex] += math.max(float2.zero, price - new float2(order.InvestedMass, order.InvestedEnergy));
        }

        public void Observe() => Observe(null);

        internal void Observe(AtlasReplayOrders current)
        {
            uint tick = manager.GetComponentData<MatchState>(match).Tick;
            if (tick != ++lastTick) throw new InvalidOperationException($"Expected tick {lastTick}, got {tick}.");
            ReadCommitments(current);
            using var entities = factories.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                if (manager.GetComponentData<Health>(entity).Current <= 0) continue;
                uint id = manager.GetComponentData<SimId>(entity).Value;
                if (!lines.TryGetValue(id, out var line))
                {
                    line = new Line { Seat = manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex, Factory = id };
                    lines.Add(id, line);
                }
                uint active = manager.GetComponentData<UniversalFactoryState>(entity).ActiveOrderId;
                if (active != 0) line.Busy(work[active]);
                else if (line.PreviousOrder != 0)
                {
                    // The order occupied the factory during this settlement.
                    line.PreviousOrder = 0;
                }
                else
                {
                    var idle = line.ObserveIdle(tick, economy[line.Seat], commitments[line.Seat], minimumCost);
                    IdleTick?.Invoke(tick, line.Seat, id, idle.Reason, idle.Funds, commitments[line.Seat], minimumCost);
                }
            }
        }

        IEnumerable<Line> Seat(byte seat) => lines.Values.Where(l => l.Seat == seat);
        public uint LongestUnexplained(byte seat) => Seat(seat).Select(l => l.LongestUnexplained).DefaultIfEmpty().Max();
        public int Restarts(byte seat) => Seat(seat).Sum(l => (int)l.Restarts);

        public void Write(MatchLaunchConfig config, int team, byte seat)
        {
            var rows = Seat(seat).OrderBy(l => l.Factory).ToArray();
            var worst = rows.OrderByDescending(l => l.Longest.Length).FirstOrDefault() ?? new Line();
            var open = rows.OrderByDescending(l => l.LongestUnexplained).FirstOrDefault() ?? new Line();
            var gap = worst.Longest;
            TestContext.WriteLine("factoryIdleHeader,map,seed,version,isolatedTeam,seat,factories,longest,factory,start," +
                "lowMass,lowEnergy,committed,other,restarts,unexplained,unexplainedFactory,unexplainedEnd,paused,blocked,noProgress");
            TestContext.WriteLine($"factoryIdle,{config.MapPreset},{config.Seed},{config.AtlasOpening},{team},{seat}," +
                $"{rows.Length},{gap.Length},{worst.Factory},{gap.Start},{gap.LowMass},{gap.LowEnergy},{gap.Committed},{gap.Other}," +
                $"{Restarts(seat)},{open.LongestUnexplained},{open.Factory},{open.UnexplainedEnd}," +
                $"{rows.Sum(l => (int)l.Paused)},{rows.Sum(l => (int)l.Blocked)},{rows.Sum(l => (int)l.NoProgress)}");
        }
    }
}

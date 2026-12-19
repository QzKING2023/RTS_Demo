using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;

namespace RtsDemo.Tests
{
    public class AtlasOpeningMatrixTests
    {
        sealed class Timeline
        {
            public uint Accepted, Paid, Complete, Income, FirstLoss, FirstHit, FirstDamage, Order;
            public double MassSpent, EnergySpent;
            public SeatEconomy End;
            public Unity.Mathematics.float2 Site;

            readonly Dictionary<uint, (uint accepted, uint paid)> starts = new();

            public void Observe(uint tick, SeatEconomy economy, DynamicBuffer<WorkOrder> orders)
            {
                End = economy;
                MassSpent += economy.MassSpent;
                EnergySpent += economy.EnergySpent;
                if (Income != 0) return;
                if (Complete == 0)
                {
                    Accepted = Paid = Order = 0;
                    Site = default;
                }
                foreach (var order in orders)
                {
                    if (order.SeatIndex != economy.SeatIndex || order.UnitId != 107 || order.Kind != WorkKind.Construction) continue;
                    if (order.Status == WorkStatus.Canceled) continue;
                    if (!starts.TryGetValue(order.Id, out var start)) start.accepted = tick;
                    if (start.paid == 0 && order.InvestedMass > 0) start.paid = tick;
                    starts[order.Id] = start;
                    if (Complete != 0 || (Accepted != 0 && order.Status != WorkStatus.Complete)) continue;
                    Order = order.Id;
                    Site = order.Position;
                    (Accepted, Paid) = start;
                    if (order.Status == WorkStatus.Complete) Complete = tick;
                }
                if (economy.TotalMassGenerated > 0)
                {
                    Assert.That(Complete, Is.Positive, $"Seat {economy.SeatIndex} tick={tick} order={Order}");
                    Income = tick;
                }
            }
        }

        [Test]
        public void CanceledMineDoesNotGetCreditForItsReplacement()
        {
            using var game = new CombatTestWorld(new[] { CombatTestWorld.Funded(0, 3, 4), CombatTestWorld.Funded(4, 12, 4) });
            var orders = game.Orders;
            var row = new Timeline();
            var economy = new SeatEconomy();
            orders.Add(new WorkOrder { Id = 1, UnitId = 107, Kind = WorkKind.Construction, InvestedMass = 1 });
            row.Observe(1, economy, orders);
            orders.ElementAt(0).Status = WorkStatus.Canceled;
            var site = new Unity.Mathematics.float2(14, 30);
            orders.Add(new WorkOrder { Id = 2, UnitId = 107, Kind = WorkKind.Construction, Position = site });
            row.Observe(2, economy, orders);
            orders.ElementAt(1).InvestedMass = 35;
            orders.ElementAt(1).Status = WorkStatus.Complete;
            row.Observe(3, economy, orders);
            economy.TotalMassGenerated = 1;
            row.Observe(4, economy, orders);
            Assert.That(row.Site, Is.EqualTo(site));
            Assert.That((row.Order, row.Accepted, row.Paid, row.Complete, row.Income), Is.EqualTo((2u, 2u, 3u, 3u, 4u)));
        }

        static Timeline[] Run(MatchLaunchConfig config, int team, List<TickDigest> trace)
        {
            using var game = new SpectatorEntryFixture(config);
            var manager = game.Manager;
            var match = game.Match;
            // Keep enemy units and fog in place. Only suppress the opposing team's decisions.
            var controlled = manager.GetBuffer<AiControlledSeat>(match);
            for (int i = controlled.Length - 1; team >= 0 && i >= 0; --i)
                if (config.Seats[controlled[i].SeatIndex].TeamIndex != team) controlled.RemoveAt(i);

            var rows = Enumerable.Range(0, MatchLaunchConfig.SeatCount).Select(_ => new Timeline()).ToArray();
            using var units = manager.CreateEntityQuery(ComponentType.ReadOnly<Health>(), ComponentType.ReadOnly<UnitSeatTeam>());
            var previous = new Dictionary<Entity, float>();
            while (!game.State.Finished && game.State.Tick < 1800)
            {
                game.Step();
                uint tick = game.State.Tick;
                trace?.Add(TickDigest.Capture(manager, match));
                using var entities = units.ToEntityArray(Allocator.Temp);
                using var health = units.ToComponentDataArray<Health>(Allocator.Temp);
                using var teams = units.ToComponentDataArray<UnitSeatTeam>(Allocator.Temp);
                for (int i = 0; i < entities.Length; i++)
                {
                    var row = rows[teams[i].SeatIndex];
                    if (row.FirstHit == 0 && previous.TryGetValue(entities[i], out float hp) && hp > health[i].Current)
                        row.FirstHit = tick;
                    previous[entities[i]] = health[i].Current;
                }
                var orders = manager.GetBuffer<WorkOrder>(match, true);
                foreach (var economy in manager.GetBuffer<SeatEconomy>(match, true))
                    rows[economy.SeatIndex].Observe(tick, economy, orders);
                foreach (var ledger in manager.GetBuffer<SeatLedger>(match, true))
                {
                    var row = rows[ledger.SeatIndex];
                    if (row.FirstLoss == 0 && ledger.Lost > 0) row.FirstLoss = tick;
                    if (row.FirstDamage == 0 && ledger.TotalDamageDealt > 0) row.FirstDamage = tick;
                }
            }
            foreach (var seat in config.Seats.Where(s => s.Enabled && (team < 0 || s.TeamIndex == team)))
            {
                var r = rows[seat.SeatIndex];
                var e = r.End;
                uint discovery = 0, arrived = 0, issued = 0;
                foreach (var action in manager.GetBuffer<AiDoctrineEvent>(match, true))
                {
                    if (action.SeatIndex != seat.SeatIndex || !action.Position.Equals(r.Site)) continue;
                    if (action.EventKind == AiEventKind.DepositDiscovered && discovery == 0) discovery = action.Tick;
                    if (action.EventKind == AiEventKind.BuilderArrived && arrived == 0) arrived = action.Tick;
                    if (action.EventKind == AiEventKind.ConstructionOrdered && action.OrderId == r.Order) issued = action.Tick;
                }
                if (config.AtlasOpening == AtlasOpeningVersion.Spectator && r.Accepted != 0)
                    Assert.That(discovery > 0 && discovery <= arrived && arrived <= issued && issued <= r.Accepted,
                        Is.True, $"Seat {seat.SeatIndex} site={r.Site} discovery={discovery} arrived={arrived} issued={issued} accepted={r.Accepted}");
                var pending = string.Join("+", manager.GetBuffer<WorkOrder>(match, true).AsNativeArray().ToArray()
                    .Where(o => o.SeatIndex == seat.SeatIndex && o.Status is WorkStatus.Active or WorkStatus.Paused)
                    .Select(o => $"{o.UnitId}/{o.Id}/{o.Status}"));
                TestContext.WriteLine(FormattableString.Invariant($"mine,{config.MapPreset},{config.Seed},{config.AtlasOpening},{team},{seat.SeatIndex},{game.State.Tick},{r.Order},{r.Site.x},{r.Site.y},{discovery},{arrived},{issued},{r.Accepted},{r.Paid},{r.Complete},{r.Income},{r.FirstDamage},{r.FirstHit},{r.FirstLoss},{e.TotalMassGenerated:F3},{e.TotalMassReclaimed:F3},{r.MassSpent:F3},{r.EnergySpent:F3},{e.MassStored:F3},{e.EnergyStored:F3},{pending}"));
            }
            return rows;
        }

        [Test, Timeout(600000)]
        public void OriginalMaps([Values(1, 2, 3, 4)] int size, [Values(42u, 20261218u)] uint seed)
        {
            foreach (var version in new[] { AtlasOpeningVersion.LegacyC0, AtlasOpeningVersion.SearchOnly,
                         AtlasOpeningVersion.BudgetOnly, AtlasOpeningVersion.Spectator })
            {
                var config = AtlasOpeningFixture.Config(size, seed, version);
                if (version != AtlasOpeningVersion.Spectator) { Run(config, -1, null); continue; }
                var expected = new List<TickDigest>();
                var live = Run(config, -1, expected);
                var actual = new List<TickDigest>();
                var income = new uint[MatchLaunchConfig.SeatCount];
                using (var batch = BatchMatchRunner.Start(new BatchMatchRequest(config, 1,
                    BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed), Path.Combine(Path.GetTempPath(), Guid.NewGuid()+".json")))
                {
                    batch.TickCompleted += (manager, match) =>
                    {
                        actual.Add(TickDigest.Capture(manager, match));
                        foreach (var e in manager.GetBuffer<SeatEconomy>(match, true))
                            if (income[e.SeatIndex] == 0 && e.TotalMassGenerated > 0)
                                income[e.SeatIndex] = manager.GetComponentData<MatchState>(match).Tick;
                    };
                    batch.Advance(1800);
                    Assert.That(batch.Error, Is.Null);
                }
                Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
                CollectionAssert.AreEqual(live.Select(r => r.Income), income);
                foreach (int team in new[] { 0, 1 })
                {
                    var isolated = Run(config, team, null);
                    foreach (var seat in config.Seats.Where(s => s.Enabled && s.TeamIndex == team))
                    {
                        var r = isolated[seat.SeatIndex];
                        Assert.That(r.Income, Is.InRange(1u, 1800u), $"Seat {seat.SeatIndex}");
                        Assert.That(r.Accepted > 0 && r.Accepted <= r.Paid && r.Paid <= r.Complete &&
                            r.Complete <= r.Income, Is.True, $"Seat {seat.SeatIndex} settlement");
                    }
                }
            }
        }
    }
}

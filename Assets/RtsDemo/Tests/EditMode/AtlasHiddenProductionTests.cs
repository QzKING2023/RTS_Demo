using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;

namespace RtsDemo.Tests
{
    public class AtlasHiddenProductionTests
    {
        // Run actual production in the other half of the fjord. This changes the global
        // serials of our OWN orders and units, without changing any legal observation.
        [TestCase(0)]
        [TestCase(4)]
        public void DistantIndustryCannotAffectAnUnawareOpponentsOpening(int seat)
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            using var quiet = new SpectatorEntryFixture(config);
            using var busy = new SpectatorEntryFixture(config);
            AtlasOpeningFixture.Isolate(quiet.Manager, quiet.Match, config, seat / 4);
            var idle = new Observer(quiet, seat);
            var active = new Observer(busy, seat);
            // Cover the first front-line deliveries and simultaneous extraction by two mines
            // on both sides. The patrols have not yet encountered one another in this opening.
            const int ticks = 53 * MatchState.TickRate;
            for (int tick = 1; tick <= ticks; tick++)
            {
                idle.Step();
                active.Step();
                string label = $"tick={tick} seat={seat}";
                CollectionAssert.AreEqual(idle.Visible, active.Visible, label + " roster and actual orders");
                CollectionAssert.AreEqual(idle.Options, active.Options, label + " alternatives and ranking");
                CollectionAssert.AreEqual(idle.Decisions, active.Decisions, label + " dispatch");
                Assert.That(idle.Seat.End, Is.EqualTo(active.Seat.End), label + " settlement");
            }
            Assert.That(idle.OpposingProducts, Is.Zero);
            Assert.That(active.OpposingProducts, Is.Positive);
            Assert.That(idle.RawIds, Is.Not.EqualTo(active.RawIds));
            Assert.That(idle.Orders, Is.Not.EqualTo(active.Orders));
            Assert.That(active.Moves, Is.Positive);
            Assert.That(active.Choices, Is.GreaterThan(active.Moves));
            Assert.That(active.Seat.CombatDeliveries, Is.Not.Empty);
            Assert.That(active.Seat.SecondIncomeTick, Is.Positive);
            CollectionAssert.AreEqual(idle.Work(), active.Work());
            CollectionAssert.AreEqual(idle.Events(), active.Events());
            var a = idle.Seat.Decisions;
            var b = active.Seat.Decisions;
            Assert.That(a.Count, Is.GreaterThan(2));
            Assert.That(b.Count, Is.EqualTo(a.Count));
            for (int i = 0; i < a.Count; i++)
            {
                Assert.That(idle.Factory(a[i].Decision), Is.EqualTo(active.Factory(b[i].Decision)));
                CollectionAssert.AreEqual(a[i].Candidates, b[i].Candidates);
                CollectionAssert.AreEqual(a[i].Excluded, b[i].Excluded);
            }
            TestContext.WriteLine($"privateProduction,{seat},{ticks},{active.OpposingProducts},{active.Choices},{active.Moves},{a.Count},{b.Sum(d => d.Candidates.Length + d.Excluded.Length)}");
        }

        sealed class Observer
        {
            readonly SpectatorEntryFixture game;
            readonly int seat;
            readonly AtlasSettlementObserver ledger = new();
            readonly Dictionary<uint, uint> local = new() { [0] = 0 };
            readonly Dictionary<uint, uint> orders = new() { [0] = 0 };
            public AtlasSeatTimeline Seat => ledger.Seats[(byte)seat];
            public int OpposingProducts => ledger.Seats[(byte)(4 - seat)].CombatDeliveries.Count;
            public IEnumerable<uint> RawIds => local.Keys;
            public IEnumerable<uint> Orders => orders.Keys;
            public int Choices, Moves;
            public readonly List<(uint, ushort, UnitPose, LandOrder)> Visible = new();
            public readonly List<AtlasTacticalOption> Options = new();
            public readonly List<AtlasTacticalDecision> Decisions = new();

            public Observer(SpectatorEntryFixture game, int seat)
            {
                this.game = game;
                this.seat = seat;
                ledger.Attach(game.Manager, game.Match);
                AtlasTacticalTrace.Attach(game.Manager, game.Match);
            }

            DynamicBuffer<T> Read<T>() where T : unmanaged, IBufferElementData =>
                game.Manager.GetBuffer<T>(game.Match, true);

            public void Step()
            {
                game.Step();
                var m = game.Manager;
                ledger.Observe(m, game.Match);
                Visible.Clear();
                using var query = m.CreateEntityQuery(typeof(UnitSeatTeam), typeof(TeamIntel), typeof(Health));
                using var units = query.ToEntityArray(Allocator.Temp);
                foreach (var unit in units)
                {
                    if (m.GetComponentData<UnitSeatTeam>(unit).SeatIndex != seat)
                    {
                        Assert.That(m.GetComponentData<TeamIntel>(unit).ForTeam(seat / 4).Mask,
                            Is.EqualTo(IntelMask.None), $"public contact at {game.State.Tick}");
                        continue;
                    }
                    Visible.Add((m.GetComponentData<SimId>(unit).Value, m.GetComponentData<UnitIdentity>(unit).UnitId,
                        m.GetComponentData<UnitPose>(unit), m.GetComponentData<LandOrder>(unit)));
                }
                // Renumber only identifiers. Never sort candidates, decisions or events after filtering.
                Visible.Sort((a,b) => a.Item1.CompareTo(b.Item1));
                for (int i = 0; i < Visible.Count; i++)
                {
                    var (id, type, pose, command) = Visible[i];
                    local.TryAdd(id, (uint)local.Count);
                    Visible[i] = (local[id], type, pose, command);
                }
                foreach (var row in Read<WorkOrder>())
                    if (row.SeatIndex == seat) orders.TryAdd(row.Id, (uint)orders.Count);
                foreach (var row in Read<AtlasTacticalObservation>())
                    Assert.That(row.Seat, Is.Not.EqualTo(seat));
                Options.Clear();
                Decisions.Clear();
                foreach (var row in Read<AtlasTacticalOption>())
                {
                    if (row.Seat != seat) continue;
                    var option = row;
                    option.Actor = local[row.Actor];
                    Options.Add(option);
                    Choices++;
                }
                foreach (var row in Read<AtlasTacticalDecision>())
                {
                    if (row.Seat != seat) continue;
                    var d = row;
                    d.Actor = local[row.Actor];
                    d.Choice.Actor = local[row.Choice.Actor];
                    Decisions.Add(d);
                    if (d.Written) Moves++;
                }
            }

            public IEnumerable<WorkOrder> Work()
            {
                var values = Read<WorkOrder>().AsNativeArray().ToArray();
                foreach (var row in values)
                {
                    if (row.SeatIndex != seat) continue;
                    var w = row;
                    w.Id = orders[w.Id];
                    w.ProducerId = local[w.ProducerId];
                    w.TargetId = local[w.TargetId];
                    yield return w;
                }
            }

            public IEnumerable<AiDoctrineEvent> Events()
            {
                var values = Read<AiDoctrineEvent>().AsNativeArray().ToArray();
                uint sequence = 0;
                foreach (var row in values)
                {
                    if (row.SeatIndex != seat) continue;
                    var e = row;
                    e.Sequence = ++sequence;
                    e.ActorSimId = local[e.ActorSimId];
                    e.OrderId = orders[e.OrderId];
                    yield return e;
                }
            }

            public AtlasFactoryDecision Factory(AtlasFactoryDecision d)
            {
                d.Factory = local[d.Factory];
                d.CurrentOrder = orders[d.CurrentOrder];
                d.Command.FactorySimId = local[d.Command.FactorySimId];
                d.Command.NewOrderId = orders[d.Command.NewOrderId];
                d.Start = 0; // Offset into a shared diagnostic buffer.
                d.CommandIndex = d.CommandIndex < 0 ? -1 : 0;
                return d;
            }
        }
    }
}

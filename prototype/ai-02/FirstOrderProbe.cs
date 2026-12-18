// Historical C0 experiment. Run-C0Probe.ps1 installs this fixture into a disposable export.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class FirstOrderProbe
    {
        enum Choice { Original, Linebacker, Upgrade }
        enum Slot { Busy, OtherTier, Bare, OtherModule, Recovery, NoSite, Both }

        static SpectatorEntryFixture Ordinary()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            return new SpectatorEntryFixture(MatchLaunchConfig.CreateDefault(1, MapPreset.TwinStraits, 42), catalog);
        }

        sealed class Census
        {
            readonly List<Slot> visits = new();
            readonly List<(uint tick, uint factory)> both = new();
            readonly HashSet<uint> seen = new();
            int episodes, canFundUpgrade, canFund111;

            public void Add(DoctrineContext c, FriendlyUnit u, Slot slot)
            {
                visits.Add(slot);
                if (slot == Slot.Busy) seen.Remove(u.Id);
                if (slot != Slot.Both) return;
                if (seen.Add(u.Id)) episodes++;
                if (c.Budget.CanFund(c.Budget.Quote(u, u.Definition, WorkKind.FactoryUpgrade, upgrade: TechTier.T2)))
                    canFundUpgrade++;
                Assert.That(c.Catalog.Value.TryGetById(111, out var product));
                if (c.Budget.CanFund(u, product)) canFund111++;
                both.Add((c.Tick, u.Id));
            }

            public void Report(SpectatorEntryFixture game, int seat)
            {
                var orders = game.Manager.GetBuffer<WorkOrder>(game.Match).AsNativeArray().ToArray();
                var requests = game.Manager.GetBuffer<AiDoctrineEvent>(game.Match).AsNativeArray().ToArray()
                    .Where(e => e.SeatIndex == seat && (e.EventKind == AiEventKind.ProductionOrdered ||
                        e.EventKind == AiEventKind.FactoryRetooled || e.EventKind == AiEventKind.TierRequested))
                    .ToDictionary(e => (e.Tick, e.ActorSimId));
                string Outcome((uint tick, uint factory) key)
                {
                    if (!requests.TryGetValue(key, out var request)) return "no-request";
                    var order = orders.SingleOrDefault(o => o.SeatIndex == seat && o.ProducerId == key.factory &&
                        o.Id == request.OrderId);
                    if (order.Id == 0) return "no-order";
                    return $"{order.Kind}/{order.UnitId}/{order.Status}";
                }
                var counts = string.Join(" ", visits.GroupBy(v => v).Select(g => $"{g.Key}={g.Count()}"));
                var results = string.Join(" ", both.GroupBy(Outcome).Select(g => $"{g.Key}={g.Count()}"));
                var initial = both.Count == 0 ? "none" : $"{both[0]} {Outcome(both[0])}";
                TestContext.WriteLine($"seat={seat} visits={visits.Count} {counts} episodes={episodes} " +
                    $"budget-ok-111={canFund111} budget-ok-T2={canFundUpgrade} first={initial} {results}");
            }
        }

        [Test, Timeout(360000)]
        public void OrdinaryOpportunities()
        {
            // Check observer neutrality against an independent unobserved run, including Tick 0.
            var expected = new List<TickDigest>();
            using (var baseline = Ordinary())
            {
                expected.Add(TickDigest.Capture(baseline.Manager, baseline.Match));
                while (!baseline.State.Finished && baseline.State.Tick < 36000)
                {
                    baseline.Step();
                    expected.Add(TickDigest.Capture(baseline.Manager, baseline.Match));
                }
                baseline.AssertAssassination();
            }
            var seats = new Dictionary<byte, Census> { [0] = new(), [4] = new() };
            using var game = Ordinary();
            AtlasFactionDoctrine.Probe = (c, u, p, restoring) =>
            {
                seats[u.Seat].Add(c, u, Inspect(c, u, p, restoring, out _));
                return false;
            };
            var actual = new List<TickDigest> { TickDigest.Capture(game.Manager, game.Match) };
            while (!game.State.Finished && game.State.Tick < 36000)
            {
                game.Step();
                actual.Add(TickDigest.Capture(game.Manager, game.Match));
            }
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            TestContext.WriteLine($"ticks={game.State.Tick} winner={game.State.WinningTeam} matching={actual.Count}");
            foreach (var seat in seats) seat.Value.Report(game, seat.Key);
        }

        [Test, Timeout(360000)]
        public void FirstOrdinaryPair()
        {
            var produce = RunBranch(Choice.Linebacker);
            var upgrade = RunBranch(Choice.Upgrade);
            Assert.That(TickDigest.FirstDifference(produce.history, upgrade.history), Is.Null);
            Assert.That(produce.input, Is.EqualTo(upgrade.input));
            TestContext.WriteLine($"matching before choice={produce.history.Count}, {produce.input}");
        }

        static (List<TickDigest> history, string input) RunBranch(Choice choice)
        {
            using var game = Ordinary();
            var manager = game.Manager;
            var match = game.Match;
            var history = new List<TickDigest>();
            uint tick = 0, factory = 0, first = 0;
            Entity producer = Entity.Null;
            float mid = 0, halfWidth = 0;
            string input = null;
            SeatEconomy before = default;
            AtlasFactionDoctrine.Probe = (c, u, p, restoring) =>
            {
                if (first != 0 || u.Seat != 0 || Inspect(c, u, p, restoring, out var exit) != Slot.Both) return false;
                tick = c.Tick;
                factory = u.Id;
                producer = u.Entity;
                before = c.Observation.Economy;
                mid = c.Map.Value.Size.x * c.Map.Value.CellSize / 2f;
                halfWidth = 2 * c.Map.Value.CellSize;
                input = $"t={tick} factory={factory} 111@{exit} or T2 stock={before.MassStored:R}/{before.EnergyStored:R} " +
                    $"income={c.Budget.Generation} committed={c.Budget.Committed} budget={c.Budget.Available} " +
                    $"contacts={c.Observation.Contacts.Count} roles={string.Join(",", p.RoleWeights)} band={mid-halfWidth}..{mid+halfWidth}";
                first = Submit(c, u, exit, choice);
                return true;
            };
            using var units = manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(UnitPose));
            var births = new Dictionary<Entity, uint>();
            var delivered = new HashSet<uint>();
            var wrecks = new HashSet<uint>();
            var losses = new int[2];
            string firstProduct = "none", firstT2 = "none", arrival = "none";
            uint closed = 0, firstOrderArrival = 0, destroyed = 0;
            Entity firstUnit = Entity.Null;
            while (!game.State.Finished && game.State.Tick < 36000)
            {
                if (first == 0) history.Add(TickDigest.Capture(manager, match));
                var lastId = game.State.NextSimId;
                game.Step();
                var now = game.State.Tick;
                // Census already-existing wrecks before the fork so a loss on the fork tick counts.
                if (first == 0 || (now - tick < 1800 && !game.State.Finished))
                {
                    using var bodies = units.ToEntityArray(Allocator.Temp);
                    foreach (var e in bodies)
                        if (manager.HasComponent<Wreckage>(e) && wrecks.Add(manager.GetComponentData<SimId>(e).Value) &&
                            first != 0 && math.abs(manager.GetComponentData<UnitPose>(e).Position.x - mid) <= halfWidth)
                            losses[manager.GetComponentData<UnitSeatTeam>(e).TeamIndex]++;
                }
                if (first == 0) continue;
                if (destroyed == 0 && !manager.HasComponent<Health>(producer))
                {
                    Assert.That(manager.HasComponent<Wreckage>(producer));
                    destroyed = now;
                }
                var orders = manager.GetBuffer<WorkOrder>(match);
                if (now == tick) Accepted(orders, first, factory, choice);
                foreach (var order in orders)
                {
                    if (order.ProducerId != factory || order.Id < first) continue;
                    if (order.Id == first && order.Status > WorkStatus.Paused && closed == 0)
                    {
                        closed = now;
                        if (order.Status == WorkStatus.Canceled && choice == Choice.Upgrade)
                            Assert.That(destroyed, Is.EqualTo(closed));
                        TestContext.WriteLine($"{choice} order={first} {order.Status}@{now} paid={order.InvestedMass:F2}/{order.InvestedEnergy:F2}");
                    }
                    if (order.Kind != WorkKind.Production || order.Status != WorkStatus.Complete ||
                        !delivered.Add(order.Id)) continue;
                    // A simultaneous ambiguous spawn must fail, not be credited to this order.
                    using var entities = units.ToEntityArray(Allocator.Temp);
                    var unit = entities.ToArray().Single(e => manager.GetComponentData<SimId>(e).Value > lastId &&
                        manager.GetComponentData<UnitSeatTeam>(e).SeatIndex == 0 &&
                        manager.GetComponentData<UnitIdentity>(e).UnitId == order.UnitId);
                    births.Add(unit, order.Id);
                    if (order.Id == first) firstUnit = unit;
                    string product = $"{order.UnitId}#{order.Id}@{now}";
                    if (firstProduct == "none") firstProduct = product;
                    if (firstT2 == "none" && manager.GetComponentData<UnitIdentity>(unit).Tier == TechTier.T2)
                        firstT2 = product;
                }
                if (firstOrderArrival == 0 && firstUnit != Entity.Null && manager.Exists(firstUnit) &&
                    manager.HasComponent<Health>(firstUnit) && manager.GetComponentData<UnitPose>(firstUnit).Position.x >= mid - halfWidth)
                    firstOrderArrival = now;
                if (arrival == "none")
                    foreach (var pair in births)
                        if (manager.Exists(pair.Key) && manager.HasComponent<Health>(pair.Key) &&
                            manager.GetComponentData<UnitPose>(pair.Key).Position.x >= mid - halfWidth)
                        {
                            arrival = $"{manager.GetComponentData<UnitIdentity>(pair.Key).UnitId}#{pair.Value}@{now}";
                            break;
                        }
                if (now - tick == 1799)
                {
                    var econ = manager.GetBuffer<SeatEconomy>(match)[0];
                    TestContext.WriteLine($"{choice} 60s mass/energy-stall-ticks={econ.MassStallTicks-before.MassStallTicks}/" +
                        $"{econ.EnergyStallTicks-before.EnergyStallTicks} band-losses={losses[0]}/{losses[1]} deliveries={delivered.Count}");
                }
            }
            Assert.That(first, Is.Positive);
            TestContext.WriteLine($"{choice} firstProduct={firstProduct} firstT2={firstT2} firstArrival={arrival} " +
                $"through={game.State.Tick} winner={game.State.WinningTeam} orderEnd={closed} " +
                $"firstOrderArrival={firstOrderArrival} factoryLost={destroyed}");
            return (history, input);
        }

        [TearDown]
        public void Reset() => AtlasFactionDoctrine.Probe = null;

        // Called once per factory in the original execution order, before Produce.
        static Slot Inspect(DoctrineContext c, FriendlyUnit u, StrategicPlan plan, bool restoring,
            out float2 exit)
        {
            exit = default;
            var state = c.Factory(u);
            if (c.Active(state.ActiveOrderId, out _) || c.Active(c.Assignment(u).OrderId, out _))
                return Slot.Busy;
            foreach (var command in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match))
                if (command.FactorySimId == u.Id) return Slot.Busy;
            if (state.BaseTier != TechTier.T1) return Slot.OtherTier;
            if (state.ActiveModule == FactoryModuleKind.None) return Slot.Bare;
            if (state.ActiveModule != FactoryModuleKind.Land) return Slot.OtherModule;
            if (restoring || plan.Recovery) return Slot.Recovery;
            Assert.That(c.Catalog.Value.TryGetById(111, out var product));
            Assert.That(product.Identity.Tier, Is.EqualTo(TechTier.T1));
            Assert.That(product.Identity.Domain, Is.EqualTo(CombatDomain.Land));
            return DoctrinePlanning.Site(c, u, product, out exit) ? Slot.Both : Slot.NoSite;
        }

        static uint Submit(DoctrineContext c, FriendlyUnit u, float2 exit, Choice choice)
        {
            if (choice == Choice.Linebacker)
            {
                Assert.That(c.Catalog.Value.TryGetById(111, out var product));
                c.Commands.Retool(u, product, exit, forceProbe: true);
            }
            else
            {
                Assert.That(choice, Is.EqualTo(Choice.Upgrade));
                c.Commands.Retool(u, default, u.Pose.Position, TechTier.T2, forceProbe: true);
            }
            var commands = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match);
            var cmd = commands[commands.Length - 1];
            Assert.That(cmd.FactorySimId, Is.EqualTo(u.Id));
            Assert.That(cmd.NewOrderId, Is.Positive);
            return cmd.NewOrderId;
        }

        static void Accepted(DynamicBuffer<WorkOrder> orders, uint id, uint factory, Choice choice)
        {
            var order = orders.AsNativeArray().ToArray().Single(o => o.Id == id);
            bool upgrade = choice == Choice.Upgrade;
            Assert.That(order.SeatIndex, Is.Zero);
            Assert.That(order.ProducerId, Is.EqualTo(factory));
            Assert.That(order.Kind, Is.EqualTo(upgrade ? WorkKind.FactoryUpgrade : WorkKind.Production));
            Assert.That(order.UnitId, Is.EqualTo(upgrade ? 108 : 111));
            Assert.That(order.UpgradeTier, Is.EqualTo(upgrade ? TechTier.T2 : (TechTier)0));
            Assert.That(order.Status, Is.EqualTo(WorkStatus.Active));
        }

        // As in DevelopmentDecisionTests, identify one heavy contact and control the two income sources.
        static CombatTestWorld Controlled(int mass, int energy, bool sea = false)
        {
            var seat = CombatTestWorld.Funded(0, 4, 4, 101, 108, 106, 107, 109, 111, 113);
            seat.StartingMass = mass;
            seat.StartingEnergy = energy;
            var w = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 4, 101, 102) },
                32, 10, deposits: new[] { new int2(4, 6) },
                terrain: (x, _) => new MapCell(sea && x >= 10 && x <= 21 ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: def =>
                {
                    if (def.UnitId == 107) def.Economy.ExtractionRate = 12;
                    if (def.UnitId == 109) def.Economy.EnergyGeneration = 48;
                });
            w.Place(w.Units[1], sea ? 62 : 22, 18);
            w.Place(w.Units[3], 18, 26);
            w.Manager.SetComponentData(w.Units[1], new UniversalFactoryState
                { BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land });
            w.EnableAi(42, 0);
            w.Manager.SetComponentData(w.Units.Last(), new TeamIntel
                { Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = w.Pose(w.Units.Length - 1).Position } });
            return w;
        }

        [Test]
        public void OriginalRetoolDoesNotSubmitOnLeanBudget()
        {
            using var w = Controlled(90, 360);
            int calls = 0;
            AtlasFactionDoctrine.Probe = (c, u, p, restoring) =>
            {
                calls++;
                Assert.That(Inspect(c, u, p, restoring, out _), Is.EqualTo(Slot.Both));
                Assert.That(c.Budget.Available, Is.EqualTo(new float2(126, 504)));
                c.Commands.Retool(u, default, u.Pose.Position, TechTier.T2);
                Assert.That(c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match).Length, Is.Zero);
                return true;
            };
            w.StepAiFull();
            Assert.That(calls, Is.EqualTo(1));
            Assert.That(w.Events.Any(e => e.EventKind == AiEventKind.TierRequested), Is.False);
            Assert.That(w.Orders.Length, Is.Zero);
        }

        [Test]
        public void OneOptionOverDeepWaterAndNoneWhileUpgrading()
        {
            using var w = Controlled(210, 720, sea: true);
            var states = new List<Slot>();
            AtlasFactionDoctrine.Probe = (c, u, p, restoring) =>
            {
                var slot = Inspect(c, u, p, restoring, out _);
                states.Add(slot);
                if (states.Count == 1)
                {
                    Assert.That(slot, Is.EqualTo(Slot.NoSite));
                    Assert.That(c.Catalog.Value.TryGetById(111, out var product));
                    // Every cell in the factory's 12-unit reach is deep water. Send an invalid
                    // request too, so a missing product can be distinguished from a rejected one.
                    var badExit = u.Pose.Position + new float2(4, 0);
                    Assert.That(UnitPlacement.TryPlace(ref w.Map, product, badExit, out _), Is.False);
                    c.Commands.Retool(u, product, badExit);
                }
                return true;
            };
            w.StepAiFull();
            Assert.That(w.Events.Any(e => e.ActorSimId == 2 && e.UnitId == 111));
            Assert.That(w.Orders.Length, Is.Zero);
            var cmd = new FactoryRetoolCommand { FactorySimId = 2, NewOrderId = 2, UpgradeBaseTier = TechTier.T2 };
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(cmd);
            w.StepFull(14);
            Accepted(w.Orders, 2, 2, Choice.Upgrade);
            w.StepAiFull();
            Assert.That(states, Is.EqualTo(new[] { Slot.NoSite, Slot.Busy }));
            // Other actors may place orders at Tick 16. Use a fresh ID so only the occupied
            // factory prevents admission, then check the specific actor, not the whole seat.
            foreach (var o in w.Orders)
                TestContext.WriteLine($"Tick 16: order={o.Id} producer={o.ProducerId} {o.Kind}/{o.UnitId}");
            cmd.NewOrderId = w.Orders.AsNativeArray().ToArray().Max(o => o.Id) + 1;
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(cmd);
            w.StepFull();
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o => o.Id == cmd.NewOrderId), Is.False);
            w.StepFull(164);
            var only = w.Orders.AsNativeArray().ToArray().Single(o => o.ProducerId == 2);
            Assert.That(only.Id, Is.EqualTo(2));
            Assert.That(only.Status, Is.EqualTo(WorkStatus.Complete));
        }

        [TestCase(210, 720), TestCase(90, 360)]
        public void SameStartDifferentFirstOrders(int mass, int energy)
        {
            TickDigest start = null;
            foreach (var choice in new[] { Choice.Original, Choice.Linebacker, Choice.Upgrade })
            {
                using var w = Controlled(mass, energy);
                var digest = TickDigest.Capture(w.Manager, w.Match);
                start ??= digest;
                Assert.That(TickDigest.FirstDifference(new[] { start }, new[] { digest }), Is.Null);
                uint last = w.State.NextSimId, id = 0;
                int calls = 0;
                AtlasFactionDoctrine.Probe = (c, u, p, restoring) =>
                {
                    calls++;
                    Assert.That(Inspect(c, u, p, restoring, out var exit), Is.EqualTo(Slot.Both));
                    Assert.That(c.Budget.Committed, Is.EqualTo(float2.zero));
                    Assert.That(c.Budget.Available, Is.EqualTo(new float2(mass + 36, energy + 144)));
                    if (choice == Choice.Original) return false;
                    id = Submit(c, u, exit, choice);
                    return true;
                };
                w.StepAiFull();
                Assert.That(calls, Is.EqualTo(1));
                Assert.That(w.Orders.Length, Is.EqualTo(1));
                if (choice == Choice.Original)
                {
                    TestContext.WriteLine($"original={w.Orders[0].Kind}/{w.Orders[0].UnitId} tier={w.Orders[0].UpgradeTier}");
                    Accepted(w.Orders, w.Orders[0].Id, 2, mass == 210 ? Choice.Upgrade : Choice.Linebacker);
                    continue;
                }
                Accepted(w.Orders, id, 2, choice);
                bool upgrade = choice == Choice.Upgrade;
                int ticks = upgrade ? 180 : 90;
                w.StepFull(ticks - 2);
                Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
                w.StepFull();
                var order = w.Orders[0];
                Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(order.InvestedMass, Is.EqualTo(upgrade ? 140 : 35).Within(.01));
                Assert.That(order.InvestedEnergy, Is.EqualTo(upgrade ? 480 : 120).Within(.01));
                Assert.That(w.Manager.GetComponentData<UniversalFactoryState>(w.Units[1]).BaseTier,
                    Is.EqualTo(upgrade ? TechTier.T2 : TechTier.T1));
                Assert.That(w.State.NextSimId - last, Is.EqualTo(upgrade ? 0 : 1));
                if (!upgrade)
                    Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Find(last + 1)).UnitId, Is.EqualTo(111));
                var econ = w.Economy[0];
                Assert.That(econ.AnyStallTicks, Is.Zero);
                Assert.That(econ.MassStored, Is.EqualTo(mass + (upgrade ? -68 : 1)).Within(.01));
                Assert.That(econ.EnergyStored, Is.EqualTo(energy + (upgrade ? -192 : 24)).Within(.01));
                TestContext.WriteLine($"{choice} order={id} complete={w.State.Tick} stock={econ.MassStored:F2}/{econ.EnergyStored:F2}");
                FollowToHammer(w, choice, mass);
            }
        }

        // Same continuation on both sides. Upgrade if still T1, then request one Hammer.
        static void FollowToHammer(CombatTestWorld w, Choice choice, int mass)
        {
            uint next = 2;
            if (w.Manager.GetComponentData<UniversalFactoryState>(w.Units[1]).BaseTier == TechTier.T1)
            {
                w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
                    { FactorySimId = 2, NewOrderId = next++, UpgradeBaseTier = TechTier.T2 });
                w.StepFull(180);
            }
            Assert.That(w.Manager.GetComponentData<UniversalFactoryState>(w.Units[1]).BaseTier, Is.EqualTo(TechTier.T2));
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = next, TargetUnitId = 115,
                TargetModule = FactoryModuleKind.Land, ExitPosition = new float2(30, 18)
            });
            uint previous = w.State.NextSimId;
            w.StepFull();
            int index = w.Orders.Length - 1;
            Assert.That(w.Orders[index].Id, Is.EqualTo(next));
            while (w.State.Tick < 600 && w.Orders[index].Status == WorkStatus.Active) w.StepFull();
            var order = w.Orders[index];
            if (order.Status == WorkStatus.Complete)
                Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Find(previous + 1)).UnitId, Is.EqualTo(115));
            if (mass == 210)
            {
                Assert.That(order.Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(w.State.Tick, Is.EqualTo(choice == Choice.Upgrade ? 360 : 450));
            }
            TestContext.WriteLine($"{choice} 115: {order.Status}@{w.State.Tick} progress={order.Progress:F4} " +
                $"stall-ticks={w.Economy[0].MassStallTicks}/{w.Economy[0].EnergyStallTicks}");
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasPowerRecoveryTests
    {
        sealed class Decisions : IFactionDoctrine
        {
            readonly AtlasFactionDoctrine atlas = new();
            public Faction Faction => Faction.Atlas;
            public readonly List<uint> Stalled = new();

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                if (context.Observation.Economy.EnergyStalled) Stalled.Add(context.Tick);
                atlas.Apply(plan, context);
            }
        }

        sealed class Scenario : IDisposable
        {
            public readonly CombatTestWorld Game = new(new[]
            {
                CombatTestWorld.Funded(0, 5, 5), CombatTestWorld.Funded(4, 28, 5)
            }, 32, 12, deposits: new[] { new int2(3, 5), new int2(5, 3) });
            readonly AtlasSettlementObserver observer = new();
            public readonly Decisions Decisions = new();
            public uint FirstGenerator, SecondGenerator, Engineer;
            public AtlasSeatTimeline Seat => observer.Seats[0];
            public FactoryOrderOutcome Tank => Seat.Orders[0];
            public uint Tick => Game.State.Tick;
            public void Dispose() => Game.Dispose();

            public void Step(bool ai = true)
            {
                if (ai) Game.StepAiFull();
                else Game.StepFull();
                observer.Observe(Game.Manager, Game.Match);
            }

            uint Build(ushort product, float2 site)
            {
                uint order = (uint)Game.Orders.Length + 1;
                Game.Orders.Add(new WorkOrder
                {
                    Id = order, ProducerId = Game.Manager.GetComponentData<SimId>(Game.Units[0]).Value,
                    Kind = product == 106 ? WorkKind.Production : WorkKind.Construction,
                    UnitId = product, Position = site
                });
                StreamingEconomyTests.Assign(Game, 0, order);
                for (int i = 0; i < 90; i++) Step(false);
                var result = Game.Orders[(int)order - 1];
                Assert.That(result.Status, Is.EqualTo(WorkStatus.Complete),
                    $"tick={Tick} order={order} product={product} progress={result.Progress} builder={Game.Pose(0).Position}");
                Assert.That(result.InvestedMass, Is.EqualTo(35).Within(.001));
                Assert.That(result.InvestedEnergy, Is.EqualTo(120).Within(.001));
                var unit = Game.State.NextSimId;
                Assert.That(Game.Manager.GetComponentData<UnitIdentity>(Game.Find(unit)).UnitId, Is.EqualTo(product));
                return unit;
            }

            public void Begin(AtlasOpeningVersion version, int surviving, int chargingTicks = 0)
            {
                // Disable automatic marching during the controlled opening. AI decisions start after the loss.
                Game.EnableAi(42, 0);
                Game.Manager.AddComponentData(Game.Match, new AtlasOpeningPolicy { Version = version });
                Game.Manager.SetComponentData(Game.Units[1], new LandOrder { HasGoal = true, GoalCell = new int2(28, 5) });
                observer.Attach(Game.Manager, Game.Match);
                Build(107, new float2(14, 22));
                Build(107, new float2(22, 14));
                var factory = Build(108, new float2(30, 22));
                FirstGenerator = Build(109, new float2(22, 30));
                Engineer = Build(106, new float2(18, 18));
                SecondGenerator = Build(109, new float2(26, 26));
                Assert.That(Seat.SecondIncomeTick, Is.Positive);
                Assert.That(Seat.End.MassStored, Is.EqualTo(108).Within(.01));
                Assert.That(Seat.End.EnergyStored, Is.EqualTo(72).Within(.01));
                for (int i = 0; i < chargingTicks; i++) Step(false);
                Game.Manager.GetBuffer<FactoryRetoolCommand>(Game.Match).Add(new FactoryRetoolCommand
                {
                    FactorySimId = factory, NewOrderId = 7, TargetUnitId = 111, ExitPosition = new float2(38, 22)
                });
                for (int i = 0; i < 15; i++) Step(false);
                Assert.That(Tank.Order.Status, Is.EqualTo(WorkStatus.Active));
                Assert.That(Tank.Order.InvestedEnergy, Is.EqualTo(20).Within(.001));
                Assert.That(Seat.End.EnergyStored, Is.EqualTo(64 + chargingTicks * 24d / MatchState.TickRate).Within(.01));
                Assert.That(Seat.End.EnergyStallTicks, Is.Zero);

                // All subsequent orders come from the ordinary Atlas AI.
                LoseGenerators(surviving);
                Game.Ai.Registry.Register(Decisions);
                TestContext.WriteLine(FormattableString.Invariant(
                    $"version={version} plants={surviving} tick={Tick} stored={Seat.End.MassStored:R}/{Seat.End.EnergyStored:R} factory={factory} order={Tank.Order.Id} accepted={Tank.AcceptedTick} paid={Tank.Order.InvestedMass:R}/{Tank.Order.InvestedEnergy:R}"));
            }

            public void LoseGenerators(int surviving)
            {
                if (surviving < 2) Game.Manager.SetComponentData(Game.Find(SecondGenerator), new Health());
                if (surviving < 1) Game.Manager.SetComponentData(Game.Find(FirstGenerator), new Health());
            }

            public int StartGenerator(uint builder, float2 site)
            {
                int index = Game.Orders.Length;
                uint id = (uint)index + 1;
                Game.Orders.Add(new WorkOrder { Id = id, ProducerId = builder, Kind = WorkKind.Construction,
                    UnitId = 109, Position = site });
                Game.Manager.SetComponentData(Game.Find(builder), new WorkAssignment { OrderId = id });
                return index;
            }

            public WorkOrder ReachStall()
            {
                for (int i = 0; i < 90 && !Seat.End.EnergyStalled; i++) Step();
                Assert.That(Seat.End.EnergyStalled, Is.True, $"tick={Tick}");
                Assert.That(Seat.End.EnergyStallTicks, Is.EqualTo(1));
                Assert.That(Tank.Order.Progress, Is.InRange(.01f, .9999f));
                TestContext.WriteLine(FormattableString.Invariant(
                    $"stalled={Tick} supply={Seat.End.EnergyGeneration:R} stored={Seat.End.EnergyStored:R} progress={Tank.Order.Progress:R} paid={Tank.Order.InvestedMass:R}/{Tank.Order.InvestedEnergy:R}"));
                return Tank.Order;
            }

            public void CheckLedger()
            {
                var ticks = Seat.Ticks;
                var orders = Game.Orders.AsNativeArray().ToArray();
                foreach (var e in Game.Events)
                    if (e.EventKind is AiEventKind.DemandPaused or AiEventKind.DemandResumed or
                        AiEventKind.ConstructionOrdered or AiEventKind.GeneratorAwaitingEnergy)
                        TestContext.WriteLine($"tick={e.Tick} action={e.EventKind} actor={e.ActorSimId} order={e.OrderId} product={e.UnitId}");
                for (int i = 1; i < ticks.Count; i++)
                    if (ticks[i].Tick >= Tank.AcceptedTick && Math.Abs(ticks[i].GeneratedEnergy - ticks[i - 1].GeneratedEnergy) > .001)
                        TestContext.WriteLine(FormattableString.Invariant(
                            $"tick={ticks[i].Tick} generationPerSecond={ticks[i].GeneratedEnergy * MatchState.TickRate:F2}"));
                double mass = ticks.Sum(t => t.MassSpent), energy = ticks.Sum(t => t.EnergySpent);
                TestContext.WriteLine(FormattableString.Invariant(
                    $"end={Tick} mined={Seat.End.TotalMassGenerated:R} reclaimed={Seat.End.TotalMassReclaimed:R} generated={Seat.End.TotalEnergyGenerated:R} spent={mass:R}/{energy:R} overflow={Seat.End.TotalMassOverflowLoss:R}/{Seat.End.TotalEnergyOverflowLoss:R} stored={Seat.End.MassStored:R}/{Seat.End.EnergyStored:R} stalledTicks={Seat.End.EnergyStallTicks}"));
                Assert.That(mass, Is.EqualTo(orders.Sum(o => (double)o.InvestedMass)).Within(.002));
                Assert.That(energy, Is.EqualTo(orders.Sum(o => (double)o.InvestedEnergy)).Within(.002));
                Assert.That(Seat.End.MassStored, Is.EqualTo(210 + Seat.End.TotalMassAcquired -
                    mass - Seat.End.TotalMassOverflowLoss).Within(.02));
                Assert.That(Seat.End.EnergyStored, Is.EqualTo(720 + Seat.End.TotalEnergyGenerated -
                    energy - Seat.End.TotalEnergyOverflowLoss).Within(.02));
                Assert.That(Seat.End.TotalMassRetoolLoss + Seat.End.TotalEnergyRetoolLoss, Is.Zero);
            }

            public void CheckNewGenerators()
            {
                var builds = Game.Events.Where(e => e.EventKind == AiEventKind.ConstructionOrdered && e.UnitId == 109).ToArray();
                Assert.That(builds, Is.Not.Empty);
                var orders = Game.Orders.AsNativeArray().ToArray();
                foreach (var build in builds)
                {
                    var plant = orders.Single(o => o.Id == build.OrderId);
                    Assert.That(plant.Status, Is.EqualTo(WorkStatus.Complete));
                    Assert.That(plant.InvestedMass, Is.EqualTo(35).Within(.001));
                    Assert.That(plant.InvestedEnergy, Is.EqualTo(120).Within(.001));
                    TestContext.WriteLine(FormattableString.Invariant(
                        $"plantOrder={build.OrderId} builder={build.ActorSimId} ordered={build.Tick} paid={plant.InvestedMass:R}/{plant.InvestedEnergy:R}"));
                }
            }

            public void CheckDelivery()
            {
                CheckLedger();
                Assert.That(Seat.CombatDeliveries.Single(), Is.SameAs(Tank));
                Assert.That(Tank.Order.Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(Tank.PaidTick, Is.InRange(Tank.AcceptedTick, Tank.DeliveryTick));
                Assert.That(Tank.TransferredMass + Tank.TransferredEnergy, Is.Zero);
                Assert.That(Tank.Payments.Sum(p => p.Mass), Is.EqualTo(35).Within(.001));
                Assert.That(Tank.Payments.Sum(p => p.Energy), Is.EqualTo(120).Within(.001));
                Assert.That(Tank.UnitSimId, Is.GreaterThan(Tank.Order.ProducerId));
                Assert.That(Game.Manager.GetComponentData<UnitIdentity>(Game.Find(Tank.UnitSimId)).UnitId, Is.EqualTo(111));
                TestContext.WriteLine(FormattableString.Invariant(
                    $"order={Tank.Order.Id} paid={Tank.PaidTick} cost={Tank.Order.InvestedMass:R}/{Tank.Order.InvestedEnergy:R} delivered={Tank.DeliveryTick} entity={Tank.UnitSimId}"));

                // Keep the observer attached through two more decisions. It rejects a repeated delivery,
                // even if the duplicate uses a different entity and the line already has a new order.
                for (int i = 0; i < 30; i++) Step();
                var finished = Game.Orders.AsNativeArray().ToArray().Single(o => o.Id == Tank.Order.Id);
                Assert.That(finished.Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(finished.InvestedMass, Is.EqualTo(Tank.Order.InvestedMass));
                Assert.That(finished.InvestedEnergy, Is.EqualTo(Tank.Order.InvestedEnergy));
            }
        }

        [Test]
        public void WithBothGeneratorsTheTankFinishesOnSchedule(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var s = new Scenario();
            s.Begin(opening, 2);
            for (int i = 0; i < 75; i++) s.Step();
            Assert.That(s.Seat.End.EnergyStallTicks, Is.Zero);
            Assert.That(s.Tank.DeliveryTick, Is.EqualTo(s.Tank.AcceptedTick + 89));
            s.CheckDelivery();
        }

        [Test]
        public void AfterLosingOneGeneratorTheFactoryFinishesTheSameTankOncePowerReturns(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var s = new Scenario();
            s.Begin(opening, 1);
            var paid = s.ReachStall();
            uint stalled = s.Tick;
            Assert.That(s.Seat.End.EnergyGeneration, Is.EqualTo(12));
            s.Step();
            Assert.That(s.Decisions.Stalled.First(), Is.EqualTo(stalled + 1));
            Assert.That(s.Tank.Order.Status, Is.EqualTo(WorkStatus.Paused));
            var pause = s.Game.Events.Single(e => e.EventKind == AiEventKind.DemandPaused && e.OrderId == paid.Id);
            Assert.That(pause.Tick, Is.EqualTo(stalled + 1));
            var rescue = s.Seat.Decisions.Single(d => d.Decision.Tick == pause.Tick);
            Assert.That(rescue.Decision.Task, Is.EqualTo(AtlasFactoryTask.PowerRecovery));
            Assert.That(rescue.Decision.CurrentOrder, Is.EqualTo(paid.Id));
            Assert.That(rescue.Candidates, Is.Empty);
            Assert.That(rescue.Receipt.HasValue, Is.False);

            uint restored = 0;
            for (int i = 0; i < 1500 && s.Tank.DeliveryTick == 0; i++)
            {
                if (s.Tank.Order.Status == WorkStatus.Paused)
                {
                    Assert.That(s.Tank.Order.Progress, Is.EqualTo(paid.Progress));
                    Assert.That(s.Tank.Order.InvestedMass, Is.EqualTo(paid.InvestedMass));
                    Assert.That(s.Tank.Order.InvestedEnergy, Is.EqualTo(paid.InvestedEnergy));
                }
                s.Step();
                if (restored == 0 && s.Seat.End.EnergyGeneration >= 40) restored = s.Tick;
            }
            Assert.That(restored, Is.Positive);
            var resume = s.Game.Events.Single(e => e.EventKind == AiEventKind.DemandResumed && e.OrderId == paid.Id);
            Assert.That(resume.Tick, Is.InRange(restored, restored + 30));
            Assert.That(s.Tank.Payments.First(p => p.Tick > stalled).Tick, Is.EqualTo(resume.Tick));
            Assert.That(s.Tank.DeliveryTick, Is.GreaterThan(resume.Tick));
            Assert.That(s.Seat.End.EnergyStallTicks, Is.EqualTo(1));
            TestContext.WriteLine($"pause={pause.Tick} restored={restored} resumed={resume.Tick} supply={s.Seat.End.EnergyGeneration}");
            s.CheckNewGenerators();
            s.CheckDelivery();
        }

        [Test]
        public void LosingAllPowerFinishesOneAffordableGeneratorBeforeResumingOtherPaidWork(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var s = new Scenario();
            s.Begin(opening, 2, 105);
            // The engineer's older order will need 110 energy, the core's 100, the tank's 80.
            int other = s.StartGenerator(s.Engineer, new float2(14, 18));
            int nearest = s.StartGenerator(s.Game.Manager.GetComponentData<SimId>(s.Game.Units[0]).Value, new float2(22, 26));
            for (int i = 0; i < 15; i++) s.Step(false);
            var paid = s.Tank.Order;
            var construction = s.Game.Orders[other];
            Assert.That(s.Seat.End.EnergyStored, Is.EqualTo(110).Within(.01));
            Assert.That(s.Game.Orders[nearest].InvestedEnergy, Is.EqualTo(20).Within(.001));
            Assert.That(construction.InvestedEnergy, Is.EqualTo(10).Within(.001));
            s.LoseGenerators(0);

            for (int i = 0; i < 75; i++)
            {
                s.Step();
                Assert.That(s.Tank.Order.Status, Is.EqualTo(WorkStatus.Paused));
                Assert.That(s.Tank.Order.InvestedMass, Is.EqualTo(paid.InvestedMass));
                Assert.That(s.Tank.Order.InvestedEnergy, Is.EqualTo(paid.InvestedEnergy));
                Assert.That(s.Game.Orders[other].InvestedEnergy, Is.EqualTo(construction.InvestedEnergy));
            }
            Assert.That(s.Game.Orders[nearest].Status, Is.EqualTo(WorkStatus.Complete));
            for (int i = 0; i < 1800 && s.Tank.DeliveryTick == 0; i++) s.Step();
            Assert.That(s.Game.Orders[other].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(s.Seat.End.EnergyStallTicks, Is.Zero);
            s.CheckDelivery();
        }

        [Test]
        public void AGeneratorRunningLowOnMassKeepsItsBudgetUntilItFinishes(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            var seat = CombatTestWorld.Funded(0, 5, 5, 101, 107, 108, 109);
            seat.StartingMass = 44;
            using var game = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 28, 5) },
                32, 12, deposits: new[] { new int2(3, 5) });
            game.Place(game.Units[1], 14, 22);
            game.Place(game.Units[2], 30, 22);
            game.Place(game.Units[3], 22, 30);
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = opening });
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            game.Orders.Add(new WorkOrder { Id = 1, ProducerId = 1, Kind = WorkKind.Construction,
                UnitId = 109, Position = new float2(22, 26) });
            StreamingEconomyTests.Assign(game, 0, 1);
            game.Manager.GetBuffer<FactoryRetoolCommand>(game.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 3, NewOrderId = 2, TargetUnitId = 111, ExitPosition = new float2(38, 22)
            });
            void Step(bool ai)
            {
                if (ai) game.StepAiFull();
                else game.StepFull();
                observer.Observe(game.Manager, game.Match);
            }
            for (int i = 0; i < 15; i++) Step(false);
            var tank = observer.Seats[0].Orders.Single();
            var paid = tank.Order;
            Assert.That(paid.InvestedMass, Is.Positive);
            Assert.That(game.Economy[0].EnergyStored, Is.GreaterThan(240));
            Assert.That(game.Economy[0].MassStored, Is.InRange(30f, 35f));
            game.Kill(3);
            for (int i = 0; i < 75; i++) Step(true);
            Assert.That(game.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(tank.Order.InvestedMass, Is.EqualTo(paid.InvestedMass));
            Assert.That(tank.Order.InvestedEnergy, Is.EqualTo(paid.InvestedEnergy));
            for (int i = 0; i < 600 && tank.DeliveryTick == 0; i++) Step(true);
            Assert.That(tank.DeliveryTick, Is.GreaterThan(90));
            Assert.That(tank.Payments.Sum(p => p.Mass), Is.EqualTo(35).Within(.001));
            Assert.That(tank.Payments.Sum(p => p.Energy), Is.EqualTo(120).Within(.001));
        }

        [Test]
        public void StoredEnergyCanRebuildTheFirstGeneratorBeforeTheTankConsumesItsBudget(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var s = new Scenario();
            s.Begin(opening, 0, 3 * MatchState.TickRate);
            uint loss = s.Tick;
            Assert.That(s.Seat.End.EnergyStored, Is.EqualTo(136).Within(.01));
            for (int i = 0; i < 30; i++) s.Step();
            Assert.That(s.Tank.Order.Status, Is.EqualTo(WorkStatus.Paused));
            Assert.That(s.Tank.Order.InvestedEnergy, Is.EqualTo(20).Within(.001));
            var generator = s.Game.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 109 &&
                o.Kind == WorkKind.Construction && o.Status == WorkStatus.Active);
            Assert.That(generator.InvestedEnergy, Is.Positive);
            for (int i = 0; i < 1800 && s.Tank.DeliveryTick == 0; i++) s.Step();
            Assert.That(s.Seat.End.EnergyGeneration, Is.Positive);
            Assert.That(s.Seat.End.EnergyStallTicks, Is.Zero);
            Assert.That(s.Tank.Payments.First(p => p.Tick > loss).Tick,
                Is.GreaterThanOrEqualTo(s.Seat.Ticks.First(t => t.Tick > loss && t.GeneratedEnergy > 0).Tick));
            s.CheckNewGenerators();
            s.CheckDelivery();
        }

        [TestCase(AtlasOpeningVersion.LegacyC0)]
        [TestCase(AtlasOpeningVersion.SearchOnly)]
        [TestCase(AtlasOpeningVersion.BudgetOnly)]
        [TestCase(AtlasOpeningVersion.Spectator)]
        public void EarlierOpeningsKeepTheirExistingOrderOfPayment(AtlasOpeningVersion version)
        {
            using var s = new Scenario();
            s.Begin(version, 0, 3 * MatchState.TickRate);
            for (int i = 0; i < 105; i++) s.Step();
            Assert.That(s.Tank.DeliveryTick, Is.EqualTo(s.Tank.AcceptedTick + 89));
            Assert.That(s.Seat.End.EnergyStored, Is.EqualTo(36).Within(.01));
            Assert.That(s.Game.Events.Any(e => e.EventKind == AiEventKind.GeneratorAwaitingEnergy), Is.False);
            s.CheckDelivery();
        }

        [Test]
        public void NotEnoughChargeToRebuildStillFinishesAnAffordableTankAndReportsTheShortfall(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var s = new Scenario();
            s.Begin(opening, 0, 2 * MatchState.TickRate);
            Assert.That(s.Seat.End.EnergyStored, Is.EqualTo(112).Within(.01));
            for (int i = 0; i < 105; i++) s.Step();
            Assert.That(s.Tank.DeliveryTick, Is.EqualTo(s.Tank.AcceptedTick + 89));
            Assert.That(s.Game.Events.Any(e => e.EventKind == AiEventKind.DemandPaused &&
                e.OrderId == s.Tank.Order.Id), Is.False);
            Assert.That(s.Seat.End.EnergyGeneration, Is.Zero);
            Assert.That(s.Seat.End.EnergyStored, Is.EqualTo(12).Within(.01));
            Assert.That(s.Game.Events.Any(e => e.EventKind == AiEventKind.GeneratorAwaitingEnergy &&
                e.Tick <= s.Tank.DeliveryTick + 30), Is.True);
            s.CheckDelivery();
        }

        [Test]
        public void LosingEveryGeneratorWithoutEnergyToRebuildKeepsTheOriginalLoadStalled(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var s = new Scenario();
            s.Begin(opening, 0);
            var paid = s.ReachStall();
            uint stalled = s.Tick;
            for (int i = 0; i < 150; i++) s.Step();
            var seat = s.Seat;
            Assert.That(seat.End.EnergyStallTicks, Is.EqualTo(151), $"tick={s.Tick}");
            var waiting = s.Game.Events.Single(e => e.EventKind == AiEventKind.GeneratorAwaitingEnergy);
            Assert.That(waiting.Tick, Is.EqualTo(stalled + 1));
            Assert.That(waiting.UnitId, Is.EqualTo(109));
            Assert.That(waiting.ValidFields.HasFlag(AiEventFields.PrivatePlan), Is.True);
            var reviews = Enumerable.Range((int)stalled + 1, 150)
                .Where(t => t == stalled + 1 || (t - 1) % 5 == 0).Select(t => (uint)t);
            CollectionAssert.AreEqual(reviews, s.Decisions.Stalled);
            Assert.That(seat.Ticks.Where(t => t.Tick > stalled).All(t => t.EnergyStalled &&
                t.EnergyStored == 0 && t.GeneratedEnergy == 0 && t.MassSpent == 0 && t.EnergySpent == 0), Is.True);
            Assert.That(s.Tank.Order.Progress, Is.EqualTo(paid.Progress));
            Assert.That(s.Tank.Order.InvestedMass, Is.EqualTo(paid.InvestedMass));
            Assert.That(s.Tank.Order.InvestedEnergy, Is.EqualTo(paid.InvestedEnergy));
            Assert.That(s.Game.Events.Any(e => e.EventKind == AiEventKind.DemandResumed), Is.False);
            Assert.That(seat.CombatDeliveries, Is.Empty);
            Assert.That(s.Tank.DeliveryTick, Is.Zero);
            TestContext.WriteLine($"wait={waiting.Tick} reason={waiting.EventKind} reviews={s.Decisions.Stalled.Count} stalledTicks={seat.End.EnergyStallTicks} end={s.Tick}");
            s.CheckLedger();
        }
    }
}

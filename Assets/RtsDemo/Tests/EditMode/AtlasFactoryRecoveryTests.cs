using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using static System.FormattableString;

namespace RtsDemo.Tests
{
    public class AtlasFactoryRecoveryTests
    {
        static CombatTestWorld ProductionLine(AtlasOpeningVersion version, float mass = 210, float energy = 720)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111, 113);
            seat.StartingMass = mass;
            seat.StartingEnergy = energy;
            var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5) });
            world.Place(world.Units[2], 10, 22);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = version });
            return world;
        }

        [TestCase(AtlasOpeningVersion.LegacyC0, false)]
        [TestCase(AtlasOpeningVersion.SearchOnly, false)]
        [TestCase(AtlasOpeningVersion.BudgetOnly, false)]
        [TestCase(AtlasOpeningVersion.Spectator, false)]
        [TestCase(AtlasOpeningVersion.Reinforcements, true)]
        [TestCase(AtlasOpeningVersion.Encounters, true)]
        public void EarlierAndLargeMatchOpeningsKeepTheirOriginalWorkBuffer(AtlasOpeningVersion version, bool large)
        {
            using var world = ProductionLine(version: version);
            if (large) world.Manager.AddComponentData(world.Match, LargeMatchSettings.DefaultMacro);
            for (int i = 0; i < 8; i++) world.StepAiFull();
            var pending = world.Orders.AsNativeArray().ToArray().Single(o => o.Kind == WorkKind.Production && o.ProducerId == 4);
            Assert.That(pending.Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(pending.InvestedMass, Is.Positive);
            world.Kill(3);
            for (int i = 0; i < 30; i++) world.StepAiFull();
            Assert.That(world.Orders.AsNativeArray().ToArray().Single(o => o.Id == pending.Id), Is.EqualTo(pending));
            Assert.That(world.Events.Any(e => e.UnitId == 108 && e.ValidFields.HasFlag(AiEventFields.PrivatePlan)), Is.False);
        }

        [Test]
        public void AHumanOrderIsUnaffectedEvenIfAnotherSeatUsesReinforcements([Values] bool opposingAi,
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 5, 101, 108), CombatTestWorld.Funded(4, 36, 4)
            }, 40, 15);
            world.Place(world.Units[1], 18, 22);
            if (opposingAi) world.EnableAi(42, 4);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = opening });
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = 1, TargetUnitId = 111, ExitPosition = new float2(22, 22)
            });
            void Step()
            {
                if (opposingAi) world.StepAiFull();
                else world.StepFull();
            }
            for (int i = 0; i < 8; i++) Step();
            var pending = world.Orders.AsNativeArray().ToArray().Single(o => o.Id == 1);
            Assert.That(pending.Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(pending.InvestedMass, Is.Positive);
            world.Kill(1);
            for (int i = 0; i < 30; i++) Step();
            Assert.That(world.Orders.AsNativeArray().ToArray().Single(o => o.Id == 1), Is.EqualTo(pending));
        }

        [Test]
        public void ClearingABlockedExitCannotDeliverFromADeadFactory([Values] bool clearBeforeSettlement,
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var world = ProductionLine(opening);
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            void Step()
            {
                world.StepAiFull();
                observer.Observe(world.Manager, world.Match);
            }

            Step();
            var order = observer.Seats[0].Orders.Single();
            Assert.That(order.Order.Kind, Is.EqualTo(WorkKind.Production));
            var origin = world.Pose(4).Position;
            var exit = order.Order.Position;
            world.Place(world.Units[4], exit.x, exit.y);
            while (order.PaidTick == 0 && world.State.Tick < 150) Step();
            Assert.That(order.PaidTick, Is.Positive);
            Assert.That(order.Order.ExitBlocked, Is.True);
            Assert.That(order.DeliveryTick, Is.Zero);
            var paid = order.Order;
            var lastEntity = world.State.NextSimId;
            Assert.That(paid.ProducerId, Is.EqualTo(world.Manager.GetComponentData<SimId>(world.Units[3]).Value));
            world.Kill(3);
            if (!clearBeforeSettlement) Step();
            world.Place(world.Units[4], origin.x, origin.y);
            for (int i = 0; i < 31; i++) Step();
            TestContext.WriteLine(Invariant($"paid={order.PaidTick} order={paid.Id} cost={paid.InvestedMass:R}/{paid.InvestedEnergy:R} status={order.Order.Status} delivered={order.DeliveryTick} end={world.State.Tick}"));
            Assert.That(order.DeliveryTick, Is.Zero);
            Assert.That(order.Order.Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(order.Payments.Last().Tick, Is.EqualTo(order.PaidTick));
            Assert.That(order.UnitSimId, Is.Zero);
            Assert.That(world.State.NextSimId, Is.EqualTo(lastEntity));
            Assert.That(world.Orders.AsNativeArray().ToArray().Single(o => o.Id == paid.Id), Is.EqualTo(order.Order));
            new AtlasReinforcementEvidence(observer, 0, beforeDamage: false).CheckSettlement();
        }

        static void HitFactory(CombatTestWorld world, int index)
        {
            world.Manager.GetBuffer<Projectile>(world.Match).Add(new Projectile
            {
                ShotId = 1, Team = 1, SourceSeat = 4, LaunchTick = world.State.Tick + 1,
                Origin = world.Pose(index).Center, Lifetime = 1, Damage = 9999
            });
        }

        [Test]
        public void AHitOnTheLastPaymentTickPreservesOnlyAnAlreadySpawnedUnit([Values] bool blocked,
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var world = ProductionLine(opening);
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            void Step()
            {
                world.StepAiFull();
                observer.Observe(world.Manager, world.Match);
            }

            for (int i = 0; i < 89; i++) Step();
            var order = observer.Seats[0].Orders.Single();
            Assert.That(order.PaidTick, Is.Zero);
            var exit = order.Order.Position;
            var origin = world.Pose(4).Position;
            if (blocked) world.Place(world.Units[4], exit.x, exit.y);
            HitFactory(world, 3);
            Step();
            Assert.That(order.PaidTick, Is.EqualTo(world.State.Tick));
            Assert.That(world.Manager.GetComponentData<Wreckage>(world.Units[3]).MassValue, Is.EqualTo(17.5f));
            Assert.That(order.Order.Status, Is.EqualTo(blocked ? WorkStatus.Canceled : WorkStatus.Complete));
            if (blocked) world.Place(world.Units[4], origin.x, origin.y);
            for (int i = 0; i < 30; i++) Step();
            Assert.That(order.DeliveryTick, Is.EqualTo(blocked ? 0 : order.PaidTick));
            if (!blocked) AssertAlive(world.Manager, order);
            TestContext.WriteLine($"paid={order.PaidTick} blocked={blocked} delivered={order.DeliveryTick} entity={order.UnitSimId} end={world.State.Tick}");
            new AtlasReinforcementEvidence(observer, 0, beforeDamage: false).CheckSettlement();
        }

        [Test]
        public void AHitAfterSettlementCancelsOnlyTheFactoryOrderWhileTheCoreTrainsAnEngineer(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 107, 108, 109, 109, 109, 109, 111, 113);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(2, 5) });
            world.Place(world.Units[1], 10, 22);
            world.Place(world.Units[2], 22, 22);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = opening });
            world.Manager.AddBuffer<ProductionDelivery>(world.Match);
            for (int i = 0; i < 15; i++) world.StepAiFull();
            var orders = world.Orders.AsNativeArray().ToArray();
            var factory = orders.Single(o => o.Kind == WorkKind.Production && o.ProducerId == 3);
            var engineer = orders.Single(o => o.Kind == WorkKind.Production && o.ProducerId == 1 && o.UnitId == 106);
            Assert.That(engineer.InvestedMass, Is.Positive);
            uint loss = world.State.Tick + 1;
            HitFactory(world, 2);
            world.StepAiFull();
            Assert.That(world.Manager.HasComponent<Wreckage>(world.Units[2]), Is.True);
            var canceled = world.Orders.AsNativeArray().ToArray().Single(o => o.Id == factory.Id);
            Assert.That(canceled.Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(canceled.InvestedMass, Is.GreaterThan(factory.InvestedMass));
            uint delivered = 0;
            while (world.State.Tick < loss + 150 && delivered == 0)
            {
                world.StepAiFull();
                foreach (var delivery in world.Manager.GetBuffer<ProductionDelivery>(world.Match))
                {
                    Assert.That(delivery.OrderId, Is.Not.EqualTo(factory.Id));
                    if (delivery.OrderId != engineer.Id) continue;
                    Assert.That(world.Manager.GetComponentData<UnitIdentity>(delivery.Unit).UnitId, Is.EqualTo(106));
                    delivered = world.State.Tick;
                }
            }
            Assert.That(delivered, Is.Positive);
            for (int i = 0; i < 30; i++) world.StepAiFull();
            Assert.That(world.Orders.AsNativeArray().ToArray().Single(o => o.Id == factory.Id), Is.EqualTo(canceled));
            var wait = world.Events.Single(e => e.UnitId == 108 && e.OrderId == 0);
            Assert.That(wait.EventKind, Is.EqualTo(AiEventKind.FactoryRebuildAwaitingBuilder));
            Assert.That(wait.Tick, Is.InRange(loss, loss + 30));
            Assert.That(wait.ValidFields.HasFlag(AiEventFields.PrivatePlan), Is.True);
            var build = world.Events.Single(e => e.EventKind == AiEventKind.ConstructionOrdered && e.UnitId == 108);
            Assert.That(build.Tick, Is.InRange(delivered, delivered + 30));
            TestContext.WriteLine($"hit={loss} waiting={wait.Tick} reason={wait.EventKind} engineer={delivered} rebuild={build.Tick}");
        }

        [Test]
        public void AnAvailableCoreCanStartRebuildingEvenWhenTheEngineerWasAlsoLost(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var world = ProductionLine(opening);
            for (int i = 0; i < 15; i++) world.StepAiFull();
            Assert.That(world.Orders.AsNativeArray().ToArray().Single(o => o.Kind == WorkKind.Production).InvestedMass, Is.Positive);
            world.Kill(1);
            world.Kill(3);
            var loss = world.State.Tick + 1;
            for (int i = 0; i < 30; i++) world.StepAiFull();
            Assert.That(world.Economy[0].MassStored, Is.GreaterThan(35));
            Assert.That(world.Economy[0].EnergyStored, Is.GreaterThan(120));
            var builds = world.Events.Where(e => e.EventKind == AiEventKind.ConstructionOrdered && e.UnitId == 108).ToArray();
            Assert.That(builds, Has.Length.EqualTo(1));
            Assert.That(builds[0].Tick, Is.InRange(loss, loss + 30));
            Assert.That(builds[0].ActorSimId, Is.EqualTo(world.Manager.GetComponentData<SimId>(world.Units[0]).Value));
            Assert.That(world.Orders.AsNativeArray().ToArray().Single(o => o.Id == builds[0].OrderId).InvestedMass, Is.Positive);
            TestContext.WriteLine($"loss={loss} builder={builds[0].ActorSimId} rebuild={builds[0].Tick}");
        }

        [Test]
        public void OnlyAVisibleBuildingCanDisplaceARebuild(
            [Values((ushort)108, (ushort)109)] ushort product, [Values] bool paid,
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 108, 109, 109, 109, 109, 111, 113),
                CombatTestWorld.Funded(1, 12, 5, 101, 109, 111), CombatTestWorld.Funded(4, 36, 4, 101, 109),
                CombatTestWorld.Funded(5, 36, 10)
            }, 40, 15, deposits: new[] { new int2(2, 5) });
            game.Place(game.Units[2], 10, 22);
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = opening });
            game.StepAiFull();
            game.StepFull(14);
            if (product == 108) game.Kill(3);
            else for (int i = 4; i <= 7; ++i) game.Kill(i);
            game.StepAiFull();
            var rebuild = game.Orders.AsNativeArray().ToArray().Single(o => o.Kind == WorkKind.Construction && o.UnitId == product);
            var site = rebuild.Position;
            WorkOrder Current(uint id) => game.Orders.AsNativeArray().ToArray().Single(o => o.Id == id);
            Assert.That(rebuild.InvestedMass, Is.Positive);

            // The teammate's private order and a passing tank on the same spot
            // cannot invalidate our work. Only the completed building can.
            game.Place(game.Units[10], site.x + 8, site.y);
            game.Orders.Add(new WorkOrder { SeatIndex = 1, Id = 40, ProducerId = 11, Kind = WorkKind.Construction,
                UnitId = 109, Position = site, Status = WorkStatus.Paused });
            StreamingEconomyTests.Assign(game, 10, 40);
            game.StepFull(14);
            game.Place(game.Units[12], site.x, site.y);
            game.Ai.Update();
            Assert.That(Current(rebuild.Id).Status, Is.EqualTo(WorkStatus.Active));
            game.Place(game.Units[12], 54, 26);
            game.Place(game.Units[14], site.x, site.y);
            game.Manager.SetComponentData(game.Units[14], new TeamIntel
                { Team0 = new IntelEcho { Mask = paid ? IntelMask.Radar : IntelMask.None, Position = site } });
            game.Ai.Update();
            Assert.That(Current(rebuild.Id).Status, Is.EqualTo(WorkStatus.Active));
            game.Place(game.Units[14], 138, 18);
            game.Place(game.Units[11], site.x, site.y);
            if (paid)
                for (int i = 0; i < 12 && Current(rebuild.Id).Progress < 1; i++) game.StepFull(15);
            var blocked = Current(rebuild.Id);
            Assert.That(blocked.Progress >= 1, Is.EqualTo(paid));
            Assert.That(blocked.Status, Is.EqualTo(WorkStatus.Active));
            uint noticed = game.State.Tick + 1;
            for (int i = 0; i < 30; i++) game.StepAiFull();
            Assert.That(Current(rebuild.Id).Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(Current(40).Status, Is.EqualTo(WorkStatus.Paused));
            var next = game.Events.First(e => e.Tick >= noticed && e.UnitId == product && e.EventKind == AiEventKind.ConstructionOrdered);
            Assert.That(next.Tick, Is.InRange(noticed, noticed + 29));
            Assert.That(next.Position, Is.Not.EqualTo(site));
            for (int i = 0; i < 180 && Current(next.OrderId).Status != WorkStatus.Complete; i++) game.StepAiFull();
            var built = Current(next.OrderId);
            Assert.That(built.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(built.InvestedMass, Is.EqualTo(35).Within(.001));
            Assert.That(built.InvestedEnergy, Is.EqualTo(120).Within(.001));
            Assert.That(Current(rebuild.Id).InvestedMass, Is.EqualTo(blocked.InvestedMass));
            Assert.That(Current(rebuild.Id).InvestedEnergy, Is.EqualTo(blocked.InvestedEnergy));
        }

        [Test]
        public void WhenEveryLocalSiteIsOccupiedTheBuildersWaitForAnOpeningDespiteHavingFunds(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            var seat = CombatTestWorld.Funded(0, 0, 0, 101, 106, 107, 108, 109, 109, 109, 109, 109, 109);
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) }, 40, 15,
                deposits: new[] { new int2(0, 1) });
            // The core can reach ten units, the engineer eight. Every other cell
            // centre within either radius in this corner has a generator on it.
            var cells = new[]
            {
                new int2(0, 0), new int2(1, 0), new int2(0, 1), new int2(5, 1),
                new int2(2, 0), new int2(3, 0), new int2(1, 1), new int2(2, 1), new int2(0, 2), new int2(1, 2)
            };
            for (int i = 0; i < cells.Length; i++) world.Place(world.Units[i], cells[i].x * 4 + 2, cells[i].y * 4 + 2);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = opening });
            for (int i = 0; i < 15; i++) world.StepAiFull();
            Assert.That(world.Orders.AsNativeArray().ToArray().Single(o => o.Kind == WorkKind.Production).InvestedMass, Is.Positive);
            world.Kill(3);
            uint loss = world.State.Tick + 1;
            for (int i = 0; i < 45; i++) world.StepAiFull();
            Assert.That(world.Economy[0].MassStored, Is.GreaterThan(35));
            Assert.That(world.Economy[0].EnergyStored, Is.GreaterThan(120));
            Assert.That(world.Orders.AsNativeArray().ToArray().Any(o => o.UnitId == 108), Is.False);
            var waits = world.Events.Where(e => e.UnitId == 108 && e.OrderId == 0).ToArray();
            Assert.That(waits, Has.Length.EqualTo(1));
            Assert.That(waits[0].Tick, Is.InRange(loss, loss + 30));
            Assert.That(waits[0].EventKind, Is.EqualTo(AiEventKind.FactoryRebuildAwaitingSite));
            Assert.That(waits[0].ValidFields.HasFlag(AiEventFields.PrivatePlan), Is.True);

            var site = world.Pose(4).Position;
            world.Kill(4);
            uint cleared = world.State.Tick + 1;
            for (int i = 0; i < 30; i++) world.StepAiFull();
            var build = world.Events.Single(e => e.EventKind == AiEventKind.ConstructionOrdered && e.UnitId == 108);
            Assert.That(build.Tick, Is.InRange(cleared, cleared + 30));
            var order = world.Orders.AsNativeArray().ToArray().Single(o => o.Id == build.OrderId);
            Assert.That(order.Position, Is.EqualTo(site));
            Assert.That(order.InvestedMass, Is.Positive);
            TestContext.WriteLine($"loss={loss} waiting={waits[0].Tick} reason={waits[0].EventKind} cleared={cleared} rebuild={build.Tick}");
        }

        [Test]
        public void LosingAllGenerationAndTheOnlyFactoryWithoutEnoughChargeLeavesTheSeatWaiting(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var world = ProductionLine(opening, energy: 0);
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            var seat = observer.Seats[0];
            void Step()
            {
                world.StepAiFull();
                observer.Observe(world.Manager, world.Match);
            }

            for (int i = 0; i < 30; i++) Step();
            var interrupted = seat.Orders.Single();
            Assert.That(interrupted.Order.Progress, Is.InRange(.01f, .99f));
            var charge = seat.End.EnergyStored;
            Assert.That(charge, Is.LessThan(120));
            uint loss = world.State.Tick + 1;
            for (int i = 3; i <= 7; i++) world.Kill(i);
            for (int i = 0; i < 150; i++) Step();
            Assert.That(interrupted.Order.Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(interrupted.Payments.Last().Tick, Is.LessThan(loss));
            Assert.That(seat.Ticks.Where(t => t.Tick >= loss).All(t =>
                t.GeneratedEnergy == 0 && t.EnergyStored == charge && t.MassSpent == 0 && t.EnergySpent == 0), Is.True);
            Assert.That(world.Orders.AsNativeArray().ToArray().Any(o => o.UnitId == 108 || o.UnitId == 109), Is.False);
            using var factories = world.Manager.CreateEntityQuery(typeof(UniversalFactoryState));
            Assert.That(factories.IsEmpty, Is.True);
            Assert.That(seat.CombatDeliveries, Is.Empty);
            var waiting = world.Events.Single(e => e.UnitId == 108 && e.OrderId == 0);
            Assert.That(waiting.EventKind, Is.EqualTo(AiEventKind.FactoryRebuildAwaitingPower));
            Assert.That(waiting.Tick, Is.InRange(loss, loss + 30));
            Assert.That(waiting.ValidFields.HasFlag(AiEventFields.PrivatePlan), Is.True);
            Assert.That(world.Events.Any(e => e.EventKind == AiEventKind.GeneratorAwaitingEnergy), Is.True);
            TestContext.WriteLine(Invariant($"loss={loss} waiting={waiting.Tick} reason={waiting.EventKind} storedEnergy={charge:R} end={world.State.Tick}"));
            new AtlasReinforcementEvidence(observer, 0, beforeDamage: false).CheckSettlement();
        }

        [Test]
        public void AFactoryCompletedAndLostBetweenDecisionsStillReportsItsRebuildDelay(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            var seat = CombatTestWorld.Funded(0, 3, 5, 101, 106, 107, 109, 109, 109, 109);
            seat.StartingMass = 35;
            using var world = new CombatTestWorld(new[] { seat, CombatTestWorld.Funded(4, 36, 4) },
                40, 15, deposits: new[] { new int2(2, 5) });
            world.Place(world.Units[2], 10, 22);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = opening });
            for (int i = 0; i < 90; i++) world.StepAiFull();
            var built = world.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 108);
            Assert.That(built.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(world.Events.Any(e => e.EventKind == AiEventKind.FactoryRebuildAwaitingFunds), Is.False);
            Assert.That(world.Economy[0].MassStored + 3 * world.Economy[0].MassGeneration, Is.LessThan(35));
            world.Manager.SetComponentData(OnlyFactory(world.Manager), new Health());
            uint loss = world.State.Tick + 1;
            for (int i = 0; i < 30; i++) world.StepAiFull();
            var waits = world.Events.Where(e => e.EventKind == AiEventKind.FactoryRebuildAwaitingFunds).ToArray();
            Assert.That(waits, Has.Length.EqualTo(1));
            Assert.That(waits[0].Tick, Is.InRange(loss, loss + 29));
            Assert.That(waits[0].ValidFields.HasFlag(AiEventFields.PrivatePlan), Is.True);
            for (int i = 0; i < 300; i++) world.StepAiFull();
            var replacement = world.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 108 && o.Id != built.Id);
            Assert.That(replacement.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(replacement.InvestedMass, Is.EqualTo(35).Within(.001));
        }

        [Test]
        public void MiningRestoresTheRebuildBudgetAndTheBuilderStartsWithoutAnotherPrompt(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            using var world = ProductionLine(opening, mass: 0);
            var observer = new AtlasSettlementObserver();
            observer.Attach(world.Manager, world.Match);
            var seat = observer.Seats[0];
            void Step()
            {
                world.StepAiFull();
                observer.Observe(world.Manager, world.Match);
            }

            while (world.State.Tick < 450 && seat.Orders.Count == 0) Step();
            Assert.That(seat.Orders.Single().Order.Kind, Is.EqualTo(WorkKind.Production));
            for (int i = 0; i < 45; i++) Step();
            var before = seat.End;
            Assert.That(before.MassStored + 3 * before.MassGeneration, Is.LessThan(35));
            world.Kill(3);
            uint loss = world.State.Tick + 1;
            for (int i = 0; i < 30; i++) Step();
            Assert.That(seat.Orders.Single().Order.Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(world.Orders.AsNativeArray().ToArray().Any(o => o.UnitId == 108), Is.False);
            var waiting = world.Events.Where(e => e.UnitId == 108 && e.OrderId == 0).ToArray();
            Assert.That(waiting, Has.Length.EqualTo(1), $"loss={loss} stored={before.MassStored}");
            Assert.That(waiting[0].Tick, Is.InRange(loss, loss + 30));
            Assert.That(waiting[0].ValidFields.HasFlag(AiEventFields.PrivatePlan), Is.True);
            Assert.That(waiting[0].EventKind, Is.EqualTo(AiEventKind.FactoryRebuildAwaitingFunds));
            while (world.State.Tick < loss + 300 && seat.End.MassStored + 3 * seat.End.MassGeneration < 35) Step();
            Assert.That(seat.End.MassStored + 3 * seat.End.MassGeneration, Is.GreaterThanOrEqualTo(35));
            uint funded = world.State.Tick;
            Assert.That(seat.Ticks.Where(t => t.Tick >= loss).All(t => t.MassSpent == 0 && t.EnergySpent == 0), Is.True);
            for (int i = 0; i < 30; i++) Step();
            var build = world.Events.Single(e => e.EventKind == AiEventKind.ConstructionOrdered && e.UnitId == 108);
            Assert.That(build.Tick, Is.InRange(funded, funded + 30));
            Assert.That(world.Orders.AsNativeArray().ToArray().Single(o => o.Id == build.OrderId).InvestedMass, Is.Positive);
            TestContext.WriteLine(Invariant($"loss={loss} stored={before.MassStored:R} waiting={waiting[0].Tick} funded={funded} rebuild={build.Tick} builder={build.ActorSimId}"));
            new AtlasReinforcementEvidence(observer, 0, beforeDamage: false).CheckSettlement();
        }

        static Entity OnlyFactory(EntityManager manager)
        {
            using var query = manager.CreateEntityQuery(typeof(UniversalFactoryState), typeof(UnitSeatTeam));
            using var factories = query.ToEntityArray(Allocator.Temp);
            return factories.ToArray().Single(f => manager.GetComponentData<UnitSeatTeam>(f).SeatIndex == 0);
        }

        static void AssertAlive(EntityManager manager, FactoryOrderOutcome delivery)
        {
            using var query = manager.CreateEntityQuery(typeof(SimId), typeof(Health), typeof(UnitIdentity));
            using var units = query.ToEntityArray(Allocator.Temp);
            var unit = units.ToArray().Single(e => manager.GetComponentData<SimId>(e).Value == delivery.UnitSimId);
            Assert.That(manager.GetComponentData<Health>(unit).Current, Is.Positive);
            Assert.That(manager.GetComponentData<UnitIdentity>(unit).UnitId, Is.EqualTo(delivery.Order.UnitId));
        }

        [Test]
        public void LosingTheOnlyFactoryStopsItsOrderAndTheReplacementDeliversANewUnit(
            [Values(AtlasOpeningVersion.Reinforcements, AtlasOpeningVersion.Encounters)] AtlasOpeningVersion opening)
        {
            var config = AtlasOpeningFixture.Config(1, 42, opening);
            using var game = new SpectatorEntryFixture(config);
            var manager = game.Manager;
            AtlasOpeningFixture.Isolate(manager, game.Match, config, 0);
            var observer = new AtlasSettlementObserver();
            observer.Attach(manager, game.Match);
            var seat = observer.Seats[0];
            void Step()
            {
                game.Step();
                observer.Observe(manager, game.Match);
            }

            FactoryOrderOutcome interrupted = null;
            while (game.State.Tick < 5400 && !game.State.Finished)
            {
                Step();
                if (seat.SecondIncomeTick == 0 || seat.CombatDeliveries.Count(d => d.AcceptedTick > seat.SecondIncomeTick) < 2)
                    continue;
                interrupted = seat.Orders.LastOrDefault(o => o.Order.Kind == WorkKind.Production &&
                    o.Order.Status == WorkStatus.Active && o.Order.Progress is > .1f and < .9f);
                if (interrupted != null) break;
            }
            Assert.That(interrupted, Is.Not.Null, $"tick={game.State.Tick}");
            var before = interrupted.Order;
            var factory = OnlyFactory(manager);
            Assert.That(manager.GetComponentData<SimId>(factory).Value, Is.EqualTo(before.ProducerId));
            Assert.That(before.InvestedMass, Is.Positive);
            Assert.That(before.InvestedEnergy, Is.Positive);
            TestContext.WriteLine(Invariant($"tick={game.State.Tick} factory={before.ProducerId} order={before.Id} unit={before.UnitId} paid={before.InvestedMass:R}/{before.InvestedEnergy:R} stored={seat.End.MassStored:R}/{seat.End.EnergyStored:R}"));
            manager.SetComponentData(factory, new Health());
            Step();
            Assert.That(manager.HasComponent<Wreckage>(factory), Is.True);
            Assert.That(interrupted.Order.Status, Is.EqualTo(WorkStatus.Canceled));
            Assert.That(interrupted.Order.InvestedMass, Is.EqualTo(before.InvestedMass));
            Assert.That(interrupted.Order.InvestedEnergy, Is.EqualTo(before.InvestedEnergy));
            Assert.That(interrupted.DeliveryTick, Is.Zero);
            var loss = game.State.Tick;
            Assert.That(seat.FirstLoss, Is.EqualTo(loss));
            Assert.That(seat.Ticks.Last().Reclaimed, Is.Zero);
            Assert.That(manager.GetComponentData<Wreckage>(factory).MassValue, Is.EqualTo(17.5f));
            AssertAlive(manager, seat.CombatDeliveries.Last());
            var canceled = interrupted.Order;
            WorkOrder Order(uint id) => manager.GetBuffer<WorkOrder>(game.Match, true)
                .AsNativeArray().ToArray().Single(o => o.Id == id);
            for (int i = 0; i < 30; i++) Step();
            var build = manager.GetBuffer<AiDoctrineEvent>(game.Match, true).AsNativeArray().ToArray().Single(e =>
                e.SeatIndex == 0 && e.EventKind == AiEventKind.ConstructionOrdered && e.UnitId == 108 && e.Tick >= loss);
            Assert.That(build.Tick, Is.InRange(loss, loss + 30));
            Assert.That(Order(build.OrderId).ProducerId, Is.EqualTo(build.ActorSimId));
            Assert.That(Order(build.OrderId).InvestedMass, Is.Positive);
            while (game.State.Tick < loss + 450 && Order(build.OrderId).Status != WorkStatus.Complete) Step();
            var completed = game.State.Tick;
            var building = Order(build.OrderId);
            Assert.That(building.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(building.InvestedMass, Is.EqualTo(35).Within(.001));
            Assert.That(building.InvestedEnergy, Is.EqualTo(120).Within(.001));
            var replacement = manager.GetComponentData<SimId>(OnlyFactory(manager)).Value;
            Assert.That(replacement, Is.Not.EqualTo(before.ProducerId));
            TestContext.WriteLine(Invariant($"loss={loss} builder={build.ActorSimId} construction={build.OrderId} started={build.Tick} completed={completed} paid={building.InvestedMass:R}/{building.InvestedEnergy:R} replacement={replacement}"));

            while (game.State.Tick < completed + 1200 && !seat.CombatDeliveries.Any(d => d.Order.ProducerId == replacement))
                Step();
            var delivered = seat.CombatDeliveries.Single(d => d.Order.ProducerId == replacement);
            Assert.That(delivered.AcceptedTick, Is.GreaterThan(completed));
            Assert.That(delivered.Order.Id, Is.Not.EqualTo(before.Id));
            Assert.That(delivered.TransferredMass + delivered.TransferredEnergy, Is.Zero);
            Assert.That(delivered.Payments.Sum(p => p.Mass), Is.Positive);
            Assert.That(delivered.Payments.Sum(p => p.Energy), Is.Positive);
            AssertAlive(manager, delivered);
            TestContext.WriteLine(Invariant($"order={delivered.Order.Id} unit={delivered.Order.UnitId} accepted={delivered.AcceptedTick} paid={delivered.PaidTick} cost={delivered.Order.InvestedMass:R}/{delivered.Order.InvestedEnergy:R} delivered={delivered.DeliveryTick} entity={delivered.UnitSimId}"));

            for (int i = 0; i < 30; i++) Step();
            Assert.That(Order(before.Id), Is.EqualTo(canceled));
            Assert.That(Order(delivered.Order.Id), Is.EqualTo(delivered.Order));
            new AtlasReinforcementEvidence(observer, 0, beforeDamage: false).CheckSettlement();
        }
    }
}

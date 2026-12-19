using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasMainForceTests
    {
        static CombatTestWorld Fjord(ushort[] allies, ushort[] enemies)
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            var game = new CombatTestWorld(config.BuildMap(), new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 13, 27, allies),
                    CombatTestWorld.Funded(4, 70, 32, enemies)
                }
            });
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            for (int i = allies.Length; i < game.Units.Length; i++)
                Guard(game, i, game.Pose(i).Position);
            return game;
        }

        // The opponent keeps its regular weapons. Only its route is scripted.
        static void Guard(CombatTestWorld game, int index, float2 location)
        {
            game.Place(game.Units[index], location.x, location.y);
            game.Manager.SetComponentData(game.Units[index], new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(location / game.Map.CellSize),
                HasDestination = true, Destination = location
            });
        }

        static T[] Trace<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        static CombatTestWorld MineApproach()
        {
            var game = Fjord(new ushort[] { 101, 111, 111, 113 }, new ushort[] { 101, 111 });
            // The scout starts on the home approach, beyond the factory exit.
            game.Place(game.Units[3], 54, 126);
            Guard(game, 5, new float2(54, 182));
            return game;
        }

        [Test]
        public void ScoutFindsMineAndTwoTanksRallyBeforeAdvancingAndHittingItsGuard()
        {
            using var game = MineApproach();
            var ledger = new AtlasSettlementObserver();
            ledger.Attach(game.Manager, game.Match);
            using var export = new AtlasEncounterExport("104-rally");
            export.Sample(game.Manager, game.Match);
            var mine = new int2(13, 45);
            var first = new List<AtlasTacticalDecision>();
            var reserve = new List<AtlasTacticalDecision>();
            var previous = new Dictionary<uint, AtlasTacticalDecision>();
            var shots = new List<ProjectileEvidence>();
            var latest = new Dictionary<uint, AtlasTacticalDecision>();
            uint search = 0, signal = 0, visual = 0;
            for (int i = 0; i < 1800 && !game.State.Finished; i++)
            {
                game.StepAiFull();
                ledger.Observe(game.Manager, game.Match);
                export.Sample(game.Manager, game.Match);
                foreach (var contact in Trace<AtlasTacticalObservation>(game))
                {
                    if (contact.History) continue;
                    if (contact.Mask == IntelMask.Radar && signal == 0) signal = contact.ObservedTick;
                    if (contact.Mask.HasFlag(IntelMask.Optical) && visual == 0) visual = contact.ObservedTick;
                }
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    if (d.Seat != 0) continue;
                    if (d.Actor == 4 && d.Task == AtlasTacticalTask.Scout && search == 0) search = d.Tick;
                    if (!latest.TryGetValue(d.Actor, out var prior) || prior.Task != d.Task ||
                        prior.Reason != d.Reason || game.State.Tick % 150 == 1)
                        TestContext.WriteLine($"第 {d.Tick} 刻，成员 {d.Actor} 位于 {d.Position}，任务 {d.Task}，" +
                            $"原因 {d.Reason}，计划到 {d.Goal}，命令到 {d.Command.GoalCell}，轮次 {d.Choice.Wave}。");
                    if (d.Task == AtlasTacticalTask.Advance && (first.Count == 0 || first[0].Tick == d.Tick))
                        first.Add(d);
                    if (first.Count > 0 && d.Tick == first[0].Tick && d.Task == AtlasTacticalTask.Hold) reserve.Add(d);
                    latest[d.Actor] = d;
                    if (first.Count == 0) previous[d.Actor] = d;
                }
                foreach (var shot in Trace<ProjectileEvidence>(game))
                    if (shot.Seat == 0) shots.Add(shot);
                if (shots.Any(x => x.Source is 2 or 3 && x.Kind == ProjectileEvent.Hit && x.Target == 6 && x.Damage > 0)) break;
                foreach (var loss in Trace<BattlefieldLoss>(game))
                    TestContext.WriteLine($"第 {game.State.Tick} 刻，成员 {loss.SimId} 在 {loss.Position} 阵亡。");
            }

            var discovery = game.Events.FirstOrDefault(e => e.EventKind == AiEventKind.DepositDiscovered &&
                e.SeatIndex == 0 && math.all(e.TargetCell == mine));
            TestContext.WriteLine($"侦察从第 {search} 刻开始，雷达第 {signal} 刻，目视第 {visual} 刻，" +
                $"发现矿点 {mine} 的时刻为 {discovery.Tick}。");
            foreach (var s in shots.Take(6))
                TestContext.WriteLine($"第 {s.Tick} 刻，炮弹 {s.Shot} 的记录为 {s.Kind}，成员 {s.Source} 从 {s.Origin} " +
                    $"向 {s.Target} 所在的 {s.Position} 射击，实际扣血 {s.Damage}。");

            Assert.That(search, Is.Positive);
            Assert.That(signal, Is.GreaterThan(search));
            Assert.That(visual, Is.GreaterThan(signal));
            Assert.That(discovery.Tick, Is.Positive);
            CollectionAssert.AreEquivalent(new uint[] { 2, 3 }, first.Select(x => x.Actor));
            Assert.That(first.Select(d => d.Choice.Wave).Distinct().Count(), Is.EqualTo(1));
            Assert.That(first[0].Choice.Wave, Is.Positive);
            Assert.That(first[0].Tick, Is.GreaterThanOrEqualTo(discovery.Tick));
            var waiting = previous.Values.Where(d => d.Task == AtlasTacticalTask.Assemble &&
                d.Reason == AtlasTacticalReason.WaitingForArrival).ToArray();
            Assert.That(waiting.Count(d => math.all((int2)math.floor(d.Position / game.Map.CellSize) == d.Goal)),
                Is.EqualTo(1), "前一次决策只有一人就位，仍需等候其他成员");
            Assert.That(reserve, Is.Not.Empty);
            Assert.That(reserve.All(d => d.Reason == AtlasTacticalReason.Covered), Is.True,
                "其他成员应能解释为什么已经发现目标却仍留在后方");
            Assert.That(previous[2].Goal, Is.Not.EqualTo(previous[3].Goal));
            foreach (var d in first)
            {
                var prior = previous[d.Actor];
                Assert.That(prior.Task, Is.EqualTo(AtlasTacticalTask.Assemble));
                Assert.That(d.Choice.HasMine && math.all(d.Choice.Mine == mine), Is.True);
                Assert.That((int2)math.floor(d.Position / game.Map.CellSize), Is.EqualTo(prior.Goal));
                Assert.That(d.Command.HasGoal, Is.True);
                Assert.That(d.Command.GoalCell, Is.Not.EqualTo(prior.Goal));
            }
            var hit = shots.FirstOrDefault(x => x.Source is 2 or 3 && x.Kind == ProjectileEvent.Hit && x.Target == 6 && x.Damage > 0);
            Assert.That(hit.Damage, Is.Positive);
            var launch = shots.Single(x => x.Kind == ProjectileEvent.Launch && x.Shot == hit.Shot);
            var start = first.Single(x => x.Actor == launch.Source);
            Assert.That(launch.Tick, Is.GreaterThan(start.Tick));
            Assert.That(math.distance(launch.Origin, start.Position), Is.GreaterThan(8));
            Assert.That(math.distance(hit.Position, new float2(54, 182)), Is.LessThan(4));
        }

        [Test]
        public void OnLosingSightTheSameTanksActuallyReturnAndTheScoutResumesSearch()
        {
            using var game = MineApproach();
            var lastPosts = new Dictionary<uint, int2>();
            var departure = default(AtlasTacticalDecision);
            while (game.State.Tick < 1500 && departure.Tick == 0)
            {
                game.StepAiFull();
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    if (d.Task == AtlasTacticalTask.Assemble) lastPosts[d.Actor] = d.Goal;
                    if (d.Actor == 2 && d.Task == AtlasTacticalTask.Advance) departure = d;
                }
            }
            Assert.That(departure.Tick, Is.Positive);
            for (int i = 0; i < 70; i++) game.StepAiFull();
            Assert.That(math.distance(game.Pose(1).Position, departure.Position), Is.GreaterThan(5));

            Guard(game, 5, new float2(266, 130));
            var returned = new HashSet<uint>();
            bool searching = false;
            int recalled = 0;
            for (int i = 0; i < 170; i++)
            {
                game.StepAiFull();
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    if (d.Actor == 4 && (d.Task == AtlasTacticalTask.Scout || d.Task == AtlasTacticalTask.Investigate))
                        searching = true;
                    if (d.Actor is not (2 or 3)) continue;
                    if (i < 15)
                    {
                        TestContext.WriteLine($"第 {d.Tick} 刻，敌军离开视野。成员 {d.Actor} 在 {d.Position}，" +
                            $"任务 {d.Task}，原因 {d.Reason}，计划到 {d.Goal}，命令到 {d.Command.GoalCell}。");
                        if (d.Task == AtlasTacticalTask.Regroup && d.Reason == AtlasTacticalReason.LostContact &&
                            d.Choice.Wave == departure.Choice.Wave) recalled++;
                    }
                    if (math.all((int2)math.floor(d.Position / game.Map.CellSize) == lastPosts[d.Actor]))
                        returned.Add(d.Actor);
                    Assert.That(d.Task, Is.Not.EqualTo(AtlasTacticalTask.Advance));
                }
            }
            Assert.That(recalled, Is.EqualTo(2));
            Assert.That(searching, Is.True);
            CollectionAssert.AreEquivalent(new uint[] { 2, 3 }, returned);
        }

        [Test]
        public void LosingThePartnerBreaksTheWaveAndTheFactoryPaysForReplacements()
        {
            using var game = Fjord(new ushort[] { 101, 111, 111, 113 }, new ushort[] { 101, 111, 111, 111, 111 });
            game.Place(game.Units[3], 54, 126);
            Guard(game, 5, new float2(54, 182));
            var ledger = new AtlasSettlementObserver();
            ledger.Attach(game.Manager, game.Match);
            using var export = new AtlasEncounterExport("104-replacements");
            export.Sample(game.Manager, game.Match);

            uint departure = 0, lost = 0, survivor = 0;
            int wave = 0;
            var response = default(AtlasTacticalDecision);
            while (game.State.Tick < 3000 && !game.State.Finished)
            {
                game.StepAiFull();
                ledger.Observe(game.Manager, game.Match);
                export.Sample(game.Manager, game.Match);
                foreach (var loss in Trace<BattlefieldLoss>(game))
                {
                    if (loss.SimId is not (2 or 3) || lost > 0) continue;
                    lost = game.State.Tick;
                    survivor = loss.SimId == 2 ? 3u : 2u;
                    TestContext.WriteLine($"第 {lost} 刻，出击成员 {loss.SimId} 在 {loss.Position} 阵亡。");
                }
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    if (departure == 0 && d.Actor == 2 && d.Task == AtlasTacticalTask.Advance)
                    {
                        departure = d.Tick;
                        wave = d.Choice.Wave;
                    }
                    if (d.Actor == survivor && response.Tick == 0 && d.Tick > lost)
                    {
                        response = d;
                        TestContext.WriteLine($"第 {d.Tick} 刻，幸存成员 {survivor} 位于 {d.Position}，" +
                            $"任务 {d.Task}，原因 {d.Reason}，第 {d.Choice.Wave} 轮，目的地 {d.Command.GoalCell}。");
                    }
                }
                if (departure > 0 && game.State.Tick == departure + 70)
                {
                    // The opposing reserve closes around the leading tank. No damage
                    // or casualty is scripted. Keep the original mine guard in sight.
                    var ahead = game.Pose(1).Position.y > game.Pose(2).Position.y ? game.Pose(1) : game.Pose(2);
                    for (int i = 6; i <= 8; i++)
                        Guard(game, i, ahead.Position + new float2((i - 7) * 3, 6));
                }
            }

            var paid = ledger.Seats[0].CombatDeliveries.FirstOrDefault(o => o.AcceptedTick > lost &&
                o.Payments.Any(p => p.Mass > 0 && p.Energy > 0) && o.Order.UnitId is 111 or 112);
            if (paid != null)
                TestContext.WriteLine($"母厂 {paid.Order.ProducerId} 于第 {paid.AcceptedTick} 刻接收订单 {paid.Order.Id}，" +
                    $"实际支付 {paid.Order.InvestedMass} 物质和 {paid.Order.InvestedEnergy} 能量，" +
                    $"第 {paid.DeliveryTick} 刻交付作战成员 {paid.UnitSimId}。");
            Assert.That(departure, Is.Positive);
            Assert.That(lost, Is.GreaterThan(departure));
            Assert.That(response.Tick, Is.InRange(lost + 1, lost + 15));
            Assert.That(response.Task, Is.EqualTo(AtlasTacticalTask.Regroup));
            Assert.That(response.Reason, Is.EqualTo(AtlasTacticalReason.InsufficientSupport));
            Assert.That(response.Choice.Wave, Is.EqualTo(wave));
            Assert.That(paid, Is.Not.Null);
            Assert.That(paid.DeliveryTick, Is.GreaterThan(paid.AcceptedTick));
            Assert.That(paid.UnitSimId, Is.GreaterThan(4u));
        }

        [Test]
        public void FactoryRestoresScoutingAfterTheOnlyScoutIsLostToEnemyFire()
        {
            using var game = Fjord(new ushort[] { 101, 106, 108, 109, 113 }, new ushort[] { 101, 111, 111, 111 });
            game.Place(game.Units[4], 54, 146);
            for (int i = 6; i <= 8; i++) Guard(game, i, new float2(54 + (i - 7) * 3, 154));
            var ledger = new AtlasSettlementObserver();
            ledger.Attach(game.Manager, game.Match);
            using var export = new AtlasEncounterExport("104-scout-loss");
            export.Sample(game.Manager, game.Match);
            uint loss = 0;
            FactoryOrderOutcome replacement = null;
            var sortie = default(AtlasTacticalDecision);
            var arrival = default(AtlasTacticalDecision);
            for (int i = 0; i < 3000 && !game.State.Finished; i++)
            {
                game.StepAiFull();
                ledger.Observe(game.Manager, game.Match);
                export.Sample(game.Manager, game.Match);
                foreach (var casualty in Trace<BattlefieldLoss>(game))
                    if (casualty.SimId == 5) loss = game.State.Tick;
                if (loss == 0) continue;
                // The economic observer deliberately excludes reconnaissance from combat deliveries.
                replacement ??= ledger.Seats[0].Orders.FirstOrDefault(o =>
                    o.AcceptedTick > loss && o.Order.UnitId == 113 && o.DeliveryTick > 0);
                if (replacement == null) continue;
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    if (d.Actor != replacement.UnitSimId) continue;
                    if (sortie.Tick == 0 && d.Task is AtlasTacticalTask.Scout or AtlasTacticalTask.Investigate)
                        sortie = d;
                    if (sortie.Tick > 0 && math.distance(d.Position, sortie.Position) >= 16 &&
                        d.Choice.Observation.Mask.HasFlag(IntelMask.Optical) && !d.Choice.Observation.History)
                        arrival = d;
                }
                if (arrival.Tick > 0) break;
            }
            TestContext.WriteLine($"唯一的侦察车在第 {loss} 刻阵亡，补充订单在第 {replacement?.AcceptedTick} 刻受理，" +
                $"第 {replacement?.DeliveryTick} 刻交付侦察车 {replacement?.UnitSimId}，" +
                $"新车在第 {sortie.Tick} 刻从 {sortie.Position} 出发，第 {arrival.Tick} 刻抵达 {arrival.Position}。");
            Assert.That(loss, Is.Positive);
            Assert.That(replacement, Is.Not.Null);
            Assert.That(replacement.Payments.Any(p => p.Mass > 0 && p.Energy > 0), Is.True);
            Assert.That(replacement.Order.ProducerId, Is.EqualTo(3u));
            Assert.That(sortie.Tick, Is.InRange(replacement.DeliveryTick + 1, replacement.DeliveryTick + 30));
            Assert.That(arrival.Tick, Is.GreaterThan(sortie.Tick));
        }

        [Test]
        public void TwoFactoriesKeepOneScoutAvailableAndPrioritizeCombatReinforcements([Values(true, false)] bool fielded)
        {
            var force = new List<ushort> { 101, 106, 108, 108, 109 };
            force.AddRange(Enumerable.Repeat((ushort)111, 10));
            force.AddRange(Enumerable.Repeat((ushort)112, 6));
            if (fielded) force.Add(113);
            using var game = Fjord(force.ToArray(), new ushort[] { 101 });
            var ledger = new AtlasSettlementObserver();
            ledger.Attach(game.Manager, game.Match);
            game.StepAiFull();
            ledger.Observe(game.Manager, game.Match);
            var factories = ledger.Seats[0].Decisions;
            Assert.That(factories.Count, Is.EqualTo(2));
            foreach (var factory in factories)
            {
                var scout = factory.Candidates.Single(x => x.Product == 113);
                var tank = factory.Candidates.Single(x => x.Product == 111);
                var raider = factory.Candidates.Single(x => x.Product == 112);
                TestContext.WriteLine($"通用母厂 {factory.Decision.Factory}，原有侦察车 {(fielded ? 1 : 0)} 辆，" +
                    $"T1 地面侦察车（113）、T1 轻型坦克（111）、T1 轮式突袭车（112）的效用分别为 " +
                    $"{scout.Utility}、{tank.Utility}、{raider.Utility}，实际订单编号为 {factory.Outcome?.Order.Id}。");
                Assert.That(factory.Outcome, Is.Not.Null);
                Assert.That(scout.Preference, Is.EqualTo(AtlasFactoryPreference.Reinforce));
                Assert.That(scout.Risk | tank.Risk | raider.Risk, Is.EqualTo(AtlasFactoryRisk.None));
            }
            var products = factories.Select(x => x.Outcome.Order.UnitId).ToArray();
            Assert.That(products.Count(x => x == 113), Is.EqualTo(fielded ? 0 : 1));
            Assert.That(products.Count(x => x is 111 or 112), Is.EqualTo(fielded ? 2 : 1));
        }

        [Test]
        public void EvenAPairSeeingTheEnemyWaitsForReconnaissance()
        {
            using var game = Fjord(new ushort[] { 101, 111, 111 }, new ushort[] { 101, 102 });
            game.Place(game.Units[1], 54, 170);
            game.Place(game.Units[2], 50, 170);
            Guard(game, 4, new float2(54, 178));
            for (int i = 0; i < 16; i++) game.StepAiFull();

            var contact = Trace<AtlasTacticalObservation>(game).Single(x => !x.History);
            Assert.That(contact.Mask.HasFlag(IntelMask.Optical), Is.True);
            var decisions = Trace<AtlasTacticalDecision>(game);
            CollectionAssert.AreEquivalent(new uint[] { 2, 3 }, decisions.Select(x => x.Actor));
            foreach (var order in decisions)
            {
                Assert.That(order.Task, Is.EqualTo(AtlasTacticalTask.Hold));
                Assert.That(order.Reason, Is.EqualTo(AtlasTacticalReason.InsufficientSupport));
                Assert.That(order.Command.GoalCell, Is.Not.EqualTo(new int2(13, 44)));
            }
        }

        [Test]
        public void TheSamePairRecordsBothVisibleAttackOptionsAndSelectsOnlyOne()
        {
            using var game = Fjord(new ushort[] { 101, 111, 111, 113 }, new ushort[] { 101, 111, 111 });
            game.Place(game.Units[3], 54, 126);
            Guard(game, 5, new float2(54, 182));
            Guard(game, 6, new float2(58, 182));
            for (int i = 0; i < 1500 && !game.State.Finished; i++)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game).Where(x => x.Task == AtlasTacticalTask.Advance).ToArray();
                if (orders.Length == 0) continue;
                var contacts = Trace<AtlasTacticalObservation>(game).Where(x =>
                    !x.History && x.Mask.HasFlag(IntelMask.Optical)).ToArray();
                Assert.That(contacts.Length, Is.EqualTo(2));
                var choices = Trace<AtlasTacticalOption>(game);
                Assert.That(orders.Length, Is.GreaterThanOrEqualTo(2));
                Assert.That(orders.Select(x => x.Goal).Distinct().Count(), Is.EqualTo(1));
                foreach (var order in orders)
                {
                    var options = choices.Where(x => x.Actor == order.Actor && x.Task == AtlasTacticalTask.Advance &&
                        x.Eligible && x.Wave == order.Choice.Wave).ToArray();
                    TestContext.WriteLine($"第 {order.Tick} 刻，成员 {order.Actor} 可以向 " +
                        string.Join("、", options.Select(x => x.Goal.ToString())) + $" 推进，选择 {order.Goal}。");
                    CollectionAssert.AreEquivalent(contacts, options.Select(x => x.Observation));
                    Assert.That(order.Choice, Is.EqualTo(options[0]));
                }
                return;
            }
            Assert.Fail("两处目标始终未触发可核实的集结出击。");
        }

        [Test]
        public void NearbyObservationOutranksAnAnonymousSignalOnTheSamePatrol()
        {
            using var game = Fjord(new ushort[] { 101, 113 }, new ushort[] { 101, 111, 111 });
            game.Place(game.Units[1], 54, 146);
            Guard(game, 3, new float2(50, 170));
            Guard(game, 4, new float2(58, 162));
            for (int i = 0; i < 16; i++) game.StepAiFull();
            var decision = Trace<AtlasTacticalDecision>(game).Single(x => x.Actor == 2);
            var options = Trace<AtlasTacticalOption>(game).Where(x => x.Actor == 2 && x.Eligible).ToArray();
            foreach (var option in options)
                TestContext.WriteLine($"第 {option.Tick} 刻，候选顺序 {option.Ordinal}，" +
                    $"观察位置 {option.Observation.Position}，理由 {option.Reason}。");
            Assert.That(options.Any(x => x.Reason == AtlasTacticalReason.AnonymousSignal), Is.True);
            Assert.That(decision.Reason, Is.EqualTo(AtlasTacticalReason.OpticalContact));
            Assert.That(decision.Choice, Is.EqualTo(options[0]));
        }

        [Test]
        public void SeparatedScoutAndHomeViewsStillProvideReachableRallyPosts()
        {
            using var game = Fjord(new ushort[] { 101, 111, 111, 113 }, new ushort[] { 101, 111 });
            game.Place(game.Units[3], 54, 186);
            Guard(game, 5, new float2(54, 202));
            var posts = new Dictionary<uint, int2>();
            for (int i = 0; i < 16; i++)
            {
                game.StepAiFull();
                foreach (var order in Trace<AtlasTacticalDecision>(game))
                {
                    if (order.Task == AtlasTacticalTask.Assemble) posts[order.Actor] = order.Goal;
                    TestContext.WriteLine($"第 {order.Tick} 刻，成员 {order.Actor} 位于 {order.Position}，" +
                        $"任务 {order.Task}，目标 {order.Goal}。");
                }
            }
            Assert.That(Trace<AtlasTacticalObservation>(game).Any(x =>
                !x.History && x.Mask.HasFlag(IntelMask.Optical)), Is.True);
            Assert.That(posts.Keys, Is.EquivalentTo(new uint[] { 2, 3 }));
            Assert.That(posts.Values.Distinct().Count(), Is.EqualTo(2));
        }

        [Test]
        public void ANewPairCanAssembleOnFreshSightWhileThePreviousWaveReturns()
        {
            using var game = Fjord(new ushort[] { 101, 111, 111, 113, 111, 111, 111, 111 }, new ushort[] { 101, 111 });
            game.Place(game.Units[3], 54, 126);
            Guard(game, 9, new float2(54, 182));
            uint departure = 0, retreat = 0;
            var first = new HashSet<uint>();
            while (game.State.Tick < 1800 && !game.State.Finished)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                foreach (var order in orders)
                {
                    if (order.Task == AtlasTacticalTask.Advance && order.Choice.Wave == 1)
                    {
                        if (departure == 0) departure = order.Tick;
                        first.Add(order.Actor);
                    }
                    if (order.Task == AtlasTacticalTask.Regroup && order.Choice.Wave == 1 && retreat == 0)
                        retreat = order.Tick;
                }
                if (departure > 0 && game.State.Tick == departure + 210) Guard(game, 9, new float2(266, 130));
                if (retreat == 0) continue;
                if (game.State.Tick == retreat + 15) Guard(game, 9, new float2(54, 182));
                if (!orders.Any(d => d.Task == AtlasTacticalTask.Regroup && d.Choice.Wave == 1) ||
                    !Trace<AtlasTacticalObservation>(game).Any(a => !a.History && a.Mask.HasFlag(IntelMask.Optical))) continue;

                var fresh = orders.Where(d => d.Task == AtlasTacticalTask.Assemble && !first.Contains(d.Actor)).ToArray();
                TestContext.WriteLine($"首轮第 {departure} 刻出发，第 {retreat} 刻撤回。" +
                    $"第 {game.State.Tick} 刻重新目视，仍在撤回的成员共 {orders.Count(d => d.Task == AtlasTacticalTask.Regroup)} 人，" +
                    $"预备队有 {fresh.Length} 人收到集结命令。");
                Assert.That(fresh.Length, Is.GreaterThanOrEqualTo(2));
                Assert.That(fresh.Select(d => d.Goal).Distinct().Count(), Is.EqualTo(fresh.Length));
                Assert.That(orders.Any(d => d.Task == AtlasTacticalTask.Advance), Is.False);
                return;
            }
            Assert.Fail($"未能在首轮撤回途中恢复前线目视。出击时刻 {departure}，撤回时刻 {retreat}。");
        }

        [Test]
        public void ALargerReserveStagesMoreThanTheOpeningGroupAndStillLeavesDefenders()
        {
            var force = new List<ushort> { 101, 113 };
            force.AddRange(Enumerable.Repeat((ushort)111, 12));
            using var game = Fjord(force.ToArray(), new ushort[] { 101, 111 });
            game.Place(game.Units[1], 54, 146);
            game.StepAiFull();
            var orders = Trace<AtlasTacticalDecision>(game);
            var staging = orders.Where(x => x.Task == AtlasTacticalTask.Assemble).ToArray();
            int holding = orders.Count(x => x.Task == AtlasTacticalTask.Hold);
            TestContext.WriteLine($"在役的十二辆 T1 轻型坦克（111）中，有 {staging.Length} 辆领到集结位置，" +
                $"另有 {holding} 辆留在后方。");
            Assert.That(staging.Length, Is.GreaterThan(4));
            Assert.That(staging.Select(d => d.Goal).Distinct().Count(), Is.EqualTo(staging.Length));
            Assert.That(holding, Is.GreaterThanOrEqualTo(2));
            Assert.That(orders.Any(x => x.Task == AtlasTacticalTask.Advance), Is.False);
        }

        [Test]
        public void AReadyReserveUsesTheObservedScoutTrailToStageBeyondTheFactory()
        {
            var force = new List<ushort> { 101, 113 };
            force.AddRange(Enumerable.Repeat((ushort)111, 12));
            using var game = Fjord(force.ToArray(), new ushort[] { 101 });
            var posts = new Dictionary<uint, int2>();
            float explored = 0, reached = 0;
            int2 home = (int2)math.floor(game.Pose(0).Position / game.Map.CellSize);
            var beyond = new HashSet<uint>();
            for (int i = 0; i < 1800 && !game.State.Finished; i++)
            {
                game.StepAiFull();
                if (Trace<AtlasTacticalObservation>(game).Any(x => !x.History)) break;
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    int2 here = (int2)math.floor(d.Position / game.Map.CellSize);
                    float distance = math.distance((float2)home, here);
                    if (d.Actor == 2) explored = math.max(explored, distance);
                    Assert.That(d.Task, Is.Not.EqualTo(AtlasTacticalTask.Advance));
                    if (d.Task != AtlasTacticalTask.Assemble) continue;
                    if (posts.TryGetValue(d.Actor, out var post) && math.all(post == here))
                    {
                        reached = math.max(reached, distance);
                        if (distance > 10) beyond.Add(d.Actor);
                    }
                    posts[d.Actor] = d.Goal;
                }
                if (beyond.Count >= 2) break;
            }
            TestContext.WriteLine($"第 {game.State.Tick} 刻，侦察车已走到离基地 {explored} 格处，" +
                $"后方主力在已探索地带实际到达的最远集结位置距基地 {reached} 格。");
            Assert.That(explored, Is.GreaterThan(16));
            Assert.That(reached, Is.GreaterThan(10));
            Assert.That(beyond.Count, Is.GreaterThanOrEqualTo(2));
        }

        [Test]
        public void IsolatedTankCanReturnFireButDoesNotAdvanceAlone()
        {
            using var game = Fjord(new ushort[] { 101, 111 }, new ushort[] { 101, 111 });
            game.Place(game.Units[1], 54, 170);
            Guard(game, 3, new float2(54, 178));
            bool fired = false;
            for (int i = 0; i < 16; i++)
            {
                game.StepAiFull();
                fired |= Trace<ProjectileEvidence>(game).Any(x => x.Source == 2 && x.Kind == ProjectileEvent.Launch);
            }
            Assert.That(fired, Is.True);
            var contact = Trace<AtlasTacticalObservation>(game).Single(x => !x.History);
            var order = Trace<AtlasTacticalDecision>(game).Single(x => x.Actor == 2);
            TestContext.WriteLine($"第 {order.Tick} 刻，坦克位置 {order.Position}，{contact.Mask} 下见敌于 {contact.Position}，" +
                $"任务 {order.Task}，原因 {order.Reason}，目的地 {order.Command.GoalCell}。");
            Assert.That(contact.Mask.HasFlag(IntelMask.Optical), Is.True);
            Assert.That(order.Task, Is.EqualTo(AtlasTacticalTask.Hold).Or.EqualTo(AtlasTacticalTask.Regroup));
            Assert.That(order.Reason, Is.EqualTo(AtlasTacticalReason.WaitingForForce).Or.EqualTo(AtlasTacticalReason.InsufficientSupport));
            Assert.That(order.Command.GoalCell, Is.Not.EqualTo(new int2(13, 44)));
        }
    }
}

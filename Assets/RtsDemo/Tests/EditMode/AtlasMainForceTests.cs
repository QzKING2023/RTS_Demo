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
        public void ScoutKeepsSightOutsideTheObservedGuardsRangeWhileTheColumnIsComing()
        {
            using var game = Fjord(new ushort[] { 101, 111, 111, 113 }, new ushort[] { 101, 113 });
            game.Place(game.Units[3], 54, 146);
            Guard(game, 5, new float2(54, 161));
            int watched = 0;
            float margin = 0;
            uint loss = 0;
            int hit = 0;
            for (int i = 0; i < 135; i++)
            {
                game.StepAiFull();
                hit += Trace<ProjectileEvidence>(game).Count(x => x.Kind == ProjectileEvent.Hit && x.Target == 4);
                if (Trace<BattlefieldLoss>(game).Any(x => x.SimId == 4)) loss = game.State.Tick;
                foreach (var decision in Trace<AtlasTacticalDecision>(game))
                {
                    if (decision.Actor != 4 || decision.Tick < 46 ||
                        decision.Reason != AtlasTacticalReason.OpticalContact) continue;
                    watched++;
                    float distance = math.distance(decision.Position, decision.Choice.Observation.Position);
                    margin = distance - 16;
                    Assert.That(distance, Is.LessThanOrEqualTo(18));
                }
            }
            TestContext.WriteLine($"侦察车在观察后段持续目视 {watched} 次，最后比守军射程远 {margin:F2}，中弹 {hit} 次，阵亡时刻 {loss}。");
            Assert.That(loss, Is.Zero);
            Assert.That(hit, Is.InRange(1, 3));
            Assert.That(watched, Is.GreaterThanOrEqualTo(5));
            Assert.That(margin, Is.Positive);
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
        public void ANewlyBlockedRallyPostIsReplacedBeforeThePairAdvances()
        {
            using var game = Fjord(new ushort[] { 101, 111, 111, 113, 109 }, new ushort[] { 101, 111 });
            game.Place(game.Units[3], 54, 126);
            Guard(game, 6, new float2(54, 182));
            int2 blocked = default, next = default;
            uint closed = 0, changed = 0;
            for (int i = 0; i < 1500; i++)
            {
                game.StepAiFull();
                var group = Trace<AtlasTacticalDecision>(game).Where(x => x.Actor is 2 or 3).ToArray();
                if (group.Length != 2) continue;
                var member = group.Single(x => x.Actor == 2);
                if (member.Tick % 150 == 1)
                    TestContext.WriteLine($"第 {member.Tick} 刻，" + string.Join("、", group.Select(m =>
                        $"{m.Actor} 在 {m.Position}，{m.Task} 计划 {m.Goal}，命令 {m.Command.GoalCell}")));
                if (closed == 0)
                {
                    if (member.Task != AtlasTacticalTask.Assemble) continue;
                    closed = member.Tick;
                    blocked = member.Goal;
                    var location = ((float2)blocked + .5f) * game.Map.CellSize;
                    Assert.That(math.distance(member.Position, location), Is.GreaterThan(game.Map.CellSize));
                    // 只模拟发电厂（109）在先前的空位竣工，不改动任何车辆的指令。
                    game.Place(game.Units[4], location.x, location.y);
                    continue;
                }
                if (member.Task == AtlasTacticalTask.Assemble)
                {
                    Assert.That(member.Goal, Is.Not.EqualTo(blocked), "已被建筑占用的集结位置仍在分配。");
                    if (changed == 0) changed = game.State.Tick;
                    next = member.Goal;
                }
                if (member.Task != AtlasTacticalTask.Advance) continue;
                TestContext.WriteLine($"第 {closed} 刻集结位置 {blocked} 被占用，第 {changed} 刻另选 {next}，第 {member.Tick} 刻出发。");
                Assert.That(changed, Is.InRange(closed + 1, closed + 15));
                Assert.That((int2)math.floor(member.Position / game.Map.CellSize), Is.EqualTo(next));
                Assert.That(group.All(d => d.Task == AtlasTacticalTask.Advance), Is.True);
                return;
            }
            Assert.Fail("集结点被占用后未能重新集结出发。");
        }

        [Test]
        public void NewScoutReceivesAnExitFromWhichItCanLeaveTheBase([Values] bool enclosed)
        {
            using var game = Fjord(new ushort[] { 101, 106, 108, 109, 109, 109 }, new ushort[] { 101 });
            // 母厂北侧的空格能放下车，但另三面全是建筑时没有出路。移开侧面一座作对照。
            var site = new float2(54, 110);
            game.Place(game.Units[0], 50, 110);
            game.Place(game.Units[1], 42, 110);
            game.Place(game.Units[2], site.x, site.y);
            game.Place(game.Units[3], 54, 102);
            game.Place(game.Units[4], 50, 106);
            game.Place(game.Units[5], enclosed ? 58 : 66, 106);
            var observer = new AtlasSettlementObserver();
            observer.Attach(game.Manager, game.Match);
            uint scout = 0;
            float distance = 0;
            for (int i = 0; i < 600; i++)
            {
                game.StepAiFull();
                observer.Observe(game.Manager, game.Match);
                if (scout == 0)
                {
                    var vehicle = observer.Seats[0].Orders.FirstOrDefault(o =>
                        o.Order.UnitId == 113 && o.DeliveryTick > 0);
                    if (vehicle == null) continue;
                    scout = vehicle.UnitSimId;
                    TestContext.WriteLine($"第 {game.State.Tick} 刻交付 T1 地面侦察车（113），出口 {vehicle.Order.Position}。");
                    Assert.That(math.all(vehicle.Order.Position == new float2(54, 106)), Is.EqualTo(!enclosed));
                }
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                    if (d.Actor == scout) distance = math.max(distance, math.distance(d.Position, site));
                if (distance > 6 * game.Map.CellSize) break;
            }
            Assert.That(scout, Is.Positive);
            Assert.That(distance, Is.GreaterThan(6 * game.Map.CellSize));
        }

        [Test]
        public void ABriefRemoteSightingDoesNotSendTheEntireColumnOutAndBack([Values] bool stays)
        {
            using var game = Fjord(new ushort[] { 101, 111, 111, 113 }, new ushort[] { 101, 111 });
            game.Place(game.Units[3], 54, 146);
            uint ready = 0;
            while (!game.State.Finished && game.State.Tick < 1200)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length == 0) continue;
                var column = orders.Where(x => x.Actor is 2 or 3).ToArray();
                Assert.That(column.Length, Is.EqualTo(2));
                if (ready == 0)
                {
                    if (!column.All(x => x.Task == AtlasTacticalTask.Assemble &&
                        math.all((int2)math.floor(x.Position / game.Map.CellSize) == x.Goal))) continue;
                    if (math.distance(game.Pose(3).Position, column[0].Position) < 36) continue;
                    ready = game.State.Tick;
                    Guard(game, 5, game.Pose(3).Position + new float2(0, 10));
                    continue;
                }
                var seen = Trace<AtlasTacticalObservation>(game).Any(x => !x.History &&
                    x.Mask.HasFlag(IntelMask.Optical));
                TestContext.WriteLine($"第 {game.State.Tick} 刻，前方目视 {seen}，主力任务 {column[0].Task}。");
                if (game.State.Tick == ready + 15)
                {
                    Assert.That(seen, Is.True);
                    Assert.That(column.All(x => x.Task == AtlasTacticalTask.Assemble), Is.True);
                    if (!stays) Guard(game, 5, new float2(266, 130));
                    continue;
                }
                Assert.That(seen, Is.EqualTo(stays));
                Assert.That(column.All(x => stays ? x.Task == AtlasTacticalTask.Advance :
                    x.Task is not (AtlasTacticalTask.Advance or AtlasTacticalTask.Regroup)), Is.True);
                return;
            }
            Assert.Fail("未能在侦察车前出后安排两辆坦克等候。");
        }

        [Test]
        public void SightOnTheOtherFrontCannotReplaceTheObjectiveOfThisWave([Values] bool sameFront)
        {
            using var game = Fjord(new ushort[] { 101, 111, 111, 113, 113 }, new ushort[] { 101, 111, 111 });
            game.Place(game.Units[3], 54, 126);
            game.Place(game.Units[4], 102, 86);
            Guard(game, 6, new float2(54, 182));
            var next = sameFront ? new float2(58, 182) : new float2(110, 86);
            uint launched = 0;
            while (!game.State.Finished && game.State.Tick < 1500)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (launched == 0 && orders.Any(d => d.Task == AtlasTacticalTask.Advance))
                    launched = game.State.Tick;
                if (launched == 0) continue;
                if (game.State.Tick == launched + 60)
                {
                    // 对手撤走，另一辆车在原地附近或另一战线暴露。双方均不改动本席命令。
                    Guard(game, 6, new float2(266, 130));
                    Guard(game, 7, next);
                }
                if (game.State.Tick <= launched + 60 || orders.Length == 0) continue;
                var live = Trace<AtlasTacticalObservation>(game).Where(x => !x.History &&
                    x.Mask.HasFlag(IntelMask.Optical)).ToArray();
                Assert.That(live.Length, Is.EqualTo(1));
                Assert.That(math.distance(live[0].Position, next), Is.LessThan(1));
                var members = orders.Where(x => x.Actor is 2 or 3).ToArray();
                TestContext.WriteLine($"第 {game.State.Tick} 刻，另一个目标在 {live[0].Position}，" +
                    $"首轮成员的命令是 {string.Join("、", members.Select(x => x.Task))}。");
                Assert.That(members.Length, Is.EqualTo(2));
                Assert.That(members.All(x => x.Choice.Wave == 1 &&
                    x.Task == (sameFront ? AtlasTacticalTask.Advance : AtlasTacticalTask.Regroup)), Is.True);
                var attacks = Trace<AtlasTacticalOption>(game).Where(x => x.Actor is 2 or 3 &&
                    x.Task == AtlasTacticalTask.Advance && x.Observation.Equals(live[0])).ToArray();
                Assert.That(attacks.Length, Is.EqualTo(2));
                Assert.That(attacks.All(x => x.Wave == 1 && x.Eligible == sameFront &&
                    (sameFront || x.Reason == AtlasTacticalReason.OtherFront)), Is.True,
                    "异地目视可以留作下一次集结的情报，不能列成这一轮可以执行的命令。");
                return;
            }
            Assert.Fail("未能观察到第一轮出发后的接替目标。");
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
        public void ExploratoryPatrolNeverAbsorbsTheWholeReserveWhileLookingForAContact()
        {
            var force = new List<ushort> { 101, 113 };
            force.AddRange(Enumerable.Repeat((ushort)111, 20));
            using var game = Fjord(force.ToArray(), new ushort[] { 101 });
            game.StepAiFull();
            var orders = Trace<AtlasTacticalDecision>(game);
            var mobile = orders.Where(x => x.Task == AtlasTacticalTask.Patrol &&
                x.Reason == AtlasTacticalReason.Search).ToArray();
            TestContext.WriteLine($"第一轮搜索由 {mobile.Length} 名预备队成员协助，" +
                $"另有 {orders.Count(x => x.Task == AtlasTacticalTask.Hold)} 名成员留守。");
            Assert.That(mobile.Length, Is.EqualTo(2).Or.EqualTo(4));
            Assert.That(mobile.All(x => x.Choice.Observation.Mask == IntelMask.None && !x.Choice.HasMine));
            Assert.That(orders.Any(x => x.Task == AtlasTacticalTask.Advance), Is.False);
        }

        [Test]
        public void ExtraReservesCoverAnExploredDistantMineInPairsAndLeaveGuardsAtHome()
        {
            var force = new List<ushort> { 101, 113 };
            force.AddRange(Enumerable.Repeat((ushort)111, 18));
            using var game = Fjord(force.ToArray(), new ushort[] { 101 });
            game.Place(game.Units[1], 54, 182);
            int2 mine = new(13, 45);
            var patrol = new Dictionary<uint, int2>();
            int guards = 0;
            for (int i = 0; i < 1800 && !game.State.Finished; i++)
            {
                game.StepAiFull();
                if (Trace<AtlasTacticalObservation>(game).Any(x => !x.History)) break;
                var decisions = Trace<AtlasTacticalDecision>(game);
                if (decisions.Length == 0) continue;
                Assert.That(decisions.Any(x => x.Task == AtlasTacticalTask.Advance), Is.False);
                patrol.Clear();
                guards = decisions.Count(x => x.Task == AtlasTacticalTask.Hold);
                foreach (var member in decisions)
                {
                    if (member.Reason != AtlasTacticalReason.WatchMine || !member.Choice.HasMine ||
                        !math.all(member.Choice.Mine == mine)) continue;
                    Assert.That(member.Task, Is.EqualTo(AtlasTacticalTask.Patrol));
                    Assert.That(member.Actor, Is.Not.EqualTo(2u));
                    Assert.That(math.all(member.Goal == mine), Is.False);
                    if (math.distance(member.Position, new float2(54, 182)) < 3 * game.Map.CellSize)
                        patrol.Add(member.Actor, member.Goal);
                }
                if (patrol.Count >= 2) break;
            }
            TestContext.WriteLine($"第 {game.State.Tick} 刻，抵达已探明矿点周围的巡逻成员有 {patrol.Count} 人，留守 {guards} 人。");
            Assert.That(patrol.Count, Is.EqualTo(2));
            Assert.That(patrol.Values.Distinct().Count(), Is.EqualTo(2));
            Assert.That(guards, Is.GreaterThanOrEqualTo(4));
        }

        [Test]
        public void ReservesTakeTheScoutsForwardPostsWhenDistantSightIsLostBeforeEngagement()
        {
            var force = new List<ushort> { 101, 113 };
            force.AddRange(Enumerable.Repeat((ushort)111, 12));
            using var game = Fjord(force.ToArray(), new ushort[] { 101, 111 });
            var home = game.Pose(0).Position;
            float cell = game.Map.CellSize;
            var seen = new HashSet<int2>();
            uint contact = 0, first = 0, recalled = 0;
            for (int i = 0; i < 2600 && !game.State.Finished; i++)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length == 0) continue;
                var scout = game.Pose(1).Position;
                seen.Add((int2)math.floor(scout / cell));
                if (contact == 0 && math.distance(home, scout) > 18 * cell)
                {
                    contact = game.State.Tick;
                    Guard(game, force.Count + 1, scout + math.normalizesafe(scout - home) * 16);
                }
                if (first == 0 && orders.Any(d => d.Task == AtlasTacticalTask.Advance))
                {
                    first = game.State.Tick;
                    Guard(game, force.Count + 1, new float2(266, 130));
                }
                if (recalled == 0 && orders.Any(d => d.Task == AtlasTacticalTask.Regroup &&
                    d.Reason == AtlasTacticalReason.LostContact)) recalled = game.State.Tick;
                if (recalled == 0 || game.State.Tick <= recalled) continue;
                var reserve = orders.Where(d => d.Task == AtlasTacticalTask.Assemble).ToArray();
                if (reserve.Length < 2) continue;
                var near = reserve.Count(d => seen.Any(p => math.distance((float2)p,d.Goal) <= 3) &&
                    math.distance(home, ((float2)d.Goal + .5f) * cell) > 10 * cell);
                TestContext.WriteLine($"第 {contact} 刻侦察车在外遇敌，第 {first} 刻出发，第 {recalled} 刻撤回，" +
                    $"第 {game.State.Tick} 刻另有 {reserve.Length} 名成员集结，其中 {near} 名沿已查探的前方通路就位。");
                Assert.That(orders.Any(d => d.Task == AtlasTacticalTask.Advance), Is.False);
                Assert.That(near, Is.GreaterThanOrEqualTo(2));
                return;
            }
            Assert.Fail($"未能观察到后续集结。接敌 {contact}，首次出发 {first}，撤回 {recalled}。");
        }

        [Test]
        public void APatrolFromAWorkingBaseSupportsTheFirstPairBeyondTheExit()
        {
            using var game = Fjord(new ushort[] { 101, 107, 108, 113, 111, 111 }, new ushort[] { 101 });
            game.Place(game.Units[1], 74, 110);
            game.Place(game.Units[2], 54, 118);
            game.Place(game.Units[3], 54, 122);
            var home = game.Pose(0).Position;
            var owners = new HashSet<uint>();
            var visited = new HashSet<int2>();
            float cell = game.Map.CellSize;
            for (int i = 0; i < 1500 && !game.State.Finished; i++)
            {
                game.StepAiFull();
                if (Trace<AtlasTacticalObservation>(game).Any(x => !x.History)) break;
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    if (d.Actor == 4) visited.Add((int2)math.floor(d.Position / cell));
                    if (d.Actor is not (5 or 6) || d.Task != AtlasTacticalTask.Assemble) continue;
                    if (math.distance(home, d.Position) <= 10 * cell ||
                        !visited.Any(v => math.distance((float2)v, d.Position / cell) < 4)) continue;
                    if (owners.Add(d.Actor))
                        TestContext.WriteLine($"第 {d.Tick} 刻，成员 {d.Actor} 在已侦察的通路上集结，位置 {d.Position}。");
                }
                if (owners.Count >= 2) break;
            }
            Assert.That(owners, Is.EquivalentTo(new uint[] { 5, 6 }));
        }

        [Test]
        public void AStationaryCoreUnderObservationCanBeEngagedOutsideItsCell()
        {
            using var game = Fjord(new ushort[] { 101, 111, 111, 113 }, new ushort[] { 101 });
            game.Place(game.Units[3], 54, 126);
            Guard(game, 4, new float2(54, 182));
            var stopped = new HashSet<uint>();
            var fired = new HashSet<uint>();
            for (int i = 0; i < 1800 && !game.State.Finished; i++)
            {
                game.StepAiFull();
                foreach (var d in Trace<AtlasTacticalDecision>(game))
                {
                    if (d.Actor is not (2 or 3)) continue;
                    stopped.Remove(d.Actor);
                    if (d.Task != AtlasTacticalTask.Advance || !d.Command.HasDestination ||
                        !d.Choice.Observation.Mask.HasFlag(IntelMask.Optical) || d.Choice.Observation.History ||
                        d.Choice.Observation.UnitId != 101 ||
                        math.distance(d.Command.Destination, d.Position) > .01f) continue;
                    Assert.That(d.Goal, Is.Not.EqualTo(new int2(13, 45)));
                    stopped.Add(d.Actor);
                }
                foreach (var shot in Trace<ProjectileEvidence>(game))
                {
                    if (shot.Kind == ProjectileEvent.Launch && stopped.Contains(shot.Source)) fired.Add(shot.Shot);
                    if (shot.Kind != ProjectileEvent.Hit || shot.Target != 5 || shot.Damage <= 0 ||
                        !fired.Contains(shot.Shot)) continue;
                    TestContext.WriteLine($"第 {game.State.Tick} 刻，成员 {shot.Source} 在射程内停车后发射的炮弹命中，扣血 {shot.Damage}。");
                    return;
                }
            }
            Assert.Fail("没有在目视确认且已进入射程后停车开火并打中对方核心。");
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

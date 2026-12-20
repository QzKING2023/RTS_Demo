using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasRecoveryTests
    {
        static T[] Trace<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        static CombatTestWorld Front(int reliefScouts = 0, bool noProduction = false,
            System.Func<int, int, MapCell> terrain = null, int reserveTanks = 0)
        {
            var squad = new ushort[] { 101, 111, 111, 113, 121 }.Concat(Enumerable.Repeat((ushort)113, reliefScouts))
                .Concat(Enumerable.Repeat((ushort)111, reserveTanks));
            var seat = CombatTestWorld.Funded(0, 3, 12, squad.ToArray());
            if (noProduction) seat.StartingMass = 0;
            var game = new CombatTestWorld(new[]
            {
                seat,
                CombatTestWorld.Funded(1, 3, 23, 101, 109, 109, 109, 109, 109, 109, 109, 109),
                CombatTestWorld.Funded(4, 62, 12, 101, 118),
                CombatTestWorld.Funded(5, 62, 23, 101)
            }, 66, 28, terrain);
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            game.Place(game.Units[3], 98, 50);
            Guard(game, game.Units[^2], new float2(115, 50));
            return game;
        }

        static void Guard(CombatTestWorld game, Entity unit, float2 point)
        {
            game.Place(unit, point.x, point.y);
            game.Manager.SetComponentData(unit, new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(point / game.Map.CellSize),
                HasDestination = true, Destination = point
            });
        }

        static Entity[] Generators(CombatTestWorld game) => game.Units.Where(unit =>
            game.Manager.HasComponent<UnitIdentity>(unit) &&
            game.Manager.GetComponentData<UnitIdentity>(unit).UnitId == 109).ToArray();

        static void Surround(CombatTestWorld game, params float2[] positions)
        {
            var generators = Generators(game);
            int blocker = 0;
            foreach (var position in positions)
            foreach (var offset in new[] { new float2(1, 0), new float2(-1, 0), new float2(0, 1), new float2(0, -1) })
            {
                var point = position + offset * 1.45f;
                game.Place(generators[blocker++], point.x, point.y);
            }
        }

        // 和单挑受阻对照一样，只在发令后堵住两辆车的出发处，不修改 AI 的状态或决策。
        static void BlockDeparture(CombatTestWorld game)
        {
            uint departure = 0;
            while (game.State.Tick < 1800)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (departure == 0)
                {
                    var pair = orders.Where(o => o.Task == AtlasTacticalTask.Advance).ToArray();
                    if (pair.Length != 2) continue;
                    departure = game.State.Tick;
                    Surround(game, pair[0].Position, pair[1].Position);
                }
                if (orders.Count(o => o.Task == AtlasTacticalTask.Regroup && o.Reason == AtlasTacticalReason.Stalled) != 2)
                    continue;
                TestContext.WriteLine($"第 {departure} 刻开始推进，第 {game.State.Tick} 刻受阻重整。");
                return;
            }
            Assert.Fail($"第 {departure} 刻开始推进，未复现主力受阻。");
        }

        static void ClearDeparture(CombatTestWorld game)
        {
            int index = 0;
            foreach (var generator in Generators(game))
                game.Place(generator, 22 + index++ * 4, 94);
        }

        [Test]
        public void AfterLosingTheRouteScoutTheAircraftFindsTheEnemyAndExistingTanksMoveAndFire()
        {
            using var game = Front();
            BlockDeparture(game);
            ClearDeparture(game);
            game.Kill(3);
            var origin = game.Pose(4).Position;
            var advancing = new HashSet<uint>();
            uint firstFlight = 0, sight = 0;
            bool lost = false;
            for (int tick = 0; tick < 2000; tick++)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length != 0)
                {
                    bool visible = Trace<AtlasTacticalObservation>(game).Any(t => !t.History &&
                        t.Mask.HasFlag(IntelMask.Optical) && t.UnitId == 118);
                    if (!visible) lost = true;
                    if (lost && visible && sight == 0) sight = game.State.Tick;
                    foreach (var order in orders)
                    {
                        if (order.Actor == 5 && order.Task != AtlasTacticalTask.Hold &&
                            math.distance(order.Position, origin) >= game.Map.CellSize && firstFlight == 0)
                            firstFlight = game.State.Tick;
                        if (order.Actor is not (2 or 3) || order.Task != AtlasTacticalTask.Advance) continue;
                        Assert.That(order.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
                        Assert.That(order.Choice.Observation.History, Is.False);
                        if (order.Position.x > 60) advancing.Add(order.Actor);
                    }
                }
                foreach (var shot in Trace<ProjectileEvidence>(game))
                    if (shot.Kind == ProjectileEvent.Launch && advancing.Contains(shot.Source))
                    {
                        TestContext.WriteLine($"第 {firstFlight} 刻侦察机已离开原地，第 {sight} 刻恢复目视，" +
                            $"第 {shot.Tick} 刻坦克从 {shot.Origin} 开火。");
                        Assert.That(firstFlight, Is.Positive);
                        Assert.That(sight, Is.GreaterThan(firstFlight));
                        Assert.That(shot.Tick, Is.GreaterThan(sight));
                        return;
                    }
            }
            Assert.Fail($"侦察机出发 {firstFlight}，恢复目视 {sight}，已推进的坦克 {advancing.Count} 辆，未开火。");
        }

        [Test]
        public void WhenBothFlanksAreImpassableAnOpenCentreAndFreshSightLetTheTanksEngageAgain()
        {
            using var game = Front(terrain: (x, y) => new MapCell(x >= 26 && x <= 46 && (y < 9 || y > 15)
                ? ElevationTier.Seabed : ElevationTier.Plains));
            BlockDeparture(game);
            ClearDeparture(game);
            var routes = Trace<AtlasTacticalOption>(game).Where(o => o.Task == AtlasTacticalTask.ScoutRoute).ToArray();
            Assert.That(routes.Select(o => o.Route), Is.EquivalentTo(new[] { 1, 2 }));
            Assert.That(routes.All(o => !o.Eligible && o.Reason == AtlasTacticalReason.RouteBlocked), Is.True);
            uint moved = 0;
            for (int tick = 0; tick < 1600; tick++)
            {
                game.StepAiFull();
                foreach (var order in Trace<AtlasTacticalDecision>(game))
                {
                    Assert.That(order.Task, Is.Not.EqualTo(AtlasTacticalTask.Flank));
                    if (order.Actor is not (2 or 3) || order.Task != AtlasTacticalTask.Advance) continue;
                    Assert.That(order.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
                    if (order.Position.x > 60 && moved == 0) moved = order.Tick;
                }
                if (moved != 0 && Trace<ProjectileEvidence>(game).Any(e => e.Kind == ProjectileEvent.Launch &&
                    e.Source is 2 or 3 && e.Tick > moved))
                {
                    TestContext.WriteLine($"两侧都无法通过。原来的坦克第 {moved} 刻通过中路，第 {game.State.Tick} 刻开火。");
                    return;
                }
            }
            Assert.Fail($"两侧不可通行，侦察车仍在。主力从中路推进至前线的时刻为 {moved}，没有开火。");
        }

        [Test]
        public void AfterTwoRouteScoutsAreLostAThirdIsNotSentToTheSameUnconfirmedCrossing()
        {
            using var game = Front(reliefScouts: 2);
            BlockDeparture(game);
            ClearDeparture(game);
            var losses = new HashSet<uint>();
            int? route = null;
            uint resumed = 0;
            for (int tick = 0; tick < 2000; tick++)
            {
                game.StepAiFull();
                foreach (var order in Trace<AtlasTacticalDecision>(game))
                {
                    if (order.Task == AtlasTacticalTask.ScoutRoute && !losses.Contains(order.Actor))
                    {
                        Assert.That(order.Reason, Is.Not.EqualTo(AtlasTacticalReason.RouteConfirmed));
                        route ??= order.Choice.Route;
                        Assert.That(order.Choice.Route, Is.EqualTo(route.Value));
                        Assert.That(losses.Count, Is.LessThan(2), "第三辆车又被派往两次受挫的同一条侧路。");
                        losses.Add(order.Actor);
                        TestContext.WriteLine($"第 {order.Tick} 刻在侦察途中失去成员 {order.Actor}，目标 {order.Goal}。");
                        game.Manager.SetComponentData(game.Find(order.Actor), new Health());
                    }
                    if (losses.Count == 2 && order.Task == AtlasTacticalTask.Advance && order.Actor is 2 or 3 &&
                        order.Choice.Observation.Mask.HasFlag(IntelMask.Optical) && order.Position.x > 60)
                        resumed = order.Tick;
                }
                if (resumed != 0 && Trace<ProjectileEvidence>(game).Any(e =>
                    e.Kind == ProjectileEvent.Launch && e.Source is 2 or 3))
                {
                    TestContext.WriteLine($"第 {game.State.Tick} 刻，主力在重新确认敌情后到达前线并开火。");
                    return;
                }
            }
            Assert.Fail($"连续损失 {losses.Count} 辆侦察车后，原有两辆坦克没有推进和开火。");
        }

        static AtlasTacticalDecision TrapScout(CombatTestWorld game)
        {
            BlockDeparture(game);
            ClearDeparture(game);
            for (int tick = 0; tick < 15; tick++) game.StepAiFull();
            var mission = Trace<AtlasTacticalDecision>(game).Single(o => o.Task == AtlasTacticalTask.ScoutRoute);
            // 在己方一侧堵住侦察车，避免前线炮火先摧毁障碍。
            game.Place(game.Units[3], 54, 50);
            Surround(game, game.Pose(3).Position);
            return mission;
        }

        [Test]
        public void ARouteThatLooksOpenButKeepsTheScoutInPlaceDoesNotTieUpTheMainForce()
        {
            using var game = Front();
            var mission = TrapScout(game);
            var origin = game.Pose(3).Position;
            int attempts = 0;
            uint moved = 0;
            for (int tick = 0; tick < 2000; tick++)
            {
                game.StepAiFull();
                foreach (var order in Trace<AtlasTacticalDecision>(game))
                {
                    if (order.Task == AtlasTacticalTask.ScoutRoute)
                    {
                        Assert.That(order.Actor, Is.EqualTo(mission.Actor));
                        Assert.That(math.distance(order.Position, origin), Is.LessThan(game.Map.CellSize),
                            $"第 {order.Tick} 刻，侦察车在 {order.Position}，仍有 {Generators(game).Length} 座发电厂。");
                        attempts++;
                    }
                    if (order.Actor is 2 or 3 && order.Task == AtlasTacticalTask.Advance && order.Position.x > 60 &&
                        order.Choice.Observation.Mask.HasFlag(IntelMask.Optical)) moved = order.Tick;
                }
                if (moved == 0 || !Trace<ProjectileEvidence>(game).Any(e =>
                    e.Kind == ProjectileEvent.Launch && e.Source is 2 or 3)) continue;
                TestContext.WriteLine($"侦察车连续 {attempts} 次接到探路命令却走不出去。第 {game.State.Tick} 刻，原来的坦克从前线开火。");
                Assert.That(attempts, Is.GreaterThan(10), "暂时受阻时仍应保留已经选好的侧路。");
                return;
            }
            Assert.Fail($"侦察车已尝试 {attempts} 次，主力始终没有推进和开火。");
        }

        [Test]
        public void ARelievedScoutCanLeaveAgainOnceTheObstaclesAreGone()
        {
            using var game = Front(noProduction: true);
            var mission = TrapScout(game);
            var origin = game.Pose(3).Position;
            uint reopened = 0;
            for (int tick = 0; tick < 1200; tick++)
            {
                game.StepAiFull();
                foreach (var order in Trace<AtlasTacticalDecision>(game))
                {
                    if (order.Actor != mission.Actor) continue;
                    if (reopened == 0 && order.Task != AtlasTacticalTask.ScoutRoute)
                    {
                        ClearDeparture(game);
                        reopened = order.Tick;
                    }
                    if (reopened == 0 || order.Task == AtlasTacticalTask.Hold ||
                        math.distance(order.Position, origin) < game.Map.CellSize) continue;
                    Assert.That(game.Manager.HasComponent<UnitIdentity>(game.Units[4]), Is.True);
                    TestContext.WriteLine($"第 {reopened} 刻道路恢复，第 {order.Tick} 刻原先受阻的侦察车已重新出动。");
                    return;
                }
            }
            Assert.Fail($"第 {reopened} 刻道路恢复后，侦察车始终未能出动。");
        }

        [Test]
        public void AfterLosingBothSensorsAndTheAllyTheRemainingTanksScoutInAPairBeforeFiring()
        {
            using var game = Front(noProduction: true);
            BlockDeparture(game);
            ClearDeparture(game);
            game.Kill(3);
            game.Kill(4);
            game.Kill(5);
            var pair = new HashSet<uint>();
            bool lost = false;
            for (int tick = 0; tick < 1600; tick++)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length != 0 && !Trace<AtlasTacticalObservation>(game).Any(t => !t.History &&
                    t.Mask.HasFlag(IntelMask.Optical))) lost = true;
                if (lost && pair.Count < 2 && orders.Length > 0)
                    Assert.That(orders.Select(o => o.Actor), Is.EquivalentTo(new uint[] { 2, 3 }));
                foreach (var order in orders)
                {
                    if (order.Actor is not (2 or 3)) continue;
                    if (order.Task == AtlasTacticalTask.Advance)
                        Assert.That(order.Choice.Observation.Mask.HasFlag(IntelMask.Optical) &&
                            !order.Choice.Observation.History, Is.True);
                    if (lost && order.Position.x > 60 && order.Task is AtlasTacticalTask.Scout or
                        AtlasTacticalTask.Investigate or AtlasTacticalTask.Patrol)
                        pair.Add(order.Actor);
                }
                if (pair.Count == 2 && Trace<ProjectileEvidence>(game).Any(e =>
                    e.Kind == ProjectileEvent.Launch && pair.Contains(e.Source)))
                {
                    TestContext.WriteLine($"两辆坦克结伴侦察，第 {game.State.Tick} 刻在前线开火。");
                    return;
                }
            }
            Assert.Fail($"失去专职侦察单位后，实际前出侦察的坦克只有 {pair.Count} 辆，未能接战。");
        }

        [Test]
        public void AnOpenFlankStillRequiresTheGroundScoutToReachItBeforeTheColumnDeparts()
        {
            using var game = Front();
            Guard(game, game.Units[^3], new float2(250, 50));
            Guard(game, game.Units[^1], new float2(250, 94));
            BlockDeparture(game);
            ClearDeparture(game);
            game.Manager.SetComponentData(game.Units[^2], new Health());
            var route = 0;
            uint departed = 0, confirmed = 0;
            for (int tick = 0; tick < 2400; tick++)
            {
                game.StepAiFull();
                foreach (var order in Trace<AtlasTacticalDecision>(game))
                {
                    if (order.Task == AtlasTacticalTask.ScoutRoute)
                    {
                        Assert.That(order.Actor, Is.EqualTo(4));
                        if (departed == 0) departed = order.Tick;
                        if (order.Reason != AtlasTacticalReason.RouteConfirmed || confirmed != 0) continue;
                        confirmed = order.Tick;
                        route = order.Choice.Route;
                    }
                    Assert.That(order.Task, Is.Not.EqualTo(AtlasTacticalTask.Advance), $"第 {order.Tick} 刻，确认于 {confirmed}。");
                    if (order.Task != AtlasTacticalTask.Flank) continue;
                    Assert.That(order.Choice.Route, Is.EqualTo(route));
                    Assert.That(confirmed, Is.GreaterThan(departed + MatchState.TickRate * 15));
                    Assert.That(order.Tick, Is.GreaterThanOrEqualTo(confirmed));
                    TestContext.WriteLine($"侦察车第 {departed} 刻出发，第 {confirmed} 刻确认侧路，主力第 {order.Tick} 刻跟进。");
                    return;
                }
            }
            Assert.Fail($"侦察车第 {departed} 刻出发，确认时间为 {confirmed}，仍没有侧路反攻。");
        }

        static void LoseScoutsDuringRally(CombatTestWorld game)
        {
            uint departure = 0, assembly = 0;
            while (game.State.Tick < 1500)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length == 0) continue;
                if (departure == 0)
                {
                    if (!orders.Any(o => o.Task == AtlasTacticalTask.Advance)) continue;
                    departure = game.State.Tick;
                    Guard(game, game.Units[^2], new float2(246, 50));
                    game.Place(game.Units[3], 70, 50);
                    continue;
                }
                if (orders.Count(o => o.Task == AtlasTacticalTask.Assemble) != 4 ||
                    orders.Count(o => o.Task == AtlasTacticalTask.Hold) < 4) continue;
                assembly = game.State.Tick;
                break;
            }
            Assert.That(assembly, Is.GreaterThan(departure), "上轮出击结束后，应有四辆车重新集结。");
            game.Kill(3);
            game.Kill(4);
        }

        [Test]
        public void AShortGapInScoutingDoesNotPullTheLastReservesAwayFromAnAlertAndAnExistingRally()
        {
            using var game = Front(noProduction: true, reserveTanks: 6);
            LoseScoutsDuringRally(game);
            Guard(game, game.Units[^2], new float2(22, 50));
            for (int turn = 0; turn < 7; turn++)
            {
                for (int tick = 0; tick < 15; tick++) game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (turn == 0)
                {
                    Assert.That(orders.Count(o => o.Task == AtlasTacticalTask.Defend &&
                        o.Reason == AtlasTacticalReason.HomeThreat), Is.EqualTo(1));
                    Guard(game, game.Units[^2], new float2(246, 50));
                }
                var rally = orders.Count(o => o.Task == AtlasTacticalTask.Assemble);
                var home = orders.Count(o => o.Task == AtlasTacticalTask.Hold);
                TestContext.WriteLine($"第 {game.State.Tick} 刻，集结 {rally} 辆，留守 {home} 辆。");
                Assert.That(rally, Is.GreaterThanOrEqualTo(3));
                Assert.That(orders.Count(o => o.Task == AtlasTacticalTask.Patrol &&
                    o.Reason == AtlasTacticalReason.Search), Is.Zero, "前线仍在集结，后方不应因短暂缺少侦察车而抽走最后两名后备。");
                Assert.That(home, Is.GreaterThanOrEqualTo(3));
            }
        }

        [Test]
        public void WhenTheScoutNeverReturnsTheWaitingColumnCanStillGetAFreshPatrol()
        {
            using var game = Front(noProduction: true, reserveTanks: 6);
            LoseScoutsDuringRally(game);
            uint lost = game.State.Tick;
            var patrol = new Dictionary<uint, float2>();
            for (int tick = 0; tick < 900; tick++)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length == 0) continue;
                var searching = orders.Where(o => o.Task == AtlasTacticalTask.Patrol &&
                    o.Reason == AtlasTacticalReason.Search).ToArray();
                if (searching.Length == 0) continue;
                Assert.That(searching, Has.Length.EqualTo(2));
                Assert.That(orders.Count(o => o.Task == AtlasTacticalTask.Assemble), Is.EqualTo(4));
                Assert.That(game.State.Tick - lost, Is.GreaterThan(3 * MatchState.TickRate));
                foreach (var unit in searching) patrol.TryAdd(unit.Actor, unit.Position);
                if (!searching.All(o => math.distance(o.Position, patrol[o.Actor]) >= game.Map.CellSize)) continue;
                TestContext.WriteLine($"第 {lost} 刻失去侦察单位。无人补充，第 {game.State.Tick} 刻两辆车均已离开原地。");
                return;
            }
            Assert.Fail("侦察单位始终没有补充，原有四辆车仍在集结，后备车无人出动。");
        }

        [Test]
        public void RecoveryLeavesTheUnitsDefendingHomeOnDuty()
        {
            using var game = Front(noProduction: true);
            BlockDeparture(game);
            ClearDeparture(game);
            game.Kill(3);
            game.Kill(4);
            Guard(game, game.Units[^2], new float2(22, 50));
            for (int tick = 0; tick < 15; tick++) game.StepAiFull();
            var orders = Trace<AtlasTacticalDecision>(game);
            Assert.That(orders.Select(d => d.Actor), Is.EquivalentTo(new uint[] { 2, 3 }));
            var defender = orders.Single(o => o.Task == AtlasTacticalTask.Defend);
            Assert.That(defender.Reason, Is.EqualTo(AtlasTacticalReason.HomeThreat));
            Assert.That(orders.Any(o => o.Task is AtlasTacticalTask.Patrol or AtlasTacticalTask.Advance), Is.False);
            Assert.That(game.Manager.GetComponentData<LandOrder>(game.Find(defender.Actor)), Is.EqualTo(defender.Command));
        }

        [Test]
        public void AnAircraftCanRediscoverTheFarBankWithoutGivingTheTanksAGroundCrossing()
        {
            using var game = Front(noProduction: true, terrain: (x, _) =>
                new MapCell(x >= 34 && x <= 43 ? ElevationTier.Seabed : ElevationTier.Plains));
            Guard(game, game.Units[^3], new float2(250, 50));
            Guard(game, game.Units[^1], new float2(250, 94));
            BlockDeparture(game);
            ClearDeparture(game);
            game.Kill(3);
            Guard(game, game.Units[^2], new float2(202, 50));
            for (int tick = 0; tick < 1800; tick++)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length == 0) continue;
                Assert.That(orders.Any(o => o.Task is AtlasTacticalTask.ScoutRoute or AtlasTacticalTask.Flank or
                    AtlasTacticalTask.Advance), Is.False);
                var sight = Trace<AtlasTacticalObservation>(game).Any(o => o.UnitId == 118 && !o.History &&
                    o.Mask.HasFlag(IntelMask.Optical) && o.Position.x > 180);
                if (!sight) continue;
                Assert.That(game.Pose(4).Position.x, Is.GreaterThan(180));
                var rejected = Trace<AtlasTacticalOption>(game).Where(o => o.Task == AtlasTacticalTask.Advance &&
                    !o.Eligible && o.Observation.UnitId == 118 && o.Reason == AtlasTacticalReason.Unreachable);
                Assert.That(rejected.Select(o => o.Actor), Is.EquivalentTo(new uint[] { 2, 3 }));
                TestContext.WriteLine($"第 {game.State.Tick} 刻侦察机飞抵对岸，原有两辆坦克仍然无路可走。");
                return;
            }
            Assert.Fail("侦察机没有飞过水域重新取得目视。");
        }

        [Test]
        public void AConfirmedFlankCannotKeepWaitingForAColumnThatNeverGetsToItsPosts()
        {
            using var game = Front(noProduction: true);
            Guard(game, game.Units[^3], new float2(250, 50));
            Guard(game, game.Units[^1], new float2(250, 94));
            BlockDeparture(game);
            ClearDeparture(game);
            game.Manager.SetComponentData(game.Units[^2], new Health());
            uint trapped = 0, confirmed = 0;
            for (int tick = 0; tick < 3000; tick++)
            {
                game.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(game);
                if (orders.Length == 0) continue;
                if (trapped == 0 && orders.Count(o => o.Task == AtlasTacticalTask.Assemble && o.Choice.Route != 0) == 2)
                {
                    trapped = game.State.Tick;
                    Surround(game, game.Pose(1).Position, game.Pose(2).Position);
                }
                if (confirmed == 0 && orders.Any(o => o.Task == AtlasTacticalTask.ScoutRoute &&
                    o.Reason == AtlasTacticalReason.RouteConfirmed))
                    confirmed = game.State.Tick;
                if (confirmed == 0) continue;
                Assert.That(orders.Any(o => o.Task == AtlasTacticalTask.Flank), Is.False);
                if (orders.Any(o => o.Task == AtlasTacticalTask.ScoutRoute)) continue;
                Assert.That(trapped, Is.Positive);
                Assert.That(game.State.Tick - confirmed, Is.InRange(450u, 480u));
                Assert.That(orders.Any(o => o.Actor == 4), Is.True, "必须是侦察车活着时放弃失效任务。");
                TestContext.WriteLine($"第 {trapped} 刻坦克受阻，第 {confirmed} 刻侦察车确认路线，第 {game.State.Tick} 刻解除任务。");
                return;
            }
            Assert.Fail($"第 {trapped} 刻坦克受阻，侧路确认于第 {confirmed} 刻，仍在等待集结。");
        }

        [Test]
        public void HiddenRelocationDuringRecoveryCannotSteerTheSearchBeforeANewSignal()
        {
            using var near = Front(noProduction: true);
            using var far = Front(noProduction: true);
            foreach (var game in new[] { near, far })
            {
                Guard(game, game.Units[^3], new float2(250, 50));
                Guard(game, game.Units[^1], new float2(250, 94));
                BlockDeparture(game);
                ClearDeparture(game);
                game.Kill(3);
                Guard(game, game.Units[^2], new float2(game == near ? 170 : 220, 50));
            }
            int checkedOrders = 0;
            for (int tick = 0; tick < 1500; tick++)
            {
                near.StepAiFull();
                far.StepAiFull();
                var orders = Trace<AtlasTacticalDecision>(near);
                if (orders.Length == 0) continue;
                var signals = Trace<AtlasTacticalObservation>(near);
                var other = Trace<AtlasTacticalObservation>(far);
                if (signals.Any(o => !o.History))
                {
                    Assert.That(other.Any(o => !o.History), Is.False);
                    Assert.That(checkedOrders, Is.GreaterThan(10));
                    TestContext.WriteLine($"前 {checkedOrders} 轮候选和命令一致，第 {near.State.Tick} 刻较近的目标才被重新探测到。");
                    return;
                }
                Assert.That(other, Is.EqualTo(signals));
                Assert.That(Trace<AtlasTacticalOption>(far), Is.EqualTo(Trace<AtlasTacticalOption>(near)));
                Assert.That(Trace<AtlasTacticalDecision>(far), Is.EqualTo(orders));
                Assert.That(orders.Any(o => o.Task is AtlasTacticalTask.Advance or AtlasTacticalTask.Flank), Is.False);
                checkedOrders++;
            }
            Assert.Fail("没有重新探测到较近的目标，无法核实失联后的侦察。");
        }
    }
}

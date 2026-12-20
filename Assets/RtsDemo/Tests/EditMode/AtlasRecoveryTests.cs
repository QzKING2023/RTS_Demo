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

        static CombatTestWorld Front(bool narrow = false, int reliefScouts = 0)
        {
            var squad = new ushort[] { 101, 111, 111, 113, 121 }.Concat(Enumerable.Repeat((ushort)113, reliefScouts));
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 12, squad.ToArray()),
                CombatTestWorld.Funded(1, 3, 23, 101, 109, 109, 109, 109, 109, 109, 109, 109),
                CombatTestWorld.Funded(4, 62, 12, 101, 118),
                CombatTestWorld.Funded(5, 62, 23, 101)
            }, 66, 28, (x, y) => new MapCell(narrow && x >= 26 && x <= 46 && (y < 9 || y > 15)
                ? ElevationTier.Seabed : ElevationTier.Plains));
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            game.Place(game.Units[3], 98, 50);
            var guard = game.Units[^2];
            game.Place(guard, 115, 50);
            game.Manager.SetComponentData(guard, new LandOrder
            {
                HasGoal = true, GoalCell = new int2(28, 12), HasDestination = true, Destination = new float2(115, 50)
            });
            return game;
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
            using var game = Front(narrow: true);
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

        [Test]
        public void ARouteThatLooksOpenButKeepsTheScoutInPlaceDoesNotTieUpTheMainForce()
        {
            using var game = Front();
            BlockDeparture(game);
            ClearDeparture(game);
            for (int tick = 0; tick < 15; tick++) game.StepAiFull();
            var mission = Trace<AtlasTacticalDecision>(game).Single(o => o.Task == AtlasTacticalTask.ScoutRoute);
            // 在己方一侧堵住侦察车，避免前线炮火先摧毁障碍。
            game.Place(game.Units[3], 54, 50);
            var origin = game.Pose(3).Position;
            Surround(game, origin);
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
        public void AfterLosingBothSensorsAndTheAllyTheRemainingTanksScoutInAPairBeforeFiring()
        {
            using var game = Front();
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
    }
}

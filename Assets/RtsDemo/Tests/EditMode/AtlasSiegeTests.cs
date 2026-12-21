using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSiegeTests
    {
        static readonly float2 Core = new(62, 294);

        static CombatTestWorld Canal(int reserves = 14)
        {
            var force = new ushort[] { 101, 113, 118, 118 }
                .Concat(Enumerable.Repeat((ushort)111, reserves)).ToArray();
            var game = new CombatTestWorld(CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3)
                .BuildBlueprint(), new MatchSetup { Seats = new[]
                {
                    CombatTestWorld.Funded(0, 15, 73, 101, 106),
                    CombatTestWorld.Funded(1, 28, 42, 101),
                    CombatTestWorld.Funded(2, 15, 16, 101),
                    CombatTestWorld.Funded(4, 108, 16, 101),
                    CombatTestWorld.Funded(5, 95, 47, 101),
                    CombatTestWorld.Funded(6, 108, 73, force)
                } });
            game.EnableAi(73, 6);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            game.StepFull(14);
            // 保留其余各席和后方部队。侦察车看见敌方核心，两台攻城机甲离工程兵更近。
            Station(game, 0, Core);
            Station(game, 1, new float2(70, 294));
            game.Place(game.Units[7], 78, 298);
            game.Place(game.Units[8], 74, 290);
            game.Place(game.Units[9], 74, 298);
            return game;
        }

        static void Station(CombatTestWorld game, int index, float2 at)
        {
            game.Place(game.Units[index], at.x, at.y);
            game.Manager.SetComponentData(game.Units[index], new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(at / game.Map.CellSize),
                HasDestination = true, Destination = at
            });
        }

        static T[] Rows<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        static CombatTestWorld Pursuit(float scoutX, out float2 site)
        {
            var tanks = new ushort[] { 101 }.Concat(Enumerable.Repeat((ushort)102, 8)).ToArray();
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 101, 113),
                CombatTestWorld.Funded(1, 4, 21, tanks),
                CombatTestWorld.Funded(4, 40, 21, 101),
                CombatTestWorld.Funded(5, 20, 6, 101)
            }, 48, 28);
            game.EnableAi(42, 0, 1);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasEncounterExport.Attach(game.Manager, game.Match);

            // 第一席有侦察车，第二席四辆车在前方，另四辆留在家附近。
            // 只固定敌方核心的初始驻守命令，不给甲队指定搜索方向或进攻目标。
            game.Place(game.Units[1], scoutX, 26);
            for (int i = 0; i < 4; i++) game.Place(game.Units[3 + i], 50, 18 + 4 * i);
            site = new float2(82.5f, 26);
            Station(game, game.Units.Length - 1, site);
            game.Kill(game.Units.Length - 2);
            game.StepFull(15);
            game.StepAiFull();
            return game;
        }

        [Test]
        public void LosingTheAlliedScoutSendsOnePursuerToCheckOnlyTheLastObservedSite()
        {
            using var game = Pursuit(66, out var site);
            var column = Rows<AtlasTacticalDecision>(game)
                .Where(o => o.Reason == AtlasTacticalReason.PursueStronghold).Select(o => o.Actor).ToArray();
            Assert.That(column.Length, Is.AtLeast(2));
            game.Kill(1);
            Station(game, game.Units.Length - 1, new float2(154, 82));
            while (game.State.Tick < 31) game.StepAiFull();
            var orders = Rows<AtlasTacticalDecision>(game).Where(o => o.Seat == 1).ToArray();
            var check = orders.Single(o => o.Reason == AtlasTacticalReason.LastSeen);
            var options = Rows<AtlasTacticalOption>(game).Where(o => o.Seat == 1 && o.Eligible &&
                o.Reason == AtlasTacticalReason.LastSeen).ToArray();
            CollectionAssert.AreEquivalent(column, options.Select(o => o.Actor));
            var nearest = orders.Where(o => column.Contains(o.Actor))
                .OrderBy(o => math.distancesq(o.Position, site)).ThenBy(o => o.Actor).First();
            Assert.That(check.Actor, Is.EqualTo(nearest.Actor));
            Assert.That(check.Task, Is.EqualTo(AtlasTacticalTask.Investigate));
            Assert.That(column, Does.Contain(check.Actor));
            Assert.That(check.Choice.Observation.History, Is.True);
            Assert.That(check.Choice.Observation.UnitId, Is.Zero);
            Assert.That(check.Choice.Observation.Position, Is.EqualTo(site));
            Assert.That(check.Command.GoalCell, Is.EqualTo((int2)math.floor(site / game.Map.CellSize)));
            Assert.That(orders.Any(o => o.Command.FocusVisibleCore ||
                o.Reason == AtlasTacticalReason.PursueStronghold), Is.False);
            Assert.That(orders.Count(o => o.Task == AtlasTacticalTask.Hold), Is.AtLeast(4));

            while (game.State.Tick < 46) game.StepAiFull();
            var next = Rows<AtlasTacticalDecision>(game).Single(o => o.Actor == check.Actor);
            Assert.That(next.Reason, Is.EqualTo(AtlasTacticalReason.LastSeen));
            Assert.That(math.distance(next.Position, site), Is.LessThan(math.distance(check.Position, site)));
        }

        [Test]
        public void ASearchingAllyRevealsTheSurvivorAndTanksWithoutTheirOwnScoutHitTheCore()
        {
            using var game = Pursuit(54, out var site);
            uint core = game.Manager.GetComponentData<SimId>(game.Units[^1]).Value;
            Assert.That(Rows<AtlasTacticalObservation>(game), Is.Empty);
            var scout = Rows<AtlasTacticalDecision>(game).Single(d => d.Seat == 0);
            Assert.That(scout.Reason, Is.EqualTo(AtlasTacticalReason.SearchSurvivors));
            Assert.That(scout.Command.HasGoal, Is.True);

            uint radar = 0, sight = 0, departing = 0;
            var column = new Dictionary<uint, float>();
            var shells = new HashSet<uint>();
            while (game.State.Tick < 15 * MatchState.TickRate)
            {
                game.StepAiFull();
                foreach (var contact in Rows<AtlasTacticalObservation>(game))
                {
                    if (contact.Seat != 1 || contact.History || math.any(contact.Position != site)) continue;
                    if ((contact.Mask & IntelMask.Optical) == 0)
                    {
                        if (radar == 0 && (contact.Mask & IntelMask.Radar) != 0) radar = contact.ObservedTick;
                    }
                    else if (sight == 0)
                    {
                        sight = contact.ObservedTick;
                        Assert.That(math.distance(game.Pose(1).Position, site),
                            Is.LessThan(math.distance(scout.Position, site)));
                    }
                }
                foreach (var order in Rows<AtlasTacticalDecision>(game))
                {
                    if (order.Seat != 1) continue;
                    if (order.Reason != AtlasTacticalReason.PursueStronghold)
                    {
                        column.Remove(order.Actor);
                        continue;
                    }
                    Assert.That(sight, Is.Positive);
                    Assert.That(order.Choice.Observation.Position, Is.EqualTo(site));
                    Assert.That(order.Choice.Observation.Mask & IntelMask.Optical, Is.EqualTo(IntelMask.Optical));
                    Assert.That(order.Choice.Observation.ObservedTick, Is.EqualTo(order.Tick - 1));
                    Assert.That(order.Command.HasGoal, Is.True);
                    if (departing == 0) departing = order.Tick;
                    column.TryAdd(order.Actor, math.distance(order.Position, site));
                }
                foreach (var shot in Rows<ProjectileEvidence>(game))
                {
                    if (shot.Target != core) continue;
                    if (shot.Kind == ProjectileEvent.Launch && column.TryGetValue(shot.Source, out float start))
                    {
                        Assert.That(math.distance(shot.Origin, site), Is.LessThan(start - game.Map.CellSize));
                        shells.Add(shot.Shot);
                    }
                    if (shot.Kind != ProjectileEvent.Hit || !shells.Contains(shot.Shot) || shot.Damage <= 0) continue;
                    Assert.That(radar, Is.Positive);
                    Assert.That(radar, Is.LessThan(sight));
                    Assert.That(column.Count, Is.GreaterThanOrEqualTo(2));
                    TestContext.WriteLine($"第二席第 {radar} 刻收到回波，第 {sight} 刻获得目视，" +
                        $"第 {departing} 刻开始追击。第 {shot.Tick} 刻，T2 主战坦克（102）的炮弹打掉核心 {shot.Damage} 点生命。");
                    return;
                }
            }
            Assert.Fail($"未见追击部队命中核心。回波 {radar}，目视 {sight}，出发 {departing}，" +
                $"接令 {column.Count} 人，向核心开火 {shells.Count} 次。");
        }

        [Test]
        public void ForwardMechsJoinTheMainForceAndFireAtTheCorePastANearerEngineer()
        {
            using var game = Canal();
            game.StepFull();
            game.StepAiFull();
            var orders = Rows<AtlasTacticalDecision>(game);
            var guns = orders.Where(o => o.Reason == AtlasTacticalReason.CoreInRange).ToArray();
            Assert.That(Rows<AtlasTacticalObservation>(game).Any(o => o.UnitId == 106 && o.Health > 0), Is.True);
            Assert.That(guns.Select(o => o.Actor), Is.EquivalentTo(new uint[] { 9, 10 }));
            Assert.That(orders.Count(o => o.Task == AtlasTacticalTask.Hold), Is.GreaterThanOrEqualTo(4));
            foreach (var gun in guns)
            {
                Assert.That(gun.Choice.Wave, Is.Positive);
                Assert.That(gun.Command.Destination, Is.EqualTo(gun.Position));
                Assert.That(gun.Command.FocusVisibleCore, Is.True);
                Assert.That(gun.Command.CorePosition, Is.EqualTo(Core));
                Assert.That(Rows<AtlasTacticalOption>(game), Does.Contain(gun.Choice));
            }
            var fired = new HashSet<uint>();
            while (game.State.Tick < 75 && fired.Count < 2)
            {
                game.StepAiFull();
                foreach (var shot in Rows<ProjectileEvidence>(game))
                    if (shot.Kind == ProjectileEvent.Launch && shot.Target == 1 && shot.Source is 9 or 10)
                        fired.Add(shot.Source);
            }
            Assert.That(fired.Count, Is.EqualTo(2));
            TestContext.WriteLine($"截至第 {game.State.Tick} 刻，两台 T3 攻城机甲（118）都已向目视核心开火。");
        }

        [Test]
        public void ReinforcementsKeepTheirAssignmentAsTheyMoveIntoFiringRange()
        {
            using var game = Canal(26);
            // 后援从西面进入射程，主力在东面交火。只部署起点，此后由普通 AI 派遣。
            for (int i = 0; i < 16; i++)
                game.Place(game.Units[10 + i], 42 - i / 8 * 4, 278 + i % 8 * 4);
            game.StepFull();
            game.StepAiFull();
            var first = Rows<AtlasTacticalDecision>(game).First(o => o.Reason == AtlasTacticalReason.CoreInRange);
            while (game.State.Tick < 31) game.StepAiFull();
            var departing = Rows<AtlasTacticalDecision>(game)
                .Where(o => o.Reason == AtlasTacticalReason.ReinforceFront).ToDictionary(o => o.Actor);
            Assert.That(departing.Count, Is.GreaterThanOrEqualTo(2));
            foreach (var rear in departing.Values)
            {
                Assert.That(rear.Choice.Wave, Is.EqualTo(first.Choice.Wave));
                Assert.That(rear.Command.FocusVisibleCore, Is.False);
                Assert.That(rear.Command.Destination, Is.Not.EqualTo(rear.Position));
            }
            var arrived = new HashSet<uint>();
            while (game.State.Tick < 160)
            {
                game.StepAiFull();
                var orders = Rows<AtlasTacticalDecision>(game);
                foreach (var order in orders)
                {
                    if (!departing.TryGetValue(order.Actor, out var start)) continue;
                    Assert.That(order.Reason, Is.Not.EqualTo(AtlasTacticalReason.PatrolCore));
                    if (!order.Command.FocusVisibleCore) continue;
                    Assert.That(order.Reason, Is.EqualTo(AtlasTacticalReason.ReinforceFront));
                    Assert.That(order.Choice.Wave, Is.EqualTo(first.Choice.Wave));
                    Assert.That(order.Command.CorePosition, Is.EqualTo(Core));
                    Assert.That(order.Command.Destination, Is.EqualTo(order.Position));
                    Assert.That(math.distance(order.Position, Core), Is.LessThan(math.distance(start.Position, Core)));
                    Assert.That(orders.Any(o => o.Actor == first.Actor && o.Command.FocusVisibleCore &&
                        math.all(o.Command.CorePosition == Core)), Is.True);
                    Assert.That(orders.Count(o => o.Task == AtlasTacticalTask.Hold), Is.GreaterThanOrEqualTo(4));
                    arrived.Add(order.Actor);
                }
                foreach (var shot in Rows<ProjectileEvidence>(game))
                    if (shot.Kind == ProjectileEvent.Launch && shot.Target == 1 && arrived.Contains(shot.Source))
                    {
                        TestContext.WriteLine($"接应的 T1 轻型坦克（111）从 {departing[shot.Source].Position} 出发，" +
                            $"于第 {shot.Tick} 刻向主力正在攻击的核心发射炮弹。");
                        return;
                    }
            }
            Assert.Fail("未看到接应部队驶入射程后与主力共同向指挥核心开火。");
        }

        [Test]
        public void HomeThreatRecallsTheAttackWhileTheEnemyCoreRemainsVisible()
        {
            using var game = Canal();
            game.StepFull();
            game.StepAiFull();
            var lead = Rows<AtlasTacticalDecision>(game).Where(o => o.Command.FocusVisibleCore).ToArray();
            Assert.That(lead.Length, Is.EqualTo(2));
            // 本土有足够的守军就近接战。即便前线射手一人未损，也要先解除集火。
            while (game.State.Tick < 29) game.StepAiFull();
            Station(game, 2, game.Pose(6).Position + new float2(10, 0));
            while (game.State.Tick < 31) game.StepAiFull();
            var orders = Rows<AtlasTacticalDecision>(game);
            Assert.That(Rows<AtlasTacticalObservation>(game).Any(o => !o.History && o.UnitId == 101 &&
                o.Mask.HasFlag(IntelMask.Optical) && math.all(o.Position == Core)), Is.True);
            Assert.That(orders.Any(o => o.Task == AtlasTacticalTask.Defend &&
                o.Reason == AtlasTacticalReason.HomeThreat), Is.True);
            Assert.That(orders.Any(o => o.Command.FocusVisibleCore), Is.False);
            foreach (var gun in lead)
            {
                var recalled = orders.Single(o => o.Actor == gun.Actor);
                Assert.That(recalled.Task, Is.EqualTo(AtlasTacticalTask.Regroup));
                Assert.That(recalled.Reason, Is.EqualTo(AtlasTacticalReason.HomeThreat));
            }
        }
    }
}

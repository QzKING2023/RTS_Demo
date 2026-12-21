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

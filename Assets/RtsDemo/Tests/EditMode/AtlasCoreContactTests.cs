using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasCoreContactTests
    {
        static CombatTestWorld Frontline(float scoutOffset = 30, float tankOffset = 9, SeatSetup? opponent = null,
            System.Func<int, int, MapCell> terrain = null)
        {
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 44, 24, 175, 102, 111, 113),
                opponent ?? CombatTestWorld.Funded(4, 24, 24, 175)
            }, width: 56, height: 48, terrain: terrain, configure: unit =>
            {
                // 让近处的主战坦克独自提供目视，便于在炮弹飞行期间切断视野。
                if (unit.UnitId == 111) unit.Combat.OpticalRange = 10;
                if (unit.UnitId == 113) unit.Combat.OpticalRange = unit.Combat.RadarRange = 0;
            });
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            game.Step(14);
            // 重现原局两车相对于核心的位置。先由仿真更新视野，再让阵营策略作决定。
            Station(game, 4, new float2(98, 98));
            Station(game, 1, new float2(106, 102));
            Station(game, 2, new float2(110, 98 + tankOffset));
            Station(game, 3, new float2(82, 98 + scoutOffset));
            if (game.Units.Length > 5) Station(game, 5, new float2(22, 22));
            game.Step();
            game.Manager.SetComponentData(game.Units[2], new LandOrder
            {
                HasGoal = true, GoalCell = new int2(27, 24),
                HasDestination = true, Destination = new float2(110, 98)
            });
            game.StepAiFull();
            return game;
        }

        static void Station(CombatTestWorld game, int index, float2 point)
        {
            game.Place(game.Units[index], point.x, point.y);
            game.Manager.SetComponentData(game.Units[index], new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(point / game.Map.CellSize),
                HasDestination = true, Destination = point
            });
        }

        static T[] Trace<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        // 沿用先前两车接敌的站位，补上原图其余四席。只有乙队 S7 参与调度。
        static CombatTestWorld CanalTeam(int guns = 2, bool outsideShield = false)
        {
            var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3);
            var roster = new ushort[] { 175, 113 }.Concat(Enumerable.Repeat((ushort)102, 16)).ToArray();
            var game = new CombatTestWorld(map.BuildBlueprint(), new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 15, 73, 175, 166, 106),
                CombatTestWorld.Funded(1, 28, 42, 175),
                CombatTestWorld.Funded(2, 15, 16, 175),
                CombatTestWorld.Funded(4, 108, 16, 175),
                CombatTestWorld.Funded(5, 95, 47, 175),
                CombatTestWorld.Funded(6, 108, 73, roster)
            } });
            game.EnableAi(73, 6);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            game.Step(14);
            Station(game, 0, new float2(62, 294));
            Station(game, 1, new float2(66, 298));
            Station(game, 2, new float2(62, 302));
            // 拦截用例须从盾外发射。盾心在 (66, 298)，半径 12 米，炮口前伸约 1.84 米。
            Station(game, 9, outsideShield ? new float2(50, 294) : new float2(63.3471832f, 302.087769f));
            if (guns >= 2) Station(game, 10, outsideShield ? new float2(50, 296) : new float2(62, 306.9f));
            if (guns >= 4)
            {
                Station(game, 11, new float2(58, 302));
                Station(game, 12, new float2(66, 306));
            }
            for (int i = 9; i < 9 + guns; i++)
                game.Manager.SetComponentData(game.Units[i], new WeaponState { NextFireTick = 20 });
            game.Step();
            game.StepAiFull();
            return game;
        }

        [Test]
        public void CanalPairHoldsAndFiresAtTheVisibleCoreThroughNormalShieldResolution()
        {
            using var game = CanalTeam(outsideShield: true);
            var orders = Trace<AtlasTacticalDecision>(game).Where(d => d.Actor is 10 or 11).ToArray();
            CollectionAssert.AreEquivalent(new uint[] { 10, 11 }, orders.Select(d => d.Actor));
            foreach (var d in orders)
            {
                Assert.That(d.Choice.Observation.UnitId, Is.EqualTo(175));
                Assert.That(d.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
                Assert.That(d.Command.Destination, Is.EqualTo(d.Position));
                Assert.That(d.Command.FocusVisibleCore, Is.True);
                Assert.That(d.Command.CorePosition, Is.EqualTo(new float2(62, 294)));
            }
            Assert.That(game.Manager.GetComponentData<EndgameCoreFocus>(game.Match).BySeat[6], Is.Zero);
            var shots = new System.Collections.Generic.HashSet<uint>();
            var shooters = new System.Collections.Generic.HashSet<uint>();
            uint intercepted = 0, hit = 0;
            // 不固定车位、不停用敌方武器。逐弹确认先发生护盾拦截，再发生核心扣血。
            // 两车按正常射速消耗 2,400 点护盾及其回充，仍在首次命中时停止。
            while (game.State.Tick < 360 && hit == 0)
            {
                game.StepAiFull();
                foreach (var e in Trace<ProjectileEvidence>(game).Where(e => e.Source is 10 or 11))
                {
                    if (e.Kind == ProjectileEvent.Launch && e.Target == Commander)
                    {
                        shots.Add(e.Shot);
                        if (shooters.Add(e.Source))
                            TestContext.WriteLine($"射手 {e.Source} 在第 {e.Tick} 刻首次向核心开火。");
                    }
                    if (!shots.Contains(e.Shot) || e.Damage <= 0) continue;
                    if (e.Kind == ProjectileEvent.Intercepted && e.Target == Generator && intercepted == 0)
                        intercepted = e.Tick;
                    if (e.Kind == ProjectileEvent.Hit && e.Target == Commander) hit = e.Tick;
                }
            }
            TestContext.WriteLine($"两辆 T2 主战坦克（102）向指挥核心发射 {shots.Count} 枚炮弹，首次拦截在第 {intercepted} 刻，首次命中在第 {hit} 刻。");
            Assert.That(shooters, Has.Count.EqualTo(2));
            Assert.That(intercepted, Is.Positive);
            Assert.That(hit, Is.GreaterThanOrEqualTo(intercepted));
        }

        [Test]
        public void CanalSamePositionsCompareContinuingTheSearchWithHoldingToFire()
        {
            // 从同一轮决策起只改变这两辆坦克的命令，两组均不再调度。移动、射击和碰撞继续正常结算。
            static (float Damage, int Interceptions, int Lost) Observe(bool hold)
            {
                using var game = CanalTeam();
                if (!hold)
                    for (int i = 9; i <= 10; i++)
                        game.Manager.SetComponentData(game.Units[i], new LandOrder
                        {
                            HasGoal = true, GoalCell = new int2(15, 16)
                        });
                int interceptions = 0;
                while (game.State.Tick < 180)
                {
                    game.StepEconomy();
                    interceptions += Trace<ProjectileEvidence>(game).Count(e => e.Source is 10 or 11 &&
                        e.Kind == ProjectileEvent.Intercepted && e.Target == Generator && e.Damage > 0);
                }
                float hp = game.Manager.HasComponent<Health>(game.Units[0])
                    ? game.Manager.GetComponentData<Health>(game.Units[0]).Current : 0;
                int lost = game.Units.Skip(9).Take(2).Count(u => !game.Manager.HasComponent<Health>(u));
                return (4400 - hp, interceptions, lost);
            }
            var search = Observe(false);
            var fire = Observe(true);
            TestContext.WriteLine($"第 180 刻按核心受损、护盾拦截次数和两辆 T2 主战坦克（102）的损失数比较。继续查探 {search}，就地集火 {fire}。");
            Assert.That(fire.Interceptions, Is.Positive);
            Assert.That(fire.Damage, Is.GreaterThan(search.Damage));
        }

        [Test]
        public void OneGunnerCanEngageTheVisibleCoreWithoutWaitingForAPartner()
        {
            using var game = CanalTeam(1);
            var shooter = Trace<AtlasTacticalDecision>(game).Single(d => d.Actor == 10);
            Assert.That(shooter.Command.FocusVisibleCore, Is.True);
            Assert.That(shooter.Command.Destination, Is.EqualTo(shooter.Position));
            Assert.That(shooter.Choice.Wave, Is.Zero);
        }

        [Test]
        public void LosingSightEndsPatrolPriorityBeforeTheNextDecision()
        {
            using var game = CanalTeam();
            Assert.That(game.Manager.GetComponentData<WeaponState>(game.Units[9]).TargetId, Is.EqualTo(Commander));
            Station(game, 0, new float2(62, 274));
            game.StepAiFull();
            Assert.That(game.Manager.GetComponentData<TeamIntel>(game.Units[0]).Team1.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(game.Manager.GetComponentData<WeaponState>(game.Units[9]).TargetId, Is.EqualTo(Engineer));
            while (game.State.Tick < 31) game.StepAiFull();
            var orders = Trace<AtlasTacticalDecision>(game);
            Assert.That(orders.Count(d => d.Actor is 10 or 11), Is.EqualTo(2));
            Assert.That(orders.Any(d => d.Command.FocusVisibleCore), Is.False);
        }

        [Test]
        public void PatrolCanBreakTheShieldAndEliminateOneSeatWithoutEndingTheTeamMatch()
        {
            using var game = CanalTeam(4);
            var orders = Trace<AtlasTacticalDecision>(game);
            Assert.That(orders.Count(d => d.Actor is >= 10 and <= 13 && d.Command.FocusVisibleCore), Is.EqualTo(4));
            Assert.That(orders.Select(o => o.Actor), Is.Unique);
            while (game.State.Tick < 360 && game.Manager.HasComponent<Health>(game.Units[0]))
                game.StepAiFull();
            var states = Trace<SeatState>(game);
            Assert.That(states[0].EliminationTick, Is.EqualTo(game.State.Tick).And.Positive);
            Assert.That(game.Manager.HasComponent<Wreckage>(game.Units[0]), Is.True);
            Assert.That(states.Count(s => s.TeamIndex == 0 && s.LiveCores > 0), Is.EqualTo(2));
            Assert.That(game.State.Finished, Is.False);
            Assert.That(game.State.WinningTeam, Is.EqualTo(-1));
            TestContext.WriteLine($"第 {game.State.Tick} 刻甲队 S1 的核心被毁，甲队另外两席仍在作战。");
        }

        // 受控场景按出生顺序分配的实例号。
        const uint Commander = 1, Generator = 2, Engineer = 3;

        [Test]
        public void EachGunnerCanEngageAVisibleCoreFromItsCurrentPosition()
        {
            using var game = Frontline();
            var orders = Trace<AtlasTacticalDecision>(game).Where(d => d.Actor is 2 or 3).ToArray();
            CollectionAssert.AreEquivalent(new uint[] { 2, 3 }, orders.Select(d => d.Actor));
            foreach (var d in orders)
                TestContext.WriteLine($"第 {d.Tick} 刻，成员 {d.Actor} 在 {d.Position}，任务 {d.Task}，" +
                    $"原因 {d.Reason}，据第 {d.Choice.Observation.ObservedTick} 刻的 {d.Choice.Observation.Mask} " +
                    $"观测向 {d.Command.Destination} 行动，是否改写命令 {d.Written}。");
            foreach (var d in orders)
            {
                Assert.That(d.Choice.Observation.UnitId, Is.EqualTo(175));
                Assert.That(d.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
                Assert.That(d.Task, Is.EqualTo(AtlasTacticalTask.Advance));
                Assert.That(d.Command.FocusVisibleCore, Is.True);
                Assert.That(d.Choice.Wave, Is.Zero);
                Assert.That(d.Command.HasDestination, Is.True);
                Assert.That(d.Command.Destination, Is.EqualTo(d.Position));
                Assert.That(Trace<AtlasTacticalOption>(game).Any(o => o.Actor == d.Actor && o.Eligible &&
                    o.Equals(d.Choice)), Is.True);
            }
            var tank = orders.Single(d => d.Actor == 3);
            Assert.That(tank.Written, Is.True);
            Assert.That(tank.Previous.Destination, Is.Not.EqualTo(tank.Command.Destination));
        }

        [Test]
        public void AnOrderToEngageHereExplainsTheDecisionBeforeTheGunActuallyHits()
        {
            using var game = Frontline();
            var assignment = game.Events.Single(e => e.EventKind == AiEventKind.ObjectiveAssigned &&
                e.Objective == AiObjectiveKind.Assault && e.ActorSimId == 3);
            var report = SpectatorFormatters.FormatDoctrineSummary(assignment);
            ProjectileEvidence launch = default;
            for (int i = 0; i < 90; i++)
            {
                game.StepAiFull();
                foreach (var p in Trace<ProjectileEvidence>(game))
                {
                    if (p.Source != assignment.ActorSimId || p.Target != 5) continue;
                    if (p.Kind == ProjectileEvent.Launch && launch.Shot == 0)
                    {
                        launch = p;
                        Assert.That(p.Tick, Is.GreaterThan(assignment.Tick));
                        Assert.That(p.Contact.HasFlag(IntelMask.Optical), Is.True);
                    }
                    if (p.Kind != ProjectileEvent.Hit || p.Shot != launch.Shot) continue;
                    Assert.That(p.Tick, Is.GreaterThan(launch.Tick));
                    Assert.That(p.Damage, Is.Positive);
                    Assert.That(p.Impact, Is.EqualTo(ProjectileImpact.Body));
                    TestContext.WriteLine($"第 {assignment.Tick} 刻的任务记录为 {report}。" +
                        $"T1 轻型坦克（111）于第 {launch.Tick} 刻发射炮弹 {launch.Shot}，" +
                        $"第 {p.Tick} 刻击中核心基地（175），造成 {p.Damage} 点伤害。");
                    Assert.That(report, Does.Contain("Assault"));
                    return;
                }
            }
            Assert.Fail("未能将轻型坦克的就地作战命令、发射和实际命中对应起来。");
        }

        [Test]
        public void LosingAllSignalsStopsLocksEvenInsideRangeButDoesNotRecallAProjectile()
        {
            using var game = Frontline();
            ProjectileEvidence launch = default;
            while (game.State.Tick < 60 && launch.Shot == 0)
            {
                game.StepAiFull();
                launch = Trace<ProjectileEvidence>(game).SingleOrDefault(s => s.Source == 3 &&
                    s.Target == 5 && s.Kind == ProjectileEvent.Launch);
            }
            Assert.That(launch.Shot, Is.Positive);
            // 主战坦克退出目视范围。核心和轻型坦克均留在原处，已发射的炮弹仍能抵达。
            Station(game, 1, new float2(138, 102));
            for (int i = 0; i < 30; i++)
            {
                game.StepAiFull();
                Assert.That(game.Manager.GetComponentData<TeamIntel>(game.Units[4]).Team0.Mask, Is.EqualTo(IntelMask.None));
                Assert.That(game.Manager.GetComponentData<WeaponState>(game.Units[2]).TargetId, Is.Zero);
                var shots = Trace<ProjectileEvidence>(game);
                Assert.That(shots.Any(s => s.Seat == 0 && s.Kind == ProjectileEvent.Launch), Is.False);
                if (i == 0)
                {
                    Assert.That(math.distance(game.Pose(2).Position, game.Pose(4).Position), Is.LessThan(16));
                    Assert.That(Trace<Projectile>(game).Any(p => p.ShotId == launch.Shot), Is.True);
                }
                if (shots.Any(p => p.Shot == launch.Shot && p.Kind == ProjectileEvent.Hit &&
                    p.Target == 5 && p.Damage > 0 && p.Contact == IntelMask.None)) return;
            }
            Assert.Fail("已发射的炮弹没有按原轨迹击中留在原处的核心。");
        }

        [Test]
        public void AHiddenSecondCoreAndAnUnseenMoveCannotChangeTheAvailableActionsOrOrders()
        {
            // 原型中融聚母群可以合法拥有多个母体核心。两局都只让第一只进入本队视野。
            using var baseline = Frontline(opponent: CombatTestWorld.Seat(4, 24, 24, 301, cores: 1, troops: 0));
            using var other = Frontline(opponent: CombatTestWorld.Seat(4, 24, 24, 301, cores: 2, troops: 0));
            Assert.That(Trace<SeatState>(baseline).Single(s => s.SeatIndex == 4).LiveCores, Is.EqualTo(1));
            Assert.That(Trace<SeatState>(other).Single(s => s.SeatIndex == 4).LiveCores, Is.EqualTo(2));
            Assert.That(Trace<AtlasTacticalDecision>(baseline).Count(d => d.Actor is 2 or 3 && d.Command.FocusVisibleCore), Is.EqualTo(2));
            SameOrders();
            foreach (var game in new[] { baseline, other })
            {
                game.Step(13);
                Station(game, 4, game == baseline ? new float2(22, 30) : new float2(42, 30));
                if (game == other)
                {
                    var mother = game.Manager.GetComponentData<MotherMassState>(game.Units[4]);
                    mother.CurrentMass /= 2;
                    game.Manager.SetComponentData(game.Units[4], mother);
                    game.Manager.SetComponentData(game.Units[4], new Health { Current = mother.CurrentMass });
                }
                game.Step();
                game.StepAiFull();
                Assert.That(Trace<AtlasTacticalObservation>(game).Any(o => !o.History), Is.False);
                Assert.That(Trace<AtlasTacticalDecision>(game).Count(d => d.Actor is 2 or 3 && !d.Command.FocusVisibleCore), Is.EqualTo(2));
            }
            Assert.That(other.Events.Any(e => e.TeamIndex == 1 &&
                e.EventKind == AiEventKind.MotherMassDegeneration), Is.True);
            SameOrders();

            void SameOrders()
            {
                CollectionAssert.AreEqual(Trace<AtlasTacticalObservation>(baseline), Trace<AtlasTacticalObservation>(other));
                CollectionAssert.AreEqual(Trace<AtlasTacticalOption>(baseline), Trace<AtlasTacticalOption>(other));
                CollectionAssert.AreEqual(Trace<AtlasTacticalDecision>(baseline), Trace<AtlasTacticalDecision>(other));
                // 全知战报会额外记录暗处母体的退化，本队的命令和战报应相同。
                CollectionAssert.AreEqual(baseline.Events.Where(e => e.TeamIndex == 0),
                    other.Events.Where(e => e.TeamIndex == 0));
            }
        }

        [Test]
        public void DistantGunnersKeepEngagingWhenTheirHomeComesUnderAttack()
        {
            using var game = Frontline(opponent: CombatTestWorld.Funded(4, 24, 24, 175, 111));
            Assert.That(Trace<AtlasTacticalDecision>(game).Count(d => d.Actor is 2 or 3 && d.Command.FocusVisibleCore), Is.EqualTo(2));
            game.Step(13);
            Station(game, 5, game.Pose(0).Position - new float2(8, 0));
            game.Step();
            game.StepAiFull();
            Assert.That(Trace<AtlasTacticalObservation>(game).Any(o => o.UnitId == 175 && !o.History), Is.True);
            var pair = Trace<AtlasTacticalDecision>(game).Where(d => d.Actor is 2 or 3).ToArray();
            Assert.That(pair, Has.Length.EqualTo(2));
            Assert.That(pair.All(d => d.Command.FocusVisibleCore), Is.True);
        }
    }
}

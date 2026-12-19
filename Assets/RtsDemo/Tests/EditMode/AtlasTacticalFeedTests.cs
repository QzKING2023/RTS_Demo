using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Presentation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasTacticalFeedTests
    {
        [Test]
        public void AssignmentExplainsTheMissionAndDatesItsIntelSeparatelyFromTheDecision()
        {
            var assignment = new AiDoctrineEvent
            {
                EventKind = AiEventKind.TacticalAssignment,
                Task = AtlasTacticalTask.Defend, Reason = AtlasTacticalReason.MineThreat,
                ObservedTick = 1380, IntelMask = IntelMask.Radar,
                MatchTimeSeconds = 48, TargetCell = new int2(23, 40),
                ValidFields = AiEventFields.PrivatePlan | AiEventFields.Location
            };
            string report = SpectatorFormatters.FormatDoctrineSummary(assignment);
            Assert.That(report, Does.Contain("00:48").And.Contain("Defend").And.Contain("Mine threatened")
                .And.Contain("Radar 00:46").And.Contain("(23, 40)"));
            Assert.That(new DoctrineEventEntry(assignment).Category, Is.EqualTo(DoctrineEventFilterCategory.Objectives));
        }

        [Test]
        public void OptionalRecordingLeavesTheBattleIntactAndPreservesOnlyConfirmedTeamFigures()
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            CombatTestWorld Patrol()
            {
                var world = new CombatTestWorld(config.BuildMap(), new MatchSetup
                {
                    Seats = new[]
                    {
                        CombatTestWorld.Funded(0, 13, 27, 101, 111, 113),
                        CombatTestWorld.Funded(4, 70, 32, 101, 111)
                    }
                });
                world.EnableAi(config.Seed, 0);
                world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
                world.Place(world.Units[1], 90, 90);
                world.Place(world.Units[2], 110, 96);
                world.Place(world.Units[4], 90, 106);
                world.Manager.SetComponentData(world.Units[4], new Health { Current = 12 });
                for (int i = 3; i < 5; i++)
                {
                    var p = world.Pose(i).Position;
                    world.Manager.SetComponentData(world.Units[i], new LandOrder
                    {
                        HasGoal = true, GoalCell = (int2)math.floor(p / world.Map.CellSize),
                        HasDestination = true, Destination = p
                    });
                }
                return world;
            }

            using var plain = Patrol();
            using var observed = Patrol();
            using var replay = new AtlasEncounterExport("106-team-history");
            var m = observed.Manager;
            var match = observed.Match;
            AtlasEncounterExport.Attach(m, match);
            var collector = new SpectatorTelemetryCollector();
            var snapshot = new SpectatorTelemetrySnapshot();
            uint shot = 0, impact = 0;
            for (int tick = 0; tick <= 60; tick++)
            {
                if (tick == 2)
                {
                    // Identical scout loss after launch, before impact.
                    observed.Kill(2);
                    plain.Kill(2);
                }
                if (tick > 0)
                {
                    plain.StepAiFull();
                    observed.StepAiFull();
                }
                replay.Sample(m, match);
                collector.Sample(m, match, config, snapshot, 0);
                Assert.That(TickDigest.FirstDifference(new[] { TickDigest.Capture(plain.Manager, plain.Match) },
                    new[] { TickDigest.Capture(m, match) }), Is.Null, $"Tick {tick}");
                foreach (var e in m.GetBuffer<ProjectileEvidence>(match, true))
                {
                    if (e.Seat != 0) continue;
                    if (e.Kind == ProjectileEvent.Launch)
                    {
                        Assert.That((e.Tick, e.Contact), Is.EqualTo((1u, IntelMask.Radar)));
                        shot = e.Shot;
                        TestContext.WriteLine($"第 {e.Tick} 刻，单位 {e.Source} 向 {e.Position} 的雷达信号发射炮弹 {shot}");
                    }
                    if (e.Kind != ProjectileEvent.Hit) continue;
                    Assert.That(e.Shot, Is.EqualTo(shot));
                    Assert.That(e.Contact, Is.EqualTo(IntelMask.None));
                    Assert.That(e.Destroyed, Is.True);
                    impact = e.Tick;
                    TestContext.WriteLine($"第 {e.Tick} 刻，炮弹 {shot} 在 {e.Position} 击毁已失联的单位 {e.Target}，实际伤害 {e.Damage}");
                }
                var visible = snapshot.Seats[0].Ledger.ObservedByTeam();
                Assert.That((visible.TotalDamageDealt, visible.Killed), Is.EqualTo((0d, 0)));
            }
            Assert.That(shot, Is.Positive);
            Assert.That(impact, Is.GreaterThan(2));
            var archive = TelemetryTimeSeriesBuffer.FromJson(collector.TimeSeries.ToJson());
            Assert.That(archive.Count, Is.EqualTo(3));
            var sample = archive.GetSeatSample(1, 0);
            Assert.That((sample.CumulativeDamageDealt, sample.CumulativeMassKilled), Is.EqualTo((12d, 35d)));
            Assert.That((sample.ConfirmedDamageDealt, sample.ConfirmedMassKilled, sample.CumulativeMassLost),
                Is.EqualTo((0d, 0d, 35d)));
            TestContext.WriteLine("开启战术记录与观战采样前后，连续 60 刻的仿真一致。第 1 秒的曲线保留己方损失 35 物质，未确认暗处战果。");
            collector.ResetMatchTelemetry();
        }

        [Test]
        public void AReportSeparatesWhereTheOrderLeadsFromTheObservationAndMineItProtects()
        {
            var order = new AiDoctrineEvent
            {
                EventKind = AiEventKind.TacticalAssignment, ActorSimId = 3,
                Task = AtlasTacticalTask.Defend, Reason = AtlasTacticalReason.MineThreat,
                ObservedTick = 1395, IntelMask = IntelMask.Radar, HistoricalIntel = true,
                IntelPosition = new float2(90.5f, 106), HasMine = true, Mine = new int2(20, 37),
                Wave = 3, Route = 2, MatchTimeSeconds = 48, TargetCell = new int2(23, 40),
                ValidFields = AiEventFields.PrivatePlan | AiEventFields.Location | AiEventFields.Actor
            };
            string report = SpectatorFormatters.FormatDoctrineSummary(order);
            Assert.That(report, Does.Contain("Unit 3").And.Contain("Goal (23, 40)").And.Contain("Mine (20, 37)")
                .And.Contain("Route 2").And.Contain("Wave 3").And.Contain("Last Radar 00:46.50")
                .And.Contain("X 90.5 Z 106"));
            order.HasMine = false;
            order.HistoricalIntel = false;
            order.IntelMask = IntelMask.None;
            order.Wave = order.Route = 0;
            Assert.That(SpectatorFormatters.FormatDoctrineSummary(order),
                Does.Not.Contain("(20, 37)").And.Not.Contain("Radar").And.Not.Contain("90.5")
                .And.Not.Contain("Route").And.Not.Contain("Wave"));
        }

        [TestCase((ushort)111, (ushort)111, true)]
        [TestCase((ushort)116, (ushort)105, false)]
        public void OpticalArrivalPreservesTheOriginalLifetimeForArcsAndStraightShots(
            ushort shooter, ushort defender, bool arc)
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            using var game = new CombatTestWorld(config.BuildMap(), new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, 13, 27, 101, shooter),
                    CombatTestWorld.Funded(4, 70, 32, 101, defender)
                }
            });
            var m = game.Manager;
            game.EnableAi(config.Seed, 0);
            m.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
            game.Place(game.Units[1], 90, 90);
            game.Place(game.Units[3], 90, 98);
            foreach (int i in new[] { 2, 3 })
            {
                var position = game.Pose(i).Position;
                m.SetComponentData(game.Units[i], new LandOrder
                {
                    HasGoal = true, GoalCell = (int2)math.floor(position / game.Map.CellSize),
                    HasDestination = true, Destination = position
                });
            }
            game.StepAiFull();
            var shot = m.GetBuffer<Projectile>(game.Match).AsNativeArray().ToArray().Single(s => s.SourceSeat == 0);
            Assert.That(shot.AnonymousAim, Is.False);
            Assert.That(shot.Gravity > 0, Is.EqualTo(arc));
            var unit = m.GetComponentData<UnitIdentity>(game.Units[1]);
            var weapon = game.Catalog.GetByIndex(unit.CatalogIndex).Weapon;
            var target = game.Pose(3).Center;
            Assert.That(Ballistics.Solve(target - shot.Origin, weapon, out var velocity, out float expected), Is.True);
            float lifetime = arc ? expected + 1f : expected + 1f / MatchState.TickRate;
            Assert.That(math.asuint(shot.Lifetime), Is.EqualTo(math.asuint(lifetime)));
            Assert.That(shot.Velocity, Is.EqualTo(velocity));
            Assert.That(shot.AimDuration, Is.EqualTo(expected).Within(.000001f));
            Assert.That(math.distance(Ballistics.Position(shot.Origin, shot.Velocity, shot.Gravity, shot.AimDuration), target),
                Is.LessThan(.00001f));
            TestContext.WriteLine($"{(arc ? "抛射" : "直射")}弹体到达瞄准点用时 {shot.AimDuration:R} 秒，原型寿命 {shot.Lifetime:R} 秒，浮点位完全一致");
        }
    }
}

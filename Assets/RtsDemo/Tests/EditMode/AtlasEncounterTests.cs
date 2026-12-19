using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasEncounterTests
    {
        static SeatSetup[] EncounterSeats() => new[]
        {
            CombatTestWorld.Funded(0, 4, 6, 101, 106, 111, 113),
            CombatTestWorld.Funded(1, 4, 12, 101, 111),
            CombatTestWorld.Funded(4, 36, 6, 101, 111, 111),
            CombatTestWorld.Funded(5, 36, 12, 101, 108)
        };

        static CombatTestWorld Encounter(AtlasOpeningVersion version = AtlasOpeningVersion.Encounters)
        {
            var game = new CombatTestWorld(EncounterSeats(), 42, 18);
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = version });
            return game;
        }

        static void Observe(CombatTestWorld game, int target, IntelMask mask, float x, float y)
        {
            game.Manager.SetComponentData(game.Units[target], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = mask, Position = new float2(x, y) }
            });
        }

        [Test]
        public void DefendBeforeScoutingAndOnlyDispatchOwnMobileCombatUnitsOnce()
        {
            using var game = Encounter();
            Observe(game, 7, IntelMask.Optical, 26, 26);
            Observe(game, 8, IntelMask.Radar, 66, 26);
            game.Ai.Update();
            var tasks = game.Events.Where(e => e.EventKind == AiEventKind.TacticalAssignment).ToArray();
            Assert.That(tasks.Length, Is.EqualTo(2));
            Assert.That(tasks[0].Objective, Is.EqualTo(AiObjectiveKind.Defend));
            Assert.That(tasks[0].TargetCell, Is.EqualTo(new int2(6, 6)));
            Assert.That(tasks[1].Objective, Is.EqualTo(AiObjectiveKind.Scout));
            CollectionAssert.AreEquivalent(new uint[] { 3, 4 }, tasks.Select(x => x.ActorSimId));
            foreach (var task in tasks)
            {
                Assert.That(task.ValidFields.HasFlag(AiEventFields.PrivatePlan), Is.True);
                var command = game.Manager.GetComponentData<LandOrder>(game.Find(task.ActorSimId));
                Assert.That(command.HasGoal, Is.True);
                Assert.That(command.GoalCell, Is.EqualTo(task.TargetCell));
            }
        }

        static T[] Trace<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        [Test]
        public void TraceMatchesIssuedAndRetainedOrdersWithoutRepeatingPermanentEvents()
        {
            using var game = Encounter();
            AtlasTacticalTrace.Attach(game.Manager, game.Match);
            Observe(game, 7, IntelMask.Optical, 26, 26);
            Observe(game, 8, IntelMask.Radar, 66, 26);
            for (int turn = 0; turn < 2; turn++)
            {
                game.Ai.Update();
                var observed = Trace<AtlasTacticalObservation>(game);
                Assert.That(observed.Length, Is.EqualTo(2));
                Assert.That(observed[0].UnitId, Is.EqualTo(111));
                Assert.That(observed[1].UnitId, Is.Zero);
                var options = Trace<AtlasTacticalOption>(game);
                Assert.That(options.Length, Is.GreaterThan(2));
                CollectionAssert.AreEqual(Enumerable.Range(0, options.Length), options.Select(x => x.Ordinal));
                var assignments = Trace<AtlasTacticalDecision>(game);
                Assert.That(assignments.Length, Is.EqualTo(2));
                Assert.That(assignments[0].Task, Is.EqualTo(AtlasTacticalTask.Defend));
                Assert.That(assignments[0].Reason, Is.EqualTo(AtlasTacticalReason.HomeThreat));
                foreach (var row in assignments)
                {
                    Assert.That(row.Choice, Is.EqualTo(options[row.Choice.Ordinal]));
                    Assert.That(row.Choice.Eligible, Is.True);
                    var note = game.Events.Single(e => e.EventKind == AiEventKind.TacticalAssignment && e.ActorSimId == row.Actor);
                    var report = row.Choice.Observation;
                    Assert.That((note.IntelMask, note.ObservedTick, note.IntelPosition, note.HistoricalIntel),
                        Is.EqualTo((report.Mask, report.ObservedTick, report.Position, report.History)));
                    Assert.That((note.HasMine, note.Mine, note.Route, note.Wave),
                        Is.EqualTo((row.Choice.HasMine, row.Choice.Mine, row.Choice.Route, row.Choice.Wave)));
                    Assert.That(row.Command, Is.EqualTo(game.Manager.GetComponentData<LandOrder>(game.Find(row.Actor))));
                    Assert.That(row.Written, Is.EqualTo(turn == 0));
                    Assert.That(row.Previous.HasGoal, Is.EqualTo(turn != 0));
                    if (turn != 0) Assert.That(row.Command, Is.EqualTo(row.Previous));
                }
                Assert.That(game.Events.Count(e => e.EventKind == AiEventKind.TacticalAssignment), Is.EqualTo(2));
            }
            game.Step();
            game.Ai.Update();
            Assert.That(Trace<AtlasTacticalDecision>(game), Is.Empty);
            Assert.That(Trace<AtlasTacticalOption>(game), Is.Empty);
            Assert.That(Trace<AtlasTacticalObservation>(game), Is.Empty);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void LossBetweenDecisionsStopsNewLocksAndLeavesOnlyTheLastObservedPoint(bool reacquire)
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 5, 101, 111, 113),
                CombatTestWorld.Funded(4, 38, 5, 101, 102)
            }, 42, 12);
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(game.Manager, game.Match);
            game.Place(game.Units[1], 76, 22);
            game.Place(game.Units[2], 76, 40);
            var tank = game.Units[1];
            var enemy = game.Units[4];
            game.Manager.SetComponentData(enemy, new WeaponState { NextFireTick = uint.MaxValue });

            // Only the scripted opponent is moved. The tank can fire at range 16,
            // its optics reach 10 and the scout's radar reaches 26.
            void TargetAt(float x, float y = 22)
            {
                game.Place(enemy, x, y);
                game.Manager.SetComponentData(enemy, new LandOrder
                {
                    HasGoal = true, GoalCell = (int2)math.floor(new float2(x, y) / 4), HasDestination = true,
                    Destination = new float2(x, y)
                });
            }
            void Through(uint tick)
            {
                while (game.State.Tick < tick)
                {
                    game.Step();
                    game.Ai.Update();
                }
            }
            TargetAt(84);
            Through(15);
            var visual = Trace<AtlasTacticalObservation>(game).Single();
            Assert.That(visual.Mask.HasFlag(IntelMask.Optical), Is.True);
            Assert.That(visual.UnitId, Is.EqualTo(102));
            Assert.That(visual.Health, Is.Positive);
            TargetAt(89.5f);
            Through(30);
            var signal = Trace<AtlasTacticalObservation>(game).Single(x => !x.History);
            Assert.That(signal.Mask, Is.EqualTo(IntelMask.Radar));
            Assert.That((signal.UnitId, signal.Health, signal.Elevation), Is.EqualTo(((ushort)0, 0f, 0f)));
            Assert.That(game.Manager.GetComponentData<WeaponState>(tank).TargetId, Is.EqualTo(5u));
            var shot = Trace<Projectile>(game).Single(x => x.SourceId == 2 && x.LaunchTick > 15);
            // Cross the radar boundary perpendicular to the tank's route. The
            // distance remains inside weapon range even if the tank held back.
            var position = game.Pose(1).Position;
            TargetAt(position.x, position.y - 14);
            Through(31);
            Assert.That(math.distance(game.Pose(1).Position, game.Pose(4).Position), Is.LessThan(16));
            Assert.That(game.Manager.GetComponentData<TeamIntel>(enemy).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(game.Manager.GetComponentData<WeaponState>(tank).TargetId, Is.Zero);
            Assert.That(Trace<Projectile>(game).Any(x => x.ShotId == shot.ShotId), Is.True);
            if (reacquire) TargetAt(90);
            else TargetAt(126);
            Through(45);
            var observed = Trace<AtlasTacticalObservation>(game);
            var last = observed.Single(x => x.History);
            Assert.That(last.ObservedTick, Is.EqualTo(30u));
            Assert.That(last.Position, Is.EqualTo(new float2(89.5f, 22)));
            Assert.That(last.Velocity, Is.EqualTo(float2.zero));
            Assert.That((last.UnitId, last.Health, last.Elevation), Is.EqualTo(((ushort)0, 0f, 0f)));
            var scout = Trace<AtlasTacticalDecision>(game).Single(x => x.Actor == 3);
            if (reacquire)
            {
                var current = observed.Single(x => !x.History);
                Assert.That(current.Mask, Is.EqualTo(IntelMask.Radar));
                Assert.That((current.UnitId, current.Health, current.Elevation), Is.EqualTo(((ushort)0, 0f, 0f)));
                Assert.That(current.Position, Is.EqualTo(new float2(90, 22)));
                Assert.That(scout.Choice.Observation, Is.EqualTo(current));
            }
            else
            {
                Assert.That(observed.Length, Is.EqualTo(1));
                Assert.That(scout.Reason, Is.EqualTo(AtlasTacticalReason.LastSeen));
                Assert.That(scout.Choice.Observation, Is.EqualTo(last));
                Assert.That(scout.Goal, Is.EqualTo(new int2(22, 5)));
                var report = game.Events.Last(e => e.EventKind == AiEventKind.TacticalAssignment &&
                    e.Reason == AtlasTacticalReason.LastSeen);
                Assert.That(report.TargetCell, Is.EqualTo(scout.Goal));
                var feed = new SpectatorAnalyticsState();
                feed.AppendEvent(report);
                Assert.That(feed.TryGetFocusTarget(report.Sequence, out var focus), Is.True);
                Assert.That(focus, Is.EqualTo(new UnityEngine.Vector2(89.5f, 22)),
                    "镜头应定位到最后一次探测的旧坐标，保留侦察车另行选择的可达地格。");
                Assert.That(game.Manager.GetComponentData<WeaponState>(tank).TargetId, Is.Zero);
                Assert.That(Trace<Projectile>(game).Any(x => x.SourceId == 2 && x.LaunchTick > 30), Is.False);
            }
        }

        public enum HiddenFact
        {
            Position, Survival, TypeBehindSignal, HealthBehindSignal, HeightBehindSignal, PrivateOrder,
            UnseenDamage, DifferentEmitter
        }

        [Test]
        public void SamePublicHistoryAndNewSignalProduceIdenticalCandidatesTasksAndOrders([Values] HiddenFact fact)
        {
            using var baseline = Encounter();
            using var alternate = Encounter();
            foreach (var game in new[] { baseline, alternate })
            {
                AtlasTacticalTrace.Attach(game.Manager, game.Match);
                Observe(game, 7, IntelMask.Optical, 26, 26);
                Observe(game, 8, IntelMask.Radar, 42, 26);
                game.Ai.Update();
                game.Step();
                game.Ai.Update(); // Both contacts have disappeared.
                game.Step(14);
                // The next public sample is identical. Only the simulation's hidden state varies.
                bool change = game == alternate;
                int emitter = change && fact == HiddenFact.DifferentEmitter ? 6 : 8;
                Observe(game, emitter, IntelMask.Radar, 42, 26);
                game.Orders.Add(new WorkOrder
                {
                    SeatIndex = 5, ProducerId = 11, Id = 100, Kind = WorkKind.Production,
                    UnitId = change && fact == HiddenFact.PrivateOrder ? (ushort)113 : (ushort)111,
                    Position = new float2(138, 50)
                });
                StreamingEconomyTests.Assign(game, 10, 100);
                if (change)
                {
                    var unit = game.Units[8];
                    switch (fact)
                    {
                        case HiddenFact.Position:
                            game.Place(game.Units[7], 123, 55);
                            break;
                        case HiddenFact.Survival:
                            game.Kill(7);
                            break;
                        case HiddenFact.TypeBehindSignal:
                            Assert.That(game.Catalog.TryGetById(112, out var replacement), Is.True);
                            game.Manager.SetComponentData(unit, replacement.Identity);
                            break;
                        case HiddenFact.HealthBehindSignal:
                            game.Manager.SetComponentData(unit, new Health { Current = 5 });
                            break;
                        case HiddenFact.HeightBehindSignal:
                            var pose = game.Pose(8);
                            pose.Elevation += 9;
                            game.Manager.SetComponentData(unit, pose);
                            break;
                        case HiddenFact.UnseenDamage:
                            game.Manager.GetBuffer<SeatLedger>(game.Match).ElementAt(0).TotalDamageDealt += 70;
                            break;
                    }
                }
                game.Ai.Update();
            }
            var current = Trace<AtlasTacticalObservation>(baseline).Single(x => !x.History);
            Assert.That(current.Mask, Is.EqualTo(IntelMask.Radar));
            Assert.That(current.UnitId, Is.Zero);
            Assert.That(Trace<AtlasTacticalDecision>(baseline).Length, Is.EqualTo(2));
            Assert.That(Trace<AtlasTacticalOption>(baseline).Length, Is.GreaterThanOrEqualTo(2));
            CollectionAssert.AreEqual(Trace<AtlasTacticalObservation>(baseline), Trace<AtlasTacticalObservation>(alternate));
            CollectionAssert.AreEqual(Trace<AtlasTacticalOption>(baseline), Trace<AtlasTacticalOption>(alternate));
            CollectionAssert.AreEqual(Trace<AtlasTacticalDecision>(baseline), Trace<AtlasTacticalDecision>(alternate));
            CollectionAssert.AreEqual(baseline.Events, alternate.Events);
            for (int i = 0; i < 4; i++)
                Assert.That(alternate.Manager.GetComponentData<LandOrder>(alternate.Units[i]),
                    Is.EqualTo(baseline.Manager.GetComponentData<LandOrder>(baseline.Units[i])));
        }

        [Test]
        public void MovingTheVisibleThreatChangesTheDefenseOrder()
        {
            var east = Defend(26);
            var west = Defend(10);
            Assert.That(east.GoalCell.x, Is.GreaterThan(4));
            Assert.That(west.GoalCell.x, Is.LessThan(4));

            static LandOrder Defend(float x)
            {
                using var game = Encounter();
                AtlasTacticalTrace.Attach(game.Manager, game.Match);
                Observe(game, 7, IntelMask.Optical, x, 26);
                game.Ai.Update();
                var response = Trace<AtlasTacticalDecision>(game).Single(x => x.Task == AtlasTacticalTask.Defend);
                Assert.That(response.Choice.Observation.Position, Is.EqualTo(new float2(x, 26)));
                return game.Manager.GetComponentData<LandOrder>(game.Find(response.Actor));
            }
        }

        [Test]
        public void RestartInSameWorldForgetsPreviousEnemyLocationsAndAssignments()
        {
            using var game = Encounter();
            var manager = game.Manager;
            AtlasTacticalTrace.Attach(manager, game.Match);
            Observe(game, 8, IntelMask.Radar, 43.5f, 29);
            game.Ai.Update();
            for (int i = 0; i < 15; i++) { game.Step(); game.Ai.Update(); }
            Assert.That(Trace<AtlasTacticalObservation>(game).Any(x => x.History), Is.True);

            foreach (var unit in game.Units) manager.DestroyEntity(unit);
            manager.DestroyEntity(game.Match);
            var restarted = MatchSpawner.Start(manager, new MatchSetup { Seats = EncounterSeats() });
            StrategicAi.Attach(manager, restarted, 42, new byte[] { 0 });
            manager.AddComponentData(restarted, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(manager, restarted);
            game.Ai.Update();

            using var clean = Encounter();
            AtlasTacticalTrace.Attach(clean.Manager, clean.Match);
            clean.Ai.Update();
            Assert.That(manager.GetBuffer<AtlasTacticalObservation>(restarted).Length, Is.Zero);
            CollectionAssert.AreEqual(Trace<AtlasTacticalDecision>(clean),
                manager.GetBuffer<AtlasTacticalDecision>(restarted).AsNativeArray().ToArray());
            CollectionAssert.AreEqual(clean.Events, manager.GetBuffer<AiDoctrineEvent>(restarted).AsNativeArray().ToArray());
        }

        [TestCase(AtlasOpeningVersion.LegacyC0)]
        [TestCase(AtlasOpeningVersion.SearchOnly)]
        [TestCase(AtlasOpeningVersion.BudgetOnly)]
        [TestCase(AtlasOpeningVersion.Spectator)]
        [TestCase(AtlasOpeningVersion.Reinforcements)]
        public void EarlierVersionsKeepTheirOwnDispatch(AtlasOpeningVersion version)
        {
            using var game = Encounter(version);
            AtlasTacticalTrace.Attach(game.Manager, game.Match);
            Observe(game, 7, IntelMask.Optical, 26, 26);
            game.Ai.Update();
            Assert.That(game.Events.Any(x => x.EventKind == AiEventKind.ObjectiveAssigned && x.ActorSimId == 3), Is.True);
            Assert.That(game.Events.Any(x => x.EventKind == AiEventKind.TacticalAssignment), Is.False);
            Assert.That(Trace<AtlasTacticalObservation>(game), Is.Empty);
            Assert.That(Trace<AtlasTacticalOption>(game), Is.Empty);
            Assert.That(Trace<AtlasTacticalDecision>(game), Is.Empty);
        }

        [Test]
        public void EnabledTacticalTraceReplaysAgainstUninstrumentedFixedBatch()
        {
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.CanisFjord);
            using var game = new SpectatorEntryFixture(config);
            AtlasTacticalTrace.Attach(game.Manager, game.Match);
            var expected = new List<TickDigest>();
            var dispatched = new HashSet<byte>();
            while (game.State.Tick < 2100 && !game.State.Finished)
            {
                game.Step();
                expected.Add(TickDigest.Capture(game.Manager, game.Match));
                foreach (var row in game.Manager.GetBuffer<AtlasTacticalDecision>(game.Match, true))
                    dispatched.Add(row.Seat);
            }
            CollectionAssert.AreEquivalent(new byte[] { 0, 4 }, dispatched);

            var actual = new List<TickDigest>();
            var path = Path.Combine(Path.GetTempPath(), System.Guid.NewGuid() + ".json");
            try
            {
                using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 1,
                    BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed), path);
                runner.TickCompleted += (manager, match) => actual.Add(TickDigest.Capture(manager, match));
                runner.Advance(expected.Count);
                Assert.That(runner.Error, Is.Null);
                Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test]
        public void OrdinaryMatchesUseEncountersWithoutChangingDedicatedScenarios()
        {
            var launch = MatchLaunchConfig.CreateDefault(1, MapPreset.CanisFjord);
            Assert.That(launch.AtlasOpening, Is.EqualTo(AtlasOpeningVersion.Encounters));
            Assert.That(launch.Validate(out var error), Is.True, error);
            Assert.That(launch.Clone().AtlasOpening, Is.EqualTo(launch.AtlasOpening));
            Assert.That(MatchLaunchConfig.CreateScale4v4().AtlasOpening, Is.EqualTo(AtlasOpeningVersion.Spectator));
        }
    }
}

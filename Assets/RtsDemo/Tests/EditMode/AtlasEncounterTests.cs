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
        static CombatTestWorld Encounter(AtlasOpeningVersion version = AtlasOpeningVersion.Encounters)
        {
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 6, 101, 106, 111, 113),
                CombatTestWorld.Funded(1, 4, 12, 101, 111),
                CombatTestWorld.Funded(4, 36, 6, 101, 111, 111),
                CombatTestWorld.Funded(5, 36, 12, 101, 108)
            }, 42, 18);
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
            game.Place(game.Units[2], 64, 22);
            var tank = game.Units[1];
            var enemy = game.Units[4];
            game.Manager.SetComponentData(enemy, new WeaponState { NextFireTick = uint.MaxValue });

            // Only the scripted opponent is moved. The tank can fire at range 16,
            // its optics reach 10 and the scout's radar reaches 26.
            void TargetAt(float x)
            {
                game.Place(enemy, x, 22);
                game.Manager.SetComponentData(enemy, new LandOrder
                {
                    HasGoal = true, GoalCell = new int2((int)(x / 4), 5), HasDestination = true,
                    Destination = new float2(x, 22)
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
            TargetAt(93);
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
                Assert.That(game.Manager.GetComponentData<WeaponState>(tank).TargetId, Is.Zero);
                Assert.That(Trace<Projectile>(game).Any(x => x.SourceId == 2 && x.LaunchTick > 30), Is.False);
            }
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

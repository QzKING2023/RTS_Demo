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

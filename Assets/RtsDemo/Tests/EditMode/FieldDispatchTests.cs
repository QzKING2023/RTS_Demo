using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class FieldDispatchTests
    {
        // No production. Exercise the real AI, movement, team intel and combat with existing forces.
        static SeatSetup Force(byte seat, int x, int z, params ushort[] ids)
        {
            var setup = CombatTestWorld.Seat(seat, x, z, ids[0], troops: 0);
            setup.Loadout = ids.Select(id => new StartingUnit { UnitId = id, Count = 1 }).ToArray();
            return setup;
        }

        static void Advance(CombatTestWorld world, int ticks)
        {
            for (int i = 0; i < ticks && !world.State.Finished; i++) world.StepAiFull();
        }

        [Test]
        public void MainForceContestsNewlySeenDepositWhileScoutKeepsExploring()
        {
            var deposit = new int2(10, 12);
            using var world = new CombatTestWorld(new[]
            {
                Force(0, 2, 3, 101, 113, 112, 109), Force(4, 35, 15, 201)
            }, width: 40, height: 18, deposits: new[] { deposit });
            world.Place(world.Units[2], 14, 18); // Clear approach without an initial friendly detour.
            world.EnableAi(42, 0);
            var start = world.Pose(1).Position;
            Advance(world, 45);
            Assert.That(world.Pose(1).Position.x, Is.GreaterThan(start.x));
            Assert.That(world.Events.Any(e => e.Objective == AiObjectiveKind.Contest), Is.False);

            world.Place(world.Units[3], 42, 46); // Bring the deposit into team vision.
            Advance(world, 390);
            Assert.That(world.Pose(1).Position.x, Is.GreaterThan(54));
            Assert.That(math.distance(world.Pose(2).Position, new float2(42, 50)), Is.LessThan(7));
            Assert.That(world.Events.Count(e => e.ActorSimId == 3 && e.Objective == AiObjectiveKind.Contest), Is.EqualTo(1));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void InterceptorAnswersLocalThreatThenRejoinsAdvanceOnObservedCore(bool incursion)
        {
            using var world = new CombatTestWorld(new[]
            {
                Force(0, 2, 3, 101, 105, 111, 109), Force(4, 35, 3, 301, 305)
            }, width: 40, configure: unit =>
            {
                if (unit.UnitId is 301 or 305) unit.Combat.MoveSpeed = 0;
                if (unit.UnitId == 301) unit.Weapon = default;
            });
            world.Place(world.Units[1], 30, 14);
            world.Place(world.Units[2], 22, 14);
            world.Place(world.Units[3], 134, 14);
            if (incursion) world.Place(world.Units[5], 10, 22);
            world.EnableAi(42, 0);
            var initial = world.Manager.GetComponentData<Health>(world.Units[5]).Current;
            Advance(world, 90);
            Assert.That(world.Pose(2).Position.x, Is.GreaterThan(30)); // Ground force keeps advancing.
            Assert.That(world.Events.Any(e => e.ActorSimId == 2 && e.Objective == AiObjectiveKind.Defend), Is.EqualTo(incursion));
            if (!incursion)
            {
                Assert.That(world.Pose(1).Position.x, Is.GreaterThan(46));
                return;
            }
            Assert.That(world.Pose(1).Position.x, Is.LessThan(20));
            Assert.That(world.Manager.GetComponentData<Health>(world.Units[5]).Current, Is.LessThan(initial));
            world.Kill(5);
            Advance(world, 150);
            Assert.That(world.Pose(1).Position.x, Is.GreaterThan(36));
        }
    }
}

using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasGreedyMineTests
    {
        static CombatTestWorld Opening(bool occupied = false, bool cliff = false)
        {
            var seat = CombatTestWorld.Funded(0, 5, 8, 175, 106, 106, 108, 109, 109, 109);
            var enemy = occupied ? CombatTestWorld.Funded(4, 50, 8, 175, 107) : CombatTestWorld.Funded(4, 50, 8);
            var world = new CombatTestWorld(new[] { seat, enemy }, 56, 22,
                terrain: (x, y) => new MapCell(cliff && x == 29 && y < 16 ? ElevationTier.Plateau : ElevationTier.Plains),
                deposits: new[] { new int2(14, 8), new int2(32, 8), new int2(26, 18) },
                configure: unit =>
                {
                    unit.Combat.OpticalRange = 6;
                    unit.Combat.RadarRange = 0;
                });
            world.Place(world.Units[1], 106, 34);
            world.Place(world.Units[2], 114, 46);
            world.EnableAi(42, 0);
            world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            return world;
        }

        [Test]
        public void SiteRefusalRedirectsWorkerWithoutPayingOrRetryingThatMine()
        {
            using var w = Opening(true);
            w.Place(w.Units[1], 122, 34);
            w.StepAiFull();
            var blocked = w.Orders.AsNativeArray().ToArray().Single(o => o.UnitId == 107);
            Assert.That(blocked.ExitBlocked, Is.True);
            Assert.That(blocked.HasInvestment, Is.False);
            w.StepFull(14);
            w.Ai.Update();
            Assert.That(w.Orders.AsNativeArray().ToArray().Single(o => o.Id == blocked.Id).Status,
                Is.EqualTo(WorkStatus.Canceled));
            Assert.That(Goal(w, 1).y, Is.GreaterThan(8));
        }

        [Test]
        public void ShorterWalkWinsOverCloserDepositBehindCliff()
        {
            using var w = Opening(cliff: true);
            w.Ai.Update();
            Assert.That(Goal(w, 1), Is.EqualTo(new int2(26, 16)));
        }

        static int2 Goal(CombatTestWorld w, int index) => w.Manager.GetComponentData<LandOrder>(w.Units[index]).GoalCell;

        [Test]
        public void LostWorkerTemporarilyDivertsItsReplacement()
        {
            using var w = Opening();
            w.Ai.Update();
            w.Kill(1);
            w.StepFull(15);
            w.Place(w.Units[2], 118, 34);
            w.Ai.Update();
            Assert.That(Goal(w, 2).y, Is.GreaterThan(8));
            w.StepFull(5 * MatchState.TickRate);
            w.Place(w.Units[2], 118, 34);
            w.Ai.Update();
            Assert.That(Goal(w, 2), Is.EqualTo(new int2(30, 8)));
        }

        [Test]
        public void WorkersChooseDistinctNearbyMinesRegardlessOfHiddenOccupant()
        {
            using var clear = Opening();
            using var occupied = Opening(true);
            clear.Ai.Update();
            occupied.Ai.Update();
            Assert.That(Goal(clear, 1), Is.EqualTo(new int2(30, 8)));
            Assert.That(Goal(clear, 2).y, Is.GreaterThanOrEqualTo(16));
            CollectionAssert.AreEqual(clear.Events, occupied.Events);
        }
    }
}

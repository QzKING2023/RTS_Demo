using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasFrontSearchTests
    {
        static readonly int2 Start = new(40, 10), Mine = new(32, 10), Sight = new(25, 15);

        static CombatTestWorld Opening(int enemyX = 50)
        {
            var flat = CombatTestWorld.Blueprint(56, 22, null, new[] { new int2(18, 10), Mine });
            var map = new MapBlueprint(flat.Size, flat.CellSize, flat.Elevations, flat.Symmetry,
                flat.Cells.ToArray(), flat.MassDeposits.ToArray(), new[] { new SpawnRegion { Min = Start, Max = Start } });
            var w = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 5, 10, 175, 111),
                CombatTestWorld.Funded(4, enemyX, 10, 175)
            } }, unit =>
            {
                unit.Combat.OpticalRange = 8;
                unit.Combat.RadarRange = 0;
            });
            w.Place(w.Units[1], 42, 42);
            w.EnableAi(42, 0);
            w.Manager.AddComponentData(w.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            return w;
        }

        static int2 Decide(CombatTestWorld w, IntelMask mask = IntelMask.None, int2 cell = default)
        {
            w.Manager.SetComponentData(w.Units[2], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = mask, Position = ((float2)cell + .5f) * 4 }
            });
            w.Ai.Update();
            var order = w.Manager.GetComponentData<LandOrder>(w.Units[1]);
            Assert.That(order.HasGoal, Is.True);
            return order.GoalCell;
        }

        [Test]
        public void LostRadarDoesNotRevealHiddenCoreOrChangeSearch()
        {
            foreach (int enemyX in new[] { 46, 50 })
            {
                using var w = Opening(enemyX);
                Decide(w, IntelMask.Radar, Sight);
                w.Step(15);
                Assert.That(Decide(w), Is.EqualTo(Start));
            }
        }

        [Test]
        public void RadarCannotMoveLastOpticalCorePosition()
        {
            using var w = Opening();
            Decide(w, IntelMask.Optical, Sight);
            w.Step(15);
            Assert.That(Decide(w, IntelMask.Radar, new int2(27, 15)), Is.EqualTo(Sight));
            w.Step(15);
            Assert.That(Decide(w), Is.EqualTo(Sight));
        }

        [Test]
        public void SeeingVacantCoreSiteRetiresItEvenAfterLeaving()
        {
            using var w = Opening();
            Decide(w, IntelMask.Optical, Sight);
            w.Step(15);
            w.Place(w.Units[1], 102, 62);
            Assert.That(Decide(w), Is.EqualTo(Start));
            w.Step(15);
            w.Place(w.Units[1], 42, 42);
            Assert.That(Decide(w), Is.EqualTo(Start));
        }

        [Test]
        public void SearchMovesFromPublicStartToEnemyMineThenUnexploredGround()
        {
            using var w = Opening();
            Assert.That(Decide(w), Is.EqualTo(Start));
            w.Step(15);
            w.Place(w.Units[1], 162, 42);
            Assert.That(Decide(w), Is.EqualTo(Mine));
            w.Step(15);
            w.Place(w.Units[1], 130, 42);
            var next = Decide(w);
            Assert.That(math.distance((float2)next, Start), Is.GreaterThan(2));
            Assert.That(math.distance((float2)next, Mine), Is.GreaterThan(2));
        }
    }
}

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
        public void ApplyTimingPreservesCommandsAndAccumulatesAcrossTicks()
        {
            using var plain = Opening();
            using var measured = Opening();
            var report = new RtsDemo.Presentation.BenchmarkReportData { DiagnosticsEnabled = true };
            static LandOrder[] Commands(CombatTestWorld world, RtsDemo.Presentation.BenchmarkReportData capture)
            {
                var commands = new LandOrder[2];
                for (int i = 0; i < commands.Length; i++)
                {
                    if (i != 0) world.Step(15);
                    world.Manager.SetComponentData(world.Units[2], new TeamIntel
                    {
                        Team0 = new IntelEcho { Mask = i == 0 ? IntelMask.Optical : IntelMask.Radar,
                            Position = ((float2)Sight + .5f) * 4 }
                    });
                    world.Ai.Update();
                    commands[i] = world.Manager.GetComponentData<LandOrder>(world.Units[1]);
                    capture?.RecordTick(new ClashTickSample { Tick = world.State.Tick + 1 }, 7);
                }
                return commands;
            }
            var expected = Commands(plain, null);
            report.StartStageCapture();
            try
            {
                CollectionAssert.AreEqual(expected, Commands(measured, report));
                report.RecordFrame(7, 16, 0);
            }
            finally { report.StopStageCapture(); }
            CollectionAssert.AreEqual(plain.Events, measured.Events);
            var total = report.Stages[(int)Stage.Apply].Samples;
            var frames = report.Stages[(int)Stage.ApplyFrame].Samples;
            Assert.That(frames.Count, Is.EqualTo(1));
            var frame = frames[0];
            Assert.That(frame.Frame, Is.EqualTo(7));
            Assert.That(frame.Ms, Is.EqualTo(total[0].Ms + total[1].Ms).Within(1e-6));
            for (int i = 0; i < 2; i++)
            {
                Assert.That(total[i].Ms, Is.Positive);
                Assert.That(report.Stages[(int)Stage.ApplySeat0].Samples[i].Ms, Is.EqualTo(total[i].Ms));
                Assert.That(report.Stages[(int)Stage.ApplySeat4].Samples[i].Ms, Is.Zero);
            }
        }

        [Test]
        public void TracingShowsOnlyKnownTargetsAndLeavesOrdersUnchanged()
        {
            using var plain = Opening();
            using var traced = Opening();
            AtlasTacticalTrace.Attach(traced.Manager, traced.Match);
            void Compare(IntelMask mask, int2 cell)
            {
                Assert.That(Decide(traced, mask, cell), Is.EqualTo(Decide(plain, mask, cell)));
                var decisions = traced.Manager.GetBuffer<AtlasTacticalDecision>(traced.Match);
                Assert.That(decisions.Length, Is.EqualTo(1));
                var decision = decisions[0];
                Assert.That(decision.Command, Is.EqualTo(plain.Manager.GetComponentData<LandOrder>(plain.Units[1])));
                Assert.That(decision.Choice, Is.EqualTo(traced.Manager.GetBuffer<AtlasTacticalOption>(traced.Match)[0]));
                CollectionAssert.AreEqual(plain.Events, traced.Events);
            }

            Compare(IntelMask.Optical, Sight);
            Assert.That(traced.Manager.GetBuffer<AtlasTacticalDecision>(traced.Match)[0].Command.FocusVisibleCore, Is.True);
            plain.Step(15);
            traced.Step(15);
            Compare(IntelMask.Radar, new int2(27, 15));
            var signal = traced.Manager.GetBuffer<AtlasTacticalObservation>(traced.Match)[0];
            Assert.That(signal.Mask, Is.EqualTo(IntelMask.Radar));
            Assert.That(signal.UnitId, Is.Zero);
            Assert.That(signal.Health, Is.Zero);
            var revisit = traced.Manager.GetBuffer<AtlasTacticalDecision>(traced.Match)[0];
            Assert.That(revisit.Reason, Is.EqualTo(AtlasTacticalReason.LastSeen));
            Assert.That(revisit.Choice.Observation.History, Is.True);
            Assert.That(revisit.Choice.Observation.ObservedTick, Is.Zero);
            Assert.That(revisit.Command.GoalCell, Is.EqualTo(Sight));
            Assert.That(revisit.Command.FocusVisibleCore, Is.False);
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

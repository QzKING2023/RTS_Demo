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
    public class AtlasFrontsTests
    {
        static CombatTestWorld Battle()
        {
            var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 101, 111, 111),
                CombatTestWorld.Funded(1, 18, 6, 101, 107),
                CombatTestWorld.Funded(2, 29, 6, 101),
                CombatTestWorld.Funded(4, 47, 6, 101, 111, 111),
                CombatTestWorld.Funded(5, 47, 12, 101),
                CombatTestWorld.Funded(6, 47, 18, 101)
            }, 52, 24);
            g.EnableAi(73, 0, 1, 2);
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(g.Manager, g.Match);
            g.Place(g.Units[1], 18, 26);
            g.Place(g.Units[2], 30, 26);
            g.Place(g.Units[4], 74, 66);
            return g;
        }

        static void See(CombatTestWorld g, int slot, float x, float y)
        {
            g.Manager.SetComponentData(g.Units[slot], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(x, y) }
            });
        }

        static T[] Rows<T>(CombatTestWorld g) where T : unmanaged, IBufferElementData =>
            g.Manager.GetBuffer<T>(g.Match, true).AsNativeArray().ToArray();

        [Test]
        public void OneSpareTankDefendsTheCoreEvenWhenTheMineCalledFirst()
        {
            using var g = Battle();
            See(g, 7, 82, 66);
            See(g, 8, 126, 26);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g);
            var calls = rows.Where(x => x.Phase == AtlasSupportPhase.Requested).ToArray();
            Assert.That(calls.Select(x => x.Kind), Is.EqualTo(new[] { AtlasSupportKind.Mine, AtlasSupportKind.Core }));
            var reply = rows.Single(x => x.Phase == AtlasSupportPhase.Accepted);
            Assert.That(reply.Kind, Is.EqualTo(AtlasSupportKind.Core), "两处都已在敌军射程内，先保住指挥核心。");
            Assert.That((reply.Seat, reply.Available, reply.Retained), Is.EqualTo(((byte)0, 1, 1)));
            Assert.That(rows.Single(x => x.Seat == 0 && x.Phase == AtlasSupportPhase.Declined).Reason,
                Is.EqualTo(AtlasTacticalReason.OtherFront));
            var options = Rows<AtlasTacticalOption>(g).Where(x =>
                x.Actor == reply.Actor && x.Task == AtlasTacticalTask.Support && x.Eligible).ToArray();
            Assert.That(options.Select(x => x.Wave), Is.EquivalentTo(calls.Select(x => x.RequestId)));
            var decisions = Rows<AtlasTacticalDecision>(g);
            Assert.That(decisions.Select(x => x.Actor), Is.Unique);
            Assert.That(decisions.Single(x => x.Actor == reply.Actor).Choice.Wave, Is.EqualTo(reply.RequestId));
            Assert.That(decisions.Single(x => x.Actor == 2).Reason, Is.EqualTo(AtlasTacticalReason.HomeGuard));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void TheNewTripChecksTheLostSectorUntilSightIsRestoredOrTheResponderIsIntercepted(bool intercepted)
        {
            using var g = Battle();
            // 让两辆未由 AI 接管的敌军在原地警戒。另一组保留它们朝最近核心进军的默认行为。
            if (!intercepted)
                foreach (int slot in new[] { 7, 8 })
                    g.Manager.SetComponentData(g.Units[slot], new LandOrder
                    {
                        HasGoal = true, GoalCell = (int2)math.floor(g.Pose(slot).Position / g.Map.CellSize)
                    });
            See(g, 8, 126, 26);
            g.Ai.Update();
            var original = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Accepted);
            g.Kill(5);
            g.Step(15);
            g.Ai.Update();

            var rows = Rows<AtlasSupportEvent>(g).ToList();
            int close = rows.FindIndex(x => x.RequestId == original.RequestId && x.Phase == AtlasSupportPhase.Closed);
            Assert.That(close, Is.Positive);
            Assert.That(rows[close].Reason, Is.EqualTo(AtlasTacticalReason.RequesterEliminated));
            int opening = rows.FindIndex(x => x.Kind == AtlasSupportKind.Takeover && x.Phase == AtlasSupportPhase.Requested);
            Assert.That(opening, Is.GreaterThan(close), "原承诺解除后，幸存席应当另派人检查已知但失去视野的防区。");
            var call = rows[opening];
            Assert.That(call.Requester, Is.Not.EqualTo(original.Requester));
            Assert.That(call.PreviousOwner, Is.EqualTo(original.Requester));
            Assert.That(call.RequestId, Is.Not.EqualTo(original.RequestId));
            Assert.That((call.ParentId, call.Site), Is.EqualTo((original.RequestId, original.Site)));
            var accepted = rows.Single(x => x.Kind == AtlasSupportKind.Takeover && x.Phase == AtlasSupportPhase.Accepted);
            Assert.That(accepted.Actor, Is.EqualTo(original.Actor));
            Assert.That(accepted.Origin, Is.EqualTo(g.Pose(2).Position));

            for (int turn = 0; turn < 90; turn++)
            {
                var orders = Rows<AtlasTacticalDecision>(g);
                Assert.That(orders.Any(x => x.Seat == original.Requester), Is.False);
                Assert.That(orders.Select(x => x.Actor), Is.Unique);
                if (rows.Any(x => x.RequestId == call.RequestId && x.Phase == AtlasSupportPhase.Closed)) break;
                if (intercepted && rows.Any(x => x.RequestId == call.RequestId && x.Phase == AtlasSupportPhase.Withdrawn))
                    break;
                var chosen = orders.Single(x => x.Actor == accepted.Actor);
                Assert.That((chosen.Task, chosen.Choice.Wave), Is.EqualTo((AtlasTacticalTask.Support, call.RequestId)));
                Assert.That(chosen.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(g.Units[2])));
                g.Step(15);
                g.Ai.Update();
                rows.AddRange(Rows<AtlasSupportEvent>(g));
            }

            var trip = rows.Where(x => x.RequestId == call.RequestId && x.Actor == accepted.Actor).ToArray();
            if (intercepted)
            {
                Assert.That(trip.Last().Phase, Is.EqualTo(AtlasSupportPhase.Withdrawn));
                Assert.That(trip.Last().Reason, Is.EqualTo(AtlasTacticalReason.Intercepted));
                Assert.That(rows.Any(x => x.RequestId == call.RequestId && x.Seat == accepted.Seat &&
                    x.Phase == AtlasSupportPhase.Declined && x.Reason == AtlasTacticalReason.InsufficientSupport), Is.True);
                Assert.That(Rows<AtlasTacticalDecision>(g).Any(x => x.Actor == accepted.Actor), Is.False);
                return;
            }
            Assert.That(trip.Select(x => x.Phase), Is.EqualTo(new[] { AtlasSupportPhase.Accepted,
                AtlasSupportPhase.Departed, AtlasSupportPhase.Arrived, AtlasSupportPhase.Released }));
            Assert.That(math.distance(trip[1].Position, accepted.Origin), Is.GreaterThanOrEqualTo(4));
            Assert.That(math.distance(trip[2].Position, original.Site), Is.LessThanOrEqualTo(12));
            Assert.That(trip[3].Reason, Is.EqualTo(AtlasTacticalReason.NoThreat));
            Assert.That(Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == accepted.Actor).Task,
                Is.Not.EqualTo(AtlasTacticalTask.Support));
        }

        [Test]
        public void ACoreEmergencyRedirectsACommittedTankAndItsReleaseReopensTheMinePost()
        {
            using var g = Battle();
            See(g, 7, 82, 66);
            g.Ai.Update();
            var original = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Accepted);
            Assert.That(original.Kind, Is.EqualTo(AtlasSupportKind.Mine));
            g.Step(15);
            See(g, 7, 82, 66);
            See(g, 8, 126, 26);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g).Where(x => x.Actor == original.Actor).ToArray();
            Assert.That(rows.Select(x => x.Phase), Is.EqualTo(new[] { AtlasSupportPhase.Withdrawn, AtlasSupportPhase.Accepted }));
            Assert.That((rows[0].RequestId, rows[0].Reason), Is.EqualTo((original.RequestId, AtlasTacticalReason.OtherFront)));
            Assert.That(rows[1].Kind, Is.EqualTo(AtlasSupportKind.Core));
            var changed = Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == original.Actor);
            Assert.That(changed.Choice.Wave, Is.EqualTo(rows[1].RequestId));
            Assert.That(changed.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(g.Units[2])));
            g.Kill(8);
            g.Step(15);
            See(g, 7, 82, 66);
            g.Ai.Update();
            var returned = Rows<AtlasSupportEvent>(g).Where(x => x.Actor == original.Actor).ToArray();
            Assert.That(returned.Last().Phase, Is.EqualTo(AtlasSupportPhase.Accepted));
            Assert.That(returned.Last().RequestId, Is.EqualTo(original.RequestId));
            Assert.That(returned.Any(x => x.Phase == AtlasSupportPhase.Released &&
                x.RequestId == rows[1].RequestId && x.Reason == AtlasTacticalReason.NoThreat), Is.True);
            Assert.That(Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == original.Actor).Choice.Wave,
                Is.EqualTo(original.RequestId));
        }

        static CombatTestWorld Reinforcements(int cutoff = 0, float raidSpeed = 6)
        {
            var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 101, 111, 111, 112),
                CombatTestWorld.Funded(1, 18, 6, 101),
                CombatTestWorld.Funded(2, 29, 6, 101),
                CombatTestWorld.Funded(4, 47, 6, 101, 111, 111, 121),
                CombatTestWorld.Funded(5, 47, 12, 101),
                CombatTestWorld.Funded(6, 47, 18, 101)
            }, 52, 24,
                (x, y) => new MapCell(x == 11 && y < cutoff ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: unit => { if (unit.UnitId == 112) unit.Combat.MoveSpeed = raidSpeed; });
            g.EnableAi(17, 0, 1, 2);
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(g.Manager, g.Match);
            g.Place(g.Units[1], 18, 26);
            g.Place(g.Units[2], 30, 26);
            g.Place(g.Units[3], 30, 30);
            return g;
        }

        [Test]
        public void SeparateGroundAndAirRequestsAdjustNumbersAsTheGroundAttackSubsides()
        {
            using var g = Reinforcements();
            See(g, 7, 126, 26);
            See(g, 8, 126, 30);
            See(g, 9, 126, 34);
            g.Ai.Update();
            var first = Rows<AtlasSupportEvent>(g);
            var calls = first.Where(x => x.Phase == AtlasSupportPhase.Requested).ToArray();
            Assert.That(calls.Length, Is.EqualTo(2), "同一防区的地面和空中威胁需要分别答复。");
            var ground = calls.Single(x => x.Role == TacticalRole.DirectFrontline);
            var air = calls.Single(x => x.Role == TacticalRole.AAInterceptor);
            Assert.That((ground.Needed, air.Needed), Is.EqualTo((2, 1)));
            var actors = first.Where(x => x.Phase == AtlasSupportPhase.Accepted).ToArray();
            Assert.That(actors.Select(x => x.Actor), Is.EquivalentTo(new uint[] { 3, 4 }));
            Assert.That(actors.All(x => x.RequestId == ground.RequestId && x.Retained == 1 &&
                x.Available == 2 && x.Needed == 2), Is.True);
            Assert.That(first.Single(x => x.Seat == 0 && x.RequestId == air.RequestId).Reason,
                Is.EqualTo(AtlasTacticalReason.Incompatible));
            var hud = g.Events.Single(x => x.EventKind == AiEventKind.Support &&
                x.Route == (int)AtlasSupportPhase.Requested && x.Wave == ground.RequestId);
            Assert.That(SpectatorFormatters.FormatDoctrineSummary(hud), Does.Contain("Need 2 frontline units"));

            g.Step(15);
            See(g, 7, 126, 26);
            See(g, 9, 126, 34);
            g.Ai.Update();
            var update = Rows<AtlasSupportEvent>(g).Where(x => x.RequestId == ground.RequestId).ToList();
            int release = update.FindIndex(x => x.Phase == AtlasSupportPhase.Withdrawn && x.Reason == AtlasTacticalReason.Covered);
            Assert.That(release, Is.GreaterThanOrEqualTo(0));
            int revision = update.FindIndex(x => x.Phase == AtlasSupportPhase.Updated);
            Assert.That(revision, Is.GreaterThan(release));
            Assert.That((update[revision].Needed, update[revision].ExpiresTick), Is.EqualTo((1, ground.ExpiresTick)));
            var continued = Rows<AtlasTacticalDecision>(g).Single(x => x.Task == AtlasTacticalTask.Support);
            Assert.That((continued.Choice.Wave, continued.Actor), Is.EqualTo((ground.RequestId, 4u)),
                "仍然留在路上的应是更早能赶到的突袭车。");
        }
    }
}

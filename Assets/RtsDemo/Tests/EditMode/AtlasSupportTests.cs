using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSupportTests
    {
        static SeatSetup[] Seats() => new[]
        {
            CombatTestWorld.Funded(0, 3, 6, 101, 111, 111),
            CombatTestWorld.Funded(1, 18, 6, 101),
            CombatTestWorld.Funded(4, 37, 6, 101, 111, 111),
            CombatTestWorld.Funded(5, 37, 12, 101)
        };

        static CombatTestWorld Battle(bool trace = true, int cutoff = 0, float speed = 4)
        {
            var g = new CombatTestWorld(Seats(), 42, 18,
                (x, z) => new MapCell(x == 11 && z < cutoff ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: unit => { if (unit.UnitId == 111) unit.Combat.MoveSpeed = speed; });
            g.EnableAi(42, 0, 1);
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            if (trace) AtlasTacticalTrace.Attach(g.Manager, g.Match);
            g.Place(g.Units[1], 18, 26);
            g.Place(g.Units[2], 30, 26);
            return g;
        }

        static void See(CombatTestWorld g, int actor = 5, float x = 82, IntelMask mask = IntelMask.Optical)
        {
            g.Manager.SetComponentData(g.Units[actor], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = mask, Position = new float2(x, 26) }
            });
        }

        static T[] Rows<T>(CombatTestWorld g) where T : unmanaged, IBufferElementData =>
            g.Manager.GetBuffer<T>(g.Match, true).AsNativeArray().ToArray();

        [Test]
        public void LaterSeatCallsForHelpBeforeEarlierAllyCommitsItsOwnSpareTank()
        {
            using var g = Battle();
            See(g);
            g.Ai.Update();
            var calls = g.Events.Where(row => row.EventKind == AiEventKind.Support).ToArray();
            Assert.That(calls.Length, Is.EqualTo(2), "S2 核心求援后，S1 应当在同一轮答复。");
            Assert.That((calls[0].SeatIndex, calls[1].SeatIndex), Is.EqualTo(((byte)1, (byte)0)));
            Assert.That(calls[0].Wave, Is.Positive);
            Assert.That(calls[1].Wave, Is.EqualTo(calls[0].Wave));
            var decisions = Rows<AtlasTacticalDecision>(g);
            var dispatch = decisions.Single(row => row.Task == AtlasTacticalTask.Support);
            Assert.That((dispatch.Seat, dispatch.Actor, dispatch.Choice.Wave),
                Is.EqualTo(((byte)0, 3u, calls[0].Wave)));
            Assert.That(dispatch.Written, Is.True);
            Assert.That(dispatch.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(g.Units[2])));
            Assert.That(dispatch.Command.GoalCell.x, Is.GreaterThan(7));
            var option = Rows<AtlasTacticalOption>(g).Single(row =>
                row.Seat == dispatch.Seat && row.Ordinal == dispatch.Choice.Ordinal);
            Assert.That(option, Is.EqualTo(dispatch.Choice));
            Assert.That(decisions.Select(row => row.Actor), Is.Unique);
        }

        [Test]
        public void RealTripReportsOnePromiseThenDepartureArrivalAndReleaseAtObservedPositions()
        {
            using var g = Battle();
            // 敌军停在 S2 指挥核心的光学视野内。先不射击，让坦克来得及赶到。
            g.Place(g.Units[5], 82, 26);
            g.Manager.SetComponentData(g.Units[5], new LandOrder { HasGoal = true, GoalCell = new int2(20, 6) });
            foreach (int slot in new[] { 0, 1, 2, 3, 5 })
                g.Manager.SetComponentData(g.Units[slot], new WeaponState { NextFireTick = uint.MaxValue });
            See(g);
            var rows = new List<AtlasSupportEvent>();
            var positions = new List<float2>();
            bool cleared = false;
            for (int i = 0; i < 450; i++)
            {
                positions.Add(g.Pose(2).Position);
                g.Ai.Update();
                rows.AddRange(Rows<AtlasSupportEvent>(g));
                if (rows.Any(x => x.Phase == AtlasSupportPhase.Closed)) break;
                if (!cleared && rows.Any(x => x.Phase == AtlasSupportPhase.Arrived))
                {
                    g.Kill(5);
                    cleared = true;
                }
                g.Step();
            }
            var accepted = rows.Single(r => r.Phase == AtlasSupportPhase.Accepted);
            Assert.That(accepted.Site, Is.EqualTo(new float2(74, 26)));
            Assert.That(accepted.Origin, Is.EqualTo(new float2(30, 26)));
            Assert.That(accepted.EstimatedTick, Is.InRange(accepted.Tick + 1, accepted.ExpiresTick));
            Assert.That(accepted.Available, Is.EqualTo(1));
            Assert.That(accepted.Retained, Is.EqualTo(1));
            var departed = rows.Single(r => r.Phase == AtlasSupportPhase.Departed);
            var arrived = rows.Single(r => r.Phase == AtlasSupportPhase.Arrived);
            Assert.That(departed.Tick, Is.GreaterThan(accepted.Tick));
            Assert.That(arrived.Tick, Is.GreaterThan(departed.Tick));
            Assert.That(math.distance(departed.Position, accepted.Origin), Is.GreaterThanOrEqualTo(4));
            Assert.That(math.distance(arrived.Position, accepted.Site), Is.LessThanOrEqualTo(12));
            foreach (var row in rows.Where(r => r.Actor != 0))
            {
                Assert.That(row.Actor, Is.EqualTo(3u));
                Assert.That(row.Position, Is.EqualTo(positions[(int)row.PositionTick]));
            }
            Assert.That(rows.Count(r => r.Phase == AtlasSupportPhase.Requested), Is.EqualTo(1));
            Assert.That(rows.Select(r => r.RequestId).Distinct(), Is.EquivalentTo(new[] { accepted.RequestId }));
            Assert.That(rows.Single(r => r.Phase == AtlasSupportPhase.Released).Tick, Is.GreaterThan(arrived.Tick));
            Assert.That(rows.Single(r => r.Phase == AtlasSupportPhase.Closed).Reason, Is.EqualTo(AtlasTacticalReason.NoThreat));
            Assert.That(rows.Any(r => r.Phase == AtlasSupportPhase.OnSite), Is.False);
            Assert.That(Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == 3).Task,
                Is.Not.EqualTo(AtlasTacticalTask.Support));
        }

        [TestCase(0, 4f, 8f, AtlasTacticalReason.Ready)]
        [TestCase(9, 4f, 13f, AtlasTacticalReason.Ready)]
        [TestCase(18, 4f, 0f, AtlasTacticalReason.Unreachable)]
        [TestCase(9, .5f, 104f, AtlasTacticalReason.TooLate)]
        public void ReplyUsesPassableRoadToDefencePerimeterAndDeadline(int cutoff, float speed,
            float duration, AtlasTacticalReason reason)
        {
            // 直达防区西缘需要走 8 格。水道留出北侧缺口时先向北走 3 格，
            // 继续向东走 9 格，再向南走 1 格就能进入防区。最后一种车赶不上期限。
            using var g = Battle(cutoff: cutoff, speed: speed);
            See(g);
            g.Ai.Update();
            var reply = Rows<AtlasSupportEvent>(g).Single(r =>
                r.Phase == AtlasSupportPhase.Accepted || r.Phase == AtlasSupportPhase.Declined);
            Assert.That(reply.Reason, Is.EqualTo(reason));
            var option = Rows<AtlasTacticalOption>(g).Single(r =>
                r.Task == AtlasTacticalTask.Support && r.Wave == reply.RequestId && r.Actor == 3);
            Assert.That(option.Reason, Is.EqualTo(reason));
            Assert.That(option.TravelSeconds, Is.EqualTo(duration).Within(.01f));
            bool accepted = reason == AtlasTacticalReason.Ready;
            Assert.That(option.Eligible, Is.EqualTo(accepted));
            Assert.That(Rows<AtlasTacticalDecision>(g).Any(r => r.Task == AtlasTacticalTask.Support), Is.EqualTo(accepted));
            Assert.That(reply.Phase, Is.EqualTo(accepted ? AtlasSupportPhase.Accepted : AtlasSupportPhase.Declined));
            if (!accepted) return;
            Assert.That(reply.EstimatedTick, Is.EqualTo(reply.Tick + (uint)(duration * MatchState.TickRate)));
            Assert.That(reply.Goal, Is.EqualTo(cutoff == 0 ? new int2(15, 6) : new int2(16, 8)));
        }
    }
}

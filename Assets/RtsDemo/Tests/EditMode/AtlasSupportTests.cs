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

        static CombatTestWorld Battle(bool trace = true, int cutoff = 0, float speed = 4, SeatSetup[] seats = null)
        {
            var g = new CombatTestWorld(seats ?? Seats(), 42, 18,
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
            var order = g.Events.Single(x => x.EventKind == AiEventKind.ObjectiveAssigned && x.ActorSimId == dispatch.Actor);
            Assert.That((order.Task, order.Wave, order.TargetCell),
                Is.EqualTo((AtlasTacticalTask.Support, calls[0].Wave, dispatch.Command.GoalCell)));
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

        public enum Interruption { HomeThreat, Intercepted, ResponderEliminated, RequesterEliminated, Expired }

        [Test]
        public void InterruptedPromiseNeverSurvivesAsAnotherOrderForThatRequest([Values] Interruption change)
        {
            using var g = Battle();
            See(g);
            g.Ai.Update();
            var accepted = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Accepted);
            if (change == Interruption.Intercepted) g.Kill(2);
            if (change == Interruption.ResponderEliminated) g.Kill(0);
            if (change == Interruption.RequesterEliminated) g.Kill(3);
            g.Step(15);
            if (change == Interruption.Expired)
            {
                var state = g.State;
                state.Tick = accepted.ExpiresTick - 1;
                g.Manager.SetComponentData(g.Match, state);
            }
            See(g);
            if (change == Interruption.HomeThreat) See(g, 6, 19);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g).Where(x => x.RequestId == accepted.RequestId).ToArray();
            bool closed = change is Interruption.Expired or Interruption.RequesterEliminated;
            var ending = closed ? AtlasSupportPhase.Released : AtlasSupportPhase.Withdrawn;
            Assert.That(rows.Count(x => x.Phase == ending && x.Actor == accepted.Actor), Is.EqualTo(1), change.ToString());
            var result = rows.Single(x => x.Phase == ending);
            Assert.That(result.Reason.ToString(), Is.EqualTo(change.ToString()));
            if (closed)
                Assert.That(rows.Single(x => x.Phase == AtlasSupportPhase.Closed).Reason, Is.EqualTo(result.Reason));
            Assert.That(Rows<AtlasTacticalDecision>(g).Any(x =>
                x.Task == AtlasTacticalTask.Support && x.Choice.Wave == accepted.RequestId), Is.False);
            if (change is Interruption.ResponderEliminated or Interruption.Intercepted)
                Assert.That(Rows<AtlasTacticalDecision>(g).Any(x => x.Actor == accepted.Actor), Is.False);
            if (change == Interruption.HomeThreat)
                Assert.That(Rows<AtlasTacticalDecision>(g).Any(x =>
                    x.Seat == accepted.Seat && x.Task == AtlasTacticalTask.Defend), Is.True);
        }

        [TestCase(107, AtlasSupportKind.Mine, 111, TacticalRole.DirectFrontline, true)]
        [TestCase(108, AtlasSupportKind.Factory, 111, TacticalRole.DirectFrontline, true)]
        [TestCase(107, AtlasSupportKind.Mine, 121, TacticalRole.AAInterceptor, false)]
        public void FacilityCallsForTheRequiredDefenceAndClosesOnDestruction(
            int facility, AtlasSupportKind kind, int attacker, TacticalRole needed, bool canFight)
        {
            var seats = Seats();
            seats[1] = CombatTestWorld.Funded(1, 18, 6, 101, (ushort)facility);
            seats[2] = CombatTestWorld.Funded(4, 37, 6, 101, (ushort)attacker);
            using var g = Battle(seats: seats);
            g.Place(g.Units[4], 106, 26);
            See(g, 6, 114);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g);
            var call = rows.Single(x => x.Phase == AtlasSupportPhase.Requested);
            Assert.That((call.Kind, call.Site, call.Role), Is.EqualTo((kind, new float2(106, 26), needed)));
            Assert.That(call.Needed, Is.Positive);
            Assert.That(rows.Any(x => x.Phase == AtlasSupportPhase.Accepted), Is.EqualTo(canFight));
            if (!canFight)
                Assert.That(rows.Single(x => x.Phase == AtlasSupportPhase.Declined).Reason,
                    Is.EqualTo(AtlasTacticalReason.Incompatible));
            g.Kill(4);
            g.Step(15);
            See(g, 6, 114);
            g.Ai.Update();
            var end = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Closed);
            Assert.That(end.RequestId, Is.EqualTo(call.RequestId));
            Assert.That(end.Reason, Is.EqualTo(AtlasTacticalReason.SiteLost));
        }

        [TestCase(IntelMask.Optical, AtlasTacticalReason.Ready)]
        [TestCase(IntelMask.Radar, AtlasTacticalReason.LastSeen)]
        public void EarlyDecisionAfterPowerLossChecksTeamSightWithoutCommandingRequester(
            IntelMask signal, AtlasTacticalReason expected)
        {
            using var alone = Battle();
            using var together = Battle();
            foreach (var g in new[] { alone, together })
            {
                See(g, x: 94);
                g.Ai.Update();
                var promise = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Accepted);
                g.Step(5);
                g.Economy.ElementAt(0).EnergyStalled = true;
                g.Economy.ElementAt(1).EnergyStalled = g == together;
                See(g, x: 90, mask: signal);
                g.Ai.Update();
                var check = Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == promise.Actor);
                Assert.That((check.Tick, check.Task, check.Reason, check.Choice.Wave), Is.EqualTo(
                    (6u, AtlasTacticalTask.Support, expected, promise.RequestId)));
                var target = check.Choice.Observation;
                bool optical = signal == IntelMask.Optical;
                Assert.That((target.History, target.ObservedTick, target.Position), Is.EqualTo(
                    (!optical, optical ? 5u : 0u, new float2(optical ? 90 : 94, 26))));
                Assert.That(Rows<AtlasSupportEvent>(g), Is.Empty);
            }
            Assert.That(alone.Events.Any(x => x.Tick == 6 && x.SeatIndex == 1), Is.False);
            CollectionAssert.AreEqual(Rows<AtlasTacticalOption>(together).Where(x => x.Seat == 0),
                Rows<AtlasTacticalOption>(alone).Where(x => x.Seat == 0));
            CollectionAssert.AreEqual(Rows<AtlasTacticalDecision>(together).Where(x => x.Seat == 0),
                Rows<AtlasTacticalDecision>(alone).Where(x => x.Seat == 0));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void VanishedEnemyLeavesOnlyAnObservedPlaceUntilReacquiredOrAbandoned(bool reacquire)
        {
            using var g = Battle();
            See(g, x: 94);
            g.Ai.Update();
            var promise = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Accepted);
            g.Step(15);
            See(g, x: 110, mask: IntelMask.Radar);
            g.Ai.Update();
            var check = Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == promise.Actor);
            Assert.That((check.Task, check.Reason, check.Choice.Wave), Is.EqualTo(
                (AtlasTacticalTask.Support, AtlasTacticalReason.LastSeen, promise.RequestId)));
            var lost = check.Choice.Observation;
            Assert.That(lost.History, Is.True);
            Assert.That((lost.ObservedTick, lost.Position), Is.EqualTo((0u, new float2(94, 26))));
            Assert.That((lost.UnitId, lost.Velocity, lost.Health, lost.Elevation),
                Is.EqualTo(((ushort)0, float2.zero, 0f, 0f)));
            Assert.That(Rows<AtlasSupportEvent>(g), Is.Empty);
            g.Step(15);
            if (reacquire) See(g, x: 90);
            else
            {
                var state = g.State;
                state.Tick = 15 * MatchState.TickRate;
                g.Manager.SetComponentData(g.Match, state);
            }
            g.Ai.Update();
            if (reacquire)
            {
                var resumed = Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == promise.Actor);
                Assert.That(resumed.Choice.Wave, Is.EqualTo(promise.RequestId));
                Assert.That(resumed.Choice.Observation.Position, Is.EqualTo(new float2(90, 26)));
                Assert.That(resumed.Choice.Observation.History, Is.False);
                Assert.That(Rows<AtlasSupportEvent>(g).Any(x => x.Phase == AtlasSupportPhase.Accepted), Is.False);
            }
            else
            {
                var release = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Released);
                Assert.That(release.Reason, Is.EqualTo(AtlasTacticalReason.LostContact));
                Assert.That(release.RequestId, Is.EqualTo(promise.RequestId));
            }
        }

        [Test]
        public void DefenderChecksLastSightFromInsideTheSiteEvenAfterAShortDetour()
        {
            using var g = Battle();
            // 西缘接令，敌人最后在东缘以外出现。之后只剩匿名回波。
            g.Place(g.Units[2], 62, 26);
            See(g, x: 94);
            g.Ai.Update();
            var guard = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.OnSite);
            int2? goal = null;
            foreach (float y in new[] { 26f, 28f, 26f })
            {
                g.Step(15);
                g.Place(g.Units[2], 62, y);
                See(g, x: 110, mask: IntelMask.Radar);
                g.Ai.Update();
                var order = Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == guard.Actor);
                Assert.That((order.Task, order.Reason, order.Choice.Wave), Is.EqualTo(
                    (AtlasTacticalTask.Support, AtlasTacticalReason.LastSeen, guard.RequestId)));
                Assert.That(order.Choice.Observation.Position, Is.EqualTo(new float2(94, 26)));
                var post = ((float2)order.Goal + .5f) * g.Map.CellSize;
                Assert.That(math.distance(post, guard.Site), Is.LessThanOrEqualTo(3 * g.Map.CellSize));
                Assert.That(post.x, Is.GreaterThan(guard.Site.x));
                goal ??= order.Goal;
                Assert.That(order.Goal, Is.EqualTo(goal.Value), "绕行越过边界半格，不能立即改回原到场地点。");
                Assert.That(Rows<AtlasSupportEvent>(g), Is.Empty);
            }
            var state = g.State;
            state.Tick = 15 * MatchState.TickRate;
            g.Manager.SetComponentData(g.Match, state);
            g.Ai.Update();
            var ending = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Released);
            Assert.That((ending.RequestId, ending.Reason), Is.EqualTo((guard.RequestId, AtlasTacticalReason.LostContact)));
        }

        [TestCase("onSite")]
        [TestCase("arrived")]
        [TestCase("noDetour")]
        [TestCase("inRange")]
        [TestCase("homeThreat")]
        public void ADefenderKeepsItsVisibleAssignmentDuringAnActualDetourAroundAFactory(string scenario)
        {
            var seats = Seats();
            seats[0] = CombatTestWorld.Funded(0, 3, 6, 101, 111, 112);
            seats[1] = CombatTestWorld.Funded(1, 18, 6, 101, 108, 109);
            using var g = Battle(seats: seats);
            var site = new float2(74, 26);
            var core = new int2(18, 6);
            var edge = new int2(18, 3);
            bool approaching = scenario == "arrived";
            g.Place(g.Units[2], 74, approaching ? 10.1f : 14);
            g.Place(g.Units[4], scenario == "noDetour" ? 54 : 74, 18);
            g.Place(g.Units[5], scenario == "noDetour" ? 54 : 74, 22);
            // 敌人离核心 29 个单位。即使站在防区最靠近敌人的一侧，仍在射程外。
            See(g, 7, 103);
            g.Ai.Update();
            var events = Rows<AtlasSupportEvent>(g).ToList();
            var call = events.Single(x => x.Phase == AtlasSupportPhase.Accepted);
            Assert.That((call.Actor, call.Site, call.Kind), Is.EqualTo((3u, site, AtlasSupportKind.Core)));
            Assert.That(events.Any(x => x.Phase == AtlasSupportPhase.OnSite), Is.EqualTo(!approaching));

            bool detour = false, crossed = false;
            for (int turn = 0; turn < 20; turn++)
            {
                g.Step(15);
                // 对照组在路上没有遇阻，只在发出直行命令后短暂偏出边界。
                if (scenario == "noDetour" && turn == 1) g.Place(g.Units[2], 77, 14);
                var position = g.Pose(2).Position;
                bool outside = math.distance(position, site) > 3 * g.Map.CellSize;
                bool crossing = outside && (detour || scenario == "noDetour");
                See(g, 7, crossing && scenario == "inRange" ? 86 : 103);
                if (crossing && scenario == "homeThreat") See(g, 8, 22);
                g.Ai.Update();
                events.AddRange(Rows<AtlasSupportEvent>(g));
                var order = Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == call.Actor);
                Assert.That(order.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(g.Units[2])));
                if (crossing && scenario == "homeThreat")
                {
                    Assert.That(events.Single(x => x.Phase == AtlasSupportPhase.Withdrawn).Reason,
                        Is.EqualTo(AtlasTacticalReason.HomeThreat));
                    Assert.That(order.Task, Is.Not.EqualTo(AtlasTacticalTask.Support));
                    return;
                }
                Assert.That((order.Task, order.Reason, order.Choice.Wave), Is.EqualTo(
                    (AtlasTacticalTask.Support, AtlasTacticalReason.Ready, call.RequestId)));
                Assert.That(order.Choice.Observation.History, Is.False);
                if (crossing && scenario is "inRange" or "noDetour")
                {
                    Assert.That(order.Goal, Is.EqualTo(edge));
                    return;
                }
                if (crossing)
                {
                    crossed = true;
                    Assert.That(order.Goal, Is.EqualTo(core), $"绕行至 {position} 时不能立刻折回边缘。");
                    Assert.That(order.Command.GoalCell, Is.Not.EqualTo(edge));
                }
                if (order.Goal.Equals(core) && !order.Command.GoalCell.Equals(core)) detour = true;
            }
            Assert.That(crossed, Is.True);
            Assert.That(events.Count(x => x.Phase == AtlasSupportPhase.Arrived), Is.EqualTo(approaching ? 1 : 0));
            Assert.That(math.distance(g.Pose(2).Position, site), Is.LessThanOrEqualTo(g.Map.CellSize + .01f),
                "绕开通用母厂后，应实际回到核心旁边守备。");
        }

        [Test]
        public void RealHomeGuardStaysAtTheBaseAndLosingItRecallsTheLastFighter()
        {
            using var g = Battle();
            See(g);
            g.Ai.Update();
            var accepted = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Accepted);
            var guard = Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == 2);
            Assert.That(guard.Task, Is.EqualTo(AtlasTacticalTask.Hold));
            Assert.That(guard.Reason, Is.EqualTo(AtlasTacticalReason.HomeGuard));
            Assert.That(guard.Goal, Is.EqualTo(new int2(4, 6)));
            var guardOption = Rows<AtlasTacticalOption>(g).Single(x =>
                x.Actor == 2 && x.Task == AtlasTacticalTask.Support);
            Assert.That(guardOption.Eligible, Is.False);
            Assert.That(guardOption.Reason, Is.EqualTo(guard.Reason));
            g.Step(15);
            Assert.That(g.Pose(1).Position, Is.EqualTo(new float2(18, 26)));
            g.Kill(1);
            See(g);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g);
            Assert.That(rows.Single(x => x.Phase == AtlasSupportPhase.Withdrawn).Actor, Is.EqualTo(accepted.Actor));
            var decline = rows.Single(x => x.Phase == AtlasSupportPhase.Declined);
            Assert.That((decline.Reason, decline.Available, decline.Retained),
                Is.EqualTo((AtlasTacticalReason.InsufficientSupport, 0, 1)));
            var recalled = Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == accepted.Actor);
            Assert.That(recalled.Reason, Is.EqualTo(guard.Reason));
            Assert.That(recalled.Goal.x, Is.LessThan(7));
        }

        [Test]
        public void SamePublicRequestGivesTheSamePromiseBeforeOrdersDespitePrivatePlansAndHiddenTargets()
        {
            using var ordinary = Battle();
            using var altered = Battle();
            foreach (var g in new[] { ordinary, altered })
            {
                bool change = g == altered;
                See(g);
                See(g, 6, 98, IntelMask.Radar);
                g.Orders.Add(new WorkOrder
                {
                    Id = 90, SeatIndex = 1, Kind = WorkKind.Construction, ProducerId = 4, UnitId = change ? (ushort)109 : (ushort)108,
                    Position = change ? new float2(46, 26) : new float2(78, 38), Status = WorkStatus.Active
                });
                StreamingEconomyTests.Assign(g, 3, 90);
                if (change)
                {
                    g.Economy.ElementAt(1).MassStored = 0;
                    g.Economy.ElementAt(1).EnergyStored = 0;
                    g.Place(g.Units[4], 34, 30);
                    Assert.That(g.Catalog.TryGetById(108, out var building), Is.True);
                    g.Manager.SetComponentData(g.Units[6], building.Identity);
                    g.Manager.SetComponentData(g.Units[6], new Health { Current = 2 });
                    var pose = g.Pose(6);
                    pose.Elevation += 10;
                    g.Manager.SetComponentData(g.Units[6], pose);
                }
                g.Ai.Update();
            }
            CollectionAssert.AreEqual(Rows<AtlasSupportEvent>(ordinary), Rows<AtlasSupportEvent>(altered));
            CollectionAssert.AreEqual(Rows<AtlasTacticalOption>(ordinary).Where(x => x.Seat == 0),
                Rows<AtlasTacticalOption>(altered).Where(x => x.Seat == 0));
            CollectionAssert.AreEqual(Rows<AtlasTacticalDecision>(ordinary).Where(x => x.Seat == 0),
                Rows<AtlasTacticalDecision>(altered).Where(x => x.Seat == 0));
            foreach (var g in new[] { ordinary, altered })
            {
                var accepted = g.Events.Single(x => x.EventKind == AiEventKind.Support &&
                    x.Route == (int)AtlasSupportPhase.Accepted);
                var order = g.Events.Single(x => x.EventKind == AiEventKind.ObjectiveAssigned && x.ActorSimId == accepted.ActorSimId);
                Assert.That(accepted.Sequence, Is.LessThan(order.Sequence), "明确答应后才能向本席援军发令。");
            }
        }

        public enum Silence { Hidden, Anonymous, Opponent, NoRequest, LastSeat, OlderPolicy }

        [Test]
        public void RequiresExplicitRequestFromLivingTeammateWithOpticalContact([Values] Silence reason)
        {
            var seats = Seats();
            if (reason == Silence.Opponent)
            {
                seats[1].OverrideTeam = true;
                seats[1].TeamIndex = 1;
                seats[3].OverrideTeam = true;
                seats[3].TeamIndex = 0;
            }
            using var g = Battle(seats: seats);
            if (reason == Silence.NoRequest) g.Manager.GetBuffer<AiControlledSeat>(g.Match).RemoveAt(1);
            if (reason == Silence.LastSeat)
            {
                g.Kill(0);
                g.Step(15);
            }
            if (reason == Silence.OlderPolicy)
                g.Manager.SetComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
            if (reason != Silence.Hidden) See(g, mask: reason == Silence.Anonymous ? IntelMask.Radar : IntelMask.Optical);
            g.Ai.Update();
            Assert.That(Rows<AtlasSupportEvent>(g), Is.Empty);
            Assert.That(g.Events.Any(x => x.EventKind == AiEventKind.Support), Is.False);
            Assert.That(Rows<AtlasTacticalOption>(g).Any(x => x.Task == AtlasTacticalTask.Support), Is.False);
        }

        [Test]
        public void ALocalDefenderIsAlreadyOnSiteAndCannotCountAsAnArrival()
        {
            using var g = Battle();
            g.Place(g.Units[2], 66, 26);
            See(g);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g).Where(x => x.Actor == 3).ToList();
            g.Step(15);
            See(g);
            g.Ai.Update();
            rows.AddRange(Rows<AtlasSupportEvent>(g).Where(x => x.Actor == 3));
            Assert.That(rows.Select(x => x.Phase), Is.EqualTo(new[] { AtlasSupportPhase.Accepted, AtlasSupportPhase.OnSite }));
            Assert.That(rows[0].EstimatedTick, Is.EqualTo(rows[0].Tick));
        }

        [Test]
        public void AVisibleBuildingClosingTheLastPassCancelsThePromise()
        {
            using var g = Battle(cutoff: 17);
            See(g);
            g.Ai.Update();
            var accepted = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Accepted);
            g.Step(15);
            See(g);
            Assert.That(g.Catalog.TryGetById(109, out var building), Is.True);
            g.Manager.SetComponentData(g.Units[6], building.Identity);
            g.Manager.SetComponentData(g.Units[6], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(46, 70) }
            });
            g.Ai.Update();
            var withdrawal = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Withdrawn);
            Assert.That((withdrawal.RequestId, withdrawal.Actor, withdrawal.Reason),
                Is.EqualTo((accepted.RequestId, accepted.Actor, AtlasTacticalReason.Unreachable)));
            Assert.That(Rows<AtlasTacticalDecision>(g).Any(x => x.Task == AtlasTacticalTask.Support), Is.False);
        }

        [Test]
        public void DetailedRecordsCannotChangeAnyTickOfTheUnrecordedTrip()
        {
            using var ordinary = Battle(trace: false);
            using var traced = Battle();
            for (int i = 0; i < 60; i++)
            {
                if (i % 15 == 0)
                {
                    See(ordinary);
                    See(traced);
                }
                ordinary.StepAiFull();
                traced.StepAiFull();
                Assert.That(TickDigest.FirstDifference(
                    new[] { TickDigest.Capture(ordinary.Manager, ordinary.Match) },
                    new[] { TickDigest.Capture(traced.Manager, traced.Match) }), Is.Null);
            }
            Assert.That(ordinary.Events.Any(x => x.EventKind == AiEventKind.Support &&
                x.Route == (int)AtlasSupportPhase.Departed), Is.True);
        }

        [Test]
        public void RestartingInTheSameWorldDropsOldCommitmentsAndRestartsNumbering()
        {
            using var g = Battle();
            See(g);
            g.Ai.Update();
            Assert.That(Rows<AtlasSupportEvent>(g).Any(x => x.Phase == AtlasSupportPhase.Accepted), Is.True);
            var manager = g.Manager;
            foreach (var unit in g.Units) manager.DestroyEntity(unit);
            manager.DestroyEntity(g.Match);
            var match = MatchSpawner.Start(manager, new MatchSetup { Seats = Seats() });
            StrategicAi.Attach(manager, match, 42, new byte[] { 0, 1 });
            manager.AddComponentData(match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(manager, match);
            g.Ai.Update();
            Assert.That(manager.GetBuffer<AtlasSupportEvent>(match).Length, Is.Zero);
            manager.SetComponentData(g.Find(6), new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Optical, Position = new float2(82, 26) }
            });
            g.Ai.Update();
            var first = manager.GetBuffer<AtlasSupportEvent>(match).AsNativeArray().ToArray()
                .Single(x => x.Phase == AtlasSupportPhase.Requested);
            Assert.That(first.RequestId, Is.EqualTo(1));
        }

        [Test]
        public void ADeclinedCallDoesNotTieUpTheOnlyCombatant()
        {
            using var asked = Battle();
            using var silent = Battle();
            silent.Manager.GetBuffer<AiControlledSeat>(silent.Match).RemoveAt(1);
            foreach (var g in new[] { asked, silent })
            {
                g.Kill(2);
                g.Step(15);
                See(g);
                g.Ai.Update();
            }
            var refusal = Rows<AtlasSupportEvent>(asked).Single(x => x.Phase == AtlasSupportPhase.Declined);
            Assert.That((refusal.Available, refusal.Reason), Is.EqualTo((0, AtlasTacticalReason.InsufficientSupport)));
            Assert.That(refusal.Retained, Is.Zero, "拒绝本身没有指派留守成员。");
            Assert.That(asked.Events.Single(e => e.EventKind == AiEventKind.Support &&
                e.Route == (int)AtlasSupportPhase.Declined).Support.Retained, Is.Zero);
            var ordinary = Rows<AtlasTacticalDecision>(silent).Single(x => x.Actor == 2);
            var after = Rows<AtlasTacticalDecision>(asked).Single(x => x.Actor == 2);
            Assert.That((after.Task, after.Reason, after.Command), Is.EqualTo((ordinary.Task, ordinary.Reason, ordinary.Command)));
        }
    }
}

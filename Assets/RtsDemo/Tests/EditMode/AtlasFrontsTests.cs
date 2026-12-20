using System.IO;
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
        static CombatTestWorld Battle(bool withDeposit = false, bool detour = false, bool extraRaider = false)
        {
            var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 101, 111, 111),
                CombatTestWorld.Funded(1, 18, 6, 101, 107),
                CombatTestWorld.Funded(2, 29, 6, 101),
                CombatTestWorld.Funded(4, 47, 6, 101, 111, 111),
                CombatTestWorld.Funded(5, 47, 12, 101),
                extraRaider ? CombatTestWorld.Funded(6, 47, 18, 101, 111) : CombatTestWorld.Funded(6, 47, 18, 101)
            }, 52, 24, (x, y) => new MapCell(detour && x == 29 && y == 8 ? ElevationTier.Seabed : ElevationTier.Plains),
                deposits: withDeposit ? new[] { new int2(18, 16) } : null);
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

        [Test]
        public void ARedirectedFighterWasNotAnExtraCandidateForTheOriginalMine()
        {
            var root = Path.GetFullPath(Path.Combine("Temp", $"allied-redirect-{System.Guid.NewGuid():N}"));
            Directory.CreateDirectory(root);
            try
            {
                using var g = Battle(extraRaider: true);
                using var files = new AlliedReplayFiles(root);
                using var replay = new AlliedReplay(g.Manager, g.Match,
                    AtlasOpeningFixture.Config(3, 73, AtlasOpeningVersion.Encounters), 16, files);
                replay.Sample(g.State);
                See(g, 7, 82, 66);
                See(g, 11, 82, 70);
                g.StepAiFull();
                var original = Rows<AtlasSupportEvent>(g).Single(e => e.Phase == AtlasSupportPhase.Accepted);
                Assert.That((original.Kind, original.Needed, original.Available), Is.EqualTo((AtlasSupportKind.Mine, 2, 1)));
                replay.Sample(g.State);
                while (g.State.Tick < 15)
                {
                    g.StepAiFull();
                    replay.Sample(g.State);
                }
                See(g, 7, 82, 66);
                See(g, 11, 82, 70);
                See(g, 8, 126, 26);
                g.StepAiFull();
                var replies = Rows<AtlasSupportEvent>(g).Where(e => e.Seat == original.Seat).ToArray();
                var redirect = replies.Single(e => e.Phase == AtlasSupportPhase.Accepted);
                var mine = replies.Single(e => e.Phase == AtlasSupportPhase.Declined);
                Assert.That((redirect.Kind, redirect.Actor), Is.EqualTo((AtlasSupportKind.Core, original.Actor)));
                Assert.That((mine.RequestId, mine.Available, mine.Retained), Is.EqualTo((original.RequestId, 0, 1)));
                var choices = Rows<AtlasTacticalOption>(g).Where(o => o.Actor == original.Actor &&
                    o.Task == AtlasTacticalTask.Support && o.Eligible).Select(o => o.Wave);
                Assert.That(choices, Is.EquivalentTo(new[] { original.RequestId, redirect.RequestId }));
                replay.Sample(g.State);
                replay.Finish(g.State);
                files.Dispose();
                var routes = File.ReadAllLines(Path.Combine(root, "routes.csv"));
                Assert.That(routes.Any(s => s.StartsWith($"16,0,{original.Actor},{redirect.RequestId},Support,")), Is.True);
            }
            finally { Directory.Delete(root, true); }
        }

        static CombatTestWorld Reinforcements(int cutoff = 0, float raidSpeed = 6, ushort second = 112)
        {
            var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 101, 111, 111, second),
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

        [TestCase(false)]
        [TestCase(true)]
        public void ABlindSectorCanBeRecheckedByANearbyFighterWithNoGroundWeapons(bool priorRequest)
        {
            using var g = Reinforcements(second: 105);
            g.Place(g.Units[3], 134, 30);
            if (priorRequest) See(g, 8, 126, 26);
            g.Ai.Update();
            var prior = Rows<AtlasSupportEvent>(g).SingleOrDefault(x => x.Phase == AtlasSupportPhase.Requested);
            Assert.That(prior.RequestId > 0, Is.EqualTo(priorRequest));
            g.Kill(5);
            g.Step(15);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g).ToList();
            var accepted = rows.Single(x => x.Phase == AtlasSupportPhase.Accepted && x.Kind == AtlasSupportKind.Takeover);
            Assert.That((accepted.Actor, accepted.Role), Is.EqualTo((4u, TacticalRole.ReconSensor)),
                "只需恢复光学视野，防区外的战斗机比远处的坦克先到。");
            Assert.That((accepted.ParentId, accepted.PreviousOwner), Is.EqualTo((prior.RequestId, (byte)2)));
            Assert.That(accepted.Site, Is.EqualTo(new float2(118, 26)));
            var assignment = Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == 4);
            Assert.That(assignment.Choice.Observation.UnitId, Is.Zero);
            Assert.That(assignment.Choice.Observation.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(assignment.Choice.Observation.Position, Is.EqualTo(accepted.Site));
            Assert.That(assignment.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(g.Units[3])));
            Assert.That(accepted.EstimatedTick, Is.GreaterThan(accepted.Tick));
            for (int i = 0; i < 12 && !rows.Any(x => x.RequestId == accepted.RequestId &&
                x.Phase == AtlasSupportPhase.Closed); i++)
            {
                g.Step(15);
                g.Ai.Update();
                rows.AddRange(Rows<AtlasSupportEvent>(g));
            }
            var trip = rows.Where(x => x.RequestId == accepted.RequestId && x.Actor == 4).ToArray();
            Assert.That(trip.Select(x => x.Phase), Is.EqualTo(new[] { AtlasSupportPhase.Accepted,
                AtlasSupportPhase.Departed, AtlasSupportPhase.Arrived, AtlasSupportPhase.Released }));
            Assert.That(math.distance(trip[2].Position, accepted.Site), Is.LessThanOrEqualTo(12));
            Assert.That(trip.Last().Reason, Is.EqualTo(AtlasTacticalReason.NoThreat));
        }

        [TestCase("lethal", 4)]
        [TestCase("fullHealth", 3)]
        [TestCase("outOfRange", 3)]
        [TestCase("radar", 3)]
        [TestCase("noSpare", 0)]
        [TestCase("homeThreat", 0)]
        public void ABlindCheckAvoidsSendingAWoundedTankAloneThroughVisibleLethalFire(string scenario, int chosen)
        {
            using var g = Reinforcements(second: 111);
            g.Place(g.Units[2], 78, 62);
            g.Place(g.Units[3], 54, 62);
            See(g, 7, 126, 26);
            g.Ai.Update();
            var original = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Accepted);
            Assert.That(original.Actor, Is.EqualTo(3));
            g.Kill(5);
            if (scenario == "noSpare") g.Kill(3);
            g.Step(15);
            g.Place(g.Units[2], 78, 62);
            if (scenario != "fullHealth") g.Manager.SetComponentData(g.Units[2], new Health { Current = 70 });
            if (scenario == "radar")
                g.Manager.SetComponentData(g.Units[7], new TeamIntel
                {
                    Team0 = new IntelEcho { Mask = IntelMask.Radar, Position = new float2(86, 62) }
                });
            else See(g, 7, scenario == "outOfRange" ? 98 : 86, 62);
            if (scenario == "homeThreat") See(g, 8, 22, 26);
            g.Ai.Update();

            var rows = Rows<AtlasSupportEvent>(g).Where(x => x.Kind == AtlasSupportKind.Takeover).ToArray();
            var call = rows.Single(x => x.Phase == AtlasSupportPhase.Requested);
            Assert.That((call.ParentId, call.Needed, call.Role), Is.EqualTo((original.RequestId, 1, TacticalRole.ReconSensor)));
            var reply = rows.Single(x => x.Seat == 0 && x.Phase is AtlasSupportPhase.Accepted or AtlasSupportPhase.Declined);
            Assert.That(reply.Actor, Is.EqualTo(chosen));
            var decisions = Rows<AtlasTacticalDecision>(g);
            Assert.That(decisions.Count(x => x.Task == AtlasTacticalTask.Support), Is.EqualTo(chosen == 0 ? 0 : 1));
            if (chosen == 0)
            {
                Assert.That(reply.Reason, Is.EqualTo(scenario == "noSpare" ?
                    AtlasTacticalReason.RouteRisk : AtlasTacticalReason.HomeThreat));
                Assert.That(reply.Available, Is.Zero);
                return;
            }
            var option = Rows<AtlasTacticalOption>(g).Single(x => x.Task == AtlasTacticalTask.Support &&
                x.Actor == 3 && x.Wave == call.RequestId);
            Assert.That((option.Reason, option.Eligible), Is.EqualTo(scenario == "lethal" ?
                (AtlasTacticalReason.RouteRisk, false) : (AtlasTacticalReason.Ready, true)));
            Assert.That((reply.Available, reply.Retained), Is.EqualTo((scenario == "lethal" ? 1 : 2, 1)));
            var decision = decisions.Single(x => x.Actor == chosen);
            Assert.That(decision.Choice.Observation.Position, Is.EqualTo(original.Site));
            Assert.That(decision.Choice.Observation.UnitId, Is.Zero);
            Assert.That(decision.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(g.Units[chosen - 1])));
        }

        [Test]
        public void RepeatedInterceptionsCloseTheBlindTripWhileAnotherTankIsStillFree()
        {
            using var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 101, 111, 111, 111, 111),
                CombatTestWorld.Funded(1, 18, 6, 101),
                CombatTestWorld.Funded(2, 29, 6, 101),
                CombatTestWorld.Funded(4, 47, 6, 101, 111),
                CombatTestWorld.Funded(5, 47, 12, 101),
                CombatTestWorld.Funded(6, 47, 18, 101)
            }, 52, 24);
            g.EnableAi(17, 0, 1, 2);
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(g.Manager, g.Match);
            g.Place(g.Units[1], 18, 26);
            g.Place(g.Units[2], 30, 22);
            g.Place(g.Units[3], 34, 26);
            g.Place(g.Units[4], 38, 30);
            See(g, 8, 126, 26);
            g.Ai.Update();
            g.Kill(6);
            g.Step(15);
            g.Ai.Update();
            var trip = Rows<AtlasSupportEvent>(g).Single(x => x.Kind == AtlasSupportKind.Takeover &&
                x.Phase == AtlasSupportPhase.Accepted);
            Assert.That(trip.Available, Is.EqualTo(3));
            for (int loss = 0; loss < 2; loss++)
            {
                var member = Rows<AtlasSupportEvent>(g).Single(x => x.RequestId == trip.RequestId &&
                    x.Phase == AtlasSupportPhase.Accepted);
                bool departed = false;
                for (int turn = 0; turn < 8 && !departed; turn++)
                {
                    g.Step(15);
                    g.Ai.Update();
                    departed = Rows<AtlasSupportEvent>(g).Any(x => x.Actor == member.Actor &&
                        x.Phase == AtlasSupportPhase.Departed);
                }
                Assert.That(departed, Is.True, $"成员 {member.Actor} 未能出发。");
                g.Kill((int)member.Actor - 1);
                g.Step(15);
                g.Ai.Update();
                Assert.That(Rows<AtlasSupportEvent>(g).Any(x => x.Actor == member.Actor &&
                    x.Reason == AtlasTacticalReason.Intercepted), Is.True);
            }
            var result = Rows<AtlasSupportEvent>(g).Where(x => x.RequestId == trip.RequestId).ToArray();
            Assert.That(result.Any(x => x.Phase == AtlasSupportPhase.Accepted), Is.False,
                "两名检查防区的成员连续在途中被截，不继续向同一地点逐个增派。");
            Assert.That(result.Single(x => x.Phase == AtlasSupportPhase.Closed).Reason, Is.EqualTo(AtlasTacticalReason.Repelled));
            Assert.That(Rows<AtlasTacticalDecision>(g).Count(x => x.Seat == 0 && x.Task != AtlasTacticalTask.Support), Is.EqualTo(2));
            g.Step(15);
            g.Ai.Update();
            Assert.That(Rows<AtlasSupportEvent>(g).Any(x => x.Kind == AtlasSupportKind.Takeover), Is.False);
        }

        [TestCase(0, 4f, 3u, 8f)]
        [TestCase(11, 4f, 4u, 11f)]
        [TestCase(0, 6f, 4u, 44f / 6f)]
        [TestCase(24, 6f, 0u, 0f)]
        public void ArrivalAndActualFireFollowThePassableRouteAndSpeed(int cutoff, float speed,
            uint chosen, float seconds)
        {
            using var g = Reinforcements(cutoff, speed);
            g.Manager.AddBuffer<ProjectileEvidence>(g.Match);
            // 坦克与目标直线相距 44，突袭车稍远。封住南侧通道后，前者要先向北绕行五格。
            g.Place(g.Units[3], 34, 46);
            g.Place(g.Units[7], 78, 26);
            for (int i = 0; i < g.Units.Length; i++)
            {
                g.Manager.SetComponentData(g.Units[i], new WeaponState { NextFireTick = uint.MaxValue });
                if (i >= 6)
                    g.Manager.SetComponentData(g.Units[i], new LandOrder
                    {
                        HasGoal = true, GoalCell = (int2)math.floor(g.Pose(i).Position / g.Map.CellSize)
                    });
            }
            See(g, 7, 78, 26);
            g.Ai.Update();
            var reply = Rows<AtlasSupportEvent>(g).Single(x => x.Seat == 0);
            var options = Rows<AtlasTacticalOption>(g).Where(x =>
                x.Seat == 0 && x.Task == AtlasTacticalTask.Support && x.Actor != 2).ToArray();
            Assert.That(options.Length, Is.EqualTo(2));
            Assert.That(reply.Actor, Is.EqualTo(chosen));
            if (chosen == 0)
            {
                Assert.That(reply.Reason, Is.EqualTo(AtlasTacticalReason.Unreachable));
                Assert.That(options.All(x => !x.Eligible && x.Reason == AtlasTacticalReason.Unreachable), Is.True);
                return;
            }
            Assert.That(reply.TravelSeconds, Is.EqualTo(seconds).Within(.01f));
            Assert.That(reply.EstimatedTick, Is.EqualTo(reply.Tick + (uint)math.ceil(seconds * MatchState.TickRate)));
            Assert.That(options.Single(x => x.Actor == chosen).Ordinal, Is.EqualTo(reply.Ordinal));
            uint departed = 0, arrived = 0;
            var actor = g.Find(chosen);
            for (int i = 0; i < 900; i++)
            {
                foreach (var row in Rows<AtlasSupportEvent>(g).Where(x => x.Actor == chosen))
                {
                    if (row.Phase == AtlasSupportPhase.Departed) departed = row.Tick;
                    if (row.Phase != AtlasSupportPhase.Arrived) continue;
                    Assert.That(row.Position, Is.EqualTo(g.Pose((int)chosen - 1).Position));
                    Assert.That(math.distance(row.Position, row.Site), Is.LessThanOrEqualTo(12));
                    arrived = row.Tick;
                    g.Manager.SetComponentData(actor, new WeaponState());
                }
                foreach (var order in Rows<AtlasTacticalDecision>(g).Where(x => x.Actor == chosen))
                {
                    Assert.That((order.Task, order.Choice.Wave), Is.EqualTo((AtlasTacticalTask.Support, reply.RequestId)));
                    Assert.That(order.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(actor)));
                }
                g.Step();
                if (Rows<ProjectileEvidence>(g).Any(x => x.Kind == ProjectileEvent.Launch && x.Source == chosen))
                {
                    Assert.That(departed, Is.GreaterThan(reply.Tick));
                    Assert.That(arrived, Is.GreaterThan(departed));
                    return;
                }
                g.Ai.Update();
            }
            Assert.Fail($"受派成员 {chosen} 出发于第 {departed} 刻，抵达于第 {arrived} 刻，未能开火。");
        }
        [Test]
        public void IdenticalPublicFrontsAndVisibleContactsIgnorePrivateOrdersAndHiddenOpponents()
        {
            using var plain = Battle();
            using var altered = Battle();
            foreach (var g in new[] { plain, altered })
            {
                bool variant = g == altered;
                See(g, 7, 82, 66);
                See(g, 8, 126, 26);
                g.Orders.Add(new WorkOrder
                {
                    Id = 90, SeatIndex = 1, Kind = WorkKind.Construction, ProducerId = 4, Status = WorkStatus.Active,
                    Position = variant ? new float2(46, 26) : new float2(74, 34),
                    UnitId = variant ? (ushort)109 : (ushort)108
                });
                StreamingEconomyTests.Assign(g, 3, 90);
                if (variant)
                {
                    g.Economy.ElementAt(1).MassStored = 0;
                    g.Economy.ElementAt(2).EnergyStored = 0;
                    // 迷雾中的敌方建筑实际占住支援路线，当前本队看不见它。
                    Assert.That(g.Catalog.TryGetById(109, out var building), Is.True);
                    g.Manager.SetComponentData(g.Units[10], building.Identity);
                    g.Place(g.Units[10], 54, 26);
                }
                g.Ai.Update();
            }
            CollectionAssert.AreEqual(Rows<AtlasSupportEvent>(plain), Rows<AtlasSupportEvent>(altered));
            CollectionAssert.AreEqual(Rows<AtlasTacticalOption>(plain).Where(x => x.Seat == 0),
                Rows<AtlasTacticalOption>(altered).Where(x => x.Seat == 0));
            CollectionAssert.AreEqual(Rows<AtlasTacticalDecision>(plain).Where(x => x.Seat == 0),
                Rows<AtlasTacticalDecision>(altered).Where(x => x.Seat == 0));
            string[] Feed(CombatTestWorld g) => g.Events.Where(x => x.EventKind == AiEventKind.Support)
                .Select(x => SpectatorFormatters.FormatDoctrineSummary(x)).ToArray();
            CollectionAssert.AreEqual(Feed(plain), Feed(altered));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AVisibleSafeSectorOrAnAnnouncementWithoutPriorKnowledgeCannotStartATrip(bool priorObservation)
        {
            using var g = Battle();
            if (priorObservation) g.Ai.Update();
            g.Kill(5);
            g.Step(15);
            if (priorObservation) g.Place(g.Units[2], 118, 30);
            g.Ai.Update();
            Assert.That(Rows<AtlasSupportEvent>(g).Any(x => x.Kind == AtlasSupportKind.Takeover), Is.False);
            Assert.That(Rows<AtlasTacticalDecision>(g).Any(x => x.Task == AtlasTacticalTask.Support), Is.False);
        }

        [TestCase(82f, 1)]
        [TestCase(110f, 2)]
        public void AnAttackerWithinReachOfTwoAlliesProducesOneCallAtTheSiteAlreadyInRange(float x, int owner)
        {
            using var g = Reinforcements();
            // 一处核心在射程内。另一处还要五秒才能接近，不应把同一名敌人重复算在两处。
            See(g, 7, x, 26);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g);
            var calls = rows.Where(row => row.Phase == AtlasSupportPhase.Requested).ToArray();
            Assert.That(calls.Length, Is.EqualTo(1), "同一目视目标在相邻两席重复制定了两份防守任务。");
            Assert.That(calls[0].Requester, Is.EqualTo(owner));
            Assert.That(rows.Count(row => row.Phase == AtlasSupportPhase.Accepted), Is.EqualTo(1));
        }

        [Test]
        public void CoincidentOpticalObservationsStillCountAsTwoSeparateAttackers()
        {
            using var g = Reinforcements();
            See(g, 7, 82, 26);
            See(g, 8, 82, 26);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g);
            var call = rows.Single(x => x.Phase == AtlasSupportPhase.Requested);
            Assert.That((call.Requester, call.Needed), Is.EqualTo(((byte)1, 2)));
            Assert.That(rows.Where(x => x.Phase == AtlasSupportPhase.Accepted).Select(x => x.Actor),
                Is.EquivalentTo(new uint[] { 3, 4 }));
        }

        [Test]
        public void ARecentlyThreatenedKnownDepositCanBeRecheckedBeforeTheMoreDistantFormerCore()
        {
            using var g = Battle(withDeposit: true);
            g.Place(g.Units[2], 42, 66);
            See(g, 7, 82, 66);
            g.Ai.Update();
            var mine = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Accepted);
            Assert.That(mine.Kind, Is.EqualTo(AtlasSupportKind.Mine));
            g.Kill(3);
            g.Step(15);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g).ToList();
            var tasks = rows.Where(x => x.Kind == AtlasSupportKind.Takeover && x.Phase == AtlasSupportPhase.Requested).ToArray();
            Assert.That(tasks.Length, Is.EqualTo(2), "已知远矿仍值得核实，不能只考虑原核心。");
            var accepted = rows.Single(x => x.Phase == AtlasSupportPhase.Accepted);
            Assert.That((accepted.ParentId, accepted.PreviousOwner, accepted.Site),
                Is.EqualTo((mine.RequestId, mine.Requester, mine.Site)));
            var options = Rows<AtlasTacticalOption>(g).Where(x => x.Actor == accepted.Actor &&
                x.Task == AtlasTacticalTask.Support && x.Eligible).ToArray();
            Assert.That(options.Length, Is.EqualTo(2));
            Assert.That(accepted.TravelSeconds, Is.LessThan(options.Single(x => x.Wave != accepted.RequestId).TravelSeconds));
            Assert.That(rows.Any(x => x.Seat == accepted.Seat && x.Phase == AtlasSupportPhase.Declined &&
                x.Reason == AtlasTacticalReason.OtherFront), Is.True);
            for (int turn = 0; turn < 40 && !rows.Any(x => x.RequestId == accepted.RequestId &&
                x.Phase == AtlasSupportPhase.Closed); turn++)
            {
                g.Step(15);
                g.Ai.Update();
                rows.AddRange(Rows<AtlasSupportEvent>(g));
            }
            var trip = rows.Where(x => x.RequestId == accepted.RequestId && x.Actor == accepted.Actor).ToArray();
            Assert.That(trip.Select(x => x.Phase), Is.EqualTo(new[] { AtlasSupportPhase.Accepted,
                AtlasSupportPhase.Departed, AtlasSupportPhase.Arrived, AtlasSupportPhase.Released }));
            Assert.That(math.distance(trip[2].Position, mine.Site), Is.LessThanOrEqualTo(12));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        public void OnlyAnOpenCoreRequestCanLinkToTheTakeoverWhileTheLastSightingIsBeingChecked(
            bool lostForTooLong, bool currentAirThreat)
        {
            using var g = Reinforcements();
            See(g, 8, 138, 26);
            g.Ai.Update();
            var original = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Requested);
            Assert.That((original.Kind, original.Role), Is.EqualTo((AtlasSupportKind.Core, TacticalRole.DirectFrontline)));

            g.Step(15);
            g.Manager.SetComponentData(g.Units[8], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Radar, Position = new float2(142, 26) }
            });
            if (currentAirThreat) See(g, 9, 126, 26);
            if (lostForTooLong)
            {
                var state = g.State;
                state.Tick = 15 * MatchState.TickRate;
                g.Manager.SetComponentData(g.Match, state);
            }
            g.Ai.Update();
            var prior = Rows<AtlasSupportEvent>(g);
            int expected;
            if (lostForTooLong)
            {
                var end = prior.Single(x => x.Phase == AtlasSupportPhase.Closed);
                Assert.That((end.RequestId, end.Reason), Is.EqualTo((original.RequestId, AtlasTacticalReason.LostContact)));
                expected = 0;
            }
            else
            {
                var check = Rows<AtlasTacticalDecision>(g).Single(x =>
                    x.Task == AtlasTacticalTask.Support && x.Choice.Wave == original.RequestId);
                Assert.That(check.Reason, Is.EqualTo(AtlasTacticalReason.LastSeen));
                Assert.That(check.Choice.Observation.UnitId, Is.Zero);
                expected = currentAirThreat
                    ? prior.Single(x => x.Phase == AtlasSupportPhase.Requested && x.Role == TacticalRole.AAInterceptor).RequestId
                    : original.RequestId;
            }

            g.Kill(5);
            g.Step(15);
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g);
            var takeover = rows.Single(x => x.Phase == AtlasSupportPhase.Requested && x.Kind == AtlasSupportKind.Takeover);
            Assert.That(takeover.ParentId, Is.EqualTo(expected), "尚在回查最后目视地点的核心请求也应当保留来源。");
            Assert.That((takeover.Site, takeover.PreviousOwner), Is.EqualTo((original.Site, original.Requester)));
            Assert.That(takeover.RequestId, Is.Not.EqualTo(original.RequestId));
            Assert.That(rows.Where(x => x.Kind == AtlasSupportKind.Takeover).All(x => x.ParentId == expected), Is.True);
            if (!lostForTooLong)
            {
                var closed = rows.Single(x => x.RequestId == original.RequestId && x.Phase == AtlasSupportPhase.Closed);
                Assert.That((closed.Role, closed.Reason), Is.EqualTo((original.Role, AtlasTacticalReason.RequesterEliminated)));
            }
            var announcement = g.Events.Single(x => x.EventKind == AiEventKind.Support && x.Wave == takeover.RequestId &&
                x.Route == (int)AtlasSupportPhase.Requested);
            Assert.That(announcement.Support.ParentId, Is.EqualTo(expected));
            Assert.That(announcement.IntelMask, Is.EqualTo(IntelMask.None));
            Assert.That(announcement.IntelPosition, Is.EqualTo(original.Site));
            Assert.That(announcement.HistoricalIntel, Is.True);
        }

        [Test]
        public void AChangeInTakeoverDutyIsAnnouncedBeforeTheNewAssignmentWithoutRenewingTheCall()
        {
            using var g = Reinforcements(second: 105);
            See(g, 7, 126, 26);
            g.Ai.Update();
            var previous = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Requested);
            g.Kill(5);
            g.Step(15);
            g.Ai.Update();
            var first = Rows<AtlasSupportEvent>(g);
            var call = first.Single(x => x.Phase == AtlasSupportPhase.Requested && x.Kind == AtlasSupportKind.Takeover);
            Assert.That((call.ParentId, call.Role), Is.EqualTo((previous.RequestId, TacticalRole.ReconSensor)));
            Assert.That(first.Any(x => x.Phase == AtlasSupportPhase.Updated), Is.False);
            var scout = first.Single(x => x.RequestId == call.RequestId && x.Phase == AtlasSupportPhase.Accepted);

            void CheckChange(TacticalRole role, bool visible)
            {
                var changes = Rows<AtlasSupportEvent>(g).Where(x => x.RequestId == call.RequestId).ToArray();
                Assert.That(changes.Count(x => x.Phase == AtlasSupportPhase.Updated), Is.EqualTo(1),
                    "接替任务改变职责时，本队应当收到一次公开变更。");
                var change = changes.First();
                Assert.That((change.Phase, change.Kind, change.Role, change.Tick),
                    Is.EqualTo((AtlasSupportPhase.Updated, call.Kind, role, g.State.Tick + 1)));
                Assert.That((change.Requester, change.Seat, change.PreviousOwner, change.ParentId, change.Site),
                    Is.EqualTo((call.Requester, call.Requester, previous.Requester, previous.RequestId, previous.Site)));
                Assert.That((change.Needed, change.OpenedTick, change.ExpiresTick, change.Actor, change.Ordinal),
                    Is.EqualTo((call.Needed, call.OpenedTick, call.ExpiresTick, 0u, -1)));
                var evt = g.Events.Single(e => e.Tick == change.Tick && e.EventKind == AiEventKind.Support &&
                    e.Wave == call.RequestId && e.Route == (int)AtlasSupportPhase.Updated);
                Assert.That((evt.TeamIndex, evt.SeatIndex, evt.Role, evt.Support.ParentId, evt.Support.ExpiresTick),
                    Is.EqualTo((call.Team, call.Requester, role, previous.RequestId, call.ExpiresTick)));
                Assert.That(evt.HistoricalIntel, Is.EqualTo(!visible));
                Assert.That(evt.IntelMask, Is.EqualTo(visible ? IntelMask.Optical : IntelMask.None));
                Assert.That(evt.ObservedTick, Is.EqualTo(visible ? g.State.Tick : call.PositionTick));
                Assert.That(evt.IntelPosition, Is.EqualTo(visible ? new float2(126, 26) : call.Site));
                Assert.That(SpectatorFormatters.FormatDoctrineSummary(evt),
                    Does.Contain("Updated").And.Contain(visible ? "Visual" : "Known sector"));
            }

            g.Step(15);
            See(g, 7, 126, 26);
            g.Ai.Update();
            CheckChange(TacticalRole.DirectFrontline, true);
            var frontline = Rows<AtlasSupportEvent>(g).Single(x => x.RequestId == call.RequestId &&
                x.Phase == AtlasSupportPhase.Accepted);
            Assert.That(frontline.Actor, Is.Not.EqualTo(scout.Actor));
            Assert.That(frontline.Role, Is.EqualTo(TacticalRole.DirectFrontline));
            g.Step(15);
            See(g, 7, 127, 26);
            g.Ai.Update();
            Assert.That(Rows<AtlasSupportEvent>(g).Any(x => x.Phase == AtlasSupportPhase.Updated), Is.False);
            g.Step(15);
            See(g, 9, 126, 26);
            g.Ai.Update();
            CheckChange(TacticalRole.AAInterceptor, true);

            // 只剩回波时，检查上轮的友军防区，不公布匿名信号背后的兵种或真实坐标。
            g.Step(15);
            g.Manager.SetComponentData(g.Units[9], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Radar, Position = new float2(142, 26) }
            });
            g.Ai.Update();
            CheckChange(TacticalRole.ReconSensor, false);
            var state = g.State;
            state.Tick = call.ExpiresTick - 1;
            g.Manager.SetComponentData(g.Match, state);
            See(g, 7, 126, 26);
            g.Ai.Update();
            var end = Rows<AtlasSupportEvent>(g).Where(x => x.RequestId == call.RequestId).ToArray();
            Assert.That(end.Any(x => x.Phase == AtlasSupportPhase.Updated), Is.False);
            Assert.That(end.Single(x => x.Phase == AtlasSupportPhase.Closed).Reason, Is.EqualTo(AtlasTacticalReason.Expired));
            Assert.That(g.Events.Single(x => x.EventKind == AiEventKind.Support && x.Wave == call.RequestId &&
                x.Route == (int)AtlasSupportPhase.Requested).Role, Is.EqualTo(TacticalRole.ReconSensor));
        }

        [TestCase("unconfirmed", true)]
        [TestCase("safe", false)]
        [TestCase("rechecked", false)]
        [TestCase("noDeposit", false)]
        [TestCase("destroyed", false)]
        [TestCase("visible", false)]
        [TestCase("expired", false)]
        public void AnUnconfirmedMineAlertCanPromptANewVisitAfterTheOriginalOwnerFalls(string scenario, bool expected)
        {
            using var g = Battle(withDeposit: scenario != "noDeposit");
            g.Place(g.Units[2], 42, 66);
            See(g, 7, 98, 66);
            See(g, 8, 22, 26);
            g.Ai.Update();
            var first = Rows<AtlasSupportEvent>(g);
            var old = first.Single(x => x.Kind == AtlasSupportKind.Mine && x.Phase == AtlasSupportPhase.Requested);
            Assert.That(first.Single(x => x.RequestId == old.RequestId && x.Seat == 0).Reason,
                Is.EqualTo(AtlasTacticalReason.HomeThreat));

            // 本席忙于自保，未能派人。只有确认敌人不在原处，才能把这次求援当作安全解除。
            if (scenario != "rechecked") g.Kill(7);
            g.Kill(8);
            g.Step(15);
            if (scenario == "safe") g.Place(g.Units[1], 98, 66);
            var state = g.State;
            state.Tick = 15 * MatchState.TickRate;
            g.Manager.SetComponentData(g.Match, state);
            g.Ai.Update();
            var end = Rows<AtlasSupportEvent>(g).Single(x => x.RequestId == old.RequestId && x.Phase == AtlasSupportPhase.Closed);
            Assert.That(end.Reason, Is.EqualTo(scenario == "safe" ? AtlasTacticalReason.NoThreat : AtlasTacticalReason.LostContact));

            if (scenario == "destroyed") g.Kill(4);
            g.Step(15);
            g.Place(g.Units[1], 18, 26);
            g.Place(g.Units[2], 42, 66);
            if (scenario == "rechecked") See(g, 7, 98, 66);
            g.Ai.Update();
            if (scenario == "rechecked")
            {
                var fresh = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Requested);
                Assert.That((fresh.Kind, fresh.Site), Is.EqualTo((AtlasSupportKind.Mine, old.Site)));
                g.Kill(7);
                g.Step(15);
                g.Place(g.Units[1], 98, 66);
                g.Ai.Update();
                var resolved = Rows<AtlasSupportEvent>(g).Single(x => x.RequestId == fresh.RequestId &&
                    x.Phase == AtlasSupportPhase.Closed);
                Assert.That(resolved.Reason, Is.EqualTo(AtlasTacticalReason.NoThreat));
                g.Place(g.Units[1], 18, 26);
            }
            g.Kill(3);
            g.Step(15);
            if (scenario == "visible") g.Place(g.Units[2], 70, 66);
            if (scenario == "expired")
            {
                state = g.State;
                state.Tick = old.ExpiresTick - 1;
                g.Manager.SetComponentData(g.Match, state);
            }
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g).ToList();
            var tasks = rows.Where(x => x.Kind == AtlasSupportKind.Takeover &&
                x.Phase == AtlasSupportPhase.Requested && x.Site.Equals(old.Site)).ToArray();
            Assert.That(tasks.Length, Is.EqualTo(expected ? 1 : 0));
            if (!expected) return;
            var check = tasks.Single();
            Assert.That((check.ParentId, check.PreviousOwner, check.Role),
                Is.EqualTo((old.RequestId, old.Requester, TacticalRole.ReconSensor)));
            Assert.That(check.ExpiresTick, Is.EqualTo(check.Tick + AtlasSupport.LifetimeTicks));
            var member = rows.Single(x => x.Phase == AtlasSupportPhase.Accepted && x.RequestId == check.RequestId);
            var decision = Rows<AtlasTacticalDecision>(g).Single(x => x.Actor == member.Actor);
            var target = decision.Choice.Observation;
            Assert.That((target.History, target.Position, target.UnitId, target.Mask),
                Is.EqualTo((true, old.Site, (ushort)0, IntelMask.None)));
            Assert.That(decision.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(g.Units[2])));
            for (int turn = 0; turn < 40 && !rows.Any(x => x.RequestId == check.RequestId &&
                x.Phase == AtlasSupportPhase.Closed); turn++)
            {
                g.Step(15);
                g.Ai.Update();
                rows.AddRange(Rows<AtlasSupportEvent>(g));
            }
            var trip = rows.Where(x => x.RequestId == check.RequestId && x.Actor == member.Actor).ToArray();
            Assert.That(trip.Select(x => x.Phase), Is.EqualTo(new[] { AtlasSupportPhase.Accepted,
                AtlasSupportPhase.Departed, AtlasSupportPhase.Arrived, AtlasSupportPhase.Released }));
            Assert.That(math.distance(trip[2].Position, old.Site), Is.LessThanOrEqualTo(12));
            Assert.That(trip.Last().Reason, Is.EqualTo(AtlasTacticalReason.NoThreat));
        }

        [TestCase("arrived", true)]
        [TestCase("onSite", true)]
        [TestCase("stillVisible", false)]
        [TestCase("noArrival", false)]
        [TestCase("noRequest", false)]
        [TestCase("noDeposit", false)]
        [TestCase("expired", false)]
        [TestCase("destroyed", false)]
        public void OnlyARecentDefenceOfTheSameLostMineCanStartAFreshCheck(string scenario, bool expected)
        {
            using var g = Battle(withDeposit: scenario != "noDeposit");
            g.Place(g.Units[2], scenario == "onSite" ? 70 : 42, 66);
            if (scenario != "noRequest") See(g, 7, 82, 66);
            g.Ai.Update();
            var first = Rows<AtlasSupportEvent>(g);
            var old = first.SingleOrDefault(x => x.Phase == AtlasSupportPhase.Requested);
            if (scenario != "noRequest")
            {
                Assert.That(old.Kind, Is.EqualTo(AtlasSupportKind.Mine));
                Assert.That(first.Single(x => x.Phase == AtlasSupportPhase.Accepted).Actor, Is.EqualTo(3u));
                Assert.That(first.Any(x => x.Phase == AtlasSupportPhase.OnSite), Is.EqualTo(scenario == "onSite"));
            }
            g.Kill(7);
            g.Step(15);
            if (scenario != "noArrival") g.Place(g.Units[2], 78, 66);
            else g.Place(g.Units[1], 86, 66);
            g.Ai.Update();
            var ended = Rows<AtlasSupportEvent>(g);
            if (scenario != "noRequest")
            {
                var end = ended.Single(x => x.Phase == AtlasSupportPhase.Closed);
                Assert.That((end.RequestId, end.Reason), Is.EqualTo((old.RequestId, AtlasTacticalReason.NoThreat)));
                Assert.That(ended.Any(x => x.Phase == AtlasSupportPhase.Arrived),
                    Is.EqualTo(scenario != "onSite" && scenario != "noArrival"));
            }

            // 求援已经结束。原采矿机仍在时队友撤回，原席又值守了一轮。
            if (scenario == "destroyed") g.Kill(4);
            g.Step(15);
            g.Place(g.Units[1], 18, 26);
            g.Place(g.Units[2], 42, 66);
            g.Ai.Update();
            Assert.That(Rows<AtlasSupportEvent>(g).Any(x => x.Kind == AtlasSupportKind.Takeover), Is.False);
            g.Kill(3);
            g.Step(15);
            if (scenario == "stillVisible") g.Place(g.Units[2], 70, 66);
            if (scenario == "expired")
            {
                var state = g.State;
                state.Tick = old.ExpiresTick - 1;
                g.Manager.SetComponentData(g.Match, state);
            }
            g.Ai.Update();
            var rows = Rows<AtlasSupportEvent>(g);
            var tasks = rows.Where(x => x.Kind == AtlasSupportKind.Takeover &&
                x.Phase == AtlasSupportPhase.Requested).ToArray();
            Assert.That(tasks.Count(x => x.Site.Equals(new float2(74, 26))), Is.EqualTo(1));
            var mine = tasks.Where(x => x.Site.Equals(new float2(74, 66))).ToArray();
            Assert.That(mine.Length, Is.EqualTo(expected ? 1 : 0), "曾经守住的矿区失去视野时，应允许另行察看。");
            if (!expected) return;
            var check = mine.Single();
            Assert.That((check.PreviousOwner, check.ParentId, check.Site, check.Role),
                Is.EqualTo((old.Requester, old.RequestId, old.Site, TacticalRole.ReconSensor)));
            Assert.That(check.Requester, Is.Not.EqualTo(old.Requester));
            Assert.That(check.OpenedTick, Is.EqualTo(g.State.Tick + 1));
            Assert.That(check.ExpiresTick, Is.EqualTo(check.OpenedTick + AtlasSupport.LifetimeTicks));
            Assert.That(rows.Any(x => x.RequestId == old.RequestId || x.Seat == old.Requester), Is.False);
            Assert.That(rows.Single(x => x.Phase == AtlasSupportPhase.Accepted).RequestId, Is.EqualTo(check.RequestId));
            Assert.That(rows.Any(x => x.Phase == AtlasSupportPhase.Arrived || x.Phase == AtlasSupportPhase.OnSite), Is.False);
            var announcement = g.Events.Single(x => x.EventKind == AiEventKind.Support &&
                x.Wave == check.RequestId && x.Route == (int)AtlasSupportPhase.Requested);
            Assert.That((announcement.HistoricalIntel, announcement.IntelMask, announcement.IntelPosition),
                Is.EqualTo((true, IntelMask.None, old.Site)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AnExistingTakeoverOfTheCoreOrAnotherAlertCoversTheOldMinePost(bool renewed)
        {
            using var g = Battle(withDeposit: true);
            if (!renewed) g.Place(g.Units[3], 74, 54); // 指挥核心的接替范围已能覆盖矿点。
            g.Place(g.Units[2], 70, 66);
            See(g, 7, 74, 74);
            g.Ai.Update();
            var old = Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.OnSite);
            Assert.That(old.Kind, Is.EqualTo(AtlasSupportKind.Mine));
            g.Kill(7);
            g.Step(15);
            g.Place(g.Units[2], 74, 70);
            g.Ai.Update();
            Assert.That(Rows<AtlasSupportEvent>(g).Single(x => x.Phase == AtlasSupportPhase.Closed).Reason,
                Is.EqualTo(AtlasTacticalReason.NoThreat));
            g.Step(15);
            g.Place(g.Units[2], 42, 66);
            if (renewed) See(g, 8, 74, 74);
            g.Ai.Update();
            var current = Rows<AtlasSupportEvent>(g).SingleOrDefault(x => x.Phase == AtlasSupportPhase.Requested);
            if (renewed)
            {
                Assert.That(current.Kind, Is.EqualTo(AtlasSupportKind.Mine));
                Assert.That(current.RequestId, Is.GreaterThan(old.RequestId));
            }
            g.Kill(3);
            g.Step(15);
            g.Ai.Update();
            var tasks = Rows<AtlasSupportEvent>(g).Where(x => x.Kind == AtlasSupportKind.Takeover &&
                x.Phase == AtlasSupportPhase.Requested).ToArray();
            Assert.That(tasks.Length, Is.EqualTo(renewed ? 2 : 1));
            Assert.That(tasks.Any(x => x.ParentId == old.RequestId), Is.False);
            if (renewed) Assert.That(tasks.Single(x => x.Site.Equals(old.Site)).ParentId, Is.EqualTo(current.RequestId));
            else Assert.That(tasks.Single().Site, Is.EqualTo(new float2(74, 54)));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ACheckContinuesAroundTheObstacleAfterCrossingTheEdgeOfItsSector(bool onSite)
        {
            using var g = Battle(detour: true);
            g.Ai.Update();
            g.Kill(5);
            g.Step(15);
            g.Place(g.Units[2], 118, onSite ? 38 : 42);
            g.Ai.Update();
            var events = Rows<AtlasSupportEvent>(g).ToList();
            var accepted = events.Single(e => e.Phase == AtlasSupportPhase.Accepted);
            Assert.That((accepted.Actor, accepted.Kind, accepted.Role),
                Is.EqualTo((3u, AtlasSupportKind.Takeover, TacticalRole.ReconSensor)));
            Assert.That(events.Any(e => e.Phase == AtlasSupportPhase.OnSite), Is.EqualTo(onSite));
            Assert.That(events.Any(e => e.Phase == AtlasSupportPhase.Arrived), Is.False);
            var edge = new int2(29, 9);
            var site = new int2(29, 6);
            Assert.That(accepted.Goal, Is.EqualTo(edge));
            AtlasTacticalDecision Decision() => Rows<AtlasTacticalDecision>(g).Single(d => d.Actor == accepted.Actor);
            void Next()
            {
                g.Step(15);
                g.Ai.Update();
                events.AddRange(Rows<AtlasSupportEvent>(g));
            }

            if (!onSite)
            {
                Next();
                Assert.That(math.distance(g.Pose(2).Position, accepted.Site), Is.GreaterThan(12));
                Assert.That(events.Any(e => e.Phase == AtlasSupportPhase.Arrived), Is.False);
                Assert.That(Decision().Choice.Goal, Is.EqualTo(edge));
            }
            Next();
            Assert.That(math.distance(g.Pose(2).Position, accepted.Site), Is.EqualTo(12).Within(0.001f));
            Assert.That(events.Count(e => e.Phase == AtlasSupportPhase.Arrived), Is.EqualTo(onSite ? 0 : 1));
            Assert.That(Decision().Choice.Goal, Is.EqualTo(site));

            // 正前方是深水，坦克沿边界横移半格后短暂离开防区，仍看不清原地点。
            Next();
            Assert.That(math.abs(g.Pose(2).Position.x - accepted.Site.x), Is.EqualTo(2).Within(0.001f));
            Assert.That(math.distance(g.Pose(2).Position, accepted.Site), Is.GreaterThan(12));
            var outside = Decision();
            Assert.That((outside.Choice.Wave, outside.Reason), Is.EqualTo((accepted.RequestId, AtlasTacticalReason.LastSeen)));
            Assert.That(outside.Choice.Goal, Is.EqualTo(site), "已到场的坦克绕行时应继续察看防区，不能折返边缘。");
            Assert.That(g.Manager.GetComponentData<LandOrder>(g.Units[2]).GoalCell, Is.EqualTo(site));
            for (int i = 0; i < 16 && !events.Any(e => e.Phase == AtlasSupportPhase.Closed); i++) Next();
            Assert.That(events.Single(e => e.Phase == AtlasSupportPhase.Closed).Reason, Is.EqualTo(AtlasTacticalReason.NoThreat));
            Assert.That(math.distance(g.Pose(2).Position, accepted.Site), Is.LessThanOrEqualTo(10));
            Assert.That(events.Count(e => e.Phase == AtlasSupportPhase.Arrived), Is.EqualTo(onSite ? 0 : 1));
            Assert.That(events.Count(e => e.Phase == AtlasSupportPhase.Released), Is.EqualTo(1));
            Assert.That(Decision().Task, Is.Not.EqualTo(AtlasTacticalTask.Support));
        }
    }
}

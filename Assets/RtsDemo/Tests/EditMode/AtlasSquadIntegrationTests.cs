using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSquadIntegrationTests
    {
        const float RallySeconds = 3;

        sealed class Observer : IFactionDoctrine
        {
            public Faction Faction => Faction.Atlas;
            public AtlasTeamObservation Team;
            public AtlasSquadSnapshot Current, Relaxed;
            public float DirectFlightSeconds;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                Team = AtlasTeamObservation.Capture(context, 4, Team);
                var previous = Current;
                Current = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, RallySeconds), previous);
                // 放宽时限只作同期对照，下一次决策仍沿用原时限下的分队。
                Relaxed = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, 60), previous);
                var fighter = context.Allies.First(u => u.Definition.Identity.Domain == CombatDomain.Air);
                DirectFlightSeconds = 8f / fighter.Definition.Combat.MoveSpeed;
            }
        }

        [Test]
        public void SharedObservationTracksRiverRoutesAndInvalidatesReplacedOrders()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 21, 3, 175, 111),
                CombatTestWorld.Funded(4, 2, 3, 175, 111, 111, 131, 131)
            }, 24, 16, (x, y) => new MapCell(x == 10 && y >= 2
                ? ElevationTier.Seabed : ElevationTier.Plains));
            var observer = new Observer();
            world.EnableAi(73, 4);
            world.Ai.Registry.Register(observer);
            uint Id(int index) => world.Manager.GetComponentData<SimId>(world.Units[index]).Value;
            var tanks = new[] { Id(3), Id(4) };
            var fighters = new[] { Id(5), Id(6) };

            AtlasSquadSnapshot Observe(float secondTankX)
            {
                world.Step(15);
                world.Place(world.Units[3], 38, 26);
                world.Place(world.Units[4], secondTankX, 26);
                world.Place(world.Units[5], 38, 26);
                world.Place(world.Units[6], 46, 26);
                world.Ai.Update();

                var team = observer.Team;
                var snapshot = observer.Current;
                Assert.AreEqual(4, team.Seat);
                Assert.AreEqual(1, team.Team);
                Assert.AreEqual(world.State.Tick + 1, team.Tick);
                Assert.AreEqual(team.Seat, snapshot.Seat);
                Assert.AreEqual(team.Tick, snapshot.Tick);
                var members = snapshot.Squads.Concat(snapshot.Independent).SelectMany(s => s.Members).ToArray();
                CollectionAssert.AreEquivalent(new[]
                {
                    (tanks[0], new float2(38, 26)), (tanks[1], new float2(secondTankX, 26)),
                    (fighters[0], new float2(38, 26)), (fighters[1], new float2(46, 26))
                }, members.Select(m => (m.Id, m.Position)));
                CollectionAssert.AreEquivalent(new[] { Id(2) }, snapshot.Excluded.Select(e => e.Id));
                Assert.AreEqual(members.Length, team.CombatCount);
                CollectionAssert.AreEqual(Enumerable.Range(0, team.RoleCounts.Count)
                    .Select(role => members.Count(m => (int)m.Primary == role)), team.RoleCounts);

                var flight = snapshot.Squads.Single(s => s.Primary == TacticalRole.AAInterceptor);
                CollectionAssert.AreEquivalent(fighters, flight.Members.Select(m => m.Id));
                Assert.That(flight.SupportSeconds, Is.EqualTo(observer.DirectFlightSeconds).Within(0.0001f));
                foreach (var squad in snapshot.Squads)
                {
                    Assert.AreEqual(team.Seat, squad.Key.Seat);
                    foreach (var member in squad.Members)
                        Assert.IsTrue(snapshot.CanReceive(squad.Key, member.Id, true));
                }
                return snapshot;
            }

            AtlasSquad TankPair(AtlasSquadSnapshot snapshot)
            {
                var pair = snapshot.Squads.Single(s => s.Primary == TacticalRole.DirectFrontline);
                CollectionAssert.AreEquivalent(tanks, pair.Members.Select(m => m.Id));
                Assert.AreEqual(new float2(38, 26), pair.Anchor);
                return pair;
            }

            // 两车始终相距两个格子。第二辆换到东岸后，必须绕过河流端点才能集合。
            var original = TankPair(Observe(30));
            Assert.LessOrEqual(original.SupportSeconds, RallySeconds);
            var split = Observe(46);
            var singles = split.Squads.Where(s => s.Primary == TacticalRole.DirectFrontline).ToArray();
            Assert.AreEqual(2, singles.Length);
            CollectionAssert.AreEquivalent(tanks, singles.Select(s => s.Members.Single().Id));
            Assert.AreEqual(split.Tick, observer.Relaxed.Tick);
            Assert.AreEqual(split.Seat, observer.Relaxed.Seat);
            Assert.Greater(TankPair(observer.Relaxed).SupportSeconds, RallySeconds);
            foreach (uint id in tanks)
                Assert.IsFalse(split.CanReceive(original.Key, id, true));

            var reunited = Observe(30);
            var restored = TankPair(reunited);
            Assert.AreEqual(original.Key.Leader, restored.Key.Leader);
            foreach (uint id in tanks)
                Assert.IsFalse(reunited.CanReceive(original.Key, id, true));
            foreach (var single in singles)
                Assert.IsFalse(reunited.CanReceive(single.Key, single.Members[0].Id, true));
        }
    }
}

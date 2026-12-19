using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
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

        [Test]
        public void GroundForcePassesIncompatibleContactAndWinsAfterAllyEliminated()
        {
            CollectionAssert.AreEqual(Trace(false), Trace(true));

            static List<(uint tick, float2 scout, float2 main, uint actor, int2 goal, AiObjectiveKind task)> Trace(bool reverse)
            {
                using var world = new CombatTestWorld(new[]
                {
                    Force(0, 2, 3, 101, 113, 112, 112), Force(1, 2, 12, 201),
                    Force(4, 36, 3, 201, 205), Force(5, 31, 3, 201)
                }, width: 40, height: 16, reverseAllocation: reverse, configure: unit =>
                {
                    if (unit.UnitId == 205) unit.Combat.MoveSpeed = 0;
                });
                world.Place(world.Units[6], 18, 18); // Visible but cannot be attacked by this ground force.
                world.EnableAi(42, 0);
                Advance(world, 30);
                world.Kill(4);
                var trace = new List<(uint, float2, float2, uint, int2, AiObjectiveKind)>();
                while (!world.State.Finished && world.State.Tick < 1500)
                {
                    Advance(world, 15);
                    trace.Add((world.State.Tick, world.Pose(1).Position, world.Pose(2).Position, 0, default, default));
                }
                foreach (var order in world.Events.Where(e => e.EventKind == AiEventKind.ObjectiveAssigned))
                    trace.Add((order.Tick, default, default, order.ActorSimId, order.TargetCell, order.Objective));
                var seats = world.Manager.GetBuffer<SeatState>(world.Match);
                Assert.That(world.State.Finished, Is.True, $"Scout {world.Pose(1).Position}, main {world.Pose(2).Position}");
                Assert.That(world.State.WinningTeam, Is.Zero);
                Assert.That(seats[1].EliminationTick, Is.Positive);
                Assert.That(seats[3].EliminationTick, Is.GreaterThan(seats[1].EliminationTick));
                Assert.That(seats[2].EliminationTick, Is.EqualTo(world.State.Tick));
                Assert.That(seats[2].EliminationTick, Is.GreaterThan(seats[3].EliminationTick));
                TestContext.WriteLine($"Eliminations: {seats[1].EliminationTick}, {seats[3].EliminationTick}, {seats[2].EliminationTick}");
                return trace;
            }
        }

        [Test]
        public void OnlyScoutInvestigatesAnonymousEchoAndIdentityLossEndsAssault()
        {
            CollectionAssert.AreEqual(Trace(false), Trace(true));

            static List<(uint, float2, float2, int2, int2)> Trace(bool core)
            {
                // Swap a Prime Core with a generator outside optical range.
                using var world = new CombatTestWorld(new[]
                {
                    Force(0, 2, 3, 101, 113, 112), Force(4, 32, 12, 201, 209)
                }, width: 40, height: 16);
                int index = core ? 3 : 4;
                world.Place(world.Units[1], 14, 14);
                world.Place(world.Units[2], 14, 18);
                world.Place(world.Units[index], 10, 38);
                world.EnableAi(42, 0);
                var trace = new List<(uint, float2, float2, int2, int2)>();
                int2 Goal(int i) => world.Manager.GetComponentData<LandOrder>(world.Units[i]).GoalCell;
                IntelMask Seen() => world.Manager.GetComponentData<TeamIntel>(world.Units[index]).Team0.Mask;
                for (int i = 0; i < 45; i++)
                {
                    world.StepAiFull();
                    Assert.That(Seen(), Is.EqualTo(IntelMask.Radar));
                    trace.Add((world.State.Tick, world.Pose(1).Position, world.Pose(2).Position, Goal(1), Goal(2)));
                }
                Assert.That(world.Events.Any(e => e.Objective == AiObjectiveKind.Assault), Is.False);
                Assert.That(world.Pose(1).Position.y, Is.GreaterThan(16));
                Assert.That(world.Pose(2).Position.x, Is.GreaterThan(20));
                Advance(world, 60);
                Assert.That(Seen().HasFlag(IntelMask.Optical));
                Assert.That(world.Events.Any(e => e.ActorSimId == 3 &&
                    e.Objective == (core ? AiObjectiveKind.Assault : AiObjectiveKind.Raid)));
                world.Place(world.Units[index], 126, 46);
                Advance(world, 90);
                Assert.That(Seen(), Is.EqualTo(IntelMask.None));
                Assert.That(Goal(2).x, Is.GreaterThan(30));
                Assert.That(world.Pose(2).Position.x, Is.GreaterThan(24));
                return trace;
            }
        }

        [Test]
        public void DefenderReachesTheShoreCenterToEngageAnOffshoreIncursion()
        {
            using var world = new CombatTestWorld(new[]
            {
                Force(0, 2, 4, 101, 111), Force(4, 28, 5, 101, 114)
            }, width: 32, height: 12, terrain: (_, y) =>
                new MapCell(y >= 6 ? ElevationTier.Seabed : ElevationTier.Plains), configure: unit =>
            {
                if (unit.UnitId == 111) unit.Weapon.Range = 4.5f;
                else if (unit.UnitId is 101 or 114)
                {
                    unit.Weapon = default;
                    unit.Combat.MoveSpeed = 0;
                }
            });
            world.Place(world.Units[1], 14, 14);
            world.Place(world.Units[3], 14, 26);
            world.StepFull(15);
            world.EnableAi(42, 0);
            for (int i = 0; i < 120 && world.State.NextShotId == 0; i++) world.StepAiFull();
            Assert.That(world.Events.Any(e => e.ActorSimId == 2 && e.Objective == AiObjectiveKind.Defend), Is.True);
            Assert.That(math.distance(world.Pose(1).Position, new float2(14, 26)), Is.LessThanOrEqualTo(4.5f),
                $"Defender {world.Pose(1).Position}, incursion {world.Pose(3).Position}, shots {world.State.NextShotId}");
            Advance(world, 30);
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match, true)[0].TotalDamageDealt, Is.Positive);
        }

        [TestCase(true), TestCase(false)]
        public void GroundScoutInvestigatesOffshoreRadarOnlyWhenTheCoastOffersOpticalRange(bool near)
        {
            using var world = new CombatTestWorld(new[]
            {
                Force(0, 2, 3, 101, 113), Force(4, 3, 9, 301)
            }, width: 40, height: 16, terrain: (_, z) => new MapCell(z >= 6 ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: unit =>
                {
                    if (unit.UnitId != 301) return;
                    unit.Combat.MoveSpeed = 0;
                    unit.Weapon = default;
                });
            // The nearest shore center is z=22. Both targets start within radar range.
            world.Place(world.Units[1], 14, 18);
            world.Place(world.Units[2], 14, near ? 37 : 42);
            world.EnableAi(42, 0);
            Advance(world, 15);
            IntelMask Seen() => world.Manager.GetComponentData<TeamIntel>(world.Units[2]).Team0.Mask;
            Assert.That(Seen(), Is.EqualTo(IntelMask.Radar));
            Assert.That(world.Events.Any(e => e.Objective == AiObjectiveKind.Assault), Is.False);
            Advance(world, 120);
            TestContext.WriteLine($"Scout {world.Pose(1).Position}, target {world.Pose(2).Position}, shots {world.State.NextShotId}.");
            Assert.That(Seen().HasFlag(IntelMask.Optical), Is.EqualTo(near));
            Assert.That(world.Events.Any(e => e.ActorSimId == 2 && e.Objective == AiObjectiveKind.Scout &&
                math.all(e.TargetCell == new int2(3, 5))), Is.EqualTo(near));
            Assert.That(world.Manager.GetBuffer<SeatLedger>(world.Match, true)[0].TotalDamageDealt > 0, Is.EqualTo(near));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void SearchContinuesPastAnUnreachableMirrorUntilItFindsTheCore(bool divided)
        {
            using var world = new CombatTestWorld(new[]
            {
                Force(0, 2, 4, 101, 112), Force(4, 34, 18, 201)
            }, width: 72, height: 52, terrain: (x, _) =>
                new MapCell(divided && x == 36 ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: unit => { if (unit.UnitId == 112) unit.Combat.MoveSpeed = 18; });
            world.Place(world.Units[1], 14, 18);
            world.EnableAi(42, 0);
            Advance(world, 240);
            Assert.That(world.Events.Any(e => e.Objective == AiObjectiveKind.Assault), Is.False);
            Assert.That(world.Pose(1).Position.x, Is.GreaterThan(125));
            if (!divided)
            {
                Assert.That(world.Pose(1).Position.x, Is.GreaterThan(144));
                return;
            }
            Advance(world, 1560);
            Assert.That(world.State.Finished, Is.True, $"Stalled at {world.Pose(1).Position}");
            Assert.That(world.State.WinningTeam, Is.Zero);
            Assert.That(world.Events.Any(e => e.ActorSimId == 2 && e.Objective == AiObjectiveKind.Assault));
            TestContext.WriteLine($"Found and eliminated the core on Tick {world.State.Tick}.");
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ResourceGuardIgnoresBriefDistractionsAndReassignsWhenConstructionOccupiesTheSite(bool isolated)
        {
            var near = new int2(7, 10);
            var far = new int2(14, 8);
            var alternate = new int2(19, 10);
            using var world = new CombatTestWorld(new[]
            {
                Force(0, 2, 3, 101, 113, 112, 109, 109, 109), Force(4, 36, 15, 201)
            }, width: 40, height: 18, deposits: new[] { near, far, alternate }, terrain: (x, z) =>
                new MapCell(isolated && math.cmax(math.abs(new int2(x, z) - near)) == 1
                    ? ElevationTier.Seabed : ElevationTier.Plains));
            world.Place(world.Units[2], 14, 18);
            world.Place(world.Units[4], 58, 30);
            world.Place(world.Units[5], 78, 38);
            world.EnableAi(42, 0);
            Advance(world, 90);
            for (int i = 0; i < 3; i++)
            {
                world.Place(world.Units[3], 22, 42); // Reveal a closer site, then lose vision.
                Advance(world, 15);
                world.Place(world.Units[3], 6, 6);
                Advance(world, 15);
            }
            Advance(world, 210);
            Assert.That(math.distance(world.Pose(2).Position, new float2(58, 34)), Is.LessThan(7));
            Assert.That(world.Events.Count(e => e.ActorSimId == 3 && e.Objective == AiObjectiveKind.Contest), Is.EqualTo(1));
            world.Place(world.Units[3], 22, 42);
            world.Place(world.Units[4], 58, 34); // The original deposit is now occupied.
            Advance(world, 270);
            var target = isolated ? alternate : near;
            Assert.That(math.distance(world.Pose(2).Position, ((float2)target + .5f) * 4), Is.LessThan(7));
        }

        [Test]
        public void ConfirmationChangesTheObjectiveEvenIfTheScoutGuessedTheRightCell()
        {
            using var world = new CombatTestWorld(new[]
            {
                Force(0, 2, 3, 101, 113), Force(4, 17, 3, 201)
            }, width: 20);
            world.Place(world.Units[1], 14, 14);
            world.EnableAi(42, 0);
            Advance(world, 240);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(world.Units[2]).Team0.Mask, Is.EqualTo(IntelMask.Radar));
            var orders = world.Events.Where(e => e.ActorSimId == 2).ToArray();
            Assert.That(orders.Single().Objective, Is.EqualTo(AiObjectiveKind.Scout));
            Advance(world, 120);
            Assert.That(world.Manager.GetComponentData<TeamIntel>(world.Units[2]).Team0.Mask.HasFlag(IntelMask.Optical));
            var assault = world.Events.Single(e => e.ActorSimId == 2 && e.Objective == AiObjectiveKind.Assault);
            Assert.That(assault.TargetCell, Is.EqualTo(orders[0].TargetCell));
            Assert.That(world.Pose(1).Position.x, Is.GreaterThan(60));
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void SonarInvestigationIgnoresDepthAndHiddenEnemyProduction(bool deep, bool extraGenerator)
        {
            CollectionAssert.AreEqual(Trace(false, false), Trace(deep, extraGenerator));

            static List<(uint tick, int actor, float2 position, int2 goal, AiObjectiveKind task)> Trace(bool deep, bool extra)
            {
                ushort diver = deep ? (ushort)120 : (ushort)104;
                // Extra hidden production also shifts all our SimIds by one.
                var enemy = extra ? Force(0, 2, 3, 101, diver, 109) : Force(0, 2, 3, 101, diver);
                using var world = new CombatTestWorld(new[] { enemy, Force(4, 34, 3, 101, 113, 117) },
                    width: 40, height: 12, terrain: (_, z) => new MapCell(z >= 5 ? ElevationTier.Seabed : ElevationTier.Plains),
                    configure: unit =>
                    {
                        if (unit.UnitId != diver) return;
                        unit.Combat.MoveSpeed = 0;
                        unit.Weapon = default;
                    });
                int home = enemy.Loadout.Length;
                world.Place(world.Units[1], 118, 26);
                world.Place(world.Units[home + 1], 134, 14);
                world.Place(world.Units[home + 2], 134, 26);
                world.EnableAi(42, 4);
                var trace = new List<(uint, int, float2, int2, AiObjectiveKind)>();
                for (int i = 0; i < 60; i++)
                {
                    world.StepAiFull();
                    for (int j = 0; j < home; j++)
                        Assert.That(world.Manager.GetComponentData<TeamIntel>(world.Units[j]).Team1.Mask,
                            Is.EqualTo(j == 1 ? IntelMask.Sonar : IntelMask.None));
                    for (int j = 1; j <= 2; j++)
                        trace.Add((world.State.Tick, j, world.Pose(home + j).Position,
                            world.Manager.GetComponentData<LandOrder>(world.Units[home + j]).GoalCell, default));
                }
                foreach (var order in world.Events.Where(e => e.EventKind == AiEventKind.ObjectiveAssigned))
                    trace.Add((order.Tick, (int)order.ActorSimId - home - 1, default, order.TargetCell, order.Objective));
                Assert.That(world.Pose(home + 2).Position.x, Is.LessThan(130));
                Assert.That(world.Events.Any(e => e.ActorSimId == home + 3 && e.Objective == AiObjectiveKind.Scout &&
                    math.all(e.TargetCell == new int2(29, 6))));
                return trace;
            }
        }

        [Test]
        public void SearchingWithIncomeDoesNotRevealTheNextDeposit()
        {
            var home = new int2(2, 6);
            var hidden = new int2(14, 12);
            using var clear = Opening(new[] { home });
            using var extra = Opening(new[] { home, hidden });
            for (int tick = 1; tick <= 120; ++tick)
            {
                clear.StepAiFull();
                extra.StepAiFull();
                Assert.That(extra.Economy[0].MassGeneration, Is.EqualTo(4), $"Tick {tick}");
                Assert.That(extra.Pose(1).Position, Is.EqualTo(clear.Pose(1).Position), $"Tick {tick}");
                Assert.That(extra.Manager.GetComponentData<LandOrder>(extra.Units[1]),
                    Is.EqualTo(clear.Manager.GetComponentData<LandOrder>(clear.Units[1])), $"Tick {tick}");
            }
            Assert.That(extra.Economy[0].TotalMassGenerated, Is.EqualTo(16).Within(.001));
            CollectionAssert.AreEqual(clear.Events, extra.Events);
            CollectionAssert.AreEqual(clear.Orders.AsNativeArray().ToArray(), extra.Orders.AsNativeArray().ToArray());
            DepositExpansionTests.CheckMineMarkers(extra, hidden, false);

            CombatTestWorld Opening(int2[] deposits)
            {
                var seat = CombatTestWorld.Funded(0, 2, 3, 101, 106, 107, 108, 109, 109, 109, 109);
                var world = new CombatTestWorld(new[] { seat, Force(4, 35, 12, 201) },
                    width: 40, height: 16, deposits: deposits);
                world.Place(world.Units[1], 22, 14);
                world.Place(world.Units[2], 10, 26);
                world.EnableAi(42, 0);
                world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Reinforcements });
                return world;
            }
        }

        [Test]
        public void EngineerSearchIgnoresUnseenDepositsAndRestoresIncomeOnDiscovery(
            [Values(AtlasOpeningVersion.LegacyC0, AtlasOpeningVersion.Spectator, AtlasOpeningVersion.Reinforcements)]
            AtlasOpeningVersion version)
        {
            var discovered = new int2(12, 3);
            AiDoctrineEvent[] actions = null;
            var trace = Trace(discovered);
            CollectionAssert.AreEqual(trace, Trace(new int2(6, 10)));
            CollectionAssert.AreEqual(trace, Trace(null));

            List<(float2 position, int2 goal)> Trace(int2? deposit)
            {
                var seat = CombatTestWorld.Funded(0, 2, 3, 101, 106, 108, 109, 109, 109, 109);
                seat.StartingMass = 35;
                using var world = new CombatTestWorld(new[] { seat, Force(4, 29, 12, 201) },
                    width: 32, height: 16, terrain: (x, _) => new MapCell(x == 16 ? ElevationTier.Seabed : ElevationTier.Plains),
                    deposits: deposit.HasValue ? new[] { deposit.Value } : null, configure: unit =>
                    {
                        // Only the extractor is affordable, isolating the engineer's choice.
                        if (version != AtlasOpeningVersion.Reinforcements && unit.UnitId != 107) unit.Combat.MassCost = 100;
                    });
                world.Place(world.Units[1], 22, 14);
                world.EnableAi(42, 0);
                var observer = new DepositExpansionTests.MineObserver();
                world.Ai.Registry.Register(observer);
                world.Manager.AddComponentData(world.Match, new AtlasOpeningPolicy { Version = version });
                var result = new List<(float2, int2)>();
                for (int i = 0; i < 120; i++)
                {
                    world.StepAiFull();
                    result.Add((world.Pose(1).Position, world.Manager.GetComponentData<LandOrder>(world.Units[1]).GoalCell));
                }
                Assert.That(world.Orders.Length, Is.Zero);
                Assert.That(observer.Candidates, Is.Empty);
                actions ??= world.Events;
                CollectionAssert.AreEqual(actions, world.Events);
                if (version != AtlasOpeningVersion.LegacyC0 && deposit.HasValue)
                    DepositExpansionTests.CheckMineMarkers(world, deposit.Value, false);
                if (deposit.HasValue && math.all(deposit.Value == discovered))
                {
                    Advance(world, version == AtlasOpeningVersion.LegacyC0 ? 300 : 1680);
                    Assert.That(world.Economy[0].MassGeneration, Is.EqualTo(4));
                    Assert.That(world.Economy[0].TotalMassGenerated, Is.Positive);
                }
                return result;
            }
        }
    }
}

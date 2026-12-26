using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasTaskForceTests
    {
        static readonly int2 Bank = new(12, 10);
        static readonly int2 River = new(15, 10);
        static readonly int2 East = new(25, 10);

        sealed class Probe : IFactionDoctrine, IAtlasTaskForcePolicy, IAtlasReinforcementPolicy
        {
            readonly AtlasTaskForce force = new();
            AtlasSquadSnapshot snapshot;
            public Faction Faction => Faction.Atlas;
            public AtlasTaskForceFrame Frame;
            public bool Separate, Reinforce, Independent;
            public int2 Goal = East, Ground = Bank, Air = East;
            public AtlasCommandAction Action = AtlasCommandAction.Change;
            public ulong? Replay;
            public bool AirOnly, AirAlreadyMoving;
            public int Detours;
            public int2? GroundGoal;
            public (ulong Version, int2 Goal) Visible;
            public AtlasMarchAuthority? OldLeader;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                if (AirAlreadyMoving && snapshot == null)
                    context.Commands.Move(context.Allies.Single(a => a.Definition.Identity.Domain == CombatDomain.Air),
                        Air, AiObjectiveKind.Defend);
                if (Detours > 0)
                {
                    var tanks = context.Allies.Where(a => a.Definition.Identity.UnitId == 111).OrderBy(a => a.Id);
                    int index = 0;
                    foreach (var tank in tanks)
                        context.Movement[tank.Id] = new MoveProgress
                            { Tick = context.Tick, Detour = index++ < Detours };
                }
                if (Independent)
                    foreach (var actor in context.Allies.Where(a => a.Definition.Combat.MoveSpeed > 0))
                        context.Commands.Move(actor, new int2(14, 10), AiObjectiveKind.Scout);
                snapshot = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, 60), snapshot);
                Frame = force.Decide(context, snapshot, this, this);
            }

            public AtlasTheaterPlan Headquarters(AtlasTeamObservation team, AtlasTheaterView before) =>
                new(before.Version, East, before.Regions.Count == 0 ? new[]
                {
                    new AtlasTheaterRegion(1, East, (East, 4f)),
                    new AtlasTheaterRegion(2, Bank, (Bank, 4f))
                } : null);

            public uint Continue(uint source, AtlasCommandSummary recipient, IReadOnlyList<AtlasTheaterRegion> regions)
                => Separate && recipient.Anchor.x > 40 ? 2u : 1u;

            public int2 Theater(AtlasTheaterRegion region, IReadOnlyList<AtlasCommandSummary> reports,
                AtlasCommandSummary recipient) => region.Target;

            public AtlasTaskForcePlan? Local(int2 assignment, AtlasMarchAuthority authority, AtlasSquad squad,
                AtlasTaskForceLeg previous, IReadOnlyDictionary<uint, (ulong Version, int2 Goal)> missions)
            {
                bool air = squad.Members[0].Domain == CombatDomain.Air;
                missions.TryGetValue(7, out Visible);
                if (Independent || authority.Owner.Commander != 1 || Action == AtlasCommandAction.Keep ||
                    Reinforce && previous != null || AirOnly && !air) return null;
                if (OldLeader.HasValue && OldLeader.Value.Squad.Leader == authority.Squad.Leader)
                    authority = new AtlasMarchAuthority(authority.Tick, authority.Squad, OldLeader.Value.Owner);
                var order = Action == AtlasCommandAction.Cancel
                    ? new AtlasMarchOrder(authority, Action)
                    : new AtlasMarchOrder(authority, Action, air ? Air : Ground,
                        air ? AiObjectiveKind.Defend : AiObjectiveKind.Contest);
                return new AtlasTaskForcePlan(7, Replay ?? Visible.Version, air ? Goal : GroundGoal ?? Goal, order);
            }

            public AtlasCapability? Request(AtlasTheaterRegion region, AtlasTheaterSummary forces, int fireSquads)
                => Reinforce && region.Id == 1 ? AtlasCapability.March : (AtlasCapability?)null;

            public IReadOnlyList<(uint Source, uint Destination)> Allocate(AtlasTheaterView view,
                IReadOnlyDictionary<uint, AtlasCapability> requests) => new[] { (2u, 1u), (2u, 1u) };

            public AtlasSupportOffer Select(uint source, uint destination, AtlasCapability capability,
                IReadOnlyList<AtlasSupportOffer> direct) => direct.Single();

            public bool Release(uint destination, AtlasSupportOffer offer, AtlasSquad squad) =>
                squad.Members[0].Domain == CombatDomain.Air;

            public IReadOnlyList<AtlasFireOrder> GroundFire(AtlasSupportOffer grant, AtlasSquad squad) =>
                throw new AssertionException("本场景没有地点攻击调配。");
        }

        static CombatTestWorld Start(Probe probe)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 29, 3, 175),
                CombatTestWorld.Funded(4, 2, 3, 175, 111, 131)
            }, 32, 20, (x, y) => new MapCell(x == River.x && y >= 2
                ? ElevationTier.Seabed : ElevationTier.Plains));
            world.EnableAi(73, 4);
            world.Ai.Registry.Register(probe);
            world.Step(15);
            world.Place(world.Units[2], 30, 42);
            world.Place(world.Units[3], 46, 42);
            var plane = world.Pose(3);
            plane.HeadingRadians = math.radians(90f);
            world.Manager.SetComponentData(world.Units[3], plane);
            world.Ai.Update();
            return world;
        }

        static AtlasTaskForceFrame Next(CombatTestWorld world, Probe probe)
        {
            world.Step(15);
            world.Ai.Update();
            return probe.Frame;
        }

        static LandOrder Current(CombatTestWorld world, int index) =>
            world.Manager.GetComponentData<LandOrder>(world.Units[index]);

        [Test]
        public void SharedIntentUsesIndependentDomainRoutes()
        {
            var probe = new Probe { Independent = true };
            using var world = Start(probe);
            Assert.AreEqual(2, probe.Frame.Legs.Count);
            Assert.IsTrue(probe.Frame.Legs.All(l => l.After == null && l.Result == AtlasCommandResult.Kept));
            Assert.AreEqual(Current(world, 2).GoalCell, Current(world, 3).GoalCell);

            probe.Independent = false;
            var frame = Next(world, probe);
            var tank = frame.Legs.Single(l => l.After.Domain == CombatDomain.Land);
            var escort = frame.Legs.Single(l => l.After.Domain == CombatDomain.Air);
            Assert.AreEqual(tank.After.Id, escort.After.Id);
            Assert.AreEqual(tank.After.Version, escort.After.Version);
            Assert.AreEqual(AiObjectiveKind.Defend, escort.After.Intent.Objective);
            Assert.AreEqual(AiObjectiveKind.Contest, tank.After.Intent.Objective);
            foreach (var leg in frame.Legs)
            {
                Assert.AreEqual(East, leg.After.Goal);
                Assert.AreEqual(AtlasCommandResult.Changed, leg.Result);
                var applied = leg.March.Value.Execution.Single();
                Assert.AreEqual(leg.Granted.Squad.Leader, applied.Member);
                Assert.AreEqual(leg.After.Intent.Target, applied.After.GoalCell);
            }
            Assert.AreEqual(Bank, Current(world, 2).GoalCell);
            Assert.AreEqual(East, Current(world, 3).GoalCell);
            float start = world.Pose(2).Position.x;
            world.Step(45);
            Assert.Greater(world.Pose(2).Position.x, start);
            Assert.Less(world.Pose(2).Position.x, River.x * 4);
            Assert.Greater(world.Pose(3).Position.x, (River.x + 1) * 4);

            probe.Goal = River;
            var redirected = Next(world, probe);
            Assert.AreEqual(2, redirected.Legs.Count);
            foreach (var leg in redirected.Legs)
            {
                Assert.AreEqual(AtlasCommandResult.Unchanged, leg.March.Value.Result);
                Assert.IsFalse(leg.March.Value.Accepted);
                Assert.AreEqual(River, leg.After.Goal);
                Assert.Greater(leg.After.Version, leg.Before.Version);
                Assert.AreEqual(leg.Before.ExecutedGoal, leg.After.ExecutedGoal);
            }
        }

        [Test]
        public void ReinforcementJoinsOnceAfterAuthorityTransfer()
        {
            var probe = new Probe { Separate = true };
            using var world = Start(probe);
            Assert.AreEqual(1, probe.Frame.Legs.Count(l => l.After != null));
            probe.Reinforce = true;
            var frame = Next(world, probe);
            CollectionAssert.AreEqual(new[] { AtlasCommandResult.Changed, AtlasCommandResult.Duplicate },
                frame.Theater.Reinforcement.Decisions.Select(d => d.Result));
            CollectionAssert.AreEqual(new[] { 1, 1 }, frame.Theater.Before.Regions.Select(r => r.Forces.Strength));
            CollectionAssert.AreEqual(new[] { 2, 0 }, frame.Theater.After.Regions.Select(r => r.Forces.Strength));
            var joined = frame.Legs.Single(l => l.Result == AtlasCommandResult.Changed);
            Assert.AreEqual(2u, joined.March.Value.PreviousOwner.Value.Commander);
            Assert.AreEqual(1u, joined.After.Intent.Authority.Owner.Commander);
            Assert.AreEqual(CombatDomain.Air, joined.After.Domain);
            Assert.AreEqual(2, frame.Legs.Select(l => l.Granted.Squad.Leader).Distinct().Count());
            Assert.IsTrue(frame.Legs.All(l => l.After.Id == joined.After.Id &&
                l.After.Version == joined.After.Version && math.all(l.After.Goal == East)));
            probe.Reinforce = false;
            probe.Action = AtlasCommandAction.Keep;
            Assert.IsTrue(Next(world, probe).Legs.All(l => l.Result == AtlasCommandResult.Kept && l.After == l.Before));

            var moving = new Probe { Separate = true, AirAlreadyMoving = true };
            using var second = Start(moving);
            Assert.IsNull(moving.Frame.Legs.Single(l => l.Granted.Owner.Commander == 2).After);
            moving.Reinforce = true;
            var sameRoute = Next(second, moving).Legs.Single(l => l.Granted.Owner.Commander == 1 &&
                l.March.Value.PreviousOwner.Value.Commander == 2);
            Assert.AreEqual(AtlasCommandResult.Unchanged, sameRoute.Result);
            Assert.AreEqual(sameRoute.Granted.Owner, sameRoute.After.Intent.Authority.Owner);
            Assert.AreEqual(East, sameRoute.After.Goal);
            Assert.AreEqual(East, Current(second, 3).GoalCell);
        }

        [Test]
        public void ChangedMissionRejectsStalePlanAndCanCancel()
        {
            var probe = new Probe();
            using var world = Start(probe);
            ulong original = probe.Frame.Legs.First().After.Version;
            probe.Goal = probe.Air = new int2(3, 15);
            probe.Ground = new int2(5, 15);
            var changed = Next(world, probe);
            Assert.IsTrue(changed.Legs.All(l => l.Result == AtlasCommandResult.Changed &&
                l.After.Version > original && math.all(l.After.Goal == probe.Goal)));
            probe.Replay = original;
            probe.Action = AtlasCommandAction.Cancel;
            var stale = Next(world, probe);
            Assert.AreEqual(2, stale.Legs.Count);
            Assert.IsTrue(stale.Legs.All(l => l.Result == AtlasCommandResult.Stale &&
                l.Request.Value.Order.Authority.Tick == l.Granted.Tick &&
                !l.March.HasValue && l.After == l.Before));
            Assert.AreEqual(probe.Ground, Current(world, 2).GoalCell);
            Assert.AreEqual(probe.Air, Current(world, 3).GoalCell);
            probe.Replay = null;
            var cancelled = Next(world, probe);
            Assert.AreEqual(2, cancelled.Legs.Count);
            Assert.IsTrue(cancelled.Legs.All(l => l.Result == AtlasCommandResult.Cancelled &&
                l.After == null && !l.March.Value.Execution.Single().After.HasGoal));
            Assert.IsFalse(Current(world, 2).HasGoal || Current(world, 3).HasGoal);

            var mixed = new Probe();
            using var second = Start(mixed);
            mixed.Goal = mixed.Ground = mixed.Air = River;
            var split = Next(second, mixed);
            var old = split.Legs.Single(l => l.Result == AtlasCommandResult.InvalidTarget).After;
            mixed.Replay = old.Version;
            mixed.Action = AtlasCommandAction.Cancel;
            Assert.IsTrue(Next(second, mixed).Legs.All(l => l.Result == AtlasCommandResult.Stale));
            mixed.Replay = null;
            var stopped = Next(second, mixed);
            Assert.AreEqual(2, stopped.Legs.Count);
            Assert.IsTrue(stopped.Legs.All(l => l.Result == AtlasCommandResult.Cancelled && l.After == null));
            Assert.IsFalse(Current(second, 2).HasGoal || Current(second, 3).HasGoal);
        }

        [Test]
        public void EscortLossDoesNotOrderRetreat()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var tank = probe.Frame.Legs.Single(l => l.After.Domain == CombatDomain.Land).After;
            Assert.AreEqual(AiObjectiveKind.Defend,
                probe.Frame.Legs.Single(l => l.After.Domain == CombatDomain.Air).After.Intent.Objective);
            world.Kill(3);
            probe.Action = AtlasCommandAction.Keep;
            float start = world.Pose(2).Position.x;
            var remaining = Next(world, probe).Legs.Single();
            Assert.AreSame(tank, remaining.After);
            Assert.IsFalse(remaining.Request.HasValue);
            Assert.AreEqual(AtlasCommandAction.Keep, remaining.March.Value.Request.Action);
            Assert.AreEqual(Bank, Current(world, 2).GoalCell);
            world.Step(15);
            Assert.Greater(world.Pose(2).Position.x, start);

            foreach (bool loss in new[] { true, false })
            {
                var mixed = new Probe();
                using var second = Start(mixed);
                mixed.Goal = mixed.Ground = mixed.Air = River;
                var newer = Next(second, mixed).Legs.Single(l => l.Result == AtlasCommandResult.Changed).After;
                if (loss) second.Kill(3);
                else
                {
                    mixed.AirOnly = true;
                    mixed.Action = AtlasCommandAction.Cancel;
                    Assert.AreEqual(1, Next(second, mixed).Legs.Count(l => l.Result == AtlasCommandResult.Cancelled));
                }
                mixed.Action = AtlasCommandAction.Keep;
                var survivor = Next(second, mixed).Legs.Single(l => l.After != null);
                Assert.AreEqual(East, mixed.Visible.Goal);
                Assert.Greater(mixed.Visible.Version, newer.Version);
                Assert.AreEqual(Bank, survivor.After.ExecutedGoal);
                mixed.AirOnly = false;
                mixed.Replay = survivor.After.Version;
                mixed.Goal = East;
                mixed.Action = AtlasCommandAction.Cancel;
                Assert.AreEqual(AtlasCommandResult.Stale, Next(second, mixed).Legs.Single(l => l.After != null).Result);
                Assert.IsTrue(Current(second, 2).HasGoal);
            }
        }

        [Test]
        public void RejectedLegDoesNotEraseAcceptedMission()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var tank = probe.Frame.Legs.Single(l => l.After.Domain == CombatDomain.Land).After;
            probe.Goal = probe.Ground = probe.Air = River;
            var frame = Next(world, probe);
            var rejected = frame.Legs.Single(l => l.After.Domain == CombatDomain.Land);
            Assert.AreEqual(AtlasCommandResult.InvalidTarget, rejected.Result);
            Assert.AreSame(tank, rejected.After);
            Assert.AreEqual(East, rejected.After.Goal);
            Assert.IsEmpty(rejected.March.Value.Execution);
            Assert.AreEqual(Bank, Current(world, 2).GoalCell);
            var accepted = frame.Legs.Single(l => l.After.Domain == CombatDomain.Air);
            Assert.AreEqual(AtlasCommandResult.Changed, accepted.Result);
            Assert.AreEqual(River, accepted.After.Goal);
            Assert.Greater(accepted.After.Version, rejected.After.Version);
            Assert.AreEqual(River, accepted.March.Value.Execution.Single().After.GoalCell);
            Assert.AreEqual(River, Current(world, 3).GoalCell);
            probe.Action = AtlasCommandAction.Keep;
            var continued = Next(world, probe);
            Assert.AreEqual(2, continued.Legs.Count);
            Assert.IsTrue(continued.Legs.All(l => l.Result == AtlasCommandResult.Kept && l.After == l.Before));

            var conflict = new Probe { Ground = River, GroundGoal = Bank };
            using var second = Start(conflict);
            Assert.AreEqual(AtlasCommandResult.InvalidTarget, conflict.Frame.Legs.First().March.Value.Result);
            Assert.IsNull(conflict.Frame.Legs.First().After);
            Assert.AreEqual(AtlasCommandResult.Changed, conflict.Frame.Legs.Last().Result);
            Assert.AreEqual(East, conflict.Frame.Legs.Last().After.Goal);
            Assert.AreEqual(East, Current(second, 3).GoalCell);
            conflict.Ground = Bank;
            var locked = Next(second, conflict);
            Assert.AreEqual(AtlasCommandResult.Changed, locked.Legs.First().Result);
            Assert.AreEqual(AtlasCommandResult.InvalidTarget, locked.Legs.Last().Result);
            Assert.IsFalse(locked.Legs.Last().March.HasValue);
            Assert.AreSame(locked.Legs.Last().Before, locked.Legs.Last().After);

            // 两辆车从两侧汇入同一条窄路。队长第二次仍指向原绕行点，另一辆拿到新终点。
            var pair = new Probe { Detours = 2, Ground = new int2(8, 15) };
            using var road = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 29, 3, 175),
                CombatTestWorld.Funded(4, 2, 3, 175, 111, 111)
            }, 32, 20, (x, y) => new MapCell(y == 11 && x != 8
                ? ElevationTier.Seabed : ElevationTier.Plains));
            road.EnableAi(73, 4);
            road.Ai.Registry.Register(pair);
            AtlasTaskForceReceipt Approach()
            {
                road.Step(15);
                road.Place(road.Units[2], 30, 42);
                road.Place(road.Units[3], 38, 42);
                road.Ai.Update();
                return pair.Frame.Legs.Single();
            }
            var approach = Approach();
            Assert.AreEqual(AtlasCommandResult.Changed, approach.Result);
            Assert.AreEqual(2, approach.Members.Count);
            Assert.IsTrue(approach.Members.All(m => m.Actual.HasDestination &&
                math.all(m.Actual.GoalCell == new int2(8, 10))));
            pair.Goal = pair.Ground = new int2(8, 16);
            var failed = Approach();
            Assert.AreEqual(AtlasCommandResult.ExecutionRejected, failed.Result);
            Assert.IsTrue(failed.Members.All(m => m.After == m.Before && math.all(m.After.Goal == East)));
            pair.Detours = 1;
            var partial = Approach();
            Assert.AreEqual(AtlasCommandResult.Partial, partial.Result);
            Assert.IsNull(partial.After);
            var leader = partial.Members.Single(m => m.Member == partial.Granted.Squad.Leader);
            var other = partial.Members.Single(m => m.Member != leader.Member);
            Assert.AreSame(leader.Before, leader.After);
            Assert.AreEqual(East, leader.After.Goal);
            Assert.AreEqual(Current(road, 2), leader.Actual);
            Assert.IsTrue(leader.Actual.HasDestination);
            Assert.AreEqual(pair.Goal, other.After.Goal);
            Assert.AreEqual(pair.Ground, other.After.ExecutedGoal);
            Assert.AreEqual(Current(road, 3), other.Actual);
            Assert.Greater(other.After.Version, leader.After.Version);

            pair.OldLeader = partial.Granted;
            var regrouped = Next(road, pair);
            Assert.AreEqual(2, regrouped.Legs.Count);
            var obsolete = regrouped.Legs.Single(l => l.Granted.Squad.Leader == leader.Member);
            Assert.AreEqual(AtlasCommandResult.Stale, obsolete.March.Value.Result);
            Assert.AreSame(leader.After, obsolete.Members.Single().Before);
            Assert.IsNull(obsolete.After);
            var rejoined = regrouped.Legs.Single(l => l.Granted.Squad.Leader == other.Member);
            Assert.AreSame(other.After, rejoined.Members.Single().Before);
            Assert.IsNull(rejoined.Before);
            Assert.AreEqual(AtlasCommandResult.Unchanged, rejoined.March.Value.Result);
            Assert.AreNotEqual(partial.Granted.Owner, rejoined.Granted.Owner);
            Assert.AreEqual(rejoined.Granted.Owner, rejoined.After.Intent.Authority.Owner);
            Assert.AreEqual(pair.Goal, rejoined.After.Goal);
        }
    }
}

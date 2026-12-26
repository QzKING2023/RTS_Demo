using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasReinforcementTests
    {
        static readonly int2 East = new(24, 10);
        static readonly int2 West = new(5, 10);
        static readonly int2 Point = new(20, 10);

        sealed class Probe : IFactionDoctrine, IAtlasTheaterPolicy, IAtlasReinforcementPolicy
        {
            readonly AtlasTheaterMap map = new();
            AtlasSquadSnapshot snapshot;
            public Faction Faction => Faction.Atlas;
            public AtlasTheaterFrame Frame;
            public uint FromReserve = 1;
            public uint Source = 1;
            public (uint Source, uint Destination)? AlsoMarch;
            public uint[] Destinations = Array.Empty<uint>();
            public AtlasCapability Capability;
            public AtlasSupportOffer Replay;
            public AtlasSupportOffer Selected;
            public bool WillRelease = true;
            public (uint Commander, ulong Version)? Obsolete;
            public int2? Move;
            public bool RepeatDetour;
            public Func<AtlasSupportOffer, AtlasFireOrder[]> Fire = _ => Array.Empty<AtlasFireOrder>();

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                if (RepeatDetour)
                {
                    // 先让正式执行器写入绕行点。再次请求同一终点会落在同一绕行点，改令不生效。
                    var gun = context.Allies.Single(u => u.Definition.Identity.UnitId == 123);
                    context.Movement[gun.Id] = new MoveProgress { Tick = context.Tick, Detour = true };
                    context.Commands.Move(gun, East, AiObjectiveKind.Contest);
                    Assert.IsTrue(context.Manager.GetComponentData<LandOrder>(gun.Entity).HasDestination);
                }
                snapshot = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, 60), snapshot);
                Frame = map.Decide(context, snapshot, this, this);
            }

            public AtlasTheaterPlan Headquarters(AtlasTeamObservation team, AtlasTheaterView before) =>
                new(before.Version, East, before.Regions.Count == 0 ? new[]
                {
                    new AtlasTheaterRegion(1, East, (new int2(15, 10), 3f)),
                    new AtlasTheaterRegion(2, West, (West, 3f)),
                    new AtlasTheaterRegion(3, East, (East, 3f))
                } : null);

            public uint Continue(uint source, AtlasCommandSummary recipient,
                IReadOnlyList<AtlasTheaterRegion> regions) => FromReserve;

            public int2 Theater(AtlasTheaterRegion region, IReadOnlyList<AtlasCommandSummary> reports,
                AtlasCommandSummary recipient)
            {
                Assert.AreEqual(recipient.Key, reports.Single().Key);
                return region.Target;
            }

            public IReadOnlyList<AtlasMarchOrder> Local(int2 assignment, AtlasMarchAuthority authority, AtlasSquad squad)
            {
                var orders = new List<AtlasMarchOrder>();
                if (RepeatDetour)
                    orders.Add(new AtlasMarchOrder(authority, AtlasCommandAction.Change, East, AiObjectiveKind.Contest));
                if (Obsolete.HasValue)
                    orders.Add(new AtlasMarchOrder(new AtlasMarchAuthority(authority.Tick, authority.Squad,
                        Obsolete.Value), AtlasCommandAction.Change, West, AiObjectiveKind.Contest));
                orders.Add(Move.HasValue || !squad.Order.HasGoal
                    ? new AtlasMarchOrder(authority, AtlasCommandAction.Change, Move ?? assignment, AiObjectiveKind.Contest)
                    : new AtlasMarchOrder(authority, AtlasCommandAction.Keep));
                return orders;
            }

            public AtlasCapability? Request(AtlasTheaterRegion region, AtlasTheaterSummary forces, int fireSquads) =>
                AlsoMarch?.Destination == region.Id ? AtlasCapability.March :
                    Destinations.Contains(region.Id) ? Capability : (AtlasCapability?)null;

            public IReadOnlyList<(uint Source, uint Destination)> Allocate(AtlasTheaterView view,
                IReadOnlyDictionary<uint, AtlasCapability> requests)
            {
                int available = Capability == AtlasCapability.March
                    ? view.Regions.Single(r => r.Region.Id == Source).Forces.Squads : view.FireSquads[Source];
                Assert.AreEqual(1, available);
                CollectionAssert.AreEquivalent(Destinations, requests.Keys);
                return Destinations.Select(d => (AlsoMarch?.Destination == d ? AlsoMarch.Value.Source : Source, d))
                    .ToArray();
            }

            public AtlasSupportOffer Select(uint source, uint destination, AtlasCapability capability,
                IReadOnlyList<AtlasSupportOffer> direct) => Selected = Replay ?? direct.Single();

            public bool Release(uint destination, AtlasSupportOffer offer, AtlasSquad squad)
            {
                Assert.AreEqual(offer.Report.Key, squad.Key);
                return WillRelease;
            }

            public IReadOnlyList<AtlasFireOrder> GroundFire(AtlasSupportOffer grant, AtlasSquad squad) => Fire(grant);
        }

        static CombatTestWorld Start(Probe probe)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 29, 3, 175),
                CombatTestWorld.Funded(4, 2, 3, 175, 123)
            }, 32, 20);
            world.EnableAi(73, 4);
            world.Ai.Registry.Register(probe);
            world.Step(15);
            world.Place(world.Units[2], 62, 42);
            world.Ai.Update();
            Assert.AreEqual(AtlasCommandResult.Changed, probe.Frame.Receipts.Single().Result);
            Assert.AreEqual(East, Current(world).GoalCell);
            return world;
        }

        static LandOrder Current(CombatTestWorld world) =>
            world.Manager.GetComponentData<LandOrder>(world.Units[2]);

        static AtlasTheaterFrame Next(CombatTestWorld world, Probe probe, params uint[] destinations)
        {
            probe.Destinations = destinations;
            world.Step(15);
            world.Ai.Update();
            return probe.Frame;
        }

        static void CheckOwner(AtlasTheaterFrame frame, uint owner)
        {
            Assert.AreEqual(owner, frame.Assignments.Single().Granted.Owner.Commander);
            Assert.Zero(frame.After.Reserve.Strength);
            foreach (var (region, forces) in frame.After.Regions)
            {
                Assert.AreEqual(region.Id == owner ? 1 : 0, forces.Strength);
                Assert.AreEqual(forces.Strength, forces.Squads);
            }
        }

        [Test]
        public void CompetingTheatersCanClaimOneSquadOnlyOnce()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var frame = Next(world, probe, 3, 2);
            var support = frame.Reinforcement;
            Assert.AreEqual(2, support.Requests.Count);
            Assert.AreEqual(1, frame.Before.Regions.First().Forces.Strength);
            Assert.AreEqual(3, support.Decisions[0].Destination);
            Assert.AreSame(support.Decisions[0].Selected, support.Decisions[1].Selected);
            CollectionAssert.AreEqual(new[] { AtlasCommandResult.Changed, AtlasCommandResult.Duplicate },
                support.Decisions.Select(d => d.Result));
            CheckOwner(frame, 3);
            Assert.AreEqual(Current(world), frame.Receipts.Single().Execution.Single().After);
            Assert.AreEqual(East, Current(world).GoalCell);
        }

        [Test]
        public void TransferPreservesMissionAndRejectsOldCommander()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var mission = Current(world);
            probe.Obsolete = probe.Frame.Assignments.Single().Granted.Owner;
            var frame = Next(world, probe, 2);
            CheckOwner(frame, 2);
            var rejected = frame.Receipts.First();
            Assert.AreEqual(West, rejected.Request.Target);
            Assert.AreEqual(AtlasCommandResult.Stale, rejected.Result);
            Assert.IsEmpty(rejected.Execution);
            Assert.AreEqual(AtlasCommandResult.Kept, frame.Receipts.Last().Result);
            Assert.AreEqual(mission, Current(world));
            probe.Move = West;
            var next = Next(world, probe);
            Assert.AreEqual(AtlasCommandResult.Changed, next.Receipts.Last().Result);
            Assert.AreEqual(West, Current(world).GoalCell);

            probe.Obsolete = null;
            probe.Move = null;
            probe.RepeatDetour = true;
            probe.Fire = grant => new[] { new AtlasFireOrder(grant, AtlasCommandAction.Change, new int2(11, 10)) };
            world.Step(15);
            world.Place(world.Units[2], 62, 42);
            world.Place(world.Units[1], 74, 42);
            world.Ai.Update();
            var retry = probe.Frame;
            CheckOwner(retry, 2);
            CollectionAssert.AreEqual(new[] { AtlasCommandResult.ExecutionRejected, AtlasCommandResult.Kept },
                retry.Receipts.Select(r => r.Result));
            var failed = retry.Receipts.First().Execution.Single();
            var kept = retry.Receipts.Last().Execution.Single();
            Assert.AreEqual(failed.Member, kept.Member);
            Assert.AreEqual(failed.Before, failed.After);
            var fire = retry.Reinforcement.FireReceipts.Single();
            Assert.AreEqual(1, fire.Granted.Owner.Commander);
            Assert.AreEqual(AtlasCommandResult.Changed, fire.Result);
            Assert.AreEqual(kept.After, fire.Execution.Single().Before);
            Assert.AreEqual(kept.After.Destination, Current(world).Destination);
            Assert.IsTrue(Current(world).AttackGround);
        }

        [Test]
        public void ReturnCannotReviveEarlierAuthority()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var original = probe.Frame.Assignments.Single().Granted.Owner;
            var away = Next(world, probe, 2);
            CheckOwner(away, 2);
            probe.Obsolete = original;
            probe.Source = 2;
            var frame = Next(world, probe, 1);
            CheckOwner(frame, 1);
            var rejected = frame.Receipts.First();
            Assert.Greater(rejected.Granted.Owner.Version, away.Assignments.Single().Granted.Owner.Version);
            Assert.AreEqual(rejected.Granted.Tick, rejected.Request.Authority.Tick);
            Assert.AreEqual(rejected.Granted.Squad, rejected.Request.Authority.Squad);
            Assert.AreEqual(original, rejected.Request.Authority.Owner);
            Assert.AreEqual(AtlasCommandResult.Stale, rejected.Result);
            Assert.AreEqual(East, Current(world).GoalCell);

            var reserve = new Probe { FromReserve = 0 };
            using var rear = Start(reserve);
            Assert.AreEqual(1, reserve.Frame.After.Reserve.Strength);
            var initialFire = reserve.Frame.Reinforcement.FireGrants.Single().Owner;
            Assert.AreEqual(0, initialFire.Commander);
            reserve.FromReserve = 1;
            var joined = Next(rear, reserve);
            CheckOwner(joined, 1);
            Assert.AreEqual(initialFire, joined.Reinforcement.FireGrants.Single().Owner);
            reserve.Source = 0;
            reserve.Capability = AtlasCapability.GroundFire;
            reserve.Fire = grant => new[] { new AtlasFireOrder(grant, AtlasCommandAction.Change, Point) };
            var delegated = Next(rear, reserve, 2);
            CheckOwner(delegated, 1);
            Assert.AreEqual(joined.Assignments.Single().Granted.Owner, delegated.Assignments.Single().Granted.Owner);
            Assert.AreEqual(1, delegated.Before.FireSquads[0]);
            Assert.Zero(delegated.After.FireSquads[0]);
            Assert.AreEqual(1, delegated.After.FireSquads[2]);
            Assert.AreEqual(AtlasCommandResult.Changed, delegated.Reinforcement.Decisions.Single().Result);
            var shot = delegated.Reinforcement.FireReceipts.Single();
            Assert.AreEqual(2, shot.Granted.Owner.Commander);
            Assert.Greater(shot.Granted.Owner.Version, initialFire.Version);
            Assert.AreEqual(AtlasCommandResult.Changed, shot.Result);
            Assert.IsTrue(Current(rear).AttackGround);
            Assert.AreEqual(East, Current(rear).GoalCell);
        }

        [Test]
        public void StaleOrUnavailableOfferLeavesForcesUntouched()
        {
            var probe = new Probe { WillRelease = false };
            using var world = Start(probe);
            var mission = Current(world);
            var owner = probe.Frame.Assignments.Single().Granted.Owner;
            var declined = Next(world, probe, 2);
            CheckOwner(declined, 1);
            var decision = declined.Reinforcement.Decisions.Single();
            Assert.AreEqual(AtlasCommandResult.Unavailable, decision.Result);
            probe.Replay = decision.Selected;
            probe.WillRelease = true;
            var stale = Next(world, probe, 2);
            Assert.AreEqual(AtlasCommandResult.Stale, stale.Reinforcement.Decisions.Single().Result);
            CheckOwner(stale, 1);
            Assert.AreEqual(owner, stale.Assignments.Single().Granted.Owner);
            Assert.AreEqual(mission, Current(world));

            probe.Replay = null;
            world.Step(15);
            var actor = world.Units[2];
            var work = new WorkAssignment { OrderId = 17 };
            if (world.Manager.HasComponent<WorkAssignment>(actor)) world.Manager.SetComponentData(actor, work);
            else world.Manager.AddComponentData(actor, work);
            world.Ai.Update();
            CheckOwner(probe.Frame, 1);
            Assert.AreEqual(AtlasCommandResult.Unavailable, probe.Frame.Reinforcement.Decisions.Single().Result);
            Assert.AreEqual(AtlasCommandResult.Unavailable, probe.Frame.Receipts.Single().Result);
            Assert.AreEqual(mission, Current(world));
        }

        [Test]
        public void OnlyDelegatedCapabilityChangesOwner()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var original = probe.Frame.Reinforcement.FireGrants.Single();
            probe.Fire = grant => new[] { new AtlasFireOrder(grant, AtlasCommandAction.Change, Point) };
            var frame = Next(world, probe, 2);
            CheckOwner(frame, 2);
            Assert.AreEqual(1, frame.After.FireSquads[1]);
            Assert.Zero(frame.After.FireSquads[2]);
            var fired = frame.Reinforcement.FireReceipts.Single();
            Assert.AreEqual(original.Owner, fired.Granted.Owner);
            Assert.AreEqual(AtlasCommandResult.Changed, fired.Result);
            Assert.AreEqual(Current(world), fired.Execution.Single().After);
            Assert.IsTrue(Current(world).AttackGround);
            Assert.AreEqual(East, Current(world).GoalCell);
            var point = Current(world).GroundPosition;
            Assert.AreEqual(((float2)Point + .5f) * world.Map.CellSize, point);
            probe.Move = West;
            probe.Capability = AtlasCapability.GroundFire;
            probe.Fire = grant => new[]
            {
                new AtlasFireOrder(probe.Selected, AtlasCommandAction.Cancel),
                new AtlasFireOrder(grant, AtlasCommandAction.Keep)
            };
            var moved = Next(world, probe, 3);
            CheckOwner(moved, 2);
            Assert.AreEqual(frame.Assignments.Single().Granted.Owner, moved.Assignments.Single().Granted.Owner);
            Assert.Zero(moved.After.FireSquads[1]);
            Assert.AreEqual(1, moved.After.FireSquads[3]);
            var kept = moved.Reinforcement.FireReceipts.Last();
            Assert.AreEqual(kept.Granted.Tick, probe.Selected.Tick);
            Assert.AreEqual(kept.Granted.Report.Key, probe.Selected.Report.Key);
            Assert.AreEqual(original.Owner, probe.Selected.Owner);
            Assert.AreEqual(3, kept.Granted.Owner.Commander);
            Assert.Greater(kept.Granted.Owner.Version, original.Owner.Version);
            Assert.AreEqual(AtlasCommandResult.Stale, moved.Reinforcement.FireReceipts.First().Result);
            Assert.AreEqual(AtlasCommandResult.Kept, kept.Result);
            Assert.AreEqual(West, Current(world).GoalCell);
            Assert.IsTrue(Current(world).AttackGround);
            Assert.AreEqual(point, Current(world).GroundPosition);
            probe.Move = null;
            probe.Fire = grant => new[] { new AtlasFireOrder(grant, AtlasCommandAction.Cancel) };
            var stopped = Next(world, probe);
            Assert.AreEqual(AtlasCommandResult.Cancelled, stopped.Reinforcement.FireReceipts.Single().Result);
            Assert.IsFalse(Current(world).AttackGround);
            Assert.AreEqual(West, Current(world).GoalCell);

            probe.Source = 3;
            probe.AlsoMarch = (2, 1);
            probe.Fire = grant => new[] { new AtlasFireOrder(grant, AtlasCommandAction.Change, Point) };
            var split = Next(world, probe, 1, 2);
            Assert.AreEqual(1, split.Before.Regions.Single(r => r.Region.Id == 2).Forces.Strength);
            Assert.AreEqual(1, split.Before.FireSquads[3]);
            var decisions = split.Reinforcement.Decisions;
            CollectionAssert.AreEqual(new[] { AtlasCommandResult.Changed, AtlasCommandResult.Changed },
                decisions.Select(d => d.Result));
            Assert.AreEqual(decisions[0].Selected.Report.Key, decisions[1].Selected.Report.Key);
            Assert.AreEqual(stopped.Assignments.Single().Granted.Owner, decisions[0].Selected.Owner);
            Assert.AreEqual(stopped.Reinforcement.FireGrants.Single().Owner, decisions[1].Selected.Owner);
            Assert.AreEqual(AtlasCapability.March, decisions[0].Selected.Capability);
            Assert.AreEqual(AtlasCapability.GroundFire, decisions[1].Selected.Capability);
            CheckOwner(split, 1);
            Assert.Zero(split.After.FireSquads[3]);
            Assert.AreEqual(1, split.After.FireSquads[2]);
            Assert.AreEqual(2, split.Reinforcement.FireGrants.Single().Owner.Commander);
            Assert.AreEqual(AtlasCommandResult.Changed, split.Reinforcement.FireReceipts.Single().Result);
            Assert.IsTrue(Current(world).AttackGround);
            Assert.AreEqual(West, Current(world).GoalCell);
        }
    }
}

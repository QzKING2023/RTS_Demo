using System;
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
    public class AtlasTheaterTests
    {
        static readonly int2 East = new(24, 10);
        static readonly int2 West = new(5, 10);
        static AtlasTheaterRegion Region(uint id, int x) =>
            new(id, East, (new int2(x, 10), 2f));

        sealed class Probe : IFactionDoctrine, IAtlasTheaterPolicy
        {
            readonly AtlasTheaterMap map = new();
            AtlasSquadSnapshot snapshot;
            public Faction Faction => Faction.Atlas;
            public AtlasTheaterFrame Frame;
            public AtlasTeamObservation Intel;
            public AtlasTheaterRegion[] Regions = { Region(1, 15) };
            public ulong? Expected;
            public int2 Objective = East;
            public Func<AtlasCommandSummary, uint> Route = _ => 1;
            public (uint Commander, ulong Version)? Obsolete;
            public AtlasCommandAction? ReserveAction;
            public bool Produce;
            public readonly Dictionary<uint, int> Direct = new();

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                snapshot = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, 60), snapshot);
                Direct.Clear();
                Frame = map.Decide(context, snapshot, this);
                if (Produce)
                {
                    var yard = context.Allies.Single(u => u.Definition.Identity.IsUniversalFactory);
                    Assert.IsTrue(AtlasRotation.TryProduce(context, yard, false));
                }
            }

            public AtlasTheaterPlan Headquarters(AtlasTeamObservation team, AtlasTheaterView before)
            {
                Intel = team;
                return new AtlasTheaterPlan(Expected ?? before.Version, Objective, Regions);
            }

            public uint Continue(uint source, AtlasCommandSummary recipient,
                IReadOnlyList<AtlasTheaterRegion> regions) => Route(recipient);

            public int2 Theater(AtlasTheaterRegion region, IReadOnlyList<AtlasCommandSummary> reports,
                AtlasCommandSummary recipient)
            {
                Direct[region.Id] = reports.Count;
                Assert.That(reports.Count(r => r.Key == recipient.Key), Is.EqualTo(1));
                return region.Target;
            }

            public IReadOnlyList<AtlasMarchOrder> Local(int2 assignment, AtlasMarchAuthority authority, AtlasSquad squad)
            {
                if (Obsolete.HasValue)
                    return new[] { new AtlasMarchOrder(new AtlasMarchAuthority(authority.Tick,
                        authority.Squad, Obsolete.Value), AtlasCommandAction.Change, West, AiObjectiveKind.Contest) };
                var action = squad.Order.HasGoal ? AtlasCommandAction.Keep : AtlasCommandAction.Change;
                if (authority.Owner.Commander == 0 && ReserveAction.HasValue) action = ReserveAction.Value;
                return new[] { action != AtlasCommandAction.Change ? new AtlasMarchOrder(authority, action)
                    : new AtlasMarchOrder(authority, AtlasCommandAction.Change, assignment, AiObjectiveKind.Contest) };
            }
        }

        static CombatTestWorld Start(Probe probe, bool pair = false)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 29, 3, 175),
                CombatTestWorld.Funded(4, 2, 3, pair ? new ushort[] { 175, 111, 111 } : new ushort[] { 175, 111 })
            }, 32, 20);
            world.EnableAi(73, 4);
            world.Ai.Registry.Register(probe);
            world.Step(15);
            world.Place(world.Units[2], 63.99f, 42);
            if (pair) world.Place(world.Units[3], 34, 42);
            world.Ai.Update();
            return world;
        }

        static AtlasTheaterFrame Next(CombatTestWorld world, Probe probe, params AtlasTheaterRegion[] regions)
        {
            probe.Regions = regions;
            world.Step(15);
            world.Ai.Update();
            return probe.Frame;
        }

        [Test]
        public void MultipleAnchorsAllowOverlapAndUncoveredRear()
        {
            var left = new AtlasTheaterRegion(1, West, (new int2(8, 10), 1f), (new int2(15, 10), 3f));
            var right = Region(2, 16);
            var probe = new Probe { Regions = new[] { left, right }, Route = r => r.Anchor.x < 50 ? 1u : 2u };
            using var world = Start(probe, true);
            var after = probe.Frame.After;
            Assert.IsTrue(left.Covers(new int2(9, 10)));
            Assert.IsFalse(left.Covers(new int2(10, 10)));
            Assert.IsTrue(left.Covers(new int2(18, 10)));
            Assert.IsTrue(after.Regions.All(r => r.Region.Covers(new int2(15, 10))));
            Assert.IsFalse(after.Regions.Any(r => r.Region.Covers(new int2(2, 3))));
            Assert.AreEqual(2, probe.Frame.Before.Reserve.Strength);
            Assert.AreEqual(0, after.Reserve.Strength);
            Assert.AreEqual(2, after.Regions.Count);
            foreach (var entry in after.Regions)
            {
                Assert.AreEqual(1, entry.Forces.Strength);
                Assert.AreEqual(1, probe.Direct[entry.Region.Id]);
                var receipt = probe.Frame.Receipts.Single(r => r.Granted.Owner.Commander == entry.Region.Id);
                Assert.AreEqual(AtlasCommandResult.Changed, receipt.Result);
                Assert.AreEqual(entry.Region.Target, receipt.Execution.Single().After.GoalCell);
            }
        }

        [Test]
        public void RedrawAndCrossingKeepMissionAndOwner()
        {
            var probe = new Probe { Regions = new[] { new AtlasTheaterRegion(1, East, (new int2(15, 10), .5f)) } };
            using var world = Start(probe);
            var first = probe.Frame.Receipts.Single();
            Assert.AreEqual(AtlasCommandResult.Changed, first.Result);
            Assert.IsTrue(probe.Frame.After.Regions.Single().Region.Covers((int2)math.floor(world.Pose(2).Position / 4f)));
            var frame = Next(world, probe, Region(1, 6), Region(2, 17));
            var position = (int2)math.floor(world.Pose(2).Position / 4f);
            Assert.IsFalse(frame.Before.Regions.Single().Region.Covers(position));
            Assert.IsTrue(frame.After.Regions[1].Region.Covers(position));
            Assert.Greater(frame.After.Version, frame.Before.Version);
            Assert.AreEqual(1, frame.After.Regions[0].Forces.Strength);
            Assert.AreEqual(0, frame.After.Regions[1].Forces.Strength);
            Assert.AreEqual(first.Granted.Owner, frame.Assignments.Single().Before.Authority.Value);
            var kept = frame.Receipts.Single();
            Assert.AreEqual(first.Granted.Owner, kept.Granted.Owner);
            Assert.AreEqual(AtlasCommandResult.Kept, kept.Result);
            Assert.AreEqual(first.Execution.Single().After, kept.Execution.Single().After);

            var reserve = new Probe { Regions = null, Route = _ => 0 };
            using var rear = Start(reserve);
            var rally = reserve.Frame.Receipts.Single();
            Assert.AreEqual(0, rally.Granted.Owner.Commander);
            Assert.IsFalse(rally.Execution.Single().Before.HasGoal);
            Assert.AreEqual(AtlasCommandResult.Changed, rally.Result);
            Assert.AreEqual(East, rear.Manager.GetComponentData<LandOrder>(rear.Units[2]).GoalCell);
        }

        [Test]
        public void SplitMergeAndRevokePreserveExplicitContinuations()
        {
            var probe = new Probe();
            using var world = Start(probe, true);
            Assert.AreEqual(2, probe.Frame.After.Regions.Single().Forces.Strength);
            probe.Route = r => r.Anchor.x < 50 ? 2u : 3u;
            var split = Next(world, probe, Region(2, 8), Region(3, 16));
            CollectionAssert.AreEqual(new[] { 1, 1 }, split.After.Regions.Select(r => r.Forces.Strength));
            probe.Route = _ => 4;
            var merged = Next(world, probe, Region(4, 12));
            Assert.AreEqual(2, merged.After.Regions.Single().Forces.Strength);
            probe.Route = _ => 0;
            var revoked = Next(world, probe);
            Assert.IsEmpty(revoked.After.Regions);
            Assert.AreEqual(2, revoked.After.Reserve.Strength);
            foreach (var frame in new[] { split, merged, revoked })
            {
                Assert.AreEqual(2, frame.Receipts.Select(r => r.Execution.Single().Member).Distinct().Count());
                foreach (var receipt in frame.Receipts)
                {
                    Assert.Greater(receipt.Granted.Owner.Version, receipt.PreviousOwner.Value.Version);
                    Assert.AreEqual(AtlasCommandResult.Kept, receipt.Result);
                    Assert.AreEqual(East, receipt.Execution.Single().After.GoalCell);
                }
            }

            probe.Obsolete = merged.Receipts.First().Granted.Owner;
            var obsolete = Next(world, probe, null);
            Assert.AreEqual(2, obsolete.Receipts.Count);
            foreach (var denied in obsolete.Receipts)
            {
                Assert.AreEqual(0, denied.Granted.Owner.Commander);
                Assert.AreEqual(AtlasCommandResult.Stale, denied.Result);
                Assert.IsEmpty(denied.Execution);
            }
            probe.Obsolete = null;
            probe.Objective = West;
            probe.ReserveAction = AtlasCommandAction.Change;
            var redirected = Next(world, probe, null);
            Assert.AreEqual(2, redirected.Receipts.Count);
            foreach (var receipt in redirected.Receipts)
            {
                Assert.AreEqual(0, receipt.Granted.Owner.Commander);
                Assert.AreEqual(AtlasCommandResult.Changed, receipt.Result);
                Assert.AreEqual(East, receipt.Execution.Single().Before.GoalCell);
                Assert.AreEqual(West, receipt.Execution.Single().After.GoalCell);
            }
            probe.ReserveAction = AtlasCommandAction.Cancel;
            probe.Expected = revoked.After.Version;
            var rejected = Next(world, probe, null);
            Assert.AreEqual(AtlasCommandResult.Stale, rejected.Result);
            Assert.AreEqual(2, rejected.Receipts.Count);
            foreach (var receipt in rejected.Receipts)
            {
                Assert.AreEqual(AtlasCommandResult.Kept, receipt.Result);
                Assert.AreEqual(West, receipt.Execution.Single().After.GoalCell);
            }
            probe.Expected = redirected.After.Version;
            var stopped = Next(world, probe, null);
            Assert.AreEqual(2, stopped.Receipts.Count);
            foreach (var receipt in stopped.Receipts)
            {
                Assert.AreEqual(AtlasCommandResult.Cancelled, receipt.Result);
                Assert.IsFalse(receipt.Execution.Single().After.HasGoal);
            }
        }

        [Test]
        public void StaleRedrawCannotReviveRetiredCommand()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var original = probe.Frame;
            probe.Route = _ => 2;
            var successor = Next(world, probe, Region(2, 16));
            probe.Expected = original.After.Version;
            probe.Objective = West;
            var stale = Next(world, probe, Region(3, 5));
            probe.Expected = successor.After.Version;
            var retired = Next(world, probe, Region(1, 5));
            foreach (var frame in new[] { stale, retired })
            {
                Assert.AreEqual(AtlasCommandResult.Stale, frame.Result);
                Assert.AreEqual(successor.After.Version, frame.After.Version);
                Assert.AreEqual(2, frame.After.Regions.Single().Region.Id);
                Assert.AreEqual(East, frame.Receipts.Single().HeadquartersTarget);
                Assert.AreEqual(AtlasCommandResult.Kept, frame.Receipts.Single().Result);
            }
            probe.Obsolete = original.Receipts.Single().Granted.Owner;
            var denied = Next(world, probe, null).Receipts.Single();
            Assert.AreEqual(AtlasCommandResult.Stale, denied.Result);
            Assert.IsEmpty(denied.Execution);
            Assert.AreEqual(successor.Receipts.Single().Granted.Owner, denied.Granted.Owner);
            Assert.AreEqual(East, world.Manager.GetComponentData<LandOrder>(world.Units[2]).GoalCell);
            var changed = probe.Frame;
            Assert.AreEqual(AtlasCommandResult.Changed, changed.Result);
            Assert.AreEqual(West, changed.After.Intent);
            Assert.Greater(changed.After.Version, successor.After.Version);
            Assert.AreSame(successor.After.Regions.Single().Region, changed.After.Regions.Single().Region);
            probe.Objective = East;
            var rollback = Next(world, probe, null);
            Assert.AreEqual(AtlasCommandResult.Stale, rollback.Result);
            Assert.AreEqual(West, rollback.After.Intent);
            Assert.AreEqual(AtlasCommandResult.Kept, rollback.Receipts.Single().Result);
            probe.Expected = changed.After.Version;
            var invalid = Next(world, probe, Region(3, 7), null);
            Assert.AreEqual(AtlasCommandResult.InvalidTarget, invalid.Result);
            Assert.AreEqual(West, invalid.After.Intent);
            Assert.AreEqual(2, invalid.After.Regions.Single().Region.Id);
            Assert.AreEqual(AtlasCommandResult.Kept, invalid.Receipts.Single().Result);
            probe.Obsolete = null;
            probe.Objective = West;
            var same = Next(world, probe, null);
            Assert.AreEqual(AtlasCommandResult.Kept, same.Result);
            Assert.AreEqual(changed.After.Version, same.After.Version);
        }

        [Test]
        public void UnzonedShipyardProducesAndReportsLegalThreat()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 20, 3, 175, 111, 113)
            }, 24, 10, (x, z) => new MapCell(x >= 6 && x <= 13 ? ElevationTier.Seabed : ElevationTier.Plains),
                configure: unit =>
                {
                    unit.Combat.OpticalRange = unit.UnitId == 108 ? 20 : 0;
                    unit.Combat.RadarRange = 0;
                    if (unit.UnitId == 108) unit.Economy.BuildPower = 100;
                });
            var manager = world.Manager;
            manager.AddBuffer<ProductionDelivery>(world.Match);
            var yard = world.Units[1];
            world.Place(yard, 22, 14);
            world.Place(world.Units[3], 14, 26);
            world.Place(world.Units[4], 82, 26);
            var line = manager.GetComponentData<UniversalFactoryState>(yard);
            line.ActiveModule = FactoryModuleKind.Naval;
            manager.SetComponentData(yard, line);
            var probe = new Probe { Regions = Array.Empty<AtlasTheaterRegion>(), Objective = new int2(10, 3),
                Produce = true, Route = _ => 0 };
            world.EnableAi(17, 0);
            world.Ai.Registry.Register(probe);
            world.Step(15);
            world.Ai.Update();
            Assert.IsEmpty(probe.Frame.After.Regions);
            Assert.IsEmpty(probe.Frame.Assignments);
            Assert.AreEqual(1, probe.Intel.CurrentCount);
            var threat = probe.Intel.Contacts.Single();
            Assert.AreEqual(AtlasTeamObservation.ContactKind.Optical, threat.Kind);
            Assert.AreEqual(111, threat.Visual.Value.UnitId);
            Assert.AreEqual(world.Pose(3).Position, threat.Position);
            Assert.AreEqual(IntelMask.None, manager.GetComponentData<TeamIntel>(world.Units[4]).Team0.Mask);
            for (int tick = 0; tick < 90 && manager.GetBuffer<ProductionDelivery>(world.Match).Length == 0; tick++)
                world.StepEconomy();
            var deliveries = manager.GetBuffer<ProductionDelivery>(world.Match);
            Assert.AreEqual(1, deliveries.Length);
            Assert.AreEqual(world.Orders[0].Id, deliveries[0].OrderId);
            Assert.AreEqual(WorkStatus.Complete, world.Orders[0].Status);
            Assert.AreEqual(114, manager.GetComponentData<UnitIdentity>(deliveries[0].Unit).UnitId);
            probe.Produce = false;
            world.Place(world.Units[3], 74, 26);
            world.Step(15 - (int)(world.State.Tick % 15));
            world.Ai.Update();
            Assert.AreEqual(0, probe.Intel.CurrentCount);
            var history = probe.Intel.Contacts.Single();
            Assert.AreEqual(AtlasTeamObservation.ContactKind.History, history.Kind);
            Assert.AreEqual(threat.ObservedTick, history.ObservedTick);
            Assert.AreEqual(threat.Position, history.Position);
            Assert.AreNotEqual(world.Pose(3).Position, history.Position);
        }
    }
}

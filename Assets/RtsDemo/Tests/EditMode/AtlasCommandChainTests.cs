using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasCommandChainTests
    {
        static readonly int2 East = new(24, 10);
        static readonly int2 West = new(5, 10);

        static AtlasMarchOrder Move(AtlasMarchAuthority authority, int2 goal,
            AtlasCommandLevel source = AtlasCommandLevel.Local) =>
            new(authority, AtlasCommandAction.Change, goal, AiObjectiveKind.Contest, source);

        sealed class Probe : IFactionDoctrine, IAtlasCommandPolicy
        {
            readonly AtlasCommandChain chain = new();
            AtlasSquadSnapshot snapshot;
            public Faction Faction => Faction.Atlas;
            public int2 Intent = East;
            public uint Commander = 7;
            public Func<AtlasMarchAuthority, int2, AtlasMarchOrder[]> Issue = (a, goal) => new[] { Move(a, goal) };
            public IReadOnlyList<AtlasCommandReceipt> Receipts;
            public AtlasTheaterSummary Total;
            public AtlasCommandSummary Report;
            public AtlasSquad LocalSquad;
            public string Trace;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                Trace = "";
                snapshot = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, 60), snapshot);
                Receipts = chain.Decide(context, snapshot, this);
            }

            public int2 Headquarters(AtlasTheaterSummary theater)
            {
                Trace += "总指挥";
                Total = theater;
                return Intent;
            }

            public (uint Commander, int2 Target) Theater(int2 intent,
                IReadOnlyList<AtlasCommandSummary> reports, AtlasCommandSummary recipient)
            {
                Trace += "战区";
                Report = reports.Single();
                Assert.AreEqual(Report.Key, recipient.Key);
                return (Commander, intent + new int2(0, 1));
            }

            public IReadOnlyList<AtlasMarchOrder> Local(int2 assignment, AtlasMarchAuthority authority,
                AtlasSquad squad)
            {
                Trace += "基层";
                LocalSquad = squad;
                return Issue(authority, assignment - new int2(0, 1));
            }
        }

        static CombatTestWorld Start(Probe probe, bool? swap = null)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 29, 3, 175),
                CombatTestWorld.Funded(4, 2, 3, swap.HasValue
                    ? new ushort[] { 175, 111, 111, 111 } : new ushort[] { 175, 111 })
            }, 32, 20);
            world.EnableAi(73, 4);
            world.Ai.Registry.Register(probe);
            world.Step(15);
            world.Place(world.Units[2], 62, 42);
            if (swap.HasValue)
            {
                world.Place(world.Units[3], 62, swap.Value ? 46 : 38);
                world.Place(world.Units[4], 62, swap.Value ? 38 : 46);
            }
            return world;
        }

        static float X(CombatTestWorld world) =>
            world.Manager.GetComponentData<UnitPose>(world.Units[2]).Position.x;

        static LandOrder Current(CombatTestWorld world) =>
            world.Manager.GetComponentData<LandOrder>(world.Units[2]);

        [Test]
        public void CommandChainReachesSimulationAndChangesDirection()
        {
            float Run(int2 intent)
            {
                var probe = new Probe { Intent = intent };
                using var world = Start(probe);
                world.Ai.Update();
                var receipt = probe.Receipts.Single();
                Assert.AreEqual("总指挥战区基层", probe.Trace);
                Assert.AreEqual(intent, receipt.HeadquartersTarget);
                Assert.AreEqual(intent + new int2(0, 1), receipt.TheaterTarget);
                Assert.AreEqual(intent, receipt.Request.Target);
                Assert.AreEqual(probe.LocalSquad.Key, receipt.Granted.Squad);
                Assert.AreEqual(probe.Commander, receipt.Granted.Owner.Commander);
                Assert.AreEqual(world.State.Tick + 1, receipt.Granted.Tick);
                Assert.AreEqual(AtlasCommandResult.Changed, receipt.Result);
                var executed = receipt.Execution.Single();
                Assert.AreEqual(world.Manager.GetComponentData<SimId>(world.Units[2]).Value, executed.Member);
                Assert.AreEqual(intent, executed.After.GoalCell);
                Assert.AreEqual(Current(world), executed.After);
                float start = X(world);
                world.Step(15);
                return X(world) - start;
            }
            Assert.Greater(Run(East), 0);
            Assert.Less(Run(West), 0);
        }

        [Test]
        public void RejectsSkippedLevelAndDuplicateWithoutReplacingOrders()
        {
            var probe = new Probe();
            using var world = Start(probe);
            world.Ai.Update();
            var mission = Current(world);
            world.Step(15);
            probe.Issue = (a, _) => new[]
            {
                Move(a, West, AtlasCommandLevel.Headquarters),
                Move(a, new int2(-1, 10)),
                new AtlasMarchOrder(a, AtlasCommandAction.Keep),
                Move(a, West)
            };
            world.Ai.Update();
            CollectionAssert.AreEqual(new[] { AtlasCommandResult.SkippedLevel,
                AtlasCommandResult.InvalidTarget, AtlasCommandResult.Kept,
                AtlasCommandResult.Duplicate }, probe.Receipts.Select(r => r.Result));
            Assert.IsEmpty(probe.Receipts[0].Execution);
            Assert.IsEmpty(probe.Receipts[1].Execution);
            Assert.IsEmpty(probe.Receipts[3].Execution);
            Assert.AreEqual(1, probe.Receipts.Count(r => r.Accepted));
            Assert.AreEqual(mission, Current(world));
            float start = X(world);
            world.Step(15);
            Assert.Greater(X(world), start);
        }

        [Test]
        public void TransferRejectsStaleReversalAndKeepsMission()
        {
            var probe = new Probe();
            using var world = Start(probe);
            world.Ai.Update();
            var initial = probe.Receipts.Single().Granted;
            var mission = Current(world);
            world.Step(15);
            probe.Commander = 9;
            probe.Issue = (a, _) => new[]
            {
                Move(new AtlasMarchAuthority(a.Tick, a.Squad, initial.Owner), West),
                Move(new AtlasMarchAuthority(a.Tick, initial.Squad, a.Owner), West),
                Move(initial, West)
            };
            world.Ai.Update();
            Assert.AreEqual(3, probe.Receipts.Count);
            foreach (var receipt in probe.Receipts)
            {
                Assert.AreEqual(initial.Owner, receipt.PreviousOwner);
                Assert.AreEqual(probe.Commander, receipt.Granted.Owner.Commander);
                Assert.Greater(receipt.Granted.Owner.Version, initial.Owner.Version);
                Assert.AreEqual(AtlasCommandResult.Stale, receipt.Result);
                Assert.IsEmpty(receipt.Execution);
            }
            Assert.AreEqual(mission, Current(world));
            float start = X(world);
            world.Step(15);
            Assert.Greater(X(world), start);
            probe.Issue = (a, _) => new[] { Move(a, West) };
            world.Ai.Update();
            Assert.AreEqual(AtlasCommandResult.Changed, probe.Receipts.Single().Result);
            Assert.AreEqual(West, Current(world).GoalCell);
        }

        [Test]
        public void StableSummaryHidesMemberPermutation()
        {
            Probe Run(bool swap)
            {
                var probe = new Probe();
                using var world = Start(probe, swap);
                world.Ai.Update();
                Assert.AreEqual(3, probe.Total.Strength);
                Assert.AreEqual(3, probe.Receipts.Single().Execution.Count);
                return probe;
            }
            var left = Run(false);
            var right = Run(true);
            Assert.AreNotEqual(left.LocalSquad.Members[1].Position, right.LocalSquad.Members[1].Position);
            Assert.AreEqual(left.LocalSquad.Members[1].Position, right.LocalSquad.Members[2].Position);
            Assert.AreEqual(left.Total, right.Total);
            Assert.AreEqual(left.Report, right.Report);
            var a = left.Receipts.Single();
            var b = right.Receipts.Single();
            Assert.AreEqual(a.HeadquartersTarget, b.HeadquartersTarget);
            Assert.AreEqual(a.TheaterTarget, b.TheaterTarget);
            Assert.AreEqual(a.Granted, b.Granted);
        }

        [Test]
        public void KeepChangeAndCancelHaveDistinctReceipts()
        {
            var probe = new Probe();
            using var world = Start(probe);
            world.Ai.Update();
            var mission = Current(world);
            AtlasCommandReceipt Next(AtlasCommandAction action)
            {
                world.Step(15);
                probe.Issue = (a, _) => new[] { action == AtlasCommandAction.Change
                    ? Move(a, West) : new AtlasMarchOrder(a, action) };
                world.Ai.Update();
                return probe.Receipts.Single();
            }

            var keep = Next(AtlasCommandAction.Keep);
            Assert.AreEqual(AtlasCommandResult.Kept, keep.Result);
            Assert.AreEqual(mission, keep.Execution.Single().After);
            Assert.AreEqual(mission, Current(world));
            var change = Next(AtlasCommandAction.Change);
            Assert.AreEqual(AtlasCommandResult.Changed, change.Result);
            Assert.AreEqual(mission, change.Execution.Single().Before);
            Assert.AreEqual(West, Current(world).GoalCell);
            float start = X(world);
            var cancel = Next(AtlasCommandAction.Cancel);
            Assert.Less(X(world), start);
            Assert.AreEqual(AtlasCommandResult.Cancelled, cancel.Result);
            Assert.AreEqual(West, cancel.Execution.Single().Before.GoalCell);
            Assert.IsFalse(cancel.Execution.Single().After.HasGoal);
            Assert.IsFalse(Current(world).HasGoal);
            float stopped = X(world);
            world.Step(15);
            Assert.AreEqual(stopped, X(world), .001f);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.AI.AtlasCarrierMissionStage;

namespace RtsDemo.Tests
{
    public sealed class AtlasCarrierMissionTests
    {
        static readonly int2 Goal = new(25, 10);

        sealed class Probe : IFactionDoctrine, IAtlasCarrierMissionPolicy
        {
            readonly AtlasCarrierMission mission = new();
            public Faction Faction => Faction.Atlas;
            public AtlasSquadSnapshot Snapshot;
            public AtlasCarrierMissionFrame Frame;
            public readonly List<(uint Aircraft, uint Carrier)> Requests = new();

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                Snapshot = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, 60), Snapshot);
                Frame = mission.Decide(context, Snapshot, this);
            }

            public IReadOnlyList<(uint Aircraft, uint Carrier)> RequestDock(
                IReadOnlyList<AtlasSquadMember> aircraft,
                IReadOnlyList<(uint Carrier, float2 Position, int Capacity, int Occupied, int Reserved)> decks,
                IReadOnlyList<(uint Aircraft, uint Carrier, AtlasCarrierMissionStage Stage)> observed) => Requests;

            public AtlasTheaterPlan Headquarters(AtlasTeamObservation team, AtlasTheaterView before) =>
                new(before.Version, Goal, before.Regions.Count == 0 ?
                    new[] { new AtlasTheaterRegion(1, Goal, (Goal, 4f)) } : null);

            public uint Continue(uint source, AtlasCommandSummary recipient, IReadOnlyList<AtlasTheaterRegion> regions)
                => 1;

            public int2 Theater(AtlasTheaterRegion region, IReadOnlyList<AtlasCommandSummary> reports,
                AtlasCommandSummary recipient) => region.Target;

            // 每刻对所有空中分队下令，无论是否申请过返舰。
            public AtlasTaskForcePlan? Local(int2 assignment, AtlasMarchAuthority authority, AtlasSquad squad,
                AtlasTaskForceLeg previous, IReadOnlyDictionary<uint, (ulong Version, int2 Goal)> missions)
            {
                if (squad.Members[0].Domain != CombatDomain.Air) return null;
                missions.TryGetValue(1, out var task);
                return new AtlasTaskForcePlan(1, task.Version, assignment,
                    new AtlasMarchOrder(authority, AtlasCommandAction.Change, assignment, AiObjectiveKind.Defend));
            }
        }

        static T Read<T>(CombatTestWorld w, int index) where T : unmanaged, IComponentData =>
            w.Manager.GetComponentData<T>(w.Units[index]);
        static uint Id(CombatTestWorld w, int index) => Read<SimId>(w, index).Value;
        static float Hp(CombatTestWorld w, int index) => Read<Health>(w, index).Current;
        static int Used(CombatTestWorld w) =>
            AtlasContainerRules.UsedCapacity(w.Manager.GetBuffer<EmbarkedPassenger>(w.Units[1]));
        static AtlasCarrierMissionStage Stage(Probe p, uint id) =>
            p.Frame.Returns.Single(r => r.Aircraft == id).Stage;
        static AtlasTaskForceReceipt Leg(Probe p, uint id) =>
            p.Frame.TaskForce.Legs.Single(l => l.Members.Any(m => m.Member == id));

        static CombatTestWorld Start(Probe p, ushort[] roster, bool foreignFighter = false)
        {
            var w = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 2, roster),
                foreignFighter ? CombatTestWorld.Funded(4, 35, 19, 175, 131) :
                    CombatTestWorld.Funded(4, 35, 19, 175)
            }, 38, 22, (x, z) => new MapCell(ElevationTier.Seabed));
            w.EnableAi(73, 0);
            w.Ai.Registry.Register(p);
            w.Step(15);
            w.Place(w.Units[1], 46, 42);
            var carrier = w.Pose(1);
            carrier.HeadingRadians = 0;
            w.Manager.SetComponentData(w.Units[1], carrier);
            w.Place(w.Units[2], 46, 38);
            w.Manager.SetComponentData(w.Units[2], new Health { Current = Hp(w, 2) - 2 });
            p.Requests.Add((Id(w, 2), Id(w, 1)));
            return w;
        }

        [Test]
        public void AcceptedApproachSurvivesOrdinaryMarch()
        {
            var p = new Probe();
            using var w = Start(p, new ushort[] { 175, 143, 131, 131 });
            uint plane = Id(w, 2), wing = Id(w, 3);
            w.Place(w.Units[3], 60, 38);
            w.Ai.Update();
            Assert.AreEqual(Submitted, Stage(p, plane));
            Assert.AreEqual(AtlasCommandResult.Changed, Leg(p, plane).Result);
            Assert.AreEqual(1, w.Manager.GetBuffer<AtlasCarrierCommand>(w.Match).Length);
            w.Step(15);
            var approach = Read<AtlasCarrierState>(w, 1);
            Assert.AreEqual(AtlasCarrierPhase.Landing, approach.Phase);
            Assert.AreEqual(plane, approach.ActiveAircraftSimId);
            Assert.AreEqual(2, approach.ReservedWeight);

            // 同队僚机仍应收到普通行军令，重复申请不得再占一次泊位。
            w.Place(w.Units[3], 54, 38);
            w.Manager.SetComponentData(w.Units[3], new LandOrder());
            w.Ai.Update();
            Assert.IsTrue(p.Snapshot.Squads.Any(s => s.Members.Count == 2 && s.Key.Leader == plane));
            CollectionAssert.AreEqual(new[] { Landing, Rejected }, p.Frame.Returns.Select(r => r.Stage));
            Assert.Zero(w.Manager.GetBuffer<AtlasCarrierCommand>(w.Match).Length);
            Assert.IsFalse(Read<LandOrder>(w, 2).HasGoal);
            Assert.AreEqual(AtlasCommandResult.Changed, Leg(p, wing).Result);
            Assert.AreEqual(Goal, Read<LandOrder>(w, 3).GoalCell);
            w.Step(15);
            Assert.AreEqual(plane, Read<AtlasCarrierState>(w, 1).ActiveAircraftSimId);
            Assert.Less(Read<AtlasCarrierState>(w, 1).PhaseTicksRemaining, approach.PhaseTicksRemaining);
            Assert.AreEqual(1, w.Manager.GetBuffer<AtlasCarrierQueueEntry>(w.Units[1]).Length);
        }

        [Test]
        public void FullDeckNeverReportsDockedOrRepairs()
        {
            var p = new Probe();
            using var w = Start(p, new ushort[] { 175, 143, 131, 138, 138 });
            uint plane = Id(w, 2);
            float initial = Hp(w, 2);
            for (int i = 3; i <= 4; i++)
            {
                w.Manager.SetComponentData(w.Units[i], new Health { Current = Hp(w, i) / 2 });
                w.Manager.GetBuffer<AtlasHandoverCommand>(w.Match).Add(new AtlasHandoverCommand
                {
                    Kind = AtlasHandoverKind.Embark, HostSimId = Id(w, 1), PassengerSimId = Id(w, i), Sequence = i
                });
            }
            w.Step(15);
            Assert.AreEqual(8, Used(w));
            w.Place(w.Units[2], 46, 38);
            w.Ai.Update();
            Assert.AreEqual(Submitted, Stage(p, plane));
            p.Requests.Clear();
            for (int i = 0; i < 5; i++)
            {
                w.StepEconomy(15);
                w.Ai.Update();
                Assert.AreEqual(Queued, Stage(p, plane));
                Assert.Zero(Read<AtlasCarrierState>(w, 1).ReservedWeight);
                Assert.IsFalse(w.Manager.HasComponent<EmbarkedState>(w.Units[2]));
                Assert.AreEqual(initial, Hp(w, 2));
                Assert.AreEqual(8, Used(w));
            }
        }

        [Test]
        public void OnlyDockedAircraftRepairThenRegainAuthority()
        {
            var p = new Probe();
            using var w = Start(p, new ushort[] { 175, 143, 131 });
            uint plane = Id(w, 2);
            float initial = Hp(w, 2);
            w.Ai.Update();
            var original = Leg(p, plane).Granted;
            p.Requests.Clear();
            w.StepEconomy(45);
            w.Ai.Update();
            Assert.AreEqual(Landing, Stage(p, plane));
            Assert.AreEqual(initial, Hp(w, 2));
            Assert.Zero(Used(w));
            w.StepEconomy(15);
            w.Ai.Update();
            Assert.AreEqual(Docked, Stage(p, plane));
            Assert.AreEqual(w.Units[1], Read<EmbarkedState>(w, 2).HostEntity);
            Assert.AreEqual(2, Used(w));
            Assert.AreEqual(initial, Hp(w, 2));
            w.StepEconomy();
            Assert.Greater(Hp(w, 2), initial);
            Assert.Greater(w.Economy[0].SettledMassSpent, 0);
            Assert.Greater(w.Economy[0].SettledEnergySpent, 0);
            w.StepEconomy(14);
            w.Ai.Update();
            Assert.AreEqual(Launching, Stage(p, plane));
            Assert.AreEqual(initial + 2, Hp(w, 2));
            Assert.AreEqual(2, Used(w));
            Assert.IsFalse(p.Frame.TaskForce.Legs.Any(l => l.Members.Any(m => m.Member == plane)));
            w.StepEconomy(60);
            w.Ai.Update();
            Assert.AreEqual(Released, Stage(p, plane));
            Assert.IsFalse(w.Manager.HasComponent<EmbarkedState>(w.Units[2]));
            Assert.Zero(Used(w));
            var resumed = Leg(p, plane);
            Assert.Greater(resumed.Granted.Owner.Version, original.Owner.Version);
            Assert.AreEqual(AtlasCommandResult.Changed, resumed.Result);
            Assert.IsTrue(Read<LandOrder>(w, 2).HasGoal);
            Assert.AreEqual(Goal, Read<LandOrder>(w, 2).GoalCell);
        }

        [Test]
        public void TransportAndForeignAircraftCannotReserveDeck()
        {
            var p = new Probe();
            using var w = Start(p, new ushort[] { 175, 143, 129, 133, 139 }, foreignFighter: true);
            // 另两阶运输机和敌席战斗机也受损，直接提交越权编号以检验执行边界。
            foreach (int index in new[] { 3, 4, 6 })
            {
                w.Manager.SetComponentData(w.Units[index], new Health { Current = Hp(w, index) / 2 });
                p.Requests.Add((Id(w, index), Id(w, 1)));
            }
            w.Ai.Update();
            Assert.AreEqual(4, p.Frame.Returns.Count);
            Assert.IsTrue(p.Frame.Returns.All(r => r.Stage == Rejected));
            Assert.Zero(w.Manager.GetBuffer<AtlasCarrierCommand>(w.Match).Length);
            w.Step(15);
            Assert.Zero(w.Manager.GetBuffer<AtlasCarrierQueueEntry>(w.Units[1]).Length);
            Assert.Zero(Read<AtlasCarrierState>(w, 1).ReservedWeight);
            Assert.Zero(Used(w));
        }
    }
}

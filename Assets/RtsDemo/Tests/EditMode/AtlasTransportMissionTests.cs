using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;
using static RtsDemo.AI.AtlasTransportResult;

namespace RtsDemo.Tests
{
    public class AtlasTransportMissionTests
    {
        static readonly int2 Goal = new(20, 4);
        static readonly float2 Bank = new(38, 18);
        static readonly float2 Water = new(38, 58);

        sealed class Probe : IFactionDoctrine, IAtlasTransportMissionPolicy
        {
            readonly AtlasTransportMission mission = new();
            public Faction Faction => Faction.Atlas;
            public AtlasSquadSnapshot Snapshot;
            public AtlasTransportMissionFrame Frame;
            public bool Load = true, March;
            public uint? SkipTransport;
            public float2? Drop;
            public AtlasMarchAuthority? Replay;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                Snapshot = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 2, 60), Snapshot);
                Frame = mission.Decide(context, Snapshot, this);
                Load = false;
                Drop = null;
            }

            public AtlasTheaterPlan Headquarters(AtlasTeamObservation team, AtlasTheaterView before) =>
                new(before.Version, Goal, before.Regions.Count == 0
                    ? new[] { new AtlasTheaterRegion(1, Goal, (Goal, 4f)) } : null);

            public uint Continue(uint source, AtlasCommandSummary recipient,
                IReadOnlyList<AtlasTheaterRegion> regions) => 1;

            public int2 Theater(AtlasTheaterRegion region, IReadOnlyList<AtlasCommandSummary> reports,
                AtlasCommandSummary recipient) => region.Target;

            public AtlasTaskForcePlan? Local(int2 assignment, AtlasMarchAuthority authority, AtlasSquad squad,
                AtlasTaskForceLeg previous, IReadOnlyDictionary<uint, (ulong Version, int2 Goal)> missions)
            {
                if (!March || squad.Members[0].Domain != CombatDomain.Land) return null;
                return new AtlasTaskForcePlan(8, 0, assignment, new AtlasMarchOrder(Replay ?? authority,
                    AtlasCommandAction.Change, assignment, AiObjectiveKind.Contest));
            }

            public AtlasTransportPlan? Transport(AtlasMarchAuthority flight, AtlasSquad squad,
                IReadOnlyList<(AtlasMarchAuthority Authority, AtlasSquad Squad)> direct,
                IReadOnlyList<AtlasTransportProgress> progress)
            {
                if (Load)
                {
                    if (flight.Squad.Leader == SkipTransport) return null;
                    var source = direct.Single(d => d.Squad.Members[0].Domain == CombatDomain.Land);
                    return new AtlasTransportPlan(7, flight, squad.Members[0].Position, source.Authority);
                }
                if (Drop.HasValue)
                    return new AtlasTransportPlan(progress.Single().Load.Mission, flight, Drop.Value);
                return null;
            }
        }

        static CombatTestWorld Start(Probe probe, bool second = false)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 34, 3, 175),
                CombatTestWorld.Funded(4, 3, 3, second
                    ? new ushort[] { 175, 129, 111, 129 } : new ushort[] { 175, 129, 111 })
            }, 38, 20, (x, z) => new MapCell(z < 10 ? ElevationTier.Plains : ElevationTier.Seabed));
            world.EnableAi(73, 4);
            world.Ai.Registry.Register(probe);
            world.Place(world.Units[2], Bank.x, Bank.y);
            world.Place(world.Units[3], 40, 18);
            if (second) world.Place(world.Units[4], 42, 18);
            Next(world, probe);
            return world;
        }

        static AtlasTransportProgress Next(CombatTestWorld world, Probe probe)
        {
            world.Step(15);
            world.Ai.Update();
            return probe.Frame.Progress.Single();
        }

        static bool Aboard(CombatTestWorld world) => world.Manager.HasComponent<EmbarkedState>(world.Units[3]);

        [Test]
        public void AcceptedLoadAndDropUpdateTaskAfterRealHandover()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var first = probe.Frame.Progress.Single();
            Assert.AreEqual(Submitted, first.Result);
            Assert.IsFalse(first.Aboard);
            Assert.AreEqual(Accepted, Next(world, probe).Result);
            Assert.IsFalse(Aboard(world));
            probe.Drop = Bank;
            var drop = Next(world, probe);
            Assert.AreEqual(Embarked, probe.Frame.Observed.Single().Result);
            Assert.IsTrue(Aboard(world));
            Assert.AreEqual(Submitted, drop.Result);
            Assert.IsTrue(drop.Aboard);
            Assert.AreEqual(Accepted, Next(world, probe).Result);
            Assert.IsTrue(Aboard(world));
            var landed = Next(world, probe);
            Assert.AreEqual(Landed, landed.Result);
            Assert.AreEqual(first.Load.Pickup, landed.Load.Pickup);
            Assert.AreEqual(first.Load.Mission, landed.Current.Mission);
            Assert.AreEqual(drop.Current.Flight, landed.Current.Flight);
            Assert.IsFalse(landed.Aboard);
            Assert.IsFalse(Aboard(world));
            Assert.IsTrue(probe.Snapshot.ByMember.ContainsKey(first.Passenger));

            // 跳过卸载准备期的决策，落地当刻就向同一分队发出下一次登机请求。
            var retry = new Probe();
            using var again = Start(retry);
            Assert.AreEqual(Accepted, Next(again, retry).Result);
            retry.Drop = Bank;
            var unloading = Next(again, retry);
            Assert.AreEqual(Submitted, unloading.Result);
            Assert.IsTrue(unloading.Aboard);
            retry.Load = true;
            again.Step(30);
            again.Ai.Update();
            var completed = retry.Frame.Observed.Single();
            Assert.AreEqual(Landed, completed.Result);
            Assert.IsFalse(Aboard(again));
            var reload = retry.Frame.Progress.Single();
            Assert.AreEqual(completed.Passenger, reload.Passenger);
            Assert.AreEqual(Submitted, reload.Result);
            Assert.AreNotEqual(completed.Load.Pickup, reload.Load.Pickup);
            Assert.AreEqual(Accepted, Next(again, retry).Result);

            // 同样跳过中间采样，运输机在交接前被击落，舱单消失不能算落地。
            var lost = new Probe();
            using var crash = Start(lost);
            Next(crash, lost);
            lost.Drop = Bank;
            var cargo = Next(crash, lost);
            Assert.IsTrue(cargo.Aboard);
            crash.Manager.GetBuffer<Projectile>(crash.Match).Add(new Projectile
            {
                SourceId = crash.Manager.GetComponentData<SimId>(crash.Units[0]).Value,
                SourceSeat = 0, Team = 0, ShotId = 1, LaunchTick = crash.State.Tick + 1,
                Origin = crash.Pose(2).Center, TargetDomains = CombatDomainMask.Air, Lifetime = 1, Damage = 1000
            });
            crash.Step(30);
            crash.Ai.Update();
            Assert.AreEqual(cargo.Passenger, crash.Manager.GetBuffer<AtlasCollateralLoss>(crash.Match)[0].PassengerSimId);
            Assert.AreEqual(Interrupted, lost.Frame.Progress.Single().Result);
        }

        [Test]
        public void EmbarkedPassengerCannotReceiveAnotherMarch()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var passenger = probe.Frame.Progress.Single();
            var original = passenger.Load.Pickup.Value;
            Next(world, probe);
            probe.March = true;
            probe.Replay = original;
            Assert.AreEqual(Embarked, Next(world, probe).Result);
            Assert.IsTrue(Aboard(world));
            Assert.IsFalse(probe.Snapshot.CanReceive(original.Squad, passenger.Passenger, true));
            Assert.IsTrue(probe.Snapshot.Excluded.Any(e => e.Id == passenger.Passenger &&
                e.Reason == AtlasSquadExclusion.Embarked));
            Assert.IsFalse(probe.Frame.TaskForce.Legs.Any(l => l.Members.Any(m => m.Member == passenger.Passenger)));
            Assert.IsFalse(world.Manager.GetComponentData<LandOrder>(world.Units[3]).HasGoal);

            probe.Drop = Bank;
            Next(world, probe);
            Next(world, probe);
            Assert.AreEqual(Landed, Next(world, probe).Result);
            var renewed = probe.Frame.TaskForce.Legs.Single(l => l.Granted.Squad.Leader == passenger.Passenger);
            Assert.AreNotEqual(original.Squad, renewed.Granted.Squad);
            Assert.AreEqual(AtlasCommandResult.Stale, renewed.Result);
            probe.Replay = null;
            world.Step(15);
            world.Ai.Update();
            var march = probe.Frame.TaskForce.Legs.Single(l => l.Granted.Squad.Leader == passenger.Passenger);
            Assert.AreEqual(AtlasCommandResult.Changed, march.Result);
            Assert.AreEqual(Goal, world.Manager.GetComponentData<LandOrder>(world.Units[3]).GoalCell);

            // 下一轮只维持坦克的远行令。即使运输机仍在附近，也不能为无效预约清掉它的航令。
            probe.March = false;
            probe.Load = true;
            var flightGoal = new int2(10, 15);
            world.Manager.SetComponentData(world.Units[2], new LandOrder { HasGoal = true, GoalCell = flightGoal });
            world.Step(15);
            world.Ai.Update();
            Assert.AreEqual(AtlasCommandResult.Unavailable, probe.Frame.Rejected.Single().Reason);
            Assert.IsEmpty(probe.Frame.Progress);
            Assert.AreEqual(0, world.Manager.GetBuffer<AtlasTransportCommand>(world.Match).Length);
            world.Step();
            var flight = world.Manager.GetComponentData<LandOrder>(world.Units[2]);
            Assert.IsTrue(flight.HasGoal);
            Assert.AreEqual(flightGoal, flight.GoalCell);
        }

        [Test]
        public void CompetingTransportsNeverDoubleCountPassenger()
        {
            var probe = new Probe();
            using var world = Start(probe, true);
            var submitted = probe.Frame.Progress.Single();
            Assert.AreEqual(AtlasCommandResult.Unavailable, probe.Frame.Rejected.Single().Reason);
            Assert.AreEqual(1, world.Manager.GetBuffer<AtlasTransportCommand>(world.Match).Length);
            Assert.AreEqual(Accepted, Next(world, probe).Result);
            int TotalQueued() => world.Manager.GetBuffer<AtlasTransportTaskEntry>(world.Units[2]).Length +
                world.Manager.GetBuffer<AtlasTransportTaskEntry>(world.Units[4]).Length;
            Assert.AreEqual(1, TotalQueued());
            var loaded = Next(world, probe);
            Assert.AreEqual(Embarked, loaded.Result);
            Assert.AreEqual(submitted.Transport, loaded.Transport);
            Assert.AreEqual(0, TotalQueued());
            var host = world.Manager.GetComponentData<EmbarkedState>(world.Units[3]).HostEntity;
            Assert.AreEqual(loaded.Transport, world.Manager.GetComponentData<SimId>(host).Value);
            Assert.AreEqual(1, world.Manager.GetBuffer<EmbarkedPassenger>(world.Units[2]).Length +
                world.Manager.GetBuffer<EmbarkedPassenger>(world.Units[4]).Length);

            // 分别在仿真受理前、受理后撤销原预约。换机无需多等一个决策周期。
            foreach (bool accepted in new[] { false, true })
            {
                var transfer = new Probe();
                using var other = Start(transfer, true);
                var old = transfer.Frame.Progress.Single();
                if (accepted) Assert.AreEqual(Accepted, Next(other, transfer).Result);
                var commands = other.Manager.GetBuffer<AtlasTransportCommand>(other.Match);
                commands.Add(new AtlasTransportCommand
                {
                    SeatIndex = 4, TransportSimId = old.Transport,
                    Kind = AtlasTransportCommandKind.Cancel, Sequence = commands.Length
                });
                transfer.SkipTransport = old.Transport;
                transfer.Load = true;
                var replacement = Next(other, transfer);
                var previous = transfer.Frame.Observed.Single();
                Assert.AreEqual(accepted ? Interrupted : Rejected, previous.Result);
                Assert.AreEqual(old.Transport, previous.Transport);
                Assert.AreEqual(Submitted, replacement.Result);
                Assert.AreNotEqual(old.Transport, replacement.Transport);
                Assert.AreEqual(old.Passenger, replacement.Passenger);
                Assert.AreEqual(Accepted, Next(other, transfer).Result);
                Assert.AreEqual(Embarked, Next(other, transfer).Result);
            }
        }

        [Test]
        public void BlockedDropKeepsCargoAndAllowsExplicitRedirection()
        {
            var probe = new Probe();
            using var world = Start(probe);
            Next(world, probe);
            Assert.AreEqual(Embarked, Next(world, probe).Result);
            probe.Drop = Water;
            var order = Next(world, probe);
            Assert.AreEqual(Submitted, order.Result);
            var progress = Next(world, probe);
            for (int i = 0; i < 30 && progress.Result == Accepted; i++) progress = Next(world, probe);
            Assert.AreEqual(Blocked, progress.Result);
            for (int i = 0; i < 3; i++)
            {
                Assert.AreEqual(Blocked, Next(world, probe).Result);
                var state = world.Manager.GetComponentData<AtlasTransportState>(world.Units[2]);
                Assert.IsFalse(state.AllowRelocate);
                Assert.Less(math.distance(state.TargetPosition, Water), .002f);
                Assert.IsTrue(Aboard(world));
            }

            probe.Drop = Bank;
            var redirect = Next(world, probe);
            Assert.AreEqual(Blocked, probe.Frame.Observed.Single().Result);
            Assert.AreEqual(Submitted, redirect.Result);
            Assert.AreEqual(order.Load.Mission, redirect.Current.Mission);
            Assert.AreEqual(Bank, redirect.Current.Target);
            Assert.IsTrue(redirect.Aboard);
            progress = Next(world, probe);
            for (int i = 0; i < 30 && progress.Result == Accepted; i++) progress = Next(world, probe);
            Assert.AreEqual(Landed, progress.Result);
            Assert.IsFalse(Aboard(world));
            Assert.LessOrEqual(math.distance(world.Pose(3).Position, Bank), 3.01f);
        }
    }
}

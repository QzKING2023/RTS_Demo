using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using static RtsDemo.AI.AtlasTeamObservation;

namespace RtsDemo.Tests
{
    public class AtlasReconTests
    {
        static readonly int2 East = new(24, 10);
        static readonly int2 West = new(5, 10);

        sealed class Probe : IFactionDoctrine, IAtlasReconPolicy
        {
            readonly AtlasRecon recon = new();
            AtlasSquadSnapshot squads;
            public Faction Faction => Faction.Atlas;
            public int2 Area = East;
            public bool SearchLastSignal;
            public AtlasReconFrame Frame;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                squads = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, 60), squads);
                Frame = recon.Decide(context, squads, this);
            }

            public int2 SearchArea(AtlasTheaterSummary theater, AtlasTeamObservation observation,
                IReadOnlyList<AtlasReconContact> contacts)
            {
                Assert.AreEqual(theater.Tick, observation.Tick);
                return SearchLastSignal && contacts.Any(c => c.NeedsSearch)
                    ? contacts.Single(c => c.NeedsSearch).Cell : Area;
            }

            public (uint Commander, bool Dispatch) Assign(int2 area, IReadOnlyList<AtlasCommandSummary> reports,
                AtlasCommandSummary recipient) => (7, recipient.Key == reports.Single().Key);

            public AtlasCommandAction Local(int2 area, AtlasMarchAuthority authority, AtlasSquad squad) =>
                squad.Order.HasGoal && squad.Order.GoalCell.Equals(area)
                    ? AtlasCommandAction.Keep : AtlasCommandAction.Change;
        }

        static CombatTestWorld Start(Probe probe, bool radar = false)
        {
            var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 111),
                CombatTestWorld.Funded(4, 37, 3, 175, 111)
            }, 42, 20, configure: unit =>
            {
                unit.Combat.OpticalRange = radar ? 8 : 32;
                unit.Combat.RadarRange = radar ? 24 : 0;
                unit.Weapon = default;
            });
            world.EnableAi(73, 0);
            world.Ai.Registry.Register(probe);
            world.Place(world.Units[1], 62, 42);
            world.Place(world.Units[3], 62, 58);
            world.Step(15);
            world.Ai.Update();
            return world;
        }

        static LandOrder Current(CombatTestWorld world) =>
            world.Manager.GetComponentData<LandOrder>(world.Units[1]);

        static void Advance(CombatTestWorld world)
        {
            world.Step(15);
            world.Ai.Update();
        }

        [Test]
        public void PolicyAreaChangesRealScoutOrders()
        {
            float Run(int2 area)
            {
                var probe = new Probe { Area = area };
                using var world = Start(probe);
                var receipt = probe.Frame.Receipts.Single();
                Assert.AreEqual(area, probe.Frame.RequestedArea);
                Assert.AreEqual(area, receipt.HeadquartersTarget);
                Assert.AreEqual(area, receipt.TheaterTarget);
                Assert.AreEqual(AtlasCommandResult.Changed, receipt.Result);
                Assert.AreEqual(AiObjectiveKind.Scout, receipt.Request.Objective);
                var executed = receipt.Execution.Single();
                Assert.AreEqual(Current(world), executed.After);
                Assert.AreEqual(area, executed.After.GoalCell);
                Assert.IsFalse(executed.After.FocusVisibleCore);
                Assert.IsTrue(world.Events.Any(e => e.EventKind == AiEventKind.ObjectiveAssigned &&
                    e.ActorSimId == executed.Member && e.Objective == AiObjectiveKind.Scout &&
                    e.TargetCell.Equals(area)));
                float start = world.Pose(1).Position.x;
                world.Step(15);
                return world.Pose(1).Position.x - start;
            }

            Assert.Greater(Run(East), 0);
            Assert.Less(Run(West), 0);
        }

        [Test]
        public void AnonymousLossNeverFollowsHiddenMotion()
        {
            (AtlasReconFrame Lost, AtlasReconFrame Later, float X) Run(int hiddenGoal)
            {
                var probe = new Probe { SearchLastSignal = true };
                using var world = Start(probe, true);
                var first = probe.Frame;
                var echo = first.Observation.Contacts.Single();
                Assert.AreEqual(ContactKind.Anonymous, echo.Kind);
                Assert.AreEqual(IntelMask.Radar, echo.Mask);
                Assert.IsNull(echo.Visual);
                Assert.AreEqual(new float2(62, 58), echo.Position);
                world.Place(world.Units[1], 88, 42);
                world.Place(world.Units[3], 118, 70);
                Advance(world);
                var lost = probe.Frame;
                Assert.IsEmpty(lost.Observation.Contacts);
                var record = lost.Contacts.Single();
                Assert.AreEqual(AtlasReconState.Lost, record.State);
                Assert.IsTrue(record.NeedsSearch);
                Assert.AreEqual(lost.Observation.Tick, record.LostTick);
                Assert.AreEqual(first.Observation.Tick, record.LastObservedTick);
                var history = record.Samples.Single();
                Assert.AreEqual(ContactKind.History, history.Kind);
                Assert.IsNull(history.Visual);
                Assert.AreEqual(echo.Position, history.Position);
                Assert.AreEqual(new int2(15, 14), lost.RequestedArea);
                Assert.AreEqual(AtlasCommandResult.Changed, lost.Receipts.Single().Result);
                Assert.AreEqual(lost.RequestedArea, Current(world).GoalCell);
                Assert.IsFalse(Current(world).FocusVisibleCore);
                // 两局在失联时仍完全一致。随后只让迷雾中的敌车分别向东、西行驶。
                world.Manager.SetComponentData(world.Units[3], new LandOrder
                {
                    HasGoal = true, GoalCell = new int2(hiddenGoal, 17)
                });
                Advance(world);
                var later = probe.Frame;
                Assert.IsEmpty(later.Observation.Contacts);
                var prior = later.Contacts.Single();
                Assert.AreEqual(AtlasReconState.History, prior.State);
                Assert.IsTrue(prior.NeedsSearch);
                Assert.AreEqual(record.LostTick, prior.LostTick);
                CollectionAssert.AreEqual(record.Samples, prior.Samples);
                Assert.AreEqual(AtlasCommandResult.Kept, later.Receipts.Single().Result);
                Assert.AreEqual(lost.RequestedArea, Current(world).GoalCell);
                return (lost, later, world.Pose(3).Position.x);
            }

            var left = Run(20);
            var right = Run(38);
            Assert.Less(left.X, 118);
            Assert.Greater(right.X, 118);
            Assert.AreEqual(left.Lost.Observation, right.Lost.Observation);
            Assert.AreEqual(left.Later.Observation, right.Later.Observation);
            CollectionAssert.AreEqual(left.Later.Contacts.Single().Samples, right.Later.Contacts.Single().Samples);
            Assert.AreEqual(left.Later.RequestedArea, right.Later.RequestedArea);
            Assert.AreEqual(left.Later.Receipts.Single().Request, right.Later.Receipts.Single().Request);
            CollectionAssert.AreEqual(left.Later.Receipts.Single().Execution, right.Later.Receipts.Single().Execution);

            CheckRadarTransitions();
            CheckSonarRevisit();
        }

        static void CheckRadarTransitions()
        {
            var probe = new Probe();
            using var game = Start(probe, true);
            game.Place(game.Units[1], 88, 42);
            Advance(game);
            Assert.IsTrue(probe.Frame.Contacts.Single().NeedsSearch);
            game.Place(game.Units[1], 62, 42);
            Advance(game);
            var fresh = probe.Frame.Contacts.Single();
            Assert.AreEqual(AtlasReconState.Discovered, fresh.State);
            Assert.AreEqual(ContactKind.Anonymous, fresh.Samples.Single().Kind);
            Assert.IsNull(fresh.Samples.Single().Visual);
            Assert.AreEqual(game.State.Tick + 1, fresh.LastObservedTick);
            Assert.IsNull(fresh.LostTick);

            game.Place(game.Units[1], 62, 54);
            Advance(game);
            var visual = probe.Frame.Observation.Contacts.Single();
            Assert.AreEqual(ContactKind.Optical, visual.Kind);
            Assert.IsFalse(probe.Frame.Contacts.Any(c => c.NeedsSearch));
            game.Place(game.Units[1], 62, 42);
            Advance(game);
            var radar = probe.Frame.Observation.Contacts.Single();
            Assert.AreEqual(ContactKind.Anonymous, radar.Kind);
            Assert.IsNull(radar.Visual);
            var remembered = probe.Frame.Contacts.Single(c => c.Samples[0].Visual.HasValue);
            Assert.AreEqual(ContactKind.History, remembered.Samples.Single().Kind);
            Assert.AreEqual(visual.ObservedTick, remembered.LastObservedTick);
            Assert.AreEqual(visual.Visual, remembered.Samples.Single().Visual);
            Assert.IsFalse(probe.Frame.Contacts.Any(c => c.NeedsSearch));

            game.Manager.SetComponentData(game.Units[3], new LandOrder
            {
                HasGoal = true, GoalCell = new int2(24, 14)
            });
            Advance(game);
            Assert.GreaterOrEqual(probe.Frame.Observation.Contacts.Single().Position.x, 64f);
            Assert.IsFalse(probe.Frame.Contacts.Any(c => c.NeedsSearch));
        }

        static void CheckSonarRevisit()
        {
            var cells = new MapCell[24 * 24];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i % 24 < 3 || i % 24 >= 21 ? ElevationTier.Plains : ElevationTier.Seabed);
            var map = new MapBlueprint(new int2(24), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, System.Array.Empty<int2>(), bakeCliffs: true);
            using var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 1, 2, 175, 117),
                CombatTestWorld.Funded(4, 22, 20, 175, 104)
            } }, unit =>
            {
                unit.Combat.OpticalRange = unit.UnitId == 117 ? 24 : 0;
                unit.Combat.RadarRange = 0;
                if (unit.UnitId == 104) unit.Space.Band = HeightBand.Deep;
                if (unit.UnitId is 117 or 104) unit.Weapon = default;
            });
            var probe = new Probe { Area = new int2(7, 11) };
            game.EnableAi(73, 0);
            game.Ai.Registry.Register(probe);
            var ship = game.Units[1];
            game.Place(ship, 30, 30);
            game.Place(game.Units[3], 30, 45);
            Advance(game);
            var sonar = probe.Frame.Observation.Contacts.Single();
            Assert.AreEqual(IntelMask.Sonar, sonar.Mask);
            Assert.AreEqual(CombatDomain.Submerged, sonar.Domain);
            game.Manager.SetComponentData(ship, new EnergyConsumer { SonarPaused = true });
            game.Place(ship, 30, 42);
            Advance(game);
            Assert.IsEmpty(probe.Frame.Observation.Contacts);
            Assert.IsTrue(probe.Frame.Contacts.Single().NeedsSearch);
            game.Place(game.Units[3], 74, 70);
            Advance(game);
            var pending = probe.Frame.Contacts.Single();
            Assert.IsTrue(pending.NeedsSearch);
            Assert.IsNull(pending.ClearedTick);
            Assert.Less(math.distance(game.Pose(1).Position, sonar.Position), 6f);
            game.Manager.SetComponentData(ship, new EnergyConsumer());
            Advance(game);
            var cleared = probe.Frame.Contacts.Single();
            Assert.IsEmpty(probe.Frame.Observation.Contacts);
            Assert.IsFalse(cleared.NeedsSearch);
            Assert.AreEqual(game.State.Tick + 1, cleared.ClearedTick);
            Assert.AreEqual(sonar.ObservedTick, cleared.LastObservedTick);
            Assert.AreEqual(pending.LostTick, cleared.LostTick);
            Assert.AreEqual(ContactKind.History, cleared.Samples.Single().Kind);
            Assert.AreEqual(sonar.Position, cleared.Samples.Single().Position);
        }

        [Test]
        public void OpticalDiscoveryLossAndRediscoveryUseLegalTicks()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var first = probe.Frame.Contacts.Single();
            Assert.AreEqual(AtlasReconState.Discovered, first.State);
            Assert.AreEqual(ContactKind.Optical, first.Samples.Single().Kind);
            Assert.AreEqual(111, first.Samples.Single().Visual.Value.UnitId);
            Assert.AreEqual(world.State.Tick + 1, first.LastObservedTick);

            Advance(world);
            uint seen = world.State.Tick + 1;
            Assert.AreEqual(AtlasReconState.Present, probe.Frame.Contacts.Single().State);
            Assert.AreEqual(seen, probe.Frame.Contacts.Single().LastObservedTick);
            world.Place(world.Units[3], 130, 70);
            Advance(world);
            uint lostTick = world.State.Tick + 1;
            var lost = probe.Frame.Contacts.Single();
            Assert.AreEqual(AtlasReconState.Lost, lost.State);
            Assert.AreEqual(lostTick, lost.LostTick);
            Assert.AreEqual(seen, lost.LastObservedTick);
            Assert.AreEqual(ContactKind.History, lost.Samples.Single().Kind);
            Assert.AreEqual(new float2(62, 58), lost.Samples.Single().Position);
            Assert.AreEqual(0, probe.Frame.Observation.CurrentCount);
            Assert.IsFalse(lost.NeedsSearch);
            Assert.AreEqual(lostTick, lost.ClearedTick);

            Advance(world);
            var history = probe.Frame.Contacts.Single();
            Assert.AreEqual(AtlasReconState.History, history.State);
            Assert.AreEqual(lostTick, history.LostTick);
            Assert.AreEqual(seen, history.LastObservedTick);
            Assert.AreEqual(lostTick, history.ClearedTick);
            world.Place(world.Units[3], 62, 58);
            Advance(world);
            var again = probe.Frame.Contacts.Single();
            Assert.AreEqual(AtlasReconState.Rediscovered, again.State);
            Assert.AreEqual(ContactKind.Optical, again.Samples.Single().Kind);
            Assert.AreEqual(world.State.Tick + 1, again.LastObservedTick);
            Assert.IsNull(again.LostTick);
        }

        [Test]
        public void RejectedAreaPreservesCurrentMission()
        {
            var probe = new Probe();
            using var world = Start(probe);
            var original = Current(world);
            Assert.IsTrue(original.HasGoal);
            Assert.AreEqual(East, original.GoalCell);
            probe.Area = new int2(-1, 10);
            Advance(world);
            var rejected = probe.Frame.Receipts.Single();
            Assert.AreEqual(probe.Area, rejected.Request.Target);
            Assert.AreEqual(AtlasCommandResult.InvalidTarget, rejected.Result);
            Assert.IsEmpty(rejected.Execution);
            Assert.AreEqual(original, Current(world));
            float start = world.Pose(1).Position.x;
            world.Step(15);
            Assert.Greater(world.Pose(1).Position.x, start);
        }
    }
}

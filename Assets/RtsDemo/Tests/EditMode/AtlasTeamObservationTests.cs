using System;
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
    public class AtlasTeamObservationTests
    {
        sealed class Observer : IFactionDoctrine
        {
            public Faction Faction => Faction.Atlas;
            public AtlasTeamObservation Snapshot;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                Snapshot = Capture(context, 3, Snapshot);
            }
        }

        static Observer Attach(CombatTestWorld game)
        {
            var observer = new Observer();
            game.EnableAi(73, 0);
            game.Ai.Registry.Register(observer);
            game.Step(14);
            return observer;
        }

        static CombatTestWorld Channel(float x)
        {
            var cells = new MapCell[24 * 24];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell(i % 24 < 3 || i % 24 >= 21 ? ElevationTier.Plains : ElevationTier.Seabed);
            var map = new MapBlueprint(new int2(24), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, new[] { new int2(8, 7) }, bakeCliffs: true);
            var game = new CombatTestWorld(map, new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 1, 2, 175, 117),
                CombatTestWorld.Funded(4, 22, 20, 175, 104)
            } }, unit =>
            {
                unit.Combat.OpticalRange = unit.Combat.RadarRange = 0;
                if (unit.UnitId == 117)
                {
                    unit.Combat.SonarRange = 24;
                    unit.Combat.OpticalRange = 8;
                }
                if (unit.UnitId == 117 || unit.UnitId == 104) unit.Weapon = default;
            });
            game.Place(game.Units[1], 30, 30);
            game.Place(game.Units[3], x, 45);
            return game;
        }

        static AtlasTeamObservation Sonar(float depth, float x)
        {
            using var game = Channel(x);
            var observer = Attach(game);
            var pose = game.Pose(3);
            pose.Elevation = game.Map.WaterY - depth;
            game.Manager.SetComponentData(game.Units[3], pose);
            game.Step();
            Assert.That(game.Pose(3).Elevation, Is.EqualTo(pose.Elevation));
            var echo = game.Manager.GetComponentData<TeamIntel>(game.Units[3]).Team0;
            Assert.That(echo.Mask, Is.EqualTo(IntelMask.Sonar));
            game.Ai.Update();
            var snapshot = observer.Snapshot;
            Assert.That(snapshot.CurrentCount, Is.EqualTo(1));
            var row = snapshot.Contacts[0];
            Assert.That(row.Kind, Is.EqualTo(ContactKind.Anonymous));
            Assert.That(row.Mask, Is.EqualTo(echo.Mask));
            Assert.That(row.Domain, Is.EqualTo(CombatDomain.Submerged));
            Assert.That(row.Position, Is.EqualTo(echo.Position));
            Assert.That(row.Velocity, Is.EqualTo(float2.zero));
            Assert.That(row.Visual, Is.Null);
            Assert.That(snapshot.Contacts[1].Kind, Is.EqualTo(ContactKind.Padding));
            return snapshot;
        }

        [Test]
        public void NegativeCapacityIsRejected()
        {
            var error = Assert.Throws<ArgumentOutOfRangeException>(() => Capture(new DoctrineContext(), -1));
            Assert.That(error.ParamName, Is.EqualTo("capacity"));
        }

        [Test]
        public void VisibleEmptySeabedDepositIsUnoccupiedDespiteBuildingRestrictions()
        {
            using var game = Channel(30);
            var observer = Attach(game);
            game.Step();
            game.Ai.Update();
            Assert.That(observer.Snapshot.Deposits[0].Cell, Is.EqualTo(new int2(8, 7)));
            Assert.That(observer.Snapshot.Deposits[0].Occupied, Is.False);
        }

        [Test]
        public void LostSonarBecomesAnonymousHistoryWithoutFollowingTheSubmarine()
        {
            using var game = Channel(30);
            var observer = Attach(game);
            game.Step();
            game.Ai.Update();
            var first = observer.Snapshot;
            Assert.That(first.Contacts[0].Kind, Is.EqualTo(ContactKind.Anonymous));
            game.Place(game.Units[3], 66, 62);
            game.Step(15);
            game.Ai.Update();
            var history = observer.Snapshot.Contacts[0];
            Assert.That(history.Kind, Is.EqualTo(ContactKind.History));
            Assert.That(history.Mask, Is.EqualTo(IntelMask.Sonar));
            Assert.That(history.Position, Is.EqualTo(new float2(30, 45)));
            Assert.That(history.ObservedTick, Is.EqualTo(first.Tick));
            Assert.That(history.Visual, Is.Null);
        }

        [Test]
        public void SameSonarEchoIgnoresHiddenDepthButHorizontalPositionChangesInput()
        {
            var shallow = Sonar(1.75f, 30);
            Assert.That(Sonar(5.75f, 30), Is.EqualTo(shallow));
            Assert.That(Sonar(1.75f, 34), Is.Not.EqualTo(shallow));
        }

        static CombatTestWorld MiningWorld(bool visible, int mine, out Observer observer)
        {
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 175),
                CombatTestWorld.Funded(4, 37, 6, 175, 107)
            }, 42, 18, deposits: new[] { new int2(18, 6), new int2(14, 6) }, configure: unit =>
            {
                unit.Combat.RadarRange = 0;
                unit.Combat.OpticalRange = visible ? 32 : 8;
            });
            game.Place(game.Units[0], 50, 42);
            game.Place(game.Units[2], 4 * mine + 2, 26);
            observer = Attach(game);
            game.Step();
            game.Ai.Update();
            return game;
        }

        static AtlasTeamObservation Mines(bool visible, int mine)
        {
            using var game = MiningWorld(visible, mine, out var observer);
            var snapshot = observer.Snapshot;
            Assert.That(snapshot.Deposits.Count, Is.EqualTo(2));
            Assert.That(snapshot.Deposits[0].Cell, Is.EqualTo(new int2(14, 6)));
            Assert.That(snapshot.Deposits[1].Cell, Is.EqualTo(new int2(18, 6)));
            Assert.That(snapshot.CurrentCount, Is.EqualTo(visible ? 1 : 0));
            return snapshot;
        }

        [Test]
        public void HiddenExtractorLeavesInputUnchangedWhileVisibleOccupancyDistinguishesEmptyFromUnknown()
        {
            var fog = Mines(false, 14);
            Assert.That(fog.Deposits[0].Occupied, Is.Null);
            Assert.That(fog.Deposits[1].Occupied, Is.Null);
            Assert.That(Mines(false, 18), Is.EqualTo(fog));

            var visible = Mines(true, 14);
            Assert.That(visible.Deposits[0].Occupied, Is.True);
            Assert.That(visible.Deposits[1].Occupied, Is.False);
            var moved = Mines(true, 18);
            Assert.That(moved.Deposits[0].Occupied, Is.False);
            Assert.That(moved.Deposits[1].Occupied, Is.True);
            Assert.That(moved, Is.Not.EqualTo(visible));
        }

        [Test]
        public void OwnExtractorSiteOccupiesDepositWithoutOpticalCoverage()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 175, 107),
                CombatTestWorld.Funded(4, 37, 6, 175)
            }, 42, 18, deposits: new[] { new int2(14, 6), new int2(15, 6) },
                configure: unit => unit.Combat.OpticalRange = 0);
            game.Place(game.Units[1], 58, 26);
            var observer = Attach(game);
            game.Step();
            game.Manager.SetComponentData(game.Units[1], new AtlasBuilding { SiteOrderId = 1 });
            game.Ai.Update();
            Assert.That(observer.Snapshot.Deposits[0].Occupied, Is.True);
            Assert.That(observer.Snapshot.Deposits[1].Occupied, Is.Null);
        }

        [Test]
        public void ContinuousOpticalContactDoesNotCrowdOutLostContactAcrossDecisions()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 6, 175),
                CombatTestWorld.Funded(4, 37, 6, 175, 107, 107)
            }, 42, 18, deposits: new[] { new int2(14, 6), new int2(18, 6), new int2(30, 6) },
                configure: unit =>
                {
                    unit.Combat.OpticalRange = 32;
                    unit.Combat.RadarRange = 0;
                });
            game.Place(game.Units[0], 50, 42);
            game.Place(game.Units[2], 58, 26);
            game.Place(game.Units[3], 74, 26);
            var observer = Attach(game);
            game.Step();
            game.Ai.Update();
            var first = observer.Snapshot;
            Assert.That(first.CurrentCount, Is.EqualTo(2));
            game.Place(game.Units[3], 122, 26);
            for (int i = 1; i <= 3; i++)
            {
                game.Step(15);
                game.Ai.Update();
                var next = observer.Snapshot;
                Assert.That(next.Tick, Is.EqualTo(first.Tick + i * 15));
                Assert.That(next.CurrentCount, Is.EqualTo(1));
                Assert.That(next.Contacts[0].Kind, Is.EqualTo(ContactKind.Optical));
                Assert.That(next.Contacts[0].Position, Is.EqualTo(new float2(58, 26)));
                Assert.That(next.Contacts[1].Kind, Is.EqualTo(ContactKind.History));
                Assert.That(next.Contacts[1].Position, Is.EqualTo(new float2(74, 26)));
                Assert.That(next.Contacts[1].ObservedTick, Is.EqualTo(first.Tick));
                Assert.That(next.Contacts[2].Kind, Is.EqualTo(ContactKind.Padding));
            }
        }

        [Test]
        public void LostOpticalContactKeepsLastObservedTickAndPositionSeparateFromPadding()
        {
            using var game = MiningWorld(true, 14, out var observer);
            var first = observer.Snapshot;
            var seen = first.Contacts[0];
            Assert.That(seen.Kind, Is.EqualTo(ContactKind.Optical));
            Assert.That(seen.Visual.Value.UnitId, Is.EqualTo(107));
            Assert.That(seen.Position, Is.EqualTo(new float2(58, 26)));

            game.Place(game.Units[0], 14, 42);
            game.Place(game.Units[2], 74, 26);
            game.Step(15);
            game.Ai.Update();
            var next = observer.Snapshot;
            Assert.That(next.Tick, Is.GreaterThan(first.Tick));
            Assert.That(next.CurrentCount, Is.Zero);
            Assert.That(next.Deposits[0].Occupied, Is.Null);
            Assert.That(next.Contacts[0].Kind, Is.EqualTo(ContactKind.History));
            Assert.That(next.Contacts[0].ObservedTick, Is.EqualTo(first.Tick));
            Assert.That(next.Contacts[0].Position, Is.EqualTo(seen.Position));
            Assert.That(next.Contacts[1].Kind, Is.EqualTo(ContactKind.Padding));
            Assert.That(first.Contacts[0].Kind, Is.EqualTo(ContactKind.Optical));
            Assert.That(first.Deposits[0].Occupied, Is.True);
        }
    }
}

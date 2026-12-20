using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class SpectatorOrchestratorAndTelemetryTests
    {
        [TestCase("0")]
        [TestCase("17")]
        [TestCase("4294967295")]
        public void PlayerDuelSharesTheOrdinaryConfiguration(string seed)
        {
            var duel = SpectatorBootstrap.ParseAtlasDuel("RTS.exe", "-screen-width", "1280",
                "-atlasDuel", seed, "-logFile", "match.log");
            var expected = MatchLaunchConfig.CreateAtlasDuel(uint.Parse(seed, CultureInfo.InvariantCulture));
            Assert.That(duel.Seed, Is.EqualTo(expected.Seed));
            Assert.That(duel.MapPreset, Is.EqualTo(expected.MapPreset));
            Assert.That(duel.AtlasOpening, Is.EqualTo(expected.AtlasOpening));
            Assert.That(duel.Scenario, Is.Null);
            CollectionAssert.AreEqual(expected.Seats, duel.Seats);
        }

        [Test]
        public void WithoutADuelRequestTheSceneKeepsItsOwnSetup()
        {
            Assert.That(SpectatorBootstrap.ParseAtlasDuel(), Is.Null);
            Assert.That(SpectatorBootstrap.ParseAtlasDuel("-benchmark4v4", "-seed", "17"), Is.Null);
            Assert.That(SpectatorBootstrap.ParseAtlasDuel("-screen-width", "1280"), Is.Null);
        }

        [TestCase("-atlasDuel")]
        [TestCase("-atlasDuel -screen-width 1280")]
        [TestCase("-atlasDuel -1")]
        [TestCase("-atlasDuel +17")]
        [TestCase("-atlasDuel 1.5")]
        [TestCase("-atlasDuel 4294967296")]
        [TestCase("-atlasDuel 17 -atlasDuel 73")]
        [TestCase("-atlasDuel 17 73")]
        [TestCase("-atlasDuel=17")]
        [TestCase("--atlasDuel 17")]
        [TestCase("-benchmark4v4 -atlasDuel 17")]
        [TestCase("-atlasDuelEvidence relative")]
        [TestCase("-atlasDuel 17 -atlasDuelEvidence")]
        [TestCase("-atlasDuel 17 -atlasDuelEvidence relative")]
        [TestCase("-atlasDuel 17 --atlasDuelEvidence relative")]
        [TestCase("-atlasDuel 17 -atlasDuelEvidence=relative")]
        [TestCase("-atlasDuel 17 -atlasDuelEvidence a -atlasDuelEvidence b")]
        public void InvalidDuelRequestCannotSilentlyStartAnotherMatch(string arguments)
        {
            var error = Assert.Throws<ArgumentException>(() => SpectatorBootstrap.ParseAtlasDuel(arguments.Split(' ')));
            Assert.That(error.Message, Does.Contain("-atlasDuel"));
        }

        [Test]
        public void EvidenceRequiresAnExplicitDuelAndDoesNotOpenTheDirectoryWhileParsing()
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            var request = new[] { "-atlasDuelEvidence", path };
            Assert.Throws<ArgumentException>(() => SpectatorBootstrap.ParseAtlasDuel(request));
            var duel = SpectatorBootstrap.ParseAtlasDuel("-atlasDuelEvidence", path, "-atlasDuel", "73");
            Assert.That(duel.Seed, Is.EqualTo(73));
            Assert.That(System.IO.Directory.Exists(path), Is.False);
        }

        [Test]
        public void PlayerEvidenceRejectsAnExistingDirectoryAndNonRenderingModes()
        {
            var existing = System.IO.Path.GetTempPath();
            var fresh = System.IO.Path.Combine(existing, Guid.NewGuid().ToString("N"));
            Assert.Throws<ArgumentException>(() =>
                SpectatorBootstrap.ParseAtlasDuel("-atlasDuel", "17", "-atlasDuelEvidence", existing));
            foreach (var mode in new[] { "-nographics", "-batchmode" })
                Assert.Throws<ArgumentException>(() =>
                    SpectatorBootstrap.ParseAtlasDuel(mode, "-atlasDuel", "17", "-atlasDuelEvidence", fresh));
            Assert.That(System.IO.Directory.Exists(fresh), Is.False);
        }

        [TestCase(AiEventKind.MineAwaitingFunds, "Mine needs resources")]
        [TestCase(AiEventKind.MineBudgetDeferred, "Saving for a mine")]
        [TestCase(AiEventKind.GeneratorAwaitingEnergy, "Need energy to rebuild")]
        [TestCase(AiEventKind.FactoryAwaitingFunds, "Factory needs resources")]
        [TestCase(AiEventKind.FactoryRebuildAwaitingFunds, "Need resources to rebuild factory")]
        [TestCase(AiEventKind.FactoryRebuildAwaitingPower, "Need power to rebuild factory")]
        [TestCase(AiEventKind.FactoryRebuildAwaitingSite, "No open factory site in reach")]
        [TestCase(AiEventKind.FactoryRebuildAwaitingBuilder, "Waiting for a factory builder")]
        public void WaitingReasonsAreReadableInBothTheFeedAndTheEventList(AiEventKind kind, string label)
        {
            var entry = new AiDoctrineEvent { Faction = Faction.Atlas, EventKind = kind };
            Assert.That(SpectatorFormatters.FormatDoctrineEventLabel(kind), Is.EqualTo(label));
            Assert.That(SpectatorFormatters.FormatDoctrineSummary(entry), Does.EndWith(label));
        }

        [Test]
        public void FundedConstructionReportsNegativeSeatAndTeamFlux()
        {
            var seats = new[] { StreamingEconomyTests.Seat(0,106,107), StreamingEconomyTests.Seat(4) };
            seats[0].StartingMass = seats[0].StartingEnergy = 100;
            using var world = new CombatTestWorld(seats, deposits: new[] { new int2(5,3) }, configure: asset =>
            {
                StreamingEconomyTests.Quiet(asset);
                if (asset.UnitId == 101) asset.Economy.EnergyGeneration = 6;
                if (asset.UnitId == 109)
                {
                    asset.Combat.BuildTime = 1;
                    asset.Combat.MassCost = asset.Combat.EnergyCost = 30;
                }
            });
            world.Place(world.Units[2],22,14);
            world.Place(world.Units[1],14,14);
            StreamingEconomyTests.AddOrder(world,1,WorkKind.Construction,109,new float2(14,18));
            StreamingEconomyTests.Assign(world,1,1);
            world.StepEconomy();
            var snapshot = new SpectatorTelemetrySnapshot();
            new SpectatorTelemetryCollector().Sample(world.Manager,world.Match,null,snapshot,0);
            var seat = snapshot.Seats[0];
            Assert.That(seat.NetMassPerSecond, Is.EqualTo(-26).Within(.001));
            Assert.That(seat.NetEnergyPerSecond, Is.EqualTo(-24).Within(.001));
            Assert.That(snapshot.TeamAlpha.NetMassPerSecond, Is.EqualTo(seat.NetMassPerSecond));
            Assert.That(snapshot.TeamAlpha.NetEnergyPerSecond, Is.EqualTo(seat.NetEnergyPerSecond));
        }

        [Test]
        public void PresetsBuildPairedDrySpawns(
            [Values(1, 2, 3, 4)] int seatsPerTeam,
            [Values(MapPreset.TwinStraits, MapPreset.SplitBasin, MapPreset.HighCliffs)] MapPreset preset)
        {
            var config = MatchLaunchConfig.CreateDefault(seatsPerTeam, preset, 123);
            var map = config.BuildMap();
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            var setup = config.BuildMatchSetup(map, catalog);
            var repeated = config.BuildMatchSetup(config.BuildMap(), catalog);
            Assert.That(setup.Seats.Length, Is.EqualTo(seatsPerTeam * 2));
            Assert.That(config.GetAiControlledSeatIndices().Count, Is.EqualTo(setup.Seats.Length));
            var anchors = new HashSet<int2>();
            for (int i = 0; i < setup.Seats.Length; i++)
            {
                var seat = setup.Seats[i];
                Assert.That(seat.OverrideTeam, Is.True);
                Assert.That(seat.Loadout[0].UnitId, Is.EqualTo(101 + 100 * (int)seat.Faction));
                Assert.That(anchors.Add(seat.Anchor), Is.True);
                Assert.That(map[seat.Anchor].Tier, Is.EqualTo(ElevationTier.Plains));
                Assert.That(map[seat.Anchor].Ramp, Is.EqualTo(RampDirection.None));
                Assert.That(seat.Anchor, Is.EqualTo(repeated.Seats[i].Anchor));
                if (i < seatsPerTeam)
                    Assert.That(setup.Seats[i + seatsPerTeam].Anchor,
                        Is.EqualTo(MapSymmetryTransform.Apply(map.Symmetry, map.Size, seat.Anchor)));
            }
        }

        [Test]
        public void ExplicitTeamsSurviveCloneAndSetup()
        {
            var config = MatchLaunchConfig.CreateDefault(2);
            config.SetSeatTeam(0, 1);
            Assert.That(config.Validate(out _), Is.False);
            config.SetSeatTeam(4, 0);
            config.SetSeatFaction(0, Faction.Amalgam);
            var clone = config.Clone();
            config.SetSeatFaction(0, Faction.Atlas);
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog(asset =>
            {
                if (asset.Chassis.IsCommandCore) asset.UnitId += 500;
            });
            var setup = clone.BuildMatchSetup(clone.BuildMap(), catalog);
            Assert.That(setup.Seats[0].TeamIndex, Is.EqualTo(1));
            Assert.That(setup.Seats[0].Loadout[0].UnitId, Is.EqualTo(801));
            Assert.That(setup.Seats[2].TeamIndex, Is.EqualTo(0));
            clone.SetSeatTeam(4, 1);
            clone.AutoBalanceTeams();
            Assert.That(clone.Validate(out _), Is.True);
            clone.Seats[7].SeatIndex = 0;
            Assert.That(clone.Validate(out _), Is.False);
            Assert.That(() => config.SetSeatsPerTeam(5), Throws.TypeOf<ArgumentOutOfRangeException>());
        }

        [Test]
        public void PlaybackAppliesExplicitlyAndIntelUsesOneSingleton()
        {
            using var world = new World("Spectator playback test");
            var manager = world.EntityManager;
            var playback = new SpectatorPlaybackState();
            float original = Time.timeScale;
            try
            {
                foreach (float speed in SpectatorPlaybackState.Speeds)
                {
                    playback.Speed = speed;
                    playback.IsPaused = true;
                    Assert.That(playback.EffectiveTimeScale, Is.Zero);
                    playback.ApplyTimeScale();
                    Assert.That(Time.timeScale, Is.Zero);
                    playback.IsPaused = false;
                    Assert.That(Time.timeScale, Is.Zero);
                    playback.ApplyTimeScale();
                    Assert.That(Time.timeScale, Is.EqualTo(speed));
                }

                using var query = manager.CreateEntityQuery(typeof(IntelObserverSingleton));
                for (int team = -1; team <= 1; team++)
                {
                    playback.ObserverTeamIndex = team;
                    playback.ApplyObserverIntel(manager);
                    Assert.That(query.GetSingleton<IntelObserverSingleton>().TeamIndex, Is.EqualTo(team));
                }
            }
            finally { Time.timeScale = original; }
        }

        [Test]
        public void CollectorReadsFactionStateAndAssassination()
        {
            using var fixture = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 2, 2, 101, troops: 0),
                CombatTestWorld.Seat(1, 2, 5, 201, troops: 0),
                CombatTestWorld.Seat(4, 12, 2, 301, troops: 0),
                CombatTestWorld.Seat(5, 12, 5, 301, troops: 0)
            });
            var manager = fixture.Manager;
            fixture.Kill(3);
            fixture.Step();
            var economy = manager.GetBuffer<SeatEconomy>(fixture.Match);
            var atlas = economy[0];
            atlas.MassDemand = 2;
            atlas.MassThrottle = .5f;
            atlas.EnergyStalled = true;
            economy[0] = atlas;

            var mother = manager.GetComponentData<MotherMassState>(fixture.Units[2]);
            mother.CurrentTier = TechTier.T1;
            mother.PeakTier = TechTier.T2;
            manager.SetComponentData(fixture.Units[2], mother);
            manager.SetComponentData(fixture.Units[2], new Health { Current = 20 });

            var gate = manager.CreateEntity(typeof(SimId), typeof(Health), typeof(UnitIdentity),
                typeof(UnitSeatTeam), typeof(LatticeConnection), typeof(WarGateState));
            manager.SetComponentData(gate, new Health { Current = 20 });
            manager.SetComponentData(gate, new UnitIdentity { Flags = UnitIdentity.StructureFlag });
            manager.SetComponentData(gate, new UnitSeatTeam { SeatIndex = 1, TeamIndex = 0 });
            manager.SetComponentData(gate, new LatticeConnection { Hops = -1 });
            manager.SetComponentData(gate, new WarGateState { Tier = TechTier.T3 });
            manager.AddBuffer<AiDoctrineEvent>(fixture.Match).Add(new AiDoctrineEvent
            {
                Sequence = 7, SeatIndex = 4, Faction = Faction.Amalgam, UnitId = 999,
                EventKind = AiEventKind.MotherMassDegeneration
            });

            var snapshot = new SpectatorTelemetrySnapshot();
            new SpectatorTelemetryCollector().Sample(manager, fixture.Match, null, snapshot, 33.3);
            Assert.That(snapshot.Seats[0].Faction, Is.EqualTo(Faction.Atlas));
            Assert.That(snapshot.Seats[0].Anomalies, Is.EqualTo(SeatAnomalyFlags.MassStall | SeatAnomalyFlags.EnergyStall));
            Assert.That(snapshot.Seats[1].Faction, Is.EqualTo(Faction.Lattice));
            Assert.That(snapshot.Seats[1].Anomalies, Is.EqualTo(SeatAnomalyFlags.Disconnected));
            Assert.That(snapshot.Seats[1].WarGateTier, Is.EqualTo(TechTier.T3));
            Assert.That(SpectatorFormatters.FormatSeatStatus(snapshot.Seats[5]), Does.StartWith("Assassination"));
            Assert.That(snapshot.Seats[4].Faction, Is.EqualTo(Faction.Amalgam));
            Assert.That(snapshot.Seats[4].Anomalies, Is.EqualTo(SeatAnomalyFlags.Degeneration));
            Assert.That(snapshot.TeamBravo.EliminatedSeats, Is.EqualTo(1));
            Assert.That(snapshot.TeamBravo.LiveCores, Is.EqualTo(1));
            Assert.That(snapshot.Performance.ActiveMobileUnits, Is.EqualTo(2));
            Assert.That(snapshot.LatestDoctrineSequence, Is.EqualTo(7));
            Assert.That(snapshot.LatestDoctrineSummary, Does.Not.Contain("999"));
        }

        [Test]
        public void PerformanceRetainsTickPeakAndUsesA120FrameWindow()
        {
            using var world = new World("Spectator timing test");
            using var other = new World("Other spectator timing test");
            var manager = world.EntityManager;
            var begin = world.GetOrCreateSystemManaged<SimulationStepTimingBeginSystem>();
            var end = world.GetOrCreateSystemManaged<SimulationStepTimingEndSystem>();
            var match = manager.CreateEntity(typeof(MatchState));
            manager.AddBuffer<Projectile>(match).ResizeUninitialized(3);
            begin.Update();
            System.Threading.Thread.SpinWait(2000);
            end.Update();
            manager.GetBuffer<Projectile>(match).ResizeUninitialized(1);
            begin.Update();
            end.Update();

            var collector = new SpectatorTelemetryCollector();
            var snapshot = new SpectatorTelemetrySnapshot();
            collector.Sample(manager, match, null, snapshot, 33.3);
            Assert.That(snapshot.Performance.SimEcsMs, Is.GreaterThan(0));
            Assert.That(snapshot.Performance.CurrentInFlightProjectiles, Is.EqualTo(1));
            Assert.That(snapshot.Performance.PeakInFlightProjectiles, Is.EqualTo(3));
            Assert.That(snapshot.Performance.ExceedsFrameBudget, Is.False);
            SimulationStepTimingUtility.ConsumeFrameMetrics(other.EntityManager, match, out double otherMs, out int otherPeak);
            Assert.That(otherMs, Is.Zero);
            Assert.That(otherPeak, Is.Zero);
            for (int i = 0; i < 120; i++)
                collector.Sample(manager, match, null, snapshot, i < 114 ? 20 : 40);
            Assert.That(snapshot.Performance.P95FrameMs, Is.EqualTo(20));
            Assert.That(snapshot.Performance.ExceedsFrameBudget, Is.True);
            Assert.That(snapshot.Performance.SimEcsMs, Is.Zero);
            collector.Sample(manager, match, null, snapshot, 40);
            Assert.That(snapshot.Performance.P95FrameMs, Is.EqualTo(40));

            manager.DestroyEntity(match);
            var next = manager.CreateEntity(typeof(MatchState));
            manager.AddBuffer<Projectile>(next);
            begin.Update();
            end.Update();
            collector.Sample(manager, next, null, snapshot, 16);
            Assert.That(snapshot.Performance.P95FrameMs, Is.EqualTo(16));
            Assert.That(snapshot.Performance.PeakInFlightProjectiles, Is.Zero);
        }

        [Test]
        public void FormattersUseInvariantCulture()
        {
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Assert.That(SpectatorFormatters.FormatClock(65.9), Is.EqualTo("01:05"));
                Assert.That(SpectatorFormatters.FormatRate(-2.5), Is.EqualTo("-2.5/s"));
                Assert.That(SpectatorFormatters.FormatMilliseconds(33.3), Is.EqualTo("33.3 ms"));
                Assert.That(SpectatorFormatters.FormatTier(TechTier.Experimental), Is.EqualTo("Experimental"));
            }
            finally { CultureInfo.CurrentCulture = original; }
        }
    }
}

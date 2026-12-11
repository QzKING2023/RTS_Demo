using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class SpectatorTimeSeriesTests
    {
        [Test]
        public void OneHzCadenceCollapsesIntraSecondPeaksAndCapturesTerminalFinish()
        {
            using var f = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 2, 2, 101, troops: 1),
                CombatTestWorld.Seat(4, 12, 2, 301, troops: 1)
            }, configure: Quiet);

            var collector = new SpectatorTelemetryCollector();
            var snapshot = new SpectatorTelemetrySnapshot();
            var config = MatchLaunchConfig.CreateDefault(1);
            var begin = f.Manager.World.GetOrCreateSystemManaged<SimulationStepTimingBeginSystem>();
            var end = f.Manager.World.GetOrCreateSystemManaged<SimulationStepTimingEndSystem>();

            // Second 0, tick 0 -> first sample committed immediately
            collector.Sample(f.Manager, f.Match, config, snapshot, frameMsOverride: 12.0);
            Assert.That(collector.TimeSeries.Count, Is.EqualTo(1));
            Assert.That(collector.TimeSeries.GetSample(0).Tick, Is.EqualTo(0u));
            Assert.That(collector.TimeSeries.GetSample(0).FrameMs, Is.EqualTo(12.0).Within(0.001));

            // Still inside second 0 (tick 10 & tick 20): spikes must be folded into pending window, NOT appended yet
            f.Step(10);
            var projectiles = f.Manager.GetBuffer<Projectile>(f.Match);
            for (int i = 0; i < 4; i++)
                projectiles.Add(new Projectile { ShotId = (uint)(i + 1), Lifetime = 1f });
            begin.Update();
            end.Update();
            projectiles.Clear(); // Volley ends before next sample!
            collector.Sample(f.Manager, f.Match, config, snapshot, frameMsOverride: 38.5);
            Assert.That(collector.TimeSeries.Count, Is.EqualTo(1));

            f.Step(10); // tick 20 (still second 0)
            collector.Sample(f.Manager, f.Match, config, snapshot, frameMsOverride: 16.0);
            Assert.That(collector.TimeSeries.Count, Is.EqualTo(1));

            // Cross into second 1 (tick 30): sample 1 commits with intra-second peak FrameMs=38.5 and interval projectile peak=4
            f.Step(10); // tick 30
            collector.Sample(f.Manager, f.Match, config, snapshot, frameMsOverride: 14.0);
            Assert.That(collector.TimeSeries.Count, Is.EqualTo(2));
            ref readonly var s1 = ref collector.TimeSeries.GetSample(1);
            Assert.That(s1.Tick, Is.EqualTo(30u));
            Assert.That(s1.MatchTimeSeconds, Is.EqualTo(1.0).Within(0.0001));
            Assert.That(s1.FrameMs, Is.EqualTo(38.5).Within(0.001));
            Assert.That(s1.PeakInFlightProjectiles, Is.EqualTo(4));
            Assert.That(s1.CumulativePeakProjectiles, Is.EqualTo(4));

            // Next second with zero projectiles -> interval peak drops to 0 while cumulative peak stays 4
            f.Step(MatchState.TickRate); // tick 60 (second 2)
            collector.Sample(f.Manager, f.Match, config, snapshot, frameMsOverride: 11.0);
            Assert.That(collector.TimeSeries.Count, Is.EqualTo(3));
            ref readonly var s2 = ref collector.TimeSeries.GetSample(2);
            Assert.That(s2.PeakInFlightProjectiles, Is.EqualTo(0));
            Assert.That(s2.CumulativePeakProjectiles, Is.EqualTo(4));

            // Mid-second finish at tick 70 captures terminal sample once
            f.Step(10); // tick 70
            var state = f.Manager.GetComponentData<MatchState>(f.Match);
            state.Finished = true;
            state.WinningTeam = 0;
            f.Manager.SetComponentData(f.Match, state);

            collector.Sample(f.Manager, f.Match, config, snapshot, frameMsOverride: 15.5);
            Assert.That(collector.TimeSeries.Count, Is.EqualTo(4));
            Assert.That(collector.TimeSeries.GetSample(3).Tick, Is.EqualTo(70u));

            // Subsequent samples after finish do not append duplicate points
            collector.Sample(f.Manager, f.Match, config, snapshot, frameMsOverride: 19.0);
            Assert.That(collector.TimeSeries.Count, Is.EqualTo(4));
        }

        [Test]
        public void RingBufferWraparoundPreservesChronologicalOrderBinarySearchAndMilestoneWindow()
        {
            var buffer = new TelemetryTimeSeriesBuffer(capacity: 5);
            var seats = new SeatTimeSeriesSample[MatchLaunchConfig.SeatCount];

            for (int sec = 0; sec < 12; sec++)
            {
                for (int i = 0; i < seats.Length; i++)
                {
                    seats[i] = new SeatTimeSeriesSample
                    {
                        SeatIndex = (byte)i,
                        TeamIndex = Palette.TeamForSeat((byte)i),
                        Faction = Faction.Atlas,
                        Enabled = i == 0 || i == 4,
                        MassInflowRate = (i == 0 ? 10f : 5f) + sec,
                        ActiveLandUnits = sec + (i == 0 ? 1 : 2),
                        ActiveMobileUnits = sec + (i == 0 ? 1 : 2)
                    };
                }

                var sample = new TelemetryTimeSeriesSample
                {
                    Tick = (uint)(sec * MatchState.TickRate),
                    MatchTimeSeconds = sec,
                    TeamAlpha = new TeamTimeSeriesSample { TeamIndex = 0, MassInflowRate = 10f + sec, ActiveLandUnits = sec + 1, ActiveMobileUnits = sec + 1 },
                    TeamBravo = new TeamTimeSeriesSample { TeamIndex = 1, MassInflowRate = 5f + sec, ActiveLandUnits = sec + 2, ActiveMobileUnits = sec + 2 },
                    FrameMs = 12.0 + sec,
                    SimEcsMs = 2.0 + sec * 0.25,
                    ActiveMobileUnits = 2 * sec + 3,
                    PeakInFlightProjectiles = sec * 3
                };
                buffer.AppendSample(sample, seats);
            }

            Assert.That(buffer.Capacity, Is.EqualTo(5));
            Assert.That(buffer.Count, Is.EqualTo(5));
            Assert.That(buffer.TotalSamplesRecorded, Is.EqualTo(12u));
            Assert.That(buffer.HasWrapped, Is.True);
            Assert.That(buffer.MinMatchTimeSeconds, Is.EqualTo(7.0).Within(0.0001));
            Assert.That(buffer.MaxMatchTimeSeconds, Is.EqualTo(11.0).Within(0.0001));

            for (int i = 0; i < 5; i++)
            {
                int expectedSec = 7 + i;
                Assert.That(buffer.GetSample(i).MatchTimeSeconds, Is.EqualTo(expectedSec).Within(0.0001));
                Assert.That(buffer.GetSample(i).SampleIndex, Is.EqualTo((uint)expectedSec));
                Assert.That(buffer.GetSeatSample(i, 0).MassInflowRate, Is.EqualTo(10f + expectedSec).Within(0.001f));
                Assert.That(buffer.GetSeatSample(i, 4).MassInflowRate, Is.EqualTo(5f + expectedSec).Within(0.001f));
            }

            // Binary search across wrapped ring
            Assert.That(buffer.FindNearestSampleIndex(0.0), Is.EqualTo(0));
            Assert.That(buffer.FindNearestSampleIndex(8.4), Is.EqualTo(1));
            Assert.That(buffer.FindNearestSampleIndex(8.6), Is.EqualTo(2));
            Assert.That(buffer.FindNearestSampleIndex(99.0), Is.EqualTo(4));

            // Milestone window clipping: pin at 3s excluded, pins at 8s & 10s visible
            var events = new List<DoctrineEventEntry>
            {
                new(new AiDoctrineEvent { Sequence = 1, Tick = 90, MatchTimeSeconds = 3.0, SeatIndex = 0, TeamIndex = 0, Faction = Faction.Atlas, EventKind = AiEventKind.FactoryRetooled }),
                new(new AiDoctrineEvent { Sequence = 2, Tick = 240, MatchTimeSeconds = 8.0, SeatIndex = 1, TeamIndex = 0, Faction = Faction.Lattice, EventKind = AiEventKind.SubCoreDeployed, ValidFields = AiEventFields.Location, Position = new float2(24f, 18f) }),
                new(new AiDoctrineEvent { Sequence = 3, Tick = 300, MatchTimeSeconds = 10.0, SeatIndex = 4, TeamIndex = 1, Faction = Faction.Amalgam, EventKind = AiEventKind.MotherMassFission })
            };
            buffer.SyncMilestones(events);

            var visible = new List<TimelineMilestonePin>();
            int visibleCount = buffer.GetVisibleMilestones(visible);
            Assert.That(visibleCount, Is.EqualTo(2));
            Assert.That(visible[0].Sequence, Is.EqualTo(2u));
            Assert.That(visible[1].Sequence, Is.EqualTo(3u));

            Assert.That(buffer.TryFindNearestMilestone(8.2, 0.5, out var nearestPin), Is.True);
            Assert.That(nearestPin.Sequence, Is.EqualTo(2u));
            Assert.That(nearestPin.HasLocation, Is.True);
            Assert.That(nearestPin.WorldX, Is.EqualTo(24f).Within(0.001f));
            Assert.That(nearestPin.WorldZ, Is.EqualTo(18f).Within(0.001f));
            Assert.That(buffer.TryFindNearestMilestone(3.0, 0.5, out _), Is.False);
        }

        [Test]
        public void AllFiveChartGroupsAndFourCombatDomainsMatchLiveEcsPhysicalTruth()
        {
            // Terrain: left half Plains, right half Seabed so all 4 domains spawn on legal cells
            var seat0 = CombatTestWorld.Seat(0, 3, 4, 101, troops: 0);
            seat0.Loadout = new[]
            {
                new StartingUnit { UnitId = 101, Count = 1 }, // Atlas Commander (Land mobile)
                new StartingUnit { UnitId = 102, Count = 2 }, // Land mobile
                new StartingUnit { UnitId = 103, Count = 1 }, // SeaSurface mobile
                new StartingUnit { UnitId = 104, Count = 1 }, // Submerged mobile
                new StartingUnit { UnitId = 105, Count = 2 }  // Air mobile
            };
            var seat1 = CombatTestWorld.Seat(1, 5, 4, 201, troops: 0);
            seat1.Loadout = new[]
            {
                new StartingUnit { UnitId = 201, Count = 1 }, // Lattice Prime Core (structure -> excluded from mobile!)
                new StartingUnit { UnitId = 202, Count = 1 }, // Land mobile
                new StartingUnit { UnitId = 205, Count = 1 }  // Air mobile
            };
            var seat4 = CombatTestWorld.Seat(4, 10, 4, 301, troops: 0);
            seat4.Loadout = new[]
            {
                new StartingUnit { UnitId = 301, Count = 1 }, // Amalgam Mother-Mass (Land mobile)
                new StartingUnit { UnitId = 303, Count = 2 }, // SeaSurface mobile
                new StartingUnit { UnitId = 304, Count = 1 }  // Submerged mobile
            };
            var seat5 = CombatTestWorld.Seat(5, 15, 4, 201, troops: 0);
            seat5.Loadout = new[]
            {
                new StartingUnit { UnitId = 201, Count = 1 }  // Lattice Prime Core (structure -> 0 mobile units)
            };

            using var f = new CombatTestWorld(new[] { seat0, seat1, seat4, seat5 }, width: 20, height: 10,
                terrain: (_, z) => new MapCell(z < 5 ? ElevationTier.Plains : ElevationTier.Seabed),
                configure: Quiet);

            // Seed authoritative SeatEconomy & SeatLedger physical truth values
            var econBuf = f.Manager.GetBuffer<SeatEconomy>(f.Match);
            for (int i = 0; i < econBuf.Length; i++)
            {
                var e = econBuf[i];
                if (e.SeatIndex == 0)
                {
                    e.MassGeneration = 18.5f;
                    e.TotalMassReclaimed = 420.0;
                    e.UsesEnergy = true;
                    e.EnergyGeneration = 110.0f;
                }
                else if (e.SeatIndex == 1)
                {
                    e.MassGeneration = 12.0f;
                    e.TotalMassReclaimed = 180.0;
                    e.UsesEnergy = true;
                    e.EnergyGeneration = 95.0f;
                }
                else if (e.SeatIndex == 4)
                {
                    e.MassGeneration = 14.0f;
                    e.TotalMassReclaimed = 650.0;
                    e.UsesEnergy = false;
                    e.EnergyGeneration = 0f;
                    e.MotherMassStored = 980.0f;
                }
                econBuf[i] = e;
            }

            var ledgerBuf = f.Manager.GetBuffer<SeatLedger>(f.Match);
            for (int i = 0; i < ledgerBuf.Length; i++)
            {
                var l = ledgerBuf[i];
                if (l.SeatIndex == 0)
                {
                    l.TotalDamageDealt = 3200.0;
                    l.MassKilled = 900.0;
                    l.MassLost = 350.0;
                }
                else if (l.SeatIndex == 1)
                {
                    l.TotalDamageDealt = 1800.0;
                    l.MassKilled = 500.0;
                    l.MassLost = 200.0;
                }
                else if (l.SeatIndex == 4)
                {
                    l.TotalDamageDealt = 2750.0;
                    l.MassKilled = 550.0;
                    l.MassLost = 1400.0;
                }
                ledgerBuf[i] = l;
            }

            var collector = new SpectatorTelemetryCollector();
            var snapshot = new SpectatorTelemetrySnapshot();
            collector.Sample(f.Manager, f.Match, null, snapshot, frameMsOverride: 21.5);
            var ts = collector.TimeSeries;
            Assert.That(ts.Count, Is.EqualTo(1));

            // Group 0: Mass inflow rate & cumulative wreckage reclaim
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.MassAndReclaim, TelemetryChartSubMetric.Primary),
                Is.EqualTo(30.5).Within(0.01));
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.MassAndReclaim, TelemetryChartSubMetric.Secondary),
                Is.EqualTo(600.0).Within(0.01));
            Assert.That(ts.ReadSeatValue(0, 4, TelemetryChartGroup.MassAndReclaim, TelemetryChartSubMetric.Secondary),
                Is.EqualTo(650.0).Within(0.01));

            // Group 1: Energy generation rate & Amalgam Mother-Mass stored
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.EnergyAndMotherMass, TelemetryChartSubMetric.Primary),
                Is.EqualTo(205.0).Within(0.01));
            Assert.That(ts.ReadTeamValue(0, 1, TelemetryChartGroup.EnergyAndMotherMass, TelemetryChartSubMetric.Primary),
                Is.EqualTo(0.0).Within(0.01));
            Assert.That(ts.ReadTeamValue(0, 1, TelemetryChartGroup.EnergyAndMotherMass, TelemetryChartSubMetric.Secondary),
                Is.EqualTo(980.0).Within(0.01));
            Assert.That(ts.ReadSeatValue(0, 4, TelemetryChartGroup.EnergyAndMotherMass, TelemetryChartSubMetric.Secondary),
                Is.EqualTo(980.0).Within(0.01));

            // Group 2: Surviving mobile forces with all 4 CombatDomain filters (Prime Core structure excluded!)
            // Seat 0: Land 3 (101 + 2x102), Sea 1, Sub 1, Air 2 => Total 7
            // Seat 1: Land 1 (202 only; 201 is structure!), Air 1 => Total 2
            // Team Alpha: Land 4, Sea 1, Sub 1, Air 3 => Total 9
            // Seat 4 / Team Bravo: Land 1 (301), Sea 2 (303), Sub 1 (304), Air 0 => Total 4
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.ActiveMobileForces, TelemetryChartSubMetric.Primary, TelemetryDomainFilter.All), Is.EqualTo(9));
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.ActiveMobileForces, TelemetryChartSubMetric.Primary, TelemetryDomainFilter.Land), Is.EqualTo(4));
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.ActiveMobileForces, TelemetryChartSubMetric.Primary, TelemetryDomainFilter.SeaSurface), Is.EqualTo(1));
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.ActiveMobileForces, TelemetryChartSubMetric.Primary, TelemetryDomainFilter.Submerged), Is.EqualTo(1));
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.ActiveMobileForces, TelemetryChartSubMetric.Primary, TelemetryDomainFilter.Air), Is.EqualTo(3));

            Assert.That(ts.ReadSeatValue(0, 1, TelemetryChartGroup.ActiveMobileForces, TelemetryChartSubMetric.Primary, TelemetryDomainFilter.Land), Is.EqualTo(1));
            Assert.That(ts.ReadSeatValue(0, 4, TelemetryChartGroup.ActiveMobileForces, TelemetryChartSubMetric.Primary, TelemetryDomainFilter.SeaSurface), Is.EqualTo(2));
            Assert.That(ts.ReadSeatValue(0, 4, TelemetryChartGroup.ActiveMobileForces, TelemetryChartSubMetric.Primary, TelemetryDomainFilter.Submerged), Is.EqualTo(1));
            Assert.That(ts.ReadSeatValue(0, 4, TelemetryChartGroup.ActiveMobileForces, TelemetryChartSubMetric.Primary, TelemetryDomainFilter.Air), Is.EqualTo(0));

            // Group 3: Cumulative damage dealt, mass killed, mass lost
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.CombatExchange, TelemetryChartSubMetric.Primary), Is.EqualTo(5000.0).Within(0.01));
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.CombatExchange, TelemetryChartSubMetric.Secondary), Is.EqualTo(1400.0).Within(0.01));
            Assert.That(ts.ReadTeamValue(0, 0, TelemetryChartGroup.CombatExchange, TelemetryChartSubMetric.Tertiary), Is.EqualTo(550.0).Within(0.01));
            Assert.That(ts.ReadSeatValue(0, 4, TelemetryChartGroup.CombatExchange, TelemetryChartSubMetric.Tertiary), Is.EqualTo(1400.0).Within(0.01));

            // Group 4: Performance & load bounds always preserve >= 33.3 ms visibility
            ts.ComputePerformanceBounds(out double maxTimingMs, out double maxLoadCount);
            Assert.That(ts.GetSample(0).FrameMs, Is.EqualTo(21.5).Within(0.001));
            Assert.That(ts.GetSample(0).ActiveMobileUnits, Is.EqualTo(13));
            Assert.That(maxTimingMs, Is.GreaterThanOrEqualTo(PerformanceTelemetrySnapshot.TargetFrameBudgetMs * 1.2));
            Assert.That(maxLoadCount, Is.GreaterThanOrEqualTo(13.0));
        }

        [Test]
        public void MilestonePinsSyncDeduplicateResetAndRoundTripThroughDiskPersistence()
        {
            using var f = new CombatTestWorld(new[]
            {
                CombatTestWorld.Seat(0, 2, 2, 101, troops: 0),
                CombatTestWorld.Seat(4, 12, 2, 301, troops: 0)
            }, configure: Quiet);

            var events = f.Manager.HasBuffer<AiDoctrineEvent>(f.Match)
                ? f.Manager.GetBuffer<AiDoctrineEvent>(f.Match)
                : f.Manager.AddBuffer<AiDoctrineEvent>(f.Match);
            events.Add(new AiDoctrineEvent { Sequence = 1, Tick = 15, MatchTimeSeconds = 0.5, SeatIndex = 0, TeamIndex = 0, Faction = Faction.Atlas, EventKind = AiEventKind.ProductionOrdered }); // non-milestone
            events.Add(new AiDoctrineEvent { Sequence = 2, Tick = 30, MatchTimeSeconds = 1.0, SeatIndex = 0, TeamIndex = 0, Faction = Faction.Atlas, EventKind = AiEventKind.TierRequested, TechTier = TechTier.T2, ValidFields = AiEventFields.Tier });
            events.Add(new AiDoctrineEvent { Sequence = 3, Tick = 60, MatchTimeSeconds = 2.0, SeatIndex = 0, TeamIndex = 0, Faction = Faction.Atlas, EventKind = AiEventKind.FactoryRetooled, FactoryModule = FactoryModuleKind.Air, ValidFields = AiEventFields.Module | AiEventFields.Location, Position = new float2(12f, 8f) });
            events.Add(new AiDoctrineEvent { Sequence = 4, Tick = 90, MatchTimeSeconds = 3.0, SeatIndex = 1, TeamIndex = 0, Faction = Faction.Lattice, EventKind = AiEventKind.SubCoreDeployed, ValidFields = AiEventFields.Location, Position = new float2(28f, 16f) });
            events.Add(new AiDoctrineEvent { Sequence = 5, Tick = 120, MatchTimeSeconds = 4.0, SeatIndex = 1, TeamIndex = 0, Faction = Faction.Lattice, EventKind = AiEventKind.LatticeDisconnected });
            events.Add(new AiDoctrineEvent { Sequence = 6, Tick = 150, MatchTimeSeconds = 5.0, SeatIndex = 4, TeamIndex = 1, Faction = Faction.Amalgam, EventKind = AiEventKind.MotherMassFission });
            events.Add(new AiDoctrineEvent { Sequence = 7, Tick = 180, MatchTimeSeconds = 6.0, SeatIndex = 4, TeamIndex = 1, Faction = Faction.Amalgam, EventKind = AiEventKind.MotherMassDegeneration });
            events.Add(new AiDoctrineEvent { Sequence = 8, Tick = 210, MatchTimeSeconds = 7.0, SeatIndex = 4, TeamIndex = 1, Faction = Faction.Amalgam, EventKind = AiEventKind.ReclaimSpike });
            events.Add(new AiDoctrineEvent { Sequence = 9, Tick = 240, MatchTimeSeconds = 8.0, SeatIndex = 0, TeamIndex = 0, Faction = Faction.Atlas, EventKind = AiEventKind.ExperimentalCompleted });
            events.Add(new AiDoctrineEvent { Sequence = 10, Tick = 270, MatchTimeSeconds = 9.0, SeatIndex = 4, TeamIndex = 1, Faction = Faction.Amalgam, EventKind = AiEventKind.SeatEliminated });

            var collector = new SpectatorTelemetryCollector(timeSeriesCapacity: 6);
            var snapshot = new SpectatorTelemetrySnapshot();
            var config = MatchLaunchConfig.CreateDefault(1, MapPreset.SplitBasin, seed: 777);

            // Record 10 seconds -> forces ring wraparound (capacity 6, retains seconds 4..9)
            for (int sec = 0; sec < 10; sec++)
            {
                if (sec > 0) f.Step(MatchState.TickRate);
                collector.Sample(f.Manager, f.Match, config, snapshot, frameMsOverride: 10.0 + sec);
            }

            Assert.That(collector.TimeSeries.Count, Is.EqualTo(6));
            Assert.That(collector.TimeSeries.HasWrapped, Is.True);
            Assert.That(collector.TimeSeries.Milestones.Count, Is.EqualTo(9)); // all 9 key milestones, excluding ProductionOrdered

            // Persist wrapped ring buffer + milestones to disk and reload
            string tempPath = Path.Combine(Path.GetTempPath(), $"rts_demo_ts_{Guid.NewGuid():N}.json");
            try
            {
                collector.TimeSeries.SaveToFile(tempPath, seed: config.Seed, mapPreset: config.MapPreset);
                Assert.That(File.Exists(tempPath), Is.True);

                var loaded = TelemetryTimeSeriesBuffer.LoadFromFile(tempPath);
                Assert.That(loaded.Capacity, Is.EqualTo(6));
                Assert.That(loaded.Count, Is.EqualTo(6));
                Assert.That(loaded.TotalSamplesRecorded, Is.EqualTo(10u));
                Assert.That(loaded.HasWrapped, Is.True);
                Assert.That(loaded.Milestones.Count, Is.EqualTo(9));

                for (int i = 0; i < loaded.Count; i++)
                {
                    Assert.That(loaded.GetSample(i).Tick, Is.EqualTo(collector.TimeSeries.GetSample(i).Tick));
                    Assert.That(loaded.GetSample(i).MatchTimeSeconds, Is.EqualTo(collector.TimeSeries.GetSample(i).MatchTimeSeconds).Within(0.0001));
                    Assert.That(loaded.GetSample(i).FrameMs, Is.EqualTo(collector.TimeSeries.GetSample(i).FrameMs).Within(0.001));
                    Assert.That(loaded.GetSeatSample(i, 0).ActiveLandUnits, Is.EqualTo(collector.TimeSeries.GetSeatSample(i, 0).ActiveLandUnits));
                }

                for (int i = 0; i < loaded.Milestones.Count; i++)
                {
                    Assert.That(loaded.Milestones[i].Sequence, Is.EqualTo(collector.TimeSeries.Milestones[i].Sequence));
                    Assert.That(loaded.Milestones[i].EventKind, Is.EqualTo(collector.TimeSeries.Milestones[i].EventKind));
                    Assert.That(loaded.Milestones[i].Summary, Is.EqualTo(collector.TimeSeries.Milestones[i].Summary));
                }
            }
            finally
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
            }

            // Reset clears samples & milestones cleanly
            collector.ResetMatchTelemetry();
            Assert.That(collector.TimeSeries.Count, Is.Zero);
            Assert.That(collector.TimeSeries.TotalSamplesRecorded, Is.Zero);
            Assert.That(collector.TimeSeries.Milestones.Count, Is.Zero);
        }

        private static void Quiet(UnitDefinitionAsset asset)
        {
            asset.Weapon = default;
            asset.Combat.MoveSpeed = 0;
        }
    }
}

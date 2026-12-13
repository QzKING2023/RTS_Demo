#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Presentation.UI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace RtsDemo.Tests.PlayMode
{
    public class OrdinarySpectatorPlayModeTests
    {
        [UnityTest, Timeout(1800000)] public IEnumerator OnePerTeam() => Replay(1);
        [UnityTest, Timeout(1800000)] public IEnumerator TwoPerTeam() => Replay(2);
        [UnityTest, Timeout(1800000)] public IEnumerator ThreePerTeam() => Replay(3);
        [UnityTest, Timeout(1800000)] public IEnumerator FourPerTeam() => Replay(4);

        [UnityTest]
        public IEnumerator WheelZoomLeavesOrdinaryMatchDigestsUnchanged()
        {
            using var input = new SpectatorInput();
            using var game = new FixedEngagement();
            var config = MatchLaunchConfig.CreateDefault(4, MapPreset.TwinStraits, 42);
            var zoom = game.View.GetComponent<StrategicZoomController>();
            var control = new TickDigest[24];
            var moving = new TickDigest[control.Length];
            foreach (var run in new[] { control, moving })
            {
                game.Spectator.LaunchMatch(config);
                zoom.SetView(SpectatorView.Near, new Vector2(14, 14));
                yield return null;
                Assert.That(game.Tick, Is.Zero);
                for (int i = 0; i < run.Length; i++)
                {
                    if (run == moving)
                    {
                        InputSystem.QueueStateEvent(input.Mouse, new MouseState
                        {
                            position = game.View.pixelRect.center,
                            scroll = Vector2.up * (i < 12 ? -3 : 3)
                        });
                    }
                    yield return null;
                    if (i == 11)
                    {
                        if (run == moving) Assert.That(zoom.ZoomPercent, Is.LessThan(1f));
                        else Assert.That(zoom.ZoomPercent, Is.EqualTo(1f));
                    }
                    game.Step();
                    run[i] = TickDigest.Capture(game.Manager, game.Match);
                }
            }
            Assert.That(TickDigest.FirstDifference(control, moving), Is.Null);
        }

        private static IEnumerator Replay(int size)
        {
            if (size > 1 && Environment.GetEnvironmentVariable("RTS_C0_MATCH") != "1")
                Assert.Ignore("Set RTS_C0_MATCH=1 for the full ordinary team replays.");
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(UnityEngine.Rendering.GraphicsDeviceType.Null),
                "Ordinary spectator replay requires graphics.");
            var config = MatchLaunchConfig.CreateDefault(size, MapPreset.TwinStraits, 42);
            using var game = new FixedEngagement();
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            const string ui = "Assets/RtsDemo/Presentation/UI/";
            var panel = new GameObject("Ordinary match HUD");
            var settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<PanelSettings>(ui + "SpectatorPanelSettings.asset"));
            try
            {
                panel.SetActive(false);
                var renderer = panel.AddComponent<PanelRenderer>();
                renderer.panelSettings = settings;
                renderer.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(ui + "SpectatorHud.uxml");
                var hud = panel.AddComponent<SpectatorHudController>();
                panel.SetActive(true);
                hud.SetBootstrap(game.Spectator);
                game.Spectator.LaunchMatch(config);
                yield return null;
                Assert.That(game.Tick, Is.Zero);
                Assert.That(hud.LatestSnapshot.Scenario, Is.EqualTo("Ordinary"));
                using var live = game.Manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity), typeof(Health));
                CheckOpening(game, live, config);

                using var batch = BatchMatchRunner.Start(new BatchMatchRequest(config, 1), path, catalog);
                // Advance creates the batch world lazily and disposes it during the winning tick.
                var expected = new TickDigest[1];
                var actual = new[] { TickDigest.Capture(game.Manager, game.Match) };
                string openingDifference = "Batch Tick 0 missing";
                batch.MatchStarted += (manager, match) =>
                {
                    expected[0] = TickDigest.Capture(manager, match);
                    openingDifference = TickDigest.FirstDifference(expected, actual);
                    expected[0] = null;
                };
                batch.TickCompleted += (manager, match) => expected[0] = TickDigest.Capture(manager, match);
                var progress = new Progress(game);
                const int limit = 36000;
                for (int tick = 1; tick <= limit; tick++)
                {
                    expected[0] = null;
                    batch.Advance(1);
                    Assert.That(batch.Error, Is.Null);
                    if (tick == 1) Assert.That(openingDifference, Is.Null);
                    Assert.That(expected[0], Is.Not.Null, $"Batch Tick {tick} missing");
                    game.Step();
                    actual[0] = TickDigest.Capture(game.Manager, game.Match);
                    Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);

                    bool finished = progress.Observe(live);
                    if (tick % 1800 == 0 || finished) progress.Report();
                    if (finished) break;
                    // Let the live camera, battlefield, and HUD render once per telemetry sample.
                    if (tick % MatchState.TickRate == 0)
                    {
                        yield return null;
                        Assert.That(hud.LatestSnapshot.Tick, Is.EqualTo(tick));
                    }
                }
                if (!game.Manager.GetComponentData<MatchState>(game.Match).Finished) Assert.Fail(progress.Diagnose());
                Assert.That(batch.Status, Is.EqualTo(BatchRunStatus.Completed));
                yield return null;
                progress.Verify(hud.LatestSnapshot, batch.Ledger.Records.Single());
            }
            finally
            {
                Object.DestroyImmediate(panel);
                Object.DestroyImmediate(settings);
                if (File.Exists(path)) File.Delete(path);
            }
        }

        private static void CheckOpening(FixedEngagement game, EntityQuery live, MatchLaunchConfig config)
        {
            var manager = game.Manager;
            using var units = live.ToEntityArray(Allocator.Temp);
            Assert.That(units.Length, Is.EqualTo(2 * config.SeatsPerTeam));
            Assert.That(manager.HasComponent<LargeMatchMacroConfig>(game.Match), Is.False);
            var seats = new HashSet<byte>();
            foreach (var unit in units)
            {
                var identity = manager.GetComponentData<UnitIdentity>(unit);
                var owner = manager.GetComponentData<UnitSeatTeam>(unit);
                var seat = config.Seats[owner.SeatIndex];
                Assert.That(seat.Enabled && seats.Add(owner.SeatIndex), Is.True);
                Assert.That(owner.TeamIndex, Is.EqualTo(seat.TeamIndex));
                Assert.That(identity.Faction, Is.EqualTo(seat.Faction));
                Assert.That(identity.IsCommandCore, Is.True);
                if (identity.IsMotherMass)
                    Assert.That(manager.GetComponentData<MotherMassState>(unit).CurrentMass, Is.EqualTo(560));
            }
            CollectionAssert.AreEquivalent(seats, manager.GetBuffer<AiControlledSeat>(game.Match, true)
                .AsNativeArray().ToArray().Select(s => s.SeatIndex));
            foreach (var economy in manager.GetBuffer<SeatEconomy>(game.Match, true))
            {
                bool mother = config.Seats[economy.SeatIndex].Faction == Faction.Amalgam;
                Assert.That(economy.UsesEnergy, Is.EqualTo(!mother));
                Assert.That(economy.EnergyStored, Is.EqualTo(mother ? 0 : 720));
                if (!mother) Assert.That(economy.MassStored, Is.EqualTo(210));
            }
        }

        private sealed class Timeline
        {
            internal uint Harvest, Expansion, Producer, CombatUnit, Moved, Damage, LastDamage, LastBuilt, Eliminated;
            internal int Built, Capacity, PeakCapacity, LiveCores;
            internal TechTier Tier;
            internal float PeakIncome;
            internal double DamageDealt;
            internal readonly HashSet<ushort> Products = new();

            internal static int CountBuilt(in SeatLedger ledger) =>
                ledger.Land.Built + ledger.SeaSurface.Built + ledger.Submerged.Built + ledger.Air.Built;
        }

        private sealed class Progress
        {
            private readonly FixedEngagement game;
            private readonly Timeline[] seats = Enumerable.Range(0, MatchLaunchConfig.SeatCount).Select(_ => new Timeline()).ToArray();
            private readonly Dictionary<uint, float2> origins = new();
            private readonly BlobAssetReference<UnitCatalogBlob> catalog;
            private int Size => game.Spectator.CurrentConfig.SeatsPerTeam;

            internal Progress(FixedEngagement game)
            {
                this.game = game;
                using var query = game.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
                catalog = query.GetSingleton<UnitCatalogSingleton>().Catalog;
            }

            internal bool Observe(EntityQuery live)
            {
                var manager = game.Manager;
                var state = manager.GetComponentData<MatchState>(game.Match);
                uint tick = state.Tick;
                foreach (var e in manager.GetBuffer<SeatEconomy>(game.Match, true))
                {
                    var seat = seats[e.SeatIndex];
                    if (seat.Harvest == 0 && e.TotalMassGenerated > 0) seat.Harvest = tick;
                    if (seat.Expansion == 0 && seat.PeakIncome > 0 && e.MassGeneration > seat.PeakIncome) seat.Expansion = tick;
                    seat.PeakIncome = math.max(seat.PeakIncome, e.MassGeneration);
                    seat.Capacity = seat.LiveCores = 0;
                }
                foreach (var l in manager.GetBuffer<SeatLedger>(game.Match, true))
                {
                    var seat = seats[l.SeatIndex];
                    int built = Timeline.CountBuilt(l);
                    if (built != seat.Built) seat.LastBuilt = tick;
                    seat.Built = built;
                    if (l.TotalDamageDealt <= seat.DamageDealt) continue;
                    if (seat.Damage == 0) seat.Damage = tick;
                    seat.LastDamage = tick;
                    seat.DamageDealt = l.TotalDamageDealt;
                }
                using var units = live.ToEntityArray(Allocator.Temp);
                foreach (var unit in units)
                {
                    var id = manager.GetComponentData<UnitIdentity>(unit);
                    var seat = seats[manager.GetComponentData<UnitSeatTeam>(unit).SeatIndex];
                    seat.Products.Add(id.UnitId);
                    if (id.IsCommandCore) seat.LiveCores++;
                    if (id.IsUniversalFactory || id.NodeKind == LatticeNodeKind.WarGate || id.IsMotherMass)
                    {
                        seat.PeakCapacity = math.max(seat.PeakCapacity, ++seat.Capacity);
                        var tier = id.IsMotherMass ? manager.GetComponentData<MotherMassState>(unit).CurrentTier :
                            id.IsUniversalFactory ? manager.GetComponentData<UniversalFactoryState>(unit).BaseTier :
                            manager.GetComponentData<WarGateState>(unit).Tier;
                        if (tier > seat.Tier) seat.Tier = tier;
                        if (!id.IsMotherMass && seat.Producer == 0) seat.Producer = tick;
                    }
                    if (seat.Moved != 0 || id.IsCommandCore || id.IsStructure) continue;
                    var def = catalog.Value.GetByIndex(id.CatalogIndex);
                    if (def.Weapon.Mode == WeaponMode.None && id.Role != TacticalRole.ReconSensor) continue;
                    if (seat.CombatUnit == 0) seat.CombatUnit = tick;
                    uint sim = manager.GetComponentData<SimId>(unit).Value;
                    var position = manager.GetComponentData<UnitPose>(unit).Position;
                    if (!origins.TryGetValue(sim, out var origin)) origins[sim] = position;
                    else if (math.distancesq(origin, position) >= 1 && manager.GetComponentData<LandOrder>(unit).HasGoal)
                        seat.Moved = tick;
                }

                int teams = 0;
                foreach (var seat in manager.GetBuffer<SeatState>(game.Match, true))
                {
                    var line = seats[seat.SeatIndex];
                    if (seat.LiveCores > 0) teams |= 1 << seat.TeamIndex;
                    else if (line.Eliminated == 0) line.Eliminated = tick;
                    if (seat.LiveCores != line.LiveCores || seat.EliminationTick != line.Eliminated || seat.LiveCores > 0 && line.Eliminated > 0)
                        Assert.Fail($"Seat {seat.SeatIndex} at Tick {tick} has {seat.LiveCores} cores and elimination {seat.EliminationTick}");
                }
                int winner = teams switch { 1 => 0, 2 => 1, _ => -1 };
                if (teams == 0 || state.Finished != (winner >= 0) || state.WinningTeam != winner)
                    Assert.Fail($"Tick {tick} live team mask {teams}, finished {state.Finished}, winner {state.WinningTeam}");
                return state.Finished;
            }

            internal void Report()
            {
                var rows = new List<string>();
                foreach (var s in game.Manager.GetBuffer<SeatState>(game.Match, true))
                {
                    var line = seats[s.SeatIndex];
                    rows.Add($"Ordinary {Size}v{Size} Tick {game.Tick} seat {s.SeatIndex} {s.Faction} harvest {line.Harvest} " +
                        $"expansion {line.Expansion} peak {line.PeakIncome} producer {line.Producer} capacity {line.PeakCapacity} {line.Tier} " +
                        $"unit {line.CombatUnit} moved {line.Moved} last built {line.LastBuilt} damage {line.Damage}..{line.LastDamage} " +
                        $"sum {line.DamageDealt:F1} cores {s.LiveCores} out {line.Eliminated} IDs {string.Join(",", line.Products.OrderBy(x => x))}");
                }
                Debug.Log(string.Join("\n", rows));
            }

            internal string Diagnose()
            {
                var manager = game.Manager;
                var orders = manager.GetBuffer<WorkOrder>(game.Match, true).AsNativeArray().ToArray();
                var events = manager.GetBuffer<AiDoctrineEvent>(game.Match, true).AsNativeArray().ToArray();
                var lines = new List<string> { $"No assassination by Tick {game.Tick}" };
                foreach (var e in manager.GetBuffer<SeatEconomy>(game.Match, true))
                {
                    var goal = events.LastOrDefault(x => x.SeatIndex == e.SeatIndex && x.EventKind == AiEventKind.ObjectiveAssigned);
                    var active = orders.Where(x => x.SeatIndex == e.SeatIndex && x.Status is WorkStatus.Active or WorkStatus.Paused);
                    var line = seats[e.SeatIndex];
                    lines.Add($"Seat {e.SeatIndex} out {line.Eliminated} mass {e.MassStored} mother {e.MotherMassStored} energy {e.EnergyStored} " +
                        $"income {e.MassGeneration}/{e.EnergyGeneration} demand {e.MassDemand}/{e.PendingRecoveryEnergyDemand} " +
                        $"throttle {e.MassThrottle} stalled {e.EnergyStalled} last built {line.LastBuilt} last damage {line.LastDamage} " +
                        $"last goal {goal.ActorSimId} {goal.Objective} {goal.TargetCell} at {goal.Tick}, orders " +
                        string.Join(",", active.Select(o => $"{o.Id}/{o.Kind}/{o.UnitId} {o.Status} {o.Progress} blocked {o.ExitBlocked}")));
                }
                return string.Join("\n", lines);
            }

            internal void Verify(SpectatorTelemetrySnapshot snapshot, BatchMatchRecord record)
            {
                Assert.That(snapshot.Finished, Is.True);
                Assert.That(snapshot.Tick, Is.EqualTo(record.DurationTicks));
                Assert.That(snapshot.WinningTeam, Is.EqualTo(record.WinningTeam).And.InRange(0, 1));
                Assert.That(record.Scenario, Is.EqualTo("Ordinary"));
                Assert.That(record.LaunchSeed, Is.EqualTo(snapshot.Seed).And.EqualTo(42));
                Assert.That(record.MapPreset, Is.EqualTo(snapshot.MapPreset).And.EqualTo(MapPreset.TwinStraits));
                Assert.That(record.SeatsPerTeam, Is.EqualTo(Size));
                CollectionAssert.AreEquivalent(snapshot.Seats.Where(s => s.Enabled).Select(s => s.SeatIndex),
                    record.Seats.Select(s => s.SeatIndex));
                Assert.That(record.Seats, Has.Length.EqualTo(Size * 2));
                Assert.That(record.Seats.Where(s => !s.Won).Max(s => s.EliminationTick), Is.EqualTo(snapshot.Tick));
                for (int team = 0; team < 2; team++)
                    Assert.That(record.Seats.Any(s => s.TeamIndex == team && s.TotalDamageDealt > 0), Is.True, $"Team {team} damage");
                Debug.Log($"Ordinary {Size}v{Size} Tick 0..{snapshot.Tick} matched, winner {record.WinningTeam}, " +
                    $"{snapshot.DoctrineEvents.Count} events, {snapshot.TimeSeries.Count} chart samples");
                foreach (var expected in record.Seats)
                {
                    var s = snapshot.Seats[expected.SeatIndex];
                    var line = seats[s.SeatIndex];
                    Debug.Log($"Ordinary {Size}v{Size} seat {s.SeatIndex} mass {s.Economy.TotalMassGenerated:F1} built {expected.UnitsBuilt} " +
                        $"killed {s.Ledger.Killed} lost {s.Ledger.Lost} stalls {s.Economy.MassStallTicks}/{s.Economy.EnergyStallTicks}");
                    Assert.That(s.Enabled, Is.True);
                    Assert.That(s.TeamIndex, Is.EqualTo(expected.TeamIndex));
                    Assert.That(s.Faction, Is.EqualTo(expected.Faction));
                    Assert.That(s.LiveCores, Is.EqualTo(expected.LiveCoresRemaining));
                    Assert.That(s.Eliminated, Is.EqualTo(expected.Eliminated));
                    Assert.That(s.TeamIndex == snapshot.WinningTeam, Is.EqualTo(expected.Won));
                    Assert.That(s.EliminationTick, Is.EqualTo(expected.EliminationTick));
                    Assert.That(Timeline.CountBuilt(s.Ledger), Is.EqualTo(expected.UnitsBuilt));
                    Assert.That(s.Ledger.Lost, Is.EqualTo(expected.UnitsLost));
                    Assert.That(s.Ledger.Killed, Is.EqualTo(expected.UnitsKilled));
                    Assert.That(s.Ledger.TotalDamageDealt, Is.EqualTo(expected.TotalDamageDealt));
                    Assert.That(s.Ledger.MassKilled, Is.EqualTo(expected.MassKilled));
                    Assert.That(s.Ledger.MassLost, Is.EqualTo(expected.MassLost));
                    Assert.That(s.Economy.TotalMassAcquired, Is.EqualTo(expected.TotalMassAcquired));
                    Assert.That(s.Economy.TotalMassReclaimed, Is.EqualTo(expected.TotalMassReclaimed));
                    Assert.That(s.Economy.TotalMassRetoolAndOverflowLoss, Is.EqualTo(expected.TotalMassLoss));
                    Assert.That(s.Economy.TotalEnergyGenerated, Is.EqualTo(expected.TotalEnergyGenerated));
                    Assert.That(s.Economy.ShieldDamageIntercepted, Is.EqualTo(expected.ShieldDamageIntercepted));
                    Assert.That(line.Harvest, Is.Positive, $"Seat {s.SeatIndex} harvest");
                    Assert.That(line.PeakCapacity, Is.Positive, $"Seat {s.SeatIndex} production");
                    Assert.That(line.CombatUnit, Is.Positive, $"Seat {s.SeatIndex} mobile combat unit");
                    Assert.That(line.Moved, Is.Positive, $"Seat {s.SeatIndex} movement");
                }
            }
        }
    }
}
#endif

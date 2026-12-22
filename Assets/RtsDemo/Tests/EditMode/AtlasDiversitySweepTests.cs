using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using UnityEditor;
using UnityEngine;

namespace RtsDemo.Tests
{
    public class AtlasDiversitySweepTests
    {
        [Serializable]
        sealed class PairArchive
        {
            public int Version = 2;
            public BatchMatchRecord[] Records = new BatchMatchRecord[2];
        }

        static MatchLaunchConfig Duel(AtlasProfileMode mode)
        {
            var config = MatchLaunchConfig.CreateAtlasDuel(17);
            config.AtlasProfileMode = mode;
            return config;
        }

        static List<TickDigest> Trace(MatchLaunchConfig config, UnitCatalogAsset catalog, int ticks)
        {
            using var game = new SpectatorEntryFixture(config, catalog);
            var trace = new List<TickDigest>(ticks);
            for (int i = 0; i < ticks; i++)
            {
                game.Step();
                trace.Add(TickDigest.Capture(game.Manager, game.Match));
            }
            return trace;
        }

        static void Finish(BatchMatchRunner runner)
        {
            while (runner.Status == BatchRunStatus.Running) runner.Advance(256);
            Assert.That(runner.Status, Is.EqualTo(BatchRunStatus.Completed), runner.Error?.ToString());
            Assert.That(runner.Completed, Is.EqualTo(runner.Target));
        }

        [Test]
        public void MacroFingerprintLeavesSimulationTickDigestIdentical()
        {
            var config = Duel(AtlasProfileMode.Seeded);
            var expected = Trace(config, null, 450);
            var actual = new List<TickDigest>(450);
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                string path = Path.Combine(folder, "match.json");
                using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 1, maxTicks: 450), path);
                runner.TickCompleted += (manager, match) => actual.Add(TickDigest.Capture(manager, match));
                Finish(runner);
                Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
                var record = BatchMatchLedger.Load(path).Records[0];
                Assert.That(record.DurationTicks, Is.EqualTo(450));
                Assert.That(record.TimedOut, Is.True);
                Assert.That(record.WinningTeam, Is.EqualTo(-1));
                Assert.That(record.Seats.Length, Is.EqualTo(2));
                foreach (var seat in record.Seats)
                {
                    Assert.That(seat.Won, Is.False);
                    Assert.That(seat.Macro.Archetype, Is.Not.Zero);
                    Assert.That(seat.Macro.FirstMineTick, Is.Positive);
                    Assert.That(seat.Macro.FirstThreeMinesHash, Is.Not.Zero);
                    Assert.That(seat.Macro.MassAcquiredAt180s, Is.EqualTo(seat.TotalMassAcquired));
                    Assert.That(seat.Macro.UnitsLostAt360s, Is.EqualTo(seat.UnitsLost));
                }
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Test]
        public void MacroObserverExcludesWreckageAndGuardsMissingWeaponState()
        {
            var config = Duel(AtlasProfileMode.Seeded);
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            try
            {
                using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 1, maxTicks: 15), path);
                runner.TickCompleted += (manager, match) =>
                {
                    if (runner.CurrentTick != 14) return;
                    using var catalogs = manager.CreateEntityQuery(ComponentType.ReadOnly<UnitCatalogSingleton>());
                    var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
                    Assert.That(catalog.Value.TryGetById(123, out var artillery), Is.True);
                    var state = manager.GetComponentData<MatchState>(match);

                    // 只提供观察器需要的组件。缺少 Health 的样本不会进入下一刻的战斗结算。
                    Entity AddArtillery(byte seat)
                    {
                        var entity = manager.CreateEntity(typeof(SimId), typeof(UnitIdentity),
                            typeof(UnitSeatTeam), typeof(UnitPose));
                        manager.SetComponentData(entity, new SimId { Value = ++state.NextSimId });
                        manager.SetComponentData(entity, artillery.Identity);
                        manager.SetComponentData(entity, new UnitSeatTeam
                        {
                            SeatIndex = seat, TeamIndex = config.Seats[seat].TeamIndex
                        });
                        return entity;
                    }

                    AddArtillery(0);
                    manager.AddComponentData(AddArtillery(4), new Wreckage
                    {
                        MassValue = artillery.Combat.MassCost * artillery.WreckageFraction
                    });
                    manager.AddComponentData(AddArtillery(4), new WeaponState { ShotCount = 1 });
                    manager.SetComponentData(match, state);
                };
                Finish(runner);
                var seats = runner.Ledger.Records[0].Seats;
                var unarmed = Array.Find(seats, seat => seat.SeatIndex == 0).Macro;
                var fired = Array.Find(seats, seat => seat.SeatIndex == 4).Macro;
                Assert.That(unarmed.SettleArtilleryBuilt, Is.EqualTo(1));
                Assert.That(unarmed.SettleArtilleryFired, Is.Zero);
                Assert.That(fired.SettleArtilleryBuilt, Is.EqualTo(1));
                Assert.That(fired.SettleArtilleryFired, Is.EqualTo(1));
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void ShallowWaterStructureDoesNotCountAsNavalMobile()
        {
            var config = Duel(AtlasProfileMode.Seeded);
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            try
            {
                using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 1, maxTicks: 15), path);
                runner.TickCompleted += (manager, match) =>
                {
                    if (runner.CurrentTick != 14) return;
                    var ledger = manager.GetBuffer<SeatLedger>(match);
                    for (int i = 0; i < ledger.Length; i++)
                    {
                        if (ledger[i].SeatIndex != 0) continue;
                        var row = ledger[i];
                        row.SeaSurface.Built++;
                        ledger[i] = row;
                    }
                };
                Finish(runner);
                var macro = Array.Find(runner.Ledger.Records[0].Seats, seat => seat.SeatIndex == 0).Macro;
                Assert.That(macro.SeaSurfaceBuilt, Is.GreaterThanOrEqualTo(1));
                Assert.That(macro.NavalMobileBuilt, Is.Zero);
                Assert.That(macro.FirstNavalModuleTick, Is.Zero);
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Test]
        public void MacroObserverTracksS3DiagnosticBucketsWithoutSimulationDrift()
        {
            var config = Duel(AtlasProfileMode.Seeded);
            var expected = Trace(config, null, 30);
            var actual = new List<TickDigest>(30);
            string driftPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            string samplePath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
            try
            {
                using (var driftRunner = BatchMatchRunner.Start(new BatchMatchRequest(config, 1, maxTicks: 30), driftPath))
                {
                    driftRunner.TickCompleted += (manager, match) => actual.Add(TickDigest.Capture(manager, match));
                    Finish(driftRunner);
                    Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
                }

                using var runner = BatchMatchRunner.Start(new BatchMatchRequest(config, 1, maxTicks: 14), samplePath);
                runner.TickCompleted += (manager, match) =>
                {
                    if (runner.CurrentTick != 13) return;
                    using var catalogs = manager.CreateEntityQuery(ComponentType.ReadOnly<UnitCatalogSingleton>());
                    var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
                    Assert.That(catalog.Value.TryGetById(108, out var factoryDef), Is.True);
                    Assert.That(catalog.Value.TryGetById(106, out var engineerDef), Is.True);
                    Assert.That(catalog.Value.TryGetById(123, out var artilleryDef), Is.True);
                    Assert.That(artilleryDef.Weapon.SettleTicks, Is.Positive);

                    UnitPose seatPose = default;
                    using (var poseQuery = manager.CreateEntityQuery(
                        ComponentType.ReadOnly<UnitSeatTeam>(), ComponentType.ReadOnly<UnitPose>()))
                    using (var existing = poseQuery.ToEntityArray(Allocator.Temp))
                    {
                        foreach (var candidate in existing)
                        {
                            if (manager.GetComponentData<UnitSeatTeam>(candidate).SeatIndex != 0) continue;
                            seatPose = manager.GetComponentData<UnitPose>(candidate);
                            break;
                        }
                    }

                    var state = manager.GetComponentData<MatchState>(match);
                    var owner = new UnitSeatTeam { SeatIndex = 0, TeamIndex = config.Seats[0].TeamIndex };
                    const uint upgradeOrderId = 900001u;
                    const uint assistedOrderId = 900005u;

                    uint factoryId = ++state.NextSimId;
                    var factory = manager.CreateEntity(
                        typeof(AtlasBuilding), typeof(UnitIdentity), typeof(UnitPose), typeof(TeamIntel),
                        typeof(UnitSeatTeam), typeof(Health), typeof(SimId), typeof(UnitTurretYaw),
                        typeof(LandOrder), typeof(WeaponState), typeof(WorkAssignment),
                        typeof(UniversalFactoryState), typeof(EnergyConsumer));
                    manager.SetComponentData(factory, new AtlasBuilding
                    {
                        InitialModule = FactoryModuleKind.Land,
                        Mass = factoryDef.Combat.MassCost,
                        Energy = factoryDef.Combat.EnergyCost,
                        Work = factoryDef.Combat.BuildTime
                    });
                    manager.SetComponentData(factory, factoryDef.Identity);
                    manager.SetComponentData(factory, seatPose);
                    manager.SetComponentData(factory, owner);
                    manager.SetComponentData(factory, new Health { Current = factoryDef.Combat.MaxHealth });
                    manager.SetComponentData(factory, new SimId { Value = factoryId });
                    manager.SetComponentData(factory, new WorkAssignment { OrderId = upgradeOrderId });
                    manager.SetComponentData(factory, new UniversalFactoryState
                    {
                        BaseTier = TechTier.T1, ActiveModule = FactoryModuleKind.Land, ActiveOrderId = upgradeOrderId
                    });

                    // 缺少 Health 的观察样本不会进入下一刻的经济或战斗改写。
                    void AddEngineer(uint orderId)
                    {
                        var engineer = manager.CreateEntity(typeof(SimId), typeof(UnitIdentity),
                            typeof(UnitSeatTeam), typeof(UnitPose), typeof(WorkAssignment));
                        manager.SetComponentData(engineer, new SimId { Value = ++state.NextSimId });
                        manager.SetComponentData(engineer, engineerDef.Identity);
                        manager.SetComponentData(engineer, owner);
                        manager.SetComponentData(engineer, seatPose);
                        manager.SetComponentData(engineer, new WorkAssignment { OrderId = orderId });
                    }

                    AddEngineer(upgradeOrderId);
                    AddEngineer(assistedOrderId);
                    AddEngineer(assistedOrderId);

                    var artillery = manager.CreateEntity(typeof(SimId), typeof(UnitIdentity),
                        typeof(UnitSeatTeam), typeof(UnitPose), typeof(WeaponState));
                    manager.SetComponentData(artillery, new SimId { Value = ++state.NextSimId });
                    manager.SetComponentData(artillery, artilleryDef.Identity);
                    manager.SetComponentData(artillery, owner);
                    manager.SetComponentData(artillery, seatPose);
                    manager.SetComponentData(artillery, new WeaponState { StillTicks = artilleryDef.Weapon.SettleTicks });

                    var orders = manager.GetBuffer<WorkOrder>(match);
                    orders.Add(new WorkOrder
                    {
                        Id = upgradeOrderId, SeatIndex = 0, ProducerId = factoryId,
                        Kind = WorkKind.FactoryUpgrade, Status = WorkStatus.Active,
                        UnitId = 108, UpgradeTier = TechTier.T2
                    });
                    orders.Add(new WorkOrder
                    {
                        Id = 900002u, SeatIndex = 0, Kind = WorkKind.Construction,
                        Status = WorkStatus.Complete, UnitId = 160
                    });
                    orders.Add(new WorkOrder
                    {
                        Id = 900003u, SeatIndex = 0, Kind = WorkKind.Construction,
                        Status = WorkStatus.Complete, UnitId = 167
                    });
                    orders.Add(new WorkOrder
                    {
                        Id = 900004u, SeatIndex = 0, Kind = WorkKind.Construction,
                        Status = WorkStatus.Complete, UnitId = 146
                    });

                    var economies = manager.GetBuffer<SeatEconomy>(match);
                    for (int i = 0; i < economies.Length; i++)
                    {
                        if (economies[i].SeatIndex != 0) continue;
                        var eco = economies[i];
                        eco.TotalMassReclaimed += 50;
                        economies[i] = eco;
                    }

                    manager.SetComponentData(match, state);
                };
                Finish(runner);
                var macro = Array.Find(runner.Ledger.Records[0].Seats, seat => seat.SeatIndex == 0).Macro;
                Assert.That(macro.FirstTier2StartTick, Is.EqualTo(14u));
                Assert.That(macro.FirstLongRangeArtilleryTick, Is.EqualTo(14u));
                Assert.That(macro.LongRangeArtilleryBuilt, Is.EqualTo(1));
                Assert.That(macro.ShieldBuilt, Is.EqualTo(1));
                Assert.That(macro.Tier3ShieldBuilt, Is.EqualTo(1));
                Assert.That(macro.DefenseBuilt, Is.GreaterThanOrEqualTo(1));
                Assert.That(macro.AssistedOrders, Is.EqualTo(2));
                Assert.That(macro.FactoryUpgradeAssisted, Is.EqualTo(1));
                Assert.That(macro.FirstReclaimTick, Is.EqualTo(14u));
                Assert.That(macro.SettleArtilleryBuilt, Is.EqualTo(1));
                Assert.That(macro.SettleArtilleryDeployed, Is.EqualTo(1));
                Assert.That(macro.SettleArtilleryFired, Is.Zero);
            }
            finally
            {
                if (File.Exists(driftPath)) File.Delete(driftPath);
                if (File.Exists(samplePath)) File.Delete(samplePath);
            }
        }

        [Test, Timeout(1500000)]
        public void RunDiversitySweep()
        {
            string folder = Environment.GetEnvironmentVariable("RTS_DIVERSITY_OUT");
            if (string.IsNullOrEmpty(folder)) return;
            uint limit = uint.Parse(Environment.GetEnvironmentVariable("RTS_DIVERSITY_LIMIT") ?? "36000");
            int seeded = int.Parse(Environment.GetEnvironmentVariable("RTS_DIVERSITY_SEEDS") ?? "16");
            int baseline = int.Parse(Environment.GetEnvironmentVariable("RTS_DIVERSITY_BASELINE_SEEDS") ?? "8");
            var catalog = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(catalog, Is.Not.Null);
            Directory.CreateDirectory(folder);

            void RunGroup(string file, AtlasProfileMode mode, int count)
            {
                var request = new BatchMatchRequest(Duel(mode), count, BatchSeedStrategy.Incrementing, maxTicks: limit);
                using var runner = BatchMatchRunner.Start(request, Path.Combine(folder, file), catalog);
                Finish(runner);
            }

            RunGroup("baseline.json", AtlasProfileMode.Standard, baseline);
            RunGroup("seeded.json", AtlasProfileMode.Seeded, seeded);
            var pair = new PairArchive();
            for (int i = 0; i < 2; i++)
            {
                var config = Duel(AtlasProfileMode.Seeded);
                config.SetSeatProfileMode(0, i == 0 ? AtlasProfileMode.Aggro : AtlasProfileMode.Tech);
                config.SetSeatProfileMode(4, i == 0 ? AtlasProfileMode.Tech : AtlasProfileMode.Aggro);
                var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, maxTicks: limit);
                string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    using var runner = BatchMatchRunner.Start(request, path, catalog);
                    Finish(runner);
                    pair.Records[i] = runner.Ledger.Records[0];
                    pair.Records[i].Ordinal = i;
                }
                finally
                {
                    File.Delete(path);
                }
            }
            File.WriteAllText(Path.Combine(folder, "symmetry.json"), JsonUtility.ToJson(pair));

            const int ticks = 1800;
            var expected = Trace(Duel(AtlasProfileMode.Seeded), catalog, ticks);
            var actual = Trace(Duel(AtlasProfileMode.Seeded), catalog, ticks);
            string difference = TickDigest.FirstDifference(expected, actual);
            string first = "null";
            if (difference != null)
                for (int i = 0; i < ticks; i++)
                    if (TickDigest.FirstDifference(new[] { expected[i] }, new[] { actual[i] }) != null)
                    {
                        first = (i + 1).ToString();
                        break;
                    }
            string passed = difference == null ? "true" : "false";
            File.WriteAllText(Path.Combine(folder, "determinism.json"),
                $"{{\"seed\":17,\"ticks\":{ticks},\"passed\":{passed},\"first_diff_tick\":{first}}}");
            Assert.That(difference, Is.Null);
        }
    }
}

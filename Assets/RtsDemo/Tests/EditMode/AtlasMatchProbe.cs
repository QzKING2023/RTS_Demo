using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using static System.FormattableString;

namespace RtsDemo.Tests
{
    // 只读普通观战入口结算后的状态。全知数据仅供离线排查，不能替代验收断言。
    public class AtlasMatchProbe
    {
        static MatchLaunchConfig Setup(string scene, uint seed, string policy)
        {
            var config = scene switch
            {
                "basin" => MatchLaunchConfig.CreateDefault(1, MapPreset.SplitBasin, seed),
                "straits" => MatchLaunchConfig.CreateDefault(2, MapPreset.TwinStraits, seed),
                "cliffs" => MatchLaunchConfig.CreateDefault(3, MapPreset.HighCliffs, seed),
                "setons" => MatchLaunchConfig.CreateDefault(4, MapPreset.SetonsIsthmus, seed),
                "fjord" => MatchLaunchConfig.CreateDefault(1, MapPreset.CanisFjord, seed),
                _ => throw new ArgumentException(scene)
            };
            if (scene == "straits")
                foreach (var seat in config.Seats.Where(s => s.Enabled).ToArray())
                    config.SetSeatFaction(seat.SeatIndex, (Faction)((seat.SeatIndex % 4 + seat.TeamIndex) % 3));
            if (scene == "cliffs")
            {
                config.SetSeatFaction(4, Faction.Lattice);
                config.SetSeatTeam(0, 1);
                config.SetSeatTeam(4, 0);
            }
            if (scene == "setons" || scene == "fjord")
                foreach (var seat in config.Seats.Where(s => s.Enabled).ToArray())
                    config.SetSeatFaction(seat.SeatIndex, Faction.Atlas);
            if (policy != "Default")
            {
                if (!Enum.GetNames(typeof(AtlasOpeningVersion)).Contains(policy))
                    throw new ArgumentException(policy);
                config.AtlasOpening = Enum.Parse<AtlasOpeningVersion>(policy);
            }
            return config;
        }

        [Test, Timeout(1500000)]
        public void CompareOrdinaryMatch()
        {
            // 常规回归只检查记录开关对仿真的影响，不展开长局。
            var expected = new List<TickDigest>();
            var actual = new List<TickDigest>();
            using (var plain = new SpectatorEntryFixture(Setup("basin", 42, "Default")))
                for (int i = 0; i < 450; i++)
                {
                    plain.Step();
                    expected.Add(TickDigest.Capture(plain.Manager, plain.Match));
                }
            Observe(Setup("basin", 42, "Default"), 450, TextWriter.Null, actual);
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);

            var root = Environment.GetEnvironmentVariable("RTS_ATLAS_PROBE");
            if (string.IsNullOrEmpty(root)) return;
            var plan = File.ReadAllLines(Path.Combine(root, "plan.txt"));
            int limit = int.Parse(plan[2]);
            Assert.That(limit, Is.InRange(1, 36000));
            for (int i = 0; i < 2; i++)
            {
                var config = Setup(plan[0], uint.Parse(plan[1]), plan[3 + i]);
                var file = Path.Combine(root, i == 0 ? "baseline.csv" : "candidate.csv");
                using var writer = new StreamWriter(File.Open(file, FileMode.CreateNew));
                using var buildings = new StreamWriter(File.Open(Path.ChangeExtension(file, "buildings.csv"), FileMode.CreateNew));
                buildings.WriteLine("tick,seat,id,unit,tier,module");
                Observe(config, limit, writer, null, buildings);
            }
        }

        static void Observe(MatchLaunchConfig config, int limit, TextWriter output, List<TickDigest> digest, TextWriter buildings = null)
        {
            using var game = new SpectatorEntryFixture(config);
            var manager = game.Manager;
            var match = game.Match;
            AtlasEncounterExport.Attach(manager, match);
            manager.AddBuffer<ProductionDelivery>(match);
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            var size = maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value.CellSize;
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            var catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            using var units = manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity), typeof(UnitSeatTeam));
            var seen = new HashSet<uint>();
            var levels = new Dictionary<uint, (TechTier tier, FactoryModuleKind module)>();
            uint nextId = 0;
            output.WriteLine(Invariant($"config,{config.MapPreset},{config.Seed},{limit},{size:R},{config.AtlasOpening}"));
            foreach (var seat in config.Seats.Where(s => s.Enabled))
                output.WriteLine($"seat,{seat.SeatIndex},{seat.TeamIndex},{seat.Faction}");
            while (true)
            {
                var state = game.State;
                var tick = state.Tick;
                // 旁路记录已完工提取器和母厂的状态变化，精度为半秒。
                if (buildings != null && (tick % 15 == 0 || state.Finished || tick == limit))
                {
                    using var snapshot = units.ToEntityArray(Allocator.Temp);
                    foreach (var entity in snapshot)
                    {
                        var unit = manager.GetComponentData<UnitIdentity>(entity);
                        if (unit.UnitId != 107 && unit.UnitId != 108 || manager.HasComponent<Wreckage>(entity) ||
                            !manager.HasComponent<AtlasBuilding>(entity)) continue;
                        var building = manager.GetComponentData<AtlasBuilding>(entity);
                        if (building.IsSite || !building.IsDeployed) continue;
                        uint id = manager.GetComponentData<SimId>(entity).Value;
                        var tier = unit.Tier;
                        FactoryModuleKind module = default;
                        if (unit.UnitId == 108)
                        {
                            if (!manager.HasComponent<UniversalFactoryState>(entity)) continue;
                            var factory = manager.GetComponentData<UniversalFactoryState>(entity);
                            tier = factory.BaseTier;
                            module = factory.ActiveModule;
                        }
                        if (levels.TryGetValue(id, out var last) && last == (tier, module)) continue;
                        levels[id] = (tier, module);
                        var owner = manager.GetComponentData<UnitSeatTeam>(entity);
                        buildings.WriteLine($"{tick},{owner.SeatIndex},{id},{unit.UnitId},{tier},{(unit.UnitId == 108 ? module.ToString() : "")}");
                    }
                }
                if (tick == 0 || state.NextSimId != nextId)
                {
                    nextId = state.NextSimId;
                    using var entities = units.ToEntityArray(Allocator.Temp);
                    foreach (var entity in entities)
                    {
                        var id = manager.GetComponentData<SimId>(entity).Value;
                        if (!seen.Add(id)) continue;
                        var owner = manager.GetComponentData<UnitSeatTeam>(entity);
                        var identity = manager.GetComponentData<UnitIdentity>(entity);
                        if (!catalog.Value.TryGetById(identity.UnitId, out var def))
                            throw new InvalidDataException("无法识别单位类型");
                        var kind = identity.IsStructure ? "building" :
                            !identity.IsCommandCore && (def.Weapon.Mode != WeaponMode.None ||
                            identity.Role == TacticalRole.ReconSensor) ? "mobile" : "other";
                        output.WriteLine($"born,{tick},{owner.SeatIndex},{id},{kind},{identity.UnitId}");
                    }
                }
                foreach (var p in manager.GetBuffer<ProductionDelivery>(match, true))
                    output.WriteLine($"delivery,{tick},{p.SimId}");
                foreach (var d in manager.GetBuffer<AtlasTacticalDecision>(match, true))
                {
                    var goal = d.Command.GoalCell;
                    output.WriteLine(Invariant($"order,{tick},{d.Seat},{d.Actor},{d.Task},{d.Reason},{d.Choice.Wave},{d.Position.x:R},{d.Position.y:R},{goal.x},{goal.y}"));
                }
                foreach (var p in manager.GetBuffer<ProjectileEvidence>(match, true))
                    if (p.Kind == ProjectileEvent.Launch || p.Damage > 0)
                        output.WriteLine(Invariant($"shot,{tick},{p.Seat},{p.Source},{p.Kind},{p.Shot},{p.Target},{p.Damage:R}"));
                // 光束会保留三刻，只登记刚发射的那一次。全部伤害另从赛后账本读取。
                foreach (var beam in manager.GetBuffer<LaserLance>(match, true))
                    if (beam.Tick == tick)
                        output.WriteLine($"shot,{tick},{beam.SeatIndex},{beam.SourceId},Launch,{beam.ShotId},{beam.HitId},0");
                if (tick % 300 == 0 || state.Finished || tick == limit)
                    foreach (var seat in manager.GetBuffer<SeatLedger>(match, true))
                        output.WriteLine(Invariant($"total,{tick},{seat.SeatIndex},{seat.TotalDamageDealt:R}"));
                foreach (var loss in manager.GetBuffer<BattlefieldLoss>(match, true))
                    output.WriteLine($"loss,{tick},{loss.Seat},{loss.SimId}");
                foreach (var seat in manager.GetBuffer<SeatState>(match, true))
                    if (tick > 0 && seat.EliminationTick == tick)
                        output.WriteLine($"eliminated,{tick},{seat.SeatIndex},0");
                if (state.Finished || tick == limit)
                {
                    if (state.Finished) game.AssertAssassination();
                    output.WriteLine($"end,{tick},{state.Finished},{state.WinningTeam}");
                    return;
                }
                game.Step();
                digest?.Add(TickDigest.Capture(manager, match));
            }
        }
    }
}

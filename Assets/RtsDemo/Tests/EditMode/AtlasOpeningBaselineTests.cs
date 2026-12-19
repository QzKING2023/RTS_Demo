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
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    internal static class AtlasOpeningFixture
    {
        public static List<TickDigest> ObserveFixedBatch(MatchLaunchConfig config, int limit,
            AtlasSettlementObserver observer, bool finished, Action<EntityManager, Entity> attach = null,
            Func<EntityManager, Entity, TickDigest> capture = null, UnitCatalogAsset catalog = null,
            bool includeOpening = false)
        {
            var actual = new List<TickDigest>();
            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            try
            {
                var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed);
                using var batch = BatchMatchRunner.Start(request, path, catalog);
                batch.MatchStarted += observer.Attach;
                if (attach != null) batch.MatchStarted += attach;
                batch.TickCompleted += observer.Observe;
                capture ??= TickDigest.Capture;
                if (includeOpening)
                    batch.MatchStarted += (manager, match) => actual.Add(capture(manager, match));
                batch.TickCompleted += (manager, match) => actual.Add(capture(manager, match));
                batch.Advance(limit);
                Assert.That(batch.Error, Is.Null);
                Assert.That(batch.Status, Is.EqualTo(finished ? BatchRunStatus.Completed : BatchRunStatus.Running));
                Assert.That(batch.FirstOrders, Is.Null);
                return actual;
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        public static void Isolate(EntityManager manager, Entity match, MatchLaunchConfig config, int team)
        {
            if (team == -1) return;
            if (team is not (0 or 1)) throw new ArgumentOutOfRangeException(nameof(team));
            var controlled = manager.GetBuffer<AiControlledSeat>(match);
            for (int i = controlled.Length - 1; i >= 0; --i)
                if (config.Seats[controlled[i].SeatIndex].TeamIndex != team) controlled.RemoveAt(i);

            // Without a goal even an uncontrolled unit advances on hostile cores and fires.
            using var map = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            var cellSize = map.GetSingleton<MapBlueprintSingleton>().Blueprint.Value.CellSize;
            using var query = manager.CreateEntityQuery(typeof(UnitSeatTeam), typeof(UnitPose));
            using var units = query.ToEntityArray(Allocator.Temp);
            foreach (var unit in units)
            {
                if (manager.GetComponentData<UnitSeatTeam>(unit).TeamIndex == team) continue;
                var position = manager.GetComponentData<UnitPose>(unit).Position;
                manager.SetComponentData(unit, new LandOrder
                {
                    HasGoal = true, GoalCell = (int2)math.floor(position / cellSize),
                    HasDestination = true, Destination = position
                });
                manager.SetComponentData(unit, new WeaponState { NextFireTick = uint.MaxValue });
            }
        }

        public static MatchLaunchConfig Config(int seatsPerTeam, uint seed, AtlasOpeningVersion version)
        {
            var preset = MapPresetSpec.RecommendedCompetitiveForSeats(seatsPerTeam);
            // Pin the ordered home cells and all deposit coordinates from 1d39068.
            MapPresetSpec.TryGetCompetitiveDefinition(preset, out var map);
            uint fingerprint = 17;
            void Add(int2 cell) => fingerprint = unchecked(fingerprint * 31 + (uint)(cell.x * 256 + cell.y));
            foreach (var anchor in map.SeatAnchors)
            {
                Add(anchor.AlphaCell);
                Add(anchor.BravoCell);
            }
            foreach (var deposit in map.Deposits) Add(deposit.Cell);
            var expected = new uint[] { 821674728, 1536496721, 1388308792, 3782265787 };
            Assert.That(fingerprint, Is.EqualTo(expected[seatsPerTeam - 1]), preset.ToString());
            var config = MatchLaunchConfig.CreateDefault(seatsPerTeam, preset, seed);
            config.AtlasOpening = version;
            for (int i = 0; i < MatchLaunchConfig.SeatCount; i++)
            {
                config.SetSeatFaction(i, Faction.Atlas);
                config.SetSeatTeam(i, i / 4);
            }
            return config;
        }
    }

    public class AtlasOpeningBaselineTests
    {
        [Test]
        public void LegacyIncomeTracksEachSeatInBothEntries(
            [Range(1, 4)] int seatsPerTeam, [Values(42u, 20261218u)] uint seed, [Values(false, true)] bool near)
        {
            var config = AtlasOpeningFixture.Config(seatsPerTeam, seed, AtlasOpeningVersion.LegacyC0);
            MapPresetSpec.TryGetCompetitiveDefinition(config.MapPreset, out var definition);
            if (near)
            {
                var map = config.BuildMap();
                var deposits = map.MassDeposits.ToArray();
                foreach (var anchor in definition.SeatAnchors)
                for (int team = 0; team < 2; team++)
                {
                    var spawn = anchor.ForTeam(team);
                    var closest = Enumerable.Range(0, deposits.Length)
                        .OrderBy(i => math.lengthsq((float2)(deposits[i] - spawn))).First();
                    deposits[closest] = spawn + new int2(team == 0 ? 2 : -2, 0);
                    Assert.That(math.distance((float2)spawn, deposits[closest]) * map.CellSize, Is.EqualTo(8));
                }
                config.TestMapOverride = new MapBlueprint(map.Size, map.CellSize, map.Elevations,
                    map.Symmetry, map.Cells.ToArray(), deposits);
            }
            var scenario = $"{config.MapPreset} {seatsPerTeam}v{seatsPerTeam} Atlas {config.AtlasOpening} seed={seed} " +
                $"layout={(near ? "near8" : "1d39068")}";
            var trace = new List<TickDigest>();
            var second = new List<TickDigest>();
            var observations = config.GetAiControlledSeatIndices().ToDictionary(i => i, i => new Observation());
            using (var game = new SpectatorEntryFixture(config))
            {
                Assert.That(game.Manager.GetComponentData<AtlasOpeningPolicy>(game.Match).Version,
                    Is.EqualTo(AtlasOpeningVersion.LegacyC0), scenario);
                for (int i = 0; i < 900; i++)
                {
                    game.Step();
                    trace.Add(TickDigest.Capture(game.Manager, game.Match));
                    var tick = game.State.Tick;
                    foreach (var economy in game.Manager.GetBuffer<SeatEconomy>(game.Match, true))
                        observations[economy.SeatIndex].Record(tick, economy);
                    foreach (var order in game.Manager.GetBuffer<WorkOrder>(game.Match, true))
                        observations[order.SeatIndex].Record(tick, order);
                }
            }

            var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
            try
            {
                var request = new BatchMatchRequest(config, 1, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed);
                using var batch = BatchMatchRunner.Start(request, path);
                batch.TickCompleted += (manager, match) => second.Add(TickDigest.Capture(manager, match));
                batch.Advance(900);
                Assert.That(batch.Error, Is.Null, scenario);
            }
            finally { if (File.Exists(path)) File.Delete(path); }

            foreach (var pair in observations)
            {
                var seat = config.Seats[pair.Key];
                var spawn = definition.SeatAnchors[pair.Key % 4].ForTeam(seat.TeamIndex);
                TestContext.WriteLine($"{scenario} seat={pair.Key} team={seat.TeamIndex} spawn={spawn} {pair.Value}");
            }
            Assert.That(TickDigest.FirstDifference(trace, second), Is.Null, scenario);
            foreach (var pair in observations)
            {
                var row = pair.Value;
                var label = $"{scenario} seat={pair.Key} {row}";
                Assert.That(row.LastTick, Is.EqualTo(900), label);
                Assert.That(row.Accepted > 0, Is.EqualTo(near), label);
                Assert.That(row.Completed, Is.EqualTo(near ? 90 : 0), label);
                if (near) Assert.That(row.Income, Is.InRange(1u, 899u), label);
                else Assert.That(row.Income, Is.Zero, label);
            }
        }

        sealed class Observation
        {
            public uint LastTick, Accepted, Completed, Income;
            SeatEconomy last;
            double massSpent, energySpent;
            readonly Dictionary<uint, string> orders = new();

            public void Record(uint tick, SeatEconomy economy)
            {
                LastTick = tick;
                last = economy;
                massSpent += economy.MassSpent;
                energySpent += economy.EnergySpent;
                if (Income == 0 && economy.TotalMassGenerated > 0) Income = tick;
            }

            public void Record(uint tick, WorkOrder order)
            {
                if (!orders.ContainsKey(order.Id))
                    orders.Add(order.Id, $"{tick}#{order.Id}:{order.UnitId}@{order.Position}");
                if (order.UnitId != 107 || order.Kind != WorkKind.Construction) return;
                if (Accepted == 0) Accepted = tick;
                if (Completed == 0 && order.Status == WorkStatus.Complete) Completed = tick;
            }

            public override string ToString() =>
                $"tick={LastTick} accepted={Accepted} completed={Completed} income={Income} " +
                $"mined={last.TotalMassGenerated:R} reclaimed={last.TotalMassReclaimed:R} " +
                $"spent={massSpent:R}/{energySpent:R} stored={last.MassStored:R}/{last.EnergyStored:R} " +
                $"orders={string.Join(",", orders.Values)}";
        }

        [Test]
        public void FixedRequestPreservesVersionAndDoesNotRotateMapOrSeed()
        {
            var config = AtlasOpeningFixture.Config(3, 20261218, AtlasOpeningVersion.BudgetOnly);
            var request = new BatchMatchRequest(config, 2, BatchSeedStrategy.Fixed, BatchMapStrategy.Fixed);
            config.AtlasOpening = AtlasOpeningVersion.Spectator;
            var second = request.ConfigFor(1);
            Assert.That(second.AtlasOpening, Is.EqualTo(AtlasOpeningVersion.BudgetOnly));
            Assert.That(second.Seed, Is.EqualTo(20261218));
            Assert.That(second.MapPreset, Is.EqualTo(MapPreset.CrossfireCanal));
            CollectionAssert.AreEqual(new byte[] { 0, 1, 2, 4, 5, 6 }, second.GetAiControlledSeatIndices());
            Assert.That(second.Seats.Where(s => s.Enabled).All(s => s.Faction == Faction.Atlas));
        }
    }
}

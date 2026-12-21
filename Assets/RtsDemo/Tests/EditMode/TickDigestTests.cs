using System;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;

namespace RtsDemo.Tests
{
    public class TickDigestTests
    {
        static CombatTestWorld SmallBattle(FlightProfile? flight = null) => new(new[]
        {
            CombatTestWorld.Seat(0, 2, 3), CombatTestWorld.Seat(4, 13, 3)
        }, reverseAllocation: true, flight: flight);

        [Test]
        public void FullSnapshotSeesEveryChangeWithinOneTick()
        {
            using var game = SmallBattle();
            var manager = game.Manager;
            var match = game.Match;
            var scratch = new TickDigest.BattleHistory();
            TickDigest Snapshot()
            {
                var actual = TickDigest.Capture(manager, match, scratch);
                Assert.That(actual.CsvRow(), Is.EqualTo(TickDigest.Capture(manager, match).CsvRow()));
                return actual;
            }
            var previous = Snapshot();
            void Changed(string category)
            {
                var current = Snapshot();
                Assert.That(TickDigest.FirstDifference(new[] { previous }, new[] { current }),
                    Does.StartWith("Tick 0 " + category + ":"));
                previous = current;
            }

            var id = manager.GetComponentData<SimId>(game.Units[1]);
            manager.DestroyEntity(game.Units[1]);
            Changed("Units");
            var unit = manager.CreateEntity(typeof(SimId), typeof(Health));
            manager.SetComponentData(unit, id);
            Changed("Units");
            manager.RemoveComponent<Health>(unit); // 组件缺失和生命值为零须有区别。
            Changed("Units");
            manager.AddComponentData(unit, new UnitPose { Elevation = 4 });
            Changed("Movement");
            manager.AddComponentData(unit, new TeamIntel());
            Changed("Intel");
            manager.AddComponentData(unit, new WorkAssignment { OrderId = 12 });
            Changed("Orders");
            manager.AddComponentData(unit, new EnergyConsumer { Stalled = true });
            Changed("Economy");
            manager.AddComponentData(unit, new UniversalFactoryState { ActiveOrderId = 12 });
            Changed("Faction");
            manager.SetComponentData(unit, new UniversalFactoryState { ActiveOrderId = 12, RetoolFlashTicks = 1 });
            Assert.That(Snapshot().CsvRow(), Is.EqualTo(previous.CsvRow()));
            manager.AddComponentData(unit, new WeaponState { NextFireTick = 7 });
            Changed("Combat");
            var seats = manager.GetBuffer<SeatState>(match);
            var seat = seats[0];
            seat.LiveCores++;
            seats[0] = seat;
            Changed("Seats");
            var state = game.State;
            state.NextShotId++;
            manager.SetComponentData(match, state);
            Changed("Match");
            var events = manager.AddBuffer<AiDoctrineEvent>(match);
            events.Add(new AiDoctrineEvent { Sequence = 1 });
            events.Add(new AiDoctrineEvent { Sequence = 2 });
            Changed("Events");
            events[0] = new AiDoctrineEvent { Sequence = 1, Wave = 10 };
            Changed("Events");

            // 跨多个分块，倒序分配编号，也要按无符号编号升序读取。
            var archetype = manager.CreateArchetype(typeof(SimId), typeof(Wreckage));
            using var wrecks = manager.CreateEntity(archetype, 260, Allocator.Temp);
            for (int i = 0; i < wrecks.Length; i++)
            {
                manager.SetComponentData(wrecks[i], new SimId { Value = uint.MaxValue - (uint)i });
                manager.SetComponentData(wrecks[i], new Wreckage { MassValue = i });
            }
            Changed("Units");
            manager.SetComponentData(wrecks[0], id);
            Changed("Units");
            manager.DestroyEntity(wrecks[0]);
            Changed("Units");
        }

        [Test]
        public void ContinuousBattleMatchesAcrossMapAndCatalogChanges()
        {
            var flight = FlightProfile.Default;
            flight.HighY++;
            using var restart = SmallBattle(flight);
            using var map = MapBlueprintBlob.Create(CombatTestWorld.Blueprint(16, 8, (x, y) =>
                new MapCell(x == 15 && y == 7 ? ElevationTier.Plateau : ElevationTier.Plains), null),
                Allocator.Persistent);
            using var game = SmallBattle();
            var manager = game.Manager;
            var match = game.Match;
            var history = new TickDigest.BattleHistory();
            var reference = new TickDigest.BattleHistory(reference: true);
            var pairedReference = new TickDigest.BattleHistory(reference: true);
            manager.AddBuffer<AiDoctrineEvent>(match);
            manager.AddBuffer<AtlasSupportEvent>(match).Add(new AtlasSupportEvent { RequestId = 1 });
            manager.AddBuffer<ProductionDelivery>(match).Add(new ProductionDelivery
            {
                Unit = game.Units[1], OrderId = 8, SimId = 2
            });

            void CompareAndAdvance(bool paired = true)
            {
                var state = game.State;
                var events = manager.GetBuffer<AiDoctrineEvent>(match);
                // 没有新增事件的刻，完整状态里依然要保留之前的事件。
                if (state.Tick != 1)
                    events.Add(new AiDoctrineEvent
                    {
                        Sequence = (uint)events.Length + 1, Tick = state.Tick, EventKind = AiEventKind.Support
                    });
                var expectedState = TickDigest.Capture(manager, match);
                var expectedBattle = TickDigest.CaptureBattle(manager, match, reference);
                void ComparePair(TickDigest.BattleHistory source)
                {
                    var battle = TickDigest.CaptureBattle(manager, match, source, out var fullState);
                    Assert.That(fullState.CsvRow(), Is.EqualTo(expectedState.CsvRow()));
                    Assert.That(battle.CsvRow(), Is.EqualTo(expectedBattle.CsvRow()));
                }
                if (paired)
                {
                    ComparePair(pairedReference);
                    ComparePair(history);
                }
                else
                    Assert.That(TickDigest.CaptureBattle(manager, match, history).CsvRow(),
                        Is.EqualTo(expectedBattle.CsvRow()));
                state.Tick++;
                manager.SetComponentData(match, state);
            }

            void CheckSpaceChange<T>(T replacement) where T : unmanaged, IComponentData
            {
                using var query = manager.CreateEntityQuery(typeof(T));
                var before = TickDigest.Capture(manager, match, history);
                manager.SetComponentData(query.GetSingletonEntity(), replacement);
                var after = TickDigest.Capture(manager, match, history);
                Assert.That(after.CsvRow(), Is.EqualTo(TickDigest.Capture(manager, match).CsvRow()));
                Assert.That(TickDigest.FirstDifference(new[] { before }, new[] { after }),
                    Does.StartWith($"Tick {game.State.Tick} Space:"));
                CompareAndAdvance();
            }

            CompareAndAdvance();
            CheckSpaceChange(new MapBlueprintSingleton { Blueprint = map });
            using var catalogs = restart.Manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            CheckSpaceChange(catalogs.GetSingleton<UnitCatalogSingleton>());

            // 复制相同的历史和比赛时刻，单独检验原世界里换了比赛实体和重开世界两种情况。
            var copy = manager.Instantiate(match);
            Assert.Throws<InvalidOperationException>(() => TickDigest.CaptureBattle(manager, copy, history));
            manager.DestroyEntity(copy);
            restart.Manager.AddBuffer<AiDoctrineEvent>(restart.Match).AddRange(
                manager.GetBuffer<AiDoctrineEvent>(match, true).AsNativeArray());
            restart.Manager.SetComponentData(restart.Match, game.State);
            Assert.Throws<InvalidOperationException>(() =>
                TickDigest.CaptureBattle(restart.Manager, restart.Match, history));
            Assert.That(TickDigest.Capture(restart.Manager, restart.Match, history).CsvRow(),
                Is.EqualTo(TickDigest.Capture(restart.Manager, restart.Match).CsvRow()));
            CompareAndAdvance(paired: false);
        }

        [Test]
        public void ContinuousBattleRejectsEditsWithoutASystemUpdate()
        {
            using var game = SmallBattle();
            var manager = game.Manager;
            var match = game.Match;
            var history = new TickDigest.BattleHistory();
            var first = new AiDoctrineEvent { Sequence = 1, Wave = 2 };
            var second = new AiDoctrineEvent { Sequence = 2, Wave = 3 };
            var log = manager.AddBuffer<AiDoctrineEvent>(match);
            log.Add(first);
            log.Add(second);
            TickDigest.CaptureBattle(manager, match, history);

            // 直接改缓冲并推进比赛时刻，期间没有系统运行，写入版本也没有增加。
            var state = game.State;
            state.Tick++;
            manager.SetComponentData(match, state);
            void RejectEdit() => Assert.Throws<InvalidOperationException>(
                () => TickDigest.CaptureBattle(manager, match, history));

            log = manager.GetBuffer<AiDoctrineEvent>(match);
            var edited = first;
            edited.Wave++;
            log[0] = edited;
            RejectEdit();
            log[0] = second;
            log[1] = first;
            RejectEdit();
            log[0] = first;
            log.RemoveAt(1);
            RejectEdit();
            log.Add(second);
            log.Add(new AiDoctrineEvent { Tick = state.Tick, Sequence = 4 });
            RejectEdit();
            log[2] = new AiDoctrineEvent { Tick = 0, Sequence = 3 };
            RejectEdit();
            log[2] = new AiDoctrineEvent { Tick = state.Tick, Sequence = 3 };
            TickDigest.CaptureBattle(manager, match, history);
        }
    }
}

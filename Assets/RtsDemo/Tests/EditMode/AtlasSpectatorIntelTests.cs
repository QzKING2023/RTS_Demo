using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasSpectatorIntelTests
    {
        static T[] Trace<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        static void Enable(CombatTestWorld game)
        {
            game.EnableAi(17, 0);
            AtlasTacticalTrace.Attach(game.Manager, game.Match);
        }

        [Test]
        public void FieldedTankSearchesWhileScoutLeavesFactory()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 8, 175, 108, 106, 113, 111),
                CombatTestWorld.Funded(4, 35, 8)
            }, width: 40, height: 16);
            Enable(game);
            game.Place(game.Units[1], 30, 34);
            game.Place(game.Units[3], 30, 34);
            game.Manager.AddComponentData(game.Units[3], new FactoryEgress
            {
                OrderId = 17, ProducerId = 2, Waypoint = new float2(34, 34), Rally = new float2(38, 34)
            });
            game.Place(game.Units[4], 46, 34);
            game.StepAiFull();

            var search = Trace<AtlasTacticalDecision>(game).Single();
            Assert.That(search.Actor, Is.EqualTo(5));
            Assert.That(search.Task, Is.EqualTo(AtlasTacticalTask.Scout));
            Assert.That(search.Written && search.Command.HasGoal, Is.True);
            Assert.That(game.Pose(4).Position.x, Is.GreaterThan(46));
            Assert.That(game.Manager.HasComponent<FactoryEgress>(game.Units[3]), Is.True);
            Assert.That(Trace<AtlasTacticalOption>(game).All(option => option.Actor == 5), Is.True);
        }

        [Test]
        public void LostRadarCannotReplaceOpticalCoreHistoryOrRevealHiddenChanges()
        {
            using var left = RadarFront();
            using var right = RadarFront();
            LoseContact(left, 134);
            LoseContact(right, 158);
            SameDecisions(left, right);

            // 保持位置相同，只改变失联核心的生命值。未观测的战果也不能影响行动。
            right.Place(right.Units.Last(), 134, 34);
            right.Manager.SetComponentData(right.Units.Last(), new Health { Current = 160 });
            Until(left, 61);
            Until(right, 61);
            SameDecisions(left, right);

            // 让敌方核心在起飞的最后一刻回到目视范围，当前作战域由仿真切换到低空。
            var core = left.Units.Last();
            left.Place(core, 82, 34);
            var building = left.Manager.GetComponentData<AtlasBuilding>(core);
            building.FlightPhase = AtlasFlightPhase.TakingOff;
            building.FlightTicksRemaining = 1;
            left.Manager.SetComponentData(core, building);
            Until(left, 76);
            Assert.That(left.Manager.GetComponentData<UnitIdentity>(core).Domain, Is.EqualTo(CombatDomain.Air));
            CheckFocus(left, CombatDomain.Air);
            Assert.That(left.Manager.GetComponentData<LandOrder>(left.Units[1]).FocusVisibleCore, Is.False);
            Assert.That(left.Manager.GetComponentData<WeaponState>(left.Units[2]).TargetId,
                Is.EqualTo(left.Manager.GetComponentData<SimId>(core).Value));
        }

        static void SameDecisions(CombatTestWorld left, CombatTestWorld right)
        {
            CollectionAssert.AreEqual(Trace<AtlasTacticalObservation>(left), Trace<AtlasTacticalObservation>(right));
            CollectionAssert.AreEqual(Trace<AtlasTacticalOption>(left), Trace<AtlasTacticalOption>(right));
            CollectionAssert.AreEqual(Trace<AtlasTacticalDecision>(left), Trace<AtlasTacticalDecision>(right));
            CollectionAssert.AreEqual(Trace<AtlasFactoryOption>(left), Trace<AtlasFactoryOption>(right));
            CollectionAssert.AreEqual(Trace<AtlasFactoryDecision>(left), Trace<AtlasFactoryDecision>(right));
            CollectionAssert.AreEqual(left.Events, right.Events);
            foreach (int index in new[] { 1, 2, 4 })
                Assert.That(left.Manager.GetComponentData<LandOrder>(left.Units[index]),
                    Is.EqualTo(right.Manager.GetComponentData<LandOrder>(right.Units[index])));
        }

        [Test]
        public void AlliedSightLeadsToRealCoreKillsAndOnlyTheLastSeatEndsCombat()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 8, 175, 111, 106),
                CombatTestWorld.Funded(1, 19, 12),
                CombatTestWorld.Funded(4, 18, 8, 175, 175),
                CombatTestWorld.Funded(5, 21, 8)
            }, width: 32, height: 20);
            Enable(game);
            game.Place(game.Units[1], 54, 34);
            game.Place(game.Units[3], 78, 50);
            game.Place(game.Units[4], 74, 34);
            game.Place(game.Units[5], 74, 42);
            game.Place(game.Units[6], 86, 34);
            // 三座已建成的核心各剩一发轻型坦克炮弹的生命值。只有队友一开始能看见它们。
            foreach (var core in game.Units.Skip(4))
                game.Manager.SetComponentData(core, new Health { Current = 40 });
            game.Step(15);
            game.StepAiFull();
            var advance = Trace<AtlasTacticalDecision>(game).Single();
            Assert.That(advance.Task, Is.EqualTo(AtlasTacticalTask.Advance));
            Assert.That(advance.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
            Assert.That(advance.Command.GoalCell, Is.EqualTo(new int2(18, 8)));
            Assert.That(game.Pose(1).Position.x, Is.GreaterThan(54));

            for (int core = 4; core <= 6; core++)
            {
                while (game.State.Tick < 300 && !game.State.Finished &&
                    game.Manager.HasComponent<Health>(game.Units[core])) game.StepAiFull();
                Assert.That(game.Manager.HasComponent<Wreckage>(game.Units[core]), Is.True);
                var seats = Trace<SeatState>(game);
                Assert.That(seats[2].LiveCores, Is.EqualTo(core == 4 ? 1 : 0));
                Assert.That(seats[2].EliminationTick != 0, Is.EqualTo(core > 4));
                Assert.That(seats[3].LiveCores, Is.EqualTo(core == 6 ? 0 : 1));
                Assert.That(game.State.Finished, Is.EqualTo(core == 6));
                Assert.That(game.State.WinningTeam, Is.EqualTo(core == 6 ? 0 : -1));
                TestContext.WriteLine($"第 {game.State.Tick} 刻，敌方两席分别剩余 {seats[2].LiveCores} 和 {seats[3].LiveCores} 座已建成核心。");
            }
            Assert.That(game.Manager.GetComponentData<WeaponState>(game.Units[1]).ShotCount, Is.GreaterThanOrEqualTo(3));
            var events = game.Events;
            game.Ai.Update();
            Assert.That(Trace<AtlasTacticalDecision>(game), Is.Empty);
            CollectionAssert.AreEqual(events, game.Events);
        }

        static void Until(CombatTestWorld game, uint tick)
        {
            while (game.State.Tick < tick && !game.State.Finished) game.StepAiFull();
            Assert.That(game.State.Tick, Is.EqualTo(tick));
        }

        static CombatTestWorld RadarFront()
        {
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 8, 175, 111, 124, 154, 113, 108, 106, 109),
                CombatTestWorld.Funded(4, 38, 8)
            }, width: 44, height: 16);
            Enable(game);
            game.Manager.AddBuffer<AtlasFactoryDecision>(game.Match);
            game.Manager.AddBuffer<AtlasFactoryOption>(game.Match);
            game.Place(game.Units[1], 70, 34);
            game.Place(game.Units[2], 70, 38);
            game.Place(game.Units[3], 42, 34);
            game.Place(game.Units[4], 54, 34);
            return game;
        }

        static void CheckFocus(CombatTestWorld game, CombatDomain domain)
        {
            var decisions = Trace<AtlasTacticalDecision>(game);
            Assert.That(decisions.Select(d => d.Actor).Distinct().Count(), Is.EqualTo(decisions.Length));
            var target = game.Units.Last();
            Assert.That(game.Manager.GetComponentData<UnitIdentity>(target).Domain, Is.EqualTo(domain));
            var echo = game.Manager.GetComponentData<TeamIntel>(target).Team0;
            Assert.That((echo.Mask & IntelMask.Optical) != 0, Is.True);
            Assert.That(echo.Position, Is.EqualTo(new float2(82, 34)));
            foreach (var d in decisions)
            {
                var actor = game.Units.Single(e => game.Manager.GetComponentData<SimId>(e).Value == d.Actor);
                var type = game.Manager.GetComponentData<UnitIdentity>(actor);
                var weapon = game.Catalog.GetByIndex(type.CatalogIndex).Weapon;
                var owner = game.Manager.GetComponentData<UnitSeatTeam>(actor);
                TestContext.WriteLine($"第 {d.Tick} 刻席位 {d.Seat} 实例 {d.Actor}，兵种编号 {type.UnitId}，{type.Faction} {type.Domain} {weapon.Mode} {weapon.TargetDomains}，集火 {d.Command.FocusVisibleCore}");
                Assert.That(d.Tick, Is.EqualTo(game.State.Tick));
                Assert.That(d.Seat, Is.Zero);
                Assert.That(owner.SeatIndex, Is.EqualTo(d.Seat));
                Assert.That(type.Faction, Is.EqualTo(Faction.Atlas));
                Assert.That(d.Command, Is.EqualTo(game.Manager.GetComponentData<LandOrder>(actor)));
                Assert.That(d.Choice.FocusVisibleCore, Is.EqualTo(d.Command.FocusVisibleCore));
                if (!d.Command.FocusVisibleCore) continue;
                var sight = d.Choice.Observation;
                Assert.That(weapon.Mode, Is.Not.EqualTo(WeaponMode.None));
                Assert.That((weapon.TargetDomains & (domain == CombatDomain.Air ?
                    CombatDomainMask.Air : CombatDomainMask.Land)) != 0, Is.True);
                Assert.That(sight.History, Is.False);
                Assert.That(sight.ObservedTick, Is.EqualTo(d.Tick - 1));
                Assert.That(sight.Seat, Is.EqualTo(owner.SeatIndex));
                Assert.That((sight.Mask & IntelMask.Optical) != 0, Is.True);
                Assert.That(sight.UnitId, Is.EqualTo(175));
                Assert.That(sight.Position, Is.EqualTo(echo.Position));
                Assert.That(d.Command.CorePosition, Is.EqualTo(sight.Position));
            }
            CheckUnit(1, domain == CombatDomain.Land);
            CheckUnit(2, domain == CombatDomain.Air);
            CheckUnit(4, false);

            void CheckUnit(int index, bool expected)
            {
                uint id = game.Manager.GetComponentData<SimId>(game.Units[index]).Value;
                Assert.That(decisions.Single(d => d.Actor == id).Command.FocusVisibleCore, Is.EqualTo(expected));
            }
        }

        static void LoseContact(CombatTestWorld game, float hiddenX)
        {
            var enemy = game.Units.Last();
            game.Place(enemy, 82, 34);
            game.Step(15);
            game.StepAiFull();
            CheckFocus(game, CombatDomain.Land);

            game.Place(enemy, 98, 34);
            Until(game, 31);
            var signal = Trace<AtlasTacticalObservation>(game).Single(x => !x.History);
            Assert.That(signal.Mask, Is.EqualTo(IntelMask.Radar));
            Assert.That(signal.Position, Is.EqualTo(new float2(98, 34)));
            Assert.That(signal.UnitId, Is.Zero);
            Assert.That(signal.Health, Is.Zero);
            Assert.That(signal.Elevation, Is.Zero);
            Assert.That(Trace<AtlasTacticalDecision>(game).Any(x => x.Command.FocusVisibleCore), Is.False);

            game.Place(enemy, hiddenX, 34);
            Until(game, 46);
            Assert.That(game.Manager.GetComponentData<TeamIntel>(enemy).Team0.Mask, Is.EqualTo(IntelMask.None));
            // 雷达回波不能更新核心旧址。原目视位置已经重新看清时允许直接搜索。
            var tank = game.Manager.GetComponentData<SimId>(game.Units[1]).Value;
            var search = Trace<AtlasTacticalDecision>(game).Single(x => x.Actor == tank);
            Assert.That(search.Task, Is.EqualTo(AtlasTacticalTask.Scout));
            Assert.That(search.Command.FocusVisibleCore, Is.False);
            // 坦克始终能看清原址，确认空置后不能继续按核心旧址行动。
            Assert.That(math.distance(search.Position, new float2(82, 34)), Is.LessThan(18));
            Assert.That(search.Reason, Is.EqualTo(AtlasTacticalReason.Search));
            Assert.That(search.Choice.Observation.History, Is.False);
            Assert.That(game.Manager.GetComponentData<WeaponState>(game.Units[1]).TargetId, Is.Zero);
            Assert.That(Trace<AtlasFactoryDecision>(game).Single().CandidateCount, Is.GreaterThan(1));
            Assert.That(Trace<AtlasTacticalOption>(game), Is.Not.Empty);
        }
    }
}

using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasMineDefenseTests
    {
        static CombatTestWorld Fjord(ushort[] mobile, ushort raider = 111)
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            var home = new ushort[] { 101, 106, 107, 108 }.Concat(mobile).ToArray();
            var game = new CombatTestWorld(config.BuildMap(), new MatchSetup { Seats = new[]
            {
                CombatTestWorld.Funded(0, 13, 27, home),
                CombatTestWorld.Funded(4, 70, 32, 101, raider)
            }});
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
            AtlasEncounterExport.Attach(game.Manager, game.Match);
            game.Place(game.Units[2], 74, 110);
            for (int i = game.Units.Length - 2; i < game.Units.Length; i++)
                StationEnemy(game, i, game.Pose(i).Position);
            return game;
        }

        static void StationEnemy(CombatTestWorld game, int index, float2 position)
        {
            var unit = game.Units[index];
            game.Place(unit, position.x, position.y);
            game.Manager.SetComponentData(unit, new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(position / game.Map.CellSize),
                HasDestination = true, Destination = position
            });
        }

        static T[] Rows<T>(CombatTestWorld game) where T : unmanaged, IBufferElementData =>
            game.Manager.GetBuffer<T>(game.Match, true).AsNativeArray().ToArray();

        [Test]
        public void GuardInRangeCoversWorkingMineWithoutPullingTheOtherVehicles()
        {
            using var game = Fjord(new ushort[] { 111, 112, 116 });
            game.Manager.AddBuffer<DepositSettlement>(game.Match);
            game.Place(game.Units[4], 78, 102);
            game.Place(game.Units[5], 62, 110);
            game.Place(game.Units[6], 74, 114);
            for (int i = 0; i < 14; i++) game.StepAiFull();
            Assert.That(Rows<DepositSettlement>(game).Single(x => x.SimId == 3).Mass, Is.Positive);
            StationEnemy(game, 8, new float2(82, 110));
            game.StepAiFull();
            game.StepAiFull();
            var threat = Rows<AtlasTacticalObservation>(game).Single();
            Assert.That(threat.Mask.HasFlag(IntelMask.Optical), Is.True);
            var decisions = Rows<AtlasTacticalDecision>(game);
            var options = Rows<AtlasTacticalOption>(game).Where(x => x.Task == AtlasTacticalTask.Defend).ToArray();
            TestContext.WriteLine($"第 {game.State.Tick} 刻，矿区目视 {threat.Position}，" +
                string.Join("，", decisions.Select(x => $"成员 {x.Actor} {x.Task} {x.Goal}")) + "。" +
                string.Join("，", options.Select(x => $"候选 {x.Actor} {x.Reason}")));
            Assert.That(decisions.Select(x => x.Actor), Is.EquivalentTo(new uint[] { 5, 6, 7 }));
            Assert.That(decisions.Count(x => x.Task == AtlasTacticalTask.Defend), Is.EqualTo(1));
            var guard = decisions.Single(x => x.Task == AtlasTacticalTask.Defend);
            Assert.That(guard.Actor, Is.EqualTo(5u));
            Assert.That(guard.Reason, Is.EqualTo(AtlasTacticalReason.MineThreat));
            Assert.That(guard.Choice.HasMine, Is.True);
            Assert.That(guard.Choice.Mine, Is.EqualTo(new int2(18, 27)));
            Assert.That(guard.Choice.Observation, Is.EqualTo(threat));
            Assert.That(guard.Choice.TravelSeconds, Is.Zero);
            Assert.That(options.Single(x => x.Actor == 6 && !x.Eligible).Reason, Is.EqualTo(AtlasTacticalReason.Covered));
            Assert.That(options.Single(x => x.Actor == 7 && !x.Eligible).Reason, Is.EqualTo(AtlasTacticalReason.Incompatible));
        }
    }
}

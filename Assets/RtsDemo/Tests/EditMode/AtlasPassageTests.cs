using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasPassageTests
    {
        const uint Rear = 2, Front = 3;
        const int Scout = 3, Gate = 8;

        static CombatTestWorld Column()
        {
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 3, 8, 101, 111, 111, 113),
                CombatTestWorld.Funded(1, 3, 2, 101, 111, 111, 111, 109),
                CombatTestWorld.Funded(2, 3, 14, 101),
                CombatTestWorld.Funded(3, 7, 14, 101),
                CombatTestWorld.Funded(4, 26, 8, 101),
                CombatTestWorld.Funded(5, 34, 2, 101),
                CombatTestWorld.Funded(6, 34, 8, 101),
                CombatTestWorld.Funded(7, 34, 14, 101)
            }, 38, 18, (x, y) => new MapCell((x, y) is (9, 9) or (10, 10)
                ? ElevationTier.Seabed : ElevationTier.Plains));
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(game.Manager, game.Match);
            // 两辆轻型坦克在集结点等候。侦察车能看见对方的指挥官，双方都还打不到对方。
            game.Place(game.Units[1], 42, 34);
            game.Place(game.Units[2], 42, 30);
            game.Place(game.Units[Scout], 89, 34);
            for (int i = 4; i < game.Units.Length; i++) Hold(game, i, game.Pose(i).Position);
            return game;
        }

        static void Hold(CombatTestWorld game, int index, float2 position)
        {
            game.Place(game.Units[index], position.x, position.y);
            game.Manager.SetComponentData(game.Units[index], new LandOrder
            {
                HasGoal = true, GoalCell = (int2)math.floor(position / game.Map.CellSize)
            });
        }

        static AtlasTacticalDecision Order(CombatTestWorld game, uint actor) =>
            game.Manager.GetBuffer<AtlasTacticalDecision>(game.Match, true).AsNativeArray().ToArray()
                .Single(row => row.Actor == actor);

        static AtlasTacticalDecision Next(CombatTestWorld game)
        {
            game.Step(MatchState.TickRate / 2);
            game.Ai.Update();
            return Order(game, Rear);
        }

        static AtlasTacticalDecision BlockRear(CombatTestWorld game)
        {
            var order = Next(game);
            for (int i = 0; i < 4 && order.Task != AtlasTacticalTask.Advance; i++) order = Next(game);
            Assert.That(order.Task, Is.EqualTo(AtlasTacticalTask.Advance));
            Assert.That(Order(game, Front).Choice.Wave, Is.EqualTo(order.Choice.Wave));
            // 友军在斜前方，挡住直行。旧的逐格避让把侧面也判作被堵，
            // 但沿纵轴看，两车底盘间仍有空隙。其余两辆友军封住退路。
            Hold(game, 5, order.Position + new float2(1.25f, .2f));
            Hold(game, 6, order.Position + new float2(-1.5f, 0));
            Hold(game, 7, order.Position + new float2(0, -1.5f));
            return order;
        }

        static AtlasTacticalDecision WaitForTurn(CombatTestWorld game, AtlasTacticalDecision start)
        {
            var front = Order(game, Front);
            for (int i = 0; i < 10; i++)
            {
                var rear = Next(game);
                var lead = Order(game, Front);
                Assert.That(lead.Task, Is.EqualTo(AtlasTacticalTask.Advance));
                Assert.That(lead.Choice.Wave, Is.EqualTo(start.Choice.Wave));
                Assert.That(lead.Reason, Is.Not.EqualTo(AtlasTacticalReason.DivertTraffic));
                Assert.That(lead.Goal, Is.EqualTo(front.Goal));
                Assert.That(math.distance(rear.Position, start.Position), Is.LessThan(.5f));
                if (rear.Reason != AtlasTacticalReason.DivertTraffic) continue;
                Assert.That(rear.Tick - start.Tick, Is.GreaterThanOrEqualTo(2 * MatchState.TickRate));
                Assert.That(lead.Position.x - start.Position.x, Is.GreaterThan(game.Map.CellSize));
                Assert.That(rear.Task, Is.EqualTo(AtlasTacticalTask.Advance));
                Assert.That(rear.Choice.Wave, Is.EqualTo(start.Choice.Wave));
                Assert.That(rear.Choice.Observation.Position, Is.EqualTo(start.Choice.Observation.Position));
                Assert.That(rear.Written && rear.Command.HasDestination, Is.True);
                Assert.That(rear.Previous.GoalCell, Is.EqualTo((int2)math.floor(start.Position / game.Map.CellSize)));
                Assert.That(rear.Previous.HasDestination, Is.True);
                Assert.That(math.distance(rear.Previous.Destination, start.Position), Is.LessThan(.5f));
                Assert.That(rear.Command.Destination.y, Is.GreaterThan(start.Position.y));
                var offered = game.Manager.GetBuffer<AtlasTacticalOption>(game.Match, true).AsNativeArray().ToArray()
                    .Single(row => row.Seat == rear.Seat && row.Ordinal == rear.Choice.Ordinal);
                Assert.That(offered, Is.EqualTo(rear.Choice));
                return rear;
            }
            Assert.Fail("前锋已经走远，后车仍未利用侧面的空隙。");
            return default;
        }

        [Test]
        public void BlockedRearPassesAlliesAndResumesTheSameAdvance()
        {
            using var game = Column();
            var start = BlockRear(game);
            var rear = WaitForTurn(game, start);
            float side = 0;
            for (int i = 0; i < 12 && rear.Reason == AtlasTacticalReason.DivertTraffic; i++)
            {
                rear = Next(game);
                side = math.max(side, rear.Position.y - start.Position.y);
                Assert.That(rear.Task, Is.EqualTo(AtlasTacticalTask.Advance));
                Assert.That(rear.Choice.Wave, Is.EqualTo(start.Choice.Wave));
            }
            Assert.That(side, Is.GreaterThan(game.Map.CellSize * .5f));
            Assert.That(rear.Position.x, Is.GreaterThan(start.Position.x + 2));
            Assert.That(rear.Goal, Is.EqualTo(start.Goal));
            Assert.That(rear.Reason, Is.EqualTo(start.Reason));
        }

        [Test]
        public void ADeadEndIsRejectedAndANewBlockageCancelsTheTurn()
        {
            using var game = Column();
            var start = BlockRear(game);
            var original = game.Pose(Gate).Position;
            var exit = start.Position + new float2(game.Map.CellSize);
            // 入口是空的，出口被友军发电厂堵住，另外两侧是深水。
            Hold(game, Gate, exit);
            for (int i = 0; i < 10; i++)
            {
                var rear = Next(game);
                Assert.That(rear.Task, Is.EqualTo(AtlasTacticalTask.Advance));
                Assert.That(rear.Reason, Is.Not.EqualTo(AtlasTacticalReason.DivertTraffic));
                Assert.That(math.distance(rear.Position, start.Position), Is.LessThan(.5f));
            }
            Hold(game, Gate, original);
            var turn = WaitForTurn(game, start);
            Hold(game, Gate, exit);
            var resumed = Next(game);
            Assert.That(resumed.Reason, Is.EqualTo(start.Reason));
            Assert.That(resumed.Goal, Is.EqualTo(start.Goal));
            Assert.That(resumed.Choice.Wave, Is.EqualTo(turn.Choice.Wave));
            Assert.That(resumed.Command, Is.Not.EqualTo(turn.Command));
        }

        [Test]
        public void LosingSightRecallsTheRearDuringItsTurn()
        {
            using var game = Column();
            var turn = WaitForTurn(game, BlockRear(game));
            game.Place(game.Units[Scout], 18, 34);
            var recalled = Next(game);
            Assert.That(recalled.Task, Is.EqualTo(AtlasTacticalTask.Regroup));
            Assert.That(recalled.Reason, Is.EqualTo(AtlasTacticalReason.LostContact));
            Assert.That(recalled.Choice.Wave, Is.EqualTo(turn.Choice.Wave));
            Assert.That(recalled.Command, Is.Not.EqualTo(turn.Command));
            Assert.That(Next(game).Task, Is.Not.EqualTo(AtlasTacticalTask.Advance));
        }
    }
}

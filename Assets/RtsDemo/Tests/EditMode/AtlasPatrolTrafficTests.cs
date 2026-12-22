using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasPatrolTrafficTests
    {
        [Test]
        public void ScoutCanLeaveTheBackOfAFactoryWithoutSlidingIntoTheEnclosedCore([Values] bool mirrored)
        {
            var config = AtlasOpeningFixture.Config(1, 42, AtlasOpeningVersion.Encounters);
            int x = mirrored ? 13 : 70, y = mirrored ? 27 : 32;
            int side = mirrored ? -1 : 1;
            using var game = new CombatTestWorld(config.BuildMap(), new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, x, y, 175, 108, 109, 109, 109, 109, 113, 111),
                    CombatTestWorld.Funded(4, 83 - x, 59 - y, 175)
                }
            });
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = config.AtlasOpening });
            AtlasTacticalTrace.Attach(game.Manager, game.Match);
            var home = game.Pose(0).Position;
            float cell = game.Map.CellSize;
            game.Place(game.Units[1], home.x + side * cell, home.y);
            game.Place(game.Units[2], home.x - side * cell, home.y);
            game.Place(game.Units[3], home.x, home.y + cell);
            game.Place(game.Units[4], home.x, home.y - cell);
            game.Place(game.Units[5], home.x - side * cell, home.y - side * cell);
            game.Place(game.Units[6], home.x + 2 * side * cell, home.y);
            game.Place(game.Units[7], home.x + side * (cell + 1.20005f), home.y - side * .001f);
            // 用一帧匿名信号复现出厂后先复查旧位置的情况。随后只有仿真产生的情报。
            game.Manager.SetComponentData(game.Units[8], new TeamIntel
            {
                Team0 = new IntelEcho { Mask = IntelMask.Radar,
                    Position = mirrored ? new float2(198, 134) : new float2(138, 106) }
            });
            float farthest = 0;
            uint trapped = 0;
            int blocked = 0;
            int turns = 0;
            for (int i = 0; i < 450; i++)
            {
                game.StepAiFull();
                var position = game.Pose(6).Position;
                farthest = math.max(farthest, math.distance(home, position));
                if (trapped == 0 && math.distance(home, position) < cell) trapped = game.State.Tick;
                if (math.all((int2)math.floor(position / cell) == new int2(x + side, y))) blocked++;
                foreach (var d in game.Manager.GetBuffer<AtlasTacticalDecision>(game.Match, true))
                {
                    if (d.Actor != 7) continue;
                    if (d.Written && math.any(d.Command.GoalCell != d.Goal)) turns++;
                    if (d.Tick <= 91)
                        TestContext.WriteLine($"第 {d.Tick} 刻，位于 {position}，计划 {d.Goal}，命令 {d.Command.GoalCell}。");
                }
            }
            TestContext.WriteLine($"从母厂后方出发，最远距基地 {farthest / cell:F2} 格，" +
                $"进入建筑包围圈的时刻 {trapped}，在母厂所在格停留 {blocked} 刻，途中另选拐点 {turns} 次。");
            Assert.That(farthest, Is.GreaterThan(6 * cell));
            Assert.That(trapped, Is.Zero);
        }

        [Test]
        public void ASingleFilePatrolKeepsExploringWithAFriendlyTankAhead([Values(false, true)] bool mirrored)
        {
            var config = MatchLaunchConfig.CreateDefault(3, MapPreset.HighCliffs, 42);
            var blueprint = config.BuildMap();
            var cells = blueprint.Cells.ToArray();
            // 正式规则下地面侦察车与轻坦受 NeedsDryLand 约束，将原 1 格宽浅滩岸线抬为等宽孤立干地台沿。
            for (int z = 5; z <= 28; z++)
            {
                cells[z * blueprint.Size.x + 5] = new MapCell(ElevationTier.Plateau);
                cells[z * blueprint.Size.x + 40] = new MapCell(ElevationTier.Plateau);
            }
            blueprint = new MapBlueprint(blueprint.Size, blueprint.CellSize, blueprint.Elevations, blueprint.Symmetry,
                cells, blueprint.MassDeposits.ToArray(), blueprint.PossibleStarts.ToArray());
            int startX = mirrored ? 25 : 20;
            using var game = new CombatTestWorld(blueprint, new MatchSetup
            {
                Seats = new[]
                {
                    CombatTestWorld.Funded(0, startX, 30, 175, 111, 113),
                    CombatTestWorld.Funded(4, startX, 3, 175)
                }
            });
            game.EnableAi(42, 0);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(game.Manager, game.Match);

            // A one-cell-wide shore, with the reserve between the scout and the
            // unobserved end of the shore. No test orders are given to either.
            float shoreX = (mirrored ? 40.5f : 5.5f) * game.Map.CellSize;
            game.Place(game.Units[1], shoreX, 100.8f);
            game.Place(game.Units[2], shoreX, 102);
            var origin = game.Pose(2).Position;
            float farthest = 0, early = 0;
            int decisions = 0;
            for (int i = 0; i < 600; i++)
            {
                game.StepAiFull();
                foreach (var row in game.Manager.GetBuffer<AtlasTacticalDecision>(game.Match, true))
                {
                    Assert.That(row.Task, Is.Not.EqualTo(AtlasTacticalTask.Advance));
                    if (row.Actor == 3 && row.Task == AtlasTacticalTask.Scout) decisions++;
                    if (row.Tick % 60 == 1)
                        TestContext.WriteLine($"第 {row.Tick} 刻，成员 {row.Actor} 在 {row.Position}，" +
                            $"{row.Task} {row.Reason}，计划 {row.Goal}，命令 {row.Command.GoalCell}。");
                }
                farthest = math.max(farthest, origin.y - game.Pose(2).Position.y);
                if (game.State.Tick == 240) early = farthest;
            }
            TestContext.WriteLine($"向前探查的最远距离在第 240 刻为 {early / game.Map.CellSize:F2} 格，" +
                $"第 600 刻为 {farthest / game.Map.CellSize:F2} 格。");
            Assert.That(decisions, Is.Positive);
            Assert.That(early, Is.GreaterThan(3 * game.Map.CellSize));
            Assert.That(farthest, Is.GreaterThan(12 * game.Map.CellSize));
        }
    }
}

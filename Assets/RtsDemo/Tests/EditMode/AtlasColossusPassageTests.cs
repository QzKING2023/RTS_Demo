using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasColossusPassageTests
    {
        // 在正常决策时刻读取本席情报。只问母厂能否交付到有路可走的地点，不下生产订单。
        sealed class Observer : IFactionDoctrine
        {
            public Faction Faction => Faction.Atlas;
            public AtlasColossusPassage? Passage;
            public float2 Exit;
            public float Seconds;
            public StrategicInfluenceMap Influence;
            public uint Tick;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                Tick = context.Tick;
                Influence = context.Observation.Influence;
                var factory = context.Allies.Single(u => u.Definition.Identity.IsUniversalFactory);
                var core = context.Observation.Contacts.Single(t => t.Core);
                Assert.That(core.Echo.Position, Is.EqualTo(new float2(62, 294)));
                Assert.That(core.Echo.Mask.HasFlag(IntelMask.Optical), Is.True);
                var sight = new AtlasTacticalObservation
                {
                    Seat = context.Seat.SeatIndex, Tick = context.Tick, ObservedTick = context.Tick - 1,
                    UnitId = 175, Position = core.Echo.Position, Velocity = core.Echo.Velocity,
                    Mask = core.Echo.Mask, Health = core.Health, Elevation = core.Elevation
                };
                Passage = AtlasColossusRoute.CheckExit(context, factory, sight, out Exit, out Seconds);
            }

            public AtlasColossusPassage? Next(CombatTestWorld game)
            {
                Passage = null;
                game.Step(15);
                game.Ai.Update();
                return Passage;
            }
        }

        static CombatTestWorld Canal(Observer observer, float2 factory, ushort extra, int count)
        {
            var roster = new ushort[] { 175, 108, 113 }.Concat(Enumerable.Repeat(extra, count)).ToArray();
            var game = new CombatTestWorld(CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3).BuildBlueprint(),
                new MatchSetup { Seats = new[]
                {
                    CombatTestWorld.Funded(0, 15, 73, 175),
                    CombatTestWorld.Funded(1, 28, 42, 175),
                    CombatTestWorld.Funded(2, 15, 16, 175),
                    CombatTestWorld.Funded(4, 108, 16, 175),
                    CombatTestWorld.Funded(5, 95, 47, 175),
                    CombatTestWorld.Funded(6, 108, 73, roster)
                } });
            game.EnableAi(73, 6);
            game.Manager.AddComponentData(game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            game.Ai.Registry.Register(observer);
            game.Manager.SetComponentData(game.Units[0], new LandOrder { HasGoal = true, GoalCell = new int2(15, 73) });
            game.Manager.SetComponentData(game.Units[6], new UniversalFactoryState { BaseTier = TechTier.T3 });
            game.Place(game.Units[6], factory.x, factory.y);
            game.Place(game.Units[7], 78, 298);
            return game;
        }

        [Test]
        public void OpeningOneEnclosedExitDoesNotMakeTheCoreReachable()
        {
            var observer = new Observer();
            using var game = Canal(observer, new float2(102, 294), 109, 28);
            // 发电厂占满母厂工作范围。先腾出一处四面封闭的内圈空位，再开放西侧出口。
            int inner = 0, west = 0, index = 8;
            for (int y = -3; y <= 3; y++)
            for (int x = -3; x <= 3; x++)
            {
                if ((x * x + y * y) is 0 or > 9) continue;
                if (x == -1 && y == 0) inner = index;
                if (x == -3 && y == 0) west = index;
                game.Place(game.Units[index++], 102 + x * 4, 294 + y * 4);
            }
            Assert.That(observer.Next(game), Is.EqualTo(AtlasColossusPassage.NoExit));
            game.Place(game.Units[inner], 118, 310);
            Assert.That(observer.Next(game), Is.EqualTo(AtlasColossusPassage.NoRoute));
            game.Place(game.Units[west], 122, 310);
            Assert.That(observer.Next(game), Is.EqualTo(AtlasColossusPassage.Open));
            Assert.That(observer.Exit, Is.EqualTo(new float2(90, 294)));
            // 从西侧出口再走两格就能瞄准，走一格仍超出射程。
            Assert.That(observer.Seconds, Is.EqualTo(4f));
        }

        [Test]
        public void NarrowCanalRampDoesNotAdmitTheColossus()
        {
            var observer = new Observer();
            using var game = Canal(observer, new float2(18, 342), 113, 4);
            // 西北高台唯一的坡道，两侧和坡面都已探明。普通陆军能沿格心通过。
            game.Place(game.Units[8], 34, 342);
            game.Place(game.Units[9], 38, 342);
            game.Place(game.Units[10], 50, 342);
            game.Place(game.Units[11], 54, 314);
            Assert.That(game.Catalog.TryGetById(122, out var heavy), Is.True);
            Assert.That(MapQuery.CanTraverse(ref game.Map, new int2(8, 85), new int2(9, 85)), Is.True);
            Assert.That(UnitPlacement.Sweep(ref game.Map, heavy, new float2(34, 342), new float2(38, 342)).Allowed,
                Is.False);
            Assert.That(observer.Next(game), Is.EqualTo(AtlasColossusPassage.NoRoute));
            for (int x = 5; x <= 12; x++)
                Assert.That(observer.Influence.Visible(new int2(x, 85), observer.Tick), Is.True);
            for (int y = 78; y < 85; y++)
                Assert.That(observer.Influence.Visible(new int2(12, y), observer.Tick), Is.True);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasTravelEquivalenceTests
    {
        delegate bool Search(DoctrineContext context, FriendlyUnit actor, Func<int2, int2, bool> accept,
            out int2 goal, Func<int2, float> penalty, Func<int2, int2, bool> open);

        [Test]
        public void PreservesRoutes()
        {
            const int width = 16, height = 8;
            const int start = 4 * width + 6, east = start + 1, west = start - 1,
                north = start + width, south = start - width, nw = north - 1, ne = north + 1;
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 175, 111), CombatTestWorld.Funded(4, 14, 6)
            }, width, height);
            var manager = game.Manager;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            var c = new DoctrineContext
            {
                Map = maps.GetSingleton<MapBlueprintSingleton>().Blueprint,
                Profiles = manager.GetBuffer<TraversalProfile>(game.Match, true),
                Terrain = manager.GetBuffer<TraversalCell>(game.Match)
            };
            var actor = new FriendlyUnit
            {
                Definition = game.Catalog.GetByIndex(manager.GetComponentData<UnitIdentity>(game.Units[1]).CatalogIndex),
                Pose = game.Pose(1)
            };
            actor.Pose.Position = c.Center(new int2(start % width, start / width));
            int profile = c.Profiles[actor.Definition.Identity.CatalogIndex].ForPose(actor.Pose);
            var graph = new TraversalCell[width * height];
            // 向东直走耗时 192，经北、东北绕行只需 112。西北格从西、北抵达都需 128。
            graph[start].AllowTimed(0, 3);
            for (int d = 1; d < 4; d++) graph[start].AllowTimed(d, 1);
            graph[south].AllowTimed(1, 1);
            graph[west].AllowTimed(1, 1);
            graph[north].AllowTimed(0, .5f);
            graph[north].AllowTimed(2, 1);
            graph[nw].AllowTimed(3, 1);
            graph[ne].AllowTimed(3, .25f);
            graph[east].AllowTimed(2, 1);
            for (int i = 0; i < graph.Length; i++) c.Terrain[profile + i] = graph[i];

            // 直接查看提前返回时的距离和父链，避免为测试扩大运行时代码的接口。
            var routes = new TerrainRoutes(c.Map);
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var travel = (Search)typeof(TerrainRoutes).GetMethod("Travel", flags).CreateDelegate(typeof(Search), routes);
            int[] Table(string name) => (int[])typeof(TerrainRoutes).GetField(name, flags).GetValue(routes);
            int Index(int2 p) => p.y * width + p.x;
            var events = new List<(char, int, int)>();
            int blocked = -1, target = nw;
            bool Open(int2 a, int2 b)
            {
                events.Add(('o', Index(a), Index(b)));
                return Index(b) != blocked;
            }
            bool Accept(int2 cell, int2 previous)
            {
                events.Add(('a', Index(cell), Index(previous)));
                return Index(cell) == target;
            }
            float Penalty(int2 cell)
            {
                events.Add(('p', Index(cell), 0));
                return .5f;
            }

            // 同价按行优先出堆。北侧也能到西北格，但同价不再调用 Open，也不换父格。
            var prefix = new (char, int, int)[]
            {
                ('a', start, start), ('o', start, east), ('o', start, north), ('o', start, west),
                ('o', start, south), ('a', south, start), ('a', west, start), ('o', west, nw)
            };
            Assert.IsTrue(travel(c, actor, Accept, out var goal, null, Open));
            Assert.AreEqual(nw, Index(goal));
            var expected = new List<(char, int, int)>(prefix)
            {
                ('a', north, start), ('o', north, ne), ('a', ne, north), ('o', ne, east),
                ('a', east, ne), ('a', nw, west)
            };
            CollectionAssert.AreEqual(expected, events);
            Assert.AreEqual(112, Table("distances")[east]);
            Assert.AreEqual(ne, Table("parent")[east]);

            // 换通行约束后，东北格不可达，向东仍可直走。
            events.Clear();
            blocked = target = ne;
            Assert.IsFalse(travel(c, actor, Accept, out goal, null, Open));
            Assert.AreEqual(start, Index(goal));
            expected = new List<(char, int, int)>(prefix)
            {
                ('a', north, start), ('o', north, ne), ('a', nw, west), ('a', east, start)
            };
            CollectionAssert.AreEqual(expected, events);
            Assert.AreEqual(-1, Table("distances")[ne]);
            Assert.AreEqual(192, Table("distances")[east]);
            Assert.AreEqual(start, Table("parent")[east]);

            // 北格加罚后得分恰为 96，东北格已入堆但不应再触发回调或更新东格。
            events.Clear();
            blocked = -1;
            target = north;
            Assert.IsTrue(travel(c, actor, Accept, out goal, Penalty, Open));
            Assert.AreEqual(north, Index(goal));
            expected = new List<(char, int, int)>(prefix)
            {
                ('a', north, start), ('p', north, 0), ('o', north, ne)
            };
            CollectionAssert.AreEqual(expected, events);
            Assert.AreEqual(96, Table("distances")[ne]);
            Assert.AreEqual(192, Table("distances")[east]);
            Assert.AreEqual(west, Table("parent")[nw]);

            // 没有动态约束和罚分时，在北格立即返回，不能沿用上次已发现的东北格。
            events.Clear();
            Assert.IsTrue(travel(c, actor, Accept, out goal, null, null));
            Assert.AreEqual(north, Index(goal));
            CollectionAssert.AreEqual(new[]
            {
                ('a', start, start), ('a', south, start), ('a', west, start), ('a', north, start)
            }, events);
            Assert.AreEqual(-1, Table("distances")[ne]);
            Assert.AreEqual(128, Table("distances")[nw]);

            // 南格出堆前依次为南、东北、西、西北、正北第二格、正东第二格、东南。
            // 右子西格耗时 64，先靠耗时、再靠同价时较小的索引胜过左子东北格。
            const int nn = north + width, ee = east + 1, se = south + 1, sw = south - 1;
            foreach (int neCost in new[] { 96, 64 })
            {
                Array.Clear(graph, 0, graph.Length);
                graph[start].AllowTimed(0, .5f);
                graph[start].AllowTimed(1, .25f);
                graph[start].AllowTimed(2, 1);
                graph[start].AllowTimed(3, 1);
                graph[north].AllowTimed(0, (neCost - 16) / 64f);
                graph[north].AllowTimed(1, 1.5f);
                graph[north].AllowTimed(2, 1.75f);
                graph[east].AllowTimed(0, 1.75f);
                graph[east].AllowTimed(3, 2);
                graph[south].AllowTimed(0, .25f);
                graph[south].AllowTimed(2, 1); // 西南格静态禁入，不能调用 Open。
                graph[west].AllowTimed(0, 1);
                graph[ne].AllowTimed(2, 1);
                graph[nn].AllowTimed(3, 1);
                graph[nw].AllowTimed(0, 1);
                graph[ee].AllowTimed(2, 1);
                graph[se].AllowTimed(1, 1);
                for (int i = 0; i < graph.Length; i++) c.Terrain[profile + i] = graph[i];

                // 东南格从堆尾补到根部，下沉两层到槽位 5，随即经南格将耗时从 160 降到 80。
                events.Clear();
                target = sw;
                Assert.IsFalse(travel(c, actor, Accept, out goal, null, Open));
                expected = new List<(char, int, int)>
                {
                    ('a', start, start), ('o', start, east), ('o', start, north), ('o', start, west),
                    ('o', start, south), ('a', north, start), ('o', north, ne), ('o', north, nn),
                    ('o', north, nw), ('a', east, start), ('o', east, ee), ('o', east, se),
                    ('a', south, start), ('o', south, se), ('a', west, start)
                };
                if (neCost == 64) expected.Add(('a', ne, north));
                expected.Add(('a', se, south));
                if (neCost == 96) expected.Add(('a', ne, north));
                expected.Add(('a', nn, north));
                expected.Add(('a', nw, north));
                expected.Add(('a', ee, east));
                CollectionAssert.AreEqual(expected, events);
                Assert.AreEqual(-1, Table("distances")[sw]);
                Assert.AreEqual(80, Table("distances")[se]);
                Assert.AreEqual(south, Table("parent")[se]);
            }
        }
    }
}

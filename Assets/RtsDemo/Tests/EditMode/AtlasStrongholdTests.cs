using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasStrongholdTests
    {
        const int LocalScout = 14, Scout = 16, Ally = 17, Fallen = 18, Core = 19, Factory = 20, Raider = 22;

        static CombatTestWorld Battle(bool channel = false, bool patrol = false)
        {
            // 只有第一席接受普通 AI 调度，前方的侦察车属于队友。
            var force = new ushort[] { 101 }.Concat(Enumerable.Repeat((ushort)111, 14)).ToArray();
            if (patrol) force[LocalScout] = 113;
            var g = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 20, force),
                CombatTestWorld.Funded(1, 4, 5, 101, 113),
                CombatTestWorld.Funded(2, 4, 35, 101),
                CombatTestWorld.Funded(4, 58, 5, 101),
                CombatTestWorld.Funded(5, 30, 20, 101, 108),
                CombatTestWorld.Funded(6, 58, 35, 101, 111)
            }, 64, 40, (x, _) => new MapCell(channel && x == 36 ? ElevationTier.Seabed : ElevationTier.Plains));
            g.EnableAi(42, 0);
            g.Manager.AddComponentData(g.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
            AtlasTacticalTrace.Attach(g.Manager, g.Match);
            for (int i = 1; i <= 8; i++) Station(g, i, 20, 6 + 3 * i);
            for (int i = 9; i <= 14; i++) Station(g, i, 5, 15 + 2 * (i - 9));
            // 其余席位只提供目标和真实队伍视野，便于把生命损失归到本席的坦克。
            for (int i = 15; i < g.Units.Length; i++)
            {
                var cell = (int2)math.floor(g.Pose(i).Position / g.Map.CellSize);
                Station(g, i, cell.x, cell.y);
                g.Manager.SetComponentData(g.Units[i], new WeaponState { NextFireTick = uint.MaxValue });
            }
            Station(g, Scout, 33, 20);
            Station(g, Factory, 58, 20);
            return g;
        }

        static void Station(CombatTestWorld g, int index, int x, int y)
        {
            var position = new float2(x + .5f, y + .5f) * g.Map.CellSize;
            g.Place(g.Units[index], position.x, position.y);
            g.Manager.SetComponentData(g.Units[index], new LandOrder
            {
                HasGoal = true, GoalCell = new int2(x, y), HasDestination = true, Destination = position
            });
        }

        static T[] Rows<T>(CombatTestWorld g) where T : unmanaged, IBufferElementData =>
            g.Manager.GetBuffer<T>(g.Match, true).AsNativeArray().ToArray();

        static AtlasTacticalDecision[] Decide(CombatTestWorld g)
        {
            g.Step(15);
            g.Ai.Update();
            return Rows<AtlasTacticalDecision>(g);
        }

        static bool Pursuing(AtlasTacticalDecision row) => row.Reason == AtlasTacticalReason.PursueStronghold;

        [Test]
        public void SurvivorsAdvanceAndReplacementsJoinWithoutDrainingHome()
        {
            using var g = Battle();
            Assert.That(Decide(g).Any(Pursuing), Is.False);
            // 先头成员已经在射程内，其余人还要走六秒以上。先头成员阵亡后，后队仍在靠近。
            Station(g, 1, 27, 19);
            g.Manager.SetComponentData(g.Units[1], new WeaponState { NextFireTick = uint.MaxValue });
            for (int i = 2; i <= 8; i++) Station(g, i, 17, 6 + 3 * i);
            g.Kill(Fallen);
            var orders = Decide(g);
            var first = orders.Where(Pursuing).ToArray();
            var core = g.Pose(Core).Position;
            Assert.That(first, Has.Length.EqualTo(8));
            Assert.That(first.Count(row => row.Command.FocusVisibleCore), Is.EqualTo(1));
            var options = Rows<AtlasTacticalOption>(g).Where(o => o.Eligible &&
                o.Reason == AtlasTacticalReason.PursueStronghold).ToArray();
            Assert.That(options.Select(o => o.Actor).Distinct().Count(), Is.GreaterThan(first.Length));
            foreach (var row in first)
            {
                Assert.That(row.Choice.Observation.Position, Is.EqualTo(core));
                Assert.That(row.Choice.Observation.Mask.HasFlag(IntelMask.Optical), Is.True);
                Assert.That(options, Does.Contain(row.Choice));
                Assert.That(row.Written && row.Command.HasGoal, Is.True);
                Assert.That(row.Command, Is.EqualTo(g.Manager.GetComponentData<LandOrder>(g.Find(row.Actor))));
            }

            // 前方损失一人，另有两辆车赶到更近的位置。只有一个空位，不能挤掉在途成员。
            g.Kill(1);
            Station(g, 9, 19, 18);
            Station(g, 10, 19, 22);
            orders = Decide(g);
            var next = orders.Where(Pursuing).ToArray();
            Assert.That(orders.Select(row => row.Actor), Is.Unique);
            Assert.That(next, Has.Length.EqualTo(8));
            var veterans = next.Where(row => first.Any(old => old.Actor == row.Actor)).ToArray();
            Assert.That(veterans, Has.Length.EqualTo(7));
            Assert.That(veterans.Count(row => math.distance(row.Position, core) <
                math.distance(first.Single(old => old.Actor == row.Actor).Position, core)), Is.AtLeast(2));
            Assert.That(orders.Count(row => row.Task == AtlasTacticalTask.Hold), Is.AtLeast(4));

            float hp = g.Manager.GetComponentData<Health>(g.Units[Core]).Current;
            for (int turn = 0; turn < 23 && g.Manager.GetComponentData<Health>(g.Units[Core]).Current >= hp; turn++)
            {
                orders = Decide(g);
                Assert.That(orders.Count(Pursuing), Is.EqualTo(8), $"后队第 {g.State.Tick} 刻中断推进");
            }
            Assert.That(g.Manager.GetComponentData<Health>(g.Units[Core]).Current, Is.LessThan(hp));
            Assert.That(orders.Any(row => Pursuing(row) && row.Command.FocusVisibleCore &&
                row.Command.CorePosition.Equals(core) && row.Command.Destination.Equals(row.Position)), Is.True);

            // 敌车在下一轮决策前刚进入视野，避免守军已把它击毁。
            g.Step(14);
            Station(g, Raider, 6, 20);
            g.Step();
            g.Ai.Update();
            orders = Rows<AtlasTacticalDecision>(g);
            Assert.That(orders.Any(row => row.Task == AtlasTacticalTask.Defend &&
                row.Reason == AtlasTacticalReason.HomeThreat), Is.True);
            Assert.That(orders.Any(row => Pursuing(row) || row.Command.FocusVisibleCore), Is.False);
            Assert.That(orders.Any(row => row.Task == AtlasTacticalTask.Regroup &&
                row.Reason == AtlasTacticalReason.HomeThreat && row.Command.GoalCell.x < 10), Is.True);
        }

        [Test]
        public void RadarAndLostSightReleaseGunnersWithoutLeakingHiddenPositions()
        {
            using var original = Battle();
            using var shifted = Battle();
            foreach (var g in new[] { original, shifted })
            {
                // 射手看不清核心，靠另一席的侦察车保持目视。侦察车退开后只剩雷达回波。
                Station(g, 1, 27, 19);
                Station(g, 2, 27, 21);
                g.Kill(Fallen);
                Assert.That(Decide(g).Count(row => Pursuing(row) && row.Command.FocusVisibleCore), Is.EqualTo(2));
                Station(g, Scout, 36, 20);
                var radar = Decide(g);
                Assert.That(Rows<AtlasTacticalObservation>(g).Any(o => !o.History && o.Mask == IntelMask.Radar &&
                    o.UnitId == 0 && o.Position.Equals(g.Pose(Core).Position)), Is.True);
                Assert.That(radar.Any(row => Pursuing(row) || row.Command.FocusVisibleCore), Is.False);
            }

            // 两处新位置都在所有传感器之外，旧情报、候选和实际命令应该完全一致。
            Station(original, Core, 48, 20);
            Station(shifted, Core, 52, 20);
            var a = Decide(original);
            var b = Decide(shifted);
            Assert.That(Rows<AtlasTacticalObservation>(original).Any(o => !o.History), Is.False);
            Assert.That(Rows<AtlasTacticalObservation>(shifted).Any(o => !o.History), Is.False);
            Assert.That(a.Any(row => Pursuing(row) || row.Command.FocusVisibleCore), Is.False);
            CollectionAssert.AreEqual(Rows<AtlasTacticalOption>(original), Rows<AtlasTacticalOption>(shifted));
            CollectionAssert.AreEqual(a, b);
        }

        [Test]
        public void AnInaccessibleCoreDoesNotBlockTheVisibleFactory()
        {
            using var g = Battle(channel: true);
            Station(g, Core, 42, 20);
            Station(g, Scout, 44, 20);
            g.Kill(Fallen);
            Assert.That(Decide(g).Any(Pursuing), Is.False);
            Assert.That(Rows<AtlasTacticalObservation>(g).Any(o => o.Position.Equals(g.Pose(Core).Position) &&
                o.Mask.HasFlag(IntelMask.Optical)), Is.True);

            // 核心仍然隔水可见，第三席在近岸看到了另一座可达的通用母厂（108）。
            Station(g, Factory, 30, 20);
            Station(g, Ally, 32, 20);
            var orders = Decide(g).Where(Pursuing).ToArray();
            Assert.That(orders.Length, Is.AtLeast(2));
            var factory = g.Pose(Factory).Position;
            Assert.That(orders.All(row => row.Choice.Observation.Position.Equals(factory) &&
                row.Choice.Observation.UnitId == 108 && !row.Command.FocusVisibleCore &&
                row.Command.HasGoal && row.Command.GoalCell.x < 36), Is.True);
            g.Step(15);
            Assert.That(orders.Count(row => math.distance(factory,
                g.Manager.GetComponentData<UnitPose>(g.Find(row.Actor)).Position) <
                math.distance(factory, row.Position)), Is.AtLeast(2));
        }

        [Test]
        public void ReplacingAUnitDoesNotRestartAStalledAttack()
        {
            using var g = Battle(patrol: true);
            // 本席原先有巡逻队，侦察车损失后由队友维持目视。
            Assert.That(Decide(g).Any(row => row.Task == AtlasTacticalTask.Scout), Is.True);
            g.Kill(LocalScout);
            // 八名射手和一名替补都在射程内。推迟装填，保证无人赶路且目标没有掉血。
            for (int i = 1; i <= 9; i++) Station(g, i, i <= 5 ? 27 : 28, 18 + (i - 1) % 5);
            for (int i = 1; i <= 13; i++)
                g.Manager.SetComponentData(g.Units[i], new WeaponState { NextFireTick = uint.MaxValue });
            g.Kill(Fallen);
            var original = Decide(g).Where(Pursuing).Select(row => row.Actor).ToArray();
            Assert.That(original, Has.Length.EqualTo(8));
            for (int turn = 1; turn < 12; turn++)
            {
                if (turn == 9) g.Manager.SetComponentData(g.Find(original[0]), new Health());
                var orders = Decide(g);
                Assert.That(orders.Count(row => Pursuing(row) && row.Command.FocusVisibleCore), Is.EqualTo(8));
                if (turn == 9)
                    Assert.That(orders.Count(row => Pursuing(row) && !original.Contains(row.Actor)), Is.EqualTo(1));
            }
            // 即使刚补过一人，六秒后仍应暂停，不能下一轮立即重发相同命令。
            Assert.That(Decide(g).Any(row => Pursuing(row) || row.Command.FocusVisibleCore), Is.False);
            Assert.That(Rows<AtlasTacticalObservation>(g).Any(o => o.Position.Equals(g.Pose(Core).Position) &&
                o.Mask.HasFlag(IntelMask.Optical)), Is.True);
            Assert.That(Decide(g).Any(row => Pursuing(row) || row.Command.FocusVisibleCore), Is.False);
        }
    }
}

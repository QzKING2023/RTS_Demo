using System;
using System.Collections.Generic;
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
    public class AtlasBreakthroughTests
    {
        // 交火运河原图的局部防线。甲队核心西侧的护盾能覆盖从西方落下的炮弹，
        // 东侧留有射界。对照只把两辆机动火炮从西侧换到东侧。
        sealed class Canal : IDisposable
        {
            static readonly int2[] Mines =
            {
                new(111, 78), new(111, 68), new(102, 73), new(92, 70), new(88, 84),
                new(110, 52), new(99, 51), new(99, 43), new(89, 47), new(80, 73)
            };

            public readonly CombatTestWorld Game;
            public readonly AtlasSettlementObserver Settlement = new();
            public AtlasSeatTimeline Seat => Settlement.Seats[6];
            public readonly Entity Factory, Home, Scout;
            public readonly uint FactoryId, RearFactoryId;
            public readonly HashSet<uint> Guns = new();
            public readonly List<ProjectileEvidence> Fire = new();
            public readonly List<AtlasTacticalDecision> Tasks = new();
            public readonly Dictionary<uint, float2> HomeAtDecision = new();
            public uint Tick => Game.State.Tick;
            public Entity Core => Game.Units[0];
            public float Health => Game.Manager.HasComponent<Health>(Core) ?
                Game.Manager.GetComponentData<Health>(Core).Current : 0;
            public uint Id(Entity entity) => Game.Manager.GetComponentData<SimId>(entity).Value;

            public Canal(bool openSide = false, bool distantFactory = false)
            {
                var defence = new ushort[] { 101 }.Concat(Enumerable.Repeat((ushort)110, 8))
                    .Concat(Enumerable.Repeat((ushort)109, 8)).ToArray();
                var force = new ushort[] { 101, 113, 115, 115, 108, 108, 111, 111, 111, 111, 106 }
                    .Concat(Enumerable.Repeat((ushort)107, Mines.Length))
                    .Concat(Enumerable.Repeat((ushort)109, 16)).ToArray();
                var attacker = CombatTestWorld.Funded(6, 108, 73, force);
                // 模拟成熟基地的库存。沿用普通席位的基础仓容，额外仓容由场上矿电设施提供。
                attacker.StartingMass = 1210;
                attacker.StartingEnergy = 2640;
                var map = CompetitiveMaps.Get(CompetitiveMapId.CrossfireCanal3v3);
                Game = new CombatTestWorld(map.BuildBlueprint(), new MatchSetup { Seats = new[]
                {
                    CombatTestWorld.Funded(0, 15, 73, defence),
                    CombatTestWorld.Funded(1, 28, 42, 101),
                    CombatTestWorld.Funded(2, 15, 16, 101),
                    CombatTestWorld.Funded(4, 108, 16, 101),
                    CombatTestWorld.Funded(5, 95, 47, 101),
                    attacker
                } });
                Game.EnableAi(73, 6);
                Game.Manager.AddComponentData(Game.Match, new AtlasOpeningPolicy { Version = AtlasOpeningVersion.Encounters });
                // 只有其余五席的指挥官驻守原位，照常索敌开火。乙队 S7 从未收到脚本指令。
                int first = Game.Units.Length - force.Length;
                for (int i = 0; i < first; i++)
                    if (Game.Manager.GetComponentData<UnitIdentity>(Game.Units[i]).IsCommandCore)
                        Station(Game.Units[i], Game.Pose(i).Position);
                for (int i = 0; i < 8; i++)
                {
                    float angle = (i - 3.5f) * .20f;
                    var point = Game.Pose(0).Position + 7.52f * new float2(-math.cos(angle), math.sin(angle));
                    Game.Place(Game.Units[1 + i], point.x, point.y);
                    Game.Place(Game.Units[9 + i], 38 + i * 4, 330);
                }
                Entity Place(int offset, float x, float y)
                {
                    var unit = Game.Units[first + offset];
                    Game.Place(unit, x, y);
                    return unit;
                }
                Home = Game.Units[first];
                Scout = Place(1, 78, 298);
                Guns.Add(Id(Place(2, openSide ? 86 : 38, 290)));
                Guns.Add(Id(Place(3, openSide ? 86 : 38, 298)));
                Factory = Place(4, distantFactory ? 174 : 102, 294);
                FactoryId = Id(Factory);
                var rear = Place(5, 422, 286);
                RearFactoryId = Id(rear);
                // 两座母厂都能申请升级。保留原有挂件和设置，由本席判断哪条产线适合投入。
                foreach (var line in new[] { Factory, rear })
                {
                    var factory = Game.Manager.GetComponentData<UniversalFactoryState>(line);
                    factory.BaseTier = TechTier.T3;
                    Game.Manager.SetComponentData(line, factory);
                }
                for (int i = 0; i < 4; i++) Place(6 + i, 438 + i * 4, 302);
                Place(10, 442, 290);
                for (int i = 0; i < Mines.Length; i++)
                {
                    var point = ((float2)Mines[i] + .5f) * Game.Map.CellSize;
                    Place(11 + i, point.x, point.y);
                }
                for (int i = 0; i < 16; i++) Place(11 + Mines.Length + i, 402 + 4 * (i % 8), 314 + 4 * (i / 8));
                Settlement.Attach(Game.Manager, Game.Match);
                AtlasEncounterExport.Attach(Game.Manager, Game.Match);
                // 先让传感器、采矿与供电结算；第一次决策从已有真实目视的第 16 刻开始。
                while (Tick < 15)
                {
                    Game.StepEconomy();
                    Settlement.Observe(Game.Manager, Game.Match);
                }
            }

            public void LosePowerPlants()
            {
                // 原有两座发电厂继续供电，但仓容不足以支付第二笔费用。
                for (int i = Game.Units.Length - 14; i < Game.Units.Length; i++) Game.Kill(i);
            }

            public void Station(Entity entity, float2 point)
            {
                Game.Place(entity, point.x, point.y);
                Game.Manager.SetComponentData(entity, new LandOrder
                {
                    HasGoal = true, GoalCell = (int2)math.floor(point / Game.Map.CellSize),
                    HasDestination = true, Destination = point
                });
            }

            public void Step()
            {
                var home = Game.Manager.GetComponentData<UnitPose>(Home).Position;
                Game.StepAiFull();
                Settlement.Observe(Game.Manager, Game.Match);
                int prior = Tasks.Count;
                foreach (var d in Game.Manager.GetBuffer<AtlasTacticalDecision>(Game.Match, true))
                    if (d.Seat == 6) Tasks.Add(d);
                if (prior != Tasks.Count) HomeAtDecision.Add(Tick, home);
                foreach (var e in Game.Manager.GetBuffer<ProjectileEvidence>(Game.Match, true))
                    if (e.Seat == 6) Fire.Add(e);
            }

            public int BlockedShells(uint before)
            {
                uint core = Id(Core);
                var aimed = Fire.Where(e => e.Kind == ProjectileEvent.Launch && Guns.Contains(e.Source) &&
                    e.Target == core && e.Tick >= 16 && e.Tick < before).Select(e => e.Shot).ToHashSet();
                return Fire.Count(e => e.Kind == ProjectileEvent.Intercepted && e.Damage > 0 &&
                    e.Tick < before && aimed.Contains(e.Shot));
            }

            public void Dispose() => Game.Dispose();

            public string Diagnosis()
            {
                var attempts = Seat.Decisions.Where(r => r.Decision.Factory == FactoryId &&
                    r.Decision.CurrentOrder == 0).Reverse().Take(9).Reverse().Select(r =>
                {
                    var d = r.Decision;
                    var option = r.Candidates.FirstOrDefault(Experimental);
                    return $"第 {d.Tick} 刻 {d.Tier} {d.Choice.Action}/{d.Choice.Product}，" +
                        $"实验级候选 {option.Preference}/{option.Risk}，可用 {d.Available}，" +
                        $"留守 {d.HomeGuards} 人，预留 {d.ReinforcementReserve}，预计行军 {d.TravelSeconds:F1} 秒";
                });
                uint last = Tasks.LastOrDefault().Tick;
                var latest = Tasks.Where(t => t.Tick == last).GroupBy(t => t.Reason)
                    .Select(g => $"{g.Key} {g.Count()} 人");
                return $"第 {Tick} 刻，核心剩余生命 {Health}，常规炮击被拦截 {BlockedShells(Tick + 1)} 发，" +
                    $"集火命令 {Tasks.Count(d => d.Command.FocusVisibleCore)} 次，最近一轮 {string.Join("、", latest)}。" +
                    string.Join("。", attempts);
            }
        }

        static bool Experimental(AtlasFactoryOption o) =>
            o.Action == AtlasFactoryAction.Upgrade && o.Tier == TechTier.Experimental || o.Product == 122;

        [Test]
        public void ArtilleryMakingProgressKeepsBothLinesSupplyingTheFront()
        {
            using var battle = new Canal(openSide: true);
            while (battle.Tick < 421 && battle.Health > 0) battle.Step();
            var hits = battle.Fire.Where(e => e.Kind == ProjectileEvent.Hit && battle.Guns.Contains(e.Source) &&
                e.Target == battle.Id(battle.Core) && e.Damage > 0).ToArray();
            TestContext.WriteLine($"东侧两辆 T2 机动火炮（115）命中核心 {hits.Length} 次，核心剩余生命 {battle.Health}。");
            Assert.That(hits.Select(e => e.Tick).Distinct().Count(), Is.GreaterThanOrEqualTo(3), battle.Diagnosis());
            Assert.That(hits.Select(e => e.Source).Distinct(), Is.EquivalentTo(battle.Guns));
            Assert.That(battle.Seat.Decisions.Any(d => d.Decision.Tick > hits[0].Tick &&
                d.Candidates.Any(o => Experimental(o) && math.all(d.Decision.Available >= o.Cost))), Is.True,
                battle.Diagnosis());
            Assert.That(battle.Seat.Decisions.Any(d => Experimental(d.Decision.Choice)), Is.False);
            foreach (uint factory in new[] { battle.FactoryId, battle.RearFactoryId })
            {
                int count = battle.Seat.CombatDeliveries.Count(o => o.Order.ProducerId == factory);
                TestContext.WriteLine($"母厂实例 {factory} 交付了 {count} 名常规作战成员。");
                Assert.That(count, Is.Positive);
            }
        }

        static void CheckPayment(Canal battle, FactoryOrderOutcome outcome, uint completed)
        {
            var record = battle.Seat.Decisions.Single(r => r.Outcome == outcome);
            Assert.That(record.Receipt?.Rejection, Is.EqualTo(FactoryRetoolRejection.None));
            Assert.That(record.Decision.Factory, Is.EqualTo(battle.FactoryId));
            Assert.That(record.Decision.Command.NewOrderId, Is.EqualTo(outcome.Order.Id));
            Assert.That(record.Decision.Choice, Is.EqualTo(record.Candidates.First()));
            Assert.That(record.Decision.Choice.Preference, Is.EqualTo(AtlasFactoryPreference.Breakthrough));
            Assert.That(record.Decision.Choice.Risk, Is.EqualTo(AtlasFactoryRisk.None));
            Assert.That(record.Decision.HomeGuards, Is.Positive);
            Assert.That(record.Decision.TravelSeconds, Is.Positive);
            Assert.That(record.Decision.SiegeObservedTick, Is.EqualTo(record.Decision.Tick - 1));
            Assert.That(record.Decision.SiegePosition, Is.EqualTo(new float2(62, 294)));
            // 通用母厂的建造效率为 2，两道工序各需 12 秒，另留 3 秒等候护卫。
            float factorySeconds = outcome.Order.Kind == WorkKind.FactoryUpgrade ? 24 : 12;
            Assert.That(record.Decision.ArrivalSeconds,
                Is.EqualTo(factorySeconds + 3 + record.Decision.TravelSeconds).Within(.001f));
            Assert.That(record.Decision.SupportSeconds == 0 ||
                record.Decision.ArrivalSeconds < record.Decision.SupportSeconds, Is.True);
            Assert.That(math.all(record.Decision.ReinforcementReserve >= new float2(35, 120)), Is.True);
            Assert.That(record.Decision.Choice.Position, Is.EqualTo(outcome.Order.Position));
            Assert.That(record.Decision.Choice.Cost, Is.EqualTo(new float2(560, 1920)));
            if (outcome.Order.Kind == WorkKind.Production)
                Assert.That(record.Decision.ColossusExit, Is.EqualTo(outcome.Order.Position));
            Assert.That(outcome.Order.ProducerId, Is.EqualTo(battle.FactoryId));
            Assert.That(outcome.Order.Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(outcome.TransferredMass, Is.Zero);
            Assert.That(outcome.TransferredEnergy, Is.Zero);
            Assert.That(outcome.Payments, Is.Not.Empty);
            Assert.That(outcome.Payments[0].Tick, Is.GreaterThanOrEqualTo(outcome.AcceptedTick));
            Assert.That(outcome.PaidTick, Is.InRange(outcome.Payments.Last().Tick, completed));
            double mass = outcome.Payments.Sum(p => (double)p.Mass);
            double energy = outcome.Payments.Sum(p => (double)p.Energy);
            Assert.That(mass, Is.EqualTo(560).Within(.012));
            Assert.That(energy, Is.EqualTo(1920).Within(.04));
            foreach (var payment in outcome.Payments)
            {
                var row = battle.Seat.Ticks[(int)payment.Tick - 1];
                Assert.That(row.MassSpent + .001, Is.GreaterThanOrEqualTo(payment.Mass));
                Assert.That(row.EnergySpent + .001, Is.GreaterThanOrEqualTo(payment.Energy));
            }
            TestContext.WriteLine($"母厂实例 {battle.FactoryId} 的订单 {outcome.Order.Id} 在第 {outcome.AcceptedTick} 刻受理，" +
                $"第 {outcome.Payments[0].Tick} 至 {outcome.PaidTick} 刻实付 {mass:F2} 物质、{energy:F2} 能量，第 {completed} 刻完成。");
            TestContext.WriteLine($"本次决策可用 {record.Decision.Available}，预留 {record.Decision.ReinforcementReserve}，" +
                $"从 {record.Decision.ColossusExit} 出发预计行军 {record.Decision.TravelSeconds:F1} 秒，" +
                $"连同工期和等候预计 {record.Decision.ArrivalSeconds:F1} 秒到达。");
        }

        static FactoryOrderOutcome ReachUpgrade(Canal battle, Action<Canal> beforeCompletion = null)
        {
            FactoryOrderOutcome upgrade = null;
            while (battle.Tick < 960 && battle.Health > 0 && (upgrade == null || upgrade.UpgradeTick == 0))
            {
                battle.Step();
                upgrade ??= battle.Seat.Orders.FirstOrDefault(o => o.Order.Kind == WorkKind.FactoryUpgrade &&
                    o.Order.UpgradeTier == TechTier.Experimental);
                if (beforeCompletion != null && upgrade != null && upgrade.Order.Progress >= .90f)
                {
                    beforeCompletion(battle);
                    beforeCompletion = null;
                }
            }
            TestContext.WriteLine(battle.Diagnosis());
            Assert.That(upgrade, Is.Not.Null, "受阻后没有母厂自主升级。");
            Assert.That(upgrade.UpgradeTick, Is.Positive);
            Assert.That(battle.Game.Manager.GetComponentData<UniversalFactoryState>(battle.Factory).BaseTier,
                Is.EqualTo(TechTier.Experimental));
            int blocked = battle.BlockedShells(upgrade.AcceptedTick);
            Assert.That(blocked, Is.GreaterThanOrEqualTo(3));
            var launches = battle.Fire.Where(e => e.Kind == ProjectileEvent.Launch && battle.Guns.Contains(e.Source) &&
                e.Tick >= 16 && e.Tick < upgrade.AcceptedTick && e.Target == battle.Id(battle.Core))
                .Select(e => e.Tick).Distinct().ToArray();
            Assert.That(launches.Length, Is.GreaterThanOrEqualTo(3));
            Assert.That(upgrade.AcceptedTick - launches.Min(), Is.GreaterThanOrEqualTo(6 * MatchState.TickRate));
            TestContext.WriteLine($"升级前，T2 机动火炮（115）在 {launches.Length} 个时刻向核心开火，" +
                $"其中 {blocked} 发被护盾拦截。");
            Assert.That(battle.Tasks.Where(d => d.Tick < upgrade.AcceptedTick && d.Command.FocusVisibleCore &&
                d.Choice.Wave > 0 && battle.Guns.Contains(d.Actor)).Select(d => d.Actor).Distinct(),
                Is.EquivalentTo(battle.Guns));
            CheckPayment(battle, upgrade, upgrade.UpgradeTick);
            return upgrade;
        }

        [Test]
        public void AnUnscoutedGapBeyondTheFreeExitDefersTheUpgrade()
        {
            using var battle = new Canal(distantFactory: true);
            // 停在已确认出口空闲但通路未知的决策刻。后续侦察可能改变本席掌握的路线。
            AtlasFactoryRecord deferred = null;
            while (battle.Tick < 601 && battle.Health > 0 && deferred == null)
            {
                battle.Step();
                deferred = battle.Seat.Decisions.LastOrDefault(d => d.Decision.Tick == battle.Tick &&
                    d.Decision.Factory == battle.FactoryId && d.Candidates.Any(o =>
                        o.Action == AtlasFactoryAction.Upgrade && o.Tier == TechTier.Experimental &&
                        o.Risk == AtlasFactoryRisk.NoRoute && math.all(d.Decision.Available >= o.Cost)));
            }
            Assert.That(battle.BlockedShells(battle.Tick), Is.GreaterThanOrEqualTo(3), battle.Diagnosis());
            Assert.That(deferred, Is.Not.Null, battle.Diagnosis());
            Assert.That(battle.Seat.Decisions.Any(d => Experimental(d.Decision.Choice)), Is.False);
            TestContext.WriteLine($"第 {battle.Tick} 刻，出口空闲但没有已探明的通路，母厂选择 {deferred.Decision.Choice.Action}。");
        }

        static AtlasFactoryRecord Reconsider(Canal battle, Action<Canal> change)
        {
            var upgrade = ReachUpgrade(battle, change);
            while (battle.Tick < upgrade.UpgradeTick + 16) battle.Step();
            var decision = battle.Seat.Decisions.FirstOrDefault(d => d.Decision.Factory == battle.FactoryId &&
                d.Decision.Tick > upgrade.UpgradeTick && d.Decision.CurrentOrder == 0);
            Assert.That(decision, Is.Not.Null, battle.Diagnosis());
            Assert.That(battle.Seat.Orders.Any(o => o.Order.UnitId == 122), Is.False);
            return decision;
        }

        [Test]
        public void LossOfPowerCapacityDuringUpgradeChangesTheNextPurchase()
        {
            using var battle = new Canal();
            var next = Reconsider(battle, b => b.LosePowerPlants());
            var giant = next.Candidates.Single(o => o.Product == 122);
            Assert.That(next.Decision.Available.y, Is.LessThan(giant.Cost.y));
            Assert.That(giant.Risk.HasFlag(AtlasFactoryRisk.Budget), Is.True);
            Assert.That(next.Decision.Choice.Product, Is.Not.EqualTo(122));
            TestContext.WriteLine($"供电设施损失后实际可用能量 {next.Decision.Available.y:F1}，母厂选择 {next.Decision.Choice.Action}。");
        }

        [Test]
        public void LosingSightDuringUpgradeMakesTwoHiddenDestinationsIndistinguishable()
        {
            static (AtlasFactoryRecord[] Factories, AtlasTacticalDecision[] Tasks) Lost(float2 hidden)
            {
                using var battle = new Canal();
                var next = Reconsider(battle, b => b.Station(b.Core, hidden));
                // 刚升级完时可能还缺物质。保留当时的决定，等自然收入足以支付巨像和增援再复核一次。
                var records = new List<AtlasFactoryRecord>();
                var tasks = new List<AtlasTacticalDecision>();
                while (true)
                {
                    Assert.That(battle.Game.Manager.GetComponentData<TeamIntel>(battle.Core).Team1.Mask,
                        Is.EqualTo(IntelMask.None));
                    var giant = next.Candidates.Single(o => o.Product == 122);
                    Assert.That(giant.Risk.HasFlag(AtlasFactoryRisk.NoStalledFront), Is.True, battle.Diagnosis());
                    Assert.That(next.Decision.Choice.Product, Is.Not.EqualTo(122));
                    records.Add(next);
                    var orders = battle.Tasks.Where(d => d.Tick == next.Decision.Tick).ToArray();
                    Assert.That(orders, Is.Not.Empty);
                    Assert.That(orders.Any(d => d.Command.FocusVisibleCore), Is.False);
                    Assert.That(orders.Any(d => d.Task is AtlasTacticalTask.Investigate or AtlasTacticalTask.Scout), Is.True);
                    tasks.AddRange(orders);
                    if (math.all(next.Decision.Available >= giant.Cost + next.Decision.ReinforcementReserve) &&
                        !giant.Risk.HasFlag(AtlasFactoryRisk.Budget)) break;
                    next = null;
                    while (battle.Tick < 1440 && next == null)
                    {
                        battle.Step();
                        next = battle.Seat.Decisions.LastOrDefault(d => d.Decision.Tick == battle.Tick &&
                            d.Decision.Factory == battle.FactoryId && d.Decision.CurrentOrder == 0);
                    }
                    Assert.That(next, Is.Not.Null, battle.Diagnosis());
                }
                Assert.That(battle.Seat.Orders.Any(o => o.Order.UnitId == 122), Is.False);
                TestContext.WriteLine($"失联后第 {records[0].Decision.Tick} 刻可用 {records[0].Decision.Available}，" +
                    $"第 {next.Decision.Tick} 刻可用 {next.Decision.Available}，预留 {next.Decision.ReinforcementReserve}，" +
                    $"实验级巨像（122）暂缓原因 {next.Candidates.Single(o => o.Product == 122).Risk}。");
                return (records.ToArray(), tasks.ToArray());
            }
            var first = Lost(new float2(42, 182));
            var second = Lost(new float2(30, 210));
            Assert.That(first.Factories.Length, Is.EqualTo(second.Factories.Length));
            for (int i = 0; i < first.Factories.Length; i++)
            {
                CollectionAssert.AreEqual(first.Factories[i].Candidates, second.Factories[i].Candidates);
                CollectionAssert.AreEqual(first.Factories[i].Excluded, second.Factories[i].Excluded);
                Assert.That(first.Factories[i].Decision, Is.EqualTo(second.Factories[i].Decision));
            }
            CollectionAssert.AreEqual(first.Tasks, second.Tasks);
        }

        [Test]
        public void StalledGunsLeadToTwoPaidOrdersAndTheDeliveredColossusHitsTheCore()
        {
            using var battle = new Canal();
            var game = battle.Game;
            var upgrade = ReachUpgrade(battle);
            FactoryOrderOutcome production = null;
            while (battle.Tick < 1440 && battle.Health > 0 && (production == null || production.DeliveryTick == 0))
            {
                battle.Step();
                production ??= battle.Seat.Orders.FirstOrDefault(o => o.Order.Kind == WorkKind.Production &&
                    o.Order.UnitId == 122);
            }
            Assert.That(production, Is.Not.Null, battle.Diagnosis());
            Assert.That(production.DeliveryTick, Is.Positive, battle.Diagnosis());
            Assert.That(production.AcceptedTick, Is.GreaterThan(upgrade.UpgradeTick));
            Assert.That(production.Order.Id, Is.Not.EqualTo(upgrade.Order.Id));
            Assert.That(production.ProductTier, Is.EqualTo(TechTier.Experimental));
            CheckPayment(battle, production, production.DeliveryTick);
            Assert.That(battle.Seat.Decisions.Count(r => Experimental(r.Decision.Choice)), Is.EqualTo(2));
            Assert.That(battle.Seat.Decisions.Any(r => r.Decision.Factory == battle.RearFactoryId &&
                r.Decision.Tier == TechTier.T3 && r.Candidates.Any(o => o.Action == AtlasFactoryAction.Upgrade &&
                    o.Tier == TechTier.Experimental && math.all(r.Decision.Available >= o.Cost))), Is.True);
            Assert.That(battle.Settlement.RejectedCommands, Is.Empty);
            var parallel = battle.Seat.CombatDeliveries.Count(o => o.Order.ProducerId == battle.RearFactoryId &&
                o.AcceptedTick >= upgrade.AcceptedTick && o.DeliveryTick <= production.DeliveryTick);
            int Guards(uint tick) => battle.Tasks.Count(d => d.Tick == tick && d.Task == AtlasTacticalTask.Hold &&
                math.distance(d.Position, battle.HomeAtDecision[tick]) <= 6 * game.Map.CellSize &&
                d.Actor != battle.Id(battle.Scout));
            int AssignedGuards(uint tick) => battle.Tasks.Count(d => d.Tick == tick && d.Task == AtlasTacticalTask.Hold &&
                d.Reason == AtlasTacticalReason.HomeGuard &&
                math.distance(d.Position, battle.HomeAtDecision[tick]) <= 6 * game.Map.CellSize);
            TestContext.WriteLine($"升级和制造期间，后方母厂另交付 {parallel} 名常规作战成员。" +
                $"两次决定时基地附近待命人数为 {Guards(upgrade.AcceptedTick)}、{Guards(production.AcceptedTick)}，" +
                $"其中专门留守 {AssignedGuards(upgrade.AcceptedTick)}、{AssignedGuards(production.AcceptedTick)} 人。");
            var giant = game.Find(production.UnitSimId);
            Assert.That(giant, Is.Not.EqualTo(Entity.Null));
            Assert.That(game.Manager.GetComponentData<UnitIdentity>(giant).UnitId, Is.EqualTo(122));
            var exit = game.Manager.GetComponentData<UnitPose>(giant).Position;
            Assert.That(exit, Is.EqualTo(production.Order.Position));
            var target = game.Manager.GetComponentData<UnitPose>(battle.Core);
            Assert.That(math.distance(exit, target.Position), Is.GreaterThan(22));
            CheckAttack(battle, giant, production, exit, target);
            AtlasStorageAudit.Check(battle.Seat);
            var end = battle.Seat.End;
            TestContext.WriteLine($"核实集火命中时本席库存 {end.MassStored:F2} 物质、{end.EnergyStored:F2} 能量，" +
                $"物质受限 {end.MassStallTicks} 刻，缺电 {end.EnergyStallTicks} 刻。");
            Assert.That(parallel, Is.Positive);
            Assert.That(Guards(upgrade.AcceptedTick), Is.Positive);
            Assert.That(Guards(production.AcceptedTick), Is.Positive);
            Assert.That(AssignedGuards(upgrade.AcceptedTick), Is.Positive);
            Assert.That(AssignedGuards(production.AcceptedTick), Is.Positive);
            CheckRetasking(battle, production.UnitSimId);
            Assert.That(battle.Seat.Orders.Count(o => o.Order.UpgradeTier == TechTier.Experimental), Is.EqualTo(1));
            Assert.That(battle.Seat.Orders.Count(o => o.Order.UnitId == 122), Is.EqualTo(1));
        }

        static void CheckRetasking(Canal battle, uint id)
        {
            // 同一台巨像已经造成了直接伤害。只改变对手的站位，检查新视野生效后的第一次调度。
            var game = battle.Game;
            AtlasTacticalDecision ReactTo(float2 position)
            {
                battle.Station(battle.Core, position);
                battle.Step();
                uint seen = battle.Tick;
                while (battle.Tick < seen + 15)
                {
                    battle.Step();
                    var order = battle.Tasks.LastOrDefault(d => d.Tick == battle.Tick && d.Actor == id);
                    if (order.Actor == 0) continue;
                    Assert.That(order.Command.FocusVisibleCore, Is.False);
                    Assert.That(game.Manager.GetComponentData<LandOrder>(game.Find(id)), Is.EqualTo(order.Command));
                    return order;
                }
                Assert.Fail($"巨像实例 {id} 在视野改变后没有收到新任务。" + battle.Diagnosis());
                return default;
            }
            var lost = ReactTo(new float2(42, 182));
            Assert.That(game.Manager.GetComponentData<TeamIntel>(battle.Core).Team1.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(lost.Reason, Is.EqualTo(AtlasTacticalReason.LostContact));
            Assert.That(battle.Tasks.Any(d => d.Tick == lost.Tick &&
                d.Task is AtlasTacticalTask.Scout or AtlasTacticalTask.Investigate), Is.True);
            var home = game.Manager.GetComponentData<UnitPose>(battle.Home).Position;
            var recall = ReactTo(home + new float2(8, 0));
            Assert.That(recall.Reason, Is.EqualTo(AtlasTacticalReason.HomeThreat));
            Assert.That(recall.Task, Is.EqualTo(AtlasTacticalTask.Regroup));
            Assert.That(battle.Tasks.Any(d => d.Tick == recall.Tick && d.Task == AtlasTacticalTask.Defend), Is.True);
            TestContext.WriteLine($"巨像实例 {id} 在第 {lost.Tick} 刻解除集火，第 {recall.Tick} 刻接到回防命令。");
        }

        static void CheckEscort(Canal battle, FactoryOrderOutcome order, uint fired, UnitPose target)
        {
            var game = battle.Game;
            var leader = battle.Tasks.Where(d => d.Actor == order.UnitSimId && d.Tick <= fired)
                .ToDictionary(d => d.Tick);
            var guards = battle.Tasks.Where(d => d.Tick >= order.DeliveryTick && leader.ContainsKey(d.Tick) &&
                d.Actor != order.UnitSimId && d.Task == AtlasTacticalTask.Advance &&
                d.Reason == AtlasTacticalReason.EscortColossus).ToArray();
            Assert.That(guards, Is.Not.Empty, "从出厂到射击都没有护卫接应。" + battle.Diagnosis());
            float Separation(AtlasTacticalDecision d) => math.distance(d.Position, leader[d.Tick].Position);
            var closest = guards.OrderBy(Separation).First();
            TestContext.WriteLine($"第 {closest.Tick} 刻，护卫实例 {closest.Actor} 在 {closest.Position}，" +
                $"与巨像相距 {Separation(closest):F2}。");
            Assert.That(Separation(closest), Is.LessThanOrEqualTo(3 * game.Map.CellSize));
            var departing = leader.Values.Where(d => d.Reason == AtlasTacticalReason.ColossusAdvance).Min(d => d.Tick);
            Assert.That(departing - leader.Keys.Min(), Is.LessThanOrEqualTo(3 * MatchState.TickRate));
            Assert.That(leader.Values.Any(d => d.Tick > departing && d.Reason == AtlasTacticalReason.AwaitEscort), Is.False);
            Assert.That(battle.Tasks.Any(d => d.Actor == battle.Id(battle.Scout) && d.Tick >= departing &&
                d.Tick <= fired && d.Task == AtlasTacticalTask.Investigate &&
                d.Choice.Observation.Position.Equals(target.Position) &&
                (d.Choice.Observation.Mask & IntelMask.Optical) != 0), Is.True);
            game.Catalog.TryGetById(113, out var scout);
            var observer = game.Manager.GetComponentData<UnitPose>(battle.Scout);
            Assert.That(IntelQuery.OpticalVisible(ref game.Map, observer.Center, target.Center,
                scout.Combat.OpticalRange), Is.True);
        }

        static void CheckAttack(Canal battle, Entity giant, FactoryOrderOutcome order, float2 exit, UnitPose target)
        {
            var game = battle.Game;
            game.Catalog.TryGetById(122, out var def);
            game.Catalog.TryGetById(101, out var core);
            var launched = new Dictionary<uint, uint>();
            uint arrived = 0, aimed = 0;
            float2 post = exit;
            while (battle.Tick < 1800 && battle.Health > 0 && game.Manager.HasComponent<Health>(giant))
            {
                float before = battle.Health;
                battle.Step();
                if (game.Manager.HasComponent<WeaponState>(giant) && game.Manager.HasComponent<TeamIntel>(battle.Core))
                {
                    var pose = game.Manager.GetComponentData<UnitPose>(giant);
                    var mask = game.Manager.GetComponentData<TeamIntel>(battle.Core).Team1.Mask;
                    if (arrived == 0 && LandCombatSystem.CanAimAtVisibleTarget(ref game.Map, def, pose, core, target, mask))
                    {
                        arrived = battle.Tick;
                        post = pose.Position;
                    }
                    if (arrived > 0 && aimed == 0 && game.Manager.GetComponentData<WeaponState>(giant).TargetId == battle.Id(battle.Core))
                        aimed = battle.Tick;
                }
                foreach (var e in game.Manager.GetBuffer<ProjectileEvidence>(game.Match, true))
                {
                    if (e.Source != order.UnitSimId || e.Target != battle.Id(battle.Core)) continue;
                    if (e.Kind == ProjectileEvent.Launch && (e.Contact & IntelMask.Optical) != 0 &&
                        game.Manager.GetComponentData<LandOrder>(giant).FocusVisibleCore)
                        launched.Add(e.Shot, e.Tick);
                    if (e.Kind != ProjectileEvent.Hit || e.Impact != ProjectileImpact.Body || e.Splash ||
                        e.Damage <= 0 || !launched.TryGetValue(e.Shot, out uint fired)) continue;
                    TestContext.WriteLine($"实验级巨像（122）实例 {order.UnitSimId} 从 {exit} 出厂，在第 {arrived} 刻到达 {post}，" +
                        $"第 {aimed} 刻瞄准，第 {fired} 刻发射的炮弹 {e.Shot} 在第 {e.Tick} 刻命中核心，" +
                        $"造成 {e.Damage} 点直接伤害，核心生命从 {before} 降至 {battle.Health}。");
                    Assert.That(arrived, Is.GreaterThan(order.DeliveryTick));
                    Assert.That(math.distance(exit, post), Is.GreaterThanOrEqualTo(game.Map.CellSize));
                    Assert.That(aimed, Is.InRange(arrived, fired));
                    Assert.That(before - battle.Health, Is.GreaterThanOrEqualTo(e.Damage));
                    Assert.That(battle.Tasks.Any(d => d.Actor == order.UnitSimId && d.Tick <= arrived &&
                        d.Reason == AtlasTacticalReason.ColossusAdvance && !d.Command.FocusVisibleCore), Is.True);
                    Assert.That(battle.Tasks.Any(d => d.Actor == order.UnitSimId && d.Tick <= fired &&
                        d.Command.FocusVisibleCore && d.Command.CorePosition.Equals(target.Position)), Is.True);
                    CheckEscort(battle, order, fired, target);
                    return;
                }
            }
            var orders = battle.Tasks.Where(d => d.Actor == order.UnitSimId)
                .GroupBy(d => d.Reason).Select(g => $"{g.Key} {g.Count()} 次，最后位置 {g.Last().Position}");
            Assert.Fail($"同一台巨像未直接伤到核心。出厂位置 {exit}，到位刻 {arrived}，瞄准刻 {aimed}，发射 {launched.Count} 发。" +
                string.Join("。", orders) + "。" + battle.Diagnosis());
        }
    }
}

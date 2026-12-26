using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;

namespace RtsDemo.Tests
{
    public class AtlasTrainingReadinessTests
    {
        static void Standard(CombatTestWorld w)
        {
            w.EnableAi(17, 0);
            w.Manager.AddComponentData(w.Match, new AtlasProfilePolicy { DefaultMode = AtlasProfileMode.Standard });
        }

        static UniversalFactoryState Line(CombatTestWorld w, int index) =>
            w.Manager.GetComponentData<UniversalFactoryState>(w.Units[index]);

        static WorkOrder[] Orders(CombatTestWorld w) => w.Orders.AsNativeArray().ToArray();

        [Test]
        public void FormalRosterAndStreamingCosts()
        {
            var owner = CombatTestWorld.Funded(0, 5, 5, 175, 108, 172, 172, 172, 173, 173, 173);
            owner.StartingMass = owner.MassStorageCap = 900;
            owner.StartingEnergy = owner.EnergyStorageCap = 3200;
            using var w = new CombatTestWorld(new[] { owner, CombatTestWorld.Funded(4, 30, 5, 175) }, 36, 16);
            w.Place(w.Units[1], 46, 22);
            for (int i = 2; i < 8; i++) w.Place(w.Units[i], 6 + 8 * i, 42);

            var asset = AssetDatabase.LoadAssetAtPath<UnitCatalogAsset>("Assets/RtsDemo/Units/DefaultUnitCatalog.asset");
            Assert.That(asset, Is.Not.Null);
            using var saved = UnitCatalogBlob.Create(asset, Allocator.Persistent);
            var roster = new List<int>();
            for (int i = 0; i < w.Catalog.Count; i++)
            {
                var unit = w.Catalog.GetByIndex(i);
                if (unit.Identity.Faction != Faction.Atlas) continue;
                roster.Add(unit.Identity.UnitId);
                Assert.That(saved.Value.TryGetById(unit.Identity.UnitId, out var expected), Is.True);
                Assert.That(unit, Is.EqualTo(expected), $"正式目录与模拟定义不一致，编号 {unit.Identity.UnitId}");
                Assert.That(unit.Combat.MassCost, Is.Positive, $"物质造价 {unit.Identity.UnitId}");
                Assert.That(unit.Combat.EnergyCost, Is.Positive, $"能量造价 {unit.Identity.UnitId}");
                Assert.That(unit.Combat.BuildTime, Is.Positive, $"工作量 {unit.Identity.UnitId}");
            }
            CollectionAssert.AreEquivalent(Enumerable.Range(101, 75).Except(new[] { 101, 103, 110, 112 }), roster);
            Assert.That(roster.Count, Is.EqualTo(71));
            Assert.That(asset.Definitions.Count(d => d.Faction == Faction.Atlas), Is.EqualTo(roster.Count));
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
                { FactorySimId = 2, NewOrderId = 1, UpgradeBaseTier = TechTier.T2 });

            double mass = 0, energy = 0;
            int duration = 40 * MatchState.TickRate;
            for (int tick = 1; tick <= duration; tick++)
            {
                w.StepEconomy();
                var seat = w.Economy[0];
                mass += seat.SettledMassSpent;
                energy += seat.SettledEnergySpent;
                var job = w.Orders[0];
                Assert.That(mass, Is.EqualTo(800d * tick / duration).Within(.02), $"第 {tick} 刻物质");
                Assert.That(energy, Is.EqualTo(2880d * tick / duration).Within(.05), $"第 {tick} 刻能量");
                Assert.That(job.InvestedMass, Is.EqualTo(mass).Within(.02));
                Assert.That(job.InvestedEnergy, Is.EqualTo(energy).Within(.05));
                Assert.That(Line(w, 1).BaseTier, Is.EqualTo(tick < duration ? TechTier.T1 : TechTier.T2));
            }
            Assert.That(w.Orders[0].Kind, Is.EqualTo(WorkKind.FactoryUpgrade));
            Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Complete));
            Assert.That(w.Orders[0].CompletedWork, Is.EqualTo(80).Within(.001));
        }

        [Test]
        public void RetoolAndCoreLossReplayExactly()
        {
            Assert.That(TickDigest.FirstDifference(Replay(false), Replay(true)), Is.Null);

            List<TickDigest> Replay(bool reverse)
            {
                using var w = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 4, 4, 175, 108, 175),
                    CombatTestWorld.Funded(4, 30, 4, 175)
                }, 36, 14, reverseAllocation: reverse);
                w.Place(w.Units[1], 38, 18);
                w.Place(w.Units[2], 18, 38);
                var trace = new List<TickDigest>();
                void Advance(int count)
                {
                    for (int i = 0; i < count; i++)
                    {
                        w.StepEconomy();
                        trace.Add(TickDigest.Capture(w.Manager, w.Match));
                    }
                }
                void Produce(uint id, ushort product, FactoryModuleKind module) =>
                    w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
                    {
                        FactorySimId = 2, NewOrderId = id, TargetUnitId = product,
                        TargetModule = module, ExitPosition = new float2(42, 18)
                    });

                Produce(1, 111, FactoryModuleKind.Land);
                Advance(150);
                Assert.That(w.Orders[0].UnitId, Is.EqualTo(111));
                Assert.That(w.Orders[0].InvestedMass, Is.EqualTo(60).Within(.001));
                Assert.That(w.Orders[0].InvestedEnergy, Is.EqualTo(200).Within(.001));
                Produce(2, 105, FactoryModuleKind.Air);
                Advance(89);
                Assert.That(Line(w, 1).RetoolTicksRemaining, Is.EqualTo(1));
                Assert.That(w.Orders.Length, Is.EqualTo(1));
                Advance(1);
                Assert.That(Line(w, 1).ActiveModule, Is.EqualTo(FactoryModuleKind.Air));
                Assert.That(w.Orders[0].Status, Is.EqualTo(WorkStatus.Canceled));
                Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(60).Within(.001));
                Assert.That(w.Orders[1].InvestedEnergy, Is.EqualTo(200).Within(.001));
                Advance(150);
                Assert.That(w.Orders[1].Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(w.Orders[1].InvestedMass, Is.EqualTo(120));
                Assert.That(w.Orders[1].InvestedEnergy, Is.EqualTo(400));
                Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Find(w.Orders[1].DeliveredSimId)).UnitId,
                    Is.EqualTo(105));
                w.Kill(0);
                Advance(1);
                Assert.That(w.Manager.GetBuffer<SeatState>(w.Match)[0].LiveCores, Is.EqualTo(1));
                Assert.That(w.State.Finished, Is.False);
                w.Kill(2);
                Advance(1);
                Assert.That(w.Manager.GetBuffer<SeatState>(w.Match)[0].LiveCores, Is.Zero);
                Assert.That(w.State.Finished, Is.True);
                Assert.That(w.State.WinningTeam, Is.EqualTo(1));
                return trace;
            }
        }

        sealed class Observer : IFactionDoctrine
        {
            readonly AtlasFactionDoctrine standard = new();
            public Faction Faction => Faction.Atlas;
            public AtlasTeamObservation Snapshot;

            public void Apply(in StrategicPlan plan, DoctrineContext context)
            {
                Snapshot = AtlasTeamObservation.Capture(context, 8);
                standard.Apply(plan, context);
            }
        }

        static Observer Observe(CombatTestWorld w)
        {
            Standard(w);
            var observer = new Observer();
            w.Ai.Registry.Register(observer);
            return observer;
        }

        [Test]
        public void PublicTerrainAndDepositsMatch()
        {
            using var catalog = UnitCatalogAndVisualTests.BakeCatalog();
            var config = MatchLaunchConfig.CreateAtlasDuel(17);
            var map = config.BuildMap();
            var first = Opening(70);
            var second = Opening(69);
            Assert.That(second.enemyPosition, Is.Not.EqualTo(first.enemyPosition));
            Assert.That(second.snapshot, Is.EqualTo(first.snapshot));
            CollectionAssert.AreEqual(first.events, second.events);
            CollectionAssert.AreEqual(first.orders, second.orders);
            Assert.That(second.move, Is.EqualTo(first.move));

            (AtlasTeamObservation snapshot, AiDoctrineEvent[] events, WorkOrder[] orders, LandOrder move, float2 enemyPosition)
                Opening(int x)
            {
                var setup = config.BuildMatchSetup(map, catalog);
                setup.Seats[1].Anchor = new int2(x, 32);
                using var w = new CombatTestWorld(map, setup);
                Assert.That(w.Map.Size, Is.EqualTo(map.Size));
                for (int z = 0; z < map.Size.y; z++)
                for (int column = 0; column < map.Size.x; column++)
                {
                    var cell = new int2(column, z);
                    Assert.That(MapQuery.TryGetElevationTier(ref w.Map, cell, out var tier), Is.True);
                    Assert.That(tier, Is.EqualTo(map[cell].Tier), cell.ToString());
                }
                var deposits = new List<int2>();
                IntelQuery.CollectDeposits(ref w.Map, deposits);
                Assert.That(deposits, Is.Not.Empty);
                CollectionAssert.AreEqual(map.MassDeposits.ToArray(), deposits);
                Assert.That(w.Map.PossibleStarts.Length, Is.EqualTo(2));
                for (int i = 0; i < 2; i++)
                {
                    Assert.That(w.Map.PossibleStarts[i].Min, Is.EqualTo(map.PossibleStarts[i].Min));
                    Assert.That(w.Map.PossibleStarts[i].Max, Is.EqualTo(map.PossibleStarts[i].Max));
                }
                Assert.That(w.Map.PossibleStarts[1].Min, Is.EqualTo(new int2(65, 27)));
                Assert.That(w.Map.PossibleStarts[1].Max, Is.EqualTo(new int2(72, 37)));
                var observer = Observe(w);
                w.Ai.Update();
                Assert.That(observer.Snapshot.CurrentCount, Is.Zero);
                CollectionAssert.AreEquivalent(deposits, observer.Snapshot.Deposits.Select(d => d.Cell));
                Assert.That(w.Events, Is.Not.Empty);
                var move = w.Manager.GetComponentData<LandOrder>(w.Units[1]);
                Assert.That(move.HasGoal || w.Orders.Length > 0, Is.True);
                return (observer.Snapshot, w.Events, Orders(w), move, w.Pose(2).Position);
            }
        }

        sealed class SelectTank : IAtlasProductionPolicy
        {
            public ushort Choose(in AtlasProductionView view) => view.Candidates.Single(id => id == 111);
        }

        [Test]
        public void HiddenEnemiesCannotChangeDecisions() => CompareDecisions(111, 123, 30, 30);

        [Test]
        public void HiddenMineOwnerCannotChangeDecisions() => CompareDecisions(111, 111, 30, 34);

        // 保持敌席实体数量、生成顺序和部队位置一致。每组只改变一项未知事实。
        static void CompareDecisions(ushort firstType, ushort secondType, int firstMine, int secondMine)
        {
            foreach (bool bind in new[] { false, true })
            {
                using var a = Opening(firstType, firstMine);
                using var b = Opening(secondType, secondMine);
                var left = Decide(a);
                var right = Decide(b);
                Assert.That(right, Is.EqualTo(left));
                Assert.That(Move(a).HasGoal, Is.True);
                CollectionAssert.AreEqual(a.Events, b.Events);
                CollectionAssert.AreEqual(Commands(a), Commands(b));
                Assert.That(Move(b), Is.EqualTo(Move(a)));
                var options = a.Manager.GetBuffer<AtlasFactoryOption>(a.Match).AsNativeArray().ToArray();
                Assert.That(options.Length, Is.GreaterThan(1));
                CollectionAssert.AreEqual(options, b.Manager.GetBuffer<AtlasFactoryOption>(b.Match).AsNativeArray().ToArray());
                var decisions = a.Manager.GetBuffer<AtlasFactoryDecision>(a.Match).AsNativeArray().ToArray();
                Assert.That(decisions.Single().CandidateCount, Is.EqualTo(options.Length));
                CollectionAssert.AreEqual(decisions, b.Manager.GetBuffer<AtlasFactoryDecision>(b.Match).AsNativeArray().ToArray());
                a.StepEconomy();
                b.StepEconomy();
                Assert.That(Orders(a).Any(o => o.ProducerId == 2 && o.InvestedMass > 0 && o.InvestedEnergy > 0), Is.True);
                CollectionAssert.AreEqual(Orders(a), Orders(b));
                if (!bind) continue;

                var first = a.Ai.LastEconomyDecisions(0).Single();
                var second = b.Ai.LastEconomyDecisions(0).Single();
                Assert.That(first.Status, Is.EqualTo(AtlasEconomyStatus.Submitted));
                Assert.That((second.Selected, second.Status, second.OrderId),
                    Is.EqualTo((first.Selected, first.Status, first.OrderId)));
                var x = first.View;
                var y = second.View;
                Assert.That((x.Seat, x.Tick, x.ActorId, x.ActorUnitId, x.ActorPosition, x.WreckId),
                    Is.EqualTo((y.Seat, y.Tick, y.ActorId, y.ActorUnitId, y.ActorPosition, y.WreckId)));
                Assert.That(x.Economy, Is.EqualTo(y.Economy));
                Assert.That(x.Available, Is.EqualTo(y.Available));
                Assert.That(x.Order, Is.EqualTo(y.Order));
                CollectionAssert.AreEqual(x.Candidates, y.Candidates);
                CollectionAssert.AreEquivalent(new[] { new float2(122, 26), new float2(138, 26) },
                    x.Candidates.Where(o => o.Action == AtlasEconomyAction.Expand).Select(o => o.Position));
                Assert.That(x.Candidates[first.Selected].Position, Is.EqualTo(new float2(122, 26)));
                var p = a.Ai.LastProductionResult.Value;
                var q = b.Ai.LastProductionResult.Value;
                Assert.That(p.Status, Is.EqualTo(AtlasProductionStatus.Submitted));
                Assert.That((p.Seat, p.FactoryId, p.Tick, p.Status, p.Selected, p.OrderId, p.Reserved),
                    Is.EqualTo((q.Seat, q.FactoryId, q.Tick, q.Status, q.Selected, q.OrderId, q.Reserved)));
                CollectionAssert.AreEqual(new ushort[] { 111, 113, 123, 124 }, p.Candidates);
                CollectionAssert.AreEqual(p.Candidates, q.Candidates);
                var u = p.Input.Value;
                var v = q.Input.Value;
                Assert.That((u.Tier, u.Module, u.MassGeneration, u.EnergyGeneration),
                    Is.EqualTo((v.Tier, v.Module, v.MassGeneration, v.EnergyGeneration)));
                Assert.That((u.MassSpent, u.EnergySpent, u.MassStored, u.EnergyStored),
                    Is.EqualTo((v.MassSpent, v.EnergySpent, v.MassStored, v.EnergyStored)));

                AtlasTeamObservation Decide(CombatTestWorld w)
                {
                    w.Manager.AddBuffer<AtlasFactoryDecision>(w.Match);
                    w.Manager.AddBuffer<AtlasFactoryOption>(w.Match);
                    var probe = Observe(w);
                    if (bind)
                    {
                        w.Ai.SetProductionPolicy(0, 2, new SelectTank());
                        w.Ai.SetEconomyDecision(0, view => Enumerable.Range(0, view.Candidates.Count).Single(i =>
                            view.Candidates[i].Action == AtlasEconomyAction.Expand && view.Candidates[i].Position.x == 122));
                    }
                    w.Ai.Update();
                    Assert.That(probe.Snapshot.CurrentCount, Is.Zero);
                    Assert.That(probe.Snapshot.Deposits.Count, Is.EqualTo(2));
                    Assert.That(probe.Snapshot.Deposits.All(d => d.Occupied == null), Is.True);
                    Assert.That(Commands(w), Is.Not.Empty);
                    return probe.Snapshot;
                }
            }

            FactoryRetoolCommand[] Commands(CombatTestWorld w) =>
                w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).AsNativeArray().ToArray();
            LandOrder Move(CombatTestWorld w) => w.Manager.GetComponentData<LandOrder>(w.Units[2]);

            CombatTestWorld Opening(ushort enemy, int mine)
            {
                var w = new CombatTestWorld(new[]
                {
                    CombatTestWorld.Funded(0, 4, 6, 175, 108, 106, 109),
                    CombatTestWorld.Funded(4, 45, 6, 175, enemy, 107)
                }, 52, 16, deposits: new[] { new int2(30, 6), new int2(34, 6) });
                w.Place(w.Units[1], 30, 14);
                w.Place(w.Units[2], 30, 26);
                w.Place(w.Units[3], 30, 42);
                w.Place(w.Units[5], 166, 26);
                w.Place(w.Units[6], 4 * mine + 2, 26);
                w.StepEconomy(15);
                Assert.That(w.Manager.GetComponentData<UnitIdentity>(w.Units[5]).UnitId, Is.EqualTo(enemy));
                Assert.That(w.Pose(6).Position, Is.EqualTo(new float2(4 * mine + 2, 26)));
                Assert.That(w.Economy[1].ActiveExtractors, Is.EqualTo(1));
                return w;
            }
        }

        [Test]
        public void StandardExpandsAndPowers()
        {
            var deposits = new[] { new int2(8, 4), new int2(8, 10) };
            using var w = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 7, 175, 106, 106),
                CombatTestWorld.Funded(4, 34, 7, 175)
            }, 40, 16, deposits: deposits);
            w.Place(w.Units[1], 30, 18);
            w.Place(w.Units[2], 30, 42);
            Standard(w);
            for (int i = 0; i < 600; i++)
            {
                w.StepAiFull();
                if (w.Economy[0].ActiveExtractors == 2 && w.Economy[0].EnergyGeneration >= 16) break;
            }

            var built = Orders(w).Where(o => o.Kind == WorkKind.Construction &&
                o.Status == WorkStatus.Complete && o.SiteId != 0 && o.InvestedMass > 0 && o.InvestedEnergy > 0).ToArray();
            CollectionAssert.AreEquivalent(deposits, built.Where(o => o.UnitId == 107)
                .Select(o => (int2)math.floor(o.Position / w.Map.CellSize)));
            Assert.That(built.Any(o => o.UnitId == 109), Is.True);
            Assert.That(w.Economy[0].ActiveExtractors, Is.EqualTo(2));
            Assert.That(w.Economy[0].MiningRate, Is.GreaterThanOrEqualTo(8));
            Assert.That(w.Economy[0].TotalMassMined, Is.Positive);
            Assert.That(w.Economy[0].EnergyGeneration, Is.GreaterThanOrEqualTo(16));
            Assert.That(w.Economy[0].EnergyStalled, Is.False);
        }

        [Test]
        public void StandardProducesAndAdvancesTech()
        {
            // 预置两座母厂和足够的经济设施，保留正式产量、造价、出厂和升阶速度。
            var mines = Enumerable.Range(0, 16).Select(i => new int2(2 + 2 * (i % 8), 2 + 14 * (i / 8))).ToArray();
            var roster = new ushort[] { 175, 106, 106, 106, 108, 108, 171, 171 }
                .Concat(Enumerable.Repeat((ushort)107, mines.Length)).ToArray();
            using var w = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 5, 9, roster),
                CombatTestWorld.Funded(4, 43, 9, 175)
            }, 48, 20, deposits: mines);
            for (int i = 1; i <= 3; i++) w.Place(w.Units[i], 34, 14 + 12 * i);
            w.Place(w.Units[4], 50, 26);
            w.Place(w.Units[5], 50, 50);
            w.Place(w.Units[6], 14, 22);
            w.Place(w.Units[7], 14, 54);
            for (int i = 0; i < mines.Length; i++)
                w.Place(w.Units[8 + i], mines[i].x * 4 + 2, mines[i].y * 4 + 2);
            w.StepEconomy(15);
            Assert.That(w.Economy[0].ActiveExtractors, Is.EqualTo(mines.Length));
            Standard(w);
            for (int i = 0; i < 2100; i++)
            {
                w.StepAiFull();
                if (Line(w, 4).BaseTier == TechTier.T2 || Line(w, 5).BaseTier == TechTier.T2) break;
            }

            var complete = Orders(w).Where(o => o.Status == WorkStatus.Complete &&
                o.InvestedMass > 0 && o.InvestedEnergy > 0).ToArray();
            var upgrade = complete.First(o => o.Kind == WorkKind.FactoryUpgrade && o.UpgradeTier == TechTier.T2);
            Assert.That(w.Manager.GetComponentData<UniversalFactoryState>(w.Find(upgrade.ProducerId)).BaseTier,
                Is.EqualTo(TechTier.T2));
            Assert.That(upgrade.InvestedMass, Is.EqualTo(800).Within(.01));
            Assert.That(upgrade.InvestedEnergy, Is.EqualTo(2880).Within(.01));
            var units = complete.Where(o => o.Kind == WorkKind.Production && o.ProducerId is 5 or 6 &&
                o.UnitId is 111 or 113 or 123 or 124).ToArray();
            Assert.That(units.Select(o => o.UnitId).Distinct().Count(), Is.GreaterThanOrEqualTo(2));
            Assert.That(units.Select(o => o.DeliveredTick).Distinct().Count(), Is.GreaterThanOrEqualTo(2));
            Assert.That(units.All(o => o.DeliveredTick > 0 && o.DeliveredSimId > 0), Is.True);
            Assert.That(units.Select(o => o.DeliveredSimId).Distinct().Count(), Is.EqualTo(units.Length));
        }

        [Test]
        public void StandardUsesFactionAndAttacksCore()
        {
            // 敌方侦察车进入目视范围，普通核心基地实际完成行星要塞专精。
            // 专精开工后核心停产。单矿每秒只产 4 物质，耗尽库存后不足以恢复每秒消耗 8 物质的专精。
            // 用一座物质储仓预留专精、地面点防御炮塔和轻型坦克的造价，仍由标准基准自行下单。
            var owner = CombatTestWorld.Funded(0, 4, 6, 175, 106, 106, 107, 108, 171, 172);
            owner.StartingMass = owner.MassStorageCap = 600;
            using (var home = new CombatTestWorld(new[]
            {
                owner,
                CombatTestWorld.Funded(4, 32, 6, 175, 113)
            }, 38, 16, deposits: new[] { new int2(4, 3) }))
            {
                void Report(string stage)
                {
                    var seat = home.Economy[0];
                    TestContext.WriteLine($"第 {home.State.Tick} 刻，{stage}。物质与能量库存 " +
                        $"{seat.MassStored:F2}/{seat.EnergyStored:F2}，每秒采矿 {seat.MiningRate:F2}、发电 " +
                        $"{seat.EnergyGeneration:F2}，当刻总支出 {seat.SettledMassSpent:F3}/{seat.SettledEnergySpent:F3}。");
                    foreach (var order in Orders(home))
                        TestContext.WriteLine($"订单 {order.Id}，{order.Kind}，目录编号 {order.UnitId}，{order.Status}，" +
                            $"累计支付 {order.InvestedMass:F3}/{order.InvestedEnergy:F3}，工作量 {order.CompletedWork:F4}。");
                }

                home.Place(home.Units[1], 22, 18);
                home.Place(home.Units[2], 22, 34);
                home.Place(home.Units[3], 18, 14);
                home.Place(home.Units[4], 38, 42);
                home.Place(home.Units[5], 10, 42);
                home.Place(home.Units[6], 50, 10);
                home.Place(home.Units[8], 30, 26);
                home.StepEconomy(15);
                Report("标准基准决策前");
                Assert.That(home.Economy[0].MassStored, Is.GreaterThanOrEqualTo(600));
                Assert.That(home.Economy[0].ActiveExtractors, Is.EqualTo(1));
                var mined = home.Economy[0].TotalMassMined;
                Standard(home);
                home.StepAiFull();
                Report("首笔结算");
                var job = Orders(home).Single(o => o.Kind == WorkKind.CoreSpecialization);
                Assert.That(job.Specialization, Is.EqualTo(AtlasCoreForm.Fortress));
                Assert.That(job.ProducerId, Is.EqualTo(1));
                Assert.That(job.InvestedMass, Is.EqualTo(240d / (30 * MatchState.TickRate)).Within(.00001));
                Assert.That(job.InvestedEnergy, Is.EqualTo(800d / (30 * MatchState.TickRate)).Within(.00001));
                Assert.That(job.CompletedWork, Is.EqualTo(2d / MatchState.TickRate).Within(.00001));
                Assert.That(home.Economy[0].CoreMassGeneration, Is.Zero);
                Assert.That(home.Economy[0].CoreEnergyGeneration, Is.Zero);
                Assert.That(home.Economy[0].EnergyGeneration, Is.GreaterThanOrEqualTo(243));

                // 无工程兵协助，核心每秒完成 2 工作量。首款已计入 30 秒，保留同刻开工的其他订单。
                home.StepEconomy(30 * MatchState.TickRate - 2);
                Report("尾款前一刻");
                var before = Orders(home).Single(o => o.Id == job.Id);
                Assert.That(before.Status, Is.EqualTo(WorkStatus.Active));
                Assert.That(before.CompletedWork, Is.EqualTo(60 - 2d / MatchState.TickRate).Within(.00001));
                home.StepEconomy();
                Report("专精尾款结算");
                var finished = Orders(home).Single(o => o.Id == job.Id);
                Assert.That(finished.Status, Is.EqualTo(WorkStatus.Complete));
                Assert.That(finished.InvestedMass, Is.EqualTo(240));
                Assert.That(finished.InvestedEnergy, Is.EqualTo(800));
                Assert.That(finished.CompletedWork, Is.EqualTo(60));
                Assert.That(home.Economy[0].AnyStallTicks, Is.Zero);
                Assert.That(home.Economy[0].TotalMassMined - mined, Is.EqualTo(120).Within(.001));
                Assert.That(home.Manager.GetComponentData<AtlasBuilding>(home.Units[0]).CoreForm,
                    Is.EqualTo(AtlasCoreForm.Fortress));
            }

            // 侦察车共享目视，轻型坦克从射程外推进。敌席只有一座满血核心。
            using var front = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 4, 7, 175, 113, 111, 111, 111, 111, 111),
                CombatTestWorld.Funded(4, 25, 7, 175)
            }, 32, 16);
            front.Place(front.Units[1], 82, 18);
            for (int i = 2; i <= 6; i++) front.Place(front.Units[i], 66, 14 + 4 * i);
            front.StepEconomy(15);
            Assert.That(front.Manager.GetComponentData<Health>(front.Units[7]).Current, Is.EqualTo(4400));
            Standard(front);
            int focused = 0;
            float advance = 0;
            bool damaged = false;
            for (int i = 0; i < 1800 && !front.State.Finished; i++)
            {
                front.StepAiFull();
                if (front.State.Finished) break;
                int attackers = 0;
                for (int tank = 2; tank <= 6; tank++)
                {
                    var order = front.Manager.GetComponentData<LandOrder>(front.Units[tank]);
                    if (!order.FocusVisibleCore || !order.CorePosition.Equals(front.Pose(7).Position)) continue;
                    attackers++;
                    advance = math.max(advance, front.Pose(tank).Position.x - 66);
                }
                if (attackers >= 2)
                {
                    focused++;
                    if (focused == 1)
                        TestContext.WriteLine($"第 {front.State.Tick} 刻，{attackers} 辆轻型坦克首次共同瞄准核心。");
                }
                var hp = front.Manager.GetComponentData<Health>(front.Units[7]).Current;
                if (!damaged && hp < 4400)
                {
                    damaged = true;
                    TestContext.WriteLine($"第 {front.State.Tick} 刻，敌方核心首次受损，剩余生命 {hp}。");
                }
            }
            TestContext.WriteLine($"第 {front.State.Tick} 刻结束观察，共同瞄准 {focused} 刻，最远推进 {advance:F2}，" +
                $"敌方存活核心 {front.Manager.GetBuffer<SeatState>(front.Match)[1].LiveCores} 座，胜方 {front.State.WinningTeam}。");
            Assert.That(focused, Is.GreaterThan(15));
            Assert.That(advance, Is.GreaterThan(4));
            Assert.That(damaged, Is.True);
            Assert.That(front.Manager.GetBuffer<SeatState>(front.Match)[1].LiveCores, Is.Zero);
            Assert.That(front.State.Finished, Is.True);
            Assert.That(front.State.WinningTeam, Is.Zero);
        }
    }
}

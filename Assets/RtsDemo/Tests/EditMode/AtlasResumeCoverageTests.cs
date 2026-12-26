using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.Simulation.AtlasStrategicCommandKind;

namespace RtsDemo.Tests
{
    public sealed class AtlasResumeCoverageTests
    {
        const int Actor = 2;
        const int ExtraUnit = 6;

        [Test]
        public void ProfileAndPolicyIsolation()
        {
            foreach (var style in new[] { AtlasProfileMode.Standard, AtlasProfileMode.Aggro,
                         AtlasProfileMode.Defense, AtlasProfileMode.Tech })
            {
                CompareSilo(162, style, 17);
                // 让随机模式实际抽到每种原型，尤其是与显式标准模式相同的原型。
                uint seed = Enumerable.Range(1, 256).Select(i => (uint)i)
                    .First(s => AtlasSeatProfile.Resolve(s, 0).Archetype == style);
                CompareSilo(162, AtlasProfileMode.Seeded, seed);
            }

            CheckTakeover("单厂生产", ai => ai.SetProductionPolicy(0, 2, new AtlasProductionTeacher()));
            CheckTakeover("排产等待", ai => ai.SetProductionSchedule(0, (lines, available) => (0u, (ushort)0)));
            CheckTakeover("维持产线", ai => ai.SetLineDecision(0, line => (AtlasLineAction.Keep, (ushort)0)));
            CheckTakeover("维持基地", ai => ai.SetBaseDecision(0, view => new AtlasBaseChoice(AtlasBaseAction.Hold)));
            CheckTakeover("巨像指挥", ai => ai.SetColossusPolicy(0, new RallyPolicy()));
            CheckTakeover("经济维持原状", ai => ai.SetEconomyDecision(0, view => 0), false);
        }

        sealed class RallyPolicy : IAtlasColossusPolicy
        {
            public IReadOnlyList<AtlasColossusOrder> Headquarters(AtlasColossusView view) =>
                new[] { new AtlasColossusOrder(view, new int2(2, 3)) };
        }

        static void CheckTakeover(string name, Action<StrategicAiSystem> bind, bool tankRequest = true)
        {
            using var w = Setup(162);
            StartSilo(w);
            Stall(w);
            bind(w.Ai);
            Decide(w, name, tankRequest);
            Assert.That(Commands(w).Length, Is.Zero);
            SettleSilo(w, false);
        }

        [Test]
        public void StrategicWorkParticipation()
        {
            CompareSilo(163, AtlasProfileMode.Standard, 17);
            foreach (ushort id in new ushort[] { 162, 163 })
            {
                using (var idle = Setup(id))
                {
                    Stall(idle);
                    Decide(idle, "空闲设施");
                    Assert.That(Commands(idle).Length, Is.Zero);
                    SettleTankOnly(idle);
                    Assert.That(Read<AtlasMissileSiloState>(idle).ProducingMissile, Is.False);
                }
                foreach (var kind in new[] { PauseStrategicWork, CancelProduction })
                {
                    using var w = Setup(id);
                    StartSilo(w);
                    Stall(w);
                    var before = SiloPayment(w);
                    Pending(w, kind);
                    SettleTankOnly(w);
                    var silo = Read<AtlasMissileSiloState>(w);
                    Assert.That(silo.ProducingMissile, Is.EqualTo(kind == PauseStrategicWork));
                    Assert.That(silo.Paused, Is.EqualTo(kind == PauseStrategicWork));
                    Assert.That(SiloPayment(w), Is.EqualTo(kind == PauseStrategicWork ? before : float3.zero));
                }
            }

            // 盟席在生产，甲队 S1 的复工不得替甲队 S2 操作，也不能把盟席负荷算入本席。
            using var allied = Setup(162, ally: true);
            const int other = 8;
            Commands(allied).Add(new AtlasStrategicCommand
            {
                SeatIndex = 1, ActorSimId = Id(allied, other), Kind = ProduceMissile
            });
            StartSilo(allied, pendingAlly: true);
            Stall(allied);
            Assert.That(Read<AtlasMissileSiloState>(allied, other).ProductionProgress, Is.Positive);
            Decide(allied, "盟席隔离");
            ExpectCommand(allied, ProduceMissile, true);
            SettleSilo(allied, true);
        }

        static void CompareSilo(ushort id, AtlasProfileMode mode, uint seed)
        {
            using var actual = Setup(id, mode, seed);
            StartSilo(actual);
            Stall(actual);
            Decide(actual, "原始决策");
            ExpectCommand(actual, ProduceMissile, true);
            var initial = (Tank(actual), SiloPayment(actual), actual.Economy[0].MassStored,
                actual.Economy[0].EnergyStored, actual.Orders[0].ResumeRequested);
            var resumed = SettleSilo(actual, true);

            // 只对同一基准亲自启动、持续在制且没有冲突命令的导弹井做机制对照。
            // 这不表示该风格应当优先制弹，更不替接管策略或玩家下令。
            using var control = Setup(id, mode, seed);
            StartSilo(control);
            Stall(control);
            Decide(control, "仅移除制弹复工请求");
            ExpectCommand(control, ProduceMissile, true);
            Assert.That((Tank(control), SiloPayment(control), control.Economy[0].MassStored,
                control.Economy[0].EnergyStored, control.Orders[0].ResumeRequested), Is.EqualTo(initial));
            Commands(control).ElementAt(0).ResumeRequested = false;
            var paid = SettleSilo(control, false);
            Assert.That(resumed.MassDemand, Is.EqualTo(paid.MassDemand));
            Assert.That(resumed.PendingRecoveryEnergyDemand, Is.EqualTo(paid.PendingRecoveryEnergyDemand));
            Assert.That(resumed.EnergySpent, Is.GreaterThan(paid.EnergySpent));
        }

        static void StartSilo(CombatTestWorld w, bool pendingAlly = false)
        {
            Assert.That(Read<AtlasMissileSiloState>(w).ProducingMissile, Is.False);
            w.Ai.Update();
            ExpectCommand(w, ProduceMissile, false, pendingAlly ? 2 : 1);
            w.StepEconomy();
            var silo = Read<AtlasMissileSiloState>(w);
            TestContext.WriteLine($"基准新开制弹任务，未请求复工。首刻物质、能量和进度 {SiloPayment(w)}。");
            Assert.That(silo.ProducingMissile, Is.True);
            Assert.That(math.all(SiloPayment(w) > 0), Is.True);
        }

        static float3 SiloPayment(CombatTestWorld w)
        {
            var silo = Read<AtlasMissileSiloState>(w);
            return new float3(silo.InvestedMass, silo.InvestedEnergy, silo.ProductionProgress);
        }

        static SeatEconomy SettleSilo(CombatTestWorld w, bool selected)
        {
            var silo = Read<AtlasMissileSiloState>(w);
            Assert.That(silo.ProducingMissile, Is.True);
            Assert.That(silo.Paused || silo.ResumeRequested, Is.False);
            var before = SiloPayment(w);
            var tank = Tank(w);
            var stalled = w.Economy[0];
            w.StepEconomy();
            var delta = SiloPayment(w) - before;
            TestContext.WriteLine($"结算时制弹复工请求 {selected}，制弹物质、能量和进度增量 {delta}。");
            if (selected) Assert.That(math.all(delta > 0), Is.True);
            else Assert.That(delta, Is.EqualTo(float3.zero));
            Assert.That(Read<AtlasMissileSiloState>(w).ResumeRequested, Is.False);
            CheckPayment(w, tank, stalled, selected, delta.xy);
            float rate = Read<UnitIdentity>(w).UnitId == 162 ? 600f / 45f : 10800f / 150f;
            Assert.That(w.Economy[0].MassDemand, Is.EqualTo(12f + rate).Within(.001));
            return w.Economy[0];
        }

        [Test]
        public void SubmarineParticipation()
        {
            // 指挥层没有发起潜艇改装或制弹的路径。只给出既有工作，不推定玩家愿意复工。
            foreach (bool refit in new[] { true, false })
            foreach (var action in new[] { AtlasStrategicCommandKind.None, PauseStrategicWork,
                         refit ? CancelSubRefit : CancelProduction })
            {
                using var w = Setup(120, naval: refit);
                if (refit)
                {
                    var identity = Read<UnitIdentity>(w, ExtraUnit);
                    identity.Tier = TechTier.T3;
                    w.Manager.SetComponentData(w.Units[ExtraUnit], identity);
                    w.Manager.SetComponentData(w.Units[ExtraUnit], new UniversalFactoryState
                    {
                        BaseTier = TechTier.T3, ActiveModule = FactoryModuleKind.Naval
                    });
                }
                else
                {
                    var sub = Read<AtlasSubmarineStrategicState>(w);
                    sub.RefitUnlocked = true;
                    w.Manager.SetComponentData(w.Units[Actor], sub);
                }
                var task = refit ? StartSubRefit : ProduceMissile;
                Commands(w).Add(new AtlasStrategicCommand { ActorSimId = Id(w), Kind = task });
                Stall(w);
                var before = SubPayment(w, refit);
                Assert.That(math.all(before > 0), Is.True);
                var state = Read<AtlasSubmarineStrategicState>(w);
                Assert.That(refit ? state.Refitting : state.ProducingMissile, Is.True);
                Assert.That(state.RefitPaused || state.ProductionPaused || state.ResumeRequested, Is.False);
                TestContext.WriteLine($"T3 核潜艇（120）已有 {task}，累计投入物质、能量和进度 {before}。");
                if (action == AtlasStrategicCommandKind.None)
                {
                    Decide(w, "潜艇未选中");
                    Assert.That(Commands(w).Length, Is.Zero);
                    var tank = Tank(w);
                    var stalled = w.Economy[0];
                    w.StepEconomy();
                    CheckPayment(w, tank, stalled, false, float2.zero);
                    Assert.That(w.Economy[0].MassDemand, Is.EqualTo(12f + (refit ? 92f : 72f)).Within(.001));
                }
                else
                {
                    Pending(w, action);
                    SettleTankOnly(w);
                }
                var after = Read<AtlasSubmarineStrategicState>(w);
                var payment = SubPayment(w, refit);
                TestContext.WriteLine($"潜艇结算后物质、能量和进度 {payment}，增量 {payment - before}。");
                bool cancelled = action == CancelProduction || action == CancelSubRefit;
                Assert.That(refit ? after.RefitPaused : after.ProductionPaused, Is.EqualTo(action == PauseStrategicWork));
                Assert.That(refit ? after.Refitting : after.ProducingMissile, Is.EqualTo(!cancelled));
                Assert.That(payment, Is.EqualTo(cancelled ? float3.zero : before));
            }

            // 没有三级海军产线，也未解锁制弹，两种新任务均不应参与报价。
            using var locked = Setup(120);
            Stall(locked);
            foreach (var kind in new[] { StartSubRefit, ProduceMissile })
                Commands(locked).Add(new AtlasStrategicCommand { ActorSimId = Id(locked), Kind = kind });
            Decide(locked, "潜艇缺少开工条件");
            Assert.That(Commands(locked).Length, Is.EqualTo(2));
            SettleTankOnly(locked);
            var final = Read<AtlasSubmarineStrategicState>(locked);
            Assert.That(final.Refitting || final.ProducingMissile, Is.False);
        }

        static float3 SubPayment(CombatTestWorld w, bool refit)
        {
            var sub = Read<AtlasSubmarineStrategicState>(w);
            return refit ? new float3(sub.RefitInvestedMass, sub.RefitInvestedEnergy, sub.RefitProgress)
                : new float3(sub.InvestedMass, sub.InvestedEnergy, sub.ProductionProgress);
        }

        [Test]
        public void CarrierRepairParticipation()
        {
            // 维修没有独立复工命令。满血和强制出动只验证何时不再报价，不作为补传。
            foreach (var (scenario, damaged, launch, foreign) in new[]
            {
                ("受损停靠", true, false, false), ("满血停靠", false, false, false),
                ("本席强制出动", true, true, false), ("对方越权出动", true, false, true)
            })
            {
                using var w = Setup(143);
                float start = Read<Health>(w, ExtraUnit).Current;
                if (damaged)
                {
                    start *= .5f;
                    w.Manager.SetComponentData(w.Units[ExtraUnit], new Health { Current = start });
                }
                w.Manager.GetBuffer<AtlasHandoverCommand>(w.Match).Add(new AtlasHandoverCommand
                {
                    Kind = AtlasHandoverKind.Embark, HostSimId = Id(w), PassengerSimId = Id(w, ExtraUnit)
                });
                w.Step();
                w.StepEconomy();
                float hp = Read<Health>(w, ExtraUnit).Current;
                TestContext.WriteLine($"T2 航母（143）上 T2 战斗机（131）{scenario}，生命值 {start:R} → {hp:R}，" +
                    $"该刻全席物质、能量实付 {w.Economy[0].MassSpent:R}、{w.Economy[0].EnergySpent:R}。");
                Assert.That(hp > start, Is.EqualTo(damaged));
                Stall(w);
                Assert.That(Read<EmbarkedState>(w, ExtraUnit).HostSimId, Is.EqualTo(Id(w)));
                float before = Read<Health>(w, ExtraUnit).Current;
                if (launch || foreign)
                    w.Manager.GetBuffer<AtlasCarrierCommand>(w.Match).Add(new AtlasCarrierCommand
                    {
                        Kind = AtlasCarrierCommandKind.ForceLaunch, SeatIndex = (byte)(foreign ? 4 : 0),
                        CarrierSimId = Id(w), AircraftSimId = Id(w, ExtraUnit)
                    });
                Decide(w, scenario);
                Assert.That(w.Manager.GetBuffer<AtlasCarrierCommand>(w.Match).Length,
                    Is.EqualTo(launch || foreign ? 1 : 0));
                Assert.That(Commands(w).Length, Is.Zero);
                var stalled = w.Economy[0];
                var tank = Tank(w);
                w.StepEconomy();
                float after = Read<Health>(w, ExtraUnit).Current;
                TestContext.WriteLine($"维修没有复工命令。结算前后生命值 {before:R} → {after:R}。");
                Assert.That(after, Is.EqualTo(before));
                bool repair = damaged && !launch;
                CheckPayment(w, tank, stalled, !repair, float2.zero);
                Assert.That(w.Economy[0].MassDemand, Is.EqualTo(repair ? 17f : 12f).Within(.001));
            }
        }

        static CombatTestWorld SubmarineWorld(SeatSetup[] seats)
        {
            // 简化地图的海床仅深 3，T3 核潜艇（120）出生至少需要 10。
            // 使用默认深水（14），保留原海岸线。海军母厂中心在 (46, 54)，右缘贴着 x = 48 的水域。
            var cells = new MapCell[32 * 20];
            for (int i = 0; i < cells.Length; i++)
                cells[i] = new MapCell((i % 32) is >= 12 and <= 23 ? ElevationTier.Seabed : ElevationTier.Plains);
            var map = new MapBlueprint(new int2(32, 20), 4, MapElevations.Default, MapSymmetry.MirrorX,
                cells, Array.Empty<int2>());
            return new CombatTestWorld(map, new MatchSetup { Seats = seats }, unit =>
            {
                if (unit.UnitId == 120) unit.Combat.MoveSpeed = 0;
            });
        }

        static CombatTestWorld Setup(ushort id, AtlasProfileMode mode = AtlasProfileMode.Standard,
            uint seed = 17, bool ally = false, bool naval = false)
        {
            // 生产线远离发电厂。两座发电厂和物质仓库让核弹也能满足基准自主开工条件。
            var roster = new List<ushort> { 175, 108, id, 171, 171, 172 };
            if (id == 162 || id == 163) roster.Add(106);
            if (id == 143) roster.Add(131);
            if (naval) roster.Add(108);
            var home = CombatTestWorld.Funded(0, 2, 3, roster.ToArray());
            var enemy = CombatTestWorld.Funded(4, 29, 3, 175);
            var seats = ally ? new[] { home, CombatTestWorld.Funded(1, 2, 16, 175, 162, 171),
                enemy, CombatTestWorld.Funded(5, 29, 16, 175) } : new[] { home, enemy };
            var w = id == 120 ? SubmarineWorld(seats) : new CombatTestWorld(seats, 32, 20,
                (x, z) => new MapCell(x >= 12 && x <= 23 ? ElevationTier.Seabed : ElevationTier.Plains),
                unit =>
                {
                    // 固定海上位置，避免机动让潜艇自动暂停或舰载机自行飞离。
                    if (unit.UnitId is 120 or 143 or 131) unit.Combat.MoveSpeed = 0;
                });
            w.Place(w.Units[1], 22, 14);
            w.Place(w.Units[Actor], id is 120 or 143 ? 70 : 22, 34);
            w.Place(w.Units[3], 38, 22);
            w.Place(w.Units[4], 38, 38);
            w.Place(w.Units[5], 10, 30);
            if (id == 143) w.Place(w.Units[ExtraUnit], 70, 30);
            if (naval) w.Place(w.Units[ExtraUnit], 46, 54);
            if (id == 162 || id == 163) w.Place(w.Units[6], 10, 46);

            // 雷达专精排除核心补员和物质产出，停工后只能靠库存与主动请求复工。
            var core = Read<AtlasBuilding>(w, 0);
            core.CoreForm = AtlasCoreForm.Radar;
            var cost = AtlasBuilding.SpecializationCost(core.CoreForm, Read<UnitIdentity>(w, 0).Tier);
            core.Mass += cost.x;
            core.Energy += cost.y;
            core.Work += cost.z;
            w.Manager.SetComponentData(w.Units[0], core);
            w.Manager.AddComponentData(w.Units[0], new EnergyConsumer { Suspended = true });
            w.EnableAi(seed, 0);
            var policy = new AtlasProfilePolicy { DefaultMode = AtlasProfileMode.Standard };
            policy.SetSeatMode(0, mode);
            w.Manager.AddComponentData(w.Match, policy);
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = Id(w, 1), TargetUnitId = 111, TargetModule = FactoryModuleKind.Land,
                NewOrderId = 1, ExitPosition = new float2(28, 14)
            });
            w.StepEconomy(15);
            Fill(w);
            string name = id switch
            {
                162 => "T2 战术导弹井（162）", 163 => "T3 战略核弹井（163）",
                120 => "T3 核潜艇（120）", _ => "T2 航母（143）"
            };
            TestContext.WriteLine($"甲队 S1，模式 {mode}，种子 {seed}，{name}。");
            return w;
        }

        static void Fill(CombatTestWorld w)
        {
            var seat = w.Economy[0];
            seat.MassStored = seat.MassStorageCap;
            seat.EnergyStored = seat.EnergyStorageCap;
            w.Economy.ElementAt(0) = seat;
        }

        static void Stall(CombatTestWorld w)
        {
            w.StepEconomy(29 - (int)w.State.Tick);
            w.Economy.ElementAt(0).MassStored = 0;
            w.StepEconomy();
            Fill(w);
            var e = w.Economy[0];
            Assert.That(w.State.Tick, Is.EqualTo(30));
            Assert.That(e.MassStalled, Is.True);
            Assert.That(e.EnergyStalled, Is.False);
            Assert.That(e.MassSpent, Is.Zero);
            Assert.That(e.MassGeneration, Is.LessThan(e.MassDemand));
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            Assert.That(w.Orders[0].ResumeRequested, Is.False);
            Assert.That(math.all(Tank(w) > 0), Is.True);
            Assert.That(Commands(w).Length, Is.Zero);
        }

        static void Decide(CombatTestWorld w, string scenario, bool tankRequest = true)
        {
            w.Ai.Update();
            var maps = (Dictionary<byte, StrategicInfluenceMap>)typeof(StrategicAiSystem)
                .GetField("maps", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(w.Ai);
            var mode = w.Manager.GetComponentData<AtlasProfilePolicy>(w.Match).GetMode(0);
            var seed = w.Manager.GetComponentData<StrategicAiSeed>(w.Match).Value;
            var style = maps[0].AtlasProfile.Archetype;
            var seat = w.Economy[0];
            TestContext.WriteLine($"{scenario}，第 {w.State.Tick} 刻，实际原型 {style}，" +
                $"物质和能量库存 {seat.MassStored:R}、{seat.EnergyStored:R}，" +
                $"停工需求 {seat.MassDemand:R}、{seat.PendingRecoveryEnergyDemand:R}，" +
                $"T1 轻型坦克（111）请求复工 {w.Orders[0].ResumeRequested}，战略命令 {Commands(w).Length} 条。");
            foreach (var cmd in Commands(w))
                TestContext.WriteLine($"席位索引 {cmd.SeatIndex}，执行者 {cmd.ActorSimId}，{cmd.Kind}，请求复工 {cmd.ResumeRequested}。");
            foreach (var cmd in w.Manager.GetBuffer<AtlasCarrierCommand>(w.Match))
                TestContext.WriteLine($"席位索引 {cmd.SeatIndex}，航母 {cmd.CarrierSimId}，舰载机 {cmd.AircraftSimId}，{cmd.Kind}。");
            Assert.That(maps[0].HasAtlasProfile, Is.True);
            Assert.That(style, Is.EqualTo(AtlasSeatProfile.Resolve(seed, 0, mode).Archetype));
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            Assert.That(w.Orders[0].ResumeRequested, Is.EqualTo(tankRequest));
            Assert.That(w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Length, Is.Zero);
        }

        static void Pending(CombatTestWorld w, AtlasStrategicCommandKind kind)
        {
            Commands(w).Add(new AtlasStrategicCommand { ActorSimId = Id(w), Kind = kind });
            Decide(w, "已有命令");
            ExpectCommand(w, kind, false);
        }

        static void ExpectCommand(CombatTestWorld w, AtlasStrategicCommandKind kind, bool resume, int count = 1)
        {
            var commands = Commands(w);
            Assert.That(commands.Length, Is.EqualTo(count));
            var cmd = commands[count - 1];
            Assert.That(cmd.ActorSimId, Is.EqualTo(Id(w)));
            Assert.That(cmd.SeatIndex, Is.Zero);
            Assert.That(cmd.Kind, Is.EqualTo(kind));
            Assert.That(cmd.ResumeRequested, Is.EqualTo(resume));
        }

        static void SettleTankOnly(CombatTestWorld w)
        {
            var tank = Tank(w);
            var stalled = w.Economy[0];
            w.StepEconomy();
            CheckPayment(w, tank, stalled, true, float2.zero);
            Assert.That(w.Economy[0].MassDemand, Is.EqualTo(12f).Within(.001));
        }

        static float3 Tank(CombatTestWorld w)
        {
            var order = w.Orders[0];
            Assert.That(order.Id, Is.EqualTo(1));
            Assert.That(order.UnitId, Is.EqualTo(111));
            Assert.That(order.Status, Is.EqualTo(WorkStatus.Active));
            return new float3(order.InvestedMass, order.InvestedEnergy, order.Progress);
        }

        static void CheckPayment(CombatTestWorld w, float3 before, SeatEconomy stalled, bool resumed, float2 extra)
        {
            var paid = w.Economy[0];
            var delta = Tank(w) - before;
            TestContext.WriteLine($"结算后物质停工 {paid.MassStalled}，每秒物质、能量复工需求 " +
                $"{paid.MassDemand:R}、{paid.PendingRecoveryEnergyDemand:R}，实付 {paid.MassSpent:R}、{paid.EnergySpent:R}，" +
                $"停工时基础用电实付 {stalled.EnergySpent:R}，坦克物质、能量和进度增量 {delta}。");
            Assert.That(paid.MassStalled, Is.EqualTo(!resumed));
            Assert.That(w.Orders[0].ResumeRequested, Is.False);
            if (resumed) Assert.That(math.all(delta > 0), Is.True);
            else Assert.That(delta, Is.EqualTo(float3.zero));
            Assert.That(paid.MassSpent, Is.EqualTo(delta.x + extra.x).Within(.0001));
            Assert.That(paid.EnergySpent - stalled.EnergySpent, Is.EqualTo(delta.y + extra.y).Within(.0001));
        }

        static DynamicBuffer<AtlasStrategicCommand> Commands(CombatTestWorld w) =>
            w.Manager.GetBuffer<AtlasStrategicCommand>(w.Match);

        static uint Id(CombatTestWorld w, int index = Actor) => Read<SimId>(w, index).Value;

        static T Read<T>(CombatTestWorld w, int index = Actor) where T : unmanaged, IComponentData =>
            w.Manager.GetComponentData<T>(w.Units[index]);
    }
}

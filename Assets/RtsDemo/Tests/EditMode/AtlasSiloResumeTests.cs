using System;
using System.Collections.Generic;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.AI.AtlasProfileMode;
using static RtsDemo.Simulation.AtlasStrategicCommandKind;

namespace RtsDemo.Tests
{
    public sealed class AtlasSiloResumeTests
    {
        const ushort Tactical = AtlasStrategicRules.TacticalMissileSiloId;
        const ushort Nuclear = AtlasStrategicRules.StrategicNuclearSiloId;
        const int Silo = 2;
        const int AllySilo = 8;

        static readonly (AtlasProfileMode style, uint seed)[] Draws =
        {
            (Standard, 5u), (Aggro, 2u), (Defense, 1u), (Tech, 3u)
        };

        [Test]
        public void ExplicitProfilesAndSeededResumePaidTacticalWork()
        {
            foreach (var (style, seed) in Draws)
            {
                Assert.That(AtlasSeatProfile.Resolve(seed, 0).Archetype, Is.EqualTo(style));
                CheckSettlement(Tactical, style, 17, true);
                CheckSettlement(Tactical, Seeded, seed, true);
            }
        }

        [Test]
        public void OnlyExplicitStandardResumesPaidNuclearWork()
        {
            CheckSettlement(Nuclear, Standard, 17, true);
            Assert.That(AtlasSeatProfile.Resolve(5, 0).Archetype, Is.EqualTo(Standard));
            CheckSettlement(Nuclear, Seeded, 5, false);
        }

        [Test]
        public void AbsentProfileAndUnverifiedCombinationsStayUnchanged()
        {
            CheckSettlement(Tactical, null, 5, false);
            CheckSettlement(Nuclear, null, 5, false);
            foreach (var (style, seed) in Draws)
            {
                if (style == Standard) continue;
                CheckSettlement(Nuclear, style, 17, false);
                CheckSettlement(Nuclear, Seeded, seed, false);
            }
        }

        static void CheckSettlement(ushort id, AtlasProfileMode? mode, uint seed, bool resume)
        {
            using var w = Create(id, mode, seed);
            StartAndStall(w);
            Assert.That(w.Manager.HasComponent<AtlasProfilePolicy>(w.Match), Is.EqualTo(mode.HasValue));
            var tank = TankPayment(w);
            var missile = MissilePayment(w);
            var stalled = w.Economy[0];
            Assert.That(stalled.MassDemand, Is.EqualTo(id == Tactical ? 12f + 600f / 45f : 84f).Within(.001));
            Assert.That(stalled.PendingRecoveryEnergyDemand, Is.EqualTo(id == Tactical ? 108f : 348f).Within(.001));

            w.Ai.Update();
            Assert.That(w.Orders[0].ResumeRequested, Is.True);
            Assert.That(Read<AtlasMissileSiloState>(w).ResumeRequested, Is.False);
            if (resume) ExpectProduce(w, true);
            else Assert.That(Commands(w).Length, Is.Zero);
            w.StepEconomy();

            var paid = w.Economy[0];
            var factoryDelta = TankPayment(w) - tank;
            var siloDelta = MissilePayment(w) - missile;
            Assert.That(paid.MassStalled, Is.EqualTo(!resume));
            Assert.That(w.Orders[0].ResumeRequested || Read<AtlasMissileSiloState>(w).ResumeRequested, Is.False);
            if (resume)
            {
                Assert.That(math.cmin(factoryDelta), Is.Positive);
                Assert.That(math.cmin(siloDelta), Is.Positive);
            }
            else
            {
                Assert.That(factoryDelta, Is.EqualTo(float3.zero));
                Assert.That(siloDelta, Is.EqualTo(float3.zero));
            }
            Assert.That(paid.MassSpent, Is.EqualTo(factoryDelta.x + siloDelta.x).Within(.0001));
            Assert.That(paid.EnergySpent - stalled.EnergySpent, Is.EqualTo(factoryDelta.y + siloDelta.y).Within(.0001));
        }

        sealed class RallyPolicy : IAtlasColossusPolicy
        {
            public IReadOnlyList<AtlasColossusOrder> Headquarters(AtlasColossusView view) =>
                new[] { new AtlasColossusOrder(view, new int2(2, 3)) };
        }

        [Test]
        public void ExistingCommandsAndPolicyTakeoverPreventForwarding()
        {
            foreach (var kind in new[] { PauseStrategicWork, CancelProduction, ProduceMissile })
            {
                using var w = Create(Nuclear, Standard);
                StartAndStall(w);
                var pending = new AtlasStrategicCommand { ActorSimId = Id(w, Silo), Kind = kind };
                Commands(w).Add(pending);
                var before = MissilePayment(w);
                w.Ai.Update();
                Assert.That(w.Orders[0].ResumeRequested, Is.True);
                Assert.That(Commands(w).Length, Is.EqualTo(1));
                Assert.That(Commands(w)[0], Is.EqualTo(pending));
                w.StepEconomy();
                var after = Read<AtlasMissileSiloState>(w);
                Assert.That(after.Paused, Is.EqualTo(kind == PauseStrategicWork));
                Assert.That(after.ProducingMissile, Is.EqualTo(kind != CancelProduction));
                Assert.That(MissilePayment(w), Is.EqualTo(kind == CancelProduction ? float3.zero : before));
            }

            CheckTakeover(ai => ai.SetProductionPolicy(0, 2, new AtlasProductionTeacher()));
            CheckTakeover(ai => ai.SetProductionSchedule(0, (lines, available) => default));
            CheckTakeover(ai => ai.SetLineDecision(0, line => (AtlasLineAction.Keep, (ushort)0)));
            CheckTakeover(ai => ai.SetBaseDecision(0, view => new AtlasBaseChoice(AtlasBaseAction.Hold)));
            CheckTakeover(ai => ai.SetColossusPolicy(0, new RallyPolicy()));
            CheckTakeover(ai => ai.SetEconomyDecision(0, view => 0), false);
        }

        static void CheckTakeover(Action<StrategicAiSystem> bind, bool tankRequest = true)
        {
            using var w = Create(Tactical, Aggro);
            StartAndStall(w);
            bind(w.Ai);
            var before = MissilePayment(w);
            w.Ai.Update();
            Assert.That(w.Orders[0].ResumeRequested, Is.EqualTo(tankRequest));
            Assert.That(Commands(w).Length, Is.Zero);
            Assert.That(Read<AtlasMissileSiloState>(w).ResumeRequested, Is.False);
            w.StepEconomy();
            Assert.That(w.Economy[0].MassStalled, Is.True);
            Assert.That(MissilePayment(w), Is.EqualTo(before));
        }

        [Test]
        public void ForeignPausedOrUnpoweredSilosCannotBeResumed()
        {
            using (var w = Create(Tactical, Defense, ally: true))
            {
                StartAndStall(w, ally: true);
                var foreign = Read<AtlasMissileSiloState>(w, AllySilo);
                Assert.That(foreign.ProducingMissile, Is.True);
                Assert.That(foreign.ProductionProgress, Is.Positive);
                w.Ai.Update();
                ExpectProduce(w, true);
                Assert.That(Read<AtlasMissileSiloState>(w, AllySilo), Is.EqualTo(foreign));
            }

            using (var w = Create(Nuclear, Standard))
            {
                StartAndStall(w);
                var state = Read<AtlasMissileSiloState>(w);
                state.Paused = true;
                w.Manager.SetComponentData(w.Units[Silo], state);
                ExpectNoForwarding(w);
                Assert.That(Read<AtlasMissileSiloState>(w).Paused, Is.True);
            }

            using (var w = Create(Tactical, Tech))
            {
                StartAndStall(w);
                var power = Read<EnergyConsumer>(w);
                power.Suspended = true;
                w.Manager.SetComponentData(w.Units[Silo], power);
                ExpectNoForwarding(w);
            }
        }

        static void ExpectNoForwarding(CombatTestWorld w)
        {
            var before = MissilePayment(w);
            var power = Read<EnergyConsumer>(w);
            w.Ai.Update();
            Assert.That(Read<EnergyConsumer>(w).Suspended, Is.EqualTo(power.Suspended));
            Assert.That(w.Orders[0].ResumeRequested, Is.True);
            Assert.That(Commands(w).Length, Is.Zero);
            Assert.That(Read<AtlasMissileSiloState>(w).ResumeRequested, Is.False);
            w.StepEconomy();
            Assert.That(MissilePayment(w), Is.EqualTo(before));
        }

        static CombatTestWorld Create(ushort id, AtlasProfileMode? mode, uint seed = 17, bool ally = false)
        {
            var name = id == Tactical ? "T2 战术导弹井（162）" : "T3 战略核弹井（163）";
            TestContext.WriteLine($"{name}，模式 {mode?.ToString() ?? "未配置"}，种子 {seed}。");
            var home = CombatTestWorld.Funded(0, 2, 3, 175, 108, id, 171, 171, 172, 106);
            var enemy = CombatTestWorld.Funded(4, 29, 3, 175);
            var seats = ally ? new[] { home, CombatTestWorld.Funded(1, 2, 16, 175, Tactical, 171),
                enemy, CombatTestWorld.Funded(5, 29, 16, 175) } : new[] { home, enemy };
            var w = new CombatTestWorld(seats, 32, 20,
                (x, z) => new MapCell(x >= 12 && x <= 23 ? ElevationTier.Seabed : ElevationTier.Plains));
            w.Place(w.Units[1], 22, 14);
            w.Place(w.Units[Silo], 22, 34);
            w.Place(w.Units[3], 38, 22);
            w.Place(w.Units[4], 38, 38);
            w.Place(w.Units[5], 10, 30);
            w.Place(w.Units[6], 10, 46);

            // 核心转为雷达，避免补员或物质产出干扰母厂与导弹井的共同停工。
            var core = Read<AtlasBuilding>(w, 0);
            core.CoreForm = AtlasCoreForm.Radar;
            var cost = AtlasBuilding.SpecializationCost(core.CoreForm, Read<UnitIdentity>(w, 0).Tier);
            core.Mass += cost.x;
            core.Energy += cost.y;
            core.Work += cost.z;
            w.Manager.SetComponentData(w.Units[0], core);
            w.Manager.AddComponentData(w.Units[0], new EnergyConsumer { Suspended = true });
            w.EnableAi(seed, 0);
            if (mode.HasValue)
            {
                var policy = new AtlasProfilePolicy { DefaultMode = Standard };
                policy.SetSeatMode(0, mode.Value);
                w.Manager.AddComponentData(w.Match, policy);
            }
            w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = Id(w, 1), TargetUnitId = 111, TargetModule = FactoryModuleKind.Land,
                NewOrderId = 1, ExitPosition = new float2(28, 14)
            });
            return w;
        }

        static void StartAndStall(CombatTestWorld w, bool ally = false)
        {
            w.StepEconomy(15);
            Fill(w);
            if (ally)
                Commands(w).Add(new AtlasStrategicCommand
                {
                    ActorSimId = Id(w, AllySilo), SeatIndex = 1, Kind = ProduceMissile
                });
            w.Ai.Update();
            ExpectProduce(w, false, ally ? 2 : 1);
            w.StepEconomy(14);
            w.Economy.ElementAt(0).MassStored = 0;
            w.StepEconomy();
            Fill(w);
            Assert.That(w.State.Tick, Is.EqualTo(30));
            Assert.That(w.Economy[0].MassStalled, Is.True);
            Assert.That(w.Economy[0].EnergyStalled, Is.False);
            Assert.That(w.Economy[0].MassSpent, Is.Zero);
            Assert.That(w.Orders.Length, Is.EqualTo(1));
            Assert.That(w.Orders[0].ResumeRequested, Is.False);
            var silo = Read<AtlasMissileSiloState>(w);
            Assert.That(silo.ProducingMissile, Is.True);
            Assert.That(silo.Paused || silo.ResumeRequested, Is.False);
            Assert.That(math.cmin(MissilePayment(w)), Is.Positive);
            Assert.That(math.cmin(TankPayment(w)), Is.Positive);
            Assert.That(Commands(w).Length, Is.Zero);
        }

        static void Fill(CombatTestWorld w)
        {
            var seat = w.Economy[0];
            seat.MassStored = seat.MassStorageCap;
            seat.EnergyStored = seat.EnergyStorageCap;
            w.Economy.ElementAt(0) = seat;
        }

        static void ExpectProduce(CombatTestWorld w, bool resume, int count = 1)
        {
            var commands = Commands(w);
            Assert.That(commands.Length, Is.EqualTo(count));
            var command = commands[count - 1];
            Assert.That(command.SeatIndex, Is.Zero);
            Assert.That(command.ActorSimId, Is.EqualTo(Id(w, Silo)));
            Assert.That(command.Kind, Is.EqualTo(ProduceMissile));
            Assert.That(command.ResumeRequested, Is.EqualTo(resume));
        }

        static float3 TankPayment(CombatTestWorld w)
        {
            var tank = w.Orders[0];
            Assert.That(tank.UnitId, Is.EqualTo(111));
            Assert.That(tank.Status, Is.EqualTo(WorkStatus.Active));
            return new float3(tank.InvestedMass, tank.InvestedEnergy, tank.Progress);
        }

        static float3 MissilePayment(CombatTestWorld w)
        {
            var state = Read<AtlasMissileSiloState>(w);
            return new float3(state.InvestedMass, state.InvestedEnergy, state.ProductionProgress);
        }

        static DynamicBuffer<AtlasStrategicCommand> Commands(CombatTestWorld w) =>
            w.Manager.GetBuffer<AtlasStrategicCommand>(w.Match);

        static uint Id(CombatTestWorld w, int index) => Read<SimId>(w, index).Value;

        static T Read<T>(CombatTestWorld w, int index = Silo) where T : unmanaged, IComponentData =>
            w.Manager.GetComponentData<T>(w.Units[index]);
    }
}

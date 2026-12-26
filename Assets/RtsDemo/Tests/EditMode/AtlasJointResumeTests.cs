using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public sealed class AtlasJointResumeTests
    {
        [Test]
        public void CompareMissingAndForwardedRequest()
        {
            var missing = Settle(false);
            var forwarded = Settle(true);
            Assert.That(forwarded.requested, Is.EqualTo(missing.requested), "两次决策的原始制弹请求应相同");
            Assert.That(forwarded.seat.MassDemand, Is.EqualTo(missing.seat.MassDemand));
            Assert.That(forwarded.seat.PendingRecoveryEnergyDemand, Is.EqualTo(missing.seat.PendingRecoveryEnergyDemand));

            Assert.That(missing.seat.MassStalled, Is.True);
            Assert.That(missing.seat.MassSpent, Is.Zero);
            Assert.That(missing.factory, Is.EqualTo(float3.zero));
            Assert.That(missing.silo, Is.EqualTo(float3.zero));

            Assert.That(forwarded.seat.MassStalled, Is.False);
            Assert.That(math.cmin(forwarded.factory), Is.Positive, "坦克的物质投入、能量投入和进度都应增加");
            Assert.That(math.cmin(forwarded.silo), Is.Positive, "制弹的物质投入、能量投入和进度都应增加");
            Assert.That(forwarded.seat.MassSpent,
                Is.EqualTo(forwarded.factory.x + forwarded.silo.x).Within(1e-5));
            // 两组都要支付基础用电，仅比较两项工作多付的能量。
            Assert.That(forwarded.seat.EnergySpent - missing.seat.EnergySpent,
                Is.EqualTo(forwarded.factory.y + forwarded.silo.y).Within(1e-4));
        }

        [Test]
        public void StandardResumesBoth()
        {
            using var world = Stalled();
            var seat = world.Economy[0];
            var tank = world.Orders[0];
            var missile = Silo(world);
            Assert.That(seat.MassStalled, Is.True);
            Assert.That(seat.MassSpent, Is.Zero);
            Assert.That(tank.ResumeRequested || missile.ResumeRequested, Is.False);
            Assert.That(world.Manager.GetBuffer<AtlasStrategicCommand>(world.Match).Length, Is.Zero);

            // 直接结算标准基准的原始命令。只有机制对照才会修改复工位。
            world.Ai.Update();
            var commands = world.Manager.GetBuffer<AtlasStrategicCommand>(world.Match);
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].Id, Is.EqualTo(tank.Id));
            Assert.That(world.Orders[0].ResumeRequested, Is.True);
            Assert.That(commands.Length, Is.EqualTo(1));
            Assert.That(commands[0].SeatIndex, Is.Zero);
            Assert.That(commands[0].ActorSimId, Is.EqualTo(world.Manager.GetComponentData<SimId>(world.Units[2]).Value));
            Assert.That(commands[0].Kind, Is.EqualTo(AtlasStrategicCommandKind.ProduceMissile));
            Assert.That(commands[0].ResumeRequested, Is.True);
            Assert.That(Silo(world).ResumeRequested, Is.False, "结算前只应写命令，不能直接修改井的状态");
            world.StepEconomy();

            var paid = world.Economy[0];
            var after = world.Orders[0];
            var silo = Silo(world);
            Assert.That(paid.MassStalled, Is.False);
            Assert.That(after.Id, Is.EqualTo(tank.Id));
            Assert.That(after.InvestedMass, Is.GreaterThan(tank.InvestedMass));
            Assert.That(after.InvestedEnergy, Is.GreaterThan(tank.InvestedEnergy));
            Assert.That(after.Progress, Is.GreaterThan(tank.Progress));
            Assert.That(silo.InvestedMass, Is.GreaterThan(missile.InvestedMass));
            Assert.That(silo.InvestedEnergy, Is.GreaterThan(missile.InvestedEnergy));
            Assert.That(silo.ProductionProgress, Is.GreaterThan(missile.ProductionProgress));
            Assert.That(paid.MassSpent, Is.EqualTo((after.InvestedMass - tank.InvestedMass) +
                (silo.InvestedMass - missile.InvestedMass)).Within(1e-5));
            Assert.That(paid.EnergySpent - seat.EnergySpent, Is.EqualTo((after.InvestedEnergy - tank.InvestedEnergy) +
                (silo.InvestedEnergy - missile.InvestedEnergy)).Within(1e-4));
            Assert.That(after.ResumeRequested || silo.ResumeRequested, Is.False);
            TestContext.WriteLine($"标准基准同时请求两项复工，实付物质 {paid.MassSpent:R}、能量 {paid.EnergySpent:R}，" +
                $"坦克进度增加 {after.Progress - tank.Progress:R}，制弹进度增加 {silo.ProductionProgress - missile.ProductionProgress:R}。");
        }

        [Test]
        public void IdleAndPausedStayUntouched()
        {
            using var world = Stalled();
            var paused = Silo(world);
            paused.Paused = true;
            world.Manager.SetComponentData(world.Units[2], paused);
            NoProductionRequest(world);
            world.StepEconomy();
            Assert.That(Silo(world).Paused, Is.True);
            Assert.That(Silo(world).CompletedSeconds, Is.EqualTo(paused.CompletedSeconds));

            foreach (bool suspended in new[] { false, true })
            {
                using var offline = Stalled();
                var power = offline.Manager.GetComponentData<EnergyConsumer>(offline.Units[2]);
                power.Suspended = suspended;
                power.Paused = !suspended;
                offline.Manager.SetComponentData(offline.Units[2], power);
                if (!suspended)
                {
                    // 失去唯一的发电厂，等到下一次常规决策时，库存仍够支付，但持续供电不足。
                    offline.Kill(3);
                    offline.StepEconomy(15);
                    Assert.That(offline.Economy[0].EnergyGeneration, Is.Zero);
                    Assert.That(offline.Economy[0].EnergyStored, Is.Positive);
                }
                var before = Silo(offline);
                Assert.That(before.ProducingMissile, Is.True);
                Assert.That(before.Paused, Is.False);
                NoProductionRequest(offline);
                var current = offline.Manager.GetComponentData<EnergyConsumer>(offline.Units[2]);
                Assert.That(current.Paused, Is.EqualTo(!suspended));
                Assert.That(current.Suspended, Is.EqualTo(suspended));
                Assert.That(offline.Orders[0].ResumeRequested, Is.True);
                offline.StepEconomy();
                var after = Silo(offline);
                Assert.That(after.CompletedSeconds, Is.EqualTo(before.CompletedSeconds));
                Assert.That(after.ProductionProgress, Is.EqualTo(before.ProductionProgress));
                Assert.That(after.InvestedMass, Is.EqualTo(before.InvestedMass));
                Assert.That(after.InvestedEnergy, Is.EqualTo(before.InvestedEnergy));
                Assert.That(offline.Manager.GetComponentData<EnergyConsumer>(offline.Units[2]).Paused, Is.EqualTo(!suspended));
            }

            using (var restored = Stalled())
            {
                // 只关闭用电，不暂停制弹。现有供电决策可在本刻重新开启设备。
                var power = restored.Manager.GetComponentData<EnergyConsumer>(restored.Units[2]);
                power.Paused = true;
                restored.Manager.SetComponentData(restored.Units[2], power);
                var seat = restored.Economy[0];
                var tank = restored.Orders[0];
                var missile = Silo(restored);
                Assert.That(seat.MassStalled, Is.True);
                Assert.That(seat.EnergyGeneration, Is.GreaterThan(seat.PendingRecoveryEnergyDemand));
                Assert.That(missile.ProducingMissile, Is.True);
                Assert.That(missile.Paused || missile.ResumeRequested, Is.False);

                restored.Ai.Update();
                var current = restored.Manager.GetComponentData<EnergyConsumer>(restored.Units[2]);
                Assert.That(current.Paused || current.Suspended, Is.False);
                Assert.That(restored.Orders[0].ResumeRequested, Is.True);
                var commands = restored.Manager.GetBuffer<AtlasStrategicCommand>(restored.Match);
                Assert.That(commands.Length, Is.EqualTo(1));
                Assert.That(commands[0].ActorSimId, Is.EqualTo(restored.Manager.GetComponentData<SimId>(restored.Units[2]).Value));
                Assert.That(commands[0].SeatIndex, Is.Zero);
                Assert.That(commands[0].Kind, Is.EqualTo(AtlasStrategicCommandKind.ProduceMissile));
                Assert.That(commands[0].ResumeRequested, Is.True);
                restored.StepEconomy();

                var paid = restored.Economy[0];
                var after = restored.Orders[0];
                var silo = Silo(restored);
                Assert.That(paid.MassStalled, Is.False);
                Assert.That(after.Id, Is.EqualTo(tank.Id));
                Assert.That(after.Progress, Is.GreaterThan(tank.Progress));
                Assert.That(after.InvestedMass, Is.GreaterThan(tank.InvestedMass));
                Assert.That(after.InvestedEnergy, Is.GreaterThan(tank.InvestedEnergy));
                Assert.That(silo.ProductionProgress, Is.GreaterThan(missile.ProductionProgress));
                Assert.That(silo.InvestedMass, Is.GreaterThan(missile.InvestedMass));
                Assert.That(silo.InvestedEnergy, Is.GreaterThan(missile.InvestedEnergy));
                Assert.That(paid.MassSpent, Is.EqualTo((after.InvestedMass - tank.InvestedMass) +
                    (silo.InvestedMass - missile.InvestedMass)).Within(1e-5));
                Assert.That(paid.EnergySpent - seat.EnergySpent, Is.EqualTo((after.InvestedEnergy - tank.InvestedEnergy) +
                    (silo.InvestedEnergy - missile.InvestedEnergy)).Within(1e-4));
                TestContext.WriteLine($"同刻恢复供电后，实付物质 {paid.MassSpent:R}、能量 {paid.EnergySpent:R}，" +
                    $"坦克进度增加 {after.Progress - tank.Progress:R}，制弹进度增加 {silo.ProductionProgress - missile.ProductionProgress:R}。");
            }

            foreach (byte loaded in new byte[] { 0, 1 })
            {
                using var idle = Stalled();
                idle.Manager.SetComponentData(idle.Units[2], new AtlasMissileSiloState { LoadedMissiles = loaded });
                NoProductionRequest(idle);
                Assert.That(Silo(idle).ProducingMissile, Is.False);
                Assert.That(Silo(idle).LoadedMissiles, Is.EqualTo(loaded));
            }
        }

        [Test]
        public void PendingPauseAndCancelWin()
        {
            foreach (var kind in new[] { AtlasStrategicCommandKind.PauseStrategicWork,
                         AtlasStrategicCommandKind.CancelProduction, AtlasStrategicCommandKind.ProduceMissile })
            {
                using var world = Stalled();
                var before = Silo(world);
                var pending = Produce(world);
                pending.Kind = kind;
                world.Manager.GetBuffer<AtlasStrategicCommand>(world.Match).Add(pending);
                world.Ai.Update();
                var commands = world.Manager.GetBuffer<AtlasStrategicCommand>(world.Match);
                Assert.That(commands.Length, Is.EqualTo(1), kind.ToString());
                Assert.That(commands[0], Is.EqualTo(pending));
                world.StepEconomy();
                var after = Silo(world);
                Assert.That(after.Paused, Is.EqualTo(kind == AtlasStrategicCommandKind.PauseStrategicWork));
                Assert.That(after.ProducingMissile, Is.EqualTo(kind != AtlasStrategicCommandKind.CancelProduction));
                Assert.That(after.CompletedSeconds, Is.EqualTo(kind == AtlasStrategicCommandKind.CancelProduction
                    ? 0d : before.CompletedSeconds));
            }
        }

        sealed class ColossusPolicy : IAtlasColossusPolicy
        {
            public IReadOnlyList<AtlasColossusOrder> Headquarters(AtlasColossusView view) =>
                new[] { new AtlasColossusOrder(view, new int2(2, 3)) };
        }

        [Test]
        public void OtherPoliciesAndSeatsRemainUntouched()
        {
            static void ExpectResume(CombatTestWorld world)
            {
                Assert.That(world.Economy[0].MassStalled, Is.True);
                world.Ai.Update();
                var commands = world.Manager.GetBuffer<AtlasStrategicCommand>(world.Match);
                Assert.That(commands.Length, Is.EqualTo(1));
                Assert.That(commands[0].ActorSimId, Is.EqualTo(Produce(world).ActorSimId));
                Assert.That(commands[0].SeatIndex, Is.Zero);
                Assert.That(commands[0].Kind, Is.EqualTo(AtlasStrategicCommandKind.ProduceMissile));
                Assert.That(commands[0].ResumeRequested, Is.True);
                Assert.That(Silo(world).ResumeRequested, Is.False);
            }

            foreach (var mode in new[] { AtlasProfileMode.Seeded, AtlasProfileMode.Aggro,
                         AtlasProfileMode.Defense, AtlasProfileMode.Tech })
            {
                using var world = Stalled();
                var policy = world.Manager.GetComponentData<AtlasProfilePolicy>(world.Match);
                policy.SetSeatMode(0, mode);
                world.Manager.SetComponentData(world.Match, policy);
                ExpectResume(world);
                Assert.That(world.Orders[0].ResumeRequested, Is.True, mode.ToString());
            }

            foreach (var bind in new System.Action<StrategicAiSystem>[]
            {
                ai => ai.SetProductionPolicy(0, 2, new AtlasProductionTeacher()),
                ai => ai.SetProductionSchedule(0, (lines, available) => default),
                ai => ai.SetLineDecision(0, line => (AtlasLineAction.Keep, (ushort)0)),
                ai => ai.SetBaseDecision(0, view => new AtlasBaseChoice(AtlasBaseAction.Hold)),
                ai => ai.SetEconomyDecision(0, view => 0),
                ai => ai.SetColossusPolicy(0, new ColossusPolicy())
            })
            {
                using var world = Stalled();
                bind(world.Ai);
                NoProductionRequest(world);
            }

            using (var nuclear = Stalled(siloId: 163))
            {
                Assert.That(Silo(nuclear).ProducingMissile, Is.True);
                ExpectResume(nuclear);
            }
            using (var between = Stalled())
            {
                between.Step();
                NoProductionRequest(between);
                Assert.That(between.Orders[0].ResumeRequested, Is.False);
            }
            using (var running = Stalled())
            {
                running.Economy.ElementAt(0).MassStalled = false;
                running.Ai.Update();
                Assert.That(running.Orders[0].ResumeRequested, Is.False);
                Assert.That(running.Manager.GetBuffer<AtlasStrategicCommand>(running.Match).Length, Is.Zero);
            }

            using var allied = Stalled(ally: true);
            Assert.That(Silo(allied, 5).ProducingMissile, Is.True);
            Assert.That(Silo(allied, 5).Paused, Is.False);
            allied.Ai.Update();
            var commands = allied.Manager.GetBuffer<AtlasStrategicCommand>(allied.Match);
            Assert.That(commands.Length, Is.EqualTo(1));
            Assert.That(commands[0].SeatIndex, Is.Zero);
            Assert.That(commands[0].ActorSimId, Is.EqualTo(Produce(allied).ActorSimId));
            Assert.That(commands[0].ResumeRequested, Is.True);
            Assert.That(Silo(allied, 5).ResumeRequested, Is.False);
        }

        static void NoProductionRequest(CombatTestWorld world)
        {
            Assert.That(world.Economy[0].MassStalled, Is.True);
            world.Ai.Update();
            foreach (var command in world.Manager.GetBuffer<AtlasStrategicCommand>(world.Match))
            {
                Assert.That(command.Kind, Is.Not.EqualTo(AtlasStrategicCommandKind.ProduceMissile));
                Assert.That(command.ResumeRequested, Is.False);
            }
            Assert.That(Silo(world).ResumeRequested, Is.False);
        }

        static AtlasStrategicCommand Produce(CombatTestWorld world, int index = 2, byte seat = 0) => new()
        {
            SeatIndex = seat, ActorSimId = world.Manager.GetComponentData<SimId>(world.Units[index]).Value,
            Kind = AtlasStrategicCommandKind.ProduceMissile
        };

        static AtlasMissileSiloState Silo(CombatTestWorld world, int index = 2) =>
            world.Manager.GetComponentData<AtlasMissileSiloState>(world.Units[index]);

        static CombatTestWorld Stalled(bool ally = false, ushort siloId = 162)
        {
            var home = CombatTestWorld.Funded(0, 2, 3, 175, 108, siloId, 171);
            var enemy = CombatTestWorld.Funded(4, 13, 3, 175);
            var world = ally
                ? new CombatTestWorld(new[]
                {
                    home, CombatTestWorld.Funded(1, 2, 12, 175, 162),
                    enemy, CombatTestWorld.Funded(5, 13, 12, 175)
                }, height: 16)
                : new CombatTestWorld(new[] { home, enemy });
            world.Place(world.Units[1], 22, 14);
            world.Place(world.Units[2], 22, 22);
            world.Place(world.Units[3], 38, 22);
            // 雷达专精核心不再补充工程兵，也不再供能。由远离产线的发电厂独立供电。
            var core = world.Manager.GetComponentData<AtlasBuilding>(world.Units[0]);
            core.CoreForm = AtlasCoreForm.Radar;
            var cost = AtlasBuilding.SpecializationCost(core.CoreForm,
                world.Manager.GetComponentData<UnitIdentity>(world.Units[0]).Tier);
            core.Mass += cost.x;
            core.Energy += cost.y;
            core.Work += cost.z;
            world.Manager.SetComponentData(world.Units[0], core);
            world.Manager.AddComponentData(world.Units[0], new EnergyConsumer { Suspended = true });
            world.EnableAi(17, 0);
            world.Manager.AddComponentData(world.Match, new AtlasProfilePolicy { DefaultMode = AtlasProfileMode.Standard });
            var commands = world.Manager.GetBuffer<AtlasStrategicCommand>(world.Match);
            commands.Add(Produce(world));
            if (ally) commands.Add(Produce(world, 5, 1));
            world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, NewOrderId = 1, TargetUnitId = 111,
                TargetModule = FactoryModuleKind.Land, ExitPosition = new float2(28, 14)
            });

            // 让两项工作先投入，再耗尽物质。第 15 刻只补库存，保留结算产生的停工状态。
            world.StepEconomy(14);
            world.Economy.ElementAt(0).MassStored = 0;
            world.StepEconomy();
            var seat = world.Economy[0];
            seat.MassStored = seat.MassStorageCap;
            seat.EnergyStored = seat.EnergyStorageCap;
            world.Economy.ElementAt(0) = seat;
            return world;
        }

        static (bool requested, SeatEconomy seat, float3 factory, float3 silo) Settle(bool forward)
        {
            using var world = Stalled();
            var produce = Produce(world);
            var seat = world.Economy[0];
            Assert.That(world.State.Tick, Is.EqualTo(15));
            Assert.That(seat.MassStalled, Is.True);
            Assert.That(seat.EnergyStalled, Is.False);
            Assert.That(seat.CoreEnergyGeneration, Is.Zero);
            Assert.That(seat.EnergyGeneration, Is.GreaterThan(seat.PendingRecoveryEnergyDemand));
            Assert.That(seat.MassGeneration, Is.LessThan(seat.MassDemand));
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            var order = world.Orders[0];
            var silo = world.Manager.GetComponentData<AtlasMissileSiloState>(world.Units[2]);
            Assert.That(order.Kind, Is.EqualTo(WorkKind.Production));
            Assert.That(order.UnitId, Is.EqualTo(111));
            Assert.That(order.ResumeRequested, Is.False);
            Assert.That(order.Progress, Is.Positive);
            Assert.That(order.InvestedMass, Is.Positive);
            Assert.That(order.InvestedEnergy, Is.Positive);
            Assert.That(silo.ProducingMissile, Is.True);
            Assert.That(silo.Paused || silo.ResumeRequested, Is.False);
            Assert.That(silo.ProductionProgress, Is.Positive);
            Assert.That(silo.InvestedMass, Is.Positive);
            Assert.That(silo.InvestedEnergy, Is.Positive);

            world.Ai.Update();
            var mode = world.Manager.GetComponentData<AtlasProfilePolicy>(world.Match).GetMode(0);
            // 只读本次决策实际缓存的原型，避免重新推算或替换标准基准的决策逻辑。
            var maps = (Dictionary<byte, StrategicInfluenceMap>)typeof(StrategicAiSystem)
                .GetField("maps", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(world.Ai);
            var influence = maps[0];
            TestContext.WriteLine($"甲队 S1 模式 {mode}，实际决策原型 {influence.AtlasProfile.Archetype}。");
            Assert.That(mode, Is.EqualTo(AtlasProfileMode.Standard));
            Assert.That(influence.HasAtlasProfile, Is.True);
            Assert.That(influence.AtlasProfile.Archetype, Is.EqualTo(AtlasProfileMode.Standard));
            Assert.That(world.State.Tick, Is.EqualTo(15));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(world.Units[1]).UnitId, Is.EqualTo(108));
            Assert.That(world.Manager.GetComponentData<UnitIdentity>(world.Units[2]).UnitId, Is.EqualTo(162));
            Assert.That(world.Manager.GetBuffer<FactoryRetoolCommand>(world.Match).Length, Is.Zero);
            var commands = world.Manager.GetBuffer<AtlasStrategicCommand>(world.Match);
            TestContext.WriteLine($"第 {world.State.Tick} 刻，满仓物质 {seat.MassStored}、能量 {seat.EnergyStored}，" +
                $"物质每秒产出 {seat.MassGeneration}、需求 {seat.MassDemand}，" +
                $"能量每秒产出 {seat.EnergyGeneration}、复工需求 {seat.PendingRecoveryEnergyDemand}。" +
                $"基准请求 T1 轻型坦克（111）复工 " +
                $"{world.Orders[0].ResumeRequested}，战略命令 {commands.Length} 条。");
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].Id, Is.EqualTo(order.Id));
            Assert.That(world.Orders[0].ProducerId, Is.EqualTo(world.Manager.GetComponentData<SimId>(world.Units[1]).Value));
            Assert.That(world.Orders[0].UnitId, Is.EqualTo(111));
            Assert.That(world.Orders[0].Status, Is.EqualTo(WorkStatus.Active));
            Assert.That(world.Orders[0].ResumeRequested, Is.True);
            Assert.That(commands.Length, Is.LessThanOrEqualTo(1));
            bool requested = commands.Length == 1 && commands[0].ResumeRequested;
            if (commands.Length == 1)
            {
                var actual = commands[0];
                TestContext.WriteLine($"基准命令 {actual.Kind}，席位 {actual.SeatIndex}，执行者 {actual.ActorSimId}，复工 {requested}。");
                Assert.That(actual.Kind, Is.EqualTo(produce.Kind));
                Assert.That(actual.SeatIndex, Is.EqualTo(produce.SeatIndex));
                Assert.That(actual.ActorSimId, Is.EqualTo(produce.ActorSimId));
                if (requested != forward) commands.ElementAt(0).ResumeRequested = forward;
            }
            else if (forward)
            {
                produce.ResumeRequested = true;
                commands.Add(produce);
            }

            world.StepEconomy();
            Assert.That(world.Orders.Length, Is.EqualTo(1));
            Assert.That(world.Orders[0].Id, Is.EqualTo(order.Id));
            var paid = world.Economy[0];
            var tank = world.Orders[0];
            var missile = world.Manager.GetComponentData<AtlasMissileSiloState>(world.Units[2]);
            var factoryDelta = new float3(tank.InvestedMass - order.InvestedMass,
                tank.InvestedEnergy - order.InvestedEnergy, tank.Progress - order.Progress);
            var siloDelta = new float3(missile.InvestedMass - silo.InvestedMass,
                missile.InvestedEnergy - silo.InvestedEnergy, missile.ProductionProgress - silo.ProductionProgress);
            TestContext.WriteLine($"基准制弹复工 {requested}，结算时制弹复工 {forward}，物质停工 {paid.MassStalled}，" +
                $"实付物质 {paid.MassSpent:R}、能量 {paid.EnergySpent:R}。按物质、能量、进度列出增量，" +
                $"坦克 {factoryDelta}，T2 战术导弹井（162）制弹 {siloDelta}。");
            return (requested, paid, factoryDelta, siloDelta);
        }
    }
}

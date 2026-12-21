using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class CanalLoadTests
    {
        [Test]
        public void AShotThatMissesCountsTheShooterWithoutCreditingDamage()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, 111),
                CombatTestWorld.Funded(4, 20, 1, 101, 106)
            }, width: 22);
            game.EnableAi(73, 0, 4);
            game.Manager.AddBuffer<ProjectileEvidence>(game.Match);
            game.Place(game.Units[1], 36, 18);
            game.Place(game.Units[3], 44, 18);
            using var load = new CanalLoad(game.Manager, game.Match);
            // 直接提供静止的预热记录，只让实际武器和碰撞系统结算一发炮弹。
            var state = game.State;
            for (uint t = 0; t <= 600; t++)
            {
                state.Tick = t;
                load.Sample(state);
            }
            game.Manager.SetComponentData(game.Match, state);
            for (int i = 0; i < 30; i++)
            {
                game.Step();
                load.Sample(game.State);
                if (game.State.NextShotId != 0) game.Place(game.Units[3], 60, 26);
            }

            var report = load.Finish();
            Assert.That(report.Samples, Is.EqualTo(30));
            Assert.That(report.DistinctMoved, Is.EqualTo(1));
            Assert.That(report.Alpha.DistinctShooters, Is.EqualTo(1));
            Assert.That(report.Alpha.Shots, Is.EqualTo(1));
            Assert.That(report.Alpha.Damage, Is.Zero);
            Assert.That(report.Bravo.Shots, Is.Zero);
            Assert.That(report.Qualified, Is.False);
        }

        [Test]
        public void AProjectileCanArriveAfterItsWarmupShooterIsGone()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, 111),
                CombatTestWorld.Funded(4, 20, 1, 101, 106)
            }, width: 22);
            game.EnableAi(73, 0, 4);
            game.Manager.AddBuffer<ProjectileEvidence>(game.Match);
            game.Place(game.Units[3], 44, 18);
            using var load = new CanalLoad(game.Manager, game.Match);
            var state = game.State;
            for (uint t = 0; t <= 598; t++)
            {
                state.Tick = t;
                load.Sample(state);
            }

            // 第 599 刻新到的坦克发射后离场。计量段只能记命中，不能重复认领开火。
            var gun = game.Manager.Instantiate(game.Units[1]);
            game.Manager.SetComponentData(gun, new SimId { Value = ++state.NextSimId });
            game.Manager.SetComponentData(gun, new UnitTurretYaw { WorldYawRadians = math.PI / 2 });
            game.Place(gun, 36, 18);
            game.Manager.SetComponentData(game.Match, state);
            game.Step();
            load.Sample(game.State);
            Assert.That(game.State.NextShotId, Is.EqualTo(1));
            game.Manager.DestroyEntity(gun);
            while (game.State.Tick < 610)
            {
                game.Step();
                load.Sample(game.State);
            }
            var report = load.Finish();
            Assert.That(report.Alpha.Damage, Is.EqualTo(70));
            Assert.That(report.Alpha.Shots, Is.Zero);
            Assert.That(report.Alpha.DistinctShooters, Is.Zero);
        }

        [Test]
        public void EveryFiveSecondsRequiresFireAndHealthDamageFromBothTeams()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, 113),
                CombatTestWorld.Funded(4, 14, 1, 101, 113)
            });
            game.EnableAi(73, 0, 4);
            game.Manager.AddBuffer<ProjectileEvidence>(game.Match);
            using var load = new CanalLoad(game.Manager, game.Match);
            var state = game.State;
            var evidence = game.Manager.GetBuffer<ProjectileEvidence>(game.Match);
            // 甲队每隔 150 刻开火。乙队只晚一刻，空档横跨两个整五秒的区间。
            for (uint t = 0; t <= 1200; t++)
            {
                state.Tick = t;
                evidence.Clear();
                if (t is 600 or 750 or 900 or 1050 or 1200)
                    evidence.Add(new ProjectileEvidence { Tick = t, Source = 2, Seat = 0, Kind = ProjectileEvent.Launch });
                if (t is 610 or 760 or 910 or 1060)
                    evidence.Add(new ProjectileEvidence { Tick = t, Source = 2, Seat = 0, Kind = ProjectileEvent.Hit, Damage = 25 });
                if (t is 601 or 752 or 902 or 1052)
                    evidence.Add(new ProjectileEvidence { Tick = t, Source = 4, Seat = 4, Kind = ProjectileEvent.Launch });
                if (t is 611 or 762 or 912 or 1062)
                    evidence.Add(new ProjectileEvidence { Tick = t, Source = 4, Seat = 4, Kind = ProjectileEvent.Hit, Damage = 25 });
                if (t == 700)
                {
                    evidence.Add(new ProjectileEvidence { Tick = t, Source = 3, Seat = 4, Kind = ProjectileEvent.Launch });
                    evidence.Add(new ProjectileEvidence { Tick = t, Source = 4, Seat = 4, Kind = ProjectileEvent.Intercepted, Damage = 25 });
                }
                load.Sample(state);
            }

            var report = load.Finish();
            Assert.That(report.Samples, Is.EqualTo(600));
            Assert.That(report.Alpha.DistinctShooters, Is.EqualTo(1));
            Assert.That(report.Alpha.Shots, Is.EqualTo(4));
            Assert.That(report.Alpha.Damage, Is.EqualTo(100));
            Assert.That(report.Alpha.MaxSilentTicks, Is.EqualTo(149));
            Assert.That(report.Alpha.MaxNoDamageTicks, Is.EqualTo(149));
            Assert.That(report.Alpha.Sustained, Is.True);
            Assert.That(report.Bravo.DistinctShooters, Is.EqualTo(1));
            Assert.That(report.Bravo.Shots, Is.EqualTo(4));
            Assert.That(report.Bravo.Damage, Is.EqualTo(100));
            Assert.That(report.Bravo.ShieldDamage, Is.EqualTo(25));
            Assert.That(report.Bravo.MaxSilentTicks, Is.EqualTo(150));
            Assert.That(report.Bravo.MaxNoDamageTicks, Is.EqualTo(150));
            Assert.That(report.Bravo.Sustained, Is.False);
            Assert.That(report.Qualified, Is.False);
        }

        [Test]
        public void LossesWrecksAndNewWorkAreMeasuredAfterWarmup()
        {
            using var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, 111),
                CombatTestWorld.Funded(4, 14, 1, 101, 111)
            });
            game.EnableAi(73, 0, 4);
            game.Manager.AddBuffer<ProjectileEvidence>(game.Match);
            using var load = new CanalLoad(game.Manager, game.Match);
            var state = game.State;
            game.Orders.Add(new WorkOrder { Id = 1 });
            game.Manager.GetBuffer<AiDoctrineEvent>(game.Match).Add(new AiDoctrineEvent { Tick = 1 });
            for (uint t = 0; t <= 600; t++)
            {
                state.Tick = t;
                load.Sample(state);
            }
            game.Manager.SetComponentData(game.Match, state);
            game.Kill(1);
            game.Step();
            game.Orders.Add(new WorkOrder { Id = 2 });
            game.Manager.GetBuffer<AiDoctrineEvent>(game.Match).Add(new AiDoctrineEvent { Tick = 601 });
            load.Sample(game.State);

            var report = load.Finish();
            Assert.That(report.InitialMobile, Is.EqualTo(4));
            Assert.That(report.MeanMobile, Is.EqualTo(3));
            Assert.That(report.Lost, Is.EqualTo(1));
            Assert.That(report.PeakWreckage, Is.EqualTo(1));
            Assert.That(report.Orders, Is.EqualTo(2));
            Assert.That(report.Events, Is.EqualTo(2));
            Assert.That(report.NewOrders, Is.EqualTo(1));
            Assert.That(report.NewEvents, Is.EqualTo(1));
        }
    }
}

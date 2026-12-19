using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class ProjectileEvidenceTests
    {
        static CombatTestWorld Duel(ushort shooter = 111)
        {
            var game = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 1, 1, 101, shooter),
                CombatTestWorld.Funded(4, 20, 1, 101, 111)
            }, width: 22);
            game.Place(game.Units[1], 36, 18);
            game.Place(game.Units[3], 44, 18);
            foreach (var unit in game.Units)
            {
                var p = game.Manager.GetComponentData<UnitPose>(unit).Position;
                game.Manager.SetComponentData(unit, new LandOrder
                {
                    HasGoal = true, GoalCell = (int2)math.floor(p / 4), HasDestination = true, Destination = p
                });
            }
            game.Manager.SetComponentData(game.Units[3], new WeaponState { NextFireTick = uint.MaxValue });
            return game;
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AnonymousAimIsTheHorizontalEchoAtLaunchOnly(bool optical)
        {
            using var game = Duel();
            var m = game.Manager;
            if (!optical)
            {
                // Keep the stock tank and add a separate radar observer beyond its optical range.
                game.Place(game.Units[1], 28, 18);
                game.Place(game.Units[0], 19, 18);
                foreach (int i in new[] { 0, 1 })
                {
                    var p = game.Pose(i).Position;
                    m.SetComponentData(game.Units[i], new LandOrder
                    {
                        HasGoal = true, GoalCell = (int2)math.floor(p / 4), HasDestination = true, Destination = p
                    });
                }
            }
            while (game.State.NextShotId == 0 && game.State.Tick < 30) game.Step();
            var echo = m.GetComponentData<TeamIntel>(game.Units[3]).Team0;
            Assert.That((echo.Mask & IntelMask.Optical) != 0, Is.EqualTo(optical));
            if (!optical) Assert.That(echo.Mask, Is.EqualTo(IntelMask.Radar));
            var shot = m.GetBuffer<Projectile>(game.Match, true).AsNativeArray().ToArray().Single();
            Assert.That(shot.AnonymousAim, Is.EqualTo(!optical));
            Assert.That(shot.AimPosition, Is.EqualTo(optical ? default : echo.Position));
            game.Place(game.Units[3], 46, 19);
            game.Step();
            Assert.That(m.GetBuffer<Projectile>(game.Match, true)[0].AimPosition, Is.EqualTo(shot.AimPosition));
        }

        [Test]
        public void ShieldCollapseDoesNotCountTheBlockedProjectileAsAHullHit()
        {
            using var game = EnergyShieldTests.ShieldWorld();
            game.Manager.AddBuffer<ProjectileEvidence>(game.Match);
            var shieldBody = game.Units[1];
            float hp = game.Manager.GetComponentData<Health>(shieldBody).Current;
            EnergyShieldTests.Shoot(game, 2, 10);
            EnergyShieldTests.Shoot(game, 1, 50);
            game.StepEconomy();
            var events = game.Manager.GetBuffer<ProjectileEvidence>(game.Match, true).AsNativeArray().ToArray();
            Assert.That(events.Select(e => (e.Shot, e.Kind, e.Damage)), Is.EqualTo(new[]
            {
                // Only the second round goes through, hitting the core and splashing the shield generator.
                (1u, ProjectileEvent.Intercepted, 30f), (2u, ProjectileEvent.Hit, 10f), (2u, ProjectileEvent.Hit, 10f)
            }));
            Assert.That(events[0].Target, Is.EqualTo(game.Manager.GetComponentData<SimId>(game.Units[1]).Value));
            Assert.That(events[1].Target, Is.EqualTo(game.Manager.GetComponentData<SimId>(game.Units[0]).Value));
            Assert.That(events[2].Target, Is.EqualTo(events[0].Target));
            Assert.That(game.Manager.GetComponentData<Health>(shieldBody).Current, Is.EqualTo(hp - 10));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void TheFinalShotMayMissAfterContactIsLostAndCannotRevealExtraDamage(bool moveTarget)
        {
            using var game = Duel();
            var m = game.Manager;
            m.AddBuffer<ProjectileEvidence>(game.Match);
            m.SetComponentData(game.Units[3], new Health { Current = 12 });
            while (game.State.NextShotId == 0 && game.State.Tick < 30) game.Step();
            var launch = m.GetBuffer<ProjectileEvidence>(game.Match, true).AsNativeArray().ToArray().Single();
            Assert.That(launch.Kind, Is.EqualTo(ProjectileEvent.Launch));
            game.Place(game.Units[1], 10, 18);
            if (moveTarget) game.Place(game.Units[3], 44, 28);
            var events = new List<ProjectileEvidence>();
            for (int i = 0; i < 30; i++)
            {
                game.Step();
                foreach (var e in m.GetBuffer<ProjectileEvidence>(game.Match, true)) events.Add(e);
                Assert.That(m.GetComponentData<WeaponState>(game.Units[1]).TargetId, Is.Zero);
            }
            Assert.That(m.GetBuffer<Projectile>(game.Match).Length, Is.Zero);
            Assert.That(m.GetBuffer<SeatLedger>(game.Match)[0].TotalDamageDealt, Is.EqualTo(moveTarget ? 0 : 12));
            var observed = m.GetBuffer<SeatLedger>(game.Match)[0].ObservedByTeam();
            Assert.That((observed.TotalDamageDealt, observed.MassKilled, observed.Killed, observed.Land.Killed),
                Is.EqualTo((0d, 0d, 0, 0)));
            Assert.That(m.GetBuffer<SeatLedger>(game.Match)[1].Lost, Is.EqualTo(moveTarget ? 0 : 1));
            Assert.That(events.Count, Is.EqualTo(moveTarget ? 0 : 1));
            if (moveTarget) return;
            var hit = events.Single();
            Assert.That((hit.Shot, hit.Kind, hit.Contact, hit.Damage, hit.Destroyed),
                Is.EqualTo((launch.Shot, ProjectileEvent.Hit, IntelMask.None, 12f, true)));
        }

        [Test]
        public void ASignalWithoutOpticsCannotConfirmTheVictimOrItsValue()
        {
            using var game = Duel(113);
            var m = game.Manager;
            m.AddBuffer<ProjectileEvidence>(game.Match);
            m.SetComponentData(game.Units[3], new Health { Current = 12 });
            while (game.State.NextShotId == 0 && game.State.Tick < 30) game.Step();
            game.Place(game.Units[1], 22, 18);
            var impacts = new List<ProjectileEvidence>();
            for (int i = 0; i < 30; i++)
            {
                game.Step();
                foreach (var e in m.GetBuffer<ProjectileEvidence>(game.Match, true)) impacts.Add(e);
            }
            var hit = impacts.Single();
            Assert.That((hit.Contact, hit.Destroyed), Is.EqualTo((IntelMask.Radar, true)));
            var truth = m.GetBuffer<SeatLedger>(game.Match)[0];
            Assert.That((truth.TotalDamageDealt, truth.Killed, truth.MassKilled), Is.EqualTo((12d, 1, 35d)));
            var team = truth.ObservedByTeam();
            Assert.That((team.TotalDamageDealt, team.Killed, team.MassKilled, team.Land.Killed), Is.EqualTo((0d, 0, 0d, 0)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void AShieldImpactNeedsOpticsAtTheGeneratorToBeConfirmed(bool visible)
        {
            using var game = EnergyShieldTests.ShieldWorld();
            var m = game.Manager;
            if (visible) game.Place(game.Units[2], 16, 14);
            EnergyShieldTests.Shoot(game, 1, 50);
            var shots = m.GetBuffer<Projectile>(game.Match);
            var p = shots[0];
            p.SourceId = m.GetComponentData<SimId>(game.Units[2]).Value;
            p.SourceSeat = 4;
            shots[0] = p;
            game.StepEconomy();
            var truth = m.GetBuffer<SeatLedger>(game.Match)[1];
            Assert.That(truth.TotalDamageDealt, Is.EqualTo(30));
            Assert.That(game.Economy[0].ShieldDamageIntercepted, Is.EqualTo(30));
            Assert.That(truth.ObservedByTeam().TotalDamageDealt, Is.EqualTo(visible ? 30 : 0));
            Assert.That(truth.ObservedByTeam().Killed, Is.Zero);
        }

        [Test]
        public void EachRealShotAndSettledHitIsReportedOnceWithoutChangingCombat()
        {
            using var control = Duel();
            using var observed = Duel();
            var manager = observed.Manager;
            manager.AddBuffer<ProjectileEvidence>(observed.Match);
            var events = new List<ProjectileEvidence>();
            var expected = new List<TickDigest>();
            var actual = new List<TickDigest>();
            for (int t = 1; t <= 60; t++)
            {
                control.Step();
                observed.Step();
                expected.Add(TickDigest.Capture(control.Manager, control.Match));
                actual.Add(TickDigest.Capture(manager, observed.Match));
                foreach (var e in manager.GetBuffer<ProjectileEvidence>(observed.Match, true))
                {
                    Assert.That(e.Tick, Is.EqualTo(t));
                    events.Add(e);
                }
            }
            Assert.That(TickDigest.FirstDifference(expected, actual), Is.Null);
            Assert.That(manager.HasComponent<Wreckage>(observed.Units[3]), Is.True);
            Assert.That(events.Select(e => e.Kind), Is.EqualTo(new[]
            {
                ProjectileEvent.Launch, ProjectileEvent.Hit, ProjectileEvent.Launch, ProjectileEvent.Hit
            }));
            var source = manager.GetComponentData<SimId>(observed.Units[1]).Value;
            var target = manager.GetComponentData<SimId>(observed.Units[3]).Value;
            foreach (var e in events)
            {
                Assert.That(e.Source, Is.EqualTo(source));
                Assert.That(e.Seat, Is.Zero);
                Assert.That(e.Target, Is.EqualTo(target));
                Assert.That(e.Contact & IntelMask.Optical, Is.EqualTo(IntelMask.Optical));
            }
            Assert.That(events[1].Shot, Is.EqualTo(events[0].Shot));
            Assert.That(events[3].Shot, Is.EqualTo(events[2].Shot).And.Not.EqualTo(events[0].Shot));
            Assert.That(events.Select(e => e.Damage), Is.EqualTo(new[] { 0f, 70f, 0f, 70f }));
            Assert.That(events.Select(e => e.Destroyed), Is.EqualTo(new[] { false, false, false, true }));
            var confirmed = manager.GetBuffer<SeatLedger>(observed.Match)[0].ObservedByTeam();
            Assert.That((confirmed.TotalDamageDealt, confirmed.Killed, confirmed.MassKilled, confirmed.Land.Killed),
                Is.EqualTo((140d, 1, 35d, 1)));
            var defender = manager.GetBuffer<SeatLedger>(observed.Match)[1].ObservedByTeam();
            Assert.That((defender.Lost, defender.MassLost, defender.Land.Lost), Is.EqualTo((1, 35d, 1)));
        }
    }
}

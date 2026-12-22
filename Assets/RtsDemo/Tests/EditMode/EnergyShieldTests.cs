using NUnit.Framework;
using RtsDemo.Simulation;
using RtsDemo.Core;
using RtsDemo.Map;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.Tests.StreamingEconomyTests;

namespace RtsDemo.Tests
{
    public class EnergyShieldTests
    {
        internal static CombatTestWorld ShieldWorld(float generation = 30, float energy = 0, bool reverse = false)
        {
            var seats = new[] { Seat(0,110), Seat(4) };
            seats[0].StartingEnergy = energy;
            var f = new CombatTestWorld(seats, reverseAllocation: reverse, configure: a =>
            {
                Quiet(a);
                if (a.UnitId == 101) a.Economy.EnergyGeneration = generation;
                if (a.UnitId == 110)
                {
                    a.Economy.ShieldHealth = 30;
                    a.Economy.ShieldRecharge = 30;
                    a.Economy.ShieldCooldownTicks = 2;
                }
            });
            f.Place(f.Units[0], 22,14);
            f.Place(f.Units[1], 22,15);
            return f;
        }

        internal static void Shoot(CombatTestWorld f, uint id, float damage, float gravity = 0,
            byte team = 1, float offset = -10, float speed = 600)
        {
            var pose = f.Pose(0);
            f.Manager.GetBuffer<Projectile>(f.Match).Add(new Projectile
            {
                Origin = new float3(pose.Position.x + offset, 4.8f, pose.Position.y),
                Velocity = new float3(speed, 0, 0), ShotId = id, LaunchTick = f.State.Tick + 1,
                Team = team, Lifetime = 1, Damage = damage, Gravity = gravity, SplashRadius = 4
            });
        }

        [TestCase(0f, false)] [TestCase(30f, true)]
        public void DomeConsumesFastEnemyShotBeforeBodyOrSplash(float gravity, bool reverse)
        {
            using var f = ShieldWorld(reverse: reverse);
            Shoot(f,1,10,gravity);
            f.StepEconomy();
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[1]).Current, Is.EqualTo(20));
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[0]).Current, Is.EqualTo(2240));
            Assert.That(f.Manager.GetBuffer<Projectile>(f.Match).Length, Is.Zero);
            Assert.That(f.Economy[0].ShieldDamageIntercepted, Is.EqualTo(10));
        }

        [TestCase(false)] [TestCase(true)]
        public void CollapseLetsLaterShotThroughAndCooldownThenRecharges(bool reverse)
        {
            using var f = ShieldWorld(reverse: reverse);
            Shoot(f,2,10);
            Shoot(f,1,50);
            f.StepEconomy();
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[1]).Mode, Is.EqualTo(ShieldMode.Collapsed));
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[0]).Current, Is.EqualTo(2230));
            Assert.That(f.Economy[0].ShieldDamageIntercepted, Is.EqualTo(30));
            f.StepEconomy();
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[1]).Current, Is.Zero);
            f.StepEconomy();
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[1]).Mode, Is.EqualTo(ShieldMode.Active));
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[1]).Current, Is.EqualTo(1).Within(.00001));
        }

        [Test]
        public void BridgeUsesSharedBufferAndDepletionDisablesInterception()
        {
            using var f = ShieldWorld(8, .2f);
            Shoot(f,1,10);
            f.StepEconomy();
            Assert.That(f.Economy[0].EnergyStored, Is.EqualTo(.2 - 2d/30).Within(.00001));
            Assert.That(f.Economy[0].ShieldDamageIntercepted, Is.EqualTo(10));
            f.StepEconomy(3);
            Assert.That(f.Economy[0].EnergyStalled, Is.True);
            Shoot(f,2,10);
            f.StepEconomy();
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[1]).Mode, Is.EqualTo(ShieldMode.EnergyStalled));
            Assert.That(f.Economy[0].ShieldDamageIntercepted, Is.EqualTo(10));
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[0]).Current, Is.EqualTo(2230));
        }

        [Test]
        public void ShotsOnOppositeSidesOfSharedCutoffSeeDifferentShieldState()
        {
            using var f = ShieldWorld(8, 1f/30);
            Shoot(f,2,10,offset:-19);
            Shoot(f,1,10);
            f.StepEconomy();
            Assert.That(f.Economy[0].EnergyPoweredSeconds, Is.EqualTo(1f/60).Within(.00001));
            Assert.That(f.Economy[0].EnergyStalled, Is.True);
            Assert.That(f.Economy[0].ShieldDamageIntercepted, Is.EqualTo(10));
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[0]).Current, Is.EqualTo(2230));
        }

        [Test]
        public void TerrainImpactBeforeDomeDoesNotSpendShieldHealth()
        {
            using var f = new CombatTestWorld(new[] { Seat(0,110), Seat(4) },
                terrain: (x,z) => new MapCell(x == 3 ? ElevationTier.Plateau : ElevationTier.Plains),
                configure: a =>
                {
                    Quiet(a);
                    if (a.UnitId == 101) a.Economy.EnergyGeneration = 20;
                });
            f.Place(f.Units[0], 30,14);
            f.Place(f.Units[1], 30,15);
            Shoot(f,1,10,offset:-20,speed:900);
            f.StepEconomy();
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[1]).Current, Is.EqualTo(300));
            Assert.That(f.Manager.GetBuffer<Projectile>(f.Match).Length, Is.Zero);
            Assert.That(f.Economy[0].ShieldDamageIntercepted, Is.Zero);
        }

        [Test]
        public void ExactDepletionFundsTheTickAndThenLatches()
        {
            var owner = Seat(0, 166);
            owner.StartingEnergy = 6f / 30;
            using var f = new CombatTestWorld(new[] { owner, Seat(4) }, configure: unit =>
            {
                Quiet(unit);
                if (unit.UnitId != 166) return;
                unit.Economy.EnergyUpkeep = 10;
                unit.Economy.ShieldHealth = 30;
                unit.Economy.ShieldRecharge = 30;
                unit.Economy.ShieldRadius = 8;
            });
            f.Place(f.Units[0], 22, 14);
            f.Place(f.Units[1], 64f / 3, 20);
            Shoot(f,1,10);
            f.StepEconomy();
            Assert.That(f.Economy[0].CoreEnergyGeneration, Is.EqualTo(4));
            Assert.That(f.Economy[0].EnergyPoweredSeconds, Is.EqualTo(1f / 30).Within(.000001));
            Assert.That(f.Economy[0].EnergyStored, Is.Zero.Within(.000001));
            Assert.That(f.Economy[0].EnergyStalled, Is.True);
            Assert.That(f.Economy[0].ShieldDamageIntercepted, Is.EqualTo(10));
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[1]).Mode, Is.EqualTo(ShieldMode.EnergyStalled));
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[0]).Current, Is.EqualTo(4400));
            Shoot(f,2,10);
            f.StepEconomy();
            Assert.That(f.Economy[0].EnergyPoweredSeconds, Is.Zero);
            Assert.That(f.Economy[0].EnergySpent, Is.Zero);
            Assert.That(f.Economy[0].EnergyStored, Is.EqualTo(4f / 30).Within(.000001));
            Assert.That(f.Economy[0].ShieldDamageIntercepted, Is.EqualTo(10));
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[0]).Current, Is.EqualTo(4390));
        }

        [Test]
        public void FriendlyAndOutboundShotsDoNotHitDome()
        {
            using var f = ShieldWorld();
            Shoot(f,1,10,team:0);
            Shoot(f,2,10,offset:2);
            f.StepEconomy();
            Assert.That(f.Economy[0].ShieldDamageIntercepted, Is.Zero);
            Assert.That(f.Manager.GetComponentData<EnergyShield>(f.Units[1]).Current, Is.EqualTo(30));
            Assert.That(f.Manager.GetBuffer<Projectile>(f.Match).Length, Is.EqualTo(2));
        }
    }
}

using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class DomainWeaponTests
    {
        [TestCase(false)] [TestCase(true)]
        public void WaterborneShotStopsAtDryCellAndFiltersDirectAndSplash(bool island)
        {
            var left = CombatTestWorld.Seat(0,0,1,troops:0);
            var right = CombatTestWorld.Seat(4,4,1,201);
            using var f = new CombatTestWorld(new[]{left,right},8,4,(x,z) =>
                new MapCell(island && x == 2 ? ElevationTier.Plains : ElevationTier.Shallows),a =>
            {
                StreamingEconomyTests.Quiet(a);
                if (a.UnitId == 201) CombatTestWorld.SetDomain(a, CombatDomain.SeaSurface);
            });
            // Land bystander intersects the segment and lies within splash distance of the ship.
            f.Place(f.Units[2],15,6);
            float shipHealth = f.Manager.GetComponentData<Health>(f.Units[1]).Current;
            float bystanderHealth = f.Manager.GetComponentData<Health>(f.Units[2]).Current;
            f.Manager.GetBuffer<Projectile>(f.Match).Add(new Projectile
            {
                LaunchTick=1, ShotId=1, Team=0, Lifetime=1, Damage=37, SplashRadius=5,
                Origin=new float3(2,3,6), Velocity=new float3(600,0,0),
                Waterborne=true, TargetDomains=CombatDomainMask.SeaSurface
            });
            f.Step();
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[1]).Current,Is.EqualTo(shipHealth-(island ? 0 : 37)));
            Assert.That(f.Manager.GetComponentData<Health>(f.Units[2]).Current,Is.EqualTo(bystanderHealth));
            Assert.That(f.Manager.GetBuffer<Projectile>(f.Match).Length,Is.Zero);
        }

        [Test]
        public void AcquisitionAndDamageFollowRosterMatrix(
            [Values(101,103,104,105,305)] int shooterId,
            [Values] CombatDomain target) =>
            CheckDomain(shooterId, target, HeightBand.HighAir);

        [Test]
        public void PlateauOccludesTheSameAirPairWhenBothFlyLow() =>
            CheckDomain(105, CombatDomain.Air, HeightBand.LowAir);

        static void CheckDomain(int shooterId, CombatDomain target, HeightBand airBand)
        {
            ushort core = (ushort)(shooterId / 100 * 100 + 1);
            var left = CombatTestWorld.Seat(0,1,1,core,troops:0);
            if (shooterId != core) left.Loadout = new[] { left.Loadout[0], new StartingUnit { UnitId=(ushort)shooterId,Count=1 } };
            var right = CombatTestWorld.Seat(4,4,1,201,troops:0);
            using var f = new CombatTestWorld(new[]{left,right},8,4,(x,z) => new MapCell(
                x == 2 && shooterId == 105 ? ElevationTier.Plateau : (x == 0 || (x == 4 && target == CombatDomain.Land) ? ElevationTier.Shallows : ElevationTier.Seabed)),a =>
            {
                a.Combat.MoveSpeed = 0;
                if (a.UnitId == shooterId) a.Weapon.Range = 24;
                a.Combat.RadarRange = a.Combat.SonarRange = 32;
                if (a.UnitId != shooterId) a.Weapon.Mode = WeaponMode.None;
                if (a.UnitId == 201)
                {
                    CombatTestWorld.SetDomain(a, target);
                    if (target == CombatDomain.Air) a.Space.Band = airBand;
                }
            });
            var victim = f.Units[^1];
            var shooter = f.Units[^2];
            var before = f.Manager.GetComponentData<Health>(victim).Current;
            f.Step();
            bool allowed = shooterId == 105 ? target == CombatDomain.Air && airBand == HeightBand.HighAir :
                shooterId == 104 ? target == CombatDomain.Submerged || target == CombatDomain.SeaSurface :
                target == CombatDomain.Land || target == CombatDomain.SeaSurface;
            Assert.That(f.Manager.GetComponentData<WeaponState>(shooter).TargetId != 0,Is.EqualTo(allowed));
            f.Step(140);
            Assert.That(f.Manager.GetComponentData<Health>(victim).Current < before,Is.EqualTo(allowed));
        }
    }
}

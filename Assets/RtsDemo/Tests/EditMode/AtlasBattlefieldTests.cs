using NUnit.Framework;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AtlasBattlefieldTests
    {
        [Test]
        public void DeliveredTankAcquiresAVisibleCoreAndItsFirstRoundDealsDamage()
        {
            using var world = new CombatTestWorld(new[]
            {
                CombatTestWorld.Funded(0, 2, 3, 175, 108),
                CombatTestWorld.Funded(4, 12, 3)
            });
            var manager = world.Manager;
            var target = world.Units[2];
            world.Place(world.Units[0], 10, 14);
            world.Place(world.Units[1], 22, 14);
            world.Place(target, 46, 14);
            manager.AddBuffer<ProductionDelivery>(world.Match);
            manager.AddBuffer<ProjectileEvidence>(world.Match);
            manager.GetBuffer<FactoryRetoolCommand>(world.Match).Add(new FactoryRetoolCommand
            {
                FactorySimId = 2, TargetUnitId = 111, NewOrderId = 1, ExitPosition = new float2(34, 14)
            });
            world.StepEconomy(300);
            var delivery = manager.GetBuffer<ProductionDelivery>(world.Match);
            Assert.That(delivery.Length, Is.EqualTo(1));
            var tank = delivery[0].Unit;
            uint id = delivery[0].SimId;
            Assert.That(manager.GetComponentData<UnitIdentity>(tank).UnitId, Is.EqualTo(111));
            Assert.That(manager.HasComponent<FactoryEgress>(tank), Is.True);
            Assert.That(manager.GetComponentData<TeamIntel>(target).Team0.Mask, Is.EqualTo(IntelMask.None));
            Assert.That(manager.GetComponentData<WeaponState>(tank).ShotCount, Is.Zero);
            uint shot = 0, contact = 0;
            for (int i = 0; i < 150; i++)
            {
                world.StepEconomy();
                if (contact == 0 && (manager.GetComponentData<TeamIntel>(target).Team0.Mask & IntelMask.Optical) != 0)
                    contact = world.State.Tick;
                foreach (var record in manager.GetBuffer<ProjectileEvidence>(world.Match))
                {
                    if (record.Source != id) continue;
                    Assert.That(record.Target, Is.EqualTo(manager.GetComponentData<SimId>(target).Value));
                    if (record.Kind == ProjectileEvent.Launch)
                    {
                        Assert.That(contact, Is.Positive);
                        Assert.That(world.Orders[0].DepartedTick, Is.Positive);
                        Assert.That(manager.HasComponent<FactoryEgress>(tank), Is.False);
                        Assert.That(record.Origin.x, Is.GreaterThanOrEqualTo(30));
                        Assert.That(manager.GetComponentData<WeaponState>(tank).LastFireTick, Is.EqualTo(record.Tick));
                        shot = record.Shot;
                    }
                    if (record.Kind != ProjectileEvent.Hit) continue;
                    Assert.That(shot, Is.Positive);
                    Assert.That(record.Shot, Is.EqualTo(shot));
                    Assert.That(record.Damage, Is.EqualTo(40));
                    Assert.That(manager.GetComponentData<Health>(target).Current, Is.EqualTo(3160));
                    Assert.That(manager.GetComponentData<WeaponState>(tank).ShotCount, Is.EqualTo(1));
                    return;
                }
            }
            Assert.Fail("出厂的轻型坦克未在限定步数内命中敌方核心。");
        }
    }
}

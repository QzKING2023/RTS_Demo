using NUnit.Framework;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class TeamIntelTests
    {
        [TestCase(CombatDomain.SeaSurface,false)]
        [TestCase(CombatDomain.Air,false)]
        [TestCase(CombatDomain.Submerged,true)]
        public void OnlyUnderwaterObserversIdentifySubmarines(CombatDomain observer,bool visible)
        {
            var seats = new[]{CombatTestWorld.Seat(0,1,1,troops:0),CombatTestWorld.Seat(4,2,1,201,troops:0)};
            using var f = new CombatTestWorld(seats,6,3,(x,z)=>new MapCell(ElevationTier.Seabed),a=>
            {
                StreamingEconomyTests.Quiet(a);
                CombatTestWorld.SetDomain(a, a.UnitId == 101 ? observer : CombatDomain.Submerged);
                a.Combat.RadarRange=32;
                a.Combat.SonarRange=0;
            });
            f.Step();
            Assert.That(f.Manager.GetComponentData<TeamIntel>(f.Units[1]).Team0.Mask,
                Is.EqualTo(visible ? IntelMask.Optical : IntelMask.None));
        }

        [Test]
        public void RadarEchoUsesResolvedVelocityAndDisappearsOnRangeExit()
        {
            var seats=new[]{CombatTestWorld.Seat(0,1,1,troops:0),CombatTestWorld.Seat(4,3,1,301,troops:0)};
            using var f=new CombatTestWorld(seats,configure:a=>
            {
                a.Weapon.Mode=WeaponMode.None;
                a.Combat.OpticalRange=0;
                if (a.UnitId==101) { a.Combat.MoveSpeed=0; a.Combat.RadarRange=9; }
            });
            var unit=f.Units[1];
            f.Manager.SetComponentData(unit,new LandOrder { HasGoal=true,GoalCell=new int2(3,1) });
            f.Step();
            Assert.That(f.Manager.GetComponentData<TeamIntel>(unit).Team0.Velocity,Is.EqualTo(float2.zero));
            f.Manager.SetComponentData(unit,new LandOrder { HasGoal=true,GoalCell=new int2(5,1) });
            var start=f.Pose(1).Position;
            f.Step();
            var echo=f.Manager.GetComponentData<TeamIntel>(unit).Team0;
            Assert.That(echo.Mask,Is.EqualTo(IntelMask.Radar));
            Assert.That(echo.Position,Is.EqualTo(f.Pose(1).Position));
            Assert.That(echo.Velocity,Is.EqualTo((echo.Position-start)*MatchState.TickRate));
            f.Step(30);
            Assert.That(f.Manager.GetComponentData<TeamIntel>(unit).Team0,Is.EqualTo(default(IntelEcho)));
        }

        [Test]
        public void ActiveSensorsRespectDomainPowerAndInclusiveRange([Values] CombatDomain domain)
        {
            var seats = new[]{CombatTestWorld.Seat(0,1,1,troops:0),CombatTestWorld.Seat(4,4,1,201,troops:0)};
            using var f = new CombatTestWorld(seats,8,4,(x,z) => new MapCell(x == 4 && domain == CombatDomain.Submerged ?
                ElevationTier.Seabed : ElevationTier.Shallows),a =>
            {
                a.Combat.MoveSpeed = 0;
                a.Weapon.Mode = WeaponMode.None;
                a.Combat.OpticalRange = 0;
                a.Combat.RadarRange = a.Combat.SonarRange = 12;
                if (a.UnitId == 201) CombatTestWorld.SetDomain(a, domain);
                if (a.UnitId == 101) a.Economy.EnergyUpkeep = 10;
            });
            var expected = domain == CombatDomain.Submerged ? IntelMask.Sonar : domain == CombatDomain.SeaSurface ?
                IntelMask.Radar | IntelMask.Sonar : IntelMask.Radar;
            IntelMask Read()
            {
                f.Step();
                return f.Manager.GetComponentData<TeamIntel>(f.Units[1]).Team0.Mask;
            }
            Assert.That(Read(),Is.EqualTo(expected));
            f.Manager.SetComponentData(f.Units[0],new EnergyConsumer { Stalled=true, PoweredSeconds=.01f });
            Assert.That(Read(),Is.EqualTo(expected));
            f.StepEconomy();
            Assert.That(Read(),Is.EqualTo(IntelMask.None));
            f.Manager.SetComponentData(f.Units[0],new EnergyConsumer { Paused=true, PoweredSeconds=1 });
            Assert.That(Read(),Is.EqualTo(IntelMask.None));
            f.Manager.SetComponentData(f.Units[0],new EnergyConsumer());
            Assert.That(Read(),Is.EqualTo(expected));
            f.Place(f.Units[1],18.01f,6);
            Assert.That(Read(),Is.EqualTo(IntelMask.None));
        }

        [Test]
        public void AlliedSeatSharesRadarOverCliffWhileEnemyIdentityRemainsHidden()
        {
            var seats = new[]{CombatTestWorld.Seat(4,1,1,201,troops:0),CombatTestWorld.Seat(5,1,3,201,troops:0),
                CombatTestWorld.Seat(0,4,1,301,troops:0),CombatTestWorld.Seat(1,8,4,301,troops:0)};
            foreach (int i in new[]{0,1,2,3}) { seats[i].OverrideTeam=true; seats[i].TeamIndex=(byte)(i/2); }
            using var f = new CombatTestWorld(seats,12,6,(x,z)=>new MapCell(x==2 ? ElevationTier.Plateau : ElevationTier.Plains),a =>
            {
                a.Combat.MoveSpeed=0;
                a.Combat.OpticalRange=32;
                a.Weapon.Mode = a.UnitId == 201 ? WeaponMode.Indirect : WeaponMode.None;
                if (a.UnitId == 201) a.Economy.EnergyUpkeep=1;
            });
            // 生成顺序按席位排序。先确认敌方目标和两座供电雷达的归属。
            for (int i = 0; i < 4; i++)
            {
                var owner = f.Manager.GetComponentData<UnitSeatTeam>(f.Units[i]);
                Assert.That(owner.SeatIndex, Is.EqualTo(i < 2 ? i : i + 2));
                Assert.That(owner.TeamIndex, Is.EqualTo(i < 2 ? 1 : 0));
                Assert.That(f.Manager.GetComponentData<UnitIdentity>(f.Units[i]).UnitId, Is.EqualTo(i < 2 ? 301 : 201));
            }
            f.Manager.SetComponentData(f.Units[2],new EnergyConsumer { Paused=true });
            f.Step();
            Assert.That(f.Manager.GetComponentData<TeamIntel>(f.Units[0]).Team0.Mask,Is.EqualTo(IntelMask.Radar));
            f.Manager.SetComponentData(f.Units[3],new EnergyConsumer { Paused=true });
            f.Step();
            Assert.That(f.Manager.GetComponentData<TeamIntel>(f.Units[0]).Team0.Mask,Is.EqualTo(IntelMask.None));
            f.Place(f.Units[0],7,6);
            f.Step();
            Assert.That(f.Manager.GetComponentData<TeamIntel>(f.Units[0]).Team0.Mask,Is.EqualTo(IntelMask.Optical));
        }
    }
}

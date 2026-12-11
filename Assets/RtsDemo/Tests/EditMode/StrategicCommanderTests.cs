using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class StrategicCommanderTests
    {
        [TestCase(TacticalRole.DirectFrontline)]
        [TestCase(TacticalRole.MobileRaid)]
        [TestCase(TacticalRole.IndirectArtillery)]
        [TestCase(TacticalRole.HeavyBreacher)]
        [TestCase(TacticalRole.AAInterceptor)]
        [TestCase(TacticalRole.AntiSub)]
        [TestCase(TacticalRole.ReconSensor)]
        public void ThreatChangesRequestedRole(TacticalRole role)
        {
            var o=new StrategicObservation {CellSize=1};
            var contact=new Contact {Echo=new IntelEcho {Mask=IntelMask.Optical,Position=new float2(10,10)}};
            o.Contacts.Add(contact);
            int baseline=StrategicCommander.Evaluate(o).RoleWeights[(int)role];
            switch(role)
            {
                case TacticalRole.DirectFrontline: contact.Echo.Position=new float2(1,0); break;
                case TacticalRole.MobileRaid: contact.Structure=true; break;
                case TacticalRole.IndirectArtillery: contact.Structure=true; contact.Terrain=ElevationTier.Plateau; break;
                case TacticalRole.HeavyBreacher: contact.Shield=true; break;
                case TacticalRole.AAInterceptor: contact.Domain=CombatDomain.Air; break;
                case TacticalRole.AntiSub: contact.Echo.Mask=IntelMask.Sonar; contact.Terrain=ElevationTier.Seabed; break;
                case TacticalRole.ReconSensor: contact.Echo.Mask=IntelMask.Radar; break;
            }
            o.Contacts[0]=contact;
            var plan=StrategicCommander.Evaluate(o);
            Assert.That(plan.RoleWeights[(int)role],Is.GreaterThan(baseline));
            if(role==TacticalRole.ReconSensor)
            {
                o.Contacts.Clear();
                Assert.That(StrategicCommander.Evaluate(o).RoleWeights[(int)role],Is.GreaterThan(baseline));
            }
            if(role==TacticalRole.AAInterceptor) Assert.That(plan.Domains.HasFlag(CombatDomainMask.Air),Is.True);
            if(role==TacticalRole.AntiSub) Assert.That(plan.Domains.HasFlag(CombatDomainMask.SeaSurface),Is.True);
        }

        [TestCase(true,0)]
        [TestCase(false,1)]
        public void DeficitRequestsRecoveryAndDefersTier(bool stalled,int reserve)
        {
            var o=new StrategicObservation {CombatCount=3, FactoryTier=TechTier.T2, Economy=new SeatEconomy {
                UsesEnergy=true,EnergyStalled=stalled,EnergyStored=reserve,EnergyGeneration=10,
                PendingRecoveryEnergyDemand=20,MassStored=100,MassThrottle=1}};
            var plan=StrategicCommander.Evaluate(o);
            Assert.That(plan.Power && plan.Recovery,Is.True);
            Assert.That(plan.TargetTier,Is.EqualTo(TechTier.T2));
            o.Economy.EnergyStalled=false;
            o.Economy.EnergyGeneration=20;
            Assert.That(StrategicCommander.Evaluate(o).Recovery,Is.False);
            Assert.That(StrategicCommander.Evaluate(o).TargetTier,Is.EqualTo(TechTier.T3));
            o.CombatCount=0;
            Assert.That(StrategicCommander.Evaluate(o).TargetTier,Is.EqualTo(TechTier.T2));
        }

        [Test]
        public void RegisteredSecondDoctrineReceivesSeatPlan()
        {
            using var w=new CombatTestWorld(new[]{CombatTestWorld.Seat(0,2,2,201,troops:0),CombatTestWorld.Funded(4,14,2)});
            var doctrine=new StrategicIntelTests.Observer();
            w.Ai.Registry.Register(doctrine);
            w.EnableAi(19,0);
            w.Ai.Update();
            Assert.That(doctrine.Context.Seat.Faction,Is.EqualTo(Faction.Lattice));
            Assert.That(doctrine.Plan.Objective,Is.EqualTo(AiObjectiveKind.Scout));
        }
    }
}

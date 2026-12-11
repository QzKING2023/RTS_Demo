using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class LatticeDoctrineTests
    {
        [Test]
        public void CoreOnlyOpeningEstablishesEconomy()
        {
            var seat=CombatTestWorld.Seat(0,3,3,201,troops:0);
            seat.StartingMass=seat.MassStorageCap=210;
            seat.StartingEnergy=seat.EnergyStorageCap=720;
            using var w=new CombatTestWorld(new[]{seat,CombatTestWorld.Seat(4,24,3,troops:0)},28,10,deposits:new[]{new int2(3,4)});
            w.EnableAi(42,0);
            for(int i=0;i<6000 && !w.Events.Any(e=>e.EventKind==AiEventKind.ProductionOrdered && e.UnitId==206);i++) w.StepAiFull();
            Assert.That(w.Events.Any(e=>e.EventKind==AiEventKind.ProductionOrdered && e.UnitId==206),Is.True);
            Assert.That(w.Economy[0].DegenerationCount,Is.Zero);
        }

        static CombatTestWorld Scenario(ushort[] roster,System.Func<int,int,RtsDemo.Map.MapCell> terrain=null)
        {
            var seat=CombatTestWorld.Seat(0,2,3,201,troops:0);
            seat.Loadout=seat.Loadout.Concat(roster.Select(id=>new StartingUnit {UnitId=id,Count=1})).ToArray();
            seat.StartingMass=seat.MassStorageCap=100000;
            seat.StartingEnergy=seat.EnergyStorageCap=100000;
            var w=new CombatTestWorld(new[]{seat,CombatTestWorld.Seat(4,37,3,troops:0)},40,12,terrain,configure:a=> { if(a.UnitId==101) { a.Combat.MoveSpeed=0; a.Combat.MaxHealth=1000000; a.Weapon=default; } });
            w.EnableAi(42,0);
            return w;
        }

        [Test]
        public void PodProducedByConnectedGateShortensForwardGateRoute()
        {
            using var w=Scenario(new ushort[]{213,213,208,206,209});
            for(int i=0;i<4;i++) w.Place(w.Units[i],10+12*i,14);
            w.Manager.SetComponentData(w.Units[3],new WarGateState {Tier=RtsDemo.Core.TechTier.T2});
            w.StepAiFull();
            int initial=w.Manager.GetComponentData<LatticeConnection>(w.Units[3]).Hops;
            Assert.That(initial,Is.EqualTo(2));
            for(int i=0;i<2400 && !w.Events.Any(e=>e.EventKind==AiEventKind.SubCoreDeployed);i++) w.StepAiFull();
            var deploy=w.Events.Single(e=>e.EventKind==AiEventKind.SubCoreDeployed);
            Assert.That(deploy.UnitId,Is.EqualTo(211));
            Assert.That(w.Events.Any(e=>e.EventKind==AiEventKind.ProductionOrdered && e.UnitId==212 && e.Tick<deploy.Tick),Is.True);
            int after=w.Manager.GetComponentData<LatticeConnection>(w.Units[3]).Hops;
            Assert.That(LatticeNetwork.Efficiency(after),Is.GreaterThan(LatticeNetwork.Efficiency(initial)));
        }

        [Test]
        public void DamagedBridgeIsRebuiltAroundBlockingCliff()
        {
            using var w=Scenario(new ushort[]{208,206,209,209,209},(x,y)=>new RtsDemo.Map.MapCell(
                x==4 && y==3?RtsDemo.Core.ElevationTier.Plateau:RtsDemo.Core.ElevationTier.Plains));
            w.Place(w.Units[1],38,14);
            w.StepAiFull();
            Assert.That(w.Manager.GetComponentData<LatticeConnection>(w.Units[1]).Disconnected,Is.True);
            for(int i=0;i<3000 && w.Manager.GetComponentData<LatticeConnection>(w.Units[1]).Disconnected;i++) w.StepAiFull();
            Assert.That(w.Manager.GetComponentData<LatticeConnection>(w.Units[1]).Disconnected,Is.False);
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o=>o.UnitId==213 && o.Status==WorkStatus.Complete),Is.True);
        }

        [Test]
        public void BrokenSubnetReportsOnceWhileSurvivingRootProduces()
        {
            using var w=Scenario(new ushort[]{213,208,211,208,206,209});
            w.Place(w.Units[1],22,14);
            w.Place(w.Units[2],34,14);
            w.Place(w.Units[3],82,14);
            w.Place(w.Units[4],90,14);
            w.StepAiFull();
            w.Kill(1);
            for(int i=0;i<180;i++) w.StepAiFull();
            Assert.That(w.Events.Count(e=>e.EventKind==AiEventKind.LatticeDisconnected && e.ActorSimId==3),Is.EqualTo(1));
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o=>o.ProducerId==5 && o.Kind==WorkKind.Production && o.Progress>0),Is.True);
        }

        [Test]
        public void IndependentUpgradeRequestsAdvanceConnectedGateThroughAllRanks()
        {
            using var w=Scenario(new ushort[]{208,208,206,214,214,209,209,209});
            w.Place(w.Units[2],125,14);
            for(int i=0;i<4000 && w.Manager.GetComponentData<WarGateState>(w.Units[1]).Tier!=RtsDemo.Core.TechTier.Experimental;i++)
                w.StepAiFull();
            var upgrades=w.Events.Where(e=>e.ActorSimId==2 && e.EventKind==AiEventKind.TierRequested).Select(e=>(int)e.TechTier).ToArray();
            CollectionAssert.AreEqual(new[]{2,3,4},upgrades);
            Assert.That(w.Events.Any(e=>e.ActorSimId==3 && e.EventKind==AiEventKind.TierRequested && e.Tick==1),Is.False);
        }

        [Test]
        public void VisibleThreatAndSurplusBuildShield()
        {
            using var w=Scenario(new ushort[]{208,206,209,209,209});
            w.StepFull(15);
            var enemy=w.Units[w.Units.Length-1];
            w.Manager.SetComponentData(enemy,new RtsDemo.Units.TeamIntel {Team0=new RtsDemo.Units.IntelEcho {
                Mask=RtsDemo.Units.IntelMask.Optical,Position=w.Pose(0).Position+new float2(8,0)}});
            w.StepAiFull();
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o=>o.Kind==WorkKind.Construction && o.UnitId==210),Is.True);
        }

        [Test]
        public void HiddenEnemyRelocationPreservesDoctrineOrders()
        {
            using var a=Scenario(new ushort[]{208,206});
            using var b=Scenario(new ushort[]{208,206});
            b.Place(b.Units[b.Units.Length-1],130,30);
            a.StepAiFull();
            b.StepAiFull();
            CollectionAssert.AreEqual(a.Events,b.Events);
        }

        [Test]
        public void StallPausesShieldsAndBuildsEnoughGenerationToResume()
        {
            using var w=Scenario(new ushort[]{209,210,210});
            var economies=w.Economy;
            var seat=economies[0]; seat.EnergyStored=0; economies[0]=seat;
            w.StepFull();
            Assert.That(w.Economy[0].EnergyStalled,Is.True);
            w.StepAiFull();
            Assert.That(w.Events.Any(e=>e.EventKind==AiEventKind.DemandPaused),Is.True);
            for(int i=0;i<1800 && !w.Events.Any(e=>e.EventKind==AiEventKind.DemandResumed && e.ActorSimId!=0);i++)
                w.StepAiFull();
            Assert.That(w.Economy[0].EnergyGeneration,Is.GreaterThan(12));
            Assert.That(w.Events.Any(e=>e.EventKind==AiEventKind.DemandResumed && e.ActorSimId!=0),Is.True);
        }

        [TestCase(202,1),TestCase(203,2),TestCase(204,3),TestCase(205,2)]
        [TestCase(214,1),TestCase(215,2),TestCase(216,3),TestCase(217,4)]
        public void GateAcceptsEachRequestedRoleAtLocalTier(int product,int rank)
        {
            using var w=Scenario(new ushort[]{208,206,209},(x,y)=>new RtsDemo.Map.MapCell(
                y>=4?RtsDemo.Core.ElevationTier.Seabed:RtsDemo.Core.ElevationTier.Plains));
            var tier=(RtsDemo.Core.TechTier)rank;
            w.Manager.SetComponentData(w.Units[1],new WarGateState {Tier=tier});
            var role=product switch {
                202=>RtsDemo.Core.TacticalRole.ReconSensor,203=>RtsDemo.Core.TacticalRole.MobileRaid,
                204=>RtsDemo.Core.TacticalRole.AntiSub,205=>RtsDemo.Core.TacticalRole.AAInterceptor,
                214=>RtsDemo.Core.TacticalRole.DirectFrontline,215=>RtsDemo.Core.TacticalRole.IndirectArtillery,
                _=>RtsDemo.Core.TacticalRole.HeavyBreacher };
            w.Ai.Registry.Register(new StrategicIntelTests.PlanOverride(RtsDemo.Core.Faction.Lattice,new LatticeFactionDoctrine(),
                p=> {p.RoleWeights[(int)role]=100; p.TargetTier=tier;}));
            w.StepAiFull();
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o=>o.ProducerId==2 && o.Kind==WorkKind.Production &&
                o.UnitId==product && o.Progress>0),Is.True);
        }
    }
}

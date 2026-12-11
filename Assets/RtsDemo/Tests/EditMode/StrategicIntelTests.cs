using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class StrategicIntelTests
    {
        internal sealed class Observer : IFactionDoctrine
        {
            public Faction Faction => Faction.Lattice;
            public DoctrineContext Context;
            public StrategicPlan Plan;
            public void Apply(in StrategicPlan plan,DoctrineContext context) {Context=context; Plan=plan;}
        }

        static CombatTestWorld Observe(out Observer observer)
        {
            var world=new CombatTestWorld(new[]{CombatTestWorld.Seat(0,1,1,201,troops:0),
                CombatTestWorld.Seat(4,14,1,troops:0)},terrain:(x,y)=>new MapCell(y==6?ElevationTier.Seabed:ElevationTier.Plains));
            observer=new Observer();
            world.Ai.Registry.Register(observer);
            world.EnableAi(18,0);
            return world;
        }

        [TestCase(IntelMask.Optical,1)]
        [TestCase(IntelMask.Radar,1)]
        [TestCase(IntelMask.Sonar,6)]
        [TestCase(IntelMask.Sonar,1)]
        public void ObservationUsesOnlyPermittedContactData(IntelMask mask,int row)
        {
            using var w=Observe(out var observer);
            var enemy=w.Units[1];
            var identity=w.Manager.GetComponentData<UnitIdentity>(enemy);
            identity.Domain=CombatDomain.Air; identity.Role=TacticalRole.AAInterceptor;
            w.Manager.SetComponentData(enemy,identity);
            var echo=new IntelEcho {Mask=mask,Position=new float2(46,row*4+2),Velocity=new float2(1,-2)};
            w.Manager.SetComponentData(enemy,new TeamIntel {Team0=echo});
            w.Ai.Update();
            var contacts=observer.Context.Observation.Contacts;
            if(mask==IntelMask.Sonar && row==1) {Assert.That(contacts,Is.Empty); return;}
            Assert.That(contacts.Count,Is.EqualTo(1));
            var c=contacts.Single();
            Assert.That(c.Echo,Is.EqualTo(echo));
            Assert.That(c.Terrain,Is.EqualTo(row==6?ElevationTier.Seabed:ElevationTier.Plains));
            if(mask==IntelMask.Optical)
            {
                Assert.That(c.Domain,Is.EqualTo(identity.Domain));
                Assert.That(c.Role,Is.EqualTo(identity.Role));
                Assert.That(c.Tier,Is.EqualTo(identity.Tier));
                Assert.That(c.Health,Is.EqualTo(w.Manager.GetComponentData<Health>(enemy).Current));
                Assert.That(c.Core,Is.True);
            }
            else Assert.That(c,Is.EqualTo(new Contact { Echo=echo,Terrain=c.Terrain }));
            w.Manager.SetComponentData(enemy,new TeamIntel());
            w.Ai.Update();
            Assert.That(observer.Context.Observation.Contacts,Is.Empty);
            Assert.That(observer.Context.Observation.Influence.Threat.Sum(),Is.Zero);
        }

        [Test]
        public void ObservationCountsRenumberedUnarmedReconAndExcludesUnarmedEngineer()
        {
            var seat=CombatTestWorld.Funded(0,3,3,201,402,206);
            seat.Faction=Faction.Lattice;
            using var w=new CombatTestWorld(new[]{seat,CombatTestWorld.Seat(4,14,3,troops:0)},configure:a=>
            {
                if(a.UnitId==202) { a.UnitId=402; a.Weapon=default; }
                if(a.UnitId==206) a.Weapon=default;
            });
            var observer=new Observer();
            w.Ai.Registry.Register(observer);
            w.EnableAi(18,0);
            w.Ai.Update();
            var observation=observer.Context.Observation;
            Assert.That(observation.CombatCount,Is.EqualTo(1));
            Assert.That(observation.RoleCounts[(int)TacticalRole.ReconSensor],Is.EqualTo(1));
        }

        [Test]
        public void HiddenChangesLeavePlanOrdersAndTimelineIdentical()
        {
            using var a=Observe(out var first);
            using var b=Observe(out var second);
            b.Place(b.Units[1],42,18);
            b.Manager.SetComponentData(b.Units[1],new Health {Current=7});
            a.Ai.Update(); b.Ai.Update();
            foreach(var field in typeof(StrategicPlan).GetFields())
                Assert.That(field.GetValue(second.Plan),Is.EqualTo(field.GetValue(first.Plan)),field.Name);
            var seats=new[]{CombatTestWorld.Funded(0,2,2,101,111),CombatTestWorld.Funded(4,14,2)};
            using var x=new CombatTestWorld(seats);
            using var y=new CombatTestWorld(seats);
            y.Place(y.Units[2],42,18);
            y.Manager.SetComponentData(y.Units[2],new Health {Current=7});
            x.EnableAi(12,0); y.EnableAi(12,0);
            x.Ai.Update(); y.Ai.Update();
            CollectionAssert.AreEqual(x.Events,y.Events);
            Assert.That(x.Events.Length,Is.Positive);
            for(int i=0;i<2;i++) Assert.That(x.Manager.GetComponentData<LandOrder>(x.Units[i]),
                Is.EqualTo(y.Manager.GetComponentData<LandOrder>(y.Units[i])));
        }

        [Test]
        public void ControlledLandAndAirHoldWithoutGoals()
        {
            using var w=new CombatTestWorld(new[]{CombatTestWorld.Funded(0,2,2,101,111,105),CombatTestWorld.Funded(4,24,2)},width:28);
            w.EnableAi(1,0);
            var before=new[]{w.Pose(1).Position,w.Pose(2).Position};
            w.Step(15);
            Assert.That(w.Pose(1).Position,Is.EqualTo(before[0]));
            Assert.That(w.Pose(2).Position,Is.EqualTo(before[1]));
        }

        internal sealed class PlanOverride : IFactionDoctrine
        {
            public Faction Faction {get;}
            readonly IFactionDoctrine doctrine;
            readonly System.Action<StrategicPlan> configure;
            public StrategicObservation Observation;
            public PlanOverride(Faction faction,IFactionDoctrine doctrine=null,System.Action<StrategicPlan> configure=null)
            { Faction=faction; this.doctrine=doctrine; this.configure=configure; }
            public void Apply(in StrategicPlan plan,DoctrineContext context)
            {
                Observation=context.Observation;
                configure?.Invoke(plan);
                doctrine?.Apply(plan,context);
            }
        }

        [TestCase(Faction.Atlas,101,108),TestCase(Faction.Lattice,201,208),TestCase(Faction.Amalgam,301,301)]
        public void FactoryTierUsesOwnedAvailableProducer(Faction faction,int core,int producer)
        {
            var seat=CombatTestWorld.Seat(0,3,3,(ushort)core,troops:0);
            if(producer!=core)
                seat.Loadout=seat.Loadout.Concat(new[]{new StartingUnit {UnitId=(ushort)producer,Count=1}}).ToArray();
            using var w=new CombatTestWorld(new[]{seat,CombatTestWorld.Seat(4,14,3,troops:0)});
            var observer=new PlanOverride(faction);
            w.Ai.Registry.Register(observer);
            w.EnableAi(8,0);
            if(faction==Faction.Atlas) w.Manager.SetComponentData(w.Units[1],new UniversalFactoryState {BaseTier=TechTier.T3});
            if(faction==Faction.Lattice)
            {
                w.Manager.SetComponentData(w.Units[1],new WarGateState {Tier=TechTier.T3});
                w.Manager.SetComponentData(w.Units[1],new LatticeConnection {Hops=-1});
                w.Ai.Update();
                Assert.That((int)observer.Observation.FactoryTier,Is.Zero);
                w.Manager.SetComponentData(w.Units[1],new LatticeConnection {Hops=1});
            }
            w.Ai.Update();
            Assert.That(observer.Observation.FactoryTier,Is.EqualTo(faction==Faction.Amalgam?TechTier.Experimental:TechTier.T3));
        }
    }
}

using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    public class AmalgamDoctrineTests
    {
        [Test]
        public void CoreOnlyOpeningEstablishesEconomy()
        {
            var seat=CombatTestWorld.Seat(0,3,3,301,troops:0);
            seat.StartingMass=seat.MassStorageCap=210;
            seat.StartingEnergy=seat.EnergyStorageCap=720;
            using var w=new CombatTestWorld(new[]{seat,CombatTestWorld.Seat(4,24,3,troops:0)},28,10,deposits:new[]{new int2(3,4)});
            w.EnableAi(42,0);
            for(int i=0;i<6000 && !w.Events.Any(e=>e.EventKind==AiEventKind.ProductionOrdered && e.UnitId==307);i++) w.StepAiFull();
            Assert.That(w.Events.Any(e=>e.EventKind==AiEventKind.ProductionOrdered && e.UnitId==307),Is.True);
            Assert.That(w.Economy[0].DegenerationCount,Is.Zero);
        }

        static CombatTestWorld World(int mothers=1,params int2[] deposits)
        {
            var w=new CombatTestWorld(new[]{CombatTestWorld.Seat(0,3,3,301,mothers,0),
                CombatTestWorld.Seat(4,30,3,troops:0)},34,10,deposits:deposits);
            w.EnableAi(42,0);
            return w;
        }

        [TestCase(1),TestCase(160),TestCase(320),TestCase(520)]
        public void RoutineCystAndTroopSettlementRespectExactFloor(int floor)
        {
            foreach(ushort id in new ushort[]{307,311})
            foreach(int extra in new[]{34,35})
            {
                int2 deposit=new int2(5,3);
                using var w=World(1,deposit);
                var mother=w.Units[0];
                float mass=floor+extra;
                var tier=MotherMassRules.TierFor(mass);
                w.Manager.SetComponentData(mother,new MotherMassState {CurrentMass=mass,CurrentTier=tier,PeakTier=tier});
                w.Manager.SetComponentData(mother,new Health {Current=mass});
                w.Manager.GetBuffer<AmalgamFissionCommand>(w.Match).Add(new AmalgamFissionCommand {
                    MotherSimId=1,UnitId=id,SpawnCell=deposit,Sequence=1,ProtectTierFloor=1});
                w.Step();
                var settled=w.Manager.GetComponentData<MotherMassState>(mother);
                Assert.That(settled.CurrentMass,Is.EqualTo(extra==35?floor:mass));
                Assert.That(settled.DegenerationCount,Is.Zero);
            }
        }

        [TestCase(714,false),TestCase(715,true)]
        public void SecondaryMotherRequiresSplitAndReserve(int mass,bool expected)
        {
            using var w=World();
            var state=w.Manager.GetComponentData<MotherMassState>(w.Units[0]);
            state.CurrentMass=mass;
            w.Manager.SetComponentData(w.Units[0],state);
            w.Manager.SetComponentData(w.Units[0],new Health {Current=mass});
            w.StepAiFull();
            Assert.That(w.Manager.GetBuffer<SeatState>(w.Match)[0].LiveCores,Is.EqualTo(expected?2:1));
            Assert.That(w.Events.Count(e=>e.EventKind==AiEventKind.MotherMassFission && e.Tick==1 && e.UnitId==301),Is.EqualTo(expected?1:0));
        }

        [Test]
        public void SurvivorBindsNewCystToFreedDeposit()
        {
            var deposit=new int2(3,4);
            using var w=World(2,deposit);
            w.StepAiFull();
            var original=w.Find(w.State.NextSimId);
            Assert.That(w.Manager.GetComponentData<SiphonCystState>(original).ParentMotherId,Is.EqualTo(1));
            w.StepFull(30);
            Assert.That(w.Economy[0].MassGeneration,Is.EqualTo(4));
            Assert.That(w.Economy[0].TotalMassGenerated,Is.EqualTo(4).Within(.001));
            w.Kill(0);
            w.StepAiFull();
            Assert.That(w.Manager.HasComponent<Wreckage>(original),Is.True);
            Assert.That(w.Economy[0].MassGeneration,Is.Zero);
            Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[1]).CurrentMass,Is.EqualTo(560));
            for(int i=0;i<30;i++) w.StepAiFull();
            using var query=w.Manager.CreateEntityQuery(typeof(SiphonCystState));
            var replacement=query.GetSingleton<SiphonCystState>();
            Assert.That(replacement.DepositCell,Is.EqualTo(deposit));
            Assert.That(replacement.ParentMotherId,Is.EqualTo(2));
            Assert.That(w.Economy[0].MassGeneration,Is.EqualTo(4));
            double before=w.Economy[0].TotalMassGenerated;
            w.StepFull(30);
            Assert.That(w.Economy[0].TotalMassGenerated-before,Is.EqualTo(4).Within(.001));
            Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[1]).CurrentMass,
                Is.EqualTo(560-35+w.Economy[0].TotalMassGenerated-4+w.Economy[0].TotalMassReclaimed).Within(.01));
        }

        static Unity.Entities.Entity Wreck(CombatTestWorld w,float2 position)
        {
            var wreck=w.Manager.CreateEntity(typeof(SimId),typeof(RtsDemo.Units.UnitPose),typeof(RtsDemo.Units.UnitIdentity),typeof(Wreckage));
            w.Manager.SetComponentData(wreck,new SimId {Value=500});
            w.Manager.SetComponentData(wreck,new RtsDemo.Units.UnitPose {Position=position});
            w.Manager.SetComponentData(wreck,w.Manager.GetComponentData<RtsDemo.Units.UnitIdentity>(w.Units[0]));
            w.Manager.SetComponentData(wreck,new Wreckage {MassValue=60});
            return wreck;
        }

        [Test]
        public void VisibleWreckDrawsMotherIntoPhysicalContact()
        {
            using var w=World();
            var wreck=Wreck(w,new float2(14,21));
            for(int i=0;i<250 && w.Manager.Exists(wreck);i++) w.StepAiFull();
            Assert.That(w.Manager.Exists(wreck),Is.False);
            Assert.That(w.Economy[0].TotalMassReclaimed,Is.EqualTo(60));
            Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[0]).LastFedTick,Is.Positive);
        }

        [Test]
        public void HiddenWreckDoesNotChangeCommands()
        {
            using var control=World();
            using var variant=World();
            Wreck(variant,new float2(90,14));
            control.StepAiFull();
            variant.StepAiFull();
            CollectionAssert.AreEqual(control.Events,variant.Events);
        }

        [Test]
        public void EnemyDamageStartsOneDegenerationEpisodeAndSafeFeedingRestoresTier()
        {
            using var w=World();
            var pose=w.Pose(0);
            w.Manager.GetBuffer<Projectile>(w.Match).Add(new Projectile {ShotId=1,Team=1,LaunchTick=1,
                Origin=pose.Center,
                TargetDomains=RtsDemo.Core.CombatDomainMask.Land,Damage=70,Lifetime=1});
            w.StepAiFull();
            Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[0]).IsDegenerated,Is.True);
            for(int i=0;i<16;i++) w.StepAiFull();
            Assert.That(w.Events.Any(e=>e.Objective==AiObjectiveKind.Defend && e.EventKind==AiEventKind.ObjectiveAssigned),Is.True);
            Wreck(w,w.Pose(0).Position);
            w.StepAiFull();
            Assert.That(w.Manager.GetComponentData<MotherMassState>(w.Units[0]).IsDegenerated,Is.False);
            Assert.That(w.Events.Count(e=>e.EventKind==AiEventKind.MotherMassDegeneration && e.Tick==1),Is.EqualTo(1));
        }

        [TestCase(302,1),TestCase(303,3),TestCase(304,2),TestCase(305,3)]
        [TestCase(309,1),TestCase(310,2),TestCase(311,1),TestCase(312,4)]
        public void RequestedRoleFissionsMatchingCatalogProduct(int product,int rank)
        {
            var seat=CombatTestWorld.Seat(0,4,4,301,2,0);
            RtsDemo.Core.TacticalRole role=default;
            using var w=new CombatTestWorld(new[]{seat,CombatTestWorld.Seat(4,24,3,troops:0)},28,10,
                terrain:(x,y)=>new RtsDemo.Map.MapCell(y>=5?RtsDemo.Core.ElevationTier.Seabed:RtsDemo.Core.ElevationTier.Plains),
                configure:def=> { if(def.UnitId==product) role=def.Role; if(def.Faction==RtsDemo.Core.Faction.Amalgam &&
                    !def.Chassis.IsCommandCore) def.Combat.MassCost=1; });
            var tier=(RtsDemo.Core.TechTier)rank;
            var mother=w.Units[0];
            float mass=MotherMassRules.Floor(tier)+75;
            w.Manager.SetComponentData(mother,new Health {Current=mass});
            w.Manager.SetComponentData(mother,new MotherMassState {CurrentMass=mass,CurrentTier=tier,PeakTier=tier});
            w.Ai.Registry.Register(new StrategicIntelTests.PlanOverride(RtsDemo.Core.Faction.Amalgam,new AmalgamFactionDoctrine(),
                p=>p.RoleWeights[(int)role]=100));
            w.EnableAi(42,0);
            w.StepAiFull();
            Assert.That(w.Events.Any(e=>e.ActorSimId==1 && e.UnitId==product && e.EventKind==AiEventKind.ProductionOrdered),Is.True);
        }
    }
}

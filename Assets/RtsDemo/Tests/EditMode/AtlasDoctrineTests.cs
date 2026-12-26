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
    public class AtlasDoctrineTests
    {
        static CombatTestWorld Base(params ushort[] roster) => new CombatTestWorld(new[]{
            CombatTestWorld.Funded(0,4,4,roster),CombatTestWorld.Funded(4,28,4)},32,10);

        [TestCase(1000f,1)]
        [TestCase(30f,0)]
        public void MacroShieldRequiresConstructionHeadroomAndIsLimitedPerSeat(float generation,int expected)
        {
            using var w=Base(101,106,109,107,108);
            w.Manager.AddComponentData(w.Match,LargeMatchSettings.DefaultMacro);
            w.EnableAi(1,0);
            var economies=w.Economy;
            var economy=economies[0];
            economy.EnergyGeneration=generation;
            economy.MassStored=200;
            economies[0]=economy;
            w.Manager.SetComponentData(w.Units.Last(),new RtsDemo.Units.TeamIntel {Team0=new RtsDemo.Units.IntelEcho {
                Mask=RtsDemo.Units.IntelMask.Optical,Position=w.Pose(0).Position+new float2(8,0)}});
            w.Ai.Update();
            Assert.That(w.Orders.AsNativeArray().ToArray().Count(o=>o.Kind==WorkKind.Construction && o.UnitId==110),Is.EqualTo(expected));
        }

        [Test]
        public void MacroHotSwapRequiresEarlyOrderDecisiveLeadAndElapsedCooldown()
        {
            using var w=Base(101,108,108,109,109,109,109);
            w.Manager.AddComponentData(w.Match,LargeMatchSettings.DefaultMacro);
            w.EnableAi(1,0);
            for(int i=1;i<=2;i++)
            {
                uint orderId=(uint)i;
                w.Orders.Add(new WorkOrder {Id=orderId,SeatIndex=0,ProducerId=(uint)i+1,
                    Kind=WorkKind.Production,UnitId=111,Progress=.05f,Position=w.Pose(i).Position+new float2(0,4)});
                StreamingEconomyTests.Assign(w,i,orderId);
                w.Manager.SetComponentData(w.Units[i],new UniversalFactoryState {BaseTier=TechTier.T1,
                    ActiveModule=FactoryModuleKind.Land,ActiveOrderId=orderId});
            }
            var enemy=w.Units.Last();
            var intel=new TeamIntel {Team0=new IntelEcho {Mask=IntelMask.Optical,Position=new float2(90,18)}};
            var identity=w.Manager.GetComponentData<UnitIdentity>(enemy);
            identity.Domain=CombatDomain.Air;
            w.Manager.SetComponentData(enemy,identity);
            w.Manager.SetComponentData(enemy,intel);
            w.Ai.Update();
            var commands=w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match);
            Assert.That(commands.Length,Is.EqualTo(1));
            Assert.That(commands[0].FactorySimId,Is.EqualTo(2));
            Assert.That(commands[0].TargetModule,Is.EqualTo(FactoryModuleKind.Air));
            uint replacement=commands[0].NewOrderId;
            w.StepEconomy();
            Assert.That(w.Manager.GetComponentData<UniversalFactoryState>(w.Units[1]).LastHotSwapTick,Is.EqualTo(1));
            Assert.That(w.Orders.AsNativeArray().ToArray().Single(o=>o.Id==2).Progress,Is.GreaterThan(.05f));

            int landWeight=10;
            w.Ai.Registry.Register(new StrategicIntelTests.PlanOverride(Faction.Atlas,new AtlasFactionDoctrine(),p=>
            {
                System.Array.Clear(p.RoleWeights,0,p.RoleWeights.Length);
                p.RoleWeights[(int)TacticalRole.DirectFrontline]=landWeight;
                p.Domains=CombatDomainMask.Land;
            }));
            identity.Domain=CombatDomain.Land;
            w.Manager.SetComponentData(enemy,identity);
            Decide(420,.1f,0);
            landWeight=0;
            Decide(450,.1f,0); // Land preference alone leads by only four points.
            landWeight=10;
            Decide(450,.25f,0);
            Decide(450,.1f,1);

            void Decide(uint tick,float progress,int count)
            {
                var state=w.State;
                state.Tick=tick;
                w.Manager.SetComponentData(w.Match,state);
                w.Manager.SetComponentData(enemy,intel);
                var orders=w.Orders;
                for(int i=0;i<orders.Length;i++)
                {
                    var order=orders[i];
                    if(order.Id!=replacement) continue;
                    order.Progress=progress;
                    orders[i]=order;
                    break;
                }
                w.Ai.Update();
                Assert.That(w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Length,Is.EqualTo(count));
            }
        }

        [Test]
        public void UniversalFactoryConstructionPrefersReachableShallows()
        {
            var seat=CombatTestWorld.Funded(0,4,4,175,106,109);
            using var w=new CombatTestWorld(new[]{seat,CombatTestWorld.Funded(4,25,4)},width:32,
                terrain:(x,y)=>new MapCell(y>=6?ElevationTier.Shallows:ElevationTier.Plains));
            w.Place(w.Units[0],18,18);
            w.EnableAi(1,0);
            w.Ai.Update();
            var factory=w.Orders.AsNativeArray().ToArray().First(o=>o.UnitId==108);
            Assert.That((int)math.floor(factory.Position.y/4),Is.GreaterThanOrEqualTo(6));
        }

        [Test]
        public void OpeningBuildsInfrastructureAndExtractsMass()
        {
            using var w=new CombatTestWorld(new[]{CombatTestWorld.Funded(0,3,3),CombatTestWorld.Funded(4,27,3)},
                width:32,deposits:new[]{new int2(4,3)});
            w.EnableAi(4,0,4);
            for(int i=0;i<1800 && !w.State.Finished;i++)
            {
                w.StepAiFull();
                if(w.Orders.AsNativeArray().ToArray().Any(o=>o.SeatIndex==0 && o.UnitId==108 && o.Status==WorkStatus.Complete)) break;
            }
            var finished=w.Orders.AsNativeArray().ToArray().Where(o=>o.SeatIndex==0 && o.Status==WorkStatus.Complete).ToArray();
            CollectionAssert.IsSubsetOf(new ushort[]{109,107,106,108},finished.Select(o=>o.UnitId).ToArray());
            Assert.That(w.Economy[0].TotalMassGenerated,Is.Positive);
            var events=w.Events;
            for(int i=0;i<events.Length;i++)
            {
                Assert.That(events[i].Sequence,Is.EqualTo(i+1));
                Assert.That(events[i].MatchTimeSeconds,Is.EqualTo(events[i].Tick/(double)MatchState.TickRate));
                if(i>0) Assert.That(events[i].Tick,Is.GreaterThanOrEqualTo(events[i-1].Tick));
            }
        }

        [Test]
        public void HiddenWreckOnlyEntersReclaimAssignmentAfterObservation()
        {
            using var w=Base(101,106,108,109,109,109,109);
            var wreck=w.Manager.CreateEntity(typeof(SimId),typeof(UnitPose),typeof(Wreckage));
            w.Manager.SetComponentData(wreck,new SimId {Value=500});
            w.Manager.SetComponentData(wreck,new Wreckage {MassValue=30});
            w.Place(wreck,98,18);
            w.EnableAi(1,0);
            w.StepEconomy();
            while(w.State.Tick%15!=0) w.StepEconomy();
            w.Ai.Update();
            Assert.That(w.Manager.GetComponentData<WorkAssignment>(w.Units[1]).WreckId,Is.Zero);
            var pos=w.Pose(1).Position;
            w.Place(wreck,pos.x,pos.y);
            w.Ai.Update();
            Assert.That(w.Manager.GetComponentData<WorkAssignment>(w.Units[1]).WreckId,Is.EqualTo(500));
            w.StepEconomy(4);
            Assert.That(w.Economy[0].TotalMassReclaimed,Is.Positive);
        }

        [Test]
        public void ThreatAndPowerSurplusPermitShieldConstruction()
        {
            using var w=Base(101,106,108,109,109,109,109);
            w.EnableAi(1,0);
            var economy=w.Economy[0];
            economy.EnergyGeneration=48;
            var economies=w.Economy; economies[0]=economy;
            w.Manager.SetComponentData(w.Units.Last(),new TeamIntel {Team0=new IntelEcho {
                Mask=IntelMask.Optical,Position=w.Pose(0).Position+new float2(8,0)}});
            w.Ai.Update();
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o=>o.UnitId==110 && o.Kind==WorkKind.Construction),Is.True);
            w.StepEconomy(200);
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o=>o.UnitId==110 && o.Status==WorkStatus.Complete),Is.True);
        }

        [Test]
        public void ShutdownShedsShieldDemandAndClearsStall()
        {
            using var w=Base(101,109,110,110);
            var economy=w.Economy[0]; economy.EnergyStored=0;
            var economies=w.Economy; economies[0]=economy;
            w.StepEconomy();
            Assert.That(w.Economy[0].EnergyStalled,Is.True);
            w.EnableAi(7,0);
            w.StepAiFull();
            Assert.That(w.Events.Any(e=>e.EventKind==AiEventKind.DemandPaused),Is.True);
            Assert.That(w.Economy[0].EnergyStalled,Is.False);
            Assert.That(w.Economy[0].EnergyGeneration,Is.GreaterThanOrEqualTo(w.Economy[0].PendingRecoveryEnergyDemand));
            Assert.That(w.Events.Any(e=>e.EventKind==AiEventKind.ProductionOrdered),Is.False);
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o=>o.Kind==WorkKind.Construction &&
                o.UnitId==109),Is.True,"Recovery should add generation for the paused load.");
            uint stallTicks=w.Economy[0].EnergyStallTicks;
            for(int i=0;i<900 && w.Economy[0].EnergyGeneration<=12;i++) w.StepAiFull();
            Assert.That(w.Economy[0].EnergyStallTicks,Is.EqualTo(stallTicks),"Generator construction re-entered Stall.");
            Assert.That(w.Economy[0].EnergyGeneration,Is.GreaterThan(12));
        }

        [Test]
        public void EngineerRepairsDamagedFriendlyCoreThroughEconomy()
        {
            using var w=Base(101,106,108,109,109,109,109);
            w.EnableAi(2,0);
            w.StepEconomy(15);
            var core=w.Units[0];
            var hp=w.Manager.GetComponentData<Health>(core);
            hp.Current-=200;
            w.Manager.SetComponentData(core,hp);
            w.Ai.Update();
            Assert.That(w.Orders.AsNativeArray().ToArray().Any(o=>o.Kind==WorkKind.Repair &&
                o.TargetId==w.Manager.GetComponentData<SimId>(core).Value),Is.True);
            w.StepEconomy(5);
            Assert.That(w.Manager.GetComponentData<Health>(core).Current,Is.GreaterThan(hp.Current));
        }

        [Test]
        public void FactoryAdvancesThroughEveryTierByCommand()
        {
            var seat=CombatTestWorld.Funded(0,4,4,101,108,111,112,109);
            seat.StartingMass=seat.MassStorageCap=1800;
            seat.StartingEnergy=seat.EnergyStorageCap=6000;
            using var w=new CombatTestWorld(new[]{seat,CombatTestWorld.Funded(4,28,4)},32,10);
            w.EnableAi(1,0);
            // A request for the highest tier still needs three separate, paid orders.
            w.Ai.Registry.Register(new StrategicIntelTests.PlanOverride(Faction.Atlas,new AtlasFactionDoctrine(),
                plan=>plan.TargetTier=TechTier.Experimental));
            foreach(var tier in new[]{TechTier.T2,TechTier.T3,TechTier.Experimental})
            {
                w.Ai.Update();
                var cmd=w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).AsNativeArray().ToArray();
                var id=cmd.Single(r=>r.UpgradeBaseTier==tier).NewOrderId;
                Assert.That(w.Events.Any(e=>e.EventKind==AiEventKind.TierRequested && e.OrderId==id),Is.True);
                w.StepEconomy(90*(int)tier);
                var order=w.Orders.AsNativeArray().ToArray().Single(o=>o.Id==id);
                Assert.That(order.Kind,Is.EqualTo(WorkKind.FactoryUpgrade));
                Assert.That(order.Status,Is.EqualTo(WorkStatus.Complete));
                Assert.That(w.Manager.GetComponentData<UniversalFactoryState>(w.Units[1]).BaseTier,Is.EqualTo(tier));
            }
        }

        [Test]
        public void ChangedCatalogAndThreatsDriveLandAirAndNavalRetools()
        {
            var seats=new[]{CombatTestWorld.Funded(0,5,4,101,108,109),CombatTestWorld.Funded(4,26,4)};
            seats[0].StartingMass=seats[0].MassStorageCap=280;
            seats[0].StartingEnergy=seats[0].EnergyStorageCap=960;
            using var w=new CombatTestWorld(seats,32,10,terrain:(x,y)=>new MapCell(y>=5?ElevationTier.Shallows:ElevationTier.Plains),
                configure:def=>{
                    if(def.UnitId==113) def.UnitId=900;
                    if(def.UnitId==116) def.Tier=TechTier.T3;
                });
            w.EnableAi(1,0);
            var factory=w.Units[1];
            w.Manager.SetComponentData(factory,new UniversalFactoryState {BaseTier=TechTier.T2});
            var enemy=w.Units.Last();
            var identity=w.Manager.GetComponentData<UnitIdentity>(enemy);
            identity.Domain=CombatDomain.Air; identity.Flags=0;
            w.Manager.SetComponentData(enemy,identity);
            w.Ai.Update();
            var initial=w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match)[0];
            Assert.That(initial.TargetUnitId,Is.EqualTo(900));
            Assert.That(initial.TargetModule,Is.EqualTo(FactoryModuleKind.Land));
            w.StepEconomy(15);
            var investment=w.Orders.AsNativeArray().ToArray().Single(o=>o.Id==initial.NewOrderId);
            Assert.That(investment.InvestedMass,Is.Positive);
            var sighting=new TeamIntel {Team0=new IntelEcho {Mask=IntelMask.Optical,Position=new float2(90,18)}};
            w.Manager.SetComponentData(enemy,sighting);
            w.Ai.Update();
            Assert.That(w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match).Length,Is.Zero);
            w.StepEconomy(15);
            w.Manager.SetComponentData(enemy,sighting);
            w.Ai.Update();
            var air=w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match)[0];
            Assert.That(air.TargetModule,Is.EqualTo(FactoryModuleKind.Air));
            w.StepEconomy(15);
            var replacement=w.Orders.AsNativeArray().ToArray().Single(o=>o.Id==air.NewOrderId);
            Assert.That(replacement.InvestedMass,Is.GreaterThanOrEqualTo(investment.InvestedMass));
            // The paid interceptor finishes before the next module change.
            w.StepEconomy(45);
            Assert.That(w.Orders.AsNativeArray().ToArray().Single(o=>o.Id==air.NewOrderId).Status,Is.EqualTo(WorkStatus.Complete));
            w.Manager.SetComponentData(enemy,new TeamIntel {Team0=new IntelEcho {Mask=IntelMask.Sonar,Position=new float2(90,22)}});
            w.Ai.Update();
            Assert.That(w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match)[0].TargetModule,Is.EqualTo(FactoryModuleKind.Naval));
        }

        [Test]
        public void CompletedBlockedProductRelocatesAndSpawns()
        {
            using var w=Base(101,108,109);
            w.EnableAi(1,0);
            w.Ai.Update();
            var initial=w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match)[0];
            w.Place(w.Units[0],initial.ExitPosition.x,initial.ExitPosition.y);
            w.Manager.SetComponentData(w.Units[0],new LandOrder());
            w.StepEconomy(150);
            Assert.That(w.Pose(0).Position,Is.EqualTo(initial.ExitPosition));
            var blocked=w.Orders.AsNativeArray().ToArray().Single(o=>o.Id==initial.NewOrderId);
            Assert.That(blocked.Progress,Is.EqualTo(1));
            Assert.That(blocked.Status,Is.EqualTo(WorkStatus.Active));
            w.Ai.Registry.Register(new StrategicIntelTests.PlanOverride(Faction.Atlas,new AtlasFactionDoctrine(),
                plan=>plan.TargetTier=TechTier.T2));
            w.Ai.Update();
            var replacement=w.Manager.GetBuffer<FactoryRetoolCommand>(w.Match)[0];
            Assert.That(replacement.TargetUnitId,Is.EqualTo(initial.TargetUnitId));
            Assert.That(replacement.ExitPosition,Is.Not.EqualTo(initial.ExitPosition));
            w.StepEconomy();
            Assert.That(w.Orders.AsNativeArray().ToArray().Single(o=>o.Id==replacement.NewOrderId).Status,Is.EqualTo(WorkStatus.Complete));
        }
    }
}

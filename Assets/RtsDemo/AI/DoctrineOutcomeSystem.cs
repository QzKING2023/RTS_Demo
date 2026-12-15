using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;

namespace RtsDemo.AI
{
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup)),UpdateAfter(typeof(LandCombatSystem))]
    public partial class DoctrineOutcomeSystem : SystemBase
    {
        Entity lastMatch;
        internal AtlasFirstOrders FirstOrders { get; set; }
        uint lastTick;
        protected override void OnCreate() => RequireForUpdate<DoctrineOutcome>();
        protected override void OnUpdate()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Doctrine);
            var match=SystemAPI.GetSingletonEntity<StrategicAiSeed>();
            uint tick=EntityManager.GetComponentData<MatchState>(match).Tick;
            if(lastMatch==match && lastTick==tick) return;
            lastMatch=match;
            lastTick=tick;
            if (FirstOrders?.Match != match) FirstOrders = null;
            FirstOrders?.Settle(EntityManager, tick);
            var outcomes=EntityManager.GetBuffer<DoctrineOutcome>(match);
            var seats=EntityManager.GetBuffer<SeatState>(match);
            foreach(var seat in seats)
            {
                bool eliminated=seat.EliminationTick==tick && tick!=0;
                if(!eliminated && outcomes.Length==0) continue;
                var c=new DoctrineContext {Manager=EntityManager,Match=match,Seat=seat,Tick=tick,
                    Catalog=SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog,
                    Map=SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint};
                var commands=new DoctrineCommands(c);
                foreach(var result in outcomes)
                {
                    if(result.Seat!=seat.SeatIndex) continue;
                    c.Catalog.Value.TryGetById(result.Product,out var product);
                    var kind=result.Kind switch {
                        DoctrineOutcomeKind.Deployment=>AiEventKind.SubCoreDeployed,
                        DoctrineOutcomeKind.Split=>AiEventKind.MotherMassFission,
                        DoctrineOutcomeKind.Disconnection=>AiEventKind.LatticeDisconnected,
                        DoctrineOutcomeKind.ReclaimSpike=>AiEventKind.ReclaimSpike,
                        DoctrineOutcomeKind.ExperimentalCompleted=>AiEventKind.ExperimentalCompleted,
                        _=>AiEventKind.MotherMassDegeneration };
                    commands.Emit(kind,result.Actor,def:product,pos:result.Position);
                }
                if(eliminated) commands.Emit(AiEventKind.SeatEliminated);
            }
            outcomes.Clear();
        }
    }
}

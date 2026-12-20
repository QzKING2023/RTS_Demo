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
        readonly double[] mined = new double[8];
        readonly bool[] earning = new bool[8];

        AiEventKind? TrackIncome(SeatEconomy economy)
        {
            int seat = economy.SeatIndex;
            double before = mined[seat];
            mined[seat] = economy.TotalMassGenerated;
            bool increased = economy.TotalMassGenerated > before;
            if (earning[seat] == increased) return null;
            earning[seat] = increased;
            if (!increased) return AiEventKind.MineIncomeInterrupted;
            return before == 0 ? AiEventKind.MineIncomeStarted : AiEventKind.MineIncomeRestored;
        }
        protected override void OnCreate() => RequireForUpdate<DoctrineOutcome>();
        protected override void OnUpdate()
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Doctrine);
            var match=SystemAPI.GetSingletonEntity<StrategicAiSeed>();
            var state = EntityManager.GetComponentData<MatchState>(match);
            uint tick=state.Tick;
            if(lastMatch==match && lastTick==tick) return;
            if (lastMatch != match)
            {
                System.Array.Clear(mined, 0, mined.Length);
                System.Array.Clear(earning, 0, earning.Length);
            }
            lastMatch=match;
            lastTick=tick;
            if (FirstOrders?.Match != match) FirstOrders = null;
            FirstOrders?.Settle(EntityManager, tick);
            var outcomes=EntityManager.GetBuffer<DoctrineOutcome>(match);
            var seats=EntityManager.GetBuffer<SeatState>(match);
            bool track = FirstOrders == null && !EntityManager.HasComponent<LargeMatchMacroConfig>(match) &&
                EntityManager.HasComponent<AtlasOpeningPolicy>(match) &&
                EntityManager.GetComponentData<AtlasOpeningPolicy>(match).Version.TracksMineIncome();
            var economy = EntityManager.GetBuffer<SeatEconomy>(match);
            var control = EntityManager.GetBuffer<AiControlledSeat>(match);
            for (int i = 0; i < seats.Length; i++)
            {
                var seat = seats[i];
                AiEventKind? income = null;
                if (track && seat.Faction == RtsDemo.Core.Faction.Atlas)
                    foreach (var ai in control)
                        if (ai.SeatIndex == seat.SeatIndex) income = TrackIncome(economy[i]);
                bool eliminated=seat.EliminationTick==tick && tick!=0;
                if(!eliminated && outcomes.Length==0 && !income.HasValue) continue;
                var c=new DoctrineContext {Manager=EntityManager,Match=match,Seat=seat,Tick=tick,
                    Catalog=SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog,
                    Map=SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint};
                var commands=new DoctrineCommands(c);
                if (income.HasValue) commands.Emit(income.Value);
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
            // 正式终局没有下一轮决策。先记出局，再结束双方仍公开的任务，不追加任何指令。
            if (state.Finished)
                World.GetExistingSystemManaged<StrategicAiSystem>()?.FinishSupport(new DoctrineContext
                {
                    Manager = EntityManager, Match = match, Tick = tick,
                    Map = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint
                });
        }
    }
}

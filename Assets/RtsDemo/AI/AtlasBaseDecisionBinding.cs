using System.Collections.Generic;
using RtsDemo.Simulation;
using Unity.Entities;

namespace RtsDemo.AI
{
    internal sealed class AtlasBaseBinding
    {
        readonly AtlasBaseDecision decide;
        readonly List<AtlasBaseResult> results = new();
        readonly List<uint> reserved = new();
        Entity match;
        uint lastDecision;

        internal AtlasBaseBinding(AtlasBaseDecision decide) => this.decide = decide;

        internal void Observe(EntityManager manager, Entity current, uint tick)
        {
            if (match != current)
            {
                match = current;
                lastDecision = 0;
                results.Clear();
            }
            foreach (var result in results) result.Observe(manager, match, tick);
        }

        internal IReadOnlyList<AtlasBaseResult> Read(EntityManager manager)
        {
            if (match != Entity.Null && manager.HasComponent<MatchState>(match))
                Observe(manager, match, manager.GetComponentData<MatchState>(match).Tick);
            return results.AsReadOnly();
        }

        internal void Run(DoctrineContext c, HashSet<uint> busy)
        {
            // 保留在途命令和本轮刚结算的回执，后续的保持不能抹去原先的选择。
            // c.Tick 是下令生效刻。缺电时额外调用的应急规则仍须避开在途建筑。
            uint decisionTick = c.Tick - 1u + (c.Large ? 4u * c.Seat.SeatIndex : 0u);
            bool choose = decisionTick % 15 == 0 && lastDecision != c.Tick;
            if (lastDecision == c.Tick)
            {
                foreach (var result in results)
                    if (result.View.Tick == c.Tick && result.Submitted) busy.Add(result.View.BuildingId);
            }
            else if (choose)
            {
                results.RemoveAll(r => !r.Pending && r.ObservedTick < lastDecision);
                lastDecision = c.Tick;
            }
            foreach (var actor in c.Allies)
            {
                var id = actor.Definition.Identity;
                if (actor.Seat != c.Seat.SeatIndex || actor.IsSite ||
                    !id.IsCommandCore && !id.IsUniversalFactory) continue;
                var building = c.Manager.GetComponentData<AtlasBuilding>(actor.Entity);
                if (choose)
                {
                    var view = new AtlasBaseView(c, actor, building, busy.Contains(actor.Id));
                    var result = new AtlasBaseResult(c, actor, view, decide);
                    if (result.Submitted)
                    {
                        // 迁移只能改写航线。尚未扣款的专精可随核心升空，仍由原工单结算。
                        if (result.OrderId == 0)
                            foreach (var prior in results)
                                if (prior.Pending && prior.OrderId == 0 && prior.View.BuildingId == actor.Id)
                                    prior.Fail(AtlasBaseFailure.Superseded);
                        busy.Add(actor.Id);
                    }
                    results.Add(result);
                }
                if (!building.IsDeployed) busy.Add(actor.Id);
            }
        }

        internal List<uint> ReserveCores(DoctrineContext c, HashSet<uint> busy)
        {
            reserved.Clear();
            foreach (var actor in c.Allies)
                if (actor.Seat == c.Seat.SeatIndex && actor.Definition.Identity.IsCommandCore && busy.Add(actor.Id))
                    reserved.Add(actor.Id);
            return reserved;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // 每次从尚未安排的母厂中选一座。产品为零表示该厂等待，两项均为零表示其余全部等待。
    public delegate (uint FactoryId, ushort Product) AtlasProductionSchedule(
        IReadOnlyList<(uint FactoryId, AtlasProductionView Products)> factories, float2 available);

    internal sealed partial class AtlasScheduleBinding
    {
        internal AtlasProductionSchedule Choose;
        internal readonly List<AtlasProductionResult> Results = new();

        // 只要有可选母厂，等待和拒绝也算策略已接管本轮补员。
        internal bool Run(DoctrineContext c, HashSet<uint> busy)
        {
            var source = Choose?.Method.DeclaringType?.FullName;
            foreach (var command in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true))
                busy.Add(command.FactorySimId);
            var factories = new List<(uint FactoryId, AtlasProductionView Products)>();
            foreach (var factory in c.Allies)
            {
                // 跨厂排产接管选产品。单厂策略不能把排产的等待或拒绝记成自己的决定。
                if (Choose != null && c.Production?.FactoryId == factory.Id && AtlasFactoryPolicy.Deployed(c, factory))
                    c.Production.Record(c.Tick, AtlasProductionStatus.UpstreamBusy);
                if (busy.Contains(factory.Id))
                {
                    if (Choose != null && factory.Seat == c.Seat.SeatIndex && factory.Definition.Identity.IsUniversalFactory)
                        Results.Add(new AtlasProductionResult(factory.Seat, factory.Id, source, c.Tick,
                            AtlasProductionStatus.UpstreamBusy, null, 0, 0, default));
                    continue;
                }
                if (Decide != null && AtlasFactoryPolicy.Deployed(c, factory) &&
                    DoctrinePlanning.Active(c, factory, out var current))
                {
                    DecideOccupied(c, factory, current);
                    busy.Add(factory.Id);
                    continue;
                }
                if (!AtlasRotation.TryIdleLine(c, factory, false, null, out var line, out _)) continue;
                if (Decide != null && DecideLine(c, factory, line, default))
                {
                    busy.Add(factory.Id);
                    continue;
                }
                if (Choose == null) continue;
                var products = AtlasRotation.Products(c, factory, line, true);
                if (products.Count != 0)
                    factories.Add((factory.Id, new AtlasProductionView(c.Observation.Economy, line, products.ToArray())));
            }

            if (factories.Count == 0) return false;
            while (factories.Count != 0)
            {
                var available = c.Budget.Available;
                var (id, selected) = Choose(System.Array.AsReadOnly(factories.ToArray()), available);
                int index = factories.FindIndex(entry => entry.FactoryId == id);
                if (index < 0)
                {
                    bool wait = id == 0 && selected == 0;
                    if (!wait)
                        Results.Add(new AtlasProductionResult(c.Seat.SeatIndex, id, source, c.Tick,
                            AtlasProductionStatus.Rejected, null, selected, 0, default));
                    foreach (var entry in factories)
                        Results.Add(new AtlasProductionResult(c.Seat.SeatIndex, entry.FactoryId, source, c.Tick,
                            wait ? AtlasProductionStatus.Waiting : AtlasProductionStatus.OutsideScope,
                            entry.Products.Candidates, 0, 0, default));
                    break;
                }

                var candidates = factories[index].Products.Candidates;
                factories.RemoveAt(index);
                var before = c.Budget.Committed;
                var status = Submit(c, id, selected, candidates, available, out uint order);
                Results.Add(new AtlasProductionResult(c.Seat.SeatIndex, id, source, c.Tick, status, candidates,
                    selected, order, c.Budget.Committed - before));
            }
            return true;
        }

        static AtlasProductionStatus Submit(DoctrineContext c, uint id, ushort selected,
            IReadOnlyList<ushort> candidates, float2 available, out uint order)
        {
            order = 0;
            if (selected == 0) return AtlasProductionStatus.Waiting;
            if (!candidates.Contains(selected)) return AtlasProductionStatus.Rejected;
            c.Catalog.Value.TryGetById(selected, out var product);
            var factory = c.Allies.Find(unit => unit.Id == id);
            if (!c.Budget.CanFund(factory, product)) return AtlasProductionStatus.Rejected;

            // 新单只需能支付首步。先前订单已按剩余总价预留，不能再次动用这部分预算。
            var cost = new float2(product.Combat.MassCost, product.Combat.EnergyCost);
            float progress = factory.Definition.Economy.BuildPower / product.Combat.BuildTime / MatchState.TickRate;
            // 沿用 SeatBudget.Covers 的结算容差，不预支未来收入，也不预扣未来运行费。
            if (math.any(cost * math.min(1f, progress) > available + .00003f))
                return AtlasProductionStatus.Rejected;

            // Retool 写入命令时已在本席预算中预留，下一次选择直接读取余额。
            if (!AtlasRotation.TryIssueSelected(c, factory, product, out order))
                return AtlasProductionStatus.SubmissionFailed;
            AtlasRotation.Observe(c, factory, c.Factory(factory), candidates.ToArray(), default, product);
            return AtlasProductionStatus.Submitted;
        }
    }
}

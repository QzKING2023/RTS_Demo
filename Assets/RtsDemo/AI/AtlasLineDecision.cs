using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum AtlasLineAction : byte { Keep, Switch, Upgrade, Wait }

    // Keep 保留在制订单，空闲时继续排产。Wait 让空闲产线本轮停下。
    public delegate (AtlasLineAction Action, ushort Product) AtlasLineDecision(AtlasLineView line);

    public readonly struct AtlasLineView
    {
        public readonly byte Seat;
        public readonly uint Tick, FactoryId;
        public readonly AtlasProductionView Products;
        public readonly WorkOrder Current;
        public readonly float2 Available;
        public readonly TechTier UpgradeTo;

        internal AtlasLineView(DoctrineContext c, FriendlyUnit factory, UniversalFactoryState line,
            WorkOrder current, ushort[] products, float2 available, TechTier upgrade)
        {
            Seat = factory.Seat;
            Tick = c.Tick;
            FactoryId = factory.Id;
            Products = new AtlasProductionView(c.Observation.Economy, line, products);
            Current = current;
            Available = available;
            UpgradeTo = upgrade;
        }
    }

    // Submitted 只代表写入命令。跨挂件转产还要等改装完成后的经济回执才能核对新订单。
    public readonly struct AtlasLineResult
    {
        public readonly AtlasLineView Input;
        public readonly AtlasLineAction Action;
        public readonly ushort Product;
        public readonly AtlasProductionStatus Status;
        public readonly uint OrderId;
        public readonly float2 Reserved;

        internal AtlasLineResult(AtlasLineView input, AtlasLineAction action, ushort product,
            AtlasProductionStatus status, uint orderId, float2 reserved)
        {
            Input = input;
            Action = action;
            Product = product;
            Status = status;
            OrderId = orderId;
            Reserved = reserved;
        }
    }

    public partial class StrategicAiSystem
    {
        public void SetLineDecision(byte seat, AtlasLineDecision decide)
        {
            if (!schedules.TryGetValue(seat, out var binding))
            {
                if (decide == null) return;
                schedules[seat] = binding = new AtlasScheduleBinding();
            }
            binding.Decide = decide;
            binding.LineResults.Clear();
            if (binding.Empty) schedules.Remove(seat);
        }

        public IReadOnlyList<AtlasLineResult> LastLineDecisions(byte seat) =>
            schedules.TryGetValue(seat, out var binding) ? binding.LineResults : Array.Empty<AtlasLineResult>();
    }

    internal sealed partial class AtlasScheduleBinding
    {
        internal AtlasLineDecision Decide;
        internal readonly List<AtlasLineResult> LineResults = new();
        internal bool Empty => Choose == null && Decide == null;

        void DecideOccupied(DoctrineContext c, FriendlyUnit factory, WorkOrder current)
        {
            var line = c.Factory(factory);
            if (current.Kind != WorkKind.Production || current.ProducerId != factory.Id ||
                current.SeatIndex != factory.Seat || current.Progress >= 1 || current.Id != line.ActiveOrderId ||
                line.Retooling) return;
            DecideLine(c, factory, line, current);
        }

        bool DecideLine(DoctrineContext c, FriendlyUnit factory, UniversalFactoryState line, WorkOrder current)
        {
            var available = c.Budget.Available;
            if (current.Id != 0 && c.Catalog.Value.TryGetById(current.UnitId, out var prior))
                available += new float2(prior.Combat.MassCost, prior.Combat.EnergyCost) * (1 - current.Progress);

            var ids = new List<ushort>();
            ref var catalog = ref c.Catalog.Value;
            for (int i = 0; i < catalog.Count; i++)
            {
                var product = catalog.GetByIndex(i);
                var id = product.Identity;
                if (id.Faction == Faction.Atlas && id.Tier <= line.BaseTier &&
                    (AtlasBuilding.IsEngineer(id.UnitId) || SeatBudget.IsCombat(product) &&
                        UniversalFactoryMath.ModuleForDomain(id.Domain) != FactoryModuleKind.None) &&
                    AtlasFactoryPolicy.CanLaunch(c, factory, product))
                    ids.Add(id.UnitId);
            }
            ids.Sort();
            TechTier upgrade = current.Id == 0 && line.BaseTier < TechTier.T3 ? line.BaseTier + 1 : default;
            var input = new AtlasLineView(c, factory, line, current, ids.ToArray(), available, upgrade);
            var before = c.Budget.Committed;
            var (action, selected) = Decide(input);
            uint order = 0;
            var status = AtlasProductionStatus.Rejected;
            if (action == AtlasLineAction.Keep && selected == 0)
                status = current.Id == 0 ? AtlasProductionStatus.ContinueRotation : AtlasProductionStatus.Kept;
            else if (action == AtlasLineAction.Wait && current.Id == 0 && selected == 0)
                status = AtlasProductionStatus.Waiting;
            else if (action == AtlasLineAction.Switch && current.Id != 0 && selected != current.UnitId &&
                ids.Contains(selected) && catalog.TryGetById(selected, out var target))
                status = Switch(c, factory, input, target, out order);
            else if (action == AtlasLineAction.Upgrade && selected == 0 && upgrade != 0)
                status = Upgrade(c, factory, input, out order);

            LineResults.Add(new AtlasLineResult(input, action, selected, status, order, c.Budget.Committed - before));
            return status != AtlasProductionStatus.ContinueRotation;
        }

        static AtlasProductionStatus Switch(DoctrineContext c, FriendlyUnit factory, AtlasLineView input,
            UnitDefinitionBlob target, out uint order)
        {
            order = 0;
            // 普通新单不能抢占在制订单。这里已经核对了本厂原单，仍须检查本轮是否重复提交。
            var quote = ((AtlasFactionDoctrine.Budget)c.Budget).QuoteSwitch(factory, target, input.Current);
            var cost = new float2(target.Combat.MassCost, target.Combat.EnergyCost);
            float step = factory.Definition.Economy.BuildPower / target.Combat.BuildTime / MatchState.TickRate;
            if (!c.Budget.CanFund(quote) ||
                math.any(cost * math.min(1 - quote.Order.Progress, step) > input.Available + .00003f))
                return AtlasProductionStatus.Rejected;
            return AtlasRotation.TryIssueSelected(c, factory, target, out order, quote)
                ? AtlasProductionStatus.Submitted : AtlasProductionStatus.SubmissionFailed;
        }

        static AtlasProductionStatus Upgrade(DoctrineContext c, FriendlyUnit factory, AtlasLineView input, out uint order)
        {
            order = 0;
            var quote = c.Budget.Quote(factory, factory.Definition, WorkKind.FactoryUpgrade, upgrade: input.UpgradeTo);
            if (!c.Budget.CanFund(quote) || !WorkCosts.ForUpgrade(WorkKind.FactoryUpgrade, input.UpgradeTo,
                out var mass, out var energy, out var work)) return AtlasProductionStatus.Rejected;
            float step = factory.Definition.Economy.BuildPower / work / MatchState.TickRate;
            if (math.any(new float2(mass, energy) * math.min(1, step) > input.Available + .00003f))
                return AtlasProductionStatus.Rejected;
            int start = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true).Length;
            c.Commands.Retool(factory, default, factory.Pose.Position, input.UpgradeTo);
            var commands = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true);
            if (commands.Length != start + 1) return AtlasProductionStatus.SubmissionFailed;
            order = commands[start].NewOrderId;
            return AtlasProductionStatus.Submitted;
        }
    }
}

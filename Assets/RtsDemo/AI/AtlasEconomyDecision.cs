using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;
using static RtsDemo.AI.DoctrinePlanning;

namespace RtsDemo.AI
{
    public enum AtlasEconomyAction : byte { Hold, Expand, Power, Build, Repair, Reclaim, Pause, Resume }
    public enum AtlasEconomyStatus : byte { Held, Rejected, Submitted, SubmissionFailed, Continuing }

    // 每个可调度对象独立选择。返回候选下标，零始终保持当前安排，越界不代选。
    public delegate int AtlasEconomyDecision(AtlasEconomyView view);

    public readonly struct AtlasEconomyOption
    {
        public readonly AtlasEconomyAction Action;
        public readonly ushort UnitId;
        public readonly uint TargetId;
        public readonly float2 Position;
        public readonly int2? Approach;
        public readonly FactoryModuleKind Module;

        internal AtlasEconomyOption(AtlasEconomyAction action, ushort unitId, float2 position,
            uint targetId = 0, int2? approach = null, FactoryModuleKind module = FactoryModuleKind.None)
        {
            Action = action;
            UnitId = unitId;
            Position = position;
            TargetId = targetId;
            Approach = approach;
            Module = module;
        }
    }

    public sealed class AtlasEconomyView
    {
        public readonly byte Seat;
        public readonly uint Tick, ActorId, WreckId;
        public readonly ushort ActorUnitId;
        public readonly float2 ActorPosition;
        public readonly SeatEconomy Economy;
        public readonly float2 Available;
        public readonly WorkOrder Order;
        public readonly IReadOnlyList<AtlasEconomyOption> Candidates;

        internal AtlasEconomyView(DoctrineContext c, FriendlyUnit actor, List<AtlasEconomyOption> options,
            WorkOrder order = default)
        {
            Seat = c.Seat.SeatIndex;
            Tick = c.Tick;
            ActorId = actor.Id;
            ActorUnitId = actor.Definition.Identity.UnitId;
            ActorPosition = actor.Pose.Position;
            if (AtlasBuilding.IsEngineer(ActorUnitId)) WreckId = c.Assignment(actor).WreckId;
            Economy = c.Observation.Economy;
            Available = c.Budget.Available;
            Order = order;
            Candidates = options.AsReadOnly();
        }
    }

    // Submitted 仅表示命令已写入。工地、进度和资源扣款由后续模拟裁定。
    public readonly struct AtlasEconomyResult
    {
        public readonly AtlasEconomyView View;
        public readonly int Selected;
        public readonly AtlasEconomyStatus Status;
        public readonly uint OrderId;

        internal AtlasEconomyResult(AtlasEconomyView view, int selected, AtlasEconomyStatus status, uint orderId)
        {
            View = view;
            Selected = selected;
            Status = status;
            OrderId = orderId;
        }
    }

    internal sealed class AtlasEconomyBinding
    {
        readonly AtlasEconomyDecision decide;
        internal readonly List<AtlasEconomyResult> Results = new();

        internal AtlasEconomyBinding(AtlasEconomyDecision decide) => this.decide = decide;

        int Select(AtlasEconomyView view)
        {
            int index = decide(view);
            if (index > 0 && index < view.Candidates.Count) return index;
            Results.Add(new AtlasEconomyResult(view, index, index == 0 ? AtlasEconomyStatus.Held :
                AtlasEconomyStatus.Rejected, view.Order.Id));
            return 0;
        }

        internal void AssignBuilders(DoctrineContext c)
        {
            foreach (var worker in c.Allies)
            {
                if (worker.Seat != c.Seat.SeatIndex || worker.IsSite ||
                    !AtlasBuilding.IsEngineer(worker.Definition.Identity.UnitId) ||
                    Active(c, worker, out _) || c.Manager.HasComponent<FactoryEgress>(worker.Entity)) continue;

                var options = new List<AtlasEconomyOption> { default };
                AddConstruction(c, worker, options);
                AddFieldWork(c, worker, options);
                var view = new AtlasEconomyView(c, worker, options);
                int index = Select(view);
                if (index == 0) continue;
                var status = Submit(c, worker, options[index], out uint order);
                if (status != AtlasEconomyStatus.SubmissionFailed &&
                    !(options[index].Action == AtlasEconomyAction.Expand && options[index].Approach.HasValue) &&
                    c.Movement.TryGetValue(worker.Id, out var progress) && progress.ToDeposit)
                {
                    progress.ToDeposit = false;
                    c.Movement[worker.Id] = progress;
                }
                Results.Add(new AtlasEconomyResult(view, index, status, order));
            }
        }

        static void AddConstruction(DoctrineContext c, FriendlyUnit worker, List<AtlasEconomyOption> options)
        {
            for (int i = 0; i < c.Catalog.Value.Count; i++)
            {
                var product = c.Catalog.Value.GetByIndex(i);
                ushort id = product.Identity.UnitId;
                if (!product.Identity.IsStructure || !AtlasBuilding.CanConstruct(id) ||
                    product.Identity.Tier > worker.Definition.Identity.Tier ||
                    !c.Budget.CanFund(worker, product, WorkKind.Construction)) continue;
                if (id == 107)
                {
                    foreach (var cell in c.Observation.Deposits)
                    {
                        var site = c.Center(cell);
                        if (!c.Free(product, site, ignoreActor: worker.Id)) continue;
                        int2? approach = null;
                        if (!DepositPlanning.CanWork(c, worker, product, site, worker.Pose.Position))
                        {
                            if (!AtlasEngineering.Stance(c, worker, site, out var stance, product.ChassisRadius) ||
                                !DepositPlanning.CanWork(c, worker, product, site, c.Center(stance))) continue;
                            approach = stance;
                        }
                        options.Add(new AtlasEconomyOption(AtlasEconomyAction.Expand, id, site, approach: approach));
                    }
                    continue;
                }
                if (!Site(c, worker, product, out var position) ||
                    !AtlasFactoryExit.HasSiteExit(ref c.Map.Value, ref c.Catalog.Value, id, position)) continue;
                if (product.Identity.IsUniversalFactory)
                {
                    void AddModule(FactoryModuleKind module) =>
                        options.Add(new AtlasEconomyOption(AtlasEconomyAction.Build, id, position, module: module));
                    if (AtlasFactoryPolicy.HasLandExit(c, id, position)) AddModule(FactoryModuleKind.Land);
                    if (AtlasFactoryPolicy.HasAirExit(c, id, position)) AddModule(FactoryModuleKind.Air);
                    if (AtlasFactoryPolicy.HasNavalExit(c, id, position)) AddModule(FactoryModuleKind.Naval);
                }
                else options.Add(new AtlasEconomyOption(product.Economy.EnergyGeneration > 0 ?
                    AtlasEconomyAction.Power : AtlasEconomyAction.Build, id, position));
            }
        }

        static void AddFieldWork(DoctrineContext c, FriendlyUnit worker, List<AtlasEconomyOption> options)
        {
            float range = worker.Definition.Economy.WorkRange;
            foreach (var target in c.Allies)
            {
                var id = target.Definition.Identity;
                if (target.Seat != worker.Seat || target.IsSite || target.Id == worker.Id ||
                    target.Health >= target.Definition.Combat.MaxHealth ||
                    math.distancesq(worker.Pose.Position, target.Pose.Position) > range * range ||
                    id.Domain == CombatDomain.Air && !id.IsStructure && !GroundedTransport(c, target) ||
                    !c.Budget.CanFund(c.Budget.Quote(worker, target.Definition, WorkKind.Repair, target.Id))) continue;
                options.Add(new AtlasEconomyOption(AtlasEconomyAction.Repair, id.UnitId, target.Pose.Position, target.Id));
            }
            if (worker.Definition.Economy.ReclaimRate <= 0) return;
            foreach (var wreck in c.Wrecks)
            {
                if (wreck.id == c.Assignment(worker).WreckId) continue;
                int2? approach = null;
                if (math.distancesq(worker.Pose.Position, wreck.position) > range * range)
                {
                    if (!AtlasEngineering.Stance(c, worker, wreck.position, out var stance)) continue;
                    approach = stance;
                }
                options.Add(new AtlasEconomyOption(AtlasEconomyAction.Reclaim, 0, wreck.position, wreck.id, approach));
            }
        }

        // 与模拟开工前的复查一致，停稳后仍要排除本刻已经收到离地命令的运输机。
        static bool GroundedTransport(DoctrineContext c, FriendlyUnit target)
        {
            if (!AtlasContainerRules.IsAirTransport(target.Definition.Identity.UnitId) ||
                !c.Manager.HasComponent<AtlasTransportLandingState>(target.Entity) ||
                !c.Manager.GetComponentData<AtlasTransportLandingState>(target.Entity).ReadyForGroundRepair ||
                !MapQuery.TryGetElevationTier(ref c.Map.Value, c.Cell(target.Pose.Position), out var tier) ||
                tier < ElevationTier.Plains) return false;
            var move = c.Manager.GetComponentData<LandOrder>(target.Entity);
            if (move.HasGoal)
            {
                var goal = move.HasDestination && math.all(c.Cell(move.Destination) == move.GoalCell)
                    ? move.Destination : c.Center(move.GoalCell);
                if (math.distancesq(goal, target.Pose.Position) > 1e-6f) return false;
            }
            bool leaving = false;
            foreach (var command in c.Manager.GetBuffer<AtlasTransportCommand>(c.Match, true))
            {
                if (command.TransportSimId != target.Id || command.SeatIndex != target.Seat) continue;
                if (command.Kind is AtlasTransportCommandKind.TakeOff or AtlasTransportCommandKind.Load or
                    AtlasTransportCommandKind.Unload) leaving = true;
                else if (command.Kind == AtlasTransportCommandKind.LandForRepair) leaving = false;
            }
            return !leaving;
        }

        static AtlasEconomyStatus Submit(DoctrineContext c, FriendlyUnit worker, AtlasEconomyOption option, out uint order)
        {
            order = 0;
            if (option.Approach is int2 goal)
            {
                if (c.Assignment(worker).WreckId != 0)
                    c.Manager.SetComponentData(worker.Entity, default(WorkAssignment));
                if (option.Action == AtlasEconomyAction.Expand)
                    return DepositPlanning.Travel(c, worker, option.UnitId, c.Cell(option.Position), goal)
                        ? AtlasEconomyStatus.Submitted : AtlasEconomyStatus.SubmissionFailed;
                return c.Commands.MoveIfChanged(worker, goal, AiObjectiveKind.Contest, c.Center(goal))
                    ? AtlasEconomyStatus.Submitted : AtlasEconomyStatus.Continuing;
            }

            if (option.Action == AtlasEconomyAction.Reclaim)
            {
                c.Commands.Move(worker, c.Cell(worker.Pose.Position), AiObjectiveKind.Defend, worker.Pose.Position);
                c.Commands.Reclaim(worker, option.TargetId, c.Cell(option.Position));
                return c.Assignment(worker).WreckId == option.TargetId
                    ? AtlasEconomyStatus.Submitted : AtlasEconomyStatus.SubmissionFailed;
            }
            var kind = option.Action == AtlasEconomyAction.Repair ? WorkKind.Repair : WorkKind.Construction;
            c.Catalog.Value.TryGetById(option.UnitId, out var product);
            uint previous = c.Assignment(worker).OrderId;
            c.Commands.Work(worker, kind, product, option.Position, option.TargetId, initialModule: option.Module);
            uint assigned = c.Assignment(worker).OrderId;
            if (assigned == 0 || assigned == previous) return AtlasEconomyStatus.SubmissionFailed;
            order = assigned;
            c.Commands.Move(worker, c.Cell(worker.Pose.Position), AiObjectiveKind.Defend, worker.Pose.Position);
            return AtlasEconomyStatus.Submitted;
        }

        // 最后处理本刻新增的工程。短缺时，仍在工作的订单也可以明确请求继续扣费。
        internal void ManageDemand(DoctrineContext c, AtlasFactionDoctrine.Budget budget)
        {
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.IsSite || unit.Definition.Economy.EnergyUpkeep <= 0 ||
                    !c.Manager.HasComponent<EnergyConsumer>(unit.Entity)) continue;
                var consumer = c.Manager.GetComponentData<EnergyConsumer>(unit.Entity);
                var action = consumer.Paused ? AtlasEconomyAction.Resume : AtlasEconomyAction.Pause;
                var view = new AtlasEconomyView(c, unit, new List<AtlasEconomyOption>
                {
                    default, new(action, unit.Definition.Identity.UnitId, unit.Pose.Position)
                });
                int selected = Select(view);
                if (selected == 0) continue;
                consumer.Paused = !consumer.Paused;
                c.Manager.SetComponentData(unit.Entity, consumer);
                c.PowerChanges[unit.Entity] = consumer;
                c.Commands.Emit(consumer.Paused ? AiEventKind.DemandPaused : AiEventKind.DemandResumed, unit.Id);
                Results.Add(new AtlasEconomyResult(view, selected, AtlasEconomyStatus.Submitted, 0));
            }

            var economy = c.Observation.Economy;
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match);
            c.Orders.Refresh(orders);
            foreach (int i in c.Orders.Active)
            {
                var job = orders[i];
                if (job.SeatIndex != c.Seat.SeatIndex || job.Status > WorkStatus.Paused ||
                    job.Progress >= 1 || !c.Catalog.Value.TryGetById(job.UnitId, out var product)) continue;
                var actor = c.Allies.Find(unit => unit.Id == job.ProducerId && unit.Seat == job.SeatIndex && !unit.IsSite);
                // 原施工者损失后，仍在工作的工程兵可以接手已有工地。
                if (actor.Id == 0 && job.Kind is WorkKind.Construction or WorkKind.Repair)
                    actor = c.Allies.Find(unit => unit.Seat == job.SeatIndex && !unit.IsSite &&
                        AtlasBuilding.IsEngineer(unit.Definition.Identity.UnitId) &&
                        c.Assignment(unit).OrderId == job.Id);
                if (actor.Id == 0) continue;
                var options = new List<AtlasEconomyOption> { default };
                if (job.Status == WorkStatus.Active)
                    options.Add(new AtlasEconomyOption(AtlasEconomyAction.Pause, job.UnitId, job.Position, job.TargetId));
                if (job.Status == WorkStatus.Paused || economy.MassStalled || economy.EnergyStalled)
                    options.Add(new AtlasEconomyOption(AtlasEconomyAction.Resume, job.UnitId, job.Position, job.TargetId));
                var view = new AtlasEconomyView(c, actor, options, job);
                int selected = Select(view);
                if (selected == 0) continue;
                budget.ChangeOrder(ref orders.ElementAt(i), options[selected].Action == AtlasEconomyAction.Pause, product);
                Results.Add(new AtlasEconomyResult(view, selected, AtlasEconomyStatus.Submitted, job.Id));
            }
        }
    }
}

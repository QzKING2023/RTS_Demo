using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public partial struct EconomySystem
    {
        private void ProcessRetools(ref AtlasFrame frame, DynamicBuffer<FactoryRetoolCommand> commands,
            DynamicBuffer<FactoryRetoolReceipt> receipts, ref UnitCatalogBlob catalog, ref MapBlueprintBlob map)
        {
            if (receipts.IsCreated) receipts.Clear();
            foreach (var command in commands)
            {
                var result = AcceptFactoryCommand(ref frame, command, ref catalog, ref map, out var order);
                if (receipts.IsCreated)
                    receipts.Add(new FactoryRetoolReceipt
                    {
                        Tick = frame.Tick, Command = command, Rejection = result, Order = order
                    });
            }
            commands.Clear();

            // 收到指令的本步计入三秒。先处理所有指令，最后一步也不能插入新指令。
            for (int i = 0; i < participants.Length; i++)
            {
                ref var unit = ref participants.ElementAt(i);
                if (!unit.Alive || !unit.Definition.Identity.IsUniversalFactory ||
                    !frame.Factories.TryGetComponent(unit.Entity, out var factory) || !factory.Retooling) continue;

                int prior = factory.ActiveOrderId == 0 ? -1 : FindUnsortedOrder(frame.Orders, factory.ActiveOrderId);
                if (prior >= 0)
                {
                    // 主动撤单和暂停也是直接修改工单的操作。改装期间保持原状。
                    frame.Orders.ElementAt(prior).Status = factory.RetoolOrderStatus;
                    if (unit.Assignment.OrderId != factory.ActiveOrderId)
                    {
                        unit.Assignment = new WorkAssignment { OrderId = factory.ActiveOrderId };
                        frame.Assignments[unit.Entity] = unit.Assignment;
                    }
                }
                factory.RetoolTicksRemaining--;
                factory.RetoolFlashTicks = factory.RetoolTicksRemaining;
                if (!factory.Retooling)
                {
                    unit.RetoolFinished = true;
                    var pending = factory.PendingRetool;
                    factory.PendingRetool = default;
                    factory.RetoolOrderStatus = default;
                    if (pending.TargetUnitId != 0 && catalog.TryGetById(pending.TargetUnitId, out var target))
                    {
                        factory.ActiveModule = ModuleForProduct(pending, factory, target);
                        var order = SwitchProduct(ref frame, ref unit, ref factory, pending, prior, target);
                        if (receipts.IsCreated)
                            receipts.Add(new FactoryRetoolReceipt { Tick = frame.Tick, Command = pending, Order = order });
                    }
                    else factory.ActiveModule = pending.TargetModule;
                }
                frame.Factories[unit.Entity] = factory;
            }
        }

        private FactoryRetoolRejection AcceptFactoryCommand(ref AtlasFrame frame, in FactoryRetoolCommand command,
            ref UnitCatalogBlob catalog, ref MapBlueprintBlob map, out WorkOrder created)
        {
            created = default;
            if (!byId.TryGetValue(command.FactorySimId, out int index))
                return FactoryRetoolRejection.FactoryUnavailable;
            ref var unit = ref participants.ElementAt(index);
            var line = unit.Definition.Identity;
            if (unit.Alive && AtlasColossusFactory.IsMobileFactory(line, unit.Building.IsSite))
                return RetoolColossus(ref frame, ref unit, command, ref catalog, ref map, out created);
            if (!unit.Alive || !line.IsUniversalFactory || unit.Building.IsSite || !unit.Building.IsDeployed ||
                !frame.Factories.TryGetComponent(unit.Entity, out var factory) || factory.BaseTier != line.Tier ||
                factory.ActiveModule == FactoryModuleKind.None || factory.ActiveModule > FactoryModuleKind.Naval)
                return FactoryRetoolRejection.FactoryUnavailable;
            if (factory.Retooling) return FactoryRetoolRejection.LineOccupied;
            if (command.UpgradeBaseTier > TechTier.T3 || command.TargetModule > FactoryModuleKind.Naval)
                return FactoryRetoolRejection.InvalidRequest;
            int slot = FactorySeat(ref frame, unit.Owner.SeatIndex);
            if (slot < 0 || frame.Seats[slot].LiveCores == 0) return FactoryRetoolRejection.SeatUnavailable;

            int prior = FindFactoryOrder(frame.Orders, unit, factory.ActiveOrderId);
            if (prior >= 0 && (frame.Orders[prior].Kind != WorkKind.Production ||
                frame.Orders[prior].Progress >= 1 || command.UpgradeBaseTier != 0))
                return FactoryRetoolRejection.LineOccupied;
            if (command.NewOrderId != 0 && OrderIdUsed(ref frame, command.NewOrderId))
                return FactoryRetoolRejection.DuplicateOrder;

            if (command.UpgradeBaseTier != 0)
            {
                if (command.TargetUnitId != 0 || command.TargetModule != FactoryModuleKind.None ||
                    command.UpgradeBaseTier != factory.BaseTier + 1 || command.NewOrderId == 0)
                    return FactoryRetoolRejection.InvalidUpgrade;
                created = new WorkOrder
                {
                    Id = command.NewOrderId, SeatIndex = unit.Owner.SeatIndex, Kind = WorkKind.FactoryUpgrade,
                    ProducerId = unit.Id, UnitId = line.UnitId, Position = unit.Pose.Position,
                    UpgradeTier = command.UpgradeBaseTier
                };
                AssignFactoryOrder(ref frame, ref unit, created);
                factory.ActiveOrderId = created.Id;
                factory.RetoolProgress = created.Progress;
                frame.Factories[unit.Entity] = factory;
                return FactoryRetoolRejection.None;
            }

            var module = command.TargetModule;
            var target = default(UnitDefinitionBlob);
            if (command.TargetUnitId != 0)
            {
                if (command.NewOrderId == 0 || !catalog.TryGetById(command.TargetUnitId, out target) ||
                    target.Identity.Faction != Faction.Atlas || target.Identity.IsCommandCore ||
                    target.Identity.IsStructure || target.Identity.Tier > TechTier.T3 ||
                    target.Identity.Tier > factory.BaseTier)
                    return FactoryRetoolRejection.InvalidProduct;
                module = ModuleForProduct(command, factory, target);
                if (!AtlasBuilding.IsEngineer(target.Identity.UnitId) &&
                    !UniversalFactoryMath.ModuleMatchesDomain(module, target.Identity.Domain))
                    return FactoryRetoolRejection.ModuleMismatch;
                if (!math.all(math.isfinite(command.ExitPosition)) ||
                    !AtlasFactoryExit.CanStart(ref map, line.UnitId, unit.Pose.Position, target))
                    return FactoryRetoolRejection.InvalidPlacement;
            }
            else
            {
                if (module == FactoryModuleKind.None || command.NewOrderId != 0)
                    return FactoryRetoolRejection.InvalidRequest;
                if (prior >= 0 && frame.Orders[prior].HasInvestment && module != factory.ActiveModule &&
                    !AtlasBuilding.IsEngineer(frame.Orders[prior].UnitId))
                    return FactoryRetoolRejection.LineOccupied;
            }

            if (module != factory.ActiveModule)
            {
                factory.PendingRetool = command;
                factory.RetoolTicksRemaining = UniversalFactoryMath.RetoolSeconds * MatchState.TickRate;
                factory.ActiveOrderId = prior < 0 ? 0 : frame.Orders[prior].Id;
                factory.RetoolOrderStatus = prior < 0 ? default : frame.Orders[prior].Status;
                var seat = frame.Economies[slot];
                factory.RetoolStalls = prior >= 0 && factory.RetoolOrderStatus == WorkStatus.Active
                    ? new bool2(seat.MassStalled, seat.EnergyStalled) : default;
                if (prior >= 0 && command.TargetUnitId != 0) factory.LastHotSwapTick = frame.Tick;
            }
            else if (command.TargetUnitId != 0)
                created = SwitchProduct(ref frame, ref unit, ref factory, command, prior, target);
            frame.Factories[unit.Entity] = factory;
            return FactoryRetoolRejection.None;
        }

        private FactoryRetoolRejection RetoolColossus(ref AtlasFrame frame, ref Participant unit,
            in FactoryRetoolCommand command, ref UnitCatalogBlob catalog, ref MapBlueprintBlob map, out WorkOrder created)
        {
            created = default;
            if (AtlasColossusFactory.IsWading(ref map, unit.Definition, unit.Pose))
                return FactoryRetoolRejection.FactoryUnavailable;
            int slot = FactorySeat(ref frame, unit.Owner.SeatIndex);
            if (slot < 0 || frame.Seats[slot].LiveCores == 0) return FactoryRetoolRejection.SeatUnavailable;
            int prior = FindFactoryOrder(frame.Orders, unit, unit.Assignment.OrderId);
            if (prior >= 0 && frame.Orders[prior].Progress >= 1) return FactoryRetoolRejection.LineOccupied;
            if (command.NewOrderId != 0 && OrderIdUsed(ref frame, command.NewOrderId))
                return FactoryRetoolRejection.DuplicateOrder;
            if (command.UpgradeBaseTier != 0) return FactoryRetoolRejection.InvalidUpgrade;
            if (command.TargetModule is not (FactoryModuleKind.None or FactoryModuleKind.Land))
                return FactoryRetoolRejection.ModuleMismatch;
            if (command.TargetUnitId == 0 || command.NewOrderId == 0) return FactoryRetoolRejection.InvalidRequest;
            if (!AtlasColossusFactory.CanProduce(command.TargetUnitId) ||
                !catalog.TryGetById(command.TargetUnitId, out var target)) return FactoryRetoolRejection.InvalidProduct;
            if (!math.all(math.isfinite(command.ExitPosition)) ||
                !AtlasColossusFactory.CanStart(ref map, unit.Definition, unit.Pose, target))
                return FactoryRetoolRejection.InvalidPlacement;

            created = ReplaceProductionOrder(ref frame, ref unit, command, prior, target);
            return FactoryRetoolRejection.None;
        }

        private static FactoryModuleKind ModuleForProduct(in FactoryRetoolCommand command,
            in UniversalFactoryState factory, in UnitDefinitionBlob product)
        {
            if (command.TargetModule != FactoryModuleKind.None) return command.TargetModule;
            return AtlasBuilding.IsEngineer(command.TargetUnitId)
                ? factory.ActiveModule : UniversalFactoryMath.ModuleForDomain(product.Identity.Domain);
        }

        private static int FactorySeat(ref AtlasFrame frame, byte seat)
        {
            for (int i = 0; i < frame.Seats.Length; i++)
                if (frame.Seats[i].SeatIndex == seat && i < frame.Economies.Length) return i;
            return -1;
        }

        private bool OrderIdUsed(ref AtlasFrame frame, uint id)
        {
            if (FindUnsortedOrder(frame.Orders, id) >= 0) return true;
            // 跨挂件指令在完成前还没有新工单，但编号已经保留。
            foreach (var unit in participants)
                if (unit.Alive && unit.Definition.Identity.IsUniversalFactory &&
                    frame.Factories.TryGetComponent(unit.Entity, out var state) && state.Retooling &&
                    state.PendingRetool.NewOrderId == id) return true;
            return false;
        }

        private static WorkOrder SwitchProduct(ref AtlasFrame frame, ref Participant unit,
            ref UniversalFactoryState factory, in FactoryRetoolCommand command, int prior, in UnitDefinitionBlob target)
        {
            var order = ReplaceProductionOrder(ref frame, ref unit, command, prior, target);
            factory.ActiveOrderId = order.Id;
            factory.RetoolProgress = order.Progress;
            return order;
        }

        private static WorkOrder ReplaceProductionOrder(ref AtlasFrame frame, ref Participant unit,
            in FactoryRetoolCommand command, int prior, in UnitDefinitionBlob target)
        {
            var previous = prior < 0 ? default : frame.Orders[prior];
            ref var seat = ref frame.Economies.ElementAt(FactorySeat(ref frame, unit.Owner.SeatIndex));
            var result = UniversalFactoryMath.QuoteRetool(previous, target, seat.UsesEnergy);
            if (prior >= 0) frame.Orders.ElementAt(prior).Status = WorkStatus.Canceled;
            seat.TotalMassRetoolLoss += result.LostMass;
            seat.TotalEnergyRetoolLoss += result.LostEnergy;
            var order = new WorkOrder
            {
                Id = command.NewOrderId, SeatIndex = seat.SeatIndex, Kind = WorkKind.Production,
                ProducerId = unit.Id, Status = previous.Status, UnitId = command.TargetUnitId,
                Position = command.ExitPosition, Progress = result.Progress, CompletedWork = result.RetainedWork,
                PaidTick = result.Progress >= 1 ? frame.Tick : 0,
                InvestedMass = result.RetainedMass, InvestedEnergy = result.RetainedEnergy
            };
            AssignFactoryOrder(ref frame, ref unit, order);
            return order;
        }

        private static void AssignFactoryOrder(ref AtlasFrame frame, ref Participant unit, in WorkOrder order)
        {
            frame.Orders.Add(order);
            unit.Assignment = new WorkAssignment { OrderId = order.Id };
            frame.Assignments[unit.Entity] = unit.Assignment;
        }
    }
}

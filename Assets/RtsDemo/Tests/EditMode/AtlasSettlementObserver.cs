using System;
using System.IO;
using System.Collections.Generic;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    internal struct AtlasSettlementTick
    {
        public uint Tick;
        public double OpeningMass, OpeningEnergy, Mined, CoreMass, Fabricated, Reclaimed, GeneratedEnergy;
        public readonly double GeneratedMass => Mined + CoreMass + Fabricated;
        public double MassSpent, EnergySpent, MassOverflow, EnergyOverflow, MassRetoolLoss, EnergyRetoolLoss;
        public double MassStored, EnergyStored;
        public float SettledMassCap, SettledEnergyCap, MassCap, EnergyCap;
        public bool EnergyStalled;
    }

    internal sealed class AtlasMineTimeline
    {
        public int2 Cell;
        public float2 Site;
        public uint OrderId, SimId, AcceptedTick, CompleteTick, IncomeTick;
        public double Mass;
        public readonly List<(uint Tick, double Mass)> Income = new();
    }

    internal sealed class AtlasFactoryRecord
    {
        public AtlasFactoryDecision Decision;
        public AtlasFactoryOption[] Candidates, Excluded;
        public FactoryRetoolReceipt? Receipt;
        public FactoryOrderOutcome Outcome;
    }

    internal sealed class AtlasSeatTimeline
    {
        public readonly List<AtlasSettlementTick> Ticks = new();
        public readonly List<AtlasMineTimeline> Mines = new();
        public readonly List<FactoryOrderOutcome> Orders = new(), CombatDeliveries = new();
        // 与完整记录共用订单对象。按受理顺序加入，结算确认完工或中止后才移除。
        internal readonly List<FactoryOrderOutcome> UnfinishedOrders = new();
        public readonly List<AtlasFactoryRecord> Decisions = new();
        public readonly HashSet<uint> ExitRelocations = new();
        public AtlasMineTimeline FirstMine, SecondMine;
        public byte TeamIndex;
        public uint FirstIncomeTick, SecondIncomeTick;
        public uint FirstHit, FirstLoss, FirstDamage, FirstShieldHit, EliminationTick;
        public SeatEconomy End;

        readonly Dictionary<uint, AtlasMineTimeline> construction = new();
        readonly Dictionary<uint, AtlasMineTimeline> extractors = new();
        AtlasMineTimeline earning;
        double extracted;

        internal void TrackConstruction(uint tick, WorkOrder order, float cellSize)
        {
            if (!construction.TryGetValue(order.Id, out var mine))
            {
                mine = new AtlasMineTimeline
                {
                    AcceptedTick = tick, Site = order.Position, OrderId = order.Id,
                    Cell = (int2)math.floor(order.Position / cellSize)
                };
                construction.Add(order.Id, mine);
            }
            if (order.Status == WorkStatus.Complete && mine.CompleteTick == 0) mine.CompleteTick = tick;
        }

        internal void AddExtractor(AtlasMineTimeline mine)
        {
            extractors.Add(mine.SimId, mine);
            Mines.Add(mine);
        }

        internal void Record(uint tick, DepositSettlement entry)
        {
            if (entry.CompletedOrderId != 0)
            {
                var built = construction[entry.CompletedOrderId];
                if (built.CompleteTick != tick || built.SimId != 0 || !built.Cell.Equals(entry.Cell) || entry.Mass != 0)
                    throw new InvalidOperationException($"Seat {entry.SeatIndex} tick {tick}: invalid mine order {entry.CompletedOrderId}.");
                built.SimId = entry.SimId;
                AddExtractor(built);
                return;
            }

            var mine = extractors[entry.SimId];
            if (!mine.Cell.Equals(entry.Cell) || mine.CompleteTick >= tick || entry.Mass <= 0)
                throw new InvalidOperationException($"Seat {entry.SeatIndex} tick {tick}: invalid extractor {entry.SimId}.");
            if (mine.IncomeTick == 0) mine.IncomeTick = tick;
            mine.Income.Add((tick, entry.Mass));
            mine.Mass += entry.Mass;
            extracted += entry.Mass;
            if (FirstMine == null)
            {
                FirstMine = mine;
                FirstIncomeTick = tick;
            }
            if (earning == null) earning = mine;
            else if (SecondMine == null && !mine.Cell.Equals(earning.Cell))
            {
                // Rebuilding the original deposit can restore concurrent mining,
                // but must not make the original deposit its own second source.
                SecondMine = mine.Cell.Equals(FirstMine.Cell) ? earning : mine;
                SecondIncomeTick = tick;
            }
        }

        internal void Record(uint tick, SeatEconomy row, uint eliminated)
        {
            EliminationTick = eliminated;
            if (FirstShieldHit == 0 && row.ShieldDamageIntercepted > 0) FirstShieldHit = tick;
            // Combat eliminates a seat after this tick's settlement. Later economy
            // passes skip it and leave the last tick's expenditure fields untouched.
            bool settled = eliminated == 0 || tick <= eliminated;
            // 按模拟的顺序累加，避免从大额累计值反推单刻收入时丢失精度。
            const float step = 1f / MatchState.TickRate;
            double core = settled ? row.CoreMassGeneration * step : 0;
            double fabricated = settled ? row.FabricationRate * step : 0;
            // 最后一座核心被毁时，战斗系统已清零当刻产速，但保留累计值。
            if (eliminated == tick)
            {
                core = row.TotalCoreMass - End.TotalCoreMass;
                fabricated = row.TotalMassFabricated - End.TotalMassFabricated;
            }
            Check("矿点采集", End.TotalMassMined + extracted, row.TotalMassMined);
            Check("核心基地", End.TotalCoreMass + core, row.TotalCoreMass);
            Check("质量制造", End.TotalMassFabricated + fabricated, row.TotalMassFabricated);
            Check("质量总产出", End.TotalMassGenerated + (extracted + core + fabricated), row.TotalMassGenerated);

            void Check(string source, double expected, double actual)
            {
                if (actual != expected)
                    throw new InvalidDataException($"第 {tick} 刻席位 {row.SeatIndex} 的{source}累计应为 {expected:R}，实际为 {actual:R}。");
            }
            Ticks.Add(new AtlasSettlementTick
            {
                Tick = tick, OpeningMass = End.MassStored, OpeningEnergy = End.EnergyStored, Mined = extracted,
                CoreMass = core, Fabricated = fabricated,
                Reclaimed = row.TotalMassReclaimed - End.TotalMassReclaimed,
                GeneratedEnergy = row.TotalEnergyGenerated - End.TotalEnergyGenerated,
                MassSpent = settled ? row.MassSpent : 0, EnergySpent = settled ? row.EnergySpent : 0,
                MassOverflow = row.TotalMassOverflowLoss - End.TotalMassOverflowLoss,
                EnergyOverflow = row.TotalEnergyOverflowLoss - End.TotalEnergyOverflowLoss,
                MassRetoolLoss = row.TotalMassRetoolLoss - End.TotalMassRetoolLoss,
                EnergyRetoolLoss = row.TotalEnergyRetoolLoss - End.TotalEnergyRetoolLoss,
                MassStored = row.MassStored, EnergyStored = row.EnergyStored, EnergyStalled = settled && row.EnergyStalled,
                // 出局后的刻只刷新容量，沿用上刻末容量作为无收支的起点。
                SettledMassCap = settled ? row.SettledMassStorageCap : End.MassStorageCap,
                SettledEnergyCap = settled ? row.SettledEnergyStorageCap : End.EnergyStorageCap,
                MassCap = row.MassStorageCap, EnergyCap = row.EnergyStorageCap
            });
            End = row;
            earning = null;
            extracted = 0;
        }
    }

    // 只在同一次 Sample 内复用。订单可能当刻中止、交付或被替换，即使总数没有变化也要重新读取。
    internal sealed class AtlasReplayOrders
    {
        public readonly List<WorkOrder> ActiveOrPaused = new();
        readonly HashSet<uint> delivering = new();
        readonly Dictionary<(uint Order, byte Seat, ushort Unit), uint> producers = new();

        public void Begin()
        {
            ActiveOrPaused.Clear();
            delivering.Clear();
            producers.Clear();
        }

        public void ExpectDelivery(uint order) => delivering.Add(order);

        public void Record(in WorkOrder order)
        {
            if (order.Status <= WorkStatus.Paused) ActiveOrPaused.Add(order);
            else if (order.Status == WorkStatus.Complete && order.Kind == WorkKind.Production &&
                     delivering.Count != 0 && delivering.Contains(order.Id))
                producers[(order.Id, order.SeatIndex, order.UnitId)] = order.ProducerId;
        }

        public uint Producer(uint order, byte seat, ushort unit) =>
            producers.TryGetValue((order, seat, unit), out var producer) ? producer : 0;
    }

    internal sealed class AtlasSettlementObserver
    {
        public readonly Dictionary<byte, AtlasSeatTimeline> Seats = new();
        public readonly List<FactoryRetoolReceipt> RejectedCommands = new();
        readonly HashSet<int2> deposits = new(), claimed = new();
        readonly Dictionary<uint, FactoryOrderOutcome> factoryOrders = new();
        readonly HashSet<uint> deliveredOrders = new(), spawned = new(), observedOrders = new();
        readonly Dictionary<Entity, float> health = new();
        readonly AtlasSeatTimeline[] ownersBySeat = new AtlasSeatTimeline[byte.MaxValue + 1];
        BlobAssetReference<UnitCatalogBlob> catalog;
        World world;
        Entity attached;
        float cellSize;
        uint lastTick;

        public void Attach(EntityManager manager, Entity match)
        {
            if (world != null || manager.GetComponentData<MatchState>(match).Tick != 0)
                throw new InvalidOperationException("Attach once at tick zero.");
            world = manager.World;
            attached = match;
            manager.AddBuffer<DepositSettlement>(match);
            manager.AddBuffer<AtlasFactoryDecision>(match);
            manager.AddBuffer<AtlasFactoryOption>(match);
            manager.AddBuffer<FactoryRetoolReceipt>(match);
            manager.AddBuffer<ProductionDelivery>(match);
            foreach (var row in manager.GetBuffer<SeatEconomy>(match, true))
            {
                var timeline = new AtlasSeatTimeline { End = row };
                Seats.Add(row.SeatIndex, timeline);
                ownersBySeat[row.SeatIndex] = timeline;
            }
            foreach (var seat in manager.GetBuffer<SeatState>(match, true))
                Seats[seat.SeatIndex].TeamIndex = seat.TeamIndex;
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            catalog = catalogs.GetSingleton<UnitCatalogSingleton>().Catalog;
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            cellSize = map.CellSize;
            for (int i = 0; i < map.MassDeposits.Length; i++) deposits.Add(map.MassDeposits[i]);
            using var units = manager.CreateEntityQuery(typeof(UnitSeatTeam), typeof(UnitIdentity), typeof(UnitPose));
            using var initial = units.ToEntityArray(Allocator.Temp);
            foreach (var unit in initial)
            {
                if (manager.GetComponentData<UnitIdentity>(unit).UnitId != 107) continue;
                var site = manager.GetComponentData<UnitPose>(unit).Position;
                Seats[manager.GetComponentData<UnitSeatTeam>(unit).SeatIndex].AddExtractor(new AtlasMineTimeline
                {
                    Site = site, Cell = (int2)math.floor(site / cellSize), SimId = manager.GetComponentData<SimId>(unit).Value
                });
            }
            ObserveHealth(manager, 0);
        }

        public void Observe(EntityManager manager, Entity match) => Observe(manager, match, null);

        internal void Observe(EntityManager manager, Entity match, AtlasReplayOrders current)
        {
            uint tick = manager.GetComponentData<MatchState>(match).Tick;
            if (manager.World != world || match != attached || tick != lastTick + 1)
                throw new InvalidOperationException($"Expected tick {lastTick + 1} of the attached match, got {tick}.");
            lastTick = tick;
            var depositsThisTick = manager.GetBuffer<DepositSettlement>(match, true);
            // 新采矿机必须先登记施工完工，再核对本刻交付。其余刻可随工厂订单一起登记施工。
            bool trackBeforeIncome = current == null;
            if (current != null)
            {
                foreach (var entry in depositsThisTick)
                    if (entry.CompletedOrderId != 0) { trackBeforeIncome = true; break; }
            }
            if (trackBeforeIncome)
            {
                foreach (var order in manager.GetBuffer<WorkOrder>(match, true))
                    TrackMine(tick, order);
            }
            claimed.Clear();
            foreach (var entry in depositsThisTick)
            {
                if (entry.Mass > 0 && (!deposits.Contains(entry.Cell) || !claimed.Add(entry.Cell)))
                    throw new InvalidOperationException($"Tick {tick}: invalid or duplicate deposit {entry.Cell}.");
                Seats[entry.SeatIndex].Record(tick, entry);
            }
            var states = manager.GetBuffer<SeatState>(match, true);
            var economies = manager.GetBuffer<SeatEconomy>(match, true);
            for (int i = 0; i < states.Length; i++)
            {
                if (states[i].SeatIndex != economies[i].SeatIndex)
                    throw new InvalidOperationException($"Tick {tick}: seat and economy disagree.");
                Seats[states[i].SeatIndex].Record(tick, economies[i], states[i].EliminationTick);
            }
            ObserveFactories(manager, match, tick, current, trackBeforeIncome);
            ObserveHealth(manager, tick, current != null);
            foreach (var ledger in manager.GetBuffer<SeatLedger>(match, true))
            {
                var seat = Seats[ledger.SeatIndex];
                if (seat.FirstLoss == 0 && ledger.Lost > 0) seat.FirstLoss = tick;
                if (seat.FirstDamage == 0 && ledger.TotalDamageDealt > 0) seat.FirstDamage = tick;
            }
        }

        void TrackMine(uint tick, in WorkOrder order)
        {
            if (order.Kind == WorkKind.Construction && order.UnitId == 107)
                Seats[order.SeatIndex].TrackConstruction(tick, order, cellSize);
        }

        void ObserveHealth(EntityManager manager, uint tick, bool indexed = false)
        {
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<Health>(), ComponentType.ReadOnly<UnitSeatTeam>());
            using var owners = query.ToComponentDataArray<UnitSeatTeam>(Allocator.Temp);
            int first = 0;
            if (indexed)
            {
                // 每刻仍取实际归属。所有在场席位都已有首次受伤记录时，无需再复制全体实体和生命值。
                while (first < owners.Length && ownersBySeat[owners[first].SeatIndex]?.FirstHit > 0) first++;
                if (first == owners.Length) return;
            }
            using var units = query.ToEntityArray(Allocator.Temp);
            using var values = query.ToComponentDataArray<Health>(Allocator.Temp);
            for (int i = first; i < units.Length; i++)
            {
                byte owner = owners[i].SeatIndex;
                var seat = indexed ? ownersBySeat[owner] ?? Seats[owner] : Seats[owner];
                if (seat.FirstHit > 0) continue;
                if (health.TryGetValue(units[i], out var before) && before > values[i].Current)
                    seat.FirstHit = tick;
                health[units[i]] = values[i].Current;
            }
        }

        void ObserveFactories(EntityManager manager, Entity match, uint tick, AtlasReplayOrders current, bool trackedMines)
        {
            var receipts = manager.GetBuffer<FactoryRetoolReceipt>(match, true);
            foreach (var receipt in receipts)
            {
                var order = receipt.Order;
                if (receipt.Tick != tick || receipt.Rejection != FactoryRetoolRejection.None && order.Id != 0)
                    throw new InvalidOperationException($"Tick {tick}: inconsistent factory receipt.");
                if (receipt.Rejection != FactoryRetoolRejection.None)
                {
                    RejectedCommands.Add(receipt);
                    continue;
                }
                if (order.Id == 0) continue; // Module-only change
                var command = receipt.Command;
                if (order.Id != command.NewOrderId || order.ProducerId != command.FactorySimId ||
                    (order.Kind == WorkKind.Production ? order.UnitId != command.TargetUnitId :
                        order.Kind != WorkKind.FactoryUpgrade || order.UpgradeTier != command.UpgradeBaseTier))
                    throw new InvalidOperationException($"Tick {tick}: inconsistent receipt for order {order.Id}.");
                var accepted = FactoryOrderOutcome.FromReceipt(receipt);
                factoryOrders.Add(order.Id, accepted);
                var seat = Seats[order.SeatIndex];
                // A replacement can pay the remaining balance after an exit change.
                // Compare with the still-active order before applying this tick's cancellations.
                var previousOrders = current == null ? seat.Orders : seat.UnfinishedOrders;
                if (order.Kind == WorkKind.Production && previousOrders.Exists(p =>
                    p.Order.ProducerId == order.ProducerId && p.Order.Status == WorkStatus.Active &&
                    p.Order.UnitId == order.UnitId && !p.Order.Position.Equals(order.Position)))
                    seat.ExitRelocations.Add(order.Id);
                seat.Orders.Add(accepted);
                if (current != null && order.Status <= WorkStatus.Paused) seat.UnfinishedOrders.Add(accepted);
            }
            ObserveDecisions(manager, match, tick, receipts);

            var deliveries = manager.GetBuffer<ProductionDelivery>(match, true);
            current?.Begin();
            foreach (var delivery in deliveries)
            {
                if (!deliveredOrders.Add(delivery.OrderId) || !spawned.Add(delivery.SimId) ||
                    delivery.Unit == Entity.Null || manager.GetComponentData<SimId>(delivery.Unit).Value != delivery.SimId)
                    throw new InvalidOperationException($"Tick {tick}: invalid delivery {delivery.OrderId}/{delivery.SimId}.");
                current?.ExpectDelivery(delivery.OrderId);
                // Core production has no factory receipt and cannot contribute a reinforcement.
                if (!factoryOrders.TryGetValue(delivery.OrderId, out var accepted)) continue;
                if (accepted.Order.Status > WorkStatus.Paused || accepted.Order.Kind != WorkKind.Production)
                    throw new InvalidOperationException($"Tick {tick}: unexpected delivery for order {delivery.OrderId}.");
                if (manager.GetComponentData<UnitSeatTeam>(delivery.Unit).SeatIndex != accepted.Order.SeatIndex ||
                    manager.GetComponentData<UnitIdentity>(delivery.Unit).UnitId != accepted.Order.UnitId)
                    throw new InvalidOperationException($"Tick {tick}: wrong owner or product for order {delivery.OrderId}.");
            }
            observedOrders.Clear();
            foreach (var order in manager.GetBuffer<WorkOrder>(match, true))
            {
                if (!trackedMines) TrackMine(tick, order);
                current?.Record(order);
                if (!factoryOrders.TryGetValue(order.Id, out var result)) continue;
                var previous = result.Order;
                if (!observedOrders.Add(order.Id) || previous.SeatIndex != order.SeatIndex ||
                    previous.ProducerId != order.ProducerId || previous.UpgradeTier != order.UpgradeTier ||
                    previous.UnitId != order.UnitId || previous.Kind != order.Kind ||
                    order.InvestedMass < previous.InvestedMass || order.InvestedEnergy < previous.InvestedEnergy)
                    throw new InvalidOperationException($"Tick {tick}: inconsistent factory order {order.Id}.");
                if (previous.Status > WorkStatus.Paused)
                {
                    // The final tick itself may have paid before a fatal hit.
                    // No subsequent settlement may touch that snapshot.
                    if (order.Status != previous.Status || order.Progress != previous.Progress ||
                        order.InvestedMass != previous.InvestedMass || order.InvestedEnergy != previous.InvestedEnergy ||
                        !order.Position.Equals(previous.Position) || order.ExitBlocked != previous.ExitBlocked ||
                        order.TargetId != previous.TargetId)
                        throw new InvalidOperationException($"Tick {tick}: final order {order.Id} changed.");
                    continue;
                }
                var seat = Seats[order.SeatIndex];
                result.Settle(order, tick, deliveries, seat.End);
                if (current != null && order.Status > WorkStatus.Paused) seat.UnfinishedOrders.Remove(result);
                if (order.Kind != WorkKind.Production) continue;
                if ((order.Status == WorkStatus.Complete) != (result.DeliveryTick == tick))
                    throw new InvalidOperationException($"Tick {tick}: completion and spawn disagree for order {order.Id}.");
                if (result.DeliveryTick != tick) continue;
                // The invested total includes retained work from a previous order. A
                // delivery must account for exactly one product, including that credit.
                if (!catalog.Value.TryGetById(order.UnitId, out var product) ||
                    !OnePrice(order.InvestedMass, product.Combat.MassCost) ||
                    !OnePrice(order.InvestedEnergy, seat.End.UsesEnergy ? product.Combat.EnergyCost : 0))
                    throw new InvalidOperationException($"Tick {tick}: incorrect total cost for delivery {order.Id}.");
                if (result.Payments.Count == 0 || seat.ExitRelocations.Contains(order.Id)) continue;
                if (!product.Identity.IsStructure && !product.Identity.IsCommandCore && product.Identity.Role != TacticalRole.ReconSensor &&
                    product.Weapon.Mode != WeaponMode.None && product.Weapon.Damage > 0)
                    seat.CombatDeliveries.Add(result);
            }
            if (observedOrders.Count != factoryOrders.Count)
                throw new InvalidOperationException($"Tick {tick}: a factory order disappeared.");
        }

        void ObserveDecisions(EntityManager manager, Entity match, uint tick, DynamicBuffer<FactoryRetoolReceipt> receipts)
        {
            var options = manager.GetBuffer<AtlasFactoryOption>(match, true).AsNativeArray();
            foreach (var decision in manager.GetBuffer<AtlasFactoryDecision>(match, true))
            {
                // A controlled scenario can advance settlement without running AI.
                if (decision.Tick < tick) continue;
                if (decision.Tick != tick) throw new InvalidOperationException($"Tick {tick}: future factory decision.");
                var record = new AtlasFactoryRecord
                {
                    Decision = decision,
                    Candidates = options.GetSubArray(decision.Start, decision.CandidateCount).ToArray(),
                    Excluded = options.GetSubArray(decision.Start + decision.CandidateCount, decision.ExcludedCount).ToArray()
                };
                Seats[decision.Seat].Decisions.Add(record);
                var choice = decision.Choice;
                if (record.Candidates.Length == 0 ? choice.Action != AtlasFactoryAction.None :
                    !choice.Equals(record.Candidates[0]))
                    throw new InvalidOperationException($"Tick {tick}: inconsistent choice at factory {decision.Factory}.");
                bool needsCommand = choice.Action is AtlasFactoryAction.Produce or AtlasFactoryAction.ChangeProduct or
                    AtlasFactoryAction.Upgrade or AtlasFactoryAction.ChangeExit;
                if (needsCommand != (decision.CommandIndex >= 0))
                    throw new InvalidOperationException($"Tick {tick}: unexpected submission state for factory {decision.Factory}.");
                if (!needsCommand) continue;
                var command = decision.Command;
                if (decision.CommandIndex >= receipts.Length || !receipts[decision.CommandIndex].Command.Equals(command) ||
                    command.FactorySimId != decision.Factory || command.TargetUnitId != choice.Product ||
                    command.TargetModule != choice.Module || !command.ExitPosition.Equals(choice.Position) ||
                    command.UpgradeBaseTier != (choice.Action == AtlasFactoryAction.Upgrade ? choice.Tier : 0))
                    throw new InvalidOperationException($"Tick {tick}: altered or missing command for factory {decision.Factory}.");
                var receipt = receipts[decision.CommandIndex];
                record.Receipt = receipt;
                if (receipt.Rejection != FactoryRetoolRejection.None) continue;
                record.Outcome = factoryOrders[receipt.Order.Id];
                if (record.Outcome.Order.SeatIndex != decision.Seat)
                    throw new InvalidOperationException($"Tick {tick}: wrong seat for factory {decision.Factory}.");
            }
        }

        // Production accumulates many fractions of the catalog price as floats.
        static bool OnePrice(float paid, float cost) => Math.Abs(paid - cost) <= Math.Max(.001f, cost * .00002f);
    }
}

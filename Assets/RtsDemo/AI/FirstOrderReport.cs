using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum OrderEventKind : byte
    {
        Accepted, Paused, Stalled, Resumed, AwaitingDelivery, Upgraded, Delivered, Canceled, Orphaned, Unfinished
    }

    public enum FirstOrderIssue : byte { None, MissingFactory, MissingTick, MissingOrder, MissingDelivery, Exception, MissingLedger }

    [Serializable]
    public struct FirstOrderDefenseArea
    {
        public float2 Min, Max;
        // Zero direction denotes the preselected controlled defense rectangle.
        public int Axis, Direction;

        public FirstOrderDefenseArea(float2 min, float2 max)
        {
            if (!math.all(math.isfinite(min)) || !math.all(math.isfinite(max)) || math.any(min > max))
                throw new ArgumentException("The defense area must have finite ordered bounds.");
            Min = min;
            Max = max;
            Axis = Direction = 0;
        }

        internal static FirstOrderDefenseArea Midfield(EntityManager manager, byte seat)
        {
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            int axis = map.Symmetry == MapSymmetry.MirrorZ ? 1 : 0;
            float2 min = 0, max = (float2)map.Size * map.CellSize;
            float middle = max[axis] * .5f;
            min[axis] = middle - 2 * map.CellSize;
            max[axis] = middle + 2 * map.CellSize;
            using var units = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(UnitPose));
            using var entities = units.ToEntityArray(Allocator.Temp);
            foreach (var unit in entities)
            {
                if (manager.GetComponentData<UnitSeatTeam>(unit).SeatIndex != seat ||
                    !manager.GetComponentData<UnitIdentity>(unit).IsCommandCore) continue;
                var spawn = manager.GetComponentData<UnitPose>(unit).Position;
                return new FirstOrderDefenseArea(min, max) { Axis = axis, Direction = spawn[axis] < middle ? 1 : -1 };
            }
            return default;
        }

        internal readonly bool Arrived(float2 position) => Direction == 0 ? Contains(position) :
            Direction > 0 ? position[Axis] >= Min[Axis] : position[Axis] <= Max[Axis];

        internal readonly bool Contains(float2 position) => math.all(position >= Min & position <= Max);
    }

    [Serializable]
    public struct OrderEvent
    {
        public uint Tick;
        public OrderEventKind Kind;
    }

    [Serializable]
    public struct OrderPayment
    {
        public uint Tick;
        public float Mass, Energy;
    }

    [Serializable]
    public sealed class FactoryOrderOutcome
    {
        public WorkOrder Order;
        public OrderEventKind LastEvent;
        public List<OrderEvent> Events = new();
        public List<OrderPayment> Payments = new();
        public float TransferredMass, TransferredEnergy;
        public uint AcceptedTick, PaidTick, UpgradeTick, DeliveryTick, UnitSimId, ArrivalTick;
        public TechTier ProductTier;
        internal Entity Unit;

        // The accepted order already includes retool credit, before this tick's actual payment.
        public static FactoryOrderOutcome FromReceipt(in FactoryRetoolReceipt receipt)
        {
            var result = new FactoryOrderOutcome
            {
                AcceptedTick = receipt.Tick, Order = receipt.Order,
                TransferredMass = receipt.Order.InvestedMass, TransferredEnergy = receipt.Order.InvestedEnergy
            };
            result.Note(receipt.Tick, OrderEventKind.Accepted);
            return result;
        }

        internal void Note(uint tick, OrderEventKind kind)
        {
            if (Events.Count != 0 && LastEvent == kind) return;
            LastEvent = kind;
            Events.Add(new OrderEvent { Tick = tick, Kind = kind });
        }

        public void Settle(WorkOrder current, uint tick, DynamicBuffer<ProductionDelivery> deliveries,
            in SeatEconomy economy)
        {
            bool advanced = current.Progress > Order.Progress;
            if (current.InvestedMass > Order.InvestedMass || current.InvestedEnergy > Order.InvestedEnergy)
                Payments.Add(new OrderPayment
                {
                    Tick = tick, Mass = current.InvestedMass - Order.InvestedMass,
                    Energy = current.InvestedEnergy - Order.InvestedEnergy
                });
            Order = current;
            if (current.Status == WorkStatus.Canceled) Note(tick, OrderEventKind.Canceled);
            else if (current.Status == WorkStatus.Paused) Note(tick, OrderEventKind.Paused);
            else if (current.Status == WorkStatus.Active && current.ExitBlocked)
                Note(tick, OrderEventKind.AwaitingDelivery);
            else if (current.Status == WorkStatus.Active && !advanced && (economy.EnergyStalled || economy.MassThrottle < 1))
                Note(tick, OrderEventKind.Stalled);
            else if (advanced && LastEvent is OrderEventKind.Paused or OrderEventKind.Stalled)
                Note(tick, OrderEventKind.Resumed);
            if (PaidTick == 0 && current.Progress >= 1) PaidTick = tick;
            if (current.Kind == WorkKind.FactoryUpgrade && current.Status == WorkStatus.Complete)
            {
                UpgradeTick = tick;
                Note(tick, OrderEventKind.Upgraded);
            }
            foreach (var delivery in deliveries)
            {
                if (delivery.OrderId != current.Id) continue;
                UnitSimId = delivery.SimId;
                Unit = delivery.Unit;
                ProductTier = delivery.Tier;
                DeliveryTick = tick;
                Note(tick, OrderEventKind.Delivered);
            }
        }
    }

    public enum FirstOrderResult : byte { Unobserved, Fighting, Victory, Defeat, Unresolved }
    public enum FirstOrderEnd : byte { Running, Official, TickLimit, Exception }

    [Serializable]
    public struct FirstOrderWindow
    {
        public uint Tick, ElapsedTicks, MassStallTicks, EnergyStallTicks;
        public int Deliveries;
        public FirstOrderResult Result;
        public double FriendlyLoss, EnemyLoss, FriendlyFrontLoss, EnemyFrontLoss;
        public readonly double NetLossAdvantage => EnemyLoss - FriendlyLoss;
        public readonly bool HasValidLosses => Valid(FriendlyLoss) && Valid(EnemyLoss) &&
            Valid(FriendlyFrontLoss) && Valid(EnemyFrontLoss);

        static bool Valid(double loss) => double.IsFinite(loss) && loss >= 0;
    }

    [Serializable]
    public sealed class FirstOrderReport
    {
        public const uint TickLimit = 36000;
        public List<FactoryOrderOutcome> Orders = new();
        public FirstOrderWindow Latest, At30, At60, At120;
        public FirstOrderEnd End;
        public int WinningTeam = -1;
        public string Opening;
        public uint Seed;
        public byte Team, Seat;
        public uint DecisionTick, FactoryId, FirstOrderId;
        public FirstOrderPolicy Branch;
        public uint FirstT2DeliveryTick;
        public FirstOrderDefenseArea Area;
        public uint FirstArrivalTick, FirstArrivalOrderId, FirstOrderArrivalTick;
        public uint FactoryLostTick, SeatEliminatedTick;
        public FirstOrderIssue Issue;
        public uint IssueTick, IssueOrderId;
        public string Error;
        Entity factory;
        uint beforeMassStall, beforeEnergyStall;
        double2 beforeLoss;

        public void MarkException(uint tick, string reason)
        {
            if (Issue != FirstOrderIssue.None) return;
            End = FirstOrderEnd.Exception;
            Issue = FirstOrderIssue.Exception;
            IssueTick = tick;
            Error = reason;
        }

        internal void Begin(DoctrineContext context, Entity producer)
        {
            factory = producer;
            Team = context.Seat.TeamIndex;
            var economy = context.Observation.Economy;
            beforeMassStall = economy.MassStallTicks;
            beforeEnergyStall = economy.EnergyStallTicks;
            beforeLoss = Losses(context.Manager, context.Match, context.Tick);
        }

        double2 Losses(EntityManager manager, Entity match, uint tick)
        {
            var ledger = manager.HasBuffer<SeatLedger>(match) ? manager.GetBuffer<SeatLedger>(match, true) : default;
            var seats = manager.GetBuffer<SeatState>(match, true);
            if (ledger.IsCreated && ledger.Length == 2 && ledger[0].SeatIndex == seats[0].SeatIndex &&
                ledger[1].SeatIndex == seats[1].SeatIndex)
            {
                int own = ledger[0].SeatIndex == Seat ? 0 : 1;
                return new double2(ledger[own].MassLost, ledger[1 - own].MassLost);
            }
            Issue = FirstOrderIssue.MissingLedger;
            IssueTick = tick;
            return default;
        }

        internal void Record(EntityManager manager, Entity match, FirstOrderDecision target, uint tick)
        {
            if (Issue != FirstOrderIssue.None || End != FirstOrderEnd.Running) return;
            uint expected = Latest.Tick == 0 ? target.Tick : Latest.Tick + 1;
            if (tick != expected)
            {
                Issue = FirstOrderIssue.MissingTick;
                IssueTick = expected;
                return;
            }
            Latest.Tick = tick;
            if (tick == target.Tick)
            {
                DecisionTick = tick;
                FirstOrderId = target.Order.Id;
            }
            Latest.ElapsedTicks = tick - target.Tick + 1;
            var state = manager.GetComponentData<MatchState>(match);
            WinningTeam = state.WinningTeam;
            Latest.Result = !state.Finished ? FirstOrderResult.Fighting :
                WinningTeam == Team ? FirstOrderResult.Victory : FirstOrderResult.Defeat;
            if (state.Finished) End = FirstOrderEnd.Official;

            var economy = ObserveBattle(manager, match);
            if (Issue != FirstOrderIssue.None) return;
            ObserveOrders(manager, match, economy);
            if (Issue != FirstOrderIssue.None) return;
            ObserveArrivals(manager, manager.GetBuffer<BattlefieldLoss>(match, true));
            Capture(ref At30, 30);
            Capture(ref At60, 60);
            Capture(ref At120, 120);
            // An exact final observation may still cover a full window.
            if (!state.Finished && tick == TickLimit)
            {
                End = FirstOrderEnd.TickLimit;
                Latest.Result = FirstOrderResult.Unresolved;
            }
        }

        SeatEconomy ObserveBattle(EntityManager manager, Entity match)
        {
            var delta = Losses(manager, match, Latest.Tick) - beforeLoss;
            if (Issue != FirstOrderIssue.None) return default;
            Latest.FriendlyLoss = delta.x;
            Latest.EnemyLoss = delta.y;
            foreach (var loss in manager.GetBuffer<BattlefieldLoss>(match, true))
            {
                if (!Area.Contains(loss.Position)) continue;
                if (loss.Seat == Seat) Latest.FriendlyFrontLoss += loss.Mass;
                else Latest.EnemyFrontLoss += loss.Mass;
            }
            if (FactoryLostTick == 0 && !manager.HasComponent<UniversalFactoryState>(factory))
            {
                if (manager.HasComponent<Wreckage>(factory)) FactoryLostTick = Latest.Tick;
                else
                {
                    Issue = FirstOrderIssue.MissingFactory;
                    IssueTick = Latest.Tick;
                    return default;
                }
            }
            foreach (var row in manager.GetBuffer<SeatState>(match, true))
                if (row.SeatIndex == Seat) SeatEliminatedTick = row.EliminationTick;
            foreach (var economy in manager.GetBuffer<SeatEconomy>(match, true))
            {
                if (economy.SeatIndex != Seat) continue;
                Latest.MassStallTicks = economy.MassStallTicks - beforeMassStall;
                Latest.EnergyStallTicks = economy.EnergyStallTicks - beforeEnergyStall;
                return economy;
            }
            return default;
        }

        void ObserveOrders(EntityManager manager, Entity match, in SeatEconomy seat)
        {
            uint tick = Latest.Tick;
            foreach (var receipt in manager.GetBuffer<FactoryRetoolReceipt>(match, true))
            {
                var created = receipt.Order;
                if (receipt.Tick != tick || created.Id == 0 || created.SeatIndex != Seat ||
                    created.ProducerId != FactoryId) continue;
                Orders.Add(FactoryOrderOutcome.FromReceipt(receipt));
            }
            var orders = manager.GetBuffer<WorkOrder>(match, true);
            var deliveries = manager.GetBuffer<ProductionDelivery>(match, true);
            foreach (var outcome in Orders)
            {
                if (outcome.Order.Status > WorkStatus.Paused || outcome.LastEvent == OrderEventKind.Orphaned)
                    continue;
                bool found = false;
                foreach (var order in orders)
                {
                    if (order.Id != outcome.Order.Id || order.ProducerId != FactoryId ||
                        order.SeatIndex != Seat || order.Kind != outcome.Order.Kind ||
                        order.UnitId != outcome.Order.UnitId) continue;
                    found = true;
                    outcome.Settle(order, tick, deliveries, seat);
                    if (outcome.DeliveryTick == tick) Latest.Deliveries++;
                    // C0 cancels a lost factory's upgrade but may retain an
                    // active or paused production row, including after defeat.
                    if (FactoryLostTick != 0 && order.Status <= WorkStatus.Paused)
                        outcome.Note(tick, OrderEventKind.Orphaned);
                    else if ((End == FirstOrderEnd.Official || tick == TickLimit) && order.Status <= WorkStatus.Paused)
                        outcome.Note(tick, OrderEventKind.Unfinished);
                    if (FirstT2DeliveryTick == 0 && outcome.ProductTier == TechTier.T2)
                        FirstT2DeliveryTick = outcome.DeliveryTick;
                    break;
                }
                if (!found || outcome.Order.Status == WorkStatus.Complete &&
                    outcome.Order.Kind == WorkKind.Production && outcome.DeliveryTick == 0)
                {
                    Issue = found ? FirstOrderIssue.MissingDelivery : FirstOrderIssue.MissingOrder;
                    IssueTick = tick;
                    IssueOrderId = outcome.Order.Id;
                    return;
                }
            }
        }

        void ObserveArrivals(EntityManager manager, DynamicBuffer<BattlefieldLoss> losses)
        {
            foreach (var outcome in Orders)
            {
                if (outcome.DeliveryTick == 0 || outcome.ArrivalTick != 0 || !Arrived(outcome)) continue;
                outcome.ArrivalTick = Latest.Tick;
                if (outcome.Order.Id == FirstOrderId) FirstOrderArrivalTick = Latest.Tick;
                if (FirstArrivalTick != 0) continue;
                FirstArrivalTick = Latest.Tick;
                FirstArrivalOrderId = outcome.Order.Id;
            }

            bool Arrived(FactoryOrderOutcome row)
            {
                if (manager.HasComponent<Health>(row.Unit))
                    return Area.Arrived(manager.GetComponentData<UnitPose>(row.Unit).Position);
                // Combat resolves after movement. Only this tick's actual casualties
                // retain a final position here, excluding elimination cleanup.
                foreach (var loss in losses)
                    if (loss.SimId == row.UnitSimId) return Area.Arrived(loss.Position);
                return false;
            }
        }

        void Capture(ref FirstOrderWindow window, uint seconds)
        {
            if (window.Result == FirstOrderResult.Unobserved &&
                (End == FirstOrderEnd.Official || Latest.ElapsedTicks == seconds * MatchState.TickRate))
                window = Latest;
        }
    }
}

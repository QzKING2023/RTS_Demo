using System;
using System.Collections.Generic;
using RtsDemo.AI;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Presentation
{
    // 仅由实机复验读取。所有信息都来自这一刻已经结算的订单、命令和武器状态。
    public sealed partial class DuelMatchRecord
    {
        [Serializable]
        public sealed class FactoryWork
        {
            public uint Id, Factory, Start, End, BlockedTicks;
            public int Product;
            public string Upgrade, Status;
            public float Mass, Energy;
        }

        [Serializable]
        public sealed class CoreAttack
        {
            public uint Actor, FirstOrder, FirstFire, LastFire, Fires, FirstTarget;
            public int Unit, Wave;
            public string Assignment;
            public float X, Z;
        }

        [Serializable]
        public struct Assistance
        {
            public uint Tick, Actor;
            public int Request, Retained;
            public string Kind, Phase;
        }

        int ordersRead, eventsRead;
        readonly HashSet<uint> seenOrders = new();
        readonly List<(int index, FactoryWork row)> pending = new();
        readonly Dictionary<uint, (AtlasTacticalReason reason, int wave)> duties = new();
        readonly Dictionary<(uint actor, AtlasTacticalReason reason, int wave, float2 site), CoreAttack> attacks = new();
        readonly List<(Entity entity, int team, CoreAttack row)> focused = new();

        Seat Owner(byte index) => Seats[index / 4 * SeatsPerTeam + index % 4];

        void ObserveAssaults()
        {
            ObserveFactories();
            bool changed = false;
            var events = manager.GetBuffer<AiDoctrineEvent>(match, true);
            while (eventsRead < events.Length)
            {
                var item = events[eventsRead++];
                if (item.EventKind == AiEventKind.Support)
                {
                    var phase = (AtlasSupportPhase)item.Route;
                    if (phase is AtlasSupportPhase.Requested or AtlasSupportPhase.Accepted or
                        AtlasSupportPhase.OnSite or AtlasSupportPhase.Arrived or AtlasSupportPhase.Withdrawn)
                        Owner(item.SeatIndex).AssistanceEvents.Add(new Assistance
                        {
                            Tick = item.Tick, Actor = item.ActorSimId, Request = item.Wave,
                            Kind = item.Support.Kind.ToString(), Phase = phase.ToString(), Retained = item.Support.Retained
                        });
                }
                else if (item.EventKind == AiEventKind.TacticalAssignment)
                {
                    duties[item.ActorSimId] = (item.Reason, item.Wave);
                    changed = true;
                }
                else if (item.EventKind == AiEventKind.ObjectiveAssigned) changed = true;
            }
            // 接应者走到射程内时，任务名称可能不变。核对真正生效的命令，不用任务名称推断集火。
            if (changed) ReadFocusOrders();
            foreach (var (entity, team, row) in focused)
            {
                if (!manager.HasComponent<WeaponState>(entity) || !manager.HasComponent<LandOrder>(entity)) continue;
                var command = manager.GetComponentData<LandOrder>(entity);
                if (!command.FocusVisibleCore || math.any(command.CorePosition != new float2(row.X, row.Z))) continue;
                var weapon = manager.GetComponentData<WeaponState>(entity);
                // 一座炮位的一次齐射只记一次。独立装填和停电延迟都不能伪造开火。
                uint targetId = weapon.LastFireTick == Tick && weapon.ShotCount > 0 ? weapon.TargetId : 0;
                for (int i = -1; i < weapon.Additional.Length; i++)
                {
                    if (i >= 0)
                    {
                        var mount = weapon.Additional[i];
                        if (mount.LastFireTick != Tick || mount.ShotCount == 0) continue;
                        targetId = mount.TargetId;
                    }
                    if (targetId == 0 || !liveCores.TryGetValue(targetId, out var target) || target.team == team ||
                        math.any(target.position != command.CorePosition)) continue;
                    if (row.Fires++ == 0)
                    {
                        row.FirstFire = Tick;
                        row.FirstTarget = targetId;
                    }
                    row.LastFire = Tick;
                }
            }
            // 实体查询的遍历顺序不属于战果。重开时按首次命令和稳定的实例编号逐行比较。
            if (Finished || Tick == Limit)
                foreach (var seat in Seats)
                    seat.CoreAttacks.Sort((a, b) => (a.FirstOrder, a.Actor).CompareTo((b.FirstOrder, b.Actor)));
        }

        void ReadFocusOrders()
        {
            focused.Clear();
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<LandOrder>(),
                ComponentType.ReadOnly<WeaponState>(), ComponentType.ReadOnly<SimId>(),
                ComponentType.ReadOnly<UnitSeatTeam>(), ComponentType.ReadOnly<UnitIdentity>());
            using var orders = query.ToComponentDataArray<LandOrder>(Allocator.Temp);
            int first = 0;
            while (first < orders.Length && !orders[first].FocusVisibleCore) first++;
            if (first == orders.Length) return;
            using var entities = query.ToEntityArray(Allocator.Temp);
            for (int i = first; i < orders.Length; i++)
            {
                if (!orders[i].FocusVisibleCore) continue;
                var entity = entities[i];
                var actor = manager.GetComponentData<SimId>(entity).Value;
                var owner = manager.GetComponentData<UnitSeatTeam>(entity);
                var unit = manager.GetComponentData<UnitIdentity>(entity);
                var point = orders[i].CorePosition;
                duties.TryGetValue(actor, out var duty);
                var key = (actor, duty.reason, duty.wave, point);
                if (!attacks.TryGetValue(key, out var row))
                {
                    row = new CoreAttack
                    {
                        Actor = actor, Unit = unit.UnitId, Wave = duty.wave, Assignment = duty.reason.ToString(),
                        FirstOrder = Tick, X = point.x, Z = point.y
                    };
                    attacks.Add(key, row);
                    Owner(owner.SeatIndex).CoreAttacks.Add(row);
                }
                focused.Add((entity, owner.TeamIndex, row));
            }
        }

        // 只记已进入结算的订单。保留取消、暂停和阻塞，完工后停止读取该订单。
        void ObserveFactories()
        {
            var orders = manager.GetBuffer<WorkOrder>(match, true);
            // 跨模块换装会插入预留编号的订单，重新排序后旧订单的下标可能变化。
            if (orders.Length != ordersRead)
            {
                for (int i = 0; i < orders.Length; i++)
                {
                    var order = orders[i];
                    if (!seenOrders.Add(order.Id)) continue;
                    if (order.Kind is not (WorkKind.FactoryUpgrade or WorkKind.Production)
                        && !(order.Kind == WorkKind.Construction && order.UnitId == 122)) continue;
                    var row = new FactoryWork
                    {
                        Id = order.Id, Factory = order.ProducerId, Start = Tick,
                        Product = order.Kind == WorkKind.FactoryUpgrade ? 0 : order.UnitId,
                        Upgrade = order.Kind == WorkKind.FactoryUpgrade ? order.UpgradeTier.ToString() : ""
                    };
                    Owner(order.SeatIndex).FactoryOrders.Add(row);
                    pending.Add((i, row));
                }
                ordersRead = orders.Length;
            }
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var (index, row) = pending[i];
                if ((uint)index >= (uint)orders.Length || orders[index].Id != row.Id)
                {
                    int j = 0;
                    while (j < orders.Length && orders[j].Id != row.Id) j++;
                    if (j == orders.Length) throw new InvalidOperationException($"生产记录的订单 {row.Id} 缺失。");
                    index = j;
                    pending[i] = (j, row);
                }
                var order = orders[index];
                row.Mass = order.InvestedMass;
                row.Energy = order.InvestedEnergy;
                if (order.ExitBlocked) row.BlockedTicks++;
                if (order.Status <= WorkStatus.Paused)
                {
                    row.Status = order.Status == WorkStatus.Active ? nameof(WorkStatus.Active) : nameof(WorkStatus.Paused);
                    continue;
                }
                row.Status = order.Status.ToString();
                row.End = Tick;
                pending.RemoveAt(i);
            }
        }
    }
}

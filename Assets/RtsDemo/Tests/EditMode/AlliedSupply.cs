using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Tests
{
    internal sealed partial class AlliedReplay
    {
        sealed class Delivery
        {
            public Entity Entity;
            public uint Id, Born, Order, Producer, Moved, LeftCell, Traveled, Lost;
            public float2 Origin;
        }

        readonly Dictionary<uint, Delivery> deliveries = new();
        readonly List<Delivery> nearby = new();
        readonly Dictionary<uint, uint> lastIncome = new();
        readonly Dictionary<uint, double> yieldByMine = new();
        readonly double[] creditBySeat = new double[MatchLaunchConfig.SeatCount];
        readonly List<(byte Seat, BuildingFootprint Box, RtsDemo.Core.TechTier Tier)> massStores = new();
        float extraction = 1;

        // 本刻交付或被毁的仓库从下一刻起影响邻接。保留上次采样时已完工的仓库。
        void CaptureMassStores()
        {
            massStores.Clear();
            foreach (uint id in buildings)
            {
                var (entity, seat, type) = roster[id];
                // 本刻先结算再完成升级。核对完本刻产量后，才为下一刻更新建筑信息。
                if (manager.HasComponent<UnitIdentity>(entity))
                {
                    var current = manager.GetComponentData<UnitIdentity>(entity);
                    if (current.CatalogIndex != type.CatalogIndex || current.Tier != type.Tier || current.UnitId != type.UnitId)
                    {
                        type = current;
                        roster[id] = (entity, seat, type);
                    }
                }
                if (type.UnitId != 172 || !manager.HasComponent<Health>(entity) ||
                    manager.GetComponentData<Health>(entity).Current <= 0 ||
                    manager.GetComponentData<AtlasBuilding>(entity).IsSite) continue;
                var position = manager.GetComponentData<UnitPose>(entity).Position;
                massStores.Add((seat, BuildingGrid.At(172, position, size), type.Tier));
            }
        }
        readonly double[] minedBySeat = new double[MatchLaunchConfig.SeatCount];
        readonly double[] massPaid = new double[MatchLaunchConfig.SeatCount];
        readonly double[] energyPaid = new double[MatchLaunchConfig.SeatCount];
        StreamWriter waits, activeOptions, delivered, account, payments, production;
        AtlasFactoryActivity activity;

        void OpenSupply()
        {
            using var macro = manager.CreateEntityQuery(typeof(LargeMatchMacroConfig));
            if (!macro.IsEmptyIgnoreFilter) extraction = macro.GetSingleton<LargeMatchMacroConfig>().ExtractionMultiplier;
            activity = new AtlasFactoryActivity(manager, match);
            var idle = files.Table("idle", "tick,seat,factory,reason,mass,energy,committedMass,committedEnergy,minMass,minEnergy");
            activity.IdleTick += (tick, seat, factory, reason, funds, committed, minimum) =>
                idle.WriteLine(Csv($"{tick},{seat},{factory},{reason},{funds.x:R},{funds.y:R},{committed.x:R},{committed.y:R},{minimum.x:R},{minimum.y:R}"));
            delivered = files.Table("delivered", "tick,seat,id,order,unit,x,y");
            account = files.Table("account", "tick,seat,fromMass,fromEnergy,mined,reclaimed,power,spentMass,spentEnergy,overflowMass,overflowEnergy,retoolMass,retoolEnergy,storedMass,storedEnergy,energyStalled,massCap,energyCap,massStallTicks,energyStallTicks,coreMass,fabricated,generatedMass");
            const string optionFields = "tick,seat,factory,active,tier,task,choice,product,mass,committed,action,unit,preference,utility,excluded,risk,x,y,energy,committedEnergy,costMass,costEnergy,n,legal,excludedCount,module,optionTier,optionModule,work,rank,selected";
            waits = files.Table("waits", optionFields);
            activeOptions = files.Table("activeOptions", optionFields);
            production = files.Table("factory", "tick,seat,factory,active,tier,task,choice,product,legal,excluded,n,submitted,order,rejection," +
                AtlasEncounterExport.InvestmentColumns);
            payments = files.Table("payments", "tick,seat,order,mass,energy");
        }

        void Supply(MatchState state)
        {
            uint tick = state.Tick;
            activity.Observe(currentOrders);
            const float step = 1f / MatchState.TickRate;
            Array.Clear(creditBySeat, 0, creditBySeat.Length);
            foreach (var m in Rows<DepositSettlement>())
            {
                if (m.CompletedOrderId == 0)
                {
                    if (!roster.TryGetValue(m.SimId, out var unit) || unit.Seat != m.SeatIndex ||
                        lastIncome.TryGetValue(m.SimId, out uint paid) && paid == tick)
                        throw new InvalidDataException($"第 {tick} 刻采矿机 {m.SimId} 归属不符或重复结算。");
                    // 原地升级仍沿用基础目录项，按结算时的等级取采矿速率。
                    var definition = catalog.Value.GetByIndex(unit.Type.CatalogIndex);
                    new AtlasBuilding().Apply(ref definition, unit.Type);
                    float rate = definition.Economy.ExtractionRate;
                    var mine = BuildingGrid.At(107, ((float2)m.Cell + .5f) * size, size);
                    float edges = 0;
                    foreach (var store in massStores)
                        if (store.Seat == unit.Seat)
                            edges += mine.SharedEdges(store.Box) * EconomySystem.AtlasEdgeWeight(store.Tier, unit.Type.Tier);
                    float expected = rate * extraction * EconomySystem.AtlasAdjacencyMultiplier(edges, 4 * mine.Side) * step;
                    if (m.Mass != expected)
                        throw new InvalidDataException($"第 {tick} 刻采矿机 {m.SimId} 产量 {m.Mass:R}，应为 {expected:R}。");
                    lastIncome[m.SimId] = tick;
                    yieldByMine.TryGetValue(m.SimId, out double prior);
                    yieldByMine[m.SimId] = prior + expected;
                    creditBySeat[m.SeatIndex] += expected;
                }
                files.Row("deposits", "tick,seat,id,mx,my,mass,order",
                    $"{tick},{m.SeatIndex},{m.SimId},{m.Cell.x},{m.Cell.y},{m.Mass:R},{m.CompletedOrderId}");
            }
            foreach (var row in settlement.Seats.Values)
            {
                var e = row.End;
                var index = e.SeatIndex;
                var t = row.Ticks[row.Ticks.Count - 1];
                double credit = creditBySeat[index];
                minedBySeat[index] += credit;
                if (t.Mined != credit || minedBySeat[index] != e.TotalMassMined)
                    throw new InvalidDataException($"第 {tick} 刻席位 {index} 采矿入账 {t.Mined:R}，按逐矿结算应为 {credit:R}。");
                massPaid[index] += t.MassSpent;
                energyPaid[index] += t.EnergySpent;
                account.WriteLine(Csv($"{tick},{index},{t.OpeningMass:R},{t.OpeningEnergy:R},{t.Mined:R},{t.Reclaimed:R},{t.GeneratedEnergy:R},{t.MassSpent:R},{t.EnergySpent:R},{t.MassOverflow:R},{t.EnergyOverflow:R},{t.MassRetoolLoss:R},{t.EnergyRetoolLoss:R},{t.MassStored:R},{t.EnergyStored:R},{t.EnergyStalled},{t.MassCap:R},{t.EnergyCap:R},{e.MassStallTicks},{e.EnergyStallTicks},{t.CoreMass:R},{t.Fabricated:R},{t.GeneratedMass:R}"));
                AtlasStorageAudit.Reconcile(tick, false, t.OpeningMass, t.SettledMassCap, t.MassCap,
                    t.GeneratedMass, t.Reclaimed, t.MassSpent, t.MassOverflow, t.MassStored);
                AtlasStorageAudit.Reconcile(tick, true, t.OpeningEnergy, t.SettledEnergyCap, t.EnergyCap,
                    t.GeneratedEnergy, 0, t.EnergySpent, t.EnergyOverflow, t.EnergyStored);
                foreach (var record in row.Decisions) Factory(record);
                row.Decisions.Clear();
                // 开局保留第二处矿的完整出资证明。后续只保留累计值和订单，逐刻收支已写入文件。
                if (tick == 5400)
                {
                    var evidence = new AtlasReinforcementEvidence(settlement, index, beforeDamage: false);
                    evidence.CheckPayments();
                    var p = evidence.Proof;
                    files.Row("funding", "seat,start,end,delivered,opening,paid,second,others,reclaimed,minimum,orders,nonMining",
                        $"{index},{p.Start},{p.End},{p.Delivered},{p.Opening:R},{p.Paid:R},{p.FromSecond:R},{p.OtherMines:R},{p.Reclaimed:R},{p.Minimum:R},{p.Orders},{p.NonMining:R}");
                }
                if (tick >= 5400)
                {
                    row.Ticks.Clear();
                    foreach (var mine in row.Mines) mine.Income.Clear();
                }
            }

            foreach (var d in Rows<ProductionDelivery>())
            {
                var unit = roster[d.SimId];
                var p = manager.GetComponentData<UnitPose>(d.Unit).Position;
                var vehicle = new Delivery { Entity = d.Unit, Id = d.SimId, Born = tick, Order = d.OrderId, Origin = p };
                if (currentOrders != null) vehicle.Producer = currentOrders.Producer(d.OrderId, unit.Seat, unit.Type.UnitId);
                else
                {
                    foreach (var o in Rows<WorkOrder>())
                        if (o.Id == d.OrderId && o.Kind == WorkKind.Production && o.Status == WorkStatus.Complete &&
                            o.UnitId == unit.Type.UnitId && o.SeatIndex == unit.Seat) vehicle.Producer = o.ProducerId;
                }
                if (d.Unit != unit.Entity || vehicle.Producer == 0 || !deliveries.TryAdd(d.SimId, vehicle))
                    throw new InvalidDataException($"第 {tick} 刻订单 {d.OrderId} 的交付实体与订单不符。");
                nearby.Add(vehicle);
                candidate.WriteLine($"delivery,{tick},{d.SimId}");
                delivered.WriteLine(Csv($"{tick},{unit.Seat},{d.SimId},{d.OrderId},{unit.Type.UnitId},{p.x:R},{p.y:R}"));
            }
            for (int i = nearby.Count - 1; i >= 0; i--)
            {
                var v = nearby[i];
                if (!manager.HasComponent<Health>(v.Entity)) v.Lost = tick;
                if (manager.HasComponent<UnitPose>(v.Entity))
                {
                    var p = manager.GetComponentData<UnitPose>(v.Entity).Position;
                    float distance = math.distance(v.Origin, p);
                    if (v.Moved == 0 && distance > .0001f) v.Moved = tick;
                    if (v.LeftCell == 0 && math.any(math.floor(p / size) != math.floor(v.Origin / size))) v.LeftCell = tick;
                    if (v.Traveled == 0 && distance >= size) v.Traveled = tick;
                }
                if (v.Lost != 0 || v.Traveled != 0 && v.LeftCell != 0) nearby.RemoveAt(i);
            }
        }

        void Factory(AtlasFactoryRecord record)
        {
            var d = record.Decision;
            production.WriteLine($"{d.Tick},{d.Seat},{d.Factory},{d.CurrentOrder},{d.Tier},{d.Task},{d.Choice.Action},{d.Choice.Product},{d.CandidateCount},{d.ExcludedCount},{d.Choice.Ordinal},{d.CommandIndex},{d.Command.NewOrderId},{record.Receipt?.Rejection},{AtlasEncounterExport.Investment(d)}");
            // 沿用空闲和变更出口的原表。其余在制决策另表保存，同样保留策略次序和全部排除项。
            var table = d.CurrentOrder != 0 && d.Choice.Action != AtlasFactoryAction.ChangeExit ? activeOptions : waits;
            for (int i = 0; i < record.Candidates.Length; i++) Write(record.Candidates[i], i);
            foreach (var option in record.Excluded) Write(option, -1);

            void Write(AtlasFactoryOption o, int rank)
            {
                table.WriteLine(Csv($"{d.Tick},{d.Seat},{d.Factory},{d.CurrentOrder},{d.Tier},{d.Task},{d.Choice.Action},{d.Choice.Product},{d.Available.x:R},{d.Committed.x:R},{o.Action},{o.Product},{o.Preference},{o.Utility},{o.Exclusion},{(ushort)o.Risk},{o.Position.x:R},{o.Position.y:R},{d.Available.y:R},{d.Committed.y:R},{o.Cost.x:R},{o.Cost.y:R},{o.Ordinal},{d.CandidateCount},{d.ExcludedCount},{d.Module},{o.Tier},{o.Module},{o.Work:R},{rank},{rank == 0}"));
            }
        }

        void FinishSupply()
        {
            foreach (var row in settlement.Seats.Values)
            {
                var index = row.End.SeatIndex;
                Assert.That(minedBySeat[index], Is.EqualTo(row.End.TotalMassMined));
                foreach (var m in row.Mines)
                {
                    yieldByMine.TryGetValue(m.SimId, out double expected);
                    Assert.That(m.Mass, Is.EqualTo(expected), $"席位 {index} 采矿机 {m.SimId} 累计产量不符。");
                    lastIncome.TryGetValue(m.SimId, out uint last);
                    files.Row("income", "seat,id,mx,my,order,accepted,complete,first,last,mass",
                        $"{index},{m.SimId},{m.Cell.x},{m.Cell.y},{m.OrderId},{m.AcceptedTick},{m.CompleteTick},{m.IncomeTick},{last},{m.Mass:R}");
                }
                AtlasDuelEvidence.WriteOrders(config, row, files.Row);
                foreach (var o in row.Orders)
                {
                    foreach (var p in o.Payments)
                        payments.WriteLine(Csv($"{p.Tick},{index},{o.Order.Id},{p.Mass:R},{p.Energy:R}"));
                    foreach (var a in o.Events)
                        files.Row("orderEvents", "tick,seat,order,event", $"{a.Tick},{index},{o.Order.Id},{a.Kind}");
                    if (o.DeliveryTick == 0) continue;
                    var v = deliveries[o.UnitSimId];
                    if (v.Order != o.Order.Id || v.Born != o.DeliveryTick || o.PaidTick < o.AcceptedTick || o.PaidTick > v.Born)
                        throw new InvalidDataException($"订单 {o.Order.Id} 的受理、付清和实际交付顺序错误。");
                }
            }
            var egress = files.Table("egress", "seat,id,order,producer,unit,delivered,x,y,cellSize,moved,leftCell,traveled,lostBeforeExit");
            foreach (var v in deliveries.Values)
            {
                var owner = roster[v.Id];
                egress.WriteLine(Csv($"{owner.Seat},{v.Id},{v.Order},{v.Producer},{owner.Type.UnitId},{v.Born},{v.Origin.x:R},{v.Origin.y:R},{size:R},{v.Moved},{v.LeftCell},{v.Traveled},{v.Lost}"));
            }
        }
    }
}

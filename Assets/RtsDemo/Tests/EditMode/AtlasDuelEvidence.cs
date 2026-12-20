using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using RtsDemo.AI;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;

namespace RtsDemo.Tests
{
    // 仅供赛后复查。记录实际目视的变化、决策时可见的内容和发射时的任务，三者可能发生在不同刻。
    internal sealed class AtlasDuelEvidence
    {
        readonly AtlasEncounterExport export;
        readonly Dictionary<uint, UnitIdentity> units = new();
        readonly Dictionary<byte, (uint Id, Entity Entity)> cores = new();
        readonly Dictionary<byte, IntelMask> signals = new();
        readonly Dictionary<byte, float> health = new();
        readonly Dictionary<byte, (float Generation, bool Stalled)> power = new();
        readonly Dictionary<uint, AtlasTacticalDecision> duty = new();
        readonly Dictionary<uint, (ProjectileEvidence Launch, AtlasTacticalDecision Duty)> shots = new();
        uint nextId, lostCore, lostTick;
        int hits;

        public AtlasDuelEvidence(AtlasEncounterExport export, MatchLaunchConfig config, int limit)
        {
            this.export = export;
            foreach (var seat in config.Seats.Where(s => s.Enabled))
                export.Row("config", "map,seed,opening,revision,scenario,seat,team,faction,tickRate,limit",
                    $"{config.MapPreset},{config.Seed},{config.AtlasOpening},{MatchLaunchConfig.AtlasDuelRevision},{config.ScenarioName},{seat.SeatIndex},{seat.TeamIndex},{seat.Faction},{MatchState.TickRate},{limit}");
        }

        public void Sample(EntityManager manager, Entity match)
        {
            var state = manager.GetComponentData<MatchState>(match);
            if (state.Tick == 0 || state.NextSimId != nextId) RecordUnits(manager, state);
            RecordCombat(manager, match, state.Tick);
            if (export.Enabled) WriteChanges(manager, match, state);
        }

        void RecordUnits(EntityManager manager, MatchState state)
        {
            nextId = state.NextSimId;
            using var query = manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(UnitPose));
            using var spawned = query.ToEntityArray(Allocator.Temp);
            foreach (var entity in spawned)
            {
                var id = manager.GetComponentData<SimId>(entity).Value;
                var unit = manager.GetComponentData<UnitIdentity>(entity);
                if (!units.TryAdd(id, unit)) continue;
                var seat = manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex;
                if (unit.IsCommandCore) cores.Add(seat, (id, entity));
                var p = manager.GetComponentData<UnitPose>(entity).Position;
                export.Row("units", "tick,seat,id,unit,x,y,core", $"{state.Tick},{seat},{id},{unit.UnitId},{p.x:R},{p.y:R},{unit.IsCommandCore}");
            }
        }

        void RecordCombat(EntityManager manager, Entity match, uint t)
        {
            foreach (var loss in manager.GetBuffer<BattlefieldLoss>(match, true))
                if (cores[loss.Seat].Id == loss.SimId)
                    (lostCore, lostTick) = (loss.SimId, t);
            foreach (var d in manager.GetBuffer<AtlasTacticalDecision>(match, true))
            {
                duty[d.Actor] = d;
                if (!export.Enabled) continue;
                var o = d.Choice.Observation;
                var c = d.Command;
                export.Row("orders", "tick,seat,id,task,reason,wave,x,y,gx,gy,written,observed,mask,history,unit,ix,iy,n,route,precise,dx,dy",
                    $"{t},{d.Seat},{d.Actor},{d.Task},{d.Reason},{d.Choice.Wave},{d.Position.x:R},{d.Position.y:R},{c.GoalCell.x},{c.GoalCell.y},{d.Written},{o.ObservedTick},{(byte)o.Mask},{o.History},{o.UnitId},{o.Position.x:R},{o.Position.y:R},{d.Choice.Ordinal},{d.Choice.Route},{c.HasDestination},{c.Destination.x:R},{c.Destination.y:R}");
            }
            foreach (var s in manager.GetBuffer<ProjectileEvidence>(match, true))
            {
                if (s.Kind == ProjectileEvent.Launch)
                {
                    duty.TryGetValue(s.Source, out var current);
                    shots.Add(s.Shot, (s, current));
                }
                if (s.Kind != ProjectileEvent.Hit || s.Damage <= 0 || !units[s.Target].IsCommandCore) continue;
                var (launch, order) = shots[s.Shot];
                Assert.That((launch.Seat, launch.Source), Is.EqualTo((s.Seat, s.Source)), $"shot={s.Shot}");
                hits++;
                export.Row("coreHits", "hitTick,launchTick,seat,shooter,unitId,shot,aim,core,amount,orderTick,task,reason,wave,destroyed",
                    $"{t},{launch.Tick},{s.Seat},{s.Source},{units[s.Source].UnitId},{s.Shot},{launch.Target},{s.Target},{s.Damage:R},{order.Tick},{order.Task},{order.Reason},{order.Choice.Wave},{s.Destroyed}");
            }
        }

        void WriteChanges(EntityManager manager, Entity match, MatchState state)
        {
            uint t = state.Tick;
            export.Combat(manager, match, t);
            foreach (var seat in manager.GetBuffer<SeatState>(match, true))
            {
                var index = seat.SeatIndex;
                var (id, entity) = cores[index];
                float hp = seat.LiveCores == 0 ? 0 : manager.GetComponentData<Health>(entity).Current;
                if (!health.TryGetValue(index, out float old) || hp != old || state.Finished)
                    export.Row("cores", "tick,seat,team,id,live,hp,eliminated",
                        $"{t},{index},{seat.TeamIndex},{id},{seat.LiveCores},{hp:R},{seat.EliminationTick}");
                health[index] = hp;
                int team = 1 - seat.TeamIndex;
                var echo = seat.LiveCores == 0 ? default : manager.GetComponentData<TeamIntel>(entity).ForTeam(team);
                if (!signals.TryGetValue(index, out var previous) || previous != echo.Mask)
                    export.Row("sight", "tick,team,core,mask,x,y", $"{t},{team},{id},{(byte)echo.Mask},{echo.Position.x:R},{echo.Position.y:R}");
                signals[index] = echo.Mask;
            }
            foreach (var a in manager.GetBuffer<AtlasTacticalObservation>(match, true))
                if (a.UnitId == 101 && !a.History && (a.Mask & IntelMask.Optical) != 0)
                    export.Row("contacts", "tick,seat,observed,mask,unit,ix,iy,hp",
                        $"{t},{a.Seat},{a.ObservedTick},{(byte)a.Mask},{a.UnitId},{a.Position.x:R},{a.Position.y:R},{a.Health:R}");
            foreach (var choice in manager.GetBuffer<AtlasTacticalOption>(match, true))
                if (choice.Observation.UnitId == 101)
                    export.Row("options", "tick,seat,id,n,task,reason,wave,eligible,observed,gx,gy",
                        $"{t},{choice.Seat},{choice.Actor},{choice.Ordinal},{choice.Task},{choice.Reason},{choice.Wave},{choice.Eligible},{choice.Observation.ObservedTick},{choice.Goal.x},{choice.Goal.y}");
            foreach (var e in manager.GetBuffer<SeatEconomy>(match, true))
            {
                var current = (e.EnergyGeneration, e.EnergyStalled);
                if (!power.TryGetValue(e.SeatIndex, out var old) || current != old || state.Finished)
                    export.Row("power", "tick,seat,generation,stored,stalled,total,stallTicks",
                        $"{t},{e.SeatIndex},{e.EnergyGeneration:R},{e.EnergyStored:R},{e.EnergyStalled},{e.TotalEnergyGenerated:R},{e.EnergyStallTicks}");
                power[e.SeatIndex] = current;
            }
        }

        public void Write(MatchLaunchConfig config, MatchState end, AtlasSeatTimeline seat, uint idle)
        {
            byte index = seat.End.SeatIndex;
            TestContext.WriteLine($"duelSeat,{config.Seed},{index},{seat.FirstIncomeTick},{seat.CombatDeliveries.Count},{seat.FirstDamage},{seat.FirstLoss},{idle},{seat.EliminationTick}");
            if (!export.Enabled) return;
            export.Row("summary", "map,seed,opening,revision,seat,team,faction,end,finished,winner,firstIncome,deliveries,firstDamage,firstLoss,idle,eliminated",
                $"{config.MapPreset},{config.Seed},{config.AtlasOpening},{MatchLaunchConfig.AtlasDuelRevision},{index},{seat.TeamIndex},{config.Seats[index].Faction},{end.Tick},{end.Finished},{end.WinningTeam},{seat.FirstIncomeTick},{seat.CombatDeliveries.Count},{seat.FirstDamage},{seat.FirstLoss},{idle},{seat.EliminationTick}");
            foreach (var m in seat.Mines)
                export.Row("income", "seat,id,mx,my,order,accepted,complete,first,last,mass",
                    $"{index},{m.SimId},{m.Cell.x},{m.Cell.y},{m.OrderId},{m.AcceptedTick},{m.CompleteTick},{m.IncomeTick},{m.Income.LastOrDefault().Tick},{m.Mass:R}");
            var combatDeliveries = seat.CombatDeliveries.ToHashSet();
            foreach (var o in seat.Orders)
            {
                double paidMass = o.Payments.Sum(p => (double)p.Mass);
                double paidEnergy = o.Payments.Sum(p => (double)p.Energy);
                bool relocated = seat.ExitRelocations.Contains(o.Order.Id);
                export.Row("work", "seat,order,producer,unit,kind,status,accepted,paid,delivered,id,mass,energy," +
                    "transferredMass,transferredEnergy,paidMass,paidEnergy,paymentCount,relocated,combatDelivery,upgraded",
                    $"{index},{o.Order.Id},{o.Order.ProducerId},{o.Order.UnitId},{o.Order.Kind},{o.Order.Status},{o.AcceptedTick},{o.PaidTick},{o.DeliveryTick},{o.UnitSimId},{o.Order.InvestedMass:R},{o.Order.InvestedEnergy:R},{o.TransferredMass:R},{o.TransferredEnergy:R},{paidMass:R},{paidEnergy:R},{o.Payments.Count},{relocated},{combatDeliveries.Contains(o)},{o.UpgradeTick}");
                var label = $"种子 {config.Seed}，席位 {index}，订单 {o.Order.Id}";
                Assert.That(o.TransferredMass + paidMass, Is.EqualTo(o.Order.InvestedMass).Within(.001), label + " 的物质出资不符。");
                Assert.That(o.TransferredEnergy + paidEnergy, Is.EqualTo(o.Order.InvestedEnergy).Within(.001), label + " 的能量出资不符。");
            }
        }

        public void CheckElimination(MatchState end, AtlasSettlementObserver live)
        {
            var loser = live.Seats.Values.Single(s => s.TeamIndex != end.WinningTeam);
            Assert.That(hits, Is.Positive);
            Assert.That((lostCore, lostTick, loser.EliminationTick),
                Is.EqualTo((cores[loser.End.SeatIndex].Id, end.Tick, end.Tick)));
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Presentation;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using static System.FormattableString;

namespace RtsDemo.Tests
{
    // 一个目录只存一局。分段刷新，异常时也保留已完成的记录。
    internal sealed class AlliedReplayFiles : IDisposable
    {
        readonly string root;
        readonly Func<string, Stream> open;
        readonly Dictionary<string, StreamWriter> tables = new();

        public AlliedReplayFiles(string root, Func<string, Stream> open = null)
        {
            this.root = root;
            this.open = open;
        }

        public void Row(string name, string header, FormattableString value) =>
            Table(name, header).WriteLine(Invariant(value));

        public StreamWriter Table(string name, string header)
        {
            if (tables.TryGetValue(name, out var existing)) return existing;
            var path = Path.Combine(root, name + ".csv");
            var stream = open?.Invoke(path) ?? File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            var writer = new StreamWriter(stream, new UTF8Encoding(false), 65536);
            tables.Add(name, writer);
            if (header != null) writer.WriteLine(header);
            return writer;
        }

        public void Flush()
        {
            foreach (var file in tables.Values) file.Flush();
        }

        public void Dispose()
        {
            foreach (var file in tables.Values) file.Dispose();
        }
    }

    // 所有原始战果仅用于离线复盘。采样发生在一刻结算完毕之后，记录只写入文件。
    internal sealed partial class AlliedReplay : IDisposable
    {
        internal const string ActionFields = "tick,seat,team,event,actor,unit,order,x,y,task,reason,wave,route,gx,gy";

        static FormattableString ActionValues(in AiDoctrineEvent e) =>
            $"{e.Tick},{e.SeatIndex},{e.TeamIndex},{e.EventKind},{e.ActorSimId},{e.UnitId},{e.OrderId},{e.Position.x:R},{e.Position.y:R},{e.Task},{e.Reason},{e.Wave},{e.Route},{e.TargetCell.x},{e.TargetCell.y}";

        internal static string ActionRow(AiDoctrineEvent e) => Invariant(ActionValues(e));

        readonly EntityManager manager;
        readonly Entity match;
        readonly MatchLaunchConfig config;
        readonly AlliedReplayFiles files;
        readonly bool reference;
        readonly AtlasSettlementObserver settlement = new();
        readonly AtlasReplayOrders currentOrders;
        readonly ReplayFormat format;
        readonly StreamWriter candidate, actions;
        readonly int limit;
        readonly float size;
        int emitted;
        readonly EntityQuery units;
        readonly Dictionary<uint, (Entity Entity, byte Seat, UnitIdentity Type)> roster = new();
        uint nextId;

        public AlliedReplay(EntityManager manager, Entity match, MatchLaunchConfig config, int limit, AlliedReplayFiles files,
            bool reference = false)
        {
            this.manager = manager;
            this.match = match;
            this.config = config;
            this.limit = limit;
            this.files = files;
            this.reference = reference;
            currentOrders = reference ? null : new AtlasReplayOrders();
            format = reference ? null : new ReplayFormat();
            using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
            size = maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value.CellSize;
            settlement.Attach(manager, match);
            AtlasEncounterExport.Attach(manager, match);
            candidate = files.Table("candidate", null);
            actions = files.Table("actions", ActionFields);
            candidate.WriteLine(Invariant($"config,{config.MapPreset},{config.Seed},{limit},{size:R},{config.AtlasOpening}"));
            foreach (var seat in config.Seats)
                if (seat.Enabled) candidate.WriteLine($"seat,{seat.SeatIndex},{seat.TeamIndex},{seat.Faction}");
            units = manager.CreateEntityQuery(typeof(SimId), typeof(UnitIdentity), typeof(UnitSeatTeam), typeof(UnitPose));
            OpenTactics();
            OpenSupply();
            OpenBattle();
        }

        public void Dispose()
        {
            activity.Dispose();
            units.Dispose();
        }

        void Births(MatchState state)
        {
            if (state.Tick != 0 && state.NextSimId == nextId) return;
            nextId = state.NextSimId;
            using var entities = units.ToEntityArray(Allocator.Temp);
            using var ids = units.ToComponentDataArray<SimId>(Allocator.Temp);
            for (int i = 0; i < ids.Length; i++)
            {
                uint id = ids[i].Value;
                if (roster.ContainsKey(id)) continue;
                var entity = entities[i];
                var type = manager.GetComponentData<UnitIdentity>(entity);
                byte seat = manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex;
                roster.Add(id, (entity, seat, type));
                Born(state.Tick, id);
            }
        }

        DynamicBuffer<T> Rows<T>() where T : unmanaged, IBufferElementData => manager.GetBuffer<T>(match, true);

        public void Sample(MatchState state)
        {
            if (state.Tick > 0) settlement.Observe(manager, match, currentOrders);
            Births(state);
            if (state.Tick > 0) Supply(state);
            Tactics(state.Tick);
            Battle(state);
            // 终局事件发生在战斗结算后。先按本刻原有任务归属核对发射，再核对解除。
            foreach (var e in Rows<AtlasSupportEvent>())
            {
                if (e.Reason != AtlasTacticalReason.MatchFinished) continue;
                if (!state.Finished || e.Phase is not (AtlasSupportPhase.Released or AtlasSupportPhase.Closed))
                    throw new InvalidDataException($"第 {state.Tick} 刻请求 {e.RequestId} 的终局事件与结算不符。");
                Support(state.Tick, e);
            }
            if (state.Finished && (open.Count != 0 || serving.Count != 0))
                throw new InvalidDataException($"第 {state.Tick} 刻正式判胜后仍有 {open.Count} 项请求、{serving.Count} 份承诺未解除。");
            var events = Rows<AiDoctrineEvent>();
            while (emitted < events.Length)
            {
                var e = events[emitted++];
                if (e.EventKind != AiEventKind.TacticalAssignment)
                    actions.WriteLine(Csv(ActionValues(e)));
            }
        }

        public void Finish(MatchState state)
        {
            candidate.WriteLine($"end,{state.Tick},{state.Finished},{state.WinningTeam}");
            FinishSupply();
            var summary = files.Table("summary", "map,seed,seat,team,limit,tick,finished,winner,firstIncome,combatDeliveries,firstDamage,firstLoss,eliminated,secondIncome,firstShot,firstAttack,firstSupport,longestUnexplained,mined,spentMass,spentEnergy,mass,energy,orders,firstHit");
            foreach (var seat in config.GetAiControlledSeatIndices())
            {
                var row = settlement.Seats[seat];
                var a = activityBySeat[seat];
                summary.WriteLine(Invariant($"{config.MapPreset},{config.Seed},{seat},{row.TeamIndex},{limit},{state.Tick},{state.Finished},{state.WinningTeam},{row.FirstIncomeTick},{row.CombatDeliveries.Count},{row.FirstDamage},{row.FirstLoss},{row.EliminationTick},{row.SecondIncomeTick},{a.FirstShot},{a.FirstAttack},{a.FirstSupport},{activity.LongestUnexplained(seat)},{row.End.TotalMassGenerated:R},{massPaid[seat]:R},{energyPaid[seat]:R},{row.End.MassStored:R},{row.End.EnergyStored:R},{row.Orders.Count},{row.FirstHit}"));
            }
        }
    }
}

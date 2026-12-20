using System;
using System.Collections.Generic;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Presentation
{
    // 仅供实机赛后复核。逐刻读取普通对局已有的账目，既不增挂诊断组件，也不向队伍界面提供这些数据。
    [Serializable]
    public sealed class DuelMatchRecord
    {
        public const uint Limit = 120 * 60 * MatchState.TickRate;

        [Serializable]
        public struct CoreSample
        {
            public uint Tick;
            public float Health;
        }

        [Serializable]
        public sealed class Seat
        {
            internal Entity Core;
            public int Index, Team, Unit, LiveCores, Built, Killed, Lost;
            public string Faction;
            public uint Id, FirstIncome, FirstDamage, FirstLoss, Eliminated;
            public float X, Z, InitialMass, InitialEnergy;
            public double Mined, Damage;
            public List<CoreSample> Health = new();
        }

        readonly EntityManager manager;
        readonly Entity match;
        public string Match, Scenario, Map, Opening;
        public string Revision = MatchLaunchConfig.AtlasDuelRevision;
        public uint Seed, Coordinates = 17, Tick, Shots;
        public int TickRate = MatchState.TickRate;
        public Seat[] Seats = new Seat[2];
        public bool Finished;
        public int Winner = -1;

        public DuelMatchRecord(EntityManager manager, Entity match, MatchLaunchConfig config)
        {
            this.manager = manager;
            this.match = match;
            Match = $"{match.Index}:{match.Version}";
            Seed = manager.GetComponentData<StrategicAiSeed>(match).Value;
            var opening = manager.GetComponentData<AtlasOpeningPolicy>(match).Version;
            Opening = opening.ToString();
            Scenario = config.ScenarioName;
            Map = config.MapPreset.ToString();
            var start = manager.GetComponentData<MatchState>(match);
            var controlled = manager.GetBuffer<AiControlledSeat>(match, true);
            if (config.Seed != Seed || config.AtlasOpening != opening || config.Scenario != null ||
                config.MapPreset != MapPreset.CanisFjord || config.SeatsPerTeam != 1 ||
                start.Tick != 0 || start.Finished || start.WinningTeam != -1 || start.NextSimId != 2 ||
                controlled.Length != 2 || controlled[0].SeatIndex != 0 || controlled[1].SeatIndex != 4 ||
                manager.GetBuffer<AiDoctrineEvent>(match, true).Length != 0)
                throw new InvalidOperationException("未从天狼星峡湾普通单挑的第 0 刻开始记录。");

            using var maps = manager.CreateEntityQuery(ComponentType.ReadOnly<MapBlueprintSingleton>());
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<SimId>());
            using var units = query.ToEntityArray(Allocator.Temp);
            if (units.Length != 2 || map.Size.x != 84 || map.Size.y != 60 || map.CellSize != 4)
                throw new InvalidOperationException("开局实体或地图尺寸有误。");
            foreach (var entity in units)
            {
                var owner = manager.GetComponentData<UnitSeatTeam>(entity);
                var identity = manager.GetComponentData<UnitIdentity>(entity);
                var position = manager.GetComponentData<UnitPose>(entity).Position;
                if (!identity.IsCommandCore || owner.SeatIndex != owner.TeamIndex * 4)
                    throw new InvalidOperationException("开局席位或指挥核心有误。");
                Seats[owner.TeamIndex] = new Seat
                {
                    Index = owner.SeatIndex, Team = owner.TeamIndex, Faction = identity.Faction.ToString(),
                    Core = entity, Id = manager.GetComponentData<SimId>(entity).Value, Unit = identity.UnitId,
                    X = position.x, Z = position.y
                };
            }
            // 与普通开矿验收使用相同的顺序，直接从本局实体和实际地图读取出生格、矿位。
            void Add(int2 cell) => Coordinates = unchecked(Coordinates * 31 + (uint)(cell.x * 256 + cell.y));
            foreach (var seat in Seats) Add((int2)math.floor(new float2(seat.X, seat.Z) / map.CellSize));
            for (int i = 0; i < map.MassDeposits.Length; i++) Add(map.MassDeposits[i]);
            Sample(start);
        }

        public void Observe()
        {
            var state = manager.GetComponentData<MatchState>(match);
            if (state.Tick == Tick || Tick == Limit) return; // 暂停、切换视角、终局后可能重复观察同一刻。
            if (state.Tick != Tick + 1 || Finished)
                throw new InvalidOperationException($"实机记录从第 {Tick} 刻跳到第 {state.Tick} 刻。");
            Sample(state);
        }

        void Sample(MatchState state)
        {
            Tick = state.Tick;
            Shots = state.NextShotId;
            Finished = state.Finished;
            Winner = state.WinningTeam;
            var states = manager.GetBuffer<SeatState>(match, true);
            var economies = manager.GetBuffer<SeatEconomy>(match, true);
            var ledgers = manager.GetBuffer<SeatLedger>(match, true);
            for (int i = 0; i < Seats.Length; i++)
            {
                var seat = Seats[i];
                var status = states[i];
                var economy = economies[i];
                var ledger = ledgers[i];
                if (status.SeatIndex != seat.Index || status.TeamIndex != seat.Team ||
                    economy.SeatIndex != seat.Index || ledger.SeatIndex != seat.Index)
                    throw new InvalidOperationException("席位与战报不一致。");
                if (Tick == 0)
                {
                    seat.InitialMass = economy.MassStored;
                    seat.InitialEnergy = economy.EnergyStored;
                }
                seat.Mined = economy.TotalMassGenerated;
                seat.Built = ledger.Land.Built + ledger.SeaSurface.Built + ledger.Submerged.Built + ledger.Air.Built;
                seat.Killed = ledger.Killed;
                seat.Lost = ledger.Lost;
                seat.Damage = ledger.TotalDamageDealt;
                seat.LiveCores = status.LiveCores;
                seat.Eliminated = status.EliminationTick;
                if (seat.FirstIncome == 0 && seat.Mined > 0) seat.FirstIncome = Tick;
                if (seat.FirstDamage == 0 && seat.Damage > 0) seat.FirstDamage = Tick;
                if (seat.FirstLoss == 0 && seat.Lost > 0) seat.FirstLoss = Tick;
                float hp = manager.HasComponent<Health>(seat.Core) ? manager.GetComponentData<Health>(seat.Core).Current : 0;
                if (Tick == 0 || Finished || hp != seat.Health[^1].Health)
                    seat.Health.Add(new CoreSample { Tick = Tick, Health = hp });
            }
        }
    }
}

using System;
using System.Collections.Generic;
using RtsDemo.AI;
using RtsDemo.Core;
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
    public sealed partial class DuelMatchRecord
    {
        public const uint Limit = 90 * 60 * MatchState.TickRate;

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
            internal uint FocusId;
            public int Index, Team, Unit, LiveCores, Built, Killed, Lost;
            public string Faction;
            public uint Id, FirstIncome, OpeningHit, FirstDamage, FirstLoss, Eliminated, WreckTick;
            public float X, Z, InitialMass, InitialEnergy;
            public double Mined, Damage, CoreMass, CoreEnergy, Fabricated, Reclaimed, MassOverflow, EnergyOverflow;
            public float EngineerX, EngineerZ;
            public List<CoreSample> Health = new();
            public uint MassStallTicks, EnergyStallTicks;
            public int ExperimentalBuilt;
            public List<FactoryWork> FactoryOrders = new();
            public List<CoreAttack> CoreAttacks = new();
            public List<Assistance> AssistanceEvents = new();
        }

        readonly EntityManager manager;
        readonly Entity match;
        readonly Dictionary<Entity, float> openingHealth = new();
        readonly Dictionary<uint, (int team, float2 position)> liveCores = new();
        readonly double[] coreHealth = new double[MatchLaunchConfig.SeatCount];
        readonly int[] coreCount = new int[MatchLaunchConfig.SeatCount];
        public string Match, Scenario, Map, Opening;
        public string Revision;
        public int SeatsPerTeam, SupportVersion;
        public uint Seed, Coordinates = 17, Tick, Shots;
        public int TickRate = MatchState.TickRate;
        public Seat[] Seats;
        public bool Finished;
        public int Winner = -1;
        public string RulesetVersion, MapVersion, BaselineTeacherVersion;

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
            SeatsPerTeam = config.SeatsPerTeam;
            Seats = new Seat[2 * SeatsPerTeam];
            SupportVersion = SeatsPerTeam == 1 ? 0 : MatchLaunchConfig.AtlasBaselineVersion;
            Revision = SeatsPerTeam == 1 ? MatchLaunchConfig.AtlasDuelRevision :
                $"{MatchLaunchConfig.AtlasDuelRevision}-allies-v{SupportVersion}";
            var start = manager.GetComponentData<MatchState>(match);
            var controlled = manager.GetBuffer<AiControlledSeat>(match, true);
            if (!config.Validate(out _) || config.Seed != Seed || config.AtlasOpening != opening ||
                !opening.IsSupported() || config.Scenario != null ||
                !config.Elevations.Equals(MapElevations.Default) ||
                !MapPresetSpec.TryGetCompetitiveDefinition(config.MapPreset, out var original) ||
                original.SeatsPerTeam != SeatsPerTeam ||
                start.Tick != 0 || start.Seed != Seed || start.Finished || start.WinningTeam != -1 ||
                start.NextSimId != 2 * Seats.Length ||
                start.NextShotId != 0 || controlled.Length != Seats.Length ||
                manager.HasComponent<LargeMatchMacroConfig>(match) ||
                manager.GetBuffer<AiDoctrineEvent>(match, true).Length != 0)
                throw new InvalidOperationException("未从对应原图的 Atlas 普通开局第 0 刻开始记录。");
#if UNITY_EDITOR
            if (config.TestMapOverride != null) throw new InvalidOperationException("不能使用替换地图。");
#endif
            for (int i = 0; i < MatchLaunchConfig.SeatCount; i++)
            {
                var spec = config.Seats[i];
                if (spec.Enabled != (i % 4 < SeatsPerTeam) || spec.Enabled &&
                    (spec.TeamIndex != i / 4 || spec.Faction != Faction.Atlas))
                    throw new InvalidOperationException($"S{i + 1} 的队伍、阵营或参战设置有误。");
            }

            using var maps = manager.CreateEntityQuery(ComponentType.ReadOnly<MapBlueprintSingleton>());
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            CheckMap(ref map, original.BuildBlueprint());
            var release = MapPresetSpec.ReleaseFor(config.MapPreset, map.HeightField.IsCreated);
            RulesetVersion = release.RulesetVersion;
            MapVersion = release.MapVersion;
            BaselineTeacherVersion = release.BaselineTeacherVersion;
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<SimId>());
            using var units = query.ToEntityArray(Allocator.Temp);
            if (units.Length != 2 * Seats.Length) throw new InvalidOperationException("开局实体数与参战席位不符。");
            var engineers = new float2?[Seats.Length];
            foreach (var entity in units)
            {
                var owner = manager.GetComponentData<UnitSeatTeam>(entity);
                var identity = manager.GetComponentData<UnitIdentity>(entity);
                var position = manager.GetComponentData<UnitPose>(entity).Position;
                uint id = manager.GetComponentData<SimId>(entity).Value;
                int slot = owner.SeatIndex % 4;
                int index = owner.TeamIndex * SeatsPerTeam + slot;
                if (identity.Faction != Faction.Atlas || identity.Tier != TechTier.T1 ||
                    owner.TeamIndex > 1 || owner.SeatIndex / 4 != owner.TeamIndex || slot >= SeatsPerTeam ||
                    controlled[index].SeatIndex != owner.SeatIndex)
                    throw new InvalidOperationException("开局席位、阵营或阶梯有误。");
                if (identity.UnitId == 106 && identity.IsAmphibious && !identity.IsCommandCore && !identity.IsStructure &&
                    id == 2 * index + 2 && !engineers[index].HasValue &&
                    manager.GetComponentData<Health>(entity).Current == 140)
                {
                    engineers[index] = position;
                    continue;
                }
                float2 anchor = ((float2)original.SeatAnchors[slot].ForTeam(owner.TeamIndex) + .5f) * map.CellSize;
                if (!identity.IsCommandCore || identity.UnitId != 175 || !identity.IsStructure ||
                    Seats[index] != null || id != 2 * index + 1 || math.distancesq(position, anchor) > .000001f)
                    throw new InvalidOperationException("开局席位或指挥核心有误。");
                Seats[index] = new Seat
                {
                    Index = owner.SeatIndex, Team = owner.TeamIndex, Faction = identity.Faction.ToString(),
                    Id = id, Unit = identity.UnitId,
                    X = position.x, Z = position.y
                };
            }
            // 账本先列甲队再列乙队。坐标指纹按同一出生位的甲乙双方交替，再加入全部矿点。
            void Add(int2 cell) => Coordinates = unchecked(Coordinates * 31 + (uint)(cell.x * 256 + cell.y));
            for (int slot = 0; slot < SeatsPerTeam; slot++)
            for (int team = 0; team < 2; team++)
            {
                int index = team * SeatsPerTeam + slot;
                var seat = Seats[index];
                if (seat == null || engineers[index] is not { } worker)
                    throw new InvalidOperationException("开局缺少普通核心基地或两栖工程兵。");
                seat.EngineerX = worker.x;
                seat.EngineerZ = worker.y;
                Add((int2)math.floor(new float2(seat.X, seat.Z) / map.CellSize));
            }
            for (int i = 0; i < map.MassDeposits.Length; i++) Add(map.MassDeposits[i]);
            Sample(start);
        }

        static void CheckMap(ref MapBlueprintBlob map, MapBlueprint original)
        {
            if (math.any(map.Size != original.Size) || map.CellSize != original.CellSize ||
                map.HeightField.IsCreated != original.BakeHeightField ||
                map.Symmetry != original.Symmetry || !map.Elevations.Equals(original.Elevations) ||
                map.Cells.Length != original.Cells.Length || map.MassDeposits.Length != original.MassDeposits.Length)
                throw new InvalidOperationException("开局地图与原图不符。");
            for (int i = 0; i < map.Cells.Length; i++)
                if (map.Cells[i].Tier != original.Cells[i].Tier || map.Cells[i].Ramp != original.Cells[i].Ramp)
                    throw new InvalidOperationException($"原图第 {i} 格的高度或坡道不符。");
            for (int i = 0; i < map.MassDeposits.Length; i++)
                if (math.any(map.MassDeposits[i] != original.MassDeposits[i]))
                    throw new InvalidOperationException($"原图第 {i + 1} 处矿的位置不符。");
        }

        public void CheckOpening(DuelMatchRecord first)
        {
            if (Tick != 0 || Seed != first.Seed || Map != first.Map || Coordinates != first.Coordinates ||
                SeatsPerTeam != first.SeatsPerTeam || Seats.Length != first.Seats.Length || Scenario != first.Scenario ||
                Opening != first.Opening || Revision != first.Revision || SupportVersion != first.SupportVersion ||
                TickRate != first.TickRate || RulesetVersion != first.RulesetVersion ||
                MapVersion != first.MapVersion || BaselineTeacherVersion != first.BaselineTeacherVersion)
                throw new InvalidOperationException("重开改变了地图、规则或开局配置。");
            for (int i = 0; i < Seats.Length; i++)
            {
                var a = first.Seats[i];
                var b = Seats[i];
                if (a.Index != b.Index || a.Team != b.Team || a.Faction != b.Faction || a.Id != b.Id ||
                    a.Unit != b.Unit || a.X != b.X || a.Z != b.Z || a.InitialMass != b.InitialMass ||
                    a.InitialEnergy != b.InitialEnergy || a.Health[0].Health != b.Health[0].Health ||
                    a.EngineerX != b.EngineerX || a.EngineerZ != b.EngineerZ)
                    throw new InvalidOperationException($"重开改变了 S{a.Index + 1} 的开局。");
            }
        }

        public void Observe()
        {
            var state = manager.GetComponentData<MatchState>(match);
            if (state.Tick == Tick || Tick == Limit) return; // 暂停、切换视角、终局后可能重复观察同一刻。
            if (state.Tick != Tick + 1 || Finished)
                throw new InvalidOperationException($"实机记录从第 {Tick} 刻跳到第 {state.Tick} 刻。");
            Sample(state);
        }

        // 与普通观战的首次受损口径一致。首分钟内直接被摧毁的单位另看 FirstLoss。
        void ObserveOpeningHits()
        {
            if (Tick > 60 * MatchState.TickRate) return;
            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<Health>(), ComponentType.ReadOnly<UnitSeatTeam>());
            using var units = query.ToEntityArray(Allocator.Temp);
            using var hp = query.ToComponentDataArray<Health>(Allocator.Temp);
            using var owners = query.ToComponentDataArray<UnitSeatTeam>(Allocator.Temp);
            for (int i = 0; i < units.Length; i++)
            {
                var owner = owners[i];
                var seat = Seats[owner.TeamIndex * SeatsPerTeam + owner.SeatIndex % 4];
                if (seat.OpeningHit != 0) continue;
                if (openingHealth.TryGetValue(units[i], out float before) && before > hp[i].Current)
                    seat.OpeningHit = Tick;
                openingHealth[units[i]] = hp[i].Current;
            }
            if (Tick == 60 * MatchState.TickRate) openingHealth.Clear();
        }

        // 只在内部复核时汇总真正建成的核心。开局基地可以先于其余核心被摧毁。
        void ReadCores()
        {
            liveCores.Clear();
            Array.Clear(coreHealth, 0, coreHealth.Length);
            Array.Clear(coreCount, 0, coreCount.Length);
            foreach (var seat in Seats)
            {
                seat.Core = Entity.Null;
                seat.FocusId = uint.MaxValue;
            }
            using var query = manager.CreateEntityQuery(typeof(AtlasBuilding), typeof(UnitIdentity), typeof(Health));
            using var buildings = query.ToEntityArray(Allocator.Temp);
            foreach (var entity in buildings)
            {
                if (!manager.GetComponentData<UnitIdentity>(entity).IsCommandCore ||
                    manager.GetComponentData<AtlasBuilding>(entity).IsSite) continue;
                var owner = manager.GetComponentData<UnitSeatTeam>(entity);
                float hp = manager.GetComponentData<Health>(entity).Current;
                if (!(hp > 0)) continue;
                coreHealth[owner.SeatIndex] += hp;
                coreCount[owner.SeatIndex]++;
                uint id = manager.GetComponentData<SimId>(entity).Value;
                liveCores.Add(id, (owner.TeamIndex, manager.GetComponentData<UnitPose>(entity).Position));
                var seat = Owner(owner.SeatIndex);
                if (id >= seat.FocusId) continue;
                seat.FocusId = id;
                seat.Core = entity;
            }
        }

        bool HasWreck(uint lastCoreId)
        {
            if (lastCoreId == 0) return false;
            using var query = manager.CreateEntityQuery(typeof(Wreckage), typeof(SimId));
            using var wrecks = query.ToComponentDataArray<SimId>(Allocator.Temp);
            foreach (var id in wrecks)
                if (id.Value == lastCoreId) return true;
            return false;
        }

        void Sample(MatchState state)
        {
            Tick = state.Tick;
            ReadCores();
            if (SeatsPerTeam > 1) ObserveOpeningHits();
            Shots = state.NextShotId;
            Finished = state.Finished;
            Winner = state.WinningTeam;
            var states = manager.GetBuffer<SeatState>(match, true);
            var economies = manager.GetBuffer<SeatEconomy>(match, true);
            var ledgers = manager.GetBuffer<SeatLedger>(match, true);
            if (states.Length != Seats.Length || economies.Length != Seats.Length || ledgers.Length != Seats.Length)
                throw new InvalidOperationException("席位状态、收支或战报数量不符。");
            int alive = 0, defeated = 0;
            for (int i = 0; i < Seats.Length; i++)
            {
                var seat = Seats[i];
                var status = states[i];
                var economy = economies[i];
                var ledger = ledgers[i];
                if (status.SeatIndex != seat.Index || status.TeamIndex != seat.Team || status.Faction != Faction.Atlas ||
                    economy.SeatIndex != seat.Index || ledger.SeatIndex != seat.Index)
                    throw new InvalidOperationException("席位与战报不一致。");
                if (Tick == 0)
                {
                    seat.InitialMass = economy.MassStored;
                    seat.InitialEnergy = economy.EnergyStored;
                }
                seat.Mined = economy.TotalMassMined;
                seat.CoreMass = economy.TotalCoreMass;
                seat.CoreEnergy = economy.TotalCoreEnergy;
                seat.Fabricated = economy.TotalMassFabricated;
                seat.Reclaimed = economy.TotalMassReclaimed;
                seat.MassOverflow = economy.TotalMassOverflowLoss;
                seat.EnergyOverflow = economy.TotalEnergyOverflowLoss;
                seat.MassStallTicks = economy.MassStallTicks;
                seat.EnergyStallTicks = economy.EnergyStallTicks;
                seat.ExperimentalBuilt = ledger.Experimental.Built;
                seat.Built = ledger.UnitsBuilt;
                seat.Killed = ledger.Killed;
                seat.Lost = ledger.Lost;
                seat.Damage = ledger.TotalDamageDealt;
                seat.LiveCores = status.LiveCores;
                seat.Eliminated = status.EliminationTick;
                if (seat.FirstIncome == 0 && seat.Mined > 0) seat.FirstIncome = Tick;
                if (seat.FirstDamage == 0 && seat.Damage > 0) seat.FirstDamage = Tick;
                if (seat.FirstLoss == 0 && seat.Lost > 0) seat.FirstLoss = Tick;
                float hp = (float)coreHealth[seat.Index];
                if (coreCount[seat.Index] != seat.LiveCores)
                    throw new InvalidOperationException("已建成核心数量与席位存亡记录不符。");
                if (Tick == 0 && (seat.InitialMass != 210 || seat.InitialEnergy != 720 || hp != 4400 ||
                    economy.MassStorageCap != 210 || economy.EnergyStorageCap != 720 ||
                    seat.Mined != 0 || seat.Built != 0 || seat.Killed != 0 || seat.Lost != 0 || seat.Damage != 0))
                    throw new InvalidOperationException("开局资源、核心生命或战报初值错误。");
                if (seat.Eliminated == 0)
                {
                    if (seat.WreckTick != 0 || seat.LiveCores <= 0 || !(hp > 0))
                        throw new InvalidOperationException("存活席位的核心状态错误。");
                    alive |= 1 << seat.Team;
                }
                else
                {
                    // 残骸可以被回收，必须在出局当刻核对，不能只在整队战败时查找。
                    if (seat.Eliminated == Tick && HasWreck(status.LastCoreId))
                    {
                        seat.WreckTick = Tick;
                        defeated |= 1 << seat.Team;
                    }
                    if (seat.Eliminated != seat.WreckTick || seat.LiveCores != 0 || hp != 0)
                        throw new InvalidOperationException("席位出局与核心被毁的时刻不符。");
                }
                if (Tick == 0 || Finished || hp != seat.Health[^1].Health)
                    seat.Health.Add(new CoreSample { Tick = Tick, Health = hp });
            }
            if (Finished ? Winner is < 0 or > 1 || alive != 1 << Winner || (defeated & (1 << (1 - Winner))) == 0
                         : Winner != -1 || alive != 3)
                throw new InvalidOperationException("两队核心存活情况与正式胜负不符。");
            if (Tick > 0) ObserveAssaults();
        }
    }
}

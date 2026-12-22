using System.Collections.Generic;
using RtsDemo.AI;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Presentation
{
    // 所有采样历史只保存在本局的托管对象中。查询随本局 World 一起释放。
    internal sealed class BatchMacroObserver
    {
        sealed class Seat
        {
            public BatchSeatMacroFingerprint Data = new() { FirstDamageQuadrant = -1 };
            public readonly HashSet<uint> Completed = new(), Mines = new(), Products = new();
            public readonly HashSet<uint> Artillery = new(), ArtilleryDeployed = new(), Fired = new(), SeenEngineers = new();
            public readonly HashSet<uint> AssistedOrders = new(), FactoryUpgradeAssisted = new();
            public readonly Dictionary<uint, int> EngineerAssignments = new();
            public readonly Dictionary<uint, UniversalFactoryState> Factories = new();
            public readonly Dictionary<uint, uint> LastModuleChangeTick = new();
            public int LiveFactories, LiveEngineers;
            public uint SearchSequence = uint.MaxValue;
        }

        readonly Seat[] seats = new Seat[8];
        readonly EntityQuery units;
        readonly BlobAssetReference<UnitCatalogBlob> catalog;
        readonly float2 center;
        readonly float cellSize;
        readonly Dictionary<uint, AiDoctrineEvent> scouts = new();
        readonly HashSet<uint> activeFactoryUpgrades = new();
        int eventIndex, searchesRemaining;

        public BatchMacroObserver(EntityManager manager, MatchSetup setup, int2 size, float cellSize,
            BlobAssetReference<UnitCatalogBlob> catalog)
        {
            this.catalog = catalog;
            this.cellSize = cellSize;
            center = (float2)size * (.5f * cellSize);
            foreach (var seat in setup.Seats) seats[seat.SeatIndex] = new Seat();
            searchesRemaining = setup.Seats.Length;
            units = manager.CreateEntityQuery(ComponentType.ReadOnly<SimId>(), ComponentType.ReadOnly<UnitIdentity>(),
                ComponentType.ReadOnly<UnitSeatTeam>(), ComponentType.ReadOnly<UnitPose>(), ComponentType.Exclude<Wreckage>());
        }

        public void Sample(EntityManager manager, Entity match, uint tick, bool final)
        {
            bool full = final || tick == 1 || tick % 15 == 0;
            var ledgers = manager.GetBuffer<SeatLedger>(match, true);
            foreach (var ledger in ledgers)
            {
                ref var data = ref seats[ledger.SeatIndex].Data;
                if (ledger.TotalDamageDealt > 0 && data.FirstDamageTick == 0)
                {
                    data.FirstDamageTick = tick;
                    data.FirstDamageQuadrant = DamageQuadrant(manager, ledger.SeatIndex);
                }
                if (ledger.Experimental.Built > 0 && data.FirstColossusTick == 0) data.FirstColossusTick = tick;
                if (tick == 5400 || final && tick < 5400) data.UnitsLostAt180s = ledger.Lost;
                if (tick == 10800 || final && tick < 10800) data.UnitsLostAt360s = ledger.Lost;
            }
            if (full)
                foreach (var eco in manager.GetBuffer<SeatEconomy>(match, true))
                {
                    ref var data = ref seats[eco.SeatIndex].Data;
                    if (eco.TotalMassReclaimed > 0 && data.FirstReclaimTick == 0) data.FirstReclaimTick = tick;
                    if (tick == 5400 || final && tick < 5400) data.MassAcquiredAt180s = eco.TotalMassAcquired;
                    if (tick == 10800 || final && tick < 10800) data.MassAcquiredAt360s = eco.TotalMassAcquired;
                }

            if (!full && tick % 5 != 0) return;
            if (full)
            {
                activeFactoryUpgrades.Clear();
                for (int i = 0; i < seats.Length; i++)
                {
                    if (seats[i] == null) continue;
                    seats[i].LiveFactories = 0;
                    seats[i].LiveEngineers = 0;
                    seats[i].EngineerAssignments.Clear();
                }
                // EconomySystem.IndexSeatOrders 已按 Id 排序，直接读取，不能在原缓冲区排序。
                foreach (var order in manager.GetBuffer<WorkOrder>(match, true))
                    ObserveOrder(order, tick);
                if (searchesRemaining > 0 && manager.HasBuffer<AiDoctrineEvent>(match))
                    ReadObjectives(manager.GetBuffer<AiDoctrineEvent>(match, true));
            }

            using var entities = units.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                var identity = manager.GetComponentData<UnitIdentity>(entity);
                bool artillery = identity.UnitId is 123 or 115 or 126;
                if (!full && !artillery) continue;
                var seat = seats[manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex];
                uint id = manager.GetComponentData<SimId>(entity).Value;
                if (artillery)
                {
                    seat.Artillery.Add(id);
                    if (manager.HasComponent<WeaponState>(entity))
                    {
                        var weapon = manager.GetComponentData<WeaponState>(entity);
                        int settleTicks = catalog.Value.GetByIndex(identity.CatalogIndex).Weapon.SettleTicks;
                        if (settleTicks > 0 && weapon.StillTicks >= settleTicks) seat.ArtilleryDeployed.Add(id);
                        if (weapon.ShotCount > 0 || weapon.LastFireTick > 0)
                        {
                            seat.Fired.Add(id);
                            seat.ArtilleryDeployed.Add(id);
                        }
                    }
                }
                if (!full) continue;
                if (!identity.IsStructure && AtlasBuilding.IsEngineer(identity.UnitId))
                {
                    seat.SeenEngineers.Add(id);
                    seat.LiveEngineers++;
                    if (manager.HasComponent<WorkAssignment>(entity))
                    {
                        var work = manager.GetComponentData<WorkAssignment>(entity);
                        if (work.OrderId != 0 && work.WreckId == 0)
                        {
                            seat.EngineerAssignments.TryGetValue(work.OrderId, out int count);
                            seat.EngineerAssignments[work.OrderId] = count + 1;
                        }
                    }
                }
                if (!identity.IsStructure && scouts.TryGetValue(id, out var assignment) &&
                    assignment.Sequence < seat.SearchSequence && manager.HasComponent<LandOrder>(entity))
                {
                    var order = manager.GetComponentData<LandOrder>(entity);
                    if (order.HasGoal && order.GoalCell.Equals(assignment.TargetCell))
                    {
                        if (seat.SearchSequence == uint.MaxValue) searchesRemaining--;
                        seat.SearchSequence = assignment.Sequence;
                        seat.Data.FirstSearchGoalHash = HashCell(0, order.GoalCell);
                    }
                }
                if (!manager.HasComponent<AtlasBuilding>(entity)) continue;
                var building = manager.GetComponentData<AtlasBuilding>(entity);
                if (building.CoreForm != AtlasCoreForm.Ordinary && seat.Data.FirstSpecializeTick == 0)
                {
                    seat.Data.FirstSpecializeTick = tick;
                    seat.Data.CoreSpecForm = (byte)building.CoreForm;
                }
                if (building.IsDeployed && manager.HasComponent<UniversalFactoryState>(entity))
                {
                    seat.LiveFactories++;
                    ObserveFactory(seat, id, manager.GetComponentData<UniversalFactoryState>(entity), tick);
                }
            }
            if (full)
            {
                for (int i = 0; i < seats.Length; i++)
                {
                    var seat = seats[i];
                    if (seat == null) continue;
                    seat.Data.MaxFactories = math.max(seat.Data.MaxFactories, seat.LiveFactories);
                    foreach (var pair in seat.EngineerAssignments)
                    {
                        if (pair.Value >= 2) seat.AssistedOrders.Add(pair.Key);
                        if (pair.Value >= 1 && activeFactoryUpgrades.Contains(pair.Key))
                        {
                            seat.AssistedOrders.Add(pair.Key);
                            seat.FactoryUpgradeAssisted.Add(pair.Key);
                        }
                    }
                }
            }
        }

        void ReadObjectives(DynamicBuffer<AiDoctrineEvent> events)
        {
            // LandOrder 只保存目的地，侦察意图来自同一单位最近一次目标指派。
            for (; eventIndex < events.Length; eventIndex++)
            {
                var entry = events[eventIndex];
                if (entry.EventKind != AiEventKind.ObjectiveAssigned) continue;
                if (entry.Objective == AiObjectiveKind.Scout) scouts[entry.ActorSimId] = entry;
                else scouts.Remove(entry.ActorSimId);
            }
        }

        static uint Append(uint hash, uint value) =>
            unchecked(((hash == 0 ? 2166136261u : hash) ^ value) * 16777619u);

        static uint HashCell(uint hash, int2 cell) => Append(Append(hash, (uint)cell.x), (uint)cell.y);

        void ObserveOrder(WorkOrder order, uint tick)
        {
            var seat = seats[order.SeatIndex];
            ref var data = ref seat.Data;
            bool liveOrInvested = order.Status != WorkStatus.Canceled || order.HasInvestment;
            if (order.UnitId == 122 && data.FirstColossusTick == 0) data.FirstColossusTick = tick;
            if (order.Kind == WorkKind.FactoryUpgrade && liveOrInvested)
            {
                if (order.UpgradeTier == TechTier.T2 && data.FirstTier2StartTick == 0) data.FirstTier2StartTick = tick;
                else if (order.UpgradeTier == TechTier.T3 && data.FirstTier3StartTick == 0) data.FirstTier3StartTick = tick;
                if (order.Status == WorkStatus.Active) activeFactoryUpgrades.Add(order.Id);
            }
            if (order.Kind == WorkKind.Construction && order.UnitId is 160 or 161 && liveOrInvested &&
                data.FirstLongRangeArtilleryTick == 0)
                data.FirstLongRangeArtilleryTick = tick;
            if (order.Kind == WorkKind.Construction && order.UnitId == 107 && liveOrInvested &&
                seat.Mines.Count < 3 && seat.Mines.Add(order.Id))
            {
                if (seat.Mines.Count == 1) data.FirstMineTick = tick;
                else if (seat.Mines.Count == 2) data.SecondMineTick = tick;
                else data.ThirdMineTick = tick;
                data.FirstThreeMinesHash = HashCell(data.FirstThreeMinesHash, (int2)math.floor(order.Position / cellSize));
            }
            if (order.Kind == WorkKind.Production && !AtlasBuilding.IsEngineer(order.UnitId) &&
                seat.Products.Count < 4 && seat.Products.Add(order.Id))
                data.FirstFourOrdersHash = Append(data.FirstFourOrdersHash, order.UnitId);

            if (order.Status != WorkStatus.Complete || !seat.Completed.Add(order.Id)) return;
            if (order.Kind == WorkKind.Construction)
            {
                if (order.UnitId == 108)
                {
                    if (data.FirstFactoryTick == 0) data.FirstFactoryTick = tick;
                    else if (data.SecondFactoryTick == 0) data.SecondFactoryTick = tick;
                }
                if (order.UnitId is >= 145 and <= 159) data.DefenseBuilt++;
                if (order.UnitId is 160 or 161) data.LongRangeArtilleryBuilt++;
                if (order.UnitId is 166 or 167) data.ShieldBuilt++;
                if (order.UnitId == 167) data.Tier3ShieldBuilt++;
            }
            if (order.Kind == WorkKind.BuildingUpgrade && order.UnitId == 107)
            {
                if (order.UpgradeTier == TechTier.T2) data.ExtractorT2Upgrades++;
                else if (order.UpgradeTier == TechTier.T3) data.ExtractorT3Upgrades++;
            }
            if (order.Kind == WorkKind.Production && catalog.Value.TryGetById(order.UnitId, out var product))
            {
                if (product.Identity.Tier == TechTier.T2) data.Tier2Built++;
                if (product.Identity.Tier == TechTier.T3) data.Tier3Built++;
                if (!product.Identity.IsStructure &&
                    product.Identity.Domain is CombatDomain.SeaSurface or CombatDomain.Submerged)
                    data.NavalMobileBuilt++;
                if (AtlasBuilding.IsEngineer(order.UnitId) && order.DeliveredSimId != 0)
                    seat.SeenEngineers.Add(order.DeliveredSimId);
            }
        }

        static void ObserveFactory(Seat seat, uint id, UniversalFactoryState factory, uint tick)
        {
            ref var data = ref seat.Data;
            if (factory.ActiveModule == FactoryModuleKind.Air && data.FirstAirModuleTick == 0) data.FirstAirModuleTick = tick;
            if (factory.ActiveModule == FactoryModuleKind.Naval && data.FirstNavalModuleTick == 0) data.FirstNavalModuleTick = tick;
            if (factory.BaseTier >= TechTier.T2 && data.FirstTier2Tick == 0) data.FirstTier2Tick = tick;
            if (factory.BaseTier >= TechTier.T3 && data.FirstTier3Tick == 0) data.FirstTier3Tick = tick;
            bool known = seat.Factories.TryGetValue(id, out var previous);
            if (known && factory.ActiveModule != previous.ActiveModule)
            {
                if (seat.LastModuleChangeTick.TryGetValue(id, out uint last) && tick - last <= 150)
                    data.ShortModuleFlips++;
                seat.LastModuleChangeTick[id] = tick;
            }
            if (factory.LastHotSwapTick > previous.LastHotSwapTick || factory.Retooling && !previous.Retooling ||
                known && !previous.Retooling && factory.ActiveModule != previous.ActiveModule)
                data.RetoolCount++;
            seat.Factories[id] = factory;
        }

        int DamageQuadrant(EntityManager manager, byte seat)
        {
            uint latest = 0, bestId = uint.MaxValue;
            float nearest = float.PositiveInfinity;
            int quadrant = 0;
            using var entities = units.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                if (manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex != seat ||
                    !manager.HasComponent<WeaponState>(entity)) continue;
                uint fire = manager.GetComponentData<WeaponState>(entity).LastFireTick;
                if (fire < latest) continue;
                var identity = manager.GetComponentData<UnitIdentity>(entity);
                if (fire == 0 && catalog.Value.GetByIndex(identity.CatalogIndex).Weapon.Mode == WeaponMode.None) continue;
                float2 position = manager.GetComponentData<UnitPose>(entity).Position;
                float distance = math.distancesq(position, center);
                uint id = manager.GetComponentData<SimId>(entity).Value;
                if (fire == latest && (distance > nearest || distance == nearest && id >= bestId)) continue;
                latest = fire;
                nearest = distance;
                bestId = id;
                quadrant = (position.x >= center.x ? 1 : 0) + (position.y >= center.y ? 2 : 0);
            }
            return quadrant;
        }

        public BatchSeatMacroFingerprint Capture(uint seed, SeatState seat, AtlasProfilePolicy policy, SeatLedger ledger)
        {
            var history = seats[seat.SeatIndex];
            var data = history.Data;
            if (seat.Faction == Faction.Atlas)
            {
                var profile = AtlasSeatProfile.Resolve(seed, seat.SeatIndex, policy.GetMode(seat.SeatIndex));
                data.Archetype = (byte)profile.Archetype;
                data.LandT1Pattern = profile.LandT1Pattern;
                data.LandT2Pattern = profile.LandT2Pattern;
                data.SecondaryDomain = (byte)profile.SecondaryDomain;
                data.ExtraFactoryMineLead = profile.ExtraFactoryMineLead;
                data.TechHoldSeconds = profile.TechHoldSeconds;
            }
            data.LandBuilt = ledger.Land.Built;
            data.AirBuilt = ledger.Air.Built;
            data.SeaSurfaceBuilt = ledger.SeaSurface.Built;
            data.SubmergedBuilt = ledger.Submerged.Built;
            data.ExperimentalBuilt = ledger.Experimental.Built;
            data.SettleArtilleryBuilt = history.Artillery.Count;
            data.SettleArtilleryDeployed = history.ArtilleryDeployed.Count;
            data.SettleArtilleryFired = history.Fired.Count;
            data.AssistedOrders = history.AssistedOrders.Count;
            data.FactoryUpgradeAssisted = history.FactoryUpgradeAssisted.Count;
            data.EngineersLost = math.max(0, history.SeenEngineers.Count - history.LiveEngineers);
            return data;
        }
    }
}

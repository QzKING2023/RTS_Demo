using System;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    [BurstCompile]
    [UpdateInGroup(typeof(FixedStepSimulationSystemGroup))]
    [UpdateBefore(typeof(LandCombatSystem))]
    public partial struct EconomySystem : ISystem
    {
        internal const float Step = 1f / MatchState.TickRate;

        private struct Participant
        {
            public uint Id;
            public Entity Entity;
            public UnitPose Pose;
            public UnitSeatTeam Owner;
            public UnitDefinitionBlob Definition;
            public WorkAssignment Assignment;
            public AtlasBuilding Building;
            public bool Alive, Upgrading, RetoolFinished, LandingClaim, FlewThisStep;
            public LatticeConnection Connection;
        }

        private struct Request
        {
            public Entity Target;
            public UnitDefinitionBlob Definition;
            public float2 Position;
            public float Power, Progress, Mass, Energy;
            public bool Valid, FirstSite, Landing, CarrierRepair, StrategicWork, ResumeRequested;
            public readonly bool ClaimsLand => Valid && (Landing || FirstSite && Paid > 0);
            public float Paid;
            public int Producer;
            public UnitPose Pose;
            public uint Subnet, CystParentId, BuilderId;
            public int Hops, OrderIndex;
        }

        private NativeList<Participant> participants, sortedParticipants;
        private NativeList<ulong> participantKeys;
        private NativeList<int> placementHeads, placementNext;
        private int2 placementSize;
        private float placementCellSize;
        private struct SubnetWork
        {
            public int Count;
            public float Power;
        }

        private NativeList<Request> requests;
        private NativeList<int2> seatOrders; // Canonical buffer index and next entry for this seat.
        private FixedList64Bytes<int> firstOrder;
        private NativeParallelHashMap<int, int> requestByOrder;
        private NativeParallelHashMap<uint, SubnetWork> subnetWork;
        private NativeList<int> nextMember;
        private FixedList64Bytes<int> firstMember;
        private NativeParallelHashMap<uint, int> byId;
        private NativeParallelHashMap<int2, int> depositClaims;

        // 本步仿真接口共用同一份缓冲区。排序、争地和扣款完成之后才提交实体变更。
        private struct AtlasFrame
        {
            public DynamicBuffer<SeatState> Seats;
            public DynamicBuffer<SeatEconomy> Economies;
            public DynamicBuffer<WorkOrder> Orders;
            public DynamicBuffer<ConstructionOutput> Construction;
            public DynamicBuffer<SeatLedger> Ledger;
            public DynamicBuffer<DoctrineOutcome> Outcomes;
            public DynamicBuffer<DepositSettlement> Deposits;
            public DynamicBuffer<AtlasTransportCommand> TransportCommands;
            public ComponentLookup<Health> Health;
            public ComponentLookup<AtlasMissileSiloState> Silos;
            public ComponentLookup<AtlasSubmarineStrategicState> Submarines;
            public ComponentLookup<AtlasMissileDefenseState> Defenses;
            public ComponentLookup<AtlasCarrierState> Carriers;
            public ComponentLookup<AtlasCarrierDeckState> Decks;
            public ComponentLookup<FactoryEgress> Egress;
            public ComponentLookup<EmbarkedState> Embarked;
            public ComponentLookup<CarrierRepairRemainder> RepairRemainders;
            public BufferLookup<EmbarkedPassenger> Manifests;
            public BufferLookup<AtlasCarrierLaunchEntry> Launches;
            public DynamicBuffer<AtlasCarrierCommand> CarrierCommands;
            public ComponentLookup<AtlasTransportLandingState> TransportLandings;
            public ComponentLookup<LandOrder> LandOrders;
            public ComponentLookup<UnitPose> Poses;
            public ComponentLookup<UnitIdentity> Identities;
            public ComponentLookup<AtlasBuilding> Buildings;
            public ComponentLookup<UniversalFactoryState> Factories;
            public ComponentLookup<EnergyConsumer> Consumers;
            public ComponentLookup<WorkAssignment> Assignments;
            public ComponentLookup<AtlasColossusBayState> ColossusBays;
            public ComponentLookup<EnergyShield> Shields;
            public EntityCommandBuffer Commands;
            public Entity DeliveryLog;
            public float CellSize, Extraction, Generation, BuildPower;
            public uint Seed, Tick;
            public bool HasArrivals, HasDeployments;
        }

        private void ReserveAtlasPose(in UnitDefinitionBlob definition, in UnitPose pose)
        {
            participants.Add(new Participant { Alive = true, Pose = pose, Definition = definition,
                Owner = new UnitSeatTeam { SeatIndex = byte.MaxValue } });
            placementNext.Add(-1);
            IndexPlacement(participants.Length - 1, pose.Position);
        }

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<MatchState>();
            state.RequireForUpdate<SeatEconomy>();
            state.RequireForUpdate<WorkOrder>();
            state.RequireForUpdate<MapBlueprintSingleton>();
            state.RequireForUpdate<UnitCatalogSingleton>();
            participants = new(Allocator.Persistent);
            placementNext = new(Allocator.Persistent);
            placementHeads = new(Allocator.Persistent);
            participantKeys = new(Allocator.Persistent);
            sortedParticipants = new(Allocator.Persistent);
            seatOrders = new(Allocator.Persistent);
            subnetWork = new(16, Allocator.Persistent);
            requestByOrder = new(64, Allocator.Persistent);
            requests = new(Allocator.Persistent);
            nextMember = new(Allocator.Persistent);
            byId = new(64, Allocator.Persistent);
            depositClaims = new(64, Allocator.Persistent);
        }

        public void OnDestroy(ref SystemState state)
        {
            participants.Dispose();
            placementNext.Dispose();
            placementHeads.Dispose();
            participantKeys.Dispose();
            sortedParticipants.Dispose();
            requests.Dispose();
            seatOrders.Dispose();
            subnetWork.Dispose();
            requestByOrder.Dispose();
            nextMember.Dispose();
            byId.Dispose();
            depositClaims.Dispose();
        }

        [BurstCompile(CompileSynchronously = true)]
        public void OnUpdate(ref SystemState state)
        {
            using var stageScope = StageDiagnostics.Measure(Stage.Economy);
            var match = SystemAPI.GetSingleton<MatchState>();
            if (match.Finished) return;
            foreach (var deck in SystemAPI.Query<RefRW<AtlasCarrierDeckState>>())
                deck.ValueRW.Repairing = false;
            var seats = SystemAPI.GetSingletonBuffer<SeatState>();
            var economy = SystemAPI.GetSingletonBuffer<SeatEconomy>();
            var orders = SystemAPI.GetSingletonBuffer<WorkOrder>();
            var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            var blueprint = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            ref var map = ref blueprint.Value;
            var manager = state.EntityManager;
            var gates = SystemAPI.GetComponentLookup<WarGateState>();
            var connections = SystemAPI.GetComponentLookup<LatticeConnection>(true);
            var health = SystemAPI.GetComponentLookup<Health>();
            var wrecks = SystemAPI.GetComponentLookup<Wreckage>();
            var assignments = SystemAPI.GetComponentLookup<WorkAssignment>();
            var bays = SystemAPI.GetComponentLookup<AtlasColossusBayState>();
            var factories = SystemAPI.GetComponentLookup<UniversalFactoryState>();
            var consumers = SystemAPI.GetComponentLookup<EnergyConsumer>();
            var buildings = SystemAPI.GetComponentLookup<AtlasBuilding>();
            var identities = SystemAPI.GetComponentLookup<UnitIdentity>();
            var shields = SystemAPI.GetComponentLookup<EnergyShield>();

            bool large=SystemAPI.TryGetSingleton<LargeMatchMacroConfig>(out var macro);
            float extraction=large?macro.ExtractionMultiplier:1f;
            float generation=large?macro.EnergyMultiplier:1f;
            float buildPower=large?macro.BuildPowerMultiplier:1f;
            placementCellSize = map.CellSize;
            participants.Clear();
            foreach (var (id, pose, entity) in SystemAPI.Query<RefRO<SimId>, RefRO<UnitPose>>().WithNone<EmbarkedState>().WithEntityAccess())
            {
                bool alive = health.TryGetComponent(entity, out var hp) && hp.Current > 0;
                if (!alive && !wrecks.HasComponent(entity)) continue;
                var identity = alive ? identities[entity] : default;
                var definition = alive ? catalog.Value.GetByIndex(identity.CatalogIndex) : default;
                if (alive && identity.UnitId == AtlasColossusFactory.UnitId && bays.TryGetComponent(entity, out var bay))
                {
                    bay.Assembling = false;
                    bays[entity] = bay;
                }
                var building = default(AtlasBuilding);
                if (alive && buildings.TryGetComponent(entity, out building))
                {
                    // 仅仍在制的升级会在本步报价时恢复这笔投入。撤单不增加将来的残骸价值。
                    if (building.UpgradeMass > 0)
                    {
                        building.UpgradeMass = 0;
                        buildings[entity] = building;
                    }
                    building.Apply(ref definition, identity);
                }
                else if (alive && pose.ValueRO.Surfaced) DivePlacement.Surface(ref definition);
                else if (alive && AtlasBuilding.IsEngineer(identity.UnitId))
                    BuildingGrid.SetDomain(ref definition, identity.Domain == CombatDomain.SeaSurface
                        ? HeightBand.SeaSurface : HeightBand.Ground);
                if (alive && definition.Identity.IsMotherMass)
                {
                    definition.ChassisRadius = MotherMassRules.Radius(hp.Current);
                    placementCellSize = math.max(placementCellSize, 2 * definition.ChassisRadius);
                }
                participants.Add(new Participant
                {
                    Connection = connections.TryGetComponent(entity,out var connection) ? connection : default,
                    Id = id.ValueRO.Value, Entity = entity, Pose = pose.ValueRO, Alive = alive,
                    Owner = alive ? SystemAPI.GetComponent<UnitSeatTeam>(entity) : default,
                    Definition = definition, Building = building,
                    // 离厂只允许沿出口行进。即使预先写入工单，也要在底盘驶出后才提供工程能力。
                    Assignment = assignments.TryGetComponent(entity, out var work) &&
                        !SystemAPI.HasComponent<FactoryEgress>(entity) ? work : default
                });
            }
            bool sorted = true;
            for (int i = 1; i < participants.Length; i++)
                if (participants[i-1].Id > participants[i].Id) { sorted = false; break; }
            if (!sorted)
            {
                participantKeys.ResizeUninitialized(participants.Length);
                for (int i = 0; i < participants.Length; i++) participantKeys[i] = ((ulong)participants[i].Id << 32) | (uint)i;
                participantKeys.AsArray().Sort();
                sortedParticipants.ResizeUninitialized(participants.Length);
                for (int i = 0; i < participants.Length; i++) sortedParticipants[i] = participants[(int)(uint)participantKeys[i]];
                var scratch = participants;
                participants = sortedParticipants;
                sortedParticipants = scratch;
            }
            // One bucket spans the largest possible pair of radii, including pending products.
            for (int i = 0; i < catalog.Value.Count; i++)
                placementCellSize = math.max(placementCellSize, 2 * catalog.Value.GetByIndex(i).ChassisRadius);
            placementSize = (int2)math.ceil((float2)map.Size * map.CellSize / placementCellSize);
            placementHeads.ResizeUninitialized(placementSize.x * placementSize.y);
            for (int i = 0; i < placementHeads.Length; i++) placementHeads[i] = -1;
            placementNext.ResizeUninitialized(participants.Length);
            firstMember.Length = 8;
            for (int seat = 0; seat < firstMember.Length; seat++) firstMember[seat] = -1;
            nextMember.ResizeUninitialized(participants.Length);
            // Prepending in reverse SimId order preserves the original accumulation order.
            for (int i = participants.Length - 1; i >= 0; i--)
            {
                var participant = participants[i];
                if (!participant.Alive) continue;
                int seat = participant.Owner.SeatIndex;
                nextMember[i] = firstMember[seat];
                firstMember[seat] = i;
            }
            byId.Clear();
            byId.Capacity = math.max(byId.Capacity, participants.Length);
            depositClaims.Clear();
            depositClaims.Capacity = math.max(depositClaims.Capacity, map.MassDeposits.Length);
            for (int i = 0; i < map.MassDeposits.Length; i++) depositClaims.TryAdd(map.MassDeposits[i], -1);
            for (int i = 0; i < participants.Length; i++)
            {
                var unit = participants[i];
                byId.Add(unit.Id, i);
                if (!unit.Alive || unit.Definition.Economy.ExtractionRate <= 0) continue;
                var cell = (int2)math.floor(unit.Pose.Position / map.CellSize);
                if (depositClaims.TryGetValue(cell, out int claimant) && claimant < 0)
                    depositClaims[cell] = i;
            }

            using var commands = new EntityCommandBuffer(Allocator.Temp);
            var reclaimedBySeat = new FixedList64Bytes<float>();
            reclaimedBySeat.Length = 8;
            for (int i = 0; i < reclaimedBySeat.Length; i++) reclaimedBySeat[i] = 0;
            SystemAPI.TryGetSingletonBuffer<SeatLedger>(out var ledger);
            SystemAPI.TryGetSingletonBuffer<DoctrineOutcome>(out var outcomes);
            if (SystemAPI.TryGetSingletonBuffer<DepositSettlement>(out var deposits)) deposits.Clear();
            Entity deliveryLog = Entity.Null;
            if (SystemAPI.TryGetSingletonBuffer<ProductionDelivery>(out var deliveries))
            {
                deliveries.Clear();
                deliveryLog = SystemAPI.GetSingletonEntity<MatchState>();
            }
            SystemAPI.TryGetSingletonBuffer<AtlasTransportCommand>(out var transportCommands);
            SystemAPI.TryGetSingletonBuffer<AtlasCarrierCommand>(out var carrierCommands);
            if (SystemAPI.TryGetSingletonBuffer<ConstructionOutput>(out var construction)) construction.Clear();
            var frame = new AtlasFrame
            {
                Construction = construction,
                Seats = seats, Economies = economy, Orders = orders, Ledger = ledger, Outcomes = outcomes, Deposits = deposits,
                TransportCommands = transportCommands, CarrierCommands = carrierCommands,
                Silos = SystemAPI.GetComponentLookup<AtlasMissileSiloState>(),
                Submarines = SystemAPI.GetComponentLookup<AtlasSubmarineStrategicState>(),
                Defenses = SystemAPI.GetComponentLookup<AtlasMissileDefenseState>(),
                Carriers = SystemAPI.GetComponentLookup<AtlasCarrierState>(true),
                Decks = SystemAPI.GetComponentLookup<AtlasCarrierDeckState>(),
                Egress = SystemAPI.GetComponentLookup<FactoryEgress>(true),
                Embarked = SystemAPI.GetComponentLookup<EmbarkedState>(true),
                RepairRemainders = SystemAPI.GetComponentLookup<CarrierRepairRemainder>(),
                Manifests = SystemAPI.GetBufferLookup<EmbarkedPassenger>(true),
                Launches = SystemAPI.GetBufferLookup<AtlasCarrierLaunchEntry>(true),
                Poses = SystemAPI.GetComponentLookup<UnitPose>(),
                TransportLandings = SystemAPI.GetComponentLookup<AtlasTransportLandingState>(true),
                LandOrders = SystemAPI.GetComponentLookup<LandOrder>(true),
                Health = health, Identities = identities, Buildings = buildings, Factories = factories,
                Consumers = consumers, Assignments = assignments, ColossusBays = bays, Shields = shields,
                Commands = commands, DeliveryLog = deliveryLog, CellSize = map.CellSize,
                Extraction = extraction, Generation = generation, BuildPower = buildPower,
                Seed = match.Seed, Tick = match.Tick + 1
            };
            if (SystemAPI.TryGetSingletonBuffer<AtlasRelocationCommand>(out var flights))
                ProcessAtlasFlights(ref frame, flights, ref map);
            // 低空转移可能跨过空间索引的边界。工地、邻接和出厂统一读取移动后的姿态。
            for (int i = participants.Length - 1; i >= 0; i--)
                if (participants[i].Alive) IndexPlacement(i, participants[i].Pose.Position);
            Reclaim(wrecks, commands, ref reclaimedBySeat, economy, match.Tick + 1, outcomes.IsCreated,
                ref map, consumers);
            if (SystemAPI.TryGetSingletonBuffer<FactoryRetoolCommand>(out var retools))
            {
                SystemAPI.TryGetSingletonBuffer<FactoryRetoolReceipt>(out var receipts);
                ProcessRetools(ref frame, retools, receipts, ref catalog.Value, ref map);
            }
            if (SystemAPI.TryGetSingletonBuffer<AtlasStrategicCommand>(out var strategic) && strategic.Length > 0)
                ProcessStrategicCommands(ref frame, strategic);
            IndexSeatOrders(orders);
            ProcessAtlas(ref frame, ref match, ref catalog.Value, ref map, reclaimedBySeat);
            for (int i = 0; i < economy.Length; i++)
            {
                var seat = economy[i];
                if (seats[i].LiveCores == 0 || seats[i].Faction == Faction.Atlas) continue;
                seat.MassGeneration = seat.EnergyGeneration = seat.MassSpent = seat.EnergySpent = 0;
                seat.MassStorageCap = seat.BaseMassCap;
                seat.EnergyStorageCap = seat.UsesEnergy ? seat.BaseEnergyCap : 0;
                float upkeep = 0;
                for (int j = firstMember[seat.SeatIndex]; j >= 0; j = nextMember[j])
                {
                    var unit = participants[j];
                    var profile = unit.Definition.Economy;
                    seat.MassStorageCap += profile.MassStorage;
                    if (seat.UsesEnergy) seat.EnergyStorageCap += profile.EnergyStorage;
                    if (unit.Connection.Disconnected) continue;
                    if (!unit.Definition.Identity.IsSiphonCyst && profile.ExtractionRate > 0 &&
                        depositClaims.TryGetValue((int2)math.floor(unit.Pose.Position / map.CellSize), out int claimant) &&
                        claimant == j)
                    {
                        seat.MassGeneration += profile.ExtractionRate * extraction;
                        if (deposits.IsCreated)
                            deposits.Add(new DepositSettlement
                            {
                                SeatIndex = seat.SeatIndex, SimId = unit.Id,
                                Cell = (int2)math.floor(unit.Pose.Position / map.CellSize),
                                Mass = profile.ExtractionRate * extraction * Step
                            });
                    }
                    if (!seat.UsesEnergy) continue;

                    seat.EnergyGeneration += profile.EnergyGeneration * generation;
                    if (consumers.TryGetComponent(unit.Entity, out var consumer) && !consumer.Paused)
                        upkeep += profile.EnergyUpkeep;
                }

                float reclaimed = reclaimedBySeat[seat.SeatIndex];
                seat.TotalMassReclaimed += reclaimed;
                seat.TotalMassGenerated += seat.MassGeneration * Step;
                seat.TotalEnergyGenerated += seat.EnergyGeneration * Step;
                float mass = seat.MassStored + seat.MassGeneration * Step + reclaimed;

                PrepareOrders(seat, seats[i].Faction, orders, ref catalog.Value, health, gates, ref map, buildPower);
                seat.SettledMassStorageCap = seat.MassStorageCap;
                seat.SettledEnergyStorageCap = seat.EnergyStorageCap;
                Settle(ref seat, upkeep, mass, orders, health);
                PublishPower(seat, match.Tick + 1, consumers, shields, frame.Defenses);
                FinishOrders(seat.SeatIndex, ref map, orders, commands, seats, i, ref match, gates, ledger, outcomes,
                    deliveryLog, deposits);
                economy[i] = seat;
            }

            SyncFactories(ref frame);
            SystemAPI.SetSingleton(match);
            if (!commands.IsEmpty) commands.Playback(manager);
        }

        private static bool BelongsTo(Participant unit, byte seat) => unit.Alive && unit.Owner.SeatIndex == seat;

        private static int FindUnsortedOrder(DynamicBuffer<WorkOrder> orders, uint id)
        {
            for (int i = 0; i < orders.Length; i++)
                if (orders[i].Id == id) return i;
            return -1;
        }

        private static bool FactoryOrder(in WorkOrder order, in Participant factory) =>
            order.SeatIndex == factory.Owner.SeatIndex && order.ProducerId == factory.Id &&
            (factory.Definition.Identity.UnitId == AtlasColossusFactory.UnitId
                ? order.Kind == WorkKind.Production && order.UpgradeTier == 0 &&
                  order.InitialModule == FactoryModuleKind.None && AtlasColossusFactory.CanProduce(order.UnitId)
                : order.Kind is WorkKind.Production or WorkKind.FactoryUpgrade);

        private static int FindFactoryOrder(DynamicBuffer<WorkOrder> orders, in Participant factory, uint activeId)
        {
            // 本步的新指令还没有排序。改派工程兵或更换指针不能越过已经付费的在制单。
            int selected = -1;
            for (int i = 0; i < orders.Length; i++)
            {
                var order = orders[i];
                if (!FactoryOrder(order, factory) || order.Status > WorkStatus.Paused) continue;
                if (order.HasInvestment) return i;
                if (order.Id == activeId || selected < 0 && order.Id == factory.Assignment.OrderId)
                    selected = i;
            }
            return selected;
        }

        private void SyncFactories(ref AtlasFrame frame)
        {
            var orders = frame.Orders;
            foreach (var unit in participants)
            {
                if (!unit.Alive || unit.Entity == Entity.Null || !unit.Definition.Identity.IsUniversalFactory ||
                    !frame.Factories.TryGetComponent(unit.Entity, out var factory) || factory.Retooling) continue;
                uint orderId = unit.Assignment.OrderId;
                int i = orderId == 0 ? -1 : FindOrder(orders, orderId);
                for (int entry = firstOrder[unit.Owner.SeatIndex]; entry >= 0; entry = seatOrders[entry].y)
                {
                    var pending = orders[seatOrders[entry].x];
                    if (!FactoryOrder(pending, unit) || pending.Status > WorkStatus.Paused ||
                        !pending.HasInvestment) continue;
                    i = seatOrders[entry].x;
                    break;
                }
                factory.ActiveOrderId = 0;
                factory.RetoolProgress = 0;
                if (i >= 0)
                {
                    var order = orders[i];
                    if (FactoryOrder(order, unit))
                    {
                        if (order.Status <= WorkStatus.Paused)
                        {
                            factory.ActiveOrderId = order.Id;
                            factory.RetoolProgress = order.Progress;
                        }
                        else if (order.Kind == WorkKind.Production && order.Status == WorkStatus.Complete)
                            factory.RetoolProgress = order.Progress;
                    }
                }
                // 改装没有负荷。原来缺资源的订单仍须按新负荷判断复工，不能靠改装期间攒下的库存自动唤醒。
                if (unit.RetoolFinished && math.any(factory.RetoolStalls))
                {
                    if (factory.ActiveOrderId != 0 && factory.RetoolProgress < 1)
                    {
                        ref var seat = ref frame.Economies.ElementAt(FactorySeat(ref frame, unit.Owner.SeatIndex));
                        seat.MassStalled |= factory.RetoolStalls.x;
                        seat.EnergyStalled |= factory.RetoolStalls.y;
                    }
                    factory.RetoolStalls = default;
                }
                frame.Factories[unit.Entity] = factory;
            }
        }

        private void IndexSeatOrders(DynamicBuffer<WorkOrder> orders)
        {
            for (int i = 1; i < orders.Length; i++)
                if (orders[i].Id < orders[i - 1].Id)
                {
                    orders.AsNativeArray().Sort();
                    break;
                }

            firstOrder.Length = 8;
            for (int seat = 0; seat < firstOrder.Length; seat++) firstOrder[seat] = -1;
            seatOrders.Clear();
            for (int i = orders.Length - 1; i >= 0; i--)
            {
                var order = orders[i];
                if (order.SeatIndex >= firstOrder.Length ||
                    (order.Status != WorkStatus.Active && order.Status != WorkStatus.Paused)) continue;
                seatOrders.Add(new int2(i, firstOrder[order.SeatIndex]));
                firstOrder[order.SeatIndex] = seatOrders.Length - 1;
            }
        }

        private void PrepareOrders(SeatEconomy seat, Core.Faction faction, DynamicBuffer<WorkOrder> orders, ref UnitCatalogBlob catalog,
            ComponentLookup<Health> health,
            ComponentLookup<WarGateState> gates, ref MapBlueprintBlob map, float buildPower)
        {
            requests.Clear();
            requestByOrder.Clear();
            subnetWork.Clear();
            for (int entry = firstOrder[seat.SeatIndex]; entry >= 0; entry = seatOrders[entry].y)
            {
                int i = seatOrders[entry].x;
                var order = orders[i];
                if (order.Status != WorkStatus.Active) continue;
                var request = new Request { OrderIndex = i, Position = order.Position };
                if (order.Kind == WorkKind.Repair)
                {
                    if (!byId.TryGetValue(order.TargetId, out int index) || !BelongsTo(participants[index], seat.SeatIndex))
                    {
                        order.Status = WorkStatus.Canceled;
                        orders[i] = order;
                        continue;
                    }
                    bool duplicate = false;
                    for (int j = 0; j < requests.Length; j++)
                    {
                        var earlier = orders[requests[j].OrderIndex];
                        if (requests[j].Valid && earlier.Kind == WorkKind.Repair && earlier.TargetId == order.TargetId)
                        {
                            duplicate = true;
                            break;
                        }
                    }
                    if (duplicate)
                    {
                        order.Status = WorkStatus.Canceled;
                        orders[i] = order;
                        continue;
                    }
                    var target = participants[index];
                    if (target.Definition.Identity.IsMotherMass)
                    {
                        order.Status = WorkStatus.Canceled;
                        orders[i] = order;
                        continue;
                    }
                    request.Target = target.Entity;
                    request.Position = target.Pose.Position;
                    request.Definition = target.Definition;
                }
                else if (order.IsBuildingChange)
                {
                    orders.ElementAt(i).Status = WorkStatus.Canceled;
                    continue;
                }
                else if (order.Kind == WorkKind.GateUpgrade || faction == Faction.Lattice && order.Kind == WorkKind.Production)
                {
                    if (!PrepareGateOrder(ref order, ref request, ref catalog, ref map, orders, gates))
                    {
                        orders[i] = order;
                        continue;
                    }
                }
                else if (!catalog.TryGetById(order.UnitId, out request.Definition) ||
                    request.Definition.Identity.Faction != faction ||
                    request.Definition.Identity.IsStructure != (order.Kind == WorkKind.Construction))
                {
                    order.Status = WorkStatus.Canceled;
                    orders[i] = order;
                    continue;
                }
                if (faction == Faction.Lattice && order.Kind == WorkKind.Construction)
                {
                    var identity = request.Definition.Identity;
                    bool anchored = false;
                    for (int j = firstMember[seat.SeatIndex]; j >= 0; j = nextMember[j])
                    {
                        var anchor = participants[j];
                        if (!anchor.Connection.Disconnected &&
                            LatticeNetwork.Backbone(anchor.Definition.Identity.NodeKind) &&
                            LatticeNetwork.CanLink(ref map,anchor.Pose.Position,order.Position))
                        { anchored = true; break; }
                    }
                    if (!anchored || identity.IsCommandCore || identity.NodeKind == LatticeNodeKind.SubCore ||
                        !TryFreePose(ref map, request.Definition, order.Position, out _))
                    {
                        if (order.Progress == 0) order.Status = WorkStatus.Canceled;
                        orders[i] = order;
                        continue;
                    }
                }
                request.Valid = true;
                if (requests.Length == requestByOrder.Capacity) requestByOrder.Capacity *= 2;
                requestByOrder.Add(i, requests.Length);
                requests.Add(request);
                if (request.Subnet != 0)
                {
                    if (requests.Length > subnetWork.Capacity) subnetWork.Capacity *= 2;
                    subnetWork.TryGetValue(request.Subnet, out var work);
                    work.Count++;
                    subnetWork[request.Subnet] = work;
                }
            }
            for (int j = firstMember[seat.SeatIndex]; j >= 0; j = nextMember[j])
            {
                var unit = participants[j];
                var profile = unit.Definition.Economy;
                if (unit.Connection.Disconnected || profile.BuildPower <= 0 || unit.Assignment.OrderId == 0) continue;
                int i = FindOrder(orders, unit.Assignment.OrderId);
                if (!requestByOrder.TryGetValue(i, out int slot)) continue;
                var request = requests[slot];
                if (request.Subnet != 0 && unit.Definition.Identity.IsStructure) continue;
                if (!request.Valid || math.distancesq(unit.Pose.Position, request.Position) > profile.WorkRange * profile.WorkRange)
                    continue;
                if (request.Definition.Identity.IsSiphonCyst)
                {
                    if (!unit.Definition.Identity.IsMotherMass) continue;
                    if (request.CystParentId == 0) request.CystParentId = unit.Id;
                }
                if (request.BuilderId == 0) request.BuilderId = unit.Id;
                request.Power += profile.BuildPower;
                requests[slot] = request;
            }
            if (!subnetWork.IsEmpty)
                for (int j = firstMember[seat.SeatIndex]; j >= 0; j = nextMember[j])
                {
                    var member = participants[j];
                    uint subnet = member.Connection.SubnetId;
                    if (member.Connection.Disconnected || member.Assignment.WreckId != 0 ||
                        !subnetWork.TryGetValue(subnet, out var work)) continue;
                    int assigned = FindOrder(orders, member.Assignment.OrderId);
                    if (assigned >= 0 && orders[assigned].Status == WorkStatus.Active &&
                        (orders[assigned].Kind == WorkKind.Construction || orders[assigned].Kind == WorkKind.Repair)) continue;
                    work.Power += member.Definition.Economy.BuildPower;
                    subnetWork[subnet] = work;
                }
            for (int slot = 0; slot < requests.Length; slot++)
            {
                var request = requests[slot];
                int i = request.OrderIndex;
                if (request.Subnet != 0)
                {
                    var work = subnetWork[request.Subnet];
                    request.Power = LatticeNetwork.GatePower(work.Power, work.Count, request.Power, request.Hops);
                }
                var stats = request.Definition.Combat;
                float remaining = orders[i].Kind == WorkKind.Repair
                    ? math.saturate(1 - health[request.Target].Current / stats.MaxHealth)
                    : 1 - orders[i].Progress;
                request.Progress = math.min(remaining, request.Power * buildPower * Step / stats.BuildTime);
                request.Mass = request.Progress * stats.MassCost;
                request.Energy = seat.UsesEnergy ? request.Progress * stats.EnergyCost : 0;
                requests[slot] = request;
            }
        }

        private static bool PrepareUpgrade(WorkOrder order, Participant producer, ref Request request)
        {
            request.Definition = producer.Definition;
            request.Target = producer.Entity;
            request.Position = producer.Pose.Position;
            ref var stats = ref request.Definition.Combat;
            return WorkCosts.ForUpgrade(order.Kind, order.UpgradeTier, out stats.MassCost, out stats.EnergyCost, out stats.BuildTime);
        }

        private bool PrepareGateOrder(ref WorkOrder order, ref Request request, ref UnitCatalogBlob catalog,
            ref MapBlueprintBlob map, DynamicBuffer<WorkOrder> orders, ComponentLookup<WarGateState> gates)
        {
            if (order.Id == 0 || !byId.TryGetValue(order.ProducerId,out int index) ||
                !BelongsTo(participants[index],order.SeatIndex) || !gates.TryGetComponent(participants[index].Entity,out var gate))
            {
                order.Status = WorkStatus.Canceled;
                return false;
            }
            var producer = participants[index];
            int active = FindOrder(orders,gate.ActiveOrderId);
            if (gate.ActiveOrderId != order.Id && active >= 0 &&
                (orders[active].Status == WorkStatus.Active || orders[active].Status == WorkStatus.Paused))
            {
                order.Status = WorkStatus.Canceled;
                return false;
            }
            if (order.Kind == WorkKind.GateUpgrade)
            {
                if (order.UpgradeTier != gate.Tier + 1 || !PrepareUpgrade(order, producer, ref request))
                {
                    order.Status = WorkStatus.Canceled;
                    return false;
                }
            }
            else if (!catalog.TryGetById(order.UnitId,out request.Definition) ||
                request.Definition.Identity.Faction != Faction.Lattice || request.Definition.Identity.IsStructure ||
                request.Definition.Identity.Tier > gate.Tier ||
                math.distance(producer.Pose.Position,order.Position) > producer.Definition.Economy.WorkRange ||
                !UnitPlacement.TryPlace(ref map,request.Definition,order.Position,out _))
            {
                order.Status = WorkStatus.Canceled;
                return false;
            }
            gate.ActiveOrderId = order.Id;
            gates[producer.Entity] = gate;
            request.Target = producer.Entity;
            request.Position = producer.Pose.Position;
            request.Subnet = producer.Connection.SubnetId;
            request.Hops = producer.Connection.Hops;
            return !producer.Connection.Disconnected && request.Subnet != 0;
        }

        private int2 PlacementCell(float2 pos) => math.clamp((int2)math.floor(pos / placementCellSize), 0, placementSize - 1);

        private void IndexPlacement(int index, float2 position)
        {
            var cell = PlacementCell(position);
            int slot = cell.y * placementSize.x + cell.x;
            placementNext[index] = placementHeads[slot];
            placementHeads[slot] = index;
        }

        private bool TryFreePose(ref MapBlueprintBlob map, in UnitDefinitionBlob definition, float2 position, out UnitPose pose)
        {
            pose = default;
            var site = UnitPlacement.At(ref map, definition, position);
            if (!site.Allowed) return false;
            var candidate = new UnitOccupancy(definition, site);
            var cell = PlacementCell(position);
            for (int y = math.max(0, cell.y-1); y <= math.min(placementSize.y-1, cell.y+1); y++)
            for (int x = math.max(0, cell.x-1); x <= math.min(placementSize.x-1, cell.x+1); x++)
            for (int i = placementHeads[y*placementSize.x+x]; i >= 0; i = placementNext[i])
            {
                var unit = participants[i];
                if (unit.Alive && candidate.Conflicts(new UnitOccupancy(unit.Definition, unit.Pose), map.CellSize)) return false;
            }
            pose = candidate.Pose;
            return true;
        }

        internal static int FindOrder(DynamicBuffer<WorkOrder> orders, uint id)
        {
            int lo = 0, hi = orders.Length - 1;
            while (lo <= hi)
            {
                int index = (lo + hi) / 2;
                uint candidate = orders[index].Id;
                if (candidate == id) return index;
                if (candidate < id) lo = index + 1;
                else hi = index - 1;
            }
            return -1;
        }

        private void Settle(ref SeatEconomy seat, float upkeep, float mass, DynamicBuffer<WorkOrder> orders,
            ComponentLookup<Health> health)
        {
            float workEnergy = 0, totalMass = 0, massOnly = 0, energyOnly = 0;
            foreach (var request in requests)
            {
                totalMass += request.Mass;
                if (request.Mass == 0) energyOnly += request.Energy;
                else workEnergy += request.Energy;
                if (request.Energy == 0) massOnly += request.Mass;
            }

            seat.PendingRecoveryEnergyDemand = upkeep + (energyOnly + workEnergy) / Step;
            if (seat.EnergyStalled && seat.EnergyGeneration >= seat.PendingRecoveryEnergyDemand)
                seat.EnergyStalled = false;

            float powered = seat.EnergyStalled ? 0 : 1;
            float throttle = Throttle(mass, powered > 0 ? totalMass : massOnly);
            float openingEnergyOverflow = math.max(0, seat.EnergyStored - seat.EnergyStorageCap);
            float openingEnergy = math.clamp(seat.EnergyStored, 0, seat.EnergyStorageCap);
            float energy = (upkeep * Step + energyOnly + workEnergy * throttle);
            float generated = seat.EnergyGeneration * Step;
            float deficit = energy - generated;
            if (seat.UsesEnergy && powered > 0 && deficit > 0 && openingEnergy <= deficit)
            {
                powered = math.saturate(openingEnergy / deficit);
                seat.EnergyStalled = true;
            }

            float remainingMass = math.max(0, mass - totalMass * throttle * powered);
            float tailThrottle = Throttle(remainingMass, massOnly * (1 - powered));
            for (int i = 0; i < requests.Length; i++)
            {
                var request = requests[i];
                if (!request.Valid) continue;
                float fraction = powered * (request.Mass > 0 ? throttle : 1);
                if (request.Energy == 0) fraction += (1 - powered) * (request.Mass > 0 ? tailThrottle : 1);
                seat.MassSpent += request.Mass * fraction;
                if (request.Progress <= 0 || fraction <= 0) continue;
                var order = orders[request.OrderIndex];
                order.InvestedMass += request.Mass * fraction;
                order.InvestedEnergy += request.Energy * fraction;
                if (order.Kind == WorkKind.Repair)
                {
                    var hp = health[request.Target];
                    float max = request.Definition.Combat.MaxHealth;
                    hp.Current = math.min(max, hp.Current + max * request.Progress * fraction);
                    health[request.Target] = hp;
                    order.Progress = hp.Current / max;
                    if (order.Progress >= 1f - 1e-6f)
                    {
                        health[request.Target] = new Health { Current = max };
                        order.Progress = 1;
                        order.Status = WorkStatus.Complete;
                    }
                }
                else
                {
                    order.Progress += request.Progress * fraction;
                    if (order.Progress >= 1f - 1e-6f) order.Progress = 1;
                }
                orders[request.OrderIndex] = order;
            }

            seat.MassDemand = (powered > 0 ? totalMass : massOnly) / Step;
            seat.MassThrottle = powered > 0 ? throttle : tailThrottle;
            seat.EnergyDemand = powered > 0 ? energy / Step : 0;
            seat.EnergyPoweredSeconds = seat.UsesEnergy ? powered * Step : 0;
            seat.EnergySpent = energy * powered;
            seat.SettledMassSpent = seat.MassSpent;
            seat.SettledEnergySpent = seat.EnergySpent;
            seat.EnergyStored = math.clamp(openingEnergy + generated - seat.EnergySpent, 0, seat.EnergyStorageCap);
            seat.MassStored = math.clamp(mass - seat.MassSpent, 0, seat.MassStorageCap);
            seat.TotalMassOverflowLoss += math.max(0, mass - seat.MassSpent - seat.MassStorageCap);
            if (seat.UsesEnergy)
            {
                seat.TotalEnergyOverflowLoss += math.max(0, openingEnergy + generated - seat.EnergySpent - seat.EnergyStorageCap);
                seat.TotalEnergyOverflowLoss += openingEnergyOverflow;
            }
            bool massStalled = (powered > 0 && throttle < 1) || (powered < 1 && tailThrottle < 1);
            if (massStalled) seat.MassStallTicks++;
            if (seat.EnergyStalled) seat.EnergyStallTicks++;
            if (massStalled || seat.EnergyStalled) seat.AnyStallTicks++;
        }

        private static float Throttle(float available, float demand) => demand > 0 ? math.saturate(available / demand) : 1;

        private void PublishPower(SeatEconomy seat, uint tick, ComponentLookup<EnergyConsumer> consumers,
            ComponentLookup<EnergyShield> shields, ComponentLookup<AtlasMissileDefenseState> defenses)
        {
            for (int j = firstMember[seat.SeatIndex]; j >= 0; j = nextMember[j])
            {
                var unit = participants[j];
                if (!consumers.TryGetComponent(unit.Entity, out var consumer)) continue;
                consumer.Suspended = unit.Upgrading || !unit.Building.IsDeployed;
                bool running = !unit.Connection.Disconnected && !consumer.Paused && !consumer.Suspended;
                consumer.Stalled = running && seat.EnergyStalled;
                consumer.PoweredSeconds = running ? seat.EnergyPoweredSeconds : 0;
                consumers[unit.Entity] = consumer;
                if (consumer.PoweredSeconds > 0 && defenses.TryGetComponent(unit.Entity, out var defense) &&
                    defense.CooldownRemaining > 0)
                {
                    defense.CooldownRemaining = math.max(0, defense.CooldownRemaining - consumer.PoweredSeconds);
                    defenses[unit.Entity] = defense;
                }
                if (!shields.TryGetComponent(unit.Entity, out var shield)) continue;

                bool cooling = tick < shield.CooldownEndTick;
                // 破盾后的等待只在供电时推进。单纯关闭设备不会再触发一次破盾。
                if (cooling && consumer.PoweredSeconds <= 0 && unit.Definition.Identity.Faction == Faction.Atlas)
                    shield.CooldownEndTick++;
                if (!cooling && consumer.PoweredSeconds > 0)
                    shield.Current = math.min(shield.Max, shield.Current + shield.RechargeRate * consumer.PoweredSeconds);
                shield.PoweredSeconds = !cooling && shield.Current > 0 ? consumer.PoweredSeconds : 0;
                shield.Mode = !running ? ShieldMode.Offline
                    : consumer.Stalled ? ShieldMode.EnergyStalled
                    : cooling || shield.Current <= 0 ? ShieldMode.Collapsed : ShieldMode.Active;
                shields[unit.Entity] = shield;
            }
        }

        private void FinishOrders(byte seat, ref MapBlueprintBlob map, DynamicBuffer<WorkOrder> orders,
            EntityCommandBuffer commands, DynamicBuffer<SeatState> seats, int seatSlot, ref MatchState match, ComponentLookup<WarGateState> gates,
            DynamicBuffer<SeatLedger> ledger, DynamicBuffer<DoctrineOutcome> outcomes,
            Entity deliveryLog, DynamicBuffer<DepositSettlement> deposits)
        {
            for (int i = 0; i < requests.Length; i++)
            {
                var request = requests[i];
                var order = orders[request.OrderIndex];
                if (!request.Valid || order.Kind == WorkKind.Repair || order.Status != WorkStatus.Active || order.Progress < 1)
                    continue;
                if (order.Kind == WorkKind.GateUpgrade)
                {
                    gates[request.Target] = new WarGateState { Tier = order.UpgradeTier };
                    order.Status = WorkStatus.Complete;
                    orders[request.OrderIndex] = order;
                    continue;
                }
                if (!TryFreePose(ref map, request.Definition, order.Position, out var pose))
                {
                    if (order.Kind == WorkKind.Production) orders.ElementAt(request.OrderIndex).ExitBlocked = true;
                    continue;
                }
                order.ExitBlocked = false;
                if (request.Subnet != 0)
                {
                    var gate = gates[request.Target];
                    gate.ActiveOrderId = 0;
                    gates[request.Target] = gate;
                }
                var cyst = default(SiphonCystState);
                if (request.Definition.Identity.IsSiphonCyst)
                {
                    var cell = AmalgamMechanics.Cell(order.Position, map.CellSize);
                    if (request.CystParentId == 0 || !depositClaims.TryGetValue(cell, out int claim) || claim >= 0)
                        continue;
                    // The first eligible builder is the lowest SimId because participants are sorted.
                    cyst = new SiphonCystState { ParentMotherId = request.CystParentId, DepositCell = cell };
                    depositClaims[cell] = participants.Length;
                }
                var owner = seats[seatSlot];
                var spawned = SimulationUnitFactory.Create(commands, request.Definition, pose,
                    new UnitSeatTeam { SeatIndex = seat, TeamIndex = owner.TeamIndex }, ++match.NextSimId, cyst: cyst);
                if (deposits.IsCreated && order.Kind == WorkKind.Construction &&
                    request.Definition.Economy.ExtractionRate > 0 && !request.Definition.Identity.IsSiphonCyst)
                    deposits.Add(new DepositSettlement
                    {
                        SeatIndex = seat, SimId = match.NextSimId, CompletedOrderId = order.Id,
                        Cell = (int2)math.floor(pose.Position / map.CellSize)
                    });
                if (deliveryLog != Entity.Null && order.Kind == WorkKind.Production)
                    commands.AppendToBuffer(deliveryLog, new ProductionDelivery
                    {
                        OrderId = order.Id, SimId = match.NextSimId, Unit = spawned, Tier = request.Definition.Identity.Tier
                    });
                SeatLedger.RecordBuilt(ledger, seat, request.Definition.Identity);
                if (outcomes.IsCreated && order.Kind == WorkKind.Production && SeatLedger.IsExperimental(request.Definition.Identity))
                    outcomes.Add(new DoctrineOutcome { Kind = DoctrineOutcomeKind.ExperimentalCompleted, Seat = seat,
                        Actor = order.ProducerId != 0 ? order.ProducerId : request.BuilderId,
                        Product = request.Definition.Identity.UnitId, Position = pose.Position });
                participants.Add(new Participant { Alive = true, Pose = pose, Definition = request.Definition,
                    Owner = new UnitSeatTeam { SeatIndex = byte.MaxValue } });
                placementNext.Add(-1);
                IndexPlacement(participants.Length-1, pose.Position);
                if (request.Definition.Identity.IsCommandCore)
                {
                    owner.LiveCores++;
                    seats[seatSlot] = owner;
                }
                order.Status = WorkStatus.Complete;
                orders[request.OrderIndex] = order;
            }
        }
    }
}

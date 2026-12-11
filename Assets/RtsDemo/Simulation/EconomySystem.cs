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

        private struct Participant : IComparable<Participant>
        {
            public uint Id;
            public Entity Entity;
            public UnitPose Pose;
            public UnitSeatTeam Owner;
            public UnitDefinitionBlob Definition;
            public WorkAssignment Assignment;
            public bool Alive;
            public LatticeConnection Connection;
            public int CompareTo(Participant other) => Id.CompareTo(other.Id);
        }

        private struct Request
        {
            public Entity Target;
            public UnitDefinitionBlob Definition;
            public float2 Position;
            public float Power, Progress, Mass, Energy;
            public bool Valid;
            public uint Subnet, CystParentId, BuilderId;
            public int Hops;
        }

        private NativeList<Participant> participants;
        private NativeList<Request> requests;
        private NativeParallelHashMap<uint, int> byId;
        private NativeParallelHashMap<int2, int> depositClaims;

        public void OnCreate(ref SystemState state)
        {
            state.RequireForUpdate<MatchState>();
            state.RequireForUpdate<SeatEconomy>();
            state.RequireForUpdate<WorkOrder>();
            state.RequireForUpdate<MapBlueprintSingleton>();
            state.RequireForUpdate<UnitCatalogSingleton>();
            participants = new(Allocator.Persistent);
            requests = new(Allocator.Persistent);
            byId = new(64, Allocator.Persistent);
            depositClaims = new(64, Allocator.Persistent);
        }

        public void OnDestroy(ref SystemState state)
        {
            participants.Dispose();
            requests.Dispose();
            byId.Dispose();
            depositClaims.Dispose();
        }

        [BurstCompile(CompileSynchronously = true)]
        public void OnUpdate(ref SystemState state)
        {
            var match = SystemAPI.GetSingleton<MatchState>();
            if (match.Finished) return;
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
            var factories = SystemAPI.GetComponentLookup<UniversalFactoryState>();
            var consumers = SystemAPI.GetComponentLookup<EnergyConsumer>();
            var shields = SystemAPI.GetComponentLookup<EnergyShield>();

            participants.Clear();
            foreach (var (id, pose, entity) in SystemAPI.Query<RefRO<SimId>, RefRO<UnitPose>>().WithEntityAccess())
            {
                bool alive = health.TryGetComponent(entity, out var hp) && hp.Current > 0;
                if (!alive && !wrecks.HasComponent(entity)) continue;
                if (alive && factories.TryGetComponent(entity, out var factory) && factory.RetoolFlashTicks > 0)
                {
                    factory.RetoolFlashTicks--;
                    factories[entity] = factory;
                }
                participants.Add(new Participant
                {
                    Connection = connections.TryGetComponent(entity,out var connection) ? connection : default,
                    Id = id.ValueRO.Value, Entity = entity, Pose = pose.ValueRO, Alive = alive,
                    Owner = alive ? SystemAPI.GetComponent<UnitSeatTeam>(entity) : default,
                    Definition = alive ? catalog.Value.GetByIndex(SystemAPI.GetComponent<UnitIdentity>(entity).CatalogIndex) : default,
                    Assignment = assignments.TryGetComponent(entity, out var work) ? work : default
                });
            }
            participants.AsArray().Sort();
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

            if (SystemAPI.TryGetSingletonBuffer<FactoryRetoolCommand>(out var retools))
                ProcessRetools(retools, seats, economy, orders, ref catalog.Value, ref map, assignments, factories);
            orders.AsNativeArray().Sort();

            using var commands = new EntityCommandBuffer(Allocator.Temp);
            var reclaimedBySeat = new FixedList64Bytes<float>();
            reclaimedBySeat.Length = 8;
            for (int i = 0; i < reclaimedBySeat.Length; i++) reclaimedBySeat[i] = 0;
            SystemAPI.TryGetSingletonBuffer<SeatLedger>(out var ledger);
            SystemAPI.TryGetSingletonBuffer<DoctrineOutcome>(out var outcomes);
            Reclaim(wrecks, commands, ref reclaimedBySeat, economy, match.Tick + 1, outcomes.IsCreated);
            for (int i = 0; i < economy.Length; i++)
            {
                var seat = economy[i];
                if (seats[i].LiveCores == 0) continue;
                seat.MassGeneration = seat.EnergyGeneration = seat.MassSpent = seat.EnergySpent = 0;
                seat.MassStorageCap = seat.BaseMassCap;
                seat.EnergyStorageCap = seat.UsesEnergy ? seat.BaseEnergyCap : 0;
                float upkeep = 0;
                for (int j = 0; j < participants.Length; j++)
                {
                    var unit = participants[j];
                    if (!BelongsTo(unit, seat.SeatIndex)) continue;
                    var profile = unit.Definition.Economy;
                    seat.MassStorageCap += profile.MassStorage;
                    if (seat.UsesEnergy) seat.EnergyStorageCap += profile.EnergyStorage;
                    if (unit.Connection.Disconnected) continue;
                    if (!unit.Definition.Identity.IsSiphonCyst && profile.ExtractionRate > 0 &&
                        depositClaims.TryGetValue((int2)math.floor(unit.Pose.Position / map.CellSize), out int claimant) &&
                        claimant == j)
                        seat.MassGeneration += profile.ExtractionRate;
                    if (!seat.UsesEnergy) continue;

                    seat.EnergyGeneration += profile.EnergyGeneration;
                    if (consumers.TryGetComponent(unit.Entity, out var consumer) && !consumer.Paused)
                        upkeep += profile.EnergyUpkeep;
                }

                float reclaimed = reclaimedBySeat[seat.SeatIndex];
                seat.TotalMassReclaimed += reclaimed;
                seat.TotalMassGenerated += seat.MassGeneration * Step;
                seat.TotalEnergyGenerated += seat.EnergyGeneration * Step;
                float mass = seat.MassStored + seat.MassGeneration * Step + reclaimed;

                PrepareOrders(seat, seats[i].Faction, orders, ref catalog.Value, health, factories, gates, ref map);
                Settle(ref seat, upkeep, mass, orders, health);
                PublishPower(seat, match.Tick + 1, consumers, shields);
                FinishOrders(seat.SeatIndex, ref map, orders, commands, seats, i, ref match, gates, ledger, outcomes);
                economy[i] = seat;
            }

            SyncFactories(orders, factories);
            SystemAPI.SetSingleton(match);
            if (!commands.IsEmpty) commands.Playback(manager);
        }

        private static bool BelongsTo(Participant unit, byte seat) => unit.Alive && unit.Owner.SeatIndex == seat;

        private void ProcessRetools(DynamicBuffer<FactoryRetoolCommand> retools, DynamicBuffer<SeatState> seats,
            DynamicBuffer<SeatEconomy> economy, DynamicBuffer<WorkOrder> orders, ref UnitCatalogBlob catalog,
            ref MapBlueprintBlob map, ComponentLookup<WorkAssignment> assignments,
            ComponentLookup<UniversalFactoryState> factories)
        {
            foreach (var command in retools)
            {
                if (!byId.TryGetValue(command.FactorySimId, out int index)) continue;
                var unit = participants[index];
                if (!unit.Alive || !unit.Definition.Identity.IsUniversalFactory ||
                    !factories.TryGetComponent(unit.Entity, out var factory) ||
                    command.UpgradeBaseTier > TechTier.Experimental || command.TargetModule > FactoryModuleKind.Naval)
                    continue;
                int seatSlot = 0;
                while (seatSlot < seats.Length && seats[seatSlot].SeatIndex != unit.Owner.SeatIndex) seatSlot++;
                if (seatSlot == seats.Length || seatSlot >= economy.Length || seats[seatSlot].LiveCores == 0) continue;
                var seat = economy[seatSlot];
                if (command.UpgradeBaseTier > factory.BaseTier) factory.BaseTier = command.UpgradeBaseTier;

                var module = command.TargetModule;
                var target = default(UnitDefinitionBlob);
                float2 exit = math.all(command.ExitPosition == 0) ? unit.Pose.Position : command.ExitPosition;
                bool replacing = command.TargetUnitId != 0;
                if (replacing)
                {
                    if (!catalog.TryGetById(command.TargetUnitId, out target) ||
                        target.Identity.Faction != Faction.Atlas || target.Identity.IsCommandCore ||
                        target.Identity.IsStructure || target.Identity.Tier > factory.BaseTier ||
                        command.NewOrderId == 0 || FindUnsortedOrder(orders, command.NewOrderId) >= 0 ||
                        !DomainMovement.CanPlace(ref map, exit, target.ChassisRadius, target.Identity, out _))
                        continue;
                    if (module == FactoryModuleKind.None)
                        module = UniversalFactoryMath.ModuleForDomain(target.Identity.Domain);
                    if (!UniversalFactoryMath.ModuleMatchesDomain(module, target.Identity.Domain)) continue;
                }
                else if (module == FactoryModuleKind.None)
                {
                    factories[unit.Entity] = factory;
                    continue;
                }

                int oldIndex = FindActiveProduction(orders, factory.ActiveOrderId, seat.SeatIndex);
                if (oldIndex < 0)
                    oldIndex = FindActiveProduction(orders, unit.Assignment.OrderId, seat.SeatIndex);
                float investedMass = 0, investedEnergy = 0;
                if (oldIndex >= 0)
                {
                    var oldOrder = orders[oldIndex];
                    bool hasDefinition = catalog.TryGetById(oldOrder.UnitId, out var oldDefinition);
                    if (replacing || !hasDefinition ||
                        !UniversalFactoryMath.ModuleMatchesDomain(module, oldDefinition.Identity.Domain))
                    {
                        investedMass = oldOrder.InvestedMass;
                        investedEnergy = oldOrder.InvestedEnergy;
                        if (investedMass == 0 && investedEnergy == 0 && oldOrder.Progress > 0 && hasDefinition)
                        {
                            investedMass = oldOrder.Progress * oldDefinition.Combat.MassCost;
                            if (seat.UsesEnergy) investedEnergy = oldOrder.Progress * oldDefinition.Combat.EnergyCost;
                        }
                        oldOrder.Status = WorkStatus.Canceled;
                        orders[oldIndex] = oldOrder;
                        unit.Assignment.OrderId = 0;
                        factory.ActiveOrderId = 0;
                        factory.RetoolProgress = 0;
                    }
                }

                if (replacing)
                {
                    var result = UniversalFactoryMath.ComputeRetool(investedMass, investedEnergy,
                        target.Combat.MassCost, seat.UsesEnergy ? target.Combat.EnergyCost : 0);
                    seat.TotalMassRetoolLoss += result.LostMass;
                    seat.TotalEnergyRetoolLoss += result.LostEnergy;
                    orders.Add(new WorkOrder
                    {
                        Id = command.NewOrderId, SeatIndex = seat.SeatIndex, Kind = WorkKind.Production,
                        Status = WorkStatus.Active, UnitId = command.TargetUnitId, Position = exit,
                        Progress = result.Progress, InvestedMass = result.RetainedMass, InvestedEnergy = result.RetainedEnergy
                    });
                    unit.Assignment.OrderId = command.NewOrderId;
                    factory.ActiveOrderId = command.NewOrderId;
                    factory.RetoolProgress = result.Progress;
                    factory.RetoolFlashTicks = 30;
                }
                else
                {
                    seat.TotalMassRetoolLoss += investedMass;
                    seat.TotalEnergyRetoolLoss += investedEnergy;
                }

                factory.ActiveModule = module;
                factories[unit.Entity] = factory;
                assignments[unit.Entity] = unit.Assignment;
                participants[index] = unit;
                economy[seatSlot] = seat;
            }
            retools.Clear();
        }

        private static int FindUnsortedOrder(DynamicBuffer<WorkOrder> orders, uint id)
        {
            for (int i = 0; i < orders.Length; i++)
                if (orders[i].Id == id) return i;
            return -1;
        }

        private static int FindActiveProduction(DynamicBuffer<WorkOrder> orders, uint id, byte seat)
        {
            if (id == 0) return -1;
            int i = FindUnsortedOrder(orders, id);
            if (i < 0) return -1;
            var order = orders[i];
            return order.SeatIndex == seat && order.Kind == WorkKind.Production && order.Status == WorkStatus.Active
                ? i : -1;
        }

        private void SyncFactories(DynamicBuffer<WorkOrder> orders, ComponentLookup<UniversalFactoryState> factories)
        {
            foreach (var unit in participants)
            {
                if (!unit.Alive || unit.Entity == Entity.Null || !unit.Definition.Identity.IsUniversalFactory ||
                    !factories.TryGetComponent(unit.Entity, out var factory)) continue;
                uint orderId = unit.Assignment.OrderId;
                int i = orderId == 0 ? -1 : FindOrder(orders, orderId);
                factory.ActiveOrderId = 0;
                factory.RetoolProgress = 0;
                if (i >= 0)
                {
                    var order = orders[i];
                    if (order.SeatIndex == unit.Owner.SeatIndex && order.Kind == WorkKind.Production)
                    {
                        if (order.Status == WorkStatus.Active) factory.ActiveOrderId = order.Id;
                        if (order.Status != WorkStatus.Canceled) factory.RetoolProgress = order.Progress;
                    }
                }
                factories[unit.Entity] = factory;
            }
        }

        private void Reclaim(ComponentLookup<Wreckage> wrecks, EntityCommandBuffer commands,
            ref FixedList64Bytes<float> reclaimedBySeat, DynamicBuffer<SeatEconomy> economies, uint tick, bool trackSpike)
        {
            foreach (var unit in participants)
            {
                var profile = unit.Definition.Economy;
                if (!unit.Alive || profile.ReclaimRate <= 0 || unit.Assignment.OrderId != 0 ||
                    !byId.TryGetValue(unit.Assignment.WreckId, out int index)) continue;
                var target = participants[index];
                if (target.Alive || math.distancesq(unit.Pose.Position, target.Pose.Position) > profile.WorkRange * profile.WorkRange ||
                    !wrecks.TryGetComponent(target.Entity, out var wreck) || wreck.MassValue <= 0) continue;
                float amount = math.min(wreck.MassValue, profile.ReclaimRate * Step);
                wreck.MassValue -= amount;
                reclaimedBySeat[unit.Owner.SeatIndex] += amount;
                if (trackSpike)
                {
                    for (int i = 0; i < economies.Length; i++)
                    {
                        ref var row = ref economies.ElementAt(i);
                        if (row.SeatIndex != unit.Owner.SeatIndex) continue;
                        row.ReclaimSpike.Record(tick, amount, target.Pose.Position);
                        break;
                    }
                }
                wrecks[target.Entity] = wreck;
                if (wreck.MassValue <= 0) commands.DestroyEntity(target.Entity);
            }
        }

        private void PrepareOrders(SeatEconomy seat, Core.Faction faction, DynamicBuffer<WorkOrder> orders, ref UnitCatalogBlob catalog,
            ComponentLookup<Health> health, ComponentLookup<UniversalFactoryState> factories,
            ComponentLookup<WarGateState> gates, ref MapBlueprintBlob map)
        {
            requests.ResizeUninitialized(orders.Length);
            for (int i = 0; i < orders.Length; i++)
            {
                requests[i] = default;
                var order = orders[i];
                if (order.SeatIndex != seat.SeatIndex || order.Status != WorkStatus.Active) continue;
                var request = new Request { Position = order.Position };
                if (order.Kind == WorkKind.Repair)
                {
                    if (!byId.TryGetValue(order.TargetId, out int index) || !BelongsTo(participants[index], seat.SeatIndex))
                    {
                        order.Status = WorkStatus.Canceled;
                        orders[i] = order;
                        continue;
                    }
                    bool duplicate = false;
                    for (int j = 0; j < i; j++)
                    {
                        var earlier = orders[j];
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
                    if (target.Definition.Identity.UnitId == 301)
                    {
                        order.Status = WorkStatus.Canceled;
                        orders[i] = order;
                        continue;
                    }
                    request.Target = target.Entity;
                    request.Position = target.Pose.Position;
                    request.Definition = target.Definition;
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
                    foreach (var anchor in participants)
                        if (BelongsTo(anchor,seat.SeatIndex) && !anchor.Connection.Disconnected &&
                            LatticeNetwork.Backbone(anchor.Definition.Identity.NodeKind) &&
                            LatticeNetwork.CanLink(ref map,anchor.Pose.Position,order.Position))
                        { anchored = true; break; }
                    if (!anchored || identity.IsCommandCore || identity.NodeKind == LatticeNodeKind.SubCore ||
                        !DomainMovement.CanPlace(ref map,order.Position,request.Definition.ChassisRadius,identity,out _) ||
                        Occupied(request.Definition,order.Position))
                    {
                        if (order.Progress == 0) order.Status = WorkStatus.Canceled;
                        orders[i] = order;
                        continue;
                    }
                }
                request.Valid = true;
                requests[i] = request;
            }
            foreach (var unit in participants)
            {
                var profile = unit.Definition.Economy;
                if (!BelongsTo(unit, seat.SeatIndex) || unit.Connection.Disconnected || profile.BuildPower <= 0 || unit.Assignment.OrderId == 0) continue;
                int i = FindOrder(orders, unit.Assignment.OrderId);
                if (i < 0) continue;
                var request = requests[i];
                if (request.Subnet != 0 && unit.Definition.Identity.IsStructure) continue;
                if (!request.Valid || math.distancesq(unit.Pose.Position, request.Position) > profile.WorkRange * profile.WorkRange)
                    continue;
                if (orders[i].Kind == WorkKind.Production && unit.Definition.Identity.IsUniversalFactory &&
                    factories.TryGetComponent(unit.Entity, out var factory) && factory.ActiveModule != FactoryModuleKind.None &&
                    (!UniversalFactoryMath.ModuleMatchesDomain(factory.ActiveModule, request.Definition.Identity.Domain) ||
                    request.Definition.Identity.Tier > factory.BaseTier)) continue;
                if (request.Definition.Identity.IsSiphonCyst)
                {
                    if (unit.Definition.Identity.UnitId != 301) continue;
                    if (request.CystParentId == 0) request.CystParentId = unit.Id;
                }
                if (request.BuilderId == 0) request.BuilderId = unit.Id;
                request.Power += profile.BuildPower;
                requests[i] = request;
            }
            for (int i = 0; i < orders.Length; i++)
            {
                var request = requests[i];
                if (!request.Valid) continue;
                if (request.Subnet != 0)
                {
                    float pool = 0;
                    foreach (var member in participants)
                    {
                        if (!BelongsTo(member,seat.SeatIndex) || member.Connection.Disconnected ||
                            member.Connection.SubnetId != request.Subnet || member.Assignment.WreckId != 0) continue;
                        int assigned = FindOrder(orders, member.Assignment.OrderId);
                        if (assigned >= 0 && orders[assigned].Status == WorkStatus.Active &&
                            (orders[assigned].Kind == WorkKind.Construction || orders[assigned].Kind == WorkKind.Repair)) continue;
                        pool += member.Definition.Economy.BuildPower;
                    }
                    int count = 0;
                    foreach (var peer in requests)
                        if (peer.Valid && peer.Subnet == request.Subnet) count++;
                    request.Power = (pool/count + request.Power) * LatticeNetwork.Efficiency(request.Hops);
                }
                var stats = request.Definition.Combat;
                float remaining = orders[i].Kind == WorkKind.Repair
                    ? math.saturate(1 - health[request.Target].Current / stats.MaxHealth)
                    : 1 - orders[i].Progress;
                request.Progress = math.min(remaining, request.Power * Step / stats.BuildTime);
                request.Mass = request.Progress * stats.MassCost;
                request.Energy = seat.UsesEnergy ? request.Progress * stats.EnergyCost : 0;
                requests[i] = request;
            }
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
                int rank = (int)order.UpgradeTier;
                if (rank != (int)gate.Tier + 1 || rank > (int)TechTier.Experimental)
                {
                    order.Status = WorkStatus.Canceled;
                    return false;
                }
                request.Definition = producer.Definition;
                request.Definition.Combat.BuildTime = 6*rank;
                request.Definition.Combat.MassCost = 35*rank*rank;
                request.Definition.Combat.EnergyCost = 120*rank*rank;
            }
            else if (!catalog.TryGetById(order.UnitId,out request.Definition) ||
                request.Definition.Identity.Faction != Faction.Lattice || request.Definition.Identity.IsStructure ||
                request.Definition.Identity.Tier > gate.Tier ||
                math.distance(producer.Pose.Position,order.Position) > producer.Definition.Economy.WorkRange ||
                !DomainMovement.CanPlace(ref map,order.Position,request.Definition.ChassisRadius,request.Definition.Identity,out _))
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

        private bool Occupied(UnitDefinitionBlob definition, float2 position)
        {
            foreach (var unit in participants)
                if (unit.Alive && DomainMovement.SharesMovementPlane(unit.Definition.Identity.Domain,definition.Identity.Domain) &&
                    Overlaps(position, definition.ChassisRadius,unit.Pose.Position,unit.Definition.ChassisRadius)) return true;
            return false;
        }

        private static int FindOrder(DynamicBuffer<WorkOrder> orders, uint id)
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
                var order = orders[i];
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
                orders[i] = order;
            }

            seat.MassDemand = (powered > 0 ? totalMass : massOnly) / Step;
            seat.MassThrottle = powered > 0 ? throttle : tailThrottle;
            seat.EnergyDemand = powered > 0 ? energy / Step : 0;
            seat.EnergyPoweredSeconds = seat.UsesEnergy ? powered * Step : 0;
            seat.EnergySpent = energy * powered;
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
            ComponentLookup<EnergyShield> shields)
        {
            foreach (var unit in participants)
            {
                if (!BelongsTo(unit, seat.SeatIndex) || !consumers.TryGetComponent(unit.Entity, out var consumer)) continue;
                consumer.Stalled = !unit.Connection.Disconnected && !consumer.Paused && seat.EnergyStalled;
                consumer.PoweredSeconds = unit.Connection.Disconnected || consumer.Paused ? 0 : seat.EnergyPoweredSeconds;
                consumers[unit.Entity] = consumer;
                if (!shields.TryGetComponent(unit.Entity, out var shield)) continue;

                bool cooling = tick < shield.CooldownEndTick;
                if (!cooling && consumer.PoweredSeconds > 0)
                    shield.Current = math.min(shield.Max, shield.Current + shield.RechargeRate * consumer.PoweredSeconds);
                shield.PoweredSeconds = !cooling && shield.Current > 0 ? consumer.PoweredSeconds : 0;
                shield.Mode = unit.Connection.Disconnected || consumer.Paused ? ShieldMode.Offline
                    : consumer.Stalled ? ShieldMode.EnergyStalled
                    : cooling || shield.Current <= 0 ? ShieldMode.Collapsed : ShieldMode.Active;
                shields[unit.Entity] = shield;
            }
        }

        private void FinishOrders(byte seat, ref MapBlueprintBlob map, DynamicBuffer<WorkOrder> orders,
            EntityCommandBuffer commands, DynamicBuffer<SeatState> seats, int seatSlot, ref MatchState match, ComponentLookup<WarGateState> gates,
            DynamicBuffer<SeatLedger> ledger, DynamicBuffer<DoctrineOutcome> outcomes)
        {
            for (int i = 0; i < orders.Length; i++)
            {
                var order = orders[i];
                var request = requests[i];
                if (!request.Valid || order.Kind == WorkKind.Repair || order.Status != WorkStatus.Active || order.Progress < 1)
                    continue;
                if (order.Kind == WorkKind.GateUpgrade)
                {
                    gates[request.Target] = new WarGateState { Tier = order.UpgradeTier };
                    order.Status = WorkStatus.Complete;
                    orders[i] = order;
                    continue;
                }
                float radius = request.Definition.ChassisRadius;
                if (!DomainMovement.CanPlace(ref map, order.Position, radius, request.Definition.Identity,
                    out float elevation)) continue;
                if (Occupied(request.Definition,order.Position)) continue;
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
                var pose = new UnitPose { Position = order.Position, Elevation = elevation };
                SimulationUnitFactory.Create(commands, request.Definition, pose,
                    new UnitSeatTeam { SeatIndex = seat, TeamIndex = owner.TeamIndex }, ++match.NextSimId, cyst: cyst);
                SeatLedger.RecordBuilt(ledger, seat, request.Definition.Identity);
                if (outcomes.IsCreated && order.Kind == WorkKind.Production && SeatLedger.IsExperimental(request.Definition.Identity))
                    outcomes.Add(new DoctrineOutcome { Kind = DoctrineOutcomeKind.ExperimentalCompleted, Seat = seat,
                        Actor = order.ProducerId != 0 ? order.ProducerId : request.BuilderId,
                        Product = request.Definition.Identity.UnitId, Position = pose.Position });
                participants.Add(new Participant { Alive = true, Pose = pose, Definition = request.Definition,
                    Owner = new UnitSeatTeam { SeatIndex = byte.MaxValue } });
                if (request.Definition.Identity.IsCommandCore)
                {
                    owner.LiveCores++;
                    seats[seatSlot] = owner;
                }
                order.Status = WorkStatus.Complete;
                orders[i] = order;
            }
        }

        private static bool Overlaps(float2 a, float ar, float2 b, float br) =>
            math.distancesq(a, b) < (ar + br) * (ar + br);
    }
}

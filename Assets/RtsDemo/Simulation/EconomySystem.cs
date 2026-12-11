using System;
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
            public int CompareTo(Participant other) => Id.CompareTo(other.Id);
        }

        private struct Request
        {
            public Entity Target;
            public UnitDefinitionBlob Definition;
            public float2 Position;
            public float Power, Progress, Mass, Energy;
            public bool Valid;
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

        [BurstCompile]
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
            var health = SystemAPI.GetComponentLookup<Health>();
            var wrecks = SystemAPI.GetComponentLookup<Wreckage>();
            var assignments = SystemAPI.GetComponentLookup<WorkAssignment>(true);
            var consumers = SystemAPI.GetComponentLookup<EnergyConsumer>();
            var shields = SystemAPI.GetComponentLookup<EnergyShield>();

            participants.Clear();
            foreach (var (id, pose, entity) in SystemAPI.Query<RefRO<SimId>, RefRO<UnitPose>>().WithEntityAccess())
            {
                bool alive = health.TryGetComponent(entity, out var hp) && hp.Current > 0;
                if (!alive && !wrecks.HasComponent(entity)) continue;
                participants.Add(new Participant
                {
                    Id = id.ValueRO.Value, Entity = entity, Pose = pose.ValueRO, Alive = alive,
                    Owner = alive ? SystemAPI.GetComponent<UnitSeatTeam>(entity) : default,
                    Definition = alive ? catalog.Value.GetByIndex(SystemAPI.GetComponent<UnitIdentity>(entity).CatalogIndex) : default,
                    Assignment = assignments.TryGetComponent(entity, out var work) ? work : default
                });
            }
            participants.AsArray().Sort();
            orders.AsNativeArray().Sort();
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
            Reclaim(wrecks, commands, ref reclaimedBySeat);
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
                    if (profile.ExtractionRate > 0 &&
                        depositClaims.TryGetValue((int2)math.floor(unit.Pose.Position / map.CellSize), out int claimant) &&
                        claimant == j)
                        seat.MassGeneration += profile.ExtractionRate;
                    if (!seat.UsesEnergy) continue;
                    seat.EnergyStorageCap += profile.EnergyStorage;
                    seat.EnergyGeneration += profile.EnergyGeneration;
                    if (consumers.TryGetComponent(unit.Entity, out var consumer) && !consumer.Paused)
                        upkeep += profile.EnergyUpkeep;
                }

                float reclaimed = reclaimedBySeat[seat.SeatIndex];
                seat.TotalMassReclaimed += reclaimed;
                seat.TotalMassGenerated += seat.MassGeneration * Step;
                seat.TotalEnergyGenerated += seat.EnergyGeneration * Step;
                float mass = seat.MassStored + seat.MassGeneration * Step + reclaimed;

                PrepareOrders(seat, seats[i].Faction, orders, ref catalog.Value, health);
                Settle(ref seat, upkeep, mass, orders, health);
                PublishPower(seat, match.Tick + 1, consumers, shields);
                FinishOrders(seat.SeatIndex, ref map, orders, commands, seats, i, ref match);
                economy[i] = seat;
            }

            SystemAPI.SetSingleton(match);
            if (!commands.IsEmpty) commands.Playback(manager);
        }

        private static bool BelongsTo(Participant unit, byte seat) => unit.Alive && unit.Owner.SeatIndex == seat;

        private void Reclaim(ComponentLookup<Wreckage> wrecks, EntityCommandBuffer commands,
            ref FixedList64Bytes<float> reclaimedBySeat)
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
                wrecks[target.Entity] = wreck;
                if (wreck.MassValue <= 0) commands.DestroyEntity(target.Entity);
            }
        }

        private void PrepareOrders(SeatEconomy seat, Core.Faction faction, DynamicBuffer<WorkOrder> orders, ref UnitCatalogBlob catalog,
            ComponentLookup<Health> health)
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
                    request.Target = target.Entity;
                    request.Position = target.Pose.Position;
                    request.Definition = target.Definition;
                }
                else if (!catalog.TryGetById(order.UnitId, out request.Definition) ||
                    request.Definition.Identity.Faction != faction ||
                    request.Definition.Identity.IsStructure != (order.Kind == WorkKind.Construction))
                {
                    order.Status = WorkStatus.Canceled;
                    orders[i] = order;
                    continue;
                }
                request.Valid = true;
                requests[i] = request;
            }
            foreach (var unit in participants)
            {
                var profile = unit.Definition.Economy;
                if (!BelongsTo(unit, seat.SeatIndex) || profile.BuildPower <= 0 || unit.Assignment.OrderId == 0) continue;
                int i = FindOrder(orders, unit.Assignment.OrderId);
                if (i < 0) continue;
                var request = requests[i];
                if (!request.Valid || math.distancesq(unit.Pose.Position, request.Position) > profile.WorkRange * profile.WorkRange)
                    continue;
                request.Power += profile.BuildPower;
                requests[i] = request;
            }
            for (int i = 0; i < orders.Length; i++)
            {
                var request = requests[i];
                if (!request.Valid) continue;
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
            if (seat.EnergyStalled) seat.EnergyStallTicks++;
        }

        private static float Throttle(float available, float demand) => demand > 0 ? math.saturate(available / demand) : 1;

        private void PublishPower(SeatEconomy seat, uint tick, ComponentLookup<EnergyConsumer> consumers,
            ComponentLookup<EnergyShield> shields)
        {
            foreach (var unit in participants)
            {
                if (!BelongsTo(unit, seat.SeatIndex) || !consumers.TryGetComponent(unit.Entity, out var consumer)) continue;
                consumer.Stalled = !consumer.Paused && seat.EnergyStalled;
                consumer.PoweredSeconds = consumer.Paused ? 0 : seat.EnergyPoweredSeconds;
                consumers[unit.Entity] = consumer;
                if (!shields.TryGetComponent(unit.Entity, out var shield)) continue;

                bool cooling = tick < shield.CooldownEndTick;
                if (!cooling && consumer.PoweredSeconds > 0)
                    shield.Current = math.min(shield.Max, shield.Current + shield.RechargeRate * consumer.PoweredSeconds);
                shield.PoweredSeconds = !cooling && shield.Current > 0 ? consumer.PoweredSeconds : 0;
                shield.Mode = consumer.Paused ? ShieldMode.Offline
                    : consumer.Stalled ? ShieldMode.EnergyStalled
                    : cooling || shield.Current <= 0 ? ShieldMode.Collapsed : ShieldMode.Active;
                shields[unit.Entity] = shield;
            }
        }

        private void FinishOrders(byte seat, ref MapBlueprintBlob map, DynamicBuffer<WorkOrder> orders,
            EntityCommandBuffer commands, DynamicBuffer<SeatState> seats, int seatSlot, ref MatchState match)
        {
            for (int i = 0; i < orders.Length; i++)
            {
                var order = orders[i];
                var request = requests[i];
                if (!request.Valid || order.Kind == WorkKind.Repair || order.Status != WorkStatus.Active || order.Progress < 1)
                    continue;
                float radius = request.Definition.ChassisRadius;
                if (!DomainMovement.Clear(ref map, order.Position, order.Position, radius,request.Definition.Identity.Domain)) continue;
                if (!DomainMovement.TryGetElevation(ref map,order.Position,request.Definition.Identity.Domain,out float elevation)) continue;
                bool blocked = false;
                foreach (var unit in participants)
                    if (unit.Alive && DomainMovement.SharesMovementPlane(unit.Definition.Identity.Domain,request.Definition.Identity.Domain) && Overlaps(order.Position, radius, unit.Pose.Position, unit.Definition.ChassisRadius))
                    {
                        blocked = true;
                        break;
                    }
                if (blocked) continue;
                var owner = seats[seatSlot];
                var pose = new UnitPose { Position = order.Position, Elevation = elevation };
                SimulationUnitFactory.Create(commands, request.Definition, pose,
                    new UnitSeatTeam { SeatIndex = seat, TeamIndex = owner.TeamIndex }, ++match.NextSimId);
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

using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasElasticTeacher
    {
        static readonly int[] DropRings = { 2, 3, 4, 1, 5, 6, 0 };

        internal static void Run(DoctrineContext c, HashSet<uint> busy, bool canProduce)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.ElasticTeacher);
            RunColossusProduction(c, busy, canProduce);
            RunAirTransports(c);
            RunAircraftCarriers(c);
            RunMissileSilos(c, canProduce);
        }

        internal static HashSet<uint> CollectContainerReserved(DoctrineContext c)
        {
            if (c.Seat.Faction != Faction.Atlas) return null;
            HashSet<uint> reserved = null;
            byte seat = c.Seat.SeatIndex;

            var transportCommands = c.Manager.GetBuffer<AtlasTransportCommand>(c.Match, true);
            for (int i = 0; i < transportCommands.Length; i++)
            {
                var cmd = transportCommands[i];
                if (cmd.SeatIndex == seat && cmd.Kind == AtlasTransportCommandKind.Load && cmd.PassengerSimId != 0)
                    (reserved ??= new HashSet<uint>()).Add(cmd.PassengerSimId);
            }

            var carrierCommands = c.Manager.GetBuffer<AtlasCarrierCommand>(c.Match, true);
            for (int i = 0; i < carrierCommands.Length; i++)
            {
                var cmd = carrierCommands[i];
                if (cmd.SeatIndex != seat || cmd.Kind != AtlasCarrierCommandKind.RequestDock || cmd.AircraftSimId == 0)
                    continue;
                reserved ??= new HashSet<uint>();
                reserved.Add(cmd.AircraftSimId);
                reserved.Add(cmd.CarrierSimId);
            }

            foreach (var unit in c.Allies)
            {
                if (unit.Seat != seat || unit.IsSite || unit.Health <= 0) continue;
                ushort id = unit.Definition.Identity.UnitId;
                if (AtlasContainerRules.IsAirTransport(id) &&
                    c.Manager.HasComponent<AtlasTransportState>(unit.Entity) &&
                    c.Manager.HasBuffer<AtlasTransportTaskEntry>(unit.Entity))
                {
                    if (c.Manager.GetComponentData<AtlasTransportState>(unit.Entity).Mode != AtlasTransportMode.Load)
                        continue;
                    var entries = c.Manager.GetBuffer<AtlasTransportTaskEntry>(unit.Entity, true);
                    for (int i = 0; i < entries.Length; i++)
                        (reserved ??= new HashSet<uint>()).Add(entries[i].PassengerSimId);
                }
                else if (AtlasContainerRules.IsAircraftCarrier(id) &&
                    c.Manager.HasComponent<AtlasCarrierState>(unit.Entity) &&
                    c.Manager.HasBuffer<AtlasCarrierQueueEntry>(unit.Entity))
                {
                    var state = c.Manager.GetComponentData<AtlasCarrierState>(unit.Entity);
                    var queue = c.Manager.GetBuffer<AtlasCarrierQueueEntry>(unit.Entity, true);
                    if (state.Phase == AtlasCarrierPhase.Landing && state.ActiveAircraftSimId != 0)
                    {
                        reserved ??= new HashSet<uint>();
                        reserved.Add(state.ActiveAircraftSimId);
                        reserved.Add(unit.Id);
                    }
                    if (queue.Length == 0) continue;
                    reserved ??= new HashSet<uint>();
                    reserved.Add(unit.Id);
                    for (int i = 0; i < queue.Length; i++)
                        reserved.Add(queue[i].AircraftSimId);
                }
            }
            return reserved;
        }

        static void RunColossusProduction(DoctrineContext c, HashSet<uint> busy, bool canProduce)
        {
            var e = c.Observation.Economy;
            if (!canProduce || e.MassStalled || e.EnergyStalled) return;
            bool hasPowerHeadroom = e.EnergyStored >= 240f || e.EnergyGeneration >= e.EnergyDemand + 60f;
            bool hasMassHeadroom = e.MassStored >= 60f || e.MassGeneration > e.MassDemand;
            if (!hasPowerHeadroom || !hasMassHeadroom) return;

            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.IsSite || unit.Health <= 0 ||
                    unit.Definition.Identity.UnitId != AtlasColossusFactory.UnitId ||
                    busy.Contains(unit.Id) || c.Manager.HasComponent<FactoryEgress>(unit.Entity))
                    continue;
                if (!AtlasColossusFactory.IsMobileFactory(unit.Definition.Identity, unit.IsSite)) continue;
                if (AtlasColossusFactory.IsWading(ref c.Map.Value, unit.Definition, unit.Pose)) continue;
                if (HasPendingColossusWork(c, unit)) continue;

                bool preferMainBattleTank = e.MassStored >= 300f &&
                    (e.EnergyStored >= 900f || e.EnergyGeneration >= e.EnergyDemand + 120f);
                ushort first = preferMainBattleTank ? (ushort)102 : (ushort)111;
                ushort fallback = preferMainBattleTank ? (ushort)111 : (ushort)0;

                if (!TryStartColossusOrder(c, unit, first, busy) && fallback != 0)
                    TryStartColossusOrder(c, unit, fallback, busy);
            }
        }

        static bool HasPendingColossusWork(DoctrineContext c, FriendlyUnit colossus)
        {
            if (DoctrinePlanning.Active(c, colossus, out _)) return true;
            var retools = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true);
            for (int i = 0; i < retools.Length; i++)
                if (retools[i].FactorySimId == colossus.Id) return true;
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
            c.Orders.Refresh(orders);
            foreach (int index in c.Orders.Active)
            {
                var job = orders[index];
                if (job.SeatIndex == colossus.Seat && job.ProducerId == colossus.Id &&
                    job.Kind == WorkKind.Production && job.Status <= WorkStatus.Paused)
                    return true;
            }
            return false;
        }

        static bool TryStartColossusOrder(DoctrineContext c, FriendlyUnit colossus, ushort unitId, HashSet<uint> busy)
        {
            if (!AtlasColossusFactory.CanProduce(unitId) ||
                !c.Catalog.Value.TryGetById(unitId, out var product) ||
                !AtlasColossusFactory.CanStart(ref c.Map.Value, colossus.Definition, colossus.Pose, product))
                return false;
            float2 rally = AtlasColossusFactory.BayExit(colossus.Pose, product.ChassisRadius);
            c.Commands.Work(colossus, WorkKind.Production, product, rally);
            if (c.Assignment(colossus).OrderId == 0) return false;
            busy.Add(colossus.Id);
            return true;
        }

        static void RunAirTransports(DoctrineContext c)
        {
            byte seat = c.Seat.SeatIndex;
            bool hasTransport = false;
            HashSet<uint> pendingTransports = null;
            HashSet<uint> reservedPassengers = null;

            foreach (var unit in c.Allies)
            {
                if (unit.Seat != seat || unit.IsSite || unit.Health <= 0 ||
                    !AtlasContainerRules.IsAirTransport(unit.Definition.Identity.UnitId) ||
                    !c.Manager.HasComponent<AtlasTransportState>(unit.Entity))
                    continue;
                hasTransport = true;
                var state = c.Manager.GetComponentData<AtlasTransportState>(unit.Entity);
                if (state.Mode == AtlasTransportMode.Load && c.Manager.HasBuffer<AtlasTransportTaskEntry>(unit.Entity))
                {
                    var entries = c.Manager.GetBuffer<AtlasTransportTaskEntry>(unit.Entity, true);
                    for (int i = 0; i < entries.Length; i++)
                        (reservedPassengers ??= new HashSet<uint>()).Add(entries[i].PassengerSimId);
                }
            }
            if (!hasTransport) return;

            var commands = c.Manager.GetBuffer<AtlasTransportCommand>(c.Match, true);
            for (int i = 0; i < commands.Length; i++)
            {
                var cmd = commands[i];
                if (cmd.SeatIndex != seat || cmd.Kind == AtlasTransportCommandKind.None) continue;
                (pendingTransports ??= new HashSet<uint>()).Add(cmd.TransportSimId);
                if (cmd.Kind == AtlasTransportCommandKind.Load && cmd.PassengerSimId != 0)
                    (reservedPassengers ??= new HashSet<uint>()).Add(cmd.PassengerSimId);
            }

            foreach (var transport in c.Allies)
            {
                if (transport.Seat != seat || transport.IsSite || transport.Health <= 0 ||
                    !AtlasContainerRules.IsAirTransport(transport.Definition.Identity.UnitId) ||
                    c.Manager.HasComponent<FactoryEgress>(transport.Entity) ||
                    pendingTransports != null && pendingTransports.Contains(transport.Id) ||
                    !c.Manager.HasComponent<AtlasTransportState>(transport.Entity) ||
                    !c.Manager.HasBuffer<EmbarkedPassenger>(transport.Entity))
                    continue;

                var state = c.Manager.GetComponentData<AtlasTransportState>(transport.Entity);
                if (state.Mode != AtlasTransportMode.Idle || state.Phase != AtlasTransportPhase.None) continue;

                var manifest = c.Manager.GetBuffer<EmbarkedPassenger>(transport.Entity, true);
                bool hasContact = TrySelectEnemyDryLandTarget(c, transport.Pose.Position, out var targetPos);

                if (manifest.Length > 0)
                {
                    UnitDefinitionBlob sampleDef = default;
                    var sampleEntity = manifest[0].PassengerEntity;
                    if (c.Manager.Exists(sampleEntity) && c.Manager.HasComponent<UnitIdentity>(sampleEntity))
                        sampleDef = c.Catalog.Value.GetByIndex(c.Manager.GetComponentData<UnitIdentity>(sampleEntity).CatalogIndex);

                    if (!hasContact && !TrySelectEnemyHalfDryLandFallback(c, out targetPos)) continue;
                    if (!TrySelectDryDropPoint(c, transport, sampleDef, targetPos, out var dropPoint)) continue;
                    c.Commands.RequestTransport(transport, AtlasTransportCommandKind.Unload, dropPoint,
                        allowRelocate: true);
                    continue;
                }

                if (!hasContact) continue;
                int capacity = AtlasContainerRules.CapacityOf(transport.Definition.Identity.UnitId);
                int2 targetCell = c.Cell(targetPos);
                FriendlyUnit best = default;
                float bestDistSq = float.PositiveInfinity;
                foreach (var passenger in c.Allies)
                {
                    if (passenger.Seat != seat || passenger.IsSite || passenger.Health <= 0 ||
                        passenger.Id == transport.Id ||
                        AtlasBuilding.IsEngineer(passenger.Definition.Identity.UnitId) ||
                        reservedPassengers != null && reservedPassengers.Contains(passenger.Id) ||
                        c.Manager.HasComponent<FactoryEgress>(passenger.Entity) ||
                        c.Manager.HasComponent<EmbarkedState>(passenger.Entity))
                        continue;
                    if (!AtlasContainerRules.CanEmbarkTransport(transport.Definition.Identity, transport.Seat,
                        passenger.Definition.Identity, passenger.Seat, passenger.Health > 0, passenger.IsSite,
                        false, false))
                        continue;
                    byte weight = AtlasContainerRules.SlotWeightOf(passenger.Definition.Identity.Tier);
                    if (weight == 0 || weight > capacity) continue;
                    if (!MapQuery.TryGetElevationTier(ref c.Map.Value, c.Cell(passenger.Pose.Position), out var tier) ||
                        tier < ElevationTier.Plains)
                        continue;
                    if (c.Routes.CanReach(c, passenger, targetCell)) continue;
                    float distSq = math.distancesq(transport.Pose.Position, passenger.Pose.Position);
                    if (distSq >= bestDistSq) continue;
                    bestDistSq = distSq;
                    best = passenger;
                }

                if (best.Id == 0) continue;
                if (c.Manager.GetComponentData<LandOrder>(best.Entity).HasGoal)
                    c.Manager.SetComponentData(best.Entity, default(LandOrder));
                float handoverRadius = AtlasContainerRules.HandoverRadiusOf(transport.Definition.Identity.UnitId);
                float2 toTransport = transport.Pose.Position - best.Pose.Position;
                float dist = math.length(toTransport);
                float preferredOffset = math.min(handoverRadius * 0.7f, 2f);
                float2 loadPoint = dist >= 1.5f && dist <= handoverRadius
                    ? transport.Pose.Position
                    : best.Pose.Position + math.normalizesafe(toTransport, new float2(-1f, 0f)) * preferredOffset;
                c.Commands.RequestTransport(transport, AtlasTransportCommandKind.Load, loadPoint, best.Id);
                (reservedPassengers ??= new HashSet<uint>()).Add(best.Id);
            }
        }

        static bool TrySelectEnemyDryLandTarget(DoctrineContext c, float2 origin, out float2 targetPos)
        {
            targetPos = default;
            int bestPriority = int.MaxValue;
            float bestDistSq = float.PositiveInfinity;
            foreach (var contact in c.Observation.Contacts)
            {
                var mask = contact.Echo.Mask;
                if ((mask & (IntelMask.Optical | IntelMask.Radar)) == 0) continue;
                bool optical = (mask & IntelMask.Optical) != 0;
                if (optical && (contact.Health <= 0 || contact.Domain is CombatDomain.Air or CombatDomain.Submerged))
                    continue;
                if (contact.Terrain < ElevationTier.Plains) continue;
                int priority = optical ? (contact.Core ? 0 : contact.Structure ? 1 : 2) : 3;
                float distSq = math.distancesq(origin, contact.Echo.Position);
                if (priority > bestPriority || priority == bestPriority && distSq >= bestDistSq) continue;
                bestPriority = priority;
                bestDistSq = distSq;
                targetPos = contact.Echo.Position;
            }
            return bestPriority != int.MaxValue;
        }

        static bool TrySelectEnemyHalfDryLandFallback(DoctrineContext c, out float2 targetPos)
        {
            ref var map = ref c.Map.Value;
            int2 home = c.Observation.Home;
            int2 opposite = MapSymmetryTransform.Apply(map.Symmetry, map.Size, home);
            bool EnemyHalf(int2 cell) =>
                math.distancesq((float2)cell, opposite) < math.distancesq((float2)cell, home);
            static bool IsDry(ref MapBlueprintBlob blueprint, int2 cell) =>
                MapQuery.TryGetElevationTier(ref blueprint, cell, out var tier) && tier >= ElevationTier.Plains;

            float bestDistSq = float.PositiveInfinity;
            int2 bestCell = default;

            for (int i = 0; i < map.PossibleStarts.Length; i++)
            {
                var center = (map.PossibleStarts[i].Min + map.PossibleStarts[i].Max) / 2;
                if (!EnemyHalf(center) || !IsDry(ref map, center)) continue;
                float d = math.distancesq((float2)center, opposite);
                if (d >= bestDistSq) continue;
                bestDistSq = d;
                bestCell = center;
            }
            if (math.isfinite(bestDistSq))
            {
                targetPos = c.Center(bestCell);
                return true;
            }

            foreach (var deposit in c.Observation.Deposits)
            {
                if (!EnemyHalf(deposit) || !IsDry(ref map, deposit)) continue;
                float d = math.distancesq((float2)deposit, opposite);
                if (d >= bestDistSq) continue;
                bestDistSq = d;
                bestCell = deposit;
            }
            if (math.isfinite(bestDistSq))
            {
                targetPos = c.Center(bestCell);
                return true;
            }

            for (int y = 0; y < map.Size.y; y++)
            for (int x = 0; x < map.Size.x; x++)
            {
                var cell = new int2(x, y);
                if (!EnemyHalf(cell) || !IsDry(ref map, cell)) continue;
                float d = math.distancesq((float2)cell, opposite);
                if (d >= bestDistSq) continue;
                bestDistSq = d;
                bestCell = cell;
            }
            if (!math.isfinite(bestDistSq))
            {
                targetPos = default;
                return false;
            }
            targetPos = c.Center(bestCell);
            return true;
        }

        static bool TrySelectDryDropPoint(DoctrineContext c, FriendlyUnit transport, in UnitDefinitionBlob sampleDef,
            float2 goalPos, out float2 dropPoint)
        {
            ref var map = ref c.Map.Value;
            int2 goalCell = c.Cell(goalPos);
            dropPoint = default;

            foreach (int ring in DropRings)
            {
                float bestDistSq = float.PositiveInfinity;
                float2 bestPoint = default;
                for (int dy = -ring; dy <= ring; dy++)
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (math.max(math.abs(dx), math.abs(dy)) != ring) continue;
                    var cell = goalCell + new int2(dx, dy);
                    if (cell.x < 0 || cell.y < 0 || cell.x >= map.Size.x || cell.y >= map.Size.y) continue;
                    if (c.Structures.Contains(cell)) continue;
                    if (!MapQuery.TryGetElevationTier(ref map, cell, out var tier) || tier < ElevationTier.Plains)
                        continue;

                    bool hasExit = false;
                    for (int d = 0; d < 4; d++)
                    {
                        var neighbor = cell + TraversalCell.Direction(d);
                        if (MapQuery.TryGetElevationTier(ref map, neighbor, out var nt) &&
                            nt >= ElevationTier.Plains && MapQuery.CanTraverse(ref map, cell, neighbor))
                        {
                            hasExit = true;
                            break;
                        }
                    }
                    if (!hasExit) continue;

                    float2 point = c.Center(cell);
                    if (!UnitPlacement.At(ref map, transport.Definition, point).Allowed) continue;
                    if (sampleDef.Identity.UnitId != 0)
                    {
                        var site = UnitPlacement.At(ref map, sampleDef, point);
                        if (!site.Allowed || site.TerrainY < map.WaterY || !c.Free(sampleDef, point)) continue;
                    }

                    float distSq = math.distancesq(transport.Pose.Position, point);
                    if (distSq >= bestDistSq) continue;
                    bestDistSq = distSq;
                    bestPoint = point;
                }

                if (math.isfinite(bestDistSq))
                {
                    dropPoint = bestPoint;
                    return true;
                }
            }
            return false;
        }

        static void RunAircraftCarriers(DoctrineContext c)
        {
            byte seat = c.Seat.SeatIndex;
            bool hasCarrier = false;
            HashSet<uint> claimedAircraft = null;
            Dictionary<uint, int> pendingCarrierWeight = null;

            foreach (var unit in c.Allies)
            {
                if (unit.Seat != seat || unit.IsSite || unit.Health <= 0 ||
                    !AtlasContainerRules.IsAircraftCarrier(unit.Definition.Identity.UnitId) ||
                    !c.Manager.HasComponent<AtlasCarrierState>(unit.Entity) ||
                    !c.Manager.HasBuffer<EmbarkedPassenger>(unit.Entity) ||
                    !c.Manager.HasBuffer<AtlasCarrierQueueEntry>(unit.Entity))
                    continue;
                hasCarrier = true;
                var state = c.Manager.GetComponentData<AtlasCarrierState>(unit.Entity);
                if (state.Phase == AtlasCarrierPhase.Landing && state.ActiveAircraftSimId != 0)
                    (claimedAircraft ??= new HashSet<uint>()).Add(state.ActiveAircraftSimId);
                var queue = c.Manager.GetBuffer<AtlasCarrierQueueEntry>(unit.Entity, true);
                for (int i = 0; i < queue.Length; i++)
                    (claimedAircraft ??= new HashSet<uint>()).Add(queue[i].AircraftSimId);
            }
            if (!hasCarrier) return;

            var commands = c.Manager.GetBuffer<AtlasCarrierCommand>(c.Match, true);
            for (int i = 0; i < commands.Length; i++)
            {
                var cmd = commands[i];
                if (cmd.SeatIndex != seat || cmd.Kind != AtlasCarrierCommandKind.RequestDock || cmd.AircraftSimId == 0)
                    continue;
                if (!(claimedAircraft ??= new HashSet<uint>()).Add(cmd.AircraftSimId)) continue;
                var plane = c.Allies.Find(u => u.Id == cmd.AircraftSimId && u.Seat == seat);
                if (plane.Id == 0) continue;
                byte weight = AtlasContainerRules.SlotWeightOf(plane.Definition.Identity.Tier);
                if (weight == 0) continue;
                pendingCarrierWeight ??= new Dictionary<uint, int>();
                pendingCarrierWeight.TryGetValue(cmd.CarrierSimId, out int existing);
                pendingCarrierWeight[cmd.CarrierSimId] = existing + weight;
            }

            foreach (var carrier in c.Allies)
            {
                if (carrier.Seat != seat || carrier.IsSite || carrier.Health <= 0 ||
                    !AtlasContainerRules.IsAircraftCarrier(carrier.Definition.Identity.UnitId) ||
                    c.Manager.HasComponent<FactoryEgress>(carrier.Entity) ||
                    !c.Manager.HasComponent<AtlasCarrierState>(carrier.Entity) ||
                    !c.Manager.HasBuffer<EmbarkedPassenger>(carrier.Entity) ||
                    !c.Manager.HasBuffer<AtlasCarrierQueueEntry>(carrier.Entity))
                    continue;

                int capacity = AtlasContainerRules.CapacityOf(carrier.Definition.Identity.UnitId);
                int used = AtlasContainerRules.UsedCapacity(c.Manager.GetBuffer<EmbarkedPassenger>(carrier.Entity, true));
                var state = c.Manager.GetComponentData<AtlasCarrierState>(carrier.Entity);
                var queue = c.Manager.GetBuffer<AtlasCarrierQueueEntry>(carrier.Entity, true);
                int queuedWeight = 0;
                bool activeInQueue = false;
                for (int i = 0; i < queue.Length; i++)
                {
                    queuedWeight += queue[i].SlotWeight;
                    if (queue[i].AircraftSimId == state.ActiveAircraftSimId) activeInQueue = true;
                }
                int reservedWeight = state.Phase == AtlasCarrierPhase.Landing && !activeInQueue ? state.ReservedWeight : 0;
                int pendingWeight = 0;
                pendingCarrierWeight?.TryGetValue(carrier.Id, out pendingWeight);
                int freeSlots = capacity - used - queuedWeight - reservedWeight - pendingWeight;
                if (freeSlots <= 0) continue;

                FriendlyUnit best = default;
                float bestDistSq = float.PositiveInfinity;
                foreach (var plane in c.Allies)
                {
                    if (plane.Seat != seat || plane.IsSite || plane.Health <= 0 ||
                        plane.Definition.Identity.Domain != CombatDomain.Air ||
                        AtlasContainerRules.IsAirTransport(plane.Definition.Identity.UnitId) ||
                        plane.Health >= plane.Definition.Combat.MaxHealth * 0.75f ||
                        claimedAircraft != null && claimedAircraft.Contains(plane.Id) ||
                        c.Manager.HasComponent<EmbarkedState>(plane.Entity) ||
                        c.Manager.HasComponent<FactoryEgress>(plane.Entity))
                        continue;
                    if (!AtlasContainerRules.CanDockCarrier(carrier.Definition.Identity, carrier.Seat,
                        plane.Definition.Identity, plane.Seat, plane.Health > 0, plane.IsSite, false, false,
                        true, plane.Health, plane.Definition.Combat.MaxHealth))
                        continue;
                    byte weight = AtlasContainerRules.SlotWeightOf(plane.Definition.Identity.Tier);
                    if (weight == 0 || weight > freeSlots) continue;
                    float distSq = math.distancesq(carrier.Pose.Position, plane.Pose.Position);
                    if (distSq >= bestDistSq) continue;
                    bestDistSq = distSq;
                    best = plane;
                }

                if (best.Id == 0) continue;
                c.Commands.RequestCarrierDock(carrier, best.Id);
                (claimedAircraft ??= new HashSet<uint>()).Add(best.Id);
            }
        }

        static void RunMissileSilos(DoctrineContext c, bool canProduce)
        {
            byte seat = c.Seat.SeatIndex;
            HashSet<uint> pendingSilos = null;
            var commands = c.Manager.GetBuffer<AtlasStrategicCommand>(c.Match, true);
            for (int i = 0; i < commands.Length; i++)
            {
                var cmd = commands[i];
                if (cmd.SeatIndex == seat && cmd.Kind != AtlasStrategicCommandKind.None)
                    (pendingSilos ??= new HashSet<uint>()).Add(cmd.ActorSimId);
            }

            var e = c.Observation.Economy;
            foreach (var silo in c.Allies)
            {
                ushort id = silo.Definition.Identity.UnitId;
                if (silo.Seat != seat || silo.IsSite || silo.Health <= 0 ||
                    !AtlasStrategicRules.IsMissileSilo(id) ||
                    pendingSilos != null && pendingSilos.Contains(silo.Id) ||
                    c.Manager.HasComponent<FactoryEgress>(silo.Entity) ||
                    !c.Manager.HasComponent<AtlasBuilding>(silo.Entity) ||
                    !c.Manager.GetComponentData<AtlasBuilding>(silo.Entity).IsDeployed ||
                    !c.Manager.HasComponent<AtlasMissileSiloState>(silo.Entity))
                    continue;

                var state = c.Manager.GetComponentData<AtlasMissileSiloState>(silo.Entity);
                bool consumerPaused = c.Manager.HasComponent<EnergyConsumer>(silo.Entity) &&
                    c.Manager.GetComponentData<EnergyConsumer>(silo.Entity).Paused;
                if (state.LoadedMissiles > 0)
                {
                    if (consumerPaused || e.EnergyStalled) continue;
                    if (!AtlasStrategicRules.TryGetLaunchProfile(id, out _, out float range, out _, out _, out _, out _))
                        continue;
                    if (TrySelectMissileTarget(c, silo.Pose.Position, range, out var target))
                        c.Commands.RequestStrategic(silo, AtlasStrategicCommandKind.LaunchMissile, target);
                    continue;
                }

                if (!canProduce || state.ProducingMissile && !state.Paused ||
                    consumerPaused || e.MassStalled || e.EnergyStalled)
                    continue;
                if (!AtlasStrategicRules.TryGetMissileProduction(id, out float massCost, out float energyCost, out float seconds) ||
                    seconds <= 0f)
                    continue;
                float energyRate = energyCost / seconds;
                float massRate = massCost / seconds;
                bool energyReady = e.EnergyGeneration > e.EnergyDemand &&
                    (e.EnergyGeneration >= e.EnergyDemand + energyRate || e.EnergyStored >= energyCost);
                bool massReady = e.MassStored >= massRate * 5f || e.MassGeneration >= e.MassDemand + massRate * 0.5f;
                if (!energyReady || !massReady) continue;
                c.Commands.RequestStrategic(silo, AtlasStrategicCommandKind.ProduceMissile);
            }
        }

        static bool TrySelectMissileTarget(DoctrineContext c, float2 origin, float range, out float2 targetPos)
        {
            targetPos = default;
            float rangeSq = range * range;
            int bestPriority = int.MaxValue;
            float bestDistSq = float.PositiveInfinity;
            foreach (var contact in c.Observation.Contacts)
            {
                var mask = contact.Echo.Mask;
                if ((mask & (IntelMask.Optical | IntelMask.Radar)) == 0) continue;
                bool optical = (mask & IntelMask.Optical) != 0;
                if (optical && (contact.Health <= 0 || contact.Domain is CombatDomain.Air or CombatDomain.Submerged))
                    continue;
                if (contact.Terrain < ElevationTier.Shallows) continue;
                float distSq = math.distancesq(origin, contact.Echo.Position);
                if (distSq > rangeSq) continue;
                if (!MapQuery.TryGetSurfaceHeight(ref c.Map.Value, contact.Echo.Position, out _)) continue;
                int priority = optical ? (contact.Core ? 0 : contact.Structure ? 1 : 2) : 3;
                if (priority > bestPriority || priority == bestPriority && distSq >= bestDistSq) continue;
                bestPriority = priority;
                bestDistSq = distSq;
                targetPos = contact.Echo.Position;
            }
            return bestPriority != int.MaxValue;
        }
    }
}

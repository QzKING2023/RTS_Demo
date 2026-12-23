using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.Simulation.AtlasContainerRules;
using Mode = RtsDemo.Simulation.AtlasTransportMode;
using Phase = RtsDemo.Simulation.AtlasTransportPhase;
using Command = RtsDemo.Simulation.AtlasTransportCommandKind;

namespace RtsDemo.Simulation
{
    public partial struct LandCombatSystem
    {
        // 接送产生的临时移动意图不写回 LandOrder，取消预约时也不会遗留旧路径。
        private struct TransportInstruction
        {
            public LandOrder Order;
            public bool Boarding, Hold;
        }

        private static LandOrder TransportGoal(float2 point, float size) => new()
        {
            HasGoal = true, HasDestination = true, Destination = point,
            GoalCell = (int2)math.floor(point / size)
        };

        private static bool Stationary(in Body unit) =>
            !unit.Weapon.HasPreviousPose || math.all(unit.Weapon.PreviousPosition == unit.Pose.Position);

        private static bool MovingAway(in Body unit, float2 center, float radius, float size) =>
            unit.Order.HasGoal && math.distancesq(OrderPoint(unit.Order, size), unit.Pose.Position) > 1e-6f &&
            math.distancesq(OrderPoint(unit.Order, size), center) > radius * radius;

        private void ProcessTransports(ref SystemState state, ref MapBlueprintBlob map, ref UnitCatalogBlob catalog,
            DynamicBuffer<AtlasTransportCommand> requests, DynamicBuffer<AtlasHandoverCommand> transfers,
            NativeHashMap<uint, TransportInstruction> instructions, uint tick)
        {
            var manager = state.EntityManager;
            using var hosts = new NativeList<uint>(Allocator.Temp);
            foreach (var (id, task) in SystemAPI.Query<RefRO<SimId>, RefRO<AtlasTransportState>>())
                if (requests.Length != 0 || task.ValueRO.Mode != Mode.Idle || task.ValueRO.Phase != Phase.None)
                    hosts.Add(id.ValueRO.Value);
            if (hosts.Length == 0) { requests.Clear(); return; }

            hosts.AsArray().Sort();
            requests.AsNativeArray().Sort();
            var seats = SystemAPI.GetSingletonBuffer<SeatState>(true);
            using var units = new NativeList<Body>(math.max(16, bodies.Length), Allocator.Temp);
            using var lookup = new NativeHashMap<uint, int>(math.max(16, bodies.Length), Allocator.Temp);
            using var aboard = new NativeHashMap<uint, uint>(16, Allocator.Temp);
            using var reserved = new NativeHashSet<uint>(16, Allocator.Temp);
            foreach (var (id, identity, hp, entity) in SystemAPI.Query<RefRO<SimId>, RefRO<UnitIdentity>, RefRO<Health>>().WithEntityAccess())
            {
                if (hp.ValueRO.Current <= 0) continue;
                var unit = new Body
                {
                    Id = id.ValueRO.Value, Entity = entity, Hp = hp.ValueRO.Current,
                    Def = catalog.GetByIndex(identity.ValueRO.CatalogIndex),
                    Pose = manager.GetComponentData<UnitPose>(entity),
                    Order = manager.GetComponentData<LandOrder>(entity),
                    Owner = manager.GetComponentData<UnitSeatTeam>(entity),
                    Weapon = manager.GetComponentData<WeaponState>(entity),
                    Intel = manager.GetComponentData<TeamIntel>(entity)
                };
                if (manager.HasComponent<EmbarkedState>(entity))
                    aboard.Add(unit.Id, manager.GetComponentData<EmbarkedState>(entity).HostSimId);
                else if (manager.HasComponent<AtlasBuilding>(entity))
                {
                    unit.Building = manager.GetComponentData<AtlasBuilding>(entity);
                    unit.Building.Apply(ref unit.Def, identity.ValueRO);
                }
                else SetCoastalDomain(ref map, ref unit);
                lookup.Add(unit.Id, units.Length);
                units.Add(unit);
            }

            var frame = new TransportFrame
            {
                Manager = manager, Units = units, Lookup = lookup, Aboard = aboard,
                Reserved = reserved, Instructions = instructions, Transfers = transfers, Tick = tick
            };
            // 先统一撤销失效预约，再按稳定编号竞争本刻释放的席位。
            int cursor = 0;
            var ranges = new NativeArray<int2>(hosts.Length, Allocator.Temp);
            for (int i = 0; i < hosts.Length; i++)
            {
                uint id = hosts[i];
                if (!lookup.TryGetValue(id, out int index)) continue;
                ref var host = ref units.ElementAt(index);
                bool eligible = false;
                foreach (var seat in seats)
                    if (seat.SeatIndex == host.Owner.SeatIndex && seat.LiveCores > 0) eligible = true;
                if (!eligible || aboard.ContainsKey(id) || manager.HasComponent<FactoryEgress>(host.Entity) ||
                    HostKindOf(host.Def.Identity) != EmbarkHostKind.AirTransport)
                {
                    manager.GetBuffer<AtlasTransportTaskEntry>(host.Entity).Clear();
                    continue;
                }
                while (cursor < requests.Length && requests[cursor].TransportSimId < id) cursor++;
                int first = cursor;
                bool replace = false;
                while (cursor < requests.Length && requests[cursor].TransportSimId == id)
                {
                    var request = requests[cursor];
                    if (request.SeatIndex == host.Owner.SeatIndex && request.Kind != Command.None &&
                        (!request.Append || request.Kind is not (Command.Load or Command.Unload)))
                    {
                        first = cursor;
                        replace = true;
                    }
                    cursor++;
                }
                ranges[i] = new int2(first + 1, cursor);
                var task = manager.GetComponentData<AtlasTransportState>(host.Entity);
                var entries = manager.GetBuffer<AtlasTransportTaskEntry>(host.Entity);
                bool departed = task.Mode == Mode.Load && (task.Phase is Phase.Prep or Phase.Batch) &&
                    math.distancesq(host.Pose.Position, task.TargetPosition) > 1e-6f;
                if (replace || departed || MovingAway(host, host.Pose.Position, .001f, map.CellSize))
                {
                    entries.Clear();
                    manager.SetComponentData(host.Entity, new AtlasTransportState());
                }
                else
                {
                    for (int j = entries.Length - 1; j >= 0; j--)
                    {
                        uint passenger = entries[j].PassengerSimId;
                        float radius = HandoverRadiusOf(host.Def.Identity.UnitId);
                        if (!lookup.TryGetValue(passenger, out int p) ||
                            (task.Mode == Mode.Load ? !frame.CanReserve(host, units[p], map.CellSize) ||
                                entries[j].InActiveBatch && math.distancesq(units[p].Pose.Position, host.Pose.Position) > radius * radius :
                                !aboard.TryGetValue(passenger, out uint owner) || owner != id))
                            entries.RemoveAt(j);
                        else if (task.Mode == Mode.Load) reserved.Add(passenger);
                    }
                }
            }
            for (int i = 0; i < hosts.Length; i++)
            {
                if (ranges[i].x == 0) continue;
                ref var host = ref units.ElementAt(lookup[hosts[i]]);
                var task = manager.GetComponentData<AtlasTransportState>(host.Entity);
                var entries = manager.GetBuffer<AtlasTransportTaskEntry>(host.Entity);
                var manifest = manager.GetBuffer<EmbarkedPassenger>(host.Entity);
                for (int j = ranges[i].x - 1; j < ranges[i].y; j++)
                {
                    var request = requests[j];
                    if (request.SeatIndex == host.Owner.SeatIndex && request.Kind != Command.None)
                        frame.Accept(ref host, ref task, entries, manifest, request, map.CellSize);
                }
                manager.SetComponentData(host.Entity, task);
            }
            // 所有指令都按本刻开始时的在舱状态判定，不允许刚卸下的乘员同刻被另一架飞机再次预约。
            for (int i = 0; i < hosts.Length; i++)
            {
                if (ranges[i].x == 0) continue;
                ref var host = ref units.ElementAt(lookup[hosts[i]]);
                var task = manager.GetComponentData<AtlasTransportState>(host.Entity);
                frame.Advance(ref map, ref host, ref task, manager.GetBuffer<AtlasTransportTaskEntry>(host.Entity),
                    manager.GetBuffer<EmbarkedPassenger>(host.Entity));
                manager.SetComponentData(host.Entity, task);
            }
            ranges.Dispose();
            requests.Clear();
        }

        private struct TransportFrame
        {
            public EntityManager Manager;
            public NativeList<Body> Units;
            public NativeHashMap<uint, int> Lookup;
            public NativeHashMap<uint, uint> Aboard;
            public NativeHashSet<uint> Reserved;
            public NativeHashMap<uint, TransportInstruction> Instructions;
            public DynamicBuffer<AtlasHandoverCommand> Transfers;
            public uint Tick;

            public bool CanReserve(in Body host, in Body unit, float size) =>
                CanEmbarkTransport(host.Def.Identity, host.Owner.SeatIndex, unit.Def.Identity, unit.Owner.SeatIndex,
                    unit.Hp > 0, unit.Building.IsSite, Manager.HasComponent<FactoryEgress>(unit.Entity),
                    Aboard.ContainsKey(unit.Id)) &&
                !MovingAway(unit, host.Pose.Position, HandoverRadiusOf(host.Def.Identity.UnitId), size);

            public void Accept(ref Body host, ref AtlasTransportState task, DynamicBuffer<AtlasTransportTaskEntry> entries,
                DynamicBuffer<EmbarkedPassenger> manifest, AtlasTransportCommand request, float size)
            {
                Mode mode = request.Kind switch
                {
                    Command.Load => Mode.Load, Command.Unload => Mode.Unload,
                    Command.LandForRepair => Mode.LandForRepair, Command.TakeOff => Mode.TakeOff, _ => Mode.Idle
                };
                if (!request.Append || mode != task.Mode)
                {
                    if (task.Mode == Mode.Load)
                        foreach (var entry in entries) Reserved.Remove(entry.PassengerSimId);
                    entries.Clear();
                    task = new AtlasTransportState
                    {
                        Mode = mode,
                        TargetPosition = mode == Mode.Load && math.all(request.TargetPosition == 0)
                            ? host.Pose.Position : request.TargetPosition,
                        RelocateOrigin = request.TargetPosition, AllowRelocate = request.AllowRelocate,
                        UnloadSubsetOnly = mode == Mode.Unload && request.PassengerSimId != 0
                    };
                    host.Order = default;
                    Manager.SetComponentData(host.Entity, host.Order);
                }
                uint id = request.PassengerSimId;
                if (mode == Mode.Load)
                {
                    if (!Lookup.TryGetValue(id, out int index)) return;
                    ref var passenger = ref Units.ElementAt(index);
                    if (!CanReserve(host, passenger, size)) return;
                    byte weight = SlotWeightOf(passenger.Def.Identity.Tier);
                    int used = UsedCapacity(manifest);
                    foreach (var entry in entries) used += entry.SlotWeight;
                    if (weight == 0 || used + weight > CapacityOf(host.Def.Identity.UnitId) || !Reserved.Add(id)) return;
                    entries.Add(new AtlasTransportTaskEntry
                        { PassengerSimId = id, SlotWeight = weight, Sequence = task.NextSequence++ });
                }
                else if (mode == Mode.Unload)
                {
                    foreach (var passenger in manifest)
                    {
                        uint next = passenger.PassengerSimId;
                        if (id != 0 && next != id || !Aboard.TryGetValue(next, out uint owner) || owner != host.Id) continue;
                        bool duplicate = false;
                        foreach (var entry in entries) if (entry.PassengerSimId == next) duplicate = true;
                        if (!duplicate) entries.Add(new AtlasTransportTaskEntry
                            { PassengerSimId = next, SlotWeight = passenger.SlotWeight, Sequence = task.NextSequence++ });
                    }
                }
            }

            public void Advance(ref MapBlueprintBlob map, ref Body host, ref AtlasTransportState task,
                DynamicBuffer<AtlasTransportTaskEntry> entries, DynamicBuffer<EmbarkedPassenger> manifest)
            {
                var bay = Manager.GetComponentData<AtlasTransportBayState>(host.Entity);
                var landing = Manager.GetComponentData<AtlasTransportLandingState>(host.Entity);
                bay.DoorsOpen = bay.Transferring = false;
                landing.Stopped = Stationary(host);
                bool atTarget = math.distancesq(host.Pose.Position, task.TargetPosition) <= 1e-6f;
                if ((task.Mode is Mode.Load or Mode.Unload) && entries.Length == 0)
                    task = bay.LandingProgress > 0 ? new AtlasTransportState { Mode = Mode.TakeOff } : default;
                bool grounded = landing.LandedOnDryLand && task.Mode == Mode.Idle && !host.Order.HasGoal;
                if (grounded)
                {
                    task.Mode = Mode.LandForRepair;
                    task.TargetPosition = host.Pose.Position;
                    atTarget = true;
                }
                bool descending = task.Mode == Mode.LandForRepair && atTarget && landing.Stopped &&
                    task.Phase != Phase.Ascending;
                if (descending || bay.LandingProgress > 0)
                {
                    Vertical(ref map, ref host, ref task, ref bay, ref landing, descending);
                    Instructions.Add(host.Id, new TransportInstruction { Hold = true });
                }
                else if (task.Mode == Mode.TakeOff) task = default;
                else if (task.Mode != Mode.Idle)
                {
                    bool approach = !atTarget;
                    if (approach || !landing.Stopped)
                    {
                        task.Phase = Phase.Approaching;
                        task.PhaseTicksRemaining = task.BlockedUnloadTicks = 0;
                        for (int i = 0; i < entries.Length; i++) entries.ElementAt(i).InActiveBatch = false;
                    }
                    else
                    {
                        task.TargetPosition = host.Pose.Position;
                        StepBay(ref map, host, ref task, ref bay, entries, manifest);
                    }
                    if ((task.Mode is Mode.Load or Mode.LandForRepair or Mode.Unload) && task.Phase == Phase.Approaching)
                        Instructions.Add(host.Id, new TransportInstruction { Order = TransportGoal(task.TargetPosition, map.CellSize) });
                }
                Manager.SetComponentData(host.Entity, bay);
                Manager.SetComponentData(host.Entity, landing);
            }

            private void Vertical(ref MapBlueprintBlob map, ref Body host, ref AtlasTransportState task,
                ref AtlasTransportBayState bay, ref AtlasTransportLandingState landing, bool descending)
            {
                var site = UnitPlacement.At(ref map, host.Def, host.Pose.Position);
                float floor = site.TerrainY + host.Def.Space.HalfHeight;
                if (descending && !landing.LandedOnDryLand)
                {
                    task.LandingBlocked = !site.Allowed || site.TerrainY < map.WaterY ||
                        !DrySweep(ref map, host.Pose.Position, host.Pose.Position, host.Def.ChassisRadius, true) ||
                        !ClearColumn(ref map, host, site.Center.y, floor);
                    descending = !task.LandingBlocked;
                }
                int progress = (int)math.round(bay.LandingProgress * TransportLandingTicks);
                progress = math.clamp(progress + (descending ? 1 : -1), 0, TransportLandingTicks);
                bay.LandingProgress = (float)progress / TransportLandingTicks;
                landing.LandedOnDryLand = progress == TransportLandingTicks;
                task.Phase = landing.LandedOnDryLand ? Phase.Grounded : descending ? Phase.Descending :
                    progress > 0 ? Phase.Ascending : Phase.Approaching;
                task.PhaseTicksRemaining = descending ? TransportLandingTicks - progress : progress;
                if (progress == 0 && (task.Mode is Mode.TakeOff or Mode.Idle)) task = default;
                host.Pose.Elevation = math.lerp(site.Center.y, floor, bay.LandingProgress);
                Manager.SetComponentData(host.Entity, host.Pose);
            }

            private void StepBay(ref MapBlueprintBlob map, in Body host, ref AtlasTransportState task,
                ref AtlasTransportBayState bay, DynamicBuffer<AtlasTransportTaskEntry> entries,
                DynamicBuffer<EmbarkedPassenger> manifest)
            {
                bay.DoorsOpen = true;
                if (task.Phase is not (Phase.Prep or Phase.Batch))
                {
                    task.Phase = Phase.Prep;
                    task.PhaseTicksRemaining = TransportPrepTicks;
                }
                bool start = task.PhaseTicksRemaining == 0;
                if (start)
                {
                    task.Phase = Phase.Batch;
                    task.PhaseTicksRemaining = TransportBatchTicks;
                }
                bay.Transferring = task.Phase == Phase.Batch;
                bool finish = --task.PhaseTicksRemaining == 0 && bay.Transferring;
                bool hoverClear = (start || finish) && UnitPlacement.At(ref map, host.Def, host.Pose.Position).Allowed &&
                    Free(ref map, host, host, host.Pose.Position, false);
                int limit = BatchLimitOf(host.Def.Identity.UnitId);
                int count = 0;
                if (task.Mode == Mode.Load)
                {
                    int used = UsedCapacity(manifest);
                    int sequence = manifest.Length == 0 ? 0 : manifest[manifest.Length - 1].Sequence + 1;
                    for (int i = 0; i < entries.Length; i++)
                    {
                        ref var entry = ref entries.ElementAt(i);
                        ref var unit = ref Units.ElementAt(Lookup[entry.PassengerSimId]);
                        bool stopped = Stationary(unit) && !MovingAway(unit, unit.Pose.Position, .001f, map.CellSize);
                        float radius = HandoverRadiusOf(host.Def.Identity.UnitId);
                        bool inside = math.distancesq(unit.Pose.Position, host.Pose.Position) <= radius * radius;
                        bool ready = hoverClear && inside && ValidSpot(ref map, host, unit, unit.Pose.Position, false, false, out _);
                        if (start) entry.InActiveBatch = count < limit && stopped && ready;
                        if (entry.InActiveBatch && (!inside || !stopped)) entry.InActiveBatch = false;
                        if (entry.InActiveBatch)
                        {
                            count++;
                            if (Manager.HasComponent<WorkAssignment>(unit.Entity))
                                Manager.SetComponentData(unit.Entity, new WorkAssignment());
                            if (finish)
                            {
                                entry.InActiveBatch = false;
                                if (ready && used + entry.SlotWeight <= CapacityOf(host.Def.Identity.UnitId))
                                {
                                    used += entry.SlotWeight;
                                    Transfer(host.Id, unit.Id, AtlasHandoverKind.Embark, default, sequence++);
                                    Aboard.Add(unit.Id, host.Id);
                                    entries.RemoveAt(i--);
                                    bay.LastTransferTick = Tick;
                                    continue;
                                }
                            }
                            Instructions.Add(unit.Id, new TransportInstruction { Hold = true, Boarding = true });
                        }
                        else if (!MovingAway(unit, unit.Pose.Position, .001f, map.CellSize))
                        {
                            var intent = new TransportInstruction { Hold = true };
                            if (!ready && (!inside || !ValidSpot(ref map, host, unit, unit.Pose.Position, true, false, out _)) &&
                                FindSpot(ref map, host, unit, true, false, out var pickup))
                            {
                                intent.Hold = false;
                                intent.Order = TransportGoal(pickup.Position, map.CellSize);
                            }
                            Instructions.Add(unit.Id, intent);
                        }
                    }
                }
                else if (finish)
                {
                    for (int i = 0; hoverClear && i < entries.Length && count < limit; i++)
                    {
                        var entry = entries[i];
                        ref var unit = ref Units.ElementAt(Lookup[entry.PassengerSimId]);
                        if (!FindSpot(ref map, host, unit, false, true, out var spot)) continue;
                        Transfer(host.Id, unit.Id, AtlasHandoverKind.Disembark, spot, entry.Sequence);
                        // 在结构变更回放前先占位，后续乘员和其他运输机立即看到这个落点。
                        unit.Pose = spot;
                        SetCoastalDomain(ref map, ref unit);
                        Aboard.Remove(unit.Id);
                        entries.RemoveAt(i--);
                        count++;
                    }
                    if (count > 0)
                    {
                        bay.LastTransferTick = Tick;
                        task.BlockedUnloadTicks = 0;
                    }
                    else
                    {
                        task.LastBlockedTick = Tick;
                        task.BlockedUnloadTicks += TransportBatchTicks;
                        if (task.AllowRelocate && task.BlockedUnloadTicks >= TransportBlockedRelocateTicks &&
                            Relocate(ref map, host, ref task, entries))
                            bay.DoorsOpen = bay.Transferring = false;
                    }
                }
                if (entries.Length == 0)
                {
                    task = default;
                    bay.DoorsOpen = bay.Transferring = false;
                }
            }

            private void Transfer(uint host, uint passenger, AtlasHandoverKind kind, UnitPose pose, int sequence) =>
                Transfers.Add(new AtlasHandoverCommand
                {
                    HostSimId = host, PassengerSimId = passenger, Kind = kind, TargetPose = pose, Sequence = sequence
                });

            private bool Relocate(ref MapBlueprintBlob map, Body host, ref AtlasTransportState task,
                DynamicBuffer<AtlasTransportTaskEntry> entries)
            {
                float2 previous = host.Pose.Position;
                for (int ring = 1; ring <= 5; ring++)
                for (int d = 0; d < 8 * ring; d++)
                {
                    float2 point = task.RelocateOrigin + Forward(host.Pose.HeadingRadians + 2 * math.PI * d / (8 * ring)) * (4 * ring);
                    if (math.distancesq(point, previous) < .01f) continue;
                    var site = UnitPlacement.At(ref map, host.Def, point);
                    if (!site.Allowed) continue;
                    host.Pose.Position = point;
                    host.Pose.Elevation = site.Center.y;
                    if (!Free(ref map, host, host, point, true)) continue;
                    foreach (var entry in entries)
                    {
                        ref var unit = ref Units.ElementAt(Lookup[entry.PassengerSimId]);
                        if (!FindSpot(ref map, host, unit, true, true, out _)) continue;
                        task.TargetPosition = point;
                        task.RelocateAttempts++;
                        task.Phase = Phase.Approaching;
                        task.PhaseTicksRemaining = task.BlockedUnloadTicks = 0;
                        return true;
                    }
                }
                return false;
            }

            private bool FindSpot(ref MapBlueprintBlob map, in Body host, in Body passenger,
                bool knownOnly, bool exit, out UnitPose pose)
            {
                float radius = HandoverRadiusOf(host.Def.Identity.UnitId);
                if (!AtlasBuilding.IsEngineer(passenger.Def.Identity.UnitId) &&
                    !DryLandInRange(ref map, host.Pose.Position, radius)) { pose = default; return false; }
                float heading = exit ? host.Pose.HeadingRadians :
                    math.atan2(passenger.Pose.Position.x - host.Pose.Position.x, passenger.Pose.Position.y - host.Pose.Position.y);
                for (int ring = 0; ring <= radius * 4; ring++)
                {
                    int samples = ring == 0 ? 1 : 8 * ((ring + 1) / 2);
                    for (int i = 0; i < samples; i++)
                    {
                        float angle = heading + 2 * math.PI * i / samples;
                        float2 point = host.Pose.Position + Forward(angle) * (.25f * ring);
                        if (ValidSpot(ref map, host, passenger, point, knownOnly, exit, out pose)) return true;
                    }
                }
                pose = default;
                return false;
            }

            // 远海改航时整圈候选点都可能无陆地，先按公开地形排除。
            private static bool DryLandInRange(ref MapBlueprintBlob map, float2 point, float radius)
            {
                int2 lo = math.max(0, (int2)math.floor((point - radius) / map.CellSize));
                int2 hi = math.min(map.Size - 1, (int2)math.floor((point + radius) / map.CellSize));
                for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                    if (map.Cells[z * map.Size.x + x].Tier >= ElevationTier.Plains) return true;
                return false;
            }

            private bool ValidSpot(ref MapBlueprintBlob map, in Body host, in Body passenger, float2 point,
                bool knownOnly, bool exit, out UnitPose pose)
            {
                pose = passenger.Pose;
                var site = UnitPlacement.At(ref map, passenger.Def, point);
                bool engineer = AtlasBuilding.IsEngineer(passenger.Def.Identity.UnitId);
                if (!site.Allowed || !engineer && (site.TerrainY < map.WaterY ||
                    !DrySweep(ref map, point, point, site.Radius, false))) return false;
                pose.Position = point;
                pose.Elevation = site.Center.y;
                var placed = passenger;
                placed.Pose = pose;
                if (engineer) BuildingGrid.SetDomain(ref placed.Def, site.Space.Band);
                if (!Free(ref map, host, placed, point, knownOnly) ||
                    !Corridor(ref map, host, placed, knownOnly)) return false;
                if (!exit) return true;
                for (int d = 0; d < 16; d++)
                {
                    float2 end = point + Forward(host.Pose.HeadingRadians + math.PI * d / 8) * (2 * site.Radius);
                    var path = UnitPlacement.Sweep(ref map, placed.Def, point, end);
                    if (path.Allowed && (engineer || path.TerrainY >= map.WaterY &&
                        DrySweep(ref map, point, end, site.Radius, false)) &&
                        Free(ref map, host, placed, end, knownOnly)) return true;
                }
                return false;
            }

            private bool Ignore(in Body other, in Body host, uint passenger, bool knownOnly) =>
                other.Id == host.Id || other.Id == passenger || Aboard.ContainsKey(other.Id) ||
                knownOnly && other.Owner.TeamIndex != host.Owner.TeamIndex &&
                (other.Intel.ForTeam(host.Owner.TeamIndex).Mask & IntelMask.Optical) == 0;

            private bool Free(ref MapBlueprintBlob map, in Body host, in Body placed, float2 end, bool knownOnly)
            {
                var mover = new UnitOccupancy(placed.Def, placed.Pose);
                bool moving = math.any(end != placed.Pose.Position);
                // 改航时 host 是候选悬停位置，不能拿原位置代替。
                if (host.Id != placed.Id)
                {
                    var aircraft = new UnitOccupancy(host.Def, host.Pose);
                    if (mover.Conflicts(aircraft, map.CellSize) ||
                        moving && mover.Sweep(ref map, end, aircraft, out _)) return false;
                }
                for (int i = 0; i < Units.Length; i++)
                {
                    ref var other = ref Units.ElementAt(i);
                    if (Ignore(other, host, placed.Id, knownOnly)) continue;
                    var obstacle = new UnitOccupancy(other.Def, other.Pose);
                    if (mover.Conflicts(obstacle, map.CellSize) ||
                        moving && mover.Sweep(ref map, end, obstacle, out _)) return false;
                }
                return true;
            }

            private bool ClearColumn(ref MapBlueprintBlob map, in Body host, float high, float low)
            {
                var column = host.Def;
                var pose = host.Pose;
                pose.Elevation = (high + low) * .5f;
                column.Space.BodyHeight += high - low;
                var volume = new UnitOccupancy(column, pose);
                for (int i = 0; i < Units.Length; i++)
                {
                    ref var other = ref Units.ElementAt(i);
                    if (!Ignore(other, host, host.Id, false) &&
                        volume.Conflicts(new UnitOccupancy(other.Def, other.Pose), map.CellSize)) return false;
                }
                return true;
            }

            private static bool DrySweep(ref MapBlueprintBlob map, float2 start, float2 end, float radius, bool landing)
            {
                float size = map.CellSize;
                int2 lo = (int2)math.floor((math.min(start, end) - radius) / size);
                int2 hi = (int2)math.floor((math.max(start, end) + radius) / size);
                var disk = new FootprintSweep(start, end, radius);
                for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    float2 corner = new float2(x, z) * size;
                    if (!math.isfinite(disk.Entry(corner, corner + size))) continue;
                    int2 cell = new int2(x, z);
                    if (!MapQuery.TryGetElevationTier(ref map, cell, out var tier) || tier < ElevationTier.Plains) return false;
                    if (landing && (x > lo.x && !MapQuery.CanTraverse(ref map, cell, cell - new int2(1, 0)) ||
                        z > lo.y && !MapQuery.CanTraverse(ref map, cell, cell - new int2(0, 1)))) return false;
                }
                return true;
            }

            private bool Corridor(ref MapBlueprintBlob map, in Body host, in Body placed, bool knownOnly)
            {
                float2 start = host.Pose.Position, end = placed.Pose.Position;
                float radius = placed.Def.ChassisRadius, size = map.CellSize;
                float top = host.Pose.Elevation, bottom = placed.BottomY;
                int2 lo = (int2)math.floor((math.min(start, end) - radius) / size);
                int2 hi = (int2)math.floor((math.max(start, end) + radius) / size);
                if (math.any(lo < 0 | hi >= map.Size)) return false;
                var forward = new FootprintSweep(start, end, radius);
                var backward = new FootprintSweep(end, start, radius);
                for (int z = lo.y; z <= hi.y; z++)
                for (int x = lo.x; x <= hi.x; x++)
                {
                    float2 corner = new float2(x, z) * size;
                    float enter = forward.Entry(corner, corner + size);
                    if (!math.isfinite(enter)) continue;
                    var cell = map.Cells[z * map.Size.x + x];
                    int2 current = new int2(x, z);
                    if (x > lo.x && math.isfinite(forward.Entry(corner, corner + new float2(0, size))) &&
                        Cliff(ref map, current, current - new int2(1, 0)) ||
                        z > lo.y && math.isfinite(forward.Entry(corner, corner + new float2(size, 0))) &&
                        Cliff(ref map, current, current - new int2(0, 1))) return false;
                    float last = 1 - backward.Entry(corner, corner + size);
                    float lowest = math.lerp(top, bottom, top > bottom ? last : enter);
                    float peak = forward.Peak(cell, corner, size, map.Elevations);
                    // 坡面允许底盘贴地，断崖不能当成可穿过的坡道。
                    if (cell.Ramp != RampDirection.None && last >= .99999f)
                        lowest = math.max(lowest, new FootprintSweep(end, end, radius).Peak(cell, corner, size, map.Elevations));
                    if (peak > lowest + .0001f) return false;
                }

                // 先裁出乘员上下净空与障碍重叠的时间段，再求该段圆盘对矩形或圆形的连续扫掠。
                for (int i = 0; i < Units.Length; i++)
                {
                    ref var other = ref Units.ElementAt(i);
                    if (Ignore(other, host, placed.Id, knownOnly)) continue;
                    float low = other.BottomY - other.Def.Space.ClearanceBelow -
                        placed.Def.Space.BodyHeight - placed.Def.Space.ClearanceAbove;
                    float high = other.TopY + other.Def.Space.ClearanceAbove + placed.Def.Space.ClearanceBelow;
                    if (math.min(top, bottom) >= high || math.max(top, bottom) <= low) continue;
                    float2 a = start, b = end;
                    if (top != bottom)
                    {
                        a = math.lerp(start, end, math.saturate((low - top) / (bottom - top)));
                        b = math.lerp(start, end, math.saturate((high - top) / (bottom - top)));
                    }
                    int side = other.Def.Identity.IsStructure && other.Def.Identity.Domain != CombatDomain.Air
                        ? BuildingGrid.Side(other.Def.Identity.UnitId) : 0;
                    float2 center = other.Pose.Position;
                    if (side > 0)
                    {
                        float half = side * size / 6f;
                        if (math.isfinite(new FootprintSweep(a, b, radius).Entry(center - half, center + half))) return false;
                    }
                    else
                    {
                        float t = math.saturate(math.dot(center - a, b - a) / math.max(1e-10f, math.lengthsq(b - a)));
                        float gap = radius + other.Def.ChassisRadius;
                        if (math.distancesq(math.lerp(a, b, t), center) < gap * gap) return false;
                    }
                }
                return true;
            }

            private static bool Cliff(ref MapBlueprintBlob map, int2 a, int2 b)
            {
                var first = map.Cells[a.y * map.Size.x + a.x].Tier;
                var second = map.Cells[b.y * map.Size.x + b.x].Tier;
                return (first == ElevationTier.Plateau || second == ElevationTier.Plateau) &&
                    !MapQuery.CanTraverse(ref map, a, b);
            }
        }

        private void FinishTransportMovement(EntityManager manager, in Body host)
        {
            var landing = manager.GetComponentData<AtlasTransportLandingState>(host.Entity);
            landing.Stopped = math.all(host.StartPosition == host.Pose.Position);
            manager.SetComponentData(host.Entity, landing);
            var task = manager.GetComponentData<AtlasTransportState>(host.Entity);
            if (task.Mode != Mode.Load) return;
            var entries = manager.GetBuffer<AtlasTransportTaskEntry>(host.Entity);
            for (int i = entries.Length - 1; i >= 0; i--)
            {
                uint passenger = entries[i].PassengerSimId;
                int lo = 0, hi = bodies.Length;
                while (lo < hi)
                {
                    int mid = (lo + hi) / 2;
                    if (bodies[mid].Id < passenger) lo = mid + 1;
                    else hi = mid;
                }
                if (lo >= bodies.Length || bodies[lo].Id != passenger || bodies[lo].Hp <= 0) entries.RemoveAt(i);
            }
            if (entries.Length > 0) return;
            manager.SetComponentData(host.Entity, new AtlasTransportState());
            var bay = manager.GetComponentData<AtlasTransportBayState>(host.Entity);
            bay.DoorsOpen = bay.Transferring = false;
            manager.SetComponentData(host.Entity, bay);
        }
    }
}

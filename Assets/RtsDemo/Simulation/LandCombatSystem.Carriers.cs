using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;
using static RtsDemo.Simulation.AtlasContainerRules;

namespace RtsDemo.Simulation
{
    public partial struct LandCombatSystem
    {
        private void ProcessCarriers(ref SystemState state, ref MapBlueprintBlob map, ref UnitCatalogBlob catalog,
            DynamicBuffer<AtlasCarrierCommand> commands, DynamicBuffer<AtlasHandoverCommand> transfers,
            NativeHashMap<uint, TransportInstruction> instructions, uint tick)
        {
            var manager = state.EntityManager;
            var seats = SystemAPI.GetSingletonBuffer<SeatState>(true);
            using var hosts = new NativeList<uint>(Allocator.Temp);
            foreach (var (id, carrier, entity) in SystemAPI.Query<RefRO<SimId>, RefRO<AtlasCarrierState>>().WithEntityAccess())
            {
                var identity = manager.GetComponentData<UnitIdentity>(entity);
                byte owner = manager.GetComponentData<UnitSeatTeam>(entity).SeatIndex;
                bool live = false;
                foreach (var seat in seats)
                    if (seat.SeatIndex == owner && seat.LiveCores > 0) live = true;
                if (!live || HostKindOf(identity) != EmbarkHostKind.AircraftCarrier ||
                    manager.GetComponentData<Health>(entity).Current <= 0 || manager.HasComponent<FactoryEgress>(entity) ||
                    manager.HasComponent<EmbarkedState>(entity) ||
                    manager.HasComponent<AtlasBuilding>(entity) && manager.GetComponentData<AtlasBuilding>(entity).IsSite)
                {
                    manager.GetBuffer<AtlasCarrierQueueEntry>(entity).Clear();
                    manager.GetBuffer<AtlasCarrierLaunchEntry>(entity).Clear();
                    manager.SetComponentData(entity, new AtlasCarrierState());
                    manager.SetComponentData(entity, new AtlasCarrierDeckState());
                    continue;
                }
                if (commands.Length > 0 || carrier.ValueRO.Phase != AtlasCarrierPhase.Idle ||
                    manager.GetBuffer<EmbarkedPassenger>(entity).Length > 0 ||
                    manager.GetBuffer<AtlasCarrierQueueEntry>(entity).Length > 0 ||
                    manager.GetBuffer<AtlasCarrierLaunchEntry>(entity).Length > 0)
                    hosts.Add(id.ValueRO.Value);
            }
            if (hosts.Length == 0) { commands.Clear(); return; }

            hosts.AsArray().Sort();
            commands.AsNativeArray().Sort();
            var units = new NativeList<Body>(math.max(16, bodies.Length), Allocator.Temp);
            using var lookup = new NativeHashMap<uint, int>(units.Capacity, Allocator.Temp);
            using var aboard = new NativeHashSet<uint>(16, Allocator.Temp);
            foreach (var (id, identity, hp, entity) in SystemAPI.Query<RefRO<SimId>, RefRO<UnitIdentity>, RefRO<Health>>().WithEntityAccess())
            {
                if (hp.ValueRO.Current <= 0) continue;
                var unit = new Body
                {
                    Entity = entity, Id = id.ValueRO.Value, Hp = hp.ValueRO.Current,
                    Def = catalog.GetByIndex(identity.ValueRO.CatalogIndex),
                    Owner = manager.GetComponentData<UnitSeatTeam>(entity),
                    Pose = manager.GetComponentData<UnitPose>(entity),
                    Order = manager.GetComponentData<LandOrder>(entity)
                };
                if (manager.HasComponent<EmbarkedState>(entity)) aboard.Add(unit.Id);
                else if (manager.HasComponent<AtlasBuilding>(entity))
                {
                    unit.Building = manager.GetComponentData<AtlasBuilding>(entity);
                    unit.Building.Apply(ref unit.Def, identity.ValueRO);
                }
                else SetCoastalDomain(ref map, ref unit);
                lookup.Add(unit.Id, units.Length);
                units.Add(unit);
            }
            var frame = new CarrierFrame
            {
                Manager = manager, Units = units, Lookup = lookup, Aboard = aboard,
                Instructions = instructions, Transfers = transfers, Tick = tick
            };
            foreach (var command in commands) frame.Accept(hosts, command);
            commands.Clear();
            foreach (uint id in hosts) frame.Advance(ref map, units[lookup[id]]);
            units.Dispose();
        }

        private struct CarrierFrame
        {
            public EntityManager Manager;
            public NativeList<Body> Units;
            public NativeHashMap<uint, int> Lookup;
            public NativeHashSet<uint> Aboard;
            public NativeHashMap<uint, TransportInstruction> Instructions;
            public DynamicBuffer<AtlasHandoverCommand> Transfers;
            public uint Tick;

            private static int QueueIndex(DynamicBuffer<AtlasCarrierQueueEntry> queue, uint id)
            {
                for (int i = 0; i < queue.Length; i++)
                    if (queue[i].AircraftSimId == id) return i;
                return -1;
            }

            private static int LaunchIndex(DynamicBuffer<AtlasCarrierLaunchEntry> launches, uint id)
            {
                for (int i = 0; i < launches.Length; i++)
                    if (launches[i].AircraftSimId == id) return i;
                return -1;
            }

            private bool CanDock(in Body host, in Body plane) =>
                CanDockCarrier(host.Def.Identity, host.Owner.SeatIndex, plane.Def.Identity, plane.Owner.SeatIndex,
                    plane.Hp > 0, plane.Building.IsSite, Manager.HasComponent<FactoryEgress>(plane.Entity),
                    Aboard.Contains(plane.Id), true, plane.Hp, plane.Def.Combat.MaxHealth);

            private static void EnqueueLaunch(ref AtlasCarrierState state,
                DynamicBuffer<AtlasCarrierLaunchEntry> launches, uint id, bool force)
            {
                int index = LaunchIndex(launches, id);
                if (index < 0)
                    launches.Add(new AtlasCarrierLaunchEntry
                    {
                        AircraftSimId = id, ForceRequested = force, Sequence = state.NextSequence++
                    });
                else if (force) launches.ElementAt(index).ForceRequested = true;
            }

            public void Accept(NativeList<uint> hosts, in AtlasCarrierCommand command)
            {
                uint id = command.AircraftSimId;
                if (command.Kind == AtlasCarrierCommandKind.CancelDock)
                {
                    foreach (uint other in hosts)
                    {
                        ref var carrier = ref Units.ElementAt(Lookup[other]);
                        if (carrier.Owner.SeatIndex == command.SeatIndex &&
                            (command.CarrierSimId == 0 || command.CarrierSimId == other))
                            Cancel(carrier.Entity, id);
                    }
                    return;
                }
                if (hosts.AsArray().BinarySearch(command.CarrierSimId) < 0) return;
                ref var host = ref Units.ElementAt(Lookup[command.CarrierSimId]);
                if (host.Owner.SeatIndex != command.SeatIndex) return;
                var state = Manager.GetComponentData<AtlasCarrierState>(host.Entity);
                if (command.Kind == AtlasCarrierCommandKind.ForceLaunch)
                {
                    var launches = Manager.GetBuffer<AtlasCarrierLaunchEntry>(host.Entity);
                    foreach (var passenger in Manager.GetBuffer<EmbarkedPassenger>(host.Entity))
                        if (id == 0 || passenger.PassengerSimId == id)
                            EnqueueLaunch(ref state, launches, passenger.PassengerSimId, true);
                }
                else if (command.Kind == AtlasCarrierCommandKind.RequestDock && Lookup.TryGetValue(id, out int index))
                {
                    ref var plane = ref Units.ElementAt(index);
                    if (!CanDock(host, plane)) return;
                    foreach (uint other in hosts)
                        if (other != host.Id) Cancel(Units[Lookup[other]].Entity, id);
                    plane.Order = default;
                    Manager.SetComponentData(plane.Entity, new LandOrder());
                    var queue = Manager.GetBuffer<AtlasCarrierQueueEntry>(host.Entity);
                    if (QueueIndex(queue, id) < 0)
                        queue.Add(new AtlasCarrierQueueEntry
                        {
                            AircraftSimId = id, SlotWeight = SlotWeightOf(plane.Def.Identity.Tier),
                            Sequence = state.NextSequence++
                        });
                }
                Manager.SetComponentData(host.Entity, state);
            }

            private static void Reset(ref AtlasCarrierState state) =>
                state = new AtlasCarrierState { NextSequence = state.NextSequence };

            private void Cancel(Entity host, uint id)
            {
                var queue = Manager.GetBuffer<AtlasCarrierQueueEntry>(host);
                int index = QueueIndex(queue, id);
                if (index >= 0) queue.RemoveAt(index);
                var state = Manager.GetComponentData<AtlasCarrierState>(host);
                if (state.Phase != AtlasCarrierPhase.Landing || state.ActiveAircraftSimId != id) return;
                Reset(ref state);
                Manager.SetComponentData(host, state);
            }

            private bool OnDeck(in Body host, DynamicBuffer<EmbarkedPassenger> manifest, uint id)
            {
                if (!Lookup.TryGetValue(id, out int index) || !Aboard.Contains(id)) return false;
                foreach (var passenger in manifest)
                    if (passenger.PassengerSimId == id && passenger.PassengerEntity == Units[index].Entity)
                        return Manager.GetComponentData<EmbarkedState>(passenger.PassengerEntity).HostEntity == host.Entity;
                return false;
            }

            private bool Clear(ref MapBlueprintBlob map, in Body plane, float2 from, float2 to, out UnitPose pose,
                uint receivingCarrier = 0)
            {
                pose = default;
                var site = UnitPlacement.At(ref map, plane.Def, from);
                if (!site.Allowed || site.Space.Band != plane.Def.Space.Band) return false;
                var end = UnitPlacement.Sweep(ref map, plane.Def, from, to);
                if (!end.Allowed || end.Space.Band != plane.Def.Space.Band) return false;
                var start = new UnitOccupancy(plane.Def, site);
                var finish = new UnitOccupancy(plane.Def, end);
                for (int i = 0; i < Units.Length; i++)
                {
                    ref var unit = ref Units.ElementAt(i);
                    if (unit.Id == plane.Id || unit.Id == receivingCarrier || Aboard.Contains(unit.Id)) continue;
                    var obstacle = new UnitOccupancy(unit.Def, unit.Pose);
                    if (start.Conflicts(obstacle, map.CellSize) || finish.Conflicts(obstacle, map.CellSize) ||
                        start.Sweep(ref map, to, obstacle, out _)) return false;
                }
                pose = start.Pose;
                return true;
            }

            private bool ApproachClear(ref MapBlueprintBlob map, in Body host, in Body plane, float2 stern) =>
                Clear(ref map, plane, stern, host.Pose.Position, out _, host.Id) &&
                Clear(ref map, plane, plane.Pose.Position, stern, out _, host.Id);

            public void Advance(ref MapBlueprintBlob map, in Body host)
            {
                var state = Manager.GetComponentData<AtlasCarrierState>(host.Entity);
                var deck = Manager.GetComponentData<AtlasCarrierDeckState>(host.Entity);
                var manifest = Manager.GetBuffer<EmbarkedPassenger>(host.Entity);
                var queue = Manager.GetBuffer<AtlasCarrierQueueEntry>(host.Entity);
                var launches = Manager.GetBuffer<AtlasCarrierLaunchEntry>(host.Entity);
                for (int i = queue.Length - 1; i >= 0; i--)
                    if (!Lookup.TryGetValue(queue[i].AircraftSimId, out int p) ||
                        Units[p].Order.HasGoal || !CanDock(host, Units[p])) queue.RemoveAt(i);
                for (int i = launches.Length - 1; i >= 0; i--)
                    if (!OnDeck(host, manifest, launches[i].AircraftSimId)) launches.RemoveAt(i);
                foreach (var passenger in manifest)
                {
                    uint id = passenger.PassengerSimId;
                    if (!OnDeck(host, manifest, id)) continue;
                    ref var plane = ref Units.ElementAt(Lookup[id]);
                    if (plane.Hp >= plane.Def.Combat.MaxHealth) EnqueueLaunch(ref state, launches, id, false);
                }

                var forward = Forward(host.Pose.HeadingRadians);
                var stern = host.Pose.Position - forward * (host.Def.ChassisRadius + 2.5f);
                ushort type = host.Def.Identity.UnitId;
                uint active = state.ActiveAircraftSimId;
                // 中断后本刻不重新申请同一条跑道，急转或受阻时保留原排队次序。
                if (state.Phase == AtlasCarrierPhase.Landing)
                {
                    if (QueueIndex(queue, active) < 0 ||
                        math.abs(HeadingError(state.LockedHeading, forward)) > CarrierMaxTurnAbortRadians ||
                        !ApproachClear(ref map, host, Units[Lookup[active]], stern)) Reset(ref state);
                }
                else if (state.Phase == AtlasCarrierPhase.Launching)
                {
                    if (!OnDeck(host, manifest, active)) Reset(ref state);
                }
                else if (launches.Length > 0)
                {
                    launches.AsNativeArray().Sort();
                    state.Phase = AtlasCarrierPhase.Launching;
                    state.ActiveAircraftSimId = launches[0].AircraftSimId;
                    state.PhaseTicksRemaining = CarrierLaunchTicks;
                    state.LaunchBlocked = false;
                    state.ReservedWeight = 0;
                }
                else if (queue.Length > 0)
                {
                    queue.AsNativeArray().Sort();
                    int available = CapacityOf(type) - UsedCapacity(manifest);
                    float radius = CarrierApproachRadiusOf(type);
                    foreach (var entry in queue)
                    {
                        if (entry.SlotWeight > available) continue;
                        ref var plane = ref Units.ElementAt(Lookup[entry.AircraftSimId]);
                        if (math.distancesq(stern, plane.Pose.Position) > radius * radius ||
                            !ApproachClear(ref map, host, plane, stern)) continue;
                        state.Phase = AtlasCarrierPhase.Landing;
                        state.ActiveAircraftSimId = plane.Id;
                        state.ReservedWeight = entry.SlotWeight;
                        state.PhaseTicksRemaining = CarrierLandingTicks;
                        state.LockedHeading = host.Pose.HeadingRadians;
                        break;
                    }
                }

                active = state.ActiveAircraftSimId;
                if (state.PhaseTicksRemaining > 0) state.PhaseTicksRemaining--;
                if (state.Phase == AtlasCarrierPhase.Landing && state.PhaseTicksRemaining == 0)
                {
                    if (HasRoom(type, manifest, state.ReservedWeight) && Units[Lookup[active]].Hp > 0)
                    {
                        Transfers.Add(new AtlasHandoverCommand
                        {
                            Kind = AtlasHandoverKind.Embark, HostSimId = host.Id,
                            PassengerSimId = active, Sequence = state.NextSequence++
                        });
                        queue.RemoveAt(QueueIndex(queue, active));
                        deck.LastHandoverTick = Tick;
                    }
                    Reset(ref state);
                }
                else if (state.Phase == AtlasCarrierPhase.Launching && state.PhaseTicksRemaining == 0)
                {
                    ref var plane = ref Units.ElementAt(Lookup[active]);
                    float radius = plane.Def.ChassisRadius;
                    var bow = host.Pose.Position + forward * (host.Def.ChassisRadius + radius + 1.5f);
                    if (!Clear(ref map, plane, bow, bow + forward * (2 * radius), out var pose))
                        state.LaunchBlocked = true;
                    else
                    {
                        pose.HeadingRadians = host.Pose.HeadingRadians;
                        Transfers.Add(new AtlasHandoverCommand
                        {
                            Kind = AtlasHandoverKind.CarrierLaunch, HostSimId = host.Id, PassengerSimId = active,
                            Sequence = state.NextSequence++, TargetPose = pose
                        });
                        // 后续航母也要避开本刻已获准升空的飞机。
                        plane.Pose = pose;
                        Aboard.Remove(active);
                        int index = LaunchIndex(launches, active);
                        if (index >= 0) launches.RemoveAt(index);
                        deck.LastHandoverTick = Tick;
                        Reset(ref state);
                    }
                }

                for (int i = 0; i < queue.Length; i++)
                {
                    uint id = queue[i].AircraftSimId;
                    bool landing = state.Phase == AtlasCarrierPhase.Landing && id == state.ActiveAircraftSimId;
                    // 前半段对正舰尾，后半段随舰沿中线滑向甲板。等待区在舰尾两侧。
                    float progress = math.saturate(1f - 2f * state.PhaseTicksRemaining / CarrierLandingTicks);
                    var deckEdge = host.Pose.Position;
                    if (landing)
                    {
                        ref var plane = ref Units.ElementAt(Lookup[id]);
                        // 低空与舰体高度重叠时，在舰尾边缘完成交接，避免提前穿入舰体。
                        if (plane.Def.Space.Band == HeightBand.LowAir)
                            deckEdge -= forward * (host.Def.ChassisRadius + plane.Def.ChassisRadius);
                    }
                    var goal = landing ? math.lerp(stern, deckEdge, progress)
                        : stern - forward * 3f + new float2(forward.y, -forward.x) * (i % 2 == 0 ? 4f : -4f);
                    Instructions.Add(id, new TransportInstruction
                    {
                        Order = TransportGoal(goal, map.CellSize), Boarding = landing
                    });
                }
                deck.Activity = state.Phase switch
                {
                    AtlasCarrierPhase.Landing => AtlasCarrierDeckActivity.Landing,
                    AtlasCarrierPhase.Launching => AtlasCarrierDeckActivity.Launching,
                    _ => AtlasCarrierDeckActivity.None
                };
                deck.RunwayProgress = state.Phase == AtlasCarrierPhase.Idle ? 0 :
                    math.saturate(1f - (float)state.PhaseTicksRemaining /
                        (state.Phase == AtlasCarrierPhase.Landing ? CarrierLandingTicks : CarrierLaunchTicks));
                Manager.SetComponentData(host.Entity, state);
                Manager.SetComponentData(host.Entity, deck);
            }
        }
    }
}

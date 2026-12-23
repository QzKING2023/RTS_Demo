using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public partial struct LandCombatSystem
    {
        private void ApplyHandovers(ref SystemState state, DynamicBuffer<AtlasHandoverCommand> transfers, uint tick,
            NativeHashSet<uint> resumedPasses)
        {
            var manager = state.EntityManager;
            var seats = SystemAPI.GetSingletonBuffer<SeatState>(true);
            var catalog = SystemAPI.GetSingleton<UnitCatalogSingleton>().Catalog;
            using var live = new NativeHashMap<uint, Entity>(math.max(bodies.Length, transfers.Length * 2), Allocator.Temp);
            foreach (var (id, hp, entity) in SystemAPI.Query<RefRO<SimId>, RefRO<Health>>().WithEntityAccess())
                if (hp.ValueRO.Current > 0) live.TryAdd(id.ValueRO.Value, entity);

            // 先更新舱单，统一回放结构变更，再收集本刻参与战斗的单位。
            using var commands = new EntityCommandBuffer(Allocator.Temp);
            transfers.AsNativeArray().Sort();
            foreach (var transfer in transfers)
            {
                if (!live.TryGetValue(transfer.HostSimId, out var host) ||
                    !live.TryGetValue(transfer.PassengerSimId, out var passenger) ||
                    !manager.HasBuffer<EmbarkedPassenger>(host) || manager.HasComponent<FactoryEgress>(host) ||
                    manager.HasComponent<EmbarkedState>(host)) continue;
                var owner = manager.GetComponentData<UnitSeatTeam>(host);
                bool eliminated = false;
                foreach (var seat in seats)
                    if (seat.SeatIndex == owner.SeatIndex && seat.LiveCores <= 0) eliminated = true;
                if (eliminated) continue;

                var identity = manager.GetComponentData<UnitIdentity>(host);
                var kind = AtlasContainerRules.HostKindOf(identity);
                var manifest = manager.GetBuffer<EmbarkedPassenger>(host);
                if (transfer.Kind == AtlasHandoverKind.Embark)
                {
                    var unit = manager.GetComponentData<UnitIdentity>(passenger);
                    byte seat = manager.GetComponentData<UnitSeatTeam>(passenger).SeatIndex;
                    bool site = manager.HasComponent<AtlasBuilding>(passenger) &&
                        manager.GetComponentData<AtlasBuilding>(passenger).IsSite;
                    bool leaving = manager.HasComponent<FactoryEgress>(passenger);
                    bool aboard = manager.HasComponent<EmbarkedState>(passenger);
                    // 此处接收已完成的交接。受损条件在申请泊位时检查。
                    bool eligible = kind == EmbarkHostKind.AirTransport
                        ? AtlasContainerRules.CanEmbarkTransport(identity, owner.SeatIndex, unit, seat, true, site, leaving, aboard)
                        : AtlasContainerRules.CanDockCarrier(identity, owner.SeatIndex, unit, seat, true, site, leaving, aboard,
                            requireDamaged: false, currentHp: manager.GetComponentData<Health>(passenger).Current,
                            maxHp: catalog.Value.GetByIndex(unit.CatalogIndex).Combat.MaxHealth);
                    byte weight = AtlasContainerRules.SlotWeightOf(unit.Tier);
                    if (!eligible || !AtlasContainerRules.HasRoom(identity.UnitId, manifest, weight)) continue;
                    manifest.Add(new EmbarkedPassenger
                    {
                        PassengerEntity = passenger, PassengerSimId = transfer.PassengerSimId,
                        SlotWeight = weight, Sequence = transfer.Sequence
                    });
                    // 交接命令以稳定编号仲裁，舱单仍按实际批次和批内次序排列。
                    if (manifest.Length > 1 && manifest[manifest.Length - 2].Sequence > transfer.Sequence)
                        manifest.AsNativeArray().Sort();
                    commands.AddComponent(passenger, new EmbarkedState
                    {
                        HostEntity = host, HostSimId = transfer.HostSimId, HostKind = kind,
                        SlotWeight = weight, Sequence = transfer.Sequence, EmbarkTick = tick
                    });
                    if (kind == EmbarkHostKind.AircraftCarrier)
                        commands.AddComponent(passenger, new CarrierRepairRemainder());
                    if (manager.HasComponent<WorkAssignment>(passenger)) commands.SetComponent(passenger, new WorkAssignment());
                }
                else
                {
                    if (!manager.HasComponent<EmbarkedState>(passenger)) continue;
                    var aboard = manager.GetComponentData<EmbarkedState>(passenger);
                    if (aboard.HostEntity != host || aboard.HostSimId != transfer.HostSimId || aboard.HostKind != kind ||
                        transfer.Kind != (kind == EmbarkHostKind.AirTransport
                            ? AtlasHandoverKind.Disembark : AtlasHandoverKind.CarrierLaunch)) continue;
                    int index = 0;
                    while (index < manifest.Length && manifest[index].PassengerEntity != passenger) index++;
                    if (index == manifest.Length) continue;
                    manifest.RemoveAt(index);
                    commands.RemoveComponent<EmbarkedState>(passenger);
                    commands.SetComponent(passenger, transfer.TargetPose);
                    var weapon = manager.GetComponentData<WeaponState>(passenger);
                    if (transfer.Kind == AtlasHandoverKind.CarrierLaunch)
                    {
                        if (weapon.BreakingAway) resumedPasses.Add(transfer.PassengerSimId);
                        commands.RemoveComponent<CarrierRepairRemainder>(passenger);
                        uint dockedTicks = tick > aboard.EmbarkTick ? tick - aboard.EmbarkTick : 0;
                        if (weapon.NextFireTick > aboard.EmbarkTick) weapon.NextFireTick += dockedTicks;
                        for (int k = 0; k < weapon.Additional.Length; k++)
                        {
                            var mount = weapon.Additional[k];
                            if (mount.NextFireTick > aboard.EmbarkTick) mount.NextFireTick += dockedTicks;
                            weapon.Additional[k] = mount;
                        }
                    }
                    weapon.TargetId = 0;
                    // 卸载位置是新的静止起点，不能把运输距离当成火炮自行移动。
                    weapon.PreviousPosition = transfer.TargetPose.Position;
                    weapon.PreviousHeading = transfer.TargetPose.HeadingRadians;
                    commands.SetComponent(passenger, weapon);
                }
                commands.SetComponent(passenger, new TeamIntel());
                commands.SetComponent(passenger, new LandOrder());
                // 同一乘员在一个模拟步内只能完成一次交接。
                live.Remove(transfer.PassengerSimId);
            }
            transfers.Clear();
            if (!commands.IsEmpty) commands.Playback(manager);
        }

        private static void LosePassengers(ref SystemState state, ref EntityCommandBuffer ecb, in Body host,
            ref MapBlueprintBlob map, ref UnitCatalogBlob catalog, uint tick, DynamicBuffer<SeatLedger> ledger,
            DynamicBuffer<BattlefieldLoss> losses, DynamicBuffer<AtlasCollateralLoss> collateral)
        {
            var manager = state.EntityManager;
            var manifest = manager.GetBuffer<EmbarkedPassenger>(host.Entity);
            ecb.RemoveComponent<EmbarkedPassenger>(host.Entity);
            if (manager.HasComponent<AtlasCarrierState>(host.Entity))
            {
                ecb.RemoveComponent<AtlasCarrierState>(host.Entity);
                ecb.RemoveComponent<AtlasCarrierDeckState>(host.Entity);
                ecb.RemoveComponent<AtlasCarrierQueueEntry>(host.Entity);
                ecb.RemoveComponent<AtlasCarrierLaunchEntry>(host.Entity);
            }
            if (manifest.Length == 0) return;
            var pose = host.Pose;
            MapQuery.TryGetSurfaceHeight(ref map, pose.Position, out float ground);
            pose.Elevation = math.max(ground, map.WaterY);
            manifest.AsNativeArray().Sort();
            foreach (var entry in manifest)
            {
                var unit = entry.PassengerEntity;
                if (!manager.HasComponent<Health>(unit) || !manager.HasComponent<EmbarkedState>(unit) ||
                    manager.GetComponentData<EmbarkedState>(unit).HostEntity != host.Entity) continue;
                var identity = manager.GetComponentData<UnitIdentity>(unit);
                var passenger = new Body
                {
                    Entity = unit, Id = entry.PassengerSimId, Owner = manager.GetComponentData<UnitSeatTeam>(unit),
                    Def = catalog.GetByIndex(identity.CatalogIndex), Pose = pose
                };
                passenger.Def.Identity = identity;
                ecb.SetComponent(unit, pose);
                MatchResolution.Convert(ref ecb, passenger, ledger);
                ecb.RemoveComponent<EmbarkedState>(unit);
                if (manager.HasComponent<CarrierRepairRemainder>(unit))
                    ecb.RemoveComponent<CarrierRepairRemainder>(unit);
                if (manager.HasComponent<EnergyShield>(unit)) ecb.RemoveComponent<EnergyShield>(unit);
                if (manager.HasComponent<EnergyConsumer>(unit)) ecb.RemoveComponent<EnergyConsumer>(unit);
                if (manager.HasComponent<WorkAssignment>(unit)) ecb.RemoveComponent<WorkAssignment>(unit);
                RemoveLayers(ref state, ref ecb, unit);
                float mass = passenger.Def.Combat.MassCost;
                if (losses.IsCreated && !host.ClearedByElimination)
                    losses.Add(new BattlefieldLoss
                    {
                        SimId = passenger.Id, Seat = passenger.Owner.SeatIndex, Position = pose.Position, Mass = mass
                    });
                if (collateral.IsCreated)
                    collateral.Add(new AtlasCollateralLoss
                    {
                        PassengerSimId = passenger.Id, HostSimId = host.Id, Tick = tick,
                        PassengerSeat = passenger.Owner.SeatIndex, UnitId = identity.UnitId, MassCost = mass,
                        KillerSeat = host.ClearedByElimination ? byte.MaxValue : host.FatalSourceSeat,
                        ClearedByElimination = host.ClearedByElimination
                    });
            }
        }
    }
}

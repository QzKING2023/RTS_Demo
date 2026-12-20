using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using RtsDemo.AI;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;

namespace RtsDemo.Tests
{
    // Test verification only. Hash semantic fields, never ECS handles or struct padding.
    public sealed class TickDigest
    {
        enum Category { Match, Space, Seats, Units, Movement, Intel, Economy, Orders, Faction, Combat, Events, Count }
        readonly ulong[] hashes = new ulong[(int)Category.Count];
        readonly uint tick;

        TickDigest(uint tick)
        {
            this.tick = tick;
            Array.Fill(hashes, 14695981039346656037UL);
        }

        public static string FirstDifference(IReadOnlyList<TickDigest> expected, IReadOnlyList<TickDigest> actual)
        {
            for (int i = 0; i < Math.Max(expected.Count, actual.Count); i++)
            {
                if (i >= expected.Count) return $"Tick {actual[i].tick} unexpected";
                if (i >= actual.Count) return $"Tick {expected[i].tick} missing";
                var a = expected[i];
                var b = actual[i];
                if (a.tick < b.tick) return $"Tick {a.tick} missing, got {b.tick}";
                if (a.tick > b.tick) return $"Tick {b.tick} unexpected, expected {a.tick}";
                if (a.FirstCategoryDifference(b) is { } diff)
                    return $"Tick {a.tick} {diff.Item}: {diff.Left} != {diff.Right}";
            }
            return null;
        }

        internal (string Item, string Left, string Right)? FirstCategoryDifference(TickDigest other)
        {
            for (int i = 0; i < hashes.Length; i++)
                if (hashes[i] != other.hashes[i])
                    return (((Category)i).ToString(), hashes[i].ToString("X16"), other.hashes[i].ToString("X16"));
            return null;
        }

        public static string CsvHeader { get; } = "Tick," + string.Join(",", Enum.GetNames(typeof(Category)), 0, (int)Category.Count);

        public string CsvRow()
        {
            var text = new StringBuilder(200);
            text.Append(tick);
            foreach (ulong value in hashes) text.Append(',').Append(value.ToString("X16"));
            return text.ToString();
        }

        internal static string Csv(IEnumerable<TickDigest> ticks)
        {
            var text = new StringBuilder(CsvHeader).Append('\n');
            foreach (var row in ticks) text.Append(row.CsvRow()).Append('\n');
            return text.ToString();
        }

        // 同一局逐刻读取。另一个 CaptureBattle 重载仍支持在任意时刻独立获取完整快照。
        public sealed class BattleHistory
        {
            World world;
            Entity entity;
            uint nextTick, version;
            byte[] saved = Array.Empty<byte>();
            int count, length;

            internal void Record(EntityManager manager, Entity match, TickDigest digest)
            {
                world ??= manager.World;
                if (nextTick == 0) entity = match;
                if (world != manager.World || entity != match || digest.tick != nextTick)
                    throw new InvalidOperationException($"必须从同一局的第零刻连续记录，期望第 {nextTick} 刻，实际为第 {digest.tick} 刻。");
                var handle = manager.GetBufferTypeHandle<AiDoctrineEvent>(true);
                uint current = manager.GetChunk(match).GetChangeVersion(ref handle);
                var rows = manager.GetBuffer<AiDoctrineEvent>(match, true);
                digest.Append(Category.Events, rows.Length);
                if (current != version || count != rows.Length)
                {
                    // 只有两个写入点，都只在末尾追加。写入时检查同一缓冲的旧前缀。
                    // 字节比较仅检查本地数据是否被改写，两个世界之间仍按每个公开字段比较。
                    var bytes = MemoryMarshal.AsBytes(rows.AsNativeArray().AsReadOnlySpan());
                    if (bytes.Length < length || !bytes.Slice(0, length).SequenceEqual(saved.AsSpan(0, length)))
                        throw new InvalidOperationException($"第 {digest.tick} 刻先前的观战事件被删除、改写或调换顺序。");
                    for (int i = count; i < rows.Length; i++)
                    {
                        var row = rows[i];
                        if (row.Sequence != i + 1 || row.Tick != digest.tick)
                            throw new InvalidOperationException($"第 {digest.tick} 刻观战事件 {i + 1} 的序号或时刻错误。");
                        digest.Append(Category.Events, row);
                    }
                    if (saved.Length < bytes.Length) Array.Resize(ref saved, Math.Max(bytes.Length, saved.Length * 2));
                    bytes.Slice(length).CopyTo(saved.AsSpan(length));
                    count = rows.Length;
                    length = bytes.Length;
                    version = current;
                }
                nextTick++;
            }
        }

        public static TickDigest CaptureBattle(EntityManager manager, Entity match) => CaptureBattle(manager, match, null);

        public static TickDigest CaptureBattle(EntityManager manager, Entity match, BattleHistory history)
        {
            var digest = Capture(manager, match, history);
            digest.Buffer<AtlasTacticalObservation>(manager, match, Category.Intel);
            digest.Buffer<AtlasTacticalOption>(manager, match, Category.Orders);
            digest.Buffer<AtlasTacticalDecision>(manager, match, Category.Orders);
            digest.Buffer<AtlasSupportEvent>(manager, match, Category.Events);
            digest.Buffer<DepositSettlement>(manager, match, Category.Economy);
            digest.Buffer<AtlasFactoryDecision>(manager, match, Category.Orders);
            digest.Buffer<AtlasFactoryOption>(manager, match, Category.Orders);
            digest.Buffer<FactoryRetoolReceipt>(manager, match, Category.Orders);
            // 实体句柄随世界不同。核对交付的订单、编号、科技阶梯及实体实际对应的模拟编号。
            if (manager.HasBuffer<ProductionDelivery>(match))
            {
                var deliveries = manager.GetBuffer<ProductionDelivery>(match, true);
                digest.Append(Category.Orders, deliveries.Length);
                foreach (var row in deliveries)
                {
                    digest.Append(Category.Orders, row.OrderId);
                    digest.Append(Category.Orders, row.SimId);
                    digest.Append(Category.Orders, row.Tier);
                    digest.Component<SimId>(manager, row.Unit, Category.Orders);
                }
            }
            else digest.Append(Category.Orders, -1);
            digest.Buffer<ProjectileEvidence>(manager, match, Category.Combat);
            digest.Buffer<ProjectileEnd>(manager, match, Category.Combat);
            digest.Buffer<BattlefieldLoss>(manager, match, Category.Combat);
            return digest;
        }

        public static TickDigest Capture(EntityManager manager, Entity match) => Capture(manager, match, null);

        static TickDigest Capture(EntityManager manager, Entity match, BattleHistory history)
        {
            var state = manager.GetComponentData<MatchState>(match);
            var digest = new TickDigest(state.Tick);
            digest.Append(Category.Match,state);
            digest.SpaceInputs(manager);
            digest.Component<LargeMatchMacroConfig>(manager,match,Category.Match);
            digest.Component<StrategicAiSeed>(manager,match,Category.Match);
            if (manager.HasComponent<EndgameCoreFocus>(match))
                foreach (uint target in manager.GetComponentData<EndgameCoreFocus>(match).BySeat)
                    digest.Append(Category.Orders,target);

            // Buffer order is established by the simulation (seat, shot, order and event IDs).
            digest.Buffer<SeatState>(manager,match,Category.Seats);
            digest.Buffer<AiControlledSeat>(manager,match,Category.Seats);
            if (manager.HasComponent<FactoryLossRules>(match))
                digest.Append(Category.Seats, manager.GetComponentData<FactoryLossRules>(match));
            if (manager.HasComponent<ContactTargetingRules>(match))
                digest.Append(Category.Seats, manager.GetComponentData<ContactTargetingRules>(match));
            digest.Buffer<SeatEconomy>(manager,match,Category.Economy);
            digest.Buffer<WorkOrder>(manager,match,Category.Orders);
            digest.Buffer<FactoryRetoolCommand>(manager,match,Category.Orders);
            digest.Buffer<DeploySubCoreCommand>(manager,match,Category.Orders);
            digest.Buffer<AmalgamFissionCommand>(manager,match,Category.Orders);
            digest.Buffer<LatticeLink>(manager,match,Category.Faction);
            digest.Buffer<Projectile>(manager,match,Category.Combat);
            digest.Buffer<LaserLance>(manager,match,Category.Combat);
            digest.Buffer<SeatLedger>(manager,match,Category.Combat);
            digest.Buffer<DoctrineOutcome>(manager,match,Category.Events);
            if (history == null) digest.Buffer<AiDoctrineEvent>(manager,match,Category.Events);
            else history.Record(manager, match, digest);

            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<SimId>());
            using var roots = query.ToEntityArray(Allocator.Temp);
            using var ids = query.ToComponentDataArray<SimId>(Allocator.Temp);
            var sorted = new (uint id, Entity entity)[roots.Length];
            for (int i = 0; i < roots.Length; i++) sorted[i] = (ids[i].Value, roots[i]);
            Array.Sort(sorted, (a,b) => a.id.CompareTo(b.id));
            foreach (var (id, entity) in sorted)
            {
                digest.Append(Category.Units,id);
                digest.Component<UnitIdentity>(manager,entity,Category.Units);
                digest.Component<UnitSeatTeam>(manager,entity,Category.Units);
                digest.Component<Health>(manager,entity,Category.Units);
                digest.Component<Wreckage>(manager,entity,Category.Units);
                digest.Append(Category.Movement,id);
                digest.Component<UnitPose>(manager,entity,Category.Movement);
                digest.Component<LandOrder>(manager,entity,Category.Movement);
                digest.Component<TeamIntel>(manager,entity,Category.Intel);
                digest.Component<WorkAssignment>(manager,entity,Category.Orders);
                digest.Component<EnergyConsumer>(manager,entity,Category.Economy);
                digest.Component<MotherMassState>(manager,entity,Category.Faction);
                digest.Component<SiphonCystState>(manager,entity,Category.Faction);
                digest.Component<LatticeConnection>(manager,entity,Category.Faction);
                digest.Component<WarGateState>(manager,entity,Category.Faction);
                digest.Component<UniversalFactoryState>(manager,entity,Category.Faction);
                digest.Component<EnergyShield>(manager,entity,Category.Combat);
                digest.Component<UnitTurretYaw>(manager,entity,Category.Combat);
                digest.Component<WeaponState>(manager,entity,Category.Combat);
            }
            return digest;
        }

        // Every capture is self-contained, including comparisons starting mid-match.
        // Hash the sources of traversal data, not derived fields or cache offsets.
        void SpaceInputs(EntityManager manager)
        {
            using var maps = manager.CreateEntityQuery(ComponentType.ReadOnly<MapBlueprintSingleton>());
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            Append(Category.Space, map.Size);
            Append(Category.Space, map.CellSize);
            Append(Category.Space, map.Elevations);
            for (int i = 0; i < map.Cells.Length; i++) Append(Category.Space, map.Cells[i]);

            using var catalogs = manager.CreateEntityQuery(ComponentType.ReadOnly<UnitCatalogSingleton>());
            ref var catalog = ref catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value;
            Append(Category.Space, catalog.Count);
            // UnitCatalogBlob bakes in Unit ID order, independent of asset and entity order.
            for (int i = 0; i < catalog.Count; i++)
            {
                var def = catalog.GetByIndex(i);
                Append(Category.Space, def.Identity.UnitId);
                Append(Category.Space, def.Identity.Domain);
                Append(Category.Space, def.ChassisRadius);
                Append(Category.Space, def.Space);
                Append(Category.Space, def.Flight);
            }
        }

        void Component<T>(EntityManager manager, Entity entity, Category category) where T : unmanaged, IComponentData
        {
            bool present = manager.HasComponent<T>(entity);
            Append(category,present);
            if (present) Append(category,manager.GetComponentData<T>(entity));
        }

        void Buffer<T>(EntityManager manager, Entity match, Category category) where T : unmanaged, IBufferElementData
        {
            if (!manager.HasBuffer<T>(match))
            {
                Append(category,-1);
                return;
            }
            var rows = manager.GetBuffer<T>(match,true);
            Append(category,rows.Length);
            foreach (var row in rows) Append(category,row);
        }

        void Append<T>(Category category,T value)
        {
            ref ulong hash = ref hashes[(int)category];
            hash = Fields<T>.Mix(hash,value);
        }

        // Compile once per type to cover all public fields without boxing every unit every tick.
        static class Fields<T>
        {
            public static readonly Func<ulong,T,ulong> Mix = Compile();

            static Func<ulong,T,ulong> Compile()
            {
                var seed = Expression.Parameter(typeof(ulong));
                var value = Expression.Parameter(typeof(T));
                return Expression.Lambda<Func<ulong,T,ulong>>(Visit(seed,value),seed,value).Compile();
            }

            static Expression Visit(Expression hash, Expression value)
            {
                var type = value.Type;
                if (type == typeof(float))
                    value = Expression.Call(typeof(BitConverter),nameof(BitConverter.SingleToInt32Bits),null,value);
                else if (type == typeof(double))
                    value = Expression.Call(typeof(BitConverter),nameof(BitConverter.DoubleToInt64Bits),null,value);
                else if (type == typeof(bool))
                    value = Expression.Condition(value,Expression.Constant(1),Expression.Constant(0));
                else if (type == typeof(Entity) || !type.IsValueType)
                    throw new InvalidOperationException($"Unstable simulation identity: {type}");
                else if (!type.IsPrimitive && !type.IsEnum)
                {
                    // 支援摘要通过只读属性公开。只在支援事件读取，沿用其他历史事件的原有摘要。
                    if (type == typeof(AiDoctrineEvent))
                    {
                        var kind = Expression.Field(value, nameof(AiDoctrineEvent.EventKind));
                        hash = Expression.Condition(Expression.Equal(kind, Expression.Constant(AiEventKind.Support)),
                            Visit(hash, Expression.Property(value, nameof(AiDoctrineEvent.Support))), hash);
                    }
                    foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
                    {
                        if (type == typeof(UniversalFactoryState) && field.Name == nameof(UniversalFactoryState.RetoolFlashTicks))
                            continue;
                        hash = Visit(hash,Expression.Field(value,field));
                    }
                    return hash;
                }
                return Expression.Multiply(Expression.ExclusiveOr(hash,Expression.Convert(value,typeof(ulong))),
                    Expression.Constant(1099511628211UL));
            }
        }
    }
}

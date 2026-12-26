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
    public sealed partial class TickDigest
    {
        enum Category { Match, Space, Seats, Units, Movement, Intel, Economy, Orders, Faction, Combat, Events, Count }
        enum CaptureKind { State, Battle, Both }
        readonly ulong[] hashes = new ulong[(int)Category.Count];
        readonly uint tick;
        readonly bool bulkRead;
        bool continuous;

        TickDigest(uint tick, bool bulkRead)
        {
            this.tick = tick;
            this.bulkRead = bulkRead;
            Array.Fill(hashes, 14695981039346656037UL);
        }

        TickDigest(TickDigest source)
        {
            tick = source.tick;
            bulkRead = source.bulkRead;
            continuous = source.continuous;
            source.hashes.CopyTo(hashes, 0);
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

        // 段末的状态摘要包含累计观战事件，但命中和损失只保留一刻。沿用逐字段散列，避开实体句柄。
        public sealed class CombatWindow
        {
            readonly TickDigest digest = new TickDigest(0, true) { continuous = true };
            public int Launches { get; private set; }
            public int Hits { get; private set; }
            public int BeamHits { get; private set; }
            public int Losses { get; private set; }
            public uint FirstHit { get; private set; }
            public uint FirstLoss { get; private set; }
            public string Hash => digest.hashes[(int)Category.Combat].ToString("X16");

            public void Record(EntityManager manager, Entity match, uint tick)
            {
                const Category c = Category.Combat;
                digest.Append(c, tick);
                var shots = manager.GetBuffer<ProjectileEvidence>(match, true);
                digest.Append(c, shots.Length);
                foreach (var shot in shots)
                {
                    digest.Append(c, shot);
                    if (shot.Kind == ProjectileEvent.Launch) Launches++;
                    if (shot.Kind == ProjectileEvent.Hit) Hits++;
                }
                var losses = manager.GetBuffer<BattlefieldLoss>(match, true);
                digest.Append(c, losses.Length);
                Losses += losses.Length;
                foreach (var loss in losses) digest.Append(c, loss);
                foreach (var sample in manager.GetBuffer<CombatSample>(match, true))
                {
                    if (!sample.Beam || sample.Collision != ProjectileImpact.Body) continue;
                    digest.Append(c, sample.Round);
                    digest.Append(c, sample.Unit);
                    digest.Append(c, sample.Point);
                    BeamHits++;
                }
                digest.Append(c, BeamHits);
                if (FirstHit == 0 && Hits + BeamHits > 0) FirstHit = tick;
                if (FirstLoss == 0 && Losses > 0) FirstLoss = tick;
            }
        }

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
            readonly UnitBatch units;
            World world;
            Entity entity;
            uint nextTick, version;
            bool writtenAtLastSample;
            byte[] saved = Array.Empty<byte>();
            int count, length;
            byte[] savedCells;
            ulong mapHeader, mapResult;

            public BattleHistory(bool reference = false)
            {
                if (!reference) units = new UnitBatch();
            }

            internal bool BulkRead => units != null;
            internal void ReadUnits(EntityManager manager, EntityQuery query, TickDigest digest) =>
                units.Read(manager, query, digest);

            internal void ReadCells(TickDigest digest, ReadOnlySpan<MapCell> cells)
            {
                // 同一地址也可能换图。地形参数和所有格子都相同时才可复用先前的逐字段结果。
                ref ulong hash = ref digest.hashes[(int)Category.Space];
                var bytes = MemoryMarshal.AsBytes(cells);
                if (savedCells != null && mapHeader == hash && bytes.SequenceEqual(savedCells))
                {
                    hash = mapResult;
                    return;
                }
                mapHeader = hash;
                for (int i = 0; i < cells.Length; i++) digest.Append(Category.Space, cells[i]);
                mapResult = hash;
                if (savedCells == null || savedCells.Length != bytes.Length) savedCells = new byte[bytes.Length];
                bytes.CopyTo(savedCells);
            }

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
                // 同一次系统更新内多次写入共享版本号，直接改动后也可能先推进系统再来取样。
                // 正常更新间隔内若无人取得写权限，仍不必反复扫描整局记录。
                bool writtenNow = BulkRead && current == manager.GlobalSystemVersion;
                if (current != version || count != rows.Length || writtenNow || writtenAtLastSample)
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
                writtenAtLastSample = writtenNow;
                nextTick++;
            }
        }

        public static TickDigest CaptureBattle(EntityManager manager, Entity match) => CaptureBattle(manager, match, null);

        public static TickDigest CaptureBattle(EntityManager manager, Entity match, BattleHistory history) =>
            CaptureCore(manager, match, history, CaptureKind.Battle, out _);

        // 前 600 刻还要比对记录开关，返回连续战报摘要，同时给出同一刻的完整模拟状态。
        public static TickDigest CaptureBattle(EntityManager manager, Entity match, BattleHistory history,
            out TickDigest state)
        {
            if (history?.BulkRead == true)
                return CaptureCore(manager, match, history, CaptureKind.Both, out state);
            state = Capture(manager, match);
            return CaptureBattle(manager, match, history);
        }

        static void BattleBuffers(EntityManager manager, Entity match, TickDigest digest)
        {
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
        }

        public static TickDigest Capture(EntityManager manager, Entity match) => Capture(manager, match, null);

        // 记录开关对照始终读全部事件，仅借用临时数组，不消耗连续复盘的下一刻。
        public static TickDigest Capture(EntityManager manager, Entity match, BattleHistory history) =>
            CaptureCore(manager, match, history, CaptureKind.State, out _);

        static TickDigest CaptureCore(EntityManager manager, Entity match, BattleHistory history, CaptureKind kind,
            out TickDigest fullState)
        {
            var state = manager.GetComponentData<MatchState>(match);
            var digest = new TickDigest(state.Tick, history?.BulkRead == true);
            digest.Append(Category.Match,state);
            digest.SpaceInputs(manager, history);
            digest.Component<LargeMatchMacroConfig>(manager,match,Category.Match);
            digest.Component<StrategicAiSeed>(manager,match,Category.Match);
            if (manager.HasComponent<EndgameCoreFocus>(match))
                foreach (uint target in manager.GetComponentData<EndgameCoreFocus>(match).BySeat)
                    digest.Append(Category.Orders,target);

            // Buffer order is established by the simulation (seat, shot, order and event IDs).
            digest.Buffer<SeatState>(manager,match,Category.Seats);
            digest.Buffer<AiControlledSeat>(manager,match,Category.Seats);
            if (manager.HasComponent<ContactTargetingRules>(match))
                digest.Append(Category.Seats, manager.GetComponentData<ContactTargetingRules>(match));
            digest.Buffer<SeatEconomy>(manager,match,Category.Economy);
            digest.Buffer<WorkOrder>(manager,match,Category.Orders);
            digest.Buffer<FactoryRetoolCommand>(manager,match,Category.Orders);
            digest.Buffer<AtlasRelocationCommand>(manager,match,Category.Orders);
            digest.Buffer<DeploySubCoreCommand>(manager,match,Category.Orders);
            digest.Buffer<AmalgamFissionCommand>(manager,match,Category.Orders);
            digest.Buffer<LatticeLink>(manager,match,Category.Faction);
            digest.Buffer<Projectile>(manager,match,Category.Combat);
            digest.Buffer<LaserLance>(manager,match,Category.Combat);
            digest.Buffer<SeatLedger>(manager,match,Category.Combat);
            digest.Buffer<DoctrineOutcome>(manager,match,Category.Events);
            ulong eventPrefix = kind == CaptureKind.Both ? digest.hashes[(int)Category.Events] : 0;
            if (kind == CaptureKind.State || history == null) digest.Buffer<AiDoctrineEvent>(manager,match,Category.Events);
            else history.Record(manager, match, digest);

            using var query = manager.CreateEntityQuery(ComponentType.ReadOnly<SimId>());
            if (digest.bulkRead) history.ReadUnits(manager, query, digest);
            else digest.ReferenceUnits(manager, query);

            fullState = null;
            if (kind == CaptureKind.Both)
            {
                // 单位不写事件。先保留战报附加字段之前的状态，仅重算全量事件这一列。
                fullState = new TickDigest(digest);
                fullState.hashes[(int)Category.Events] = eventPrefix;
                fullState.Buffer<AiDoctrineEvent>(manager, match, Category.Events);
            }
            if (kind != CaptureKind.State) BattleBuffers(manager, match, digest);
            return digest;
        }

        // Every capture is self-contained, including comparisons starting mid-match.
        // Hash the sources of traversal data, not derived fields or cache offsets.
        void SpaceInputs(EntityManager manager, BattleHistory history)
        {
            using var maps = manager.CreateEntityQuery(ComponentType.ReadOnly<MapBlueprintSingleton>());
            ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
            Append(Category.Space, map.Size);
            Append(Category.Space, map.CellSize);
            Append(Category.Space, map.Elevations);
            continuous = map.HeightField.IsCreated;
            if (continuous) Append(Category.Space, map.HeightField.Digest);
            if (bulkRead) history.ReadCells(this, map.Cells.AsSpan());
            else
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
            int length = rows.Length;
            Append(category,length);
            if (!bulkRead)
            {
                foreach (var row in rows) Append(category,row);
                return;
            }
            if (length == 0) return;
            var data = rows.AsNativeArray().AsReadOnlySpan();
            for (int i = 0; i < data.Length; i++) Append(category, data[i]);
        }

        void Append<T>(Category category,T value)
        {
            ref ulong hash = ref hashes[(int)category];
            hash = !continuous
                ? Fields<T>.Legacy(hash, value) : Fields<T>.Mix(hash, value);
        }

        // Compile once per type to cover all public fields without boxing every unit every tick.
        static class Fields<T>
        {
            public static readonly Func<ulong,T,ulong> Mix = Compile(true);
            public static readonly Func<ulong,T,ulong> Legacy =
                typeof(T) == typeof(TeamIntel) || typeof(T) == typeof(UnitPose) ? Compile(false) : Mix;

            static Func<ulong,T,ulong> Compile(bool continuous)
            {
                var seed = Expression.Parameter(typeof(ulong));
                var value = Expression.Parameter(typeof(T));
                return Expression.Lambda<Func<ulong,T,ulong>>(Visit(seed,value,continuous),seed,value).Compile();
            }

            static Expression Visit(Expression hash, Expression value, bool continuous)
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
                            Visit(hash, Expression.Property(value, nameof(AiDoctrineEvent.Support)), continuous), hash);
                    }
                    foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public))
                    {
                        if (type == typeof(UniversalFactoryState) && field.Name == nameof(UniversalFactoryState.RetoolFlashTicks))
                            continue;
                        // 旧图连零值也不能多混入一次。两队都保持探测方式、位置、速度的原顺序。
                        if (!continuous && (type == typeof(IntelEcho) && field.Name == nameof(IntelEcho.Domain) ||
                            type == typeof(UnitPose) && field.Name == nameof(UnitPose.Surfaced)))
                            continue;
                        hash = Visit(hash,Expression.Field(value,field),continuous);
                    }
                    return hash;
                }
                return Expression.Multiply(Expression.ExclusiveOr(hash,Expression.Convert(value,typeof(ulong))),
                    Expression.Constant(1099511628211UL));
            }
        }
    }
}

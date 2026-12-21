using System;
using System.Collections.Generic;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;

namespace RtsDemo.Tests
{
    public sealed partial class TickDigest
    {
        // 两种读法共用一份字段顺序。参考实现逐个实体读取，批量读取只在建表时走一次这里。
        interface IUnitFields
        {
            void Id(Category category);
            void Component<T>(Category category) where T : unmanaged, IComponentData;
        }

        static void UnitFields<T>(T unit) where T : IUnitFields
        {
            unit.Id(Category.Units);
            unit.Component<UnitIdentity>(Category.Units);
            unit.Component<UnitSeatTeam>(Category.Units);
            unit.Component<Health>(Category.Units);
            unit.Component<Wreckage>(Category.Units);
            unit.Id(Category.Movement);
            unit.Component<UnitPose>(Category.Movement);
            unit.Component<LandOrder>(Category.Movement);
            unit.Component<FactoryEgress>(Category.Movement);
            unit.Component<FactoryRally>(Category.Movement);
            unit.Component<TeamIntel>(Category.Intel);
            unit.Component<WorkAssignment>(Category.Orders);
            unit.Component<EnergyConsumer>(Category.Economy);
            unit.Component<MotherMassState>(Category.Faction);
            unit.Component<SiphonCystState>(Category.Faction);
            unit.Component<LatticeConnection>(Category.Faction);
            unit.Component<WarGateState>(Category.Faction);
            unit.Component<UniversalFactoryState>(Category.Faction);
            unit.Component<AtlasBuilding>(Category.Faction);
            unit.Component<EnergyShield>(Category.Combat);
            unit.Component<UnitTurretYaw>(Category.Combat);
            unit.Component<WeaponState>(Category.Combat);
        }

        readonly struct EntityFields : IUnitFields
        {
            readonly TickDigest digest;
            readonly EntityManager manager;
            readonly Entity entity;
            readonly uint id;

            public EntityFields(TickDigest digest, EntityManager manager, Entity entity, uint id)
            {
                this.digest = digest;
                this.manager = manager;
                this.entity = entity;
                this.id = id;
            }

            public void Id(Category category) => digest.Append(category, id);
            public void Component<T>(Category category) where T : unmanaged, IComponentData =>
                digest.Component<T>(manager, entity, category);
        }

        void ReferenceUnits(EntityManager manager, EntityQuery query)
        {
            using var roots = query.ToEntityArray(Allocator.Temp);
            using var ids = query.ToComponentDataArray<SimId>(Allocator.Temp);
            var sorted = new (uint id, Entity entity)[roots.Length];
            for (int i = 0; i < roots.Length; i++) sorted[i] = (ids[i].Value, roots[i]);
            Array.Sort(sorted, (a,b) => a.id.CompareTo(b.id));
            foreach (var (id, entity) in sorted) UnitFields(new EntityFields(this, manager, entity, id));
        }

        sealed class UnitBatch : IUnitFields
        {
            struct Row
            {
                public uint Id;
                public int Chunk, Offset;
            }

            readonly List<Column> columns = new();
            readonly int[] starts = new int[256];
            Row[] rows = Array.Empty<Row>(), scratch = Array.Empty<Row>();

            public UnitBatch() => UnitFields(this);
            public void Id(Category category) => columns.Add(new IdColumn(category));
            public void Component<T>(Category category) where T : unmanaged, IComponentData =>
                columns.Add(new ComponentColumn<T>(category));

            // 只复用托管数组的容量。即使两次读取在同一刻，分块、编号和组件也要全部重读。
            public void Read(EntityManager manager, EntityQuery query, TickDigest digest)
            {
                query.CompleteDependency();
                int count = query.CalculateEntityCount();
                if (count == 0) return;
                using var chunks = query.ToArchetypeChunkArray(Allocator.Temp);
                var source = chunks.AsReadOnlySpan();
                Reserve(ref rows, count);
                Reserve(ref scratch, count);
                var handle = manager.GetComponentTypeHandle<SimId>(true);
                int offset = 0;
                uint maxId = 0;
                for (int c = 0; c < source.Length; c++)
                {
                    var ids = source[c].GetNativeArray(ref handle).AsReadOnlySpan();
                    for (int i = 0; i < ids.Length; i++)
                    {
                        uint id = ids[i].Value;
                        rows[offset] = new Row { Id = id, Chunk = c, Offset = offset };
                        offset++;
                        if (id > maxId) maxId = id;
                    }
                }
                Sort(count, maxId);
                // 重复编号没有次级排序键，使用原排序对相等元素的处理顺序。
                for (int i = 1; i < count; i++)
                    if (rows[i - 1].Id == rows[i].Id)
                    {
                        digest.ReferenceUnits(manager, query);
                        return;
                    }
                foreach (var column in columns) column.Read(manager, source, count);
                for (int i = 0; i < count; i++)
                {
                    var row = rows[i];
                    for (int c = 0; c < columns.Count; c++) columns[c].Append(digest, row);
                }
            }

            // 按编号逐字节做稳定的基数排序，内存随在场实体数增长，不受已阵亡单位的编号影响。
            void Sort(int count, uint maxId)
            {
                for (int shift = 0; maxId != 0; shift += 8, maxId >>= 8)
                {
                    Array.Clear(starts, 0, starts.Length);
                    for (int i = 0; i < count; i++) starts[(rows[i].Id >> shift) & 255]++;
                    int start = 0;
                    for (int i = 0; i < starts.Length; i++)
                    {
                        int size = starts[i];
                        starts[i] = start;
                        start += size;
                    }
                    for (int i = 0; i < count; i++)
                        scratch[starts[(rows[i].Id >> shift) & 255]++] = rows[i];
                    (rows, scratch) = (scratch, rows);
                }
            }

            static void Reserve<T>(ref T[] array, int size)
            {
                if (size > array.Length) array = new T[Math.Max(size, array.Length * 2)];
            }

            abstract class Column
            {
                protected readonly Category category;
                protected Column(Category category) => this.category = category;
                public virtual void Read(EntityManager manager, ReadOnlySpan<ArchetypeChunk> chunks, int count) { }
                public abstract void Append(TickDigest digest, Row row);
            }

            sealed class IdColumn : Column
            {
                public IdColumn(Category category) : base(category) { }
                public override void Append(TickDigest digest, Row row) => digest.Append(category, row.Id);
            }

            sealed class ComponentColumn<T> : Column where T : unmanaged, IComponentData
            {
                bool[] present = Array.Empty<bool>();
                T[] values = Array.Empty<T>();

                public ComponentColumn(Category category) : base(category) { }

                public override void Read(EntityManager manager, ReadOnlySpan<ArchetypeChunk> chunks, int count)
                {
                    manager.CompleteDependencyBeforeRO<T>();
                    var handle = manager.GetComponentTypeHandle<T>(true);
                    Reserve(ref present, chunks.Length);
                    int offset = 0;
                    for (int c = 0; c < chunks.Length; c++)
                    {
                        var data = chunks[c].GetNativeArray(ref handle);
                        present[c] = data.Length != 0;
                        if (present[c])
                        {
                            Reserve(ref values, count);
                            data.AsReadOnlySpan().CopyTo(values.AsSpan(offset));
                        }
                        offset += chunks[c].Count;
                    }
                }

                public override void Append(TickDigest digest, Row row)
                {
                    bool exists = present[row.Chunk];
                    digest.Append(category, exists);
                    if (exists) digest.Append(category, values[row.Offset]);
                }
            }
        }
    }
}

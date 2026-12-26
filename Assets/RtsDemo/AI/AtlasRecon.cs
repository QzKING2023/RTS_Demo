using System;
using System.Collections.Generic;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using static RtsDemo.AI.AtlasTeamObservation;

namespace RtsDemo.AI
{
    public enum AtlasReconState { Discovered, Present, Lost, History, Rediscovered }

    // 只对再次目视到的同格同型号报告重现，不据此认定是同一实体。
    public readonly struct AtlasReconContact
    {
        public readonly int2 Cell;
        public readonly AtlasReconState State;
        public readonly uint? LostTick;
        public readonly uint? ClearedTick;
        public bool NeedsSearch => LostTick.HasValue && !ClearedTick.HasValue;
        public readonly IReadOnlyList<ContactRow> Samples;
        public uint LastObservedTick => Samples[0].ObservedTick;
        internal (int2, CombatDomain?, ushort?) Key => (Cell, Samples[0].Domain, Samples[0].Visual?.UnitId);

        internal AtlasReconContact(int2 cell, IReadOnlyList<ContactRow> samples, AtlasReconState state,
            uint? lostTick = null, uint? clearedTick = null)
        {
            Cell = cell;
            Samples = samples;
            State = state;
            LostTick = lostTick;
            ClearedTick = clearedTick;
        }
    }

    public interface IAtlasReconPolicy
    {
        int2 SearchArea(AtlasTheaterSummary theater, AtlasTeamObservation observation,
            IReadOnlyList<AtlasReconContact> contacts);
        (uint Commander, bool Dispatch) Assign(int2 area, IReadOnlyList<AtlasCommandSummary> reports,
            AtlasCommandSummary recipient);
        AtlasCommandAction Local(int2 area, AtlasMarchAuthority authority, AtlasSquad squad);
    }

    public sealed class AtlasReconFrame
    {
        public readonly AtlasTeamObservation Observation;
        public readonly IReadOnlyList<AtlasReconContact> Contacts;
        public readonly int2 RequestedArea;
        public readonly IReadOnlyList<AtlasCommandReceipt> Receipts;

        internal AtlasReconFrame(AtlasTeamObservation observation, IReadOnlyList<AtlasReconContact> contacts,
            int2 area, IReadOnlyList<AtlasCommandReceipt> receipts)
        {
            Observation = observation;
            Contacts = contacts;
            RequestedArea = area;
            Receipts = receipts;
        }
    }

    // 每局每席独立持有，与分队快照同步推进。
    public sealed class AtlasRecon
    {
        readonly AtlasCommandChain chain = new();
        AtlasReconFrame previous;

        public AtlasReconFrame Decide(DoctrineContext context, AtlasSquadSnapshot squads, IAtlasReconPolicy policy)
        {
            var observation = Capture(context, context.Observation.Contacts.Count);
            if (previous != null && previous.Observation.Team != observation.Team)
                throw new InvalidOperationException("侦察记录不能跨队沿用。");

            var contacts = Observe(context, observation);
            var mission = new Mission(policy, observation, contacts);
            var receipts = chain.Decide(context, squads, mission);
            previous = new AtlasReconFrame(observation, contacts, mission.Area, receipts);
            return previous;
        }

        IReadOnlyList<AtlasReconContact> Observe(DoctrineContext context, AtlasTeamObservation observation)
        {
            var records = new List<AtlasReconContact>();
            var prior = previous?.Contacts.ToDictionary(c => c.Key);
            var occupied = new HashSet<(int2, CombatDomain?)>();
            // 只按公开字段分组。目视与匿名信号互不继承身份，同格多条回波全部保留。
            foreach (var group in observation.Contacts.GroupBy(row =>
                (Cell: context.Cell(row.Position), row.Domain, Type: row.Visual?.UnitId)))
            {
                occupied.Add((group.Key.Cell, group.Key.Domain));
                var state = AtlasReconState.Discovered;
                if (prior != null && prior.TryGetValue(group.Key, out var last))
                {
                    if (last.LastObservedTick == previous.Observation.Tick) state = AtlasReconState.Present;
                    else if (group.Key.Type.HasValue) state = AtlasReconState.Rediscovered;
                    prior.Remove(group.Key);
                }
                records.Add(new AtlasReconContact(group.Key.Cell, group.ToList().AsReadOnly(), state));
            }

            if (previous != null)
                foreach (var last in previous.Contacts)
                {
                    if (!prior.ContainsKey(last.Key)) continue;
                    bool live = last.LastObservedTick == previous.Observation.Tick;
                    if (!live && !last.NeedsSearch && last.State == AtlasReconState.History)
                    {
                        records.Add(last);
                        continue;
                    }

                    var samples = live ? last.Samples.Select(row => new ContactRow(row)).ToList().AsReadOnly()
                        : last.Samples;
                    bool signal = occupied.Contains((last.Cell, samples[0].Domain));
                    bool moved = live && !signal && samples.Count == 1 &&
                        ContinuesAcrossCells(samples[0], observation);
                    // 同格探测方式切换时只归档旧样本。目视身份不写入匿名回波。
                    uint? lost = live && !signal && !moved ? observation.Tick : last.LostTick;
                    uint? cleared = last.ClearedTick;
                    if (lost.HasValue && !cleared.HasValue && !signal &&
                        samples.All(row => Covered(context, row))) cleared = observation.Tick;
                    records.Add(new AtlasReconContact(last.Cell, samples,
                        live && lost.HasValue ? AtlasReconState.Lost : AtlasReconState.History, lost, cleared));
                }
            return records.AsReadOnly();
        }

        // 仅在相邻两次观察间用当前公开速度反查起点。不能以此消除已经失联的搜索，
        // 也不把旧身份附到新坐标。交错时有多种解释就放弃判断。
        static bool ContinuesAcrossCells(ContactRow last, AtlasTeamObservation observation)
        {
            float elapsed = (observation.Tick - last.ObservedTick) / (float)MatchState.TickRate;
            bool matched = false;
            foreach (var row in observation.Contacts)
            {
                if (row.Domain != last.Domain ||
                    row.Visual.HasValue && last.Visual.HasValue && row.Visual.Value.UnitId != last.Visual.Value.UnitId)
                    continue;
                if (math.distancesq(row.Position - elapsed * row.Velocity, last.Position) > .0001f) continue;
                if (matched) return false;
                matched = true;
            }
            return matched;
        }

        // 仅验证上次合法坐标。有效覆盖且该域无信号只能结束当地搜索，不能证明击毁。
        static bool Covered(DoctrineContext c, ContactRow row)
        {
            ref var map = ref c.Map.Value;
            foreach (var ally in c.Allies)
            {
                // 同一决策刻刚恢复供能的设备还没有参与生成本次情报。
                if (ally.IsSite || c.PowerChanges.ContainsKey(ally.Entity)) continue;
                var entity = ally.Entity;
                var def = ally.Definition;
                var from = ally.Pose.Position;
                float distance = math.distance(from, row.Position);
                if (distance > math.max(def.Combat.OpticalRange,
                    math.max(def.Combat.RadarRange, def.Combat.SonarRange))) continue;

                bool offline = c.Manager.HasComponent<LatticeConnection>(entity) &&
                    c.Manager.GetComponentData<LatticeConnection>(entity).Disconnected ||
                    c.Manager.HasComponent<AtlasBuilding>(entity) &&
                    !c.Manager.GetComponentData<AtlasBuilding>(entity).IsDeployed;
                if (c.Manager.HasComponent<EnergyConsumer>(entity))
                {
                    var power = c.Manager.GetComponentData<EnergyConsumer>(entity);
                    power.ApplySensors(ref def);
                    offline |= power.Offline;
                }
                if (!offline && row.Domain.HasValue && row.Domain != CombatDomain.Submerged &&
                    def.Combat.RadarRange > 0 && distance <= def.Combat.RadarRange) return true;
                if (!offline && (row.Domain is CombatDomain.Submerged or CombatDomain.SeaSurface) &&
                    def.Combat.SonarRange > 0 && distance <= def.Combat.SonarRange)
                {
                    // 与 IntelQuery 的声呐一致，沿海平面检查两点间是否有干地。
                    var origin = new float3(from.x, map.WaterY, from.y);
                    var path = new float3(row.Position.x - from.x, 0, row.Position.y - from.y);
                    if (!MapQuery.TryGetBallisticTerrainHit(ref map, origin, path, 0, 1, true, out _)) return true;
                }
                // 不能由水面光学排除深潜。只用已目视的地面或水面外形复查精确视线。
                if (row.Domain is not (CombatDomain.Land or CombatDomain.SeaSurface) ||
                    !row.Visual.HasValue || !c.Catalog.Value.TryGetById(row.Visual.Value.UnitId, out var target))
                    continue;
                var sight = new IntelQuery.SurfaceSight(def, ally.Pose.Center, ally.IsSite, offline);
                var pose = new UnitPose { Position = row.Position, Elevation = row.Visual.Value.Elevation };
                if (sight.SeesUnit(ref map, target, pose)) return true;
            }
            return false;
        }

        sealed class Mission : IAtlasCommandPolicy
        {
            readonly IAtlasReconPolicy policy;
            readonly AtlasTeamObservation observation;
            readonly IReadOnlyList<AtlasReconContact> contacts;
            readonly HashSet<uint> dispatched = new();
            public int2 Area { get; private set; }

            public Mission(IAtlasReconPolicy policy, AtlasTeamObservation observation,
                IReadOnlyList<AtlasReconContact> contacts)
            {
                this.policy = policy;
                this.observation = observation;
                this.contacts = contacts;
            }

            public int2 Headquarters(AtlasTheaterSummary theater) =>
                Area = policy.SearchArea(theater, observation, contacts);

            public (uint Commander, int2 Target) Theater(int2 intent, IReadOnlyList<AtlasCommandSummary> reports,
                AtlasCommandSummary recipient)
            {
                var assignment = policy.Assign(intent, reports, recipient);
                if (assignment.Dispatch) dispatched.Add(recipient.Key.Leader);
                return (assignment.Commander, intent);
            }

            public IReadOnlyList<AtlasMarchOrder> Local(int2 assignment, AtlasMarchAuthority authority,
                AtlasSquad squad)
            {
                if (!dispatched.Contains(squad.Key.Leader)) return Array.Empty<AtlasMarchOrder>();
                var action = policy.Local(assignment, authority, squad);
                return new[] { action == AtlasCommandAction.Change
                    ? new AtlasMarchOrder(authority, action, assignment, AiObjectiveKind.Scout)
                    : new AtlasMarchOrder(authority, action) };
            }
        }
    }
}

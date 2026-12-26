using System.Collections.Generic;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // 表示来向。地图水平坐标的正 X 为东，正 Z 为北。
    public enum AtlasIncomingDirection : byte
    {
        Unknown, North, NorthEast, East, SouthEast, South, SouthWest, West, NorthWest
    }

    public readonly struct AtlasRadarWarning
    {
        public readonly uint ObservedTick;
        public readonly AtlasIncomingDirection From;
        // 两端都包含在内。时间使用对局时钟，历史记录不会随当前时刻倒数。
        public readonly int2 MinCell, MaxCell;
        public readonly int EarliestSecond, LatestSecond;

        internal AtlasRadarWarning(uint tick, AtlasIncomingDirection from, int2 minCell, int2 maxCell,
            double remaining)
        {
            ObservedTick = tick;
            From = from;
            MinCell = minCell;
            MaxCell = maxCell;
            double now = tick / (double)MatchState.TickRate;
            EarliestSecond = (int)math.floor(now);
            LatestSecond = (int)math.ceil(now + remaining);
        }
    }

    // 每场对局每队各持有一个实例。情报层每刻调用一次，策略只接收当前预警。
    public sealed class AtlasRadarWarnings
    {
        static readonly IComparer<AtlasRadarWarning> PublicOrder = Comparer<AtlasRadarWarning>.Create((a, b) =>
            (a.ObservedTick, (byte)a.From, a.MinCell.x, a.MinCell.y, a.MaxCell.x, a.MaxCell.y,
                a.EarliestSecond, a.LatestSecond).CompareTo(
            (b.ObservedTick, (byte)b.From, b.MinCell.x, b.MinCell.y, b.MaxCell.x, b.MaxCell.y,
                b.EarliestSecond, b.LatestSecond)));

        readonly byte team;
        readonly List<AtlasRadarWarning> current = new();
        readonly List<AtlasRadarWarning> history = new();
        readonly List<(float2 center, float range)> radars = new();
        Dictionary<uint, Track> tracks = new();
        Dictionary<uint, Track> next = new();

        public IReadOnlyList<AtlasRadarWarning> Current => current;
        public IReadOnlyList<AtlasRadarWarning> History => history;

        public AtlasRadarWarnings(byte team) => this.team = team;

        readonly struct Track
        {
            public readonly float2 First;
            public readonly uint Start;
            public readonly AtlasRadarWarning Last;

            public Track(float2 first, uint start, AtlasRadarWarning last)
            {
                First = first;
                Start = start;
                Last = last;
            }
        }

        public void Update(EntityManager manager, Entity match)
        {
            uint tick = manager.GetComponentData<MatchState>(match).Tick;
            var shots = manager.GetBuffer<Projectile>(match, true);
            current.Clear();
            next.Clear();
            int index = 0;
            while (index < shots.Length && (shots[index].Team == team ||
                shots[index].StrategicTier == StrategicMissileTier.None)) index++;
            if (index < shots.Length)
            {
                CollectRadars(manager);
                using var maps = manager.CreateEntityQuery(typeof(MapBlueprintSingleton));
                ref var map = ref maps.GetSingleton<MapBlueprintSingleton>().Blueprint.Value;
                for (; index < shots.Length; index++)
                {
                    var shot = shots[index];
                    if (shot.Team == team || shot.StrategicTier == StrategicMissileTier.None ||
                        tick < shot.LaunchTick) continue;
                    float age = (tick - shot.LaunchTick) / (float)MatchState.TickRate;
                    if (age >= shot.Lifetime) continue;
                    float2 point = shot.PositionAt(age).xz;
                    if (!Covered(point)) continue;

                    // 内部编号只关联连续覆盖的回波，失联后重新计时。
                    bool continuous = tracks.TryGetValue(shot.ShotId, out var prior) &&
                        tick - prior.Last.ObservedTick <= 1;
                    float2 first = continuous ? prior.First : point;
                    uint start = continuous ? prior.Start : tick;
                    var warning = Estimate(first, start, point, tick, map.Size, map.CellSize);
                    next.Add(shot.ShotId, new Track(first, start, warning));
                    current.Add(warning);
                }
            }
            current.Sort(PublicOrder);
            int historyStart = history.Count;
            foreach (var entry in tracks)
                if (!next.ContainsKey(entry.Key) || tick - entry.Value.Last.ObservedTick > 1)
                    history.Add(entry.Value.Last);
            history.Sort(historyStart, history.Count - historyStart, PublicOrder);
            (tracks, next) = (next, tracks);
        }

        void CollectRadars(EntityManager manager)
        {
            radars.Clear();
            using var catalogs = manager.CreateEntityQuery(typeof(UnitCatalogSingleton));
            ref var catalog = ref catalogs.GetSingleton<UnitCatalogSingleton>().Catalog.Value;
            using var query = manager.CreateEntityQuery(typeof(UnitIdentity), typeof(UnitSeatTeam),
                typeof(UnitPose), typeof(Health), ComponentType.Exclude<EmbarkedState>());
            using var entities = query.ToEntityArray(Allocator.Temp);
            foreach (var entity in entities)
            {
                if (manager.GetComponentData<UnitSeatTeam>(entity).TeamIndex != team ||
                    manager.GetComponentData<Health>(entity).Current <= 0 ||
                    manager.HasComponent<LatticeConnection>(entity) &&
                    manager.GetComponentData<LatticeConnection>(entity).Disconnected) continue;
                var identity = manager.GetComponentData<UnitIdentity>(entity);
                var def = catalog.GetByIndex(identity.CatalogIndex);
                if (manager.HasComponent<AtlasBuilding>(entity))
                {
                    var building = manager.GetComponentData<AtlasBuilding>(entity);
                    if (building.IsSite || !building.IsDeployed) continue;
                    building.Apply(ref def, identity);
                }
                if (manager.HasComponent<EnergyConsumer>(entity))
                    manager.GetComponentData<EnergyConsumer>(entity).ApplySensors(ref def);
                // 与 IntelQuery 的空中目标一致，只有有效雷达半径能产生回波。
                if (def.Combat.RadarRange > 0)
                    radars.Add((manager.GetComponentData<UnitPose>(entity).Position, def.Combat.RadarRange));
            }
        }

        bool Covered(float2 point)
        {
            foreach (var radar in radars)
                if (math.distance(point, radar.center) <= radar.range) return true;
            return false;
        }

        internal static AtlasRadarWarning Estimate(float2 first, uint start, float2 point, uint tick,
            int2 size, float cellSize)
        {
            // 首次发现时可能已经接近地面。上限只用公开的最长飞行时间（含越过瞄准点的余量）。
            double duration = (tick - start) / (double)MatchState.TickRate;
            float longest = math.max(AtlasStrategicRules.TacticalMissileFlightSeconds,
                AtlasStrategicRules.StrategicMissileFlightSeconds);
            double remaining = math.max(0, Projectile.FlightLifetime(longest,
                AtlasStrategicRules.StrategicMissileArcGravity) - duration);
            float2 delta = point - first;
            if (duration == 0 || math.lengthsq(delta) == 0)
                return new AtlasRadarWarning(tick, AtlasIncomingDirection.Unknown, int2.zero, size - 1, remaining);

            float2 velocity = delta / (float)duration;
            float2 bounds = (float2)size * cellSize;
            remaining = math.min(remaining, math.min(ExitTime(point.x, velocity.x, bounds.x),
                ExitTime(point.y, velocity.y, bounds.y)));
            float2 end = point + velocity * (float)remaining;
            int2 low = math.clamp((int2)math.floor(math.min(point, end) / cellSize), int2.zero, size - 1);
            int2 high = math.clamp((int2)math.floor(math.max(point, end) / cellSize), int2.zero, size - 1);
            int sector = (int)math.round(math.atan2(-delta.x, -delta.y) * (4 / math.PI)) & 7;
            return new AtlasRadarWarning(tick, (AtlasIncomingDirection)(sector + 1), low, high, remaining);
        }

        static float ExitTime(float position, float velocity, float extent) =>
            velocity == 0 ? float.PositiveInfinity :
                math.max(0, ((velocity > 0 ? extent : 0) - position) / velocity);
    }
}

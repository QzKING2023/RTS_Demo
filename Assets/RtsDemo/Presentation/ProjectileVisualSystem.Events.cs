using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;
using UnityEngine;

namespace RtsDemo.Presentation
{
    public enum CombatEventKind : byte { Launch, Flight, Impact, WaterEntry, Intercept, Death, Trace }

    // 只读值副本。只在本刻授权的飞行段内插值，禁止跨失视区间连线。
    // Id 为弹号，死亡与痕迹用单位编号。队伍视角的敌弹终点匿名，Id 为零，不与发射源关联。
    public struct CombatEvent : IComparable<CombatEvent>
    {
        public CombatEventKind Kind { get; internal set; }
        public uint Tick { get; internal set; }
        public uint Id { get; internal set; }
        public float3 Point { get; internal set; }
        public float3 Direction { get; internal set; }
        public float3 SegmentEnd { get; internal set; }
        internal bool OnSurface => Kind == CombatEventKind.Impact && Collision == ProjectileImpact.Terrain ||
            Kind == CombatEventKind.Trace;
        public ProjectileImpact Collision { get; internal set; }
        public StrategicMissileTier Tier { get; internal set; }
        public byte Seat { get; internal set; }
        public ushort UnitType { get; internal set; }
        public UnitPose Pose { get; internal set; }
        public UnitTurretYaw Turret { get; internal set; }
        internal uint Source, Generation, SortId;
        internal Entity Subject;
        internal HeightBand TargetBand;
        internal byte Mount;
        internal int DeathTicks;
        internal bool Model, Important, Beam, AtLaunch, EnemyFlight, UnderwaterDeath;
        internal bool SmallRound, GroundVisible, CoreAlert;
        internal float Score;

        int Priority => Tier != StrategicMissileTier.None || CoreAlert ? -1 :
            Important || Kind == CombatEventKind.Intercept ? 0 :
            Kind is CombatEventKind.WaterEntry or CombatEventKind.Death || Collision == ProjectileImpact.Shield ? 1 :
            Kind == CombatEventKind.Impact ? 2 : 3;

        public bool IsLaunch => Kind == CombatEventKind.Launch;
        public int CompareTo(CombatEvent other)
        {
            int order = Priority.CompareTo(other.Priority);
            if (order != 0) return order;
            order = other.Score.CompareTo(Score);
            if (order != 0) return order;
            order = Tick.CompareTo(other.Tick);
            if (order != 0) return order;
            order = SortId.CompareTo(other.SortId);
            return order != 0 ? order : ((byte)Kind).CompareTo((byte)other.Kind);
        }
    }

    public partial class ProjectileVisualSystem
    {
        // 仅为连续获准的敌弹保留一刻许可。首次绘制前还须复核阵亡点，不向消费者携带该点。
        struct FlightPermission
        {
            public bool DeathConfirmed, CheckDeath, Model;
            public float3 DeathPoint;
            public HeightBand Band;
        }

        sealed class CombatEvents
        {
            public readonly List<CombatEvent> Pending = new();
            public readonly List<CombatEvent> Frame = new();
            public readonly Dictionary<Entity, CombatEvent> Deaths = new();
            public readonly List<CombatEvent> NewDeaths = new();
            public readonly List<Entity> Retired = new();
            public TrailHistory LastDraw = new(), ThisDraw = new();
            public readonly Dictionary<uint, FlightPermission> VisibleDeaths = new();
            public Dictionary<uint, FlightPermission> Previous = new(), Current = new();
            public readonly IReadOnlyList<CombatEvent> Published;
            public int Team = -2;
            public uint Tick;
            public int PresentedCount;
            public double CommittedAt;

            public CombatEvents() => Published = Frame.AsReadOnly();

            public void Clear()
            {
                Pending.Clear();
                Frame.Clear();
                Deaths.Clear();
                NewDeaths.Clear();
                Retired.Clear();
                LastDraw.Clear();
                ThisDraw.Clear();
                VisibleDeaths.Clear();
                Previous.Clear();
                Current.Clear();
                PresentedCount = 0;
            }
        }

        CombatEvents events;
        uint generation;
        public const int EffectLimit = 512;
        public IReadOnlyList<CombatEvent> VisibleEvents => events?.Published ?? Array.Empty<CombatEvent>();

        // 每次固定步提交后调用，不能等绘制帧才测首次权限。暂停切队也经过这里。
        internal void ObserveCombat(Entity owner, uint tick, int team)
        {
            if (events == null || match != owner) return;
            if (events.Team != team)
            {
                bool changed = events.Team != -2;
                Budget.Flush();
                events.Team = team;
                ClearWrecks(team);
                events.Clear();
                impacts.Clear();
                tracks.Clear();
                scars.Clear();
                generation++;
                ResetInstances();
                if (changed)
                {
                    events.Tick = tick;
                    return;
                }
            }
            if (events.Tick == tick) return;
            (events.Previous, events.Current) = (events.Current, events.Previous);
            events.Current.Clear();
            bool skipped = tick != events.Tick + 1;
            if (skipped)
            {
                events.Deaths.Clear();
                events.Previous.Clear();
                tracks.BreakContinuity();
            }
            events.Tick = tick;
            events.CommittedAt = World.Time.ElapsedTime;
            events.Frame.Clear();
            CullDeaths();
            CullWrecks(skipped);
            impacts.Observe(this, skipped);
            ObserveTracks();
            var pending = events.Pending;
            // 尚未绘制的多刻事件保留到首帧，最多一秒。弹体只取当前刻。
            // 已处理的事件始终在队首。跨多个固定步时，保留它们的绘制记录，
            // 避免中间没有绘制帧就让已过期的炮口焰再次出现。
            int keep = 0, presented = 0;
            for (int i = 0; i < pending.Count; i++)
            {
                var item = pending[i];
                if (item.Kind == CombatEventKind.Flight || tick - item.Tick > MatchState.TickRate ||
                    i < events.PresentedCount && (!item.IsLaunch || tick - item.Tick >= 2)) continue;
                if (item.Kind == CombatEventKind.Death && (skipped || !CanDisplay(item))) continue;
                if (i < events.PresentedCount) presented++;
                pending[keep++] = item;
            }
            pending.RemoveRange(keep, pending.Count - keep);
            events.PresentedCount = presented;
            var samples = EntityManager.GetBuffer<CombatSample>(match, true);
            var view = World.GetExistingSystemManaged<UnitAppearanceSystem>();
            int traces = team >= 0 && view != null ? view.TeamTracers.Count : 0;
            if (samples.Length == 0 && traces == 0) return;
            var map = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            if (team >= 0 && (indexedTeam != team || indexedTick != tick)) IndexSight(tick, team);

            events.VisibleDeaths.Clear();
            if (team >= 0)
                foreach (var dead in samples)
                {
                    if (dead.Tick != tick || !dead.Death || dead.Site || dead.Owner.TeamIndex == team ||
                        !Observation.Allows(Observation.Teams(dead.Owner.TeamIndex, dead.Intel), team)) continue;
                    var band = dead.Identity.Domain == CombatDomain.Submerged ? dead.Band : HeightBand.Unspecified;
                    if (Visible(ref map.Value, dead.Pose.Center, target: band))
                        events.VisibleDeaths[dead.Unit] = new FlightPermission { DeathConfirmed = true, CheckDeath = true,
                            DeathPoint = dead.Pose.Center, Band = band };
                }

            foreach (var row in samples)
            {
                if (row.Tick != tick) continue;
                bool identified = row.Unit == 0 || Observation.Allows(Observation.Teams(row.Owner.TeamIndex, row.Intel), team);
                bool shell = row.Site && team >= 0 && row.Owner.TeamIndex != team;
                bool core = !shell && row.Identity.IsCommandCore;
                bool important = core || !shell && row.Identity.Tier >= TechTier.T3;
                var band = row.Identity.Domain == CombatDomain.Submerged ? row.Band : HeightBand.Unspecified;
                if (row.Death)
                {
                    if (!identified) continue;
                    var pose = row.Pose;
                    if (shell)
                    {
                        float ground;
                        if (!(map.Value.HeightField.IsCreated ? map.Value.HeightField.TryHeight(pose.Position, out ground) :
                            MapQuery.TryGetSurfaceHeight(ref map.Value, pose.Position, out ground))) continue;
                        pose = new UnitPose { Position = pose.Position, Elevation = math.max(ground, map.Value.WaterY) + .5f };
                    }
                    Admit(new CombatEvent { Kind = CombatEventKind.Death, Id = row.Unit, Point = pose.Center,
                        Subject = shell ? Entity.Null : row.Subject,
                        UnderwaterDeath = pose.Center.y < map.Value.WaterY && TryBed(ref map.Value, pose.Position, out _),
                        Seat = row.Owner.SeatIndex, UnitType = shell ? (ushort)0 : row.Identity.UnitId, Pose = pose,
                        Turret = shell ? default : row.Turret, Important = important, CoreAlert = core, TargetBand = band });
                    continue;
                }
                var shot = row.Round;
                bool own = team == shot.Team;
                bool anonymous = team >= 0 && !own;
                bool launch = shot.LaunchTick == tick;
                bool prior = events.Previous.TryGetValue(shot.ShotId, out var permission);
                bool permitted = !anonymous;
                if (anonymous && row.Beam)
                {
                    // 光束炮口只看发射者。整束仍由原系统同时检查两端。
                    var source = view?.ShotSource(shot.SourceId) ?? Entity.Null;
                    permitted = source != Entity.Null && Identified(source, team) ||
                        events.VisibleDeaths.ContainsKey(shot.SourceId);
                }
                else if (anonymous)
                {
                    if (prior && permission.DeathConfirmed) permitted = true;
                    else if (events.VisibleDeaths.TryGetValue(shot.SourceId, out var death))
                    {
                        permitted = launch || prior;
                        death.Model = permission.Model;
                        permission = death;
                    }
                    else permitted = view != null && view.CanShowShot(shot.ShotId);
                }
                if (permitted && (!own || launch))
                {
                    if (!permission.DeathConfirmed) permission.Model = view != null && view.HasModelEffect(shot.ShotId);
                    if (Track(shot, permission.Model, row.Beam,
                        row.Collision == ProjectileImpact.None ? 1f / MatchState.TickRate : row.Time, false) && anonymous)
                        events.Current[shot.ShotId] = permission;
                }

                // 航空鱼雷的入水面可能高于水下航行起点。只在真正越过水面的那一刻发布。
                if (shot.DropSeconds > 0 && shot.LaunchHeight > map.Value.WaterY && shot.Origin.y <= map.Value.WaterY)
                {
                    float entry = shot.DropSeconds * (shot.LaunchHeight - map.Value.WaterY) /
                        (shot.LaunchHeight - shot.Origin.y);
                    float age = (tick - shot.LaunchTick) / (float)MatchState.TickRate;
                    if (entry > age && entry <= (tick - shot.LaunchTick + 1) / (float)MatchState.TickRate &&
                        (row.Collision == ProjectileImpact.None || entry <= age + row.Time))
                        Admit(new CombatEvent { Kind = CombatEventKind.WaterEntry, Id = anonymous ? 0 : shot.ShotId,
                            SortId = shot.ShotId, Seat = byte.MaxValue, Point = new float3(shot.Origin.x, map.Value.WaterY, shot.Origin.z) });
                }
                if (row.Collision is ProjectileImpact.None or ProjectileImpact.Expired or ProjectileImpact.OutOfBounds)
                    continue;
                // 拦截点不等于反导设施的位置。命中单位或护盾时则必须另行确认目标身份。
                bool intercept = row.Collision == ProjectileImpact.AntiMissile;
                if (!intercept && !identified) continue;
                var point = row.Point;
                if (row.Water) point.y = map.Value.WaterY;
                Admit(new CombatEvent { Kind = row.Water ? CombatEventKind.WaterEntry :
                    intercept ? CombatEventKind.Intercept : CombatEventKind.Impact, Point = point,
                    Id = anonymous ? 0 : shot.ShotId, SortId = shot.ShotId, Seat = byte.MaxValue,
                    Subject = intercept ? Entity.Null : row.Subject, Collision = row.Collision,
                    Tier = anonymous ? StrategicMissileTier.None : shot.StrategicTier,
                    Important = !intercept && important, CoreAlert = !intercept && core, TargetBand = intercept ? HeightBand.Unspecified : band },
                    // 光束失手也会记作地形终点。只在这里区分，匿名终点不携带武器信息。
                    canScar: !row.Beam && !row.Water && row.Collision == ProjectileImpact.Terrain);
            }
            for (int i = 0; i < traces; i++)
            {
                var trace = view.TeamTracers[i];
                if (trace.Round.Team == team) Track(trace.Round, trace.Model, false, 1f / MatchState.TickRate, true);
            }

            bool Track(Projectile shot, bool model, bool beam, float step, bool trace)
            {
                float age = (tick - shot.LaunchTick) / (float)MatchState.TickRate;
                var item = new CombatEvent { Kind = CombatEventKind.Launch, Id = shot.ShotId,
                    Seat = shot.SourceSeat, Source = shot.SourceId,
                    Subject = team >= 0 && team != shot.Team && view != null ? view.ShotSource(shot.SourceId) : Entity.Null,
                    Tier = shot.StrategicTier, Model = model, Mount = shot.MountIndex, Beam = beam, AtLaunch = shot.LaunchTick == tick,
                    SmallRound = shot.StrategicTier == StrategicMissileTier.None && shot.SplashRadius <= 0 && shot.Damage < 40,
                    Point = shot.PositionAt(age), Direction = age < shot.DropSeconds ? new float3(0,-1,0) :
                        math.normalizesafe(shot.Velocity - new float3(0, shot.Gravity * (age - shot.DropSeconds), 0)) };
                if (!trace && shot.LaunchTick == tick)
                {
                    if (team >= 0 && (beam || shot.AnonymousAim)) item.Direction = default;
                    Admit(item);
                }
                if (beam || !trace && team == shot.Team || age >= shot.Lifetime) return false;
                item.EnemyFlight = team >= 0 && team != shot.Team;
                item.Kind = CombatEventKind.Flight;
                float until = math.min(age + step, shot.Lifetime);
                if (age < shot.DropSeconds) until = math.min(until, shot.DropSeconds);
                item.SegmentEnd = shot.PositionAt(until);
                return Admit(item);
            }

            bool Admit(CombatEvent item, bool canScar = false)
            {
                if (team >= 0 && !Visible(ref map.Value, item.Point, item.OnSurface, item.TargetBand)) return false;
                if (item.IsLaunch && !item.Beam && factions[item.Seat] == Faction.Atlas)
                    item.GroundVisible = team < 0 || TryGroundPatch(ref map.Value, item.Point, team, out _);
                if (item.Kind != CombatEventKind.Flight || team >= 0 && !VisibleSegment(ref map.Value, item))
                    item.SegmentEnd = item.Point;
                if (item.SortId == 0) item.SortId = item.Id;
                item.Generation = generation;
                item.Tick = tick;
                if (item.Kind == CombatEventKind.Death && item.Subject != Entity.Null &&
                    view != null && view.VisibleModel(item.Id) != null && camera && InView(item.Point))
                    events.Deaths[item.Subject] = item;
                if (canScar) scars.Observe(this, ref map.Value, item);
                pending.Add(item);
                return true;
            }
        }

        // 同一观察者的视野圆是凸集。视线扫过的三角形须整体高于所覆盖的地面和壁面。
        // 无法给出这个充分条件时，宁可只用起点，也不跨观察者拼接或用离散采样猜测。
        static bool CoversSegment(ref MapBlueprintBlob map, float3 eye, float range, float3 a, float3 b, float radius = 0)
        {
            if (radius == 0 && math.all(a == b)) return true;
            if (radius > 0 && math.distance(eye.xz, a.xz) + radius > range) return false;
            if ((a.y < map.WaterY) != (b.y < map.WaterY) || math.distancesq(eye.xz, b.xz) > range * range)
                return false;
            float low = math.min(eye.y, math.min(a.y, b.y));
            float2 lo = math.min(eye.xz, math.min(a.xz, b.xz) - radius);
            float2 hi = math.max(eye.xz, math.max(a.xz, b.xz) + radius);
            var min = (int2)math.floor((lo - .0001f) / map.CellSize);
            var max = (int2)math.floor(hi / map.CellSize);
            if (math.any(min < 0) || math.any(max >= map.Size)) return false;
            for (int z = min.y; z <= max.y; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                int index = z * map.Size.x + x;
                if (map.HeightField.IsCreated)
                {
                    var cell = map.HeightField.Macros[index];
                    if (cell.WallCount != 0 || cell.MaxY >= low) return false;
                }
                else
                {
                    var cell = map.Cells[index];
                    if (cell.Ramp != RampDirection.None || map.Elevations[cell.Tier] >= low) return false;
                }
            }
            return true;
        }

        bool VisibleSegment(ref MapBlueprintBlob map, in CombatEvent item) =>
            math.all(item.Point == item.SegmentEnd) || Visible(ref map, item.Point, segmentEnd: item.SegmentEnd);

        // 在固定步观测回调内按点申请痕迹。历史位置复核自身的视野，不跟踪离开的单位。
        public bool TryObserveTrace(Entity unit, float3 point, out CombatEvent trace) =>
            TryObserveTrace(unit, point, 0, out trace);

        bool TryObserveTrace(Entity unit, float3 point, float radius, out CombatEvent trace)
        {
            trace = default;
            if (events == null || events.Team == -2 || !EntityManager.HasComponent<Health>(unit) ||
                EntityManager.GetComponentData<Health>(unit).Current <= 0 ||
                EntityManager.HasComponent<EmbarkedState>(unit) ||
                !Observation.Allows(Observation.Teams(EntityManager, unit), events.Team)) return false;
            var sample = new CombatEvent { Kind = CombatEventKind.Trace, Generation = generation,
                Tick = events.Tick, Id = EntityManager.GetComponentData<SimId>(unit).Value, Point = point, SegmentEnd = point };
            if (!CanDisplay(sample, radius)) return false;
            trace = sample;
            return true;
        }

        bool Identified(Entity subject, int team) => subject == Entity.Null ||
            EntityManager.HasComponent<Wreckage>(subject) ||
            EntityManager.HasComponent<TeamIntel>(subject) && !EntityManager.HasComponent<EmbarkedState>(subject) &&
            Observation.Allows(Observation.Teams(EntityManager, subject), team);

        // 残留特效每帧仍须复核，不能凭第一次拿到的事件永久显示。
        public bool CanDisplay(in CombatEvent item) => CanDisplay(item, 0);

        bool CanDisplay(in CombatEvent item, float radius)
        {
            if (events == null || item.Generation != generation || events.Team == -2) return false;
            if (item.Kind == CombatEventKind.Death && item.Subject != Entity.Null &&
                !EntityManager.HasComponent<Wreckage>(item.Subject)) return false;
            if (events.Team < 0) return true;
            if (item.EnemyFlight && !events.Current.ContainsKey(item.Id)) return false;
            var map = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            if (indexedTeam != events.Team || indexedTick != events.Tick) IndexSight(events.Tick, events.Team);
            return Identified(item.Subject, events.Team) &&
                Visible(ref map.Value, item.Point, item.OnSurface, item.TargetBand, radius: radius) &&
                (item.Kind != CombatEventKind.Flight || VisibleSegment(ref map.Value, item));
        }

        // 模型早于弹体更新。每个固定步都撤销失视许可，绘制前再检查暂停换队和同刻视野变化。
        void CullDeaths()
        {
            events.Retired.Clear();
            foreach (var pair in events.Deaths)
            {
                var death = pair.Value;
                int duration = death.DeathTicks > 0 ? death.DeathTicks : CanalDestruction.Duration;
                if (events.Tick - death.Tick >= duration || !camera || !InView(death.Point) || !CanDisplay(death))
                    events.Retired.Add(pair.Key);
            }
            foreach (var unit in events.Retired) events.Deaths.Remove(unit);
        }

        internal bool PrepareDeaths(Entity owner, uint tick, int team)
        {
            if (events == null || match != owner) return false;
            ObserveCombat(owner, tick, team);
            if (events.Deaths.Count != 0)
            {
                if (team >= 0) IndexSight(tick, team);
                CullDeaths();
                // 旧演出保留首次分配的时长，按死亡刻与单位编号把空位分给新到的可见模型。
                // 简化演出同样锁定时长，避免稍后出现空位时从下沉途中跳回水面。
                int staged = 0;
                var arrivals = events.NewDeaths;
                arrivals.Clear();
                foreach (var death in events.Deaths.Values)
                {
                    if (death.DeathTicks == 0) arrivals.Add(death);
                    else if (death.DeathTicks > CanalDestruction.Brief) staged++;
                }
                arrivals.Sort(static (a, b) => a.Tick != b.Tick ? a.Tick.CompareTo(b.Tick) : a.Id.CompareTo(b.Id));
                foreach (var arrival in arrivals)
                {
                    var death = arrival;
                    death.DeathTicks = !CanalDestruction.Staged(death.UnitType) || staged >= CanalDestruction.Limit
                        ? CanalDestruction.Brief : staged >= CanalDestruction.Limit / 2
                            ? CanalDestruction.Duration / 2 : CanalDestruction.Duration;
                    if (tick - death.Tick >= death.DeathTicks)
                    {
                        events.Deaths.Remove(death.Subject);
                        continue;
                    }
                    if (death.DeathTicks > CanalDestruction.Brief) staged++;
                    events.Deaths[death.Subject] = death;
                }
                arrivals.Clear();
            }
            return true;
        }

        internal bool TryDeath(Entity unit, out CombatEvent death) => events.Deaths.TryGetValue(unit, out death);
        internal void RetireDeath(Entity unit) => events.Deaths.Remove(unit);

        void DrawCombat(uint tick, int team, UnitAppearanceSystem view)
        {
            var frame = events.Frame;
            frame.Clear();
            events.PresentedCount = events.Pending.Count;
            if (team >= 0 && (events.Pending.Count != 0 || impacts.Active.Count != 0 || tracks.Count != 0 || scars.Count != 0))
                IndexSight(tick, team);
            if (events.Pending.Count == 0)
            {
                events.LastDraw.Clear();
                return;
            }
            var map = SystemAPI.GetSingleton<MapBlueprintSingleton>().Blueprint;
            int candidates = 0, launches = 0, others = 0;
            foreach (var candidate in events.Pending)
            {
                var item = candidate;
                if (item.Kind == CombatEventKind.Death && !CanDisplay(item)) continue;
                bool inView = InView(item.Point);
                if (!inView && !item.EnemyFlight) continue;
                if (team >= 0)
                {
                    bool visible = Identified(item.Subject, team) && Visible(ref map.Value, item.Point, item.OnSurface, item.TargetBand);
                    if (item.EnemyFlight)
                    {
                        if (!events.Current.TryGetValue(item.Id, out var permission)) continue;
                        if (!visible || permission.CheckDeath && !Visible(ref map.Value, permission.DeathPoint, target: permission.Band))
                        {
                            events.Current.Remove(item.Id);
                            continue;
                        }
                        if (permission.CheckDeath)
                        {
                            permission.CheckDeath = false;
                            permission.DeathPoint = default;
                            events.Current[item.Id] = permission;
                        }
                        // 在途事件不携带发射者引用，不能从引用变化推断阵亡。
                        item.Source = 0;
                        item.Subject = Entity.Null;
                    }
                    if (!visible) continue;
                    if (item.Kind == CombatEventKind.Flight && !VisibleSegment(ref map.Value, item))
                        item.SegmentEnd = item.Point;
                }
                if (!inView) continue;
                if (item.Kind == CombatEventKind.Flight) candidates++;
                else if (item.IsLaunch && !item.Beam && factions[item.Seat] == Faction.Atlas) launches++;
                else others++;
                frame.Add(item);
            }
            if (candidates > Budget.Bodies || launches > Budget.Flashes || others > Budget.Effects)
            {
                var ranking = new CanalBudget.View(camera);
                for (int i = 0; i < frame.Count; i++)
                {
                    var item = frame[i];
                    item.Score = ranking.Score(item);
                    frame[i] = item;
                }
                frame.Sort();
            }
            int bodies = 0, flashes = 0, effects = 0, kept = 0;
            for (int i = 0; i < frame.Count; i++)
            {
                var item = frame[i];
                item.Score = 0;
                if (item.Kind != CombatEventKind.Flight && (!item.IsLaunch || item.Beam || factions[item.Seat] != Faction.Atlas))
                {
                    if (effects++ < Budget.Effects) frame[kept++] = item;
                    else Budget.Current.EffectsSkipped++;
                    continue;
                }
                if (item.IsLaunch)
                {
                    if (flashes++ >= Budget.Flashes) { Budget.Current.FlashesSkipped++; continue; }
                }
                else
                {
                    if (factions[item.Seat] == Faction.Lattice) continue;
                    if (bodies >= Budget.Bodies) { Budget.Current.BodiesSkipped++; continue; }
                }

                if (team < 0 && view != null && item.AtLaunch && item.Tick == tick)
                {
                    var muzzle = view.Origin(item.Source, item.Tick, item.Point, item.Mount, item.Id);
                    // 队伍视角不把显示时才有的模型偏移当作已授权的历史轨迹。
                    if (InView(muzzle))
                    {
                        if (math.all(item.SegmentEnd == item.Point)) item.SegmentEnd = muzzle;
                        item.Point = muzzle;
                    }
                }
                if (!item.IsLaunch) bodies++;
                frame[kept++] = item;
            }
            frame.RemoveRange(kept, frame.Count - kept);
            // 恢复发布顺序，确保同一发的炮口与飞行段仍相邻。
            frame.Sort();
            for (int i = 0; i < frame.Count; i++)
            {
                var item = frame[i];
                if (item.Id != 0) continue;
                item.SortId = 0;
                frame[i] = item;
            }
            DrawVisibleRounds(ref map.Value, team, bodies >= Budget.Bodies / 2 || flashes >= Budget.Flashes / 2);
        }
    }
}

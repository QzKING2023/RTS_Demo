using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal readonly AtlasFront Front = new();
    }

    internal sealed class AtlasFront
    {
        internal uint Scout, LastScoutTick;
        internal AtlasPatrol Patrol;
        internal readonly Dictionary<uint, int2> Posts = new(), Reserve = new();
        internal int2? Rally;
        internal int Number;
        internal AtlasWave Active, Last;
        internal readonly List<AtlasRetreat> Retreats = new();
        // 仅保留上次目视或静止回波的地格。两次在同一带发现敌情不等于认出了同一个敌人。
        internal readonly List<int2> RecentSites = new();
        internal readonly List<float2> VisibleFacilities = new();
        internal bool Returning => Retreats.Count != 0;

        // 两次决策之间也可能短暂失去目视。只核对地点，不能用匿名回波接续观察。
        internal void CheckSight(List<IntelEcho> signals)
        {
            for (int i = VisibleFacilities.Count - 1; i >= 0; i--)
            {
                bool visible = false;
                foreach (var echo in signals)
                    if ((echo.Mask & IntelMask.Optical) != 0 && math.all(echo.Position == VisibleFacilities[i]))
                    {
                        visible = true;
                        break;
                    }
                if (!visible) VisibleFacilities.RemoveAt(i);
            }
        }

        // 先看侦察车是否真的从有采矿收入的基地出发。单独一处远方观测
        // 不能证明后续部队有路可走。侦察车更换时，已走过的路仍然有效。
        internal bool PreferForwardExit(float income) => scoutedFromBase || Patrol == null && income > 0;
        bool scoutedFromBase;
        int2? forward;
        readonly HashSet<uint> marching = new();
        int2? watched;
        uint waitingSince;
        int intercepted;
        internal bool Reassembling { get; private set; }
        internal int2? SupportedSearch { get; private set; }
        internal int2? PreviousSearch;

        internal void Post(AtlasDispatch d, FriendlyUnit unit, AtlasTacticalOption order)
        {
            var c = d.Context;
            if (!d.Assign(unit, order) || !c.AlliedOperations) return;
            if (!System.Nullable.Equals(watched, Rally))
            {
                watched = Rally;
                waitingSince = c.Tick;
                intercepted = 0;
            }
            if (math.any(c.Cell(unit.Pose.Position) != order.Goal)) marching.Add(unit.Id);
        }

        internal void ReviewPosts(AtlasDispatch d, List<FriendlyUnit> fighters)
        {
            var c = d.Context;
            if (!c.AlliedOperations) return;
            if (SupportedSearch is { } area && math.any(area != c.Observation.Search)) SupportedSearch = null;
            if (Active != null || d.Memory.Assault.Paused != null || Rally == null ||
                !System.Nullable.Equals(watched, Rally))
            {
                ResetReview();
                marching.Clear();
                return;
            }

            // 只核对上轮实际接令、尚未到位的本席成员。回防或改派的成员仍在役。
            foreach (var unit in d.Members)
            {
                if (marching.Count == 0) break;
                marching.Remove(unit.Id);
            }
            intercepted += marching.Count;
            marching.Clear();
            if (intercepted < 6 || c.Tick - waitingSince < 30 * MatchState.TickRate ||
                Scout == 0 || fighters.Count < 2) return;

            // 连续损失三对成员仍凑不齐两人时，在行军队伍中找彼此靠近的幸存者。
            // 后续仍逐车挑选可达的空位。没有合适的同伴就按常规在基地前方集结。
            var scout = d.Members.Find(u => u.Id == Scout);
            int2? site = null;
            float best = float.PositiveInfinity;
            int ready = 0;
            foreach (var unit in fighters)
            {
                if (!Posts.TryGetValue(unit.Id, out var post)) continue;
                var here = c.Cell(unit.Pose.Position);
                // 上轮下令后本轮才抵达的成员也能出击，不能提前撤掉他们的阵地。
                if (math.all(here == post) && ++ready >= 2) return;
                if (unit.Definition.Identity.Domain != CombatDomain.Land) continue;
                float distance = math.distancesq(unit.Pose.Position, scout.Pose.Position);
                if (distance >= best || !c.Observation.Influence.Explored(here) ||
                    !fighters.Exists(other => other.Id != unit.Id && other.Definition.Identity.Domain == CombatDomain.Land &&
                        math.distancesq((float2)c.Cell(other.Pose.Position), here) <= 9)) continue;
                site = here;
                best = distance;
            }
            Rally = site;
            forward = watched = null;
            Posts.Clear();
            Reassembling = true;
            // 只接应已经出动的搜索队。本轮搜索结束后，后援随即交还本席。
            if (fighters.Exists(unit => c.Movement.TryGetValue(unit.Id, out var order) &&
                order.Task == AtlasTacticalTask.Patrol && order.Reason == AtlasTacticalReason.Search))
                SupportedSearch = c.Observation.Search;
        }

        internal void ResetReview()
        {
            watched = null;
            Reassembling = false;
        }

        internal void RecordApproach(AtlasDispatch d)
        {
            var c = d.Context;
            if (Scout != 0) LastScoutTick = c.Tick;
            if (d.Memory.Assault.Paused != null || Reassembling)
            {
                forward = null;
                return;
            }
            if (!scoutedFromBase && Scout != 0 && d.Contacts.Count == 0 && c.Observation.Economy.ActiveExtractors > 0)
            {
                var scout = d.Members.Find(u => u.Id == Scout);
                scoutedFromBase = scout.Definition.Identity.Domain == CombatDomain.Land &&
                    c.Allies.Exists(u => u.Seat == scout.Seat && u.Definition.Identity.IsUniversalFactory &&
                        math.distance(u.Pose.Position, scout.Pose.Position) <=
                            u.Definition.Economy.WorkRange + c.Map.Value.CellSize);
            }
            if (!scoutedFromBase) return;
            foreach (var unit in d.Members)
            {
                if (unit.Definition.Identity.Domain != CombatDomain.Land ||
                    !c.Movement.TryGetValue(unit.Id, out var order) ||
                    order.Task is not (AtlasTacticalTask.Scout or AtlasTacticalTask.Patrol or AtlasTacticalTask.Advance))
                    continue;
                var here = c.Cell(unit.Pose.Position);
                if (!c.Observation.Influence.Explored(here)) continue;
                float remaining = math.distance((float2)c.Observation.Search, forward ?? c.Observation.Home);
                if (math.distance((float2)c.Observation.Search, here) + 1 <= remaining) forward = here;
            }
        }

        // 只移动下一队的集结地。到候选位置仍需逐车核实地形、占位与实际到达。
        internal void MoveRallyForward(int2 search)
        {
            if (Active != null || Rally is not { } current || forward is not { } ahead ||
                math.distance((float2)search, ahead) + 4 > math.distance((float2)search, current)) return;
            Rally = ahead;
            Posts.Clear();
        }
    }

    internal sealed class AtlasRetreat
    {
        internal AtlasWave Wave;
        internal uint Actor, Nearby;
        internal int2 Post;
    }

    internal sealed class AtlasWave
    {
        internal int Number;
        internal readonly List<uint> Actors = new();
        internal uint Started, Ended, LastProgress, Observed;
        internal int Lost, Withdrawn;
        internal float Progress;
        internal bool Engaged, CoreInRange;
        internal readonly Dictionary<uint, float> StartDistance = new();
        internal readonly HashSet<uint> Removed = new();
        internal int2 Origin, Goal;
        internal int2? Mine;
        internal float2? LocalFacility, CoreSite;
        internal AtlasTacticalReason EndReason;

        // 以发起本轮推进时的目标区域为准。其他战线的目视接触不能
        // 延长这一轮，也不能算作此处取得的进展。
        internal bool Covers(int2 cell) => SameFront(cell, Goal);
        internal static bool SameFront(int2 a, int2 b) => math.distancesq((float2)a, b) <= 25;
    }

    internal static class AtlasMainForce
    {
        // Sample the original participants, never the entire reserve. A unit
        // recalled by the defence cannot later become a casualty of this wave.
        internal static void Observe(AtlasDispatch d)
        {
            var c = d.Context;
            if (d.Memory.Front.Active is not { } wave || wave.Observed == c.Tick) return;
            wave.Observed = c.Tick;
            foreach (uint id in wave.Actors)
            {
                if (wave.Removed.Contains(id)) continue;
                var member = d.Members.Find(x => x.Id == id);
                if (member.Id == 0 || !d.Available(member))
                {
                    wave.Removed.Add(id);
                    if (member.Id == 0) wave.Lost++;
                    else wave.Withdrawn++;
                    continue;
                }
                float approach = wave.StartDistance[id] - math.distance(member.Pose.Position, c.Center(wave.Goal));
                if (approach > wave.Progress)
                {
                    if (math.floor(approach / c.Map.Value.CellSize) > math.floor(wave.Progress / c.Map.Value.CellSize))
                        wave.LastProgress = c.Tick;
                    wave.Progress = approach;
                }
                if (wave.Engaged) continue;
                foreach (var contact in d.Contacts)
                {
                    if (!wave.Covers(c.Cell(contact.Position)) || !contact.TryTarget(c, out var enemy)) continue;
                    if (!LandCombatSystem.IsCandidate(member.Definition, enemy,
                        math.distancesq(member.Pose.Position, contact.Position), contact.Mask)) continue;
                    wave.Engaged = true;
                    break;
                }
            }
            if (wave.Actors.Count - wave.Removed.Count < 2) Recall(d, AtlasTacticalReason.InsufficientSupport);
        }

        internal static void Recall(AtlasDispatch d, AtlasTacticalReason reason)
        {
            var front = d.Memory.Front;
            if (front.Active is not { } wave) return;
            wave.Ended = d.Context.Tick;
            wave.EndReason = reason;
            front.Last = wave;
            front.Active = null;
            // Reserve only the returning members and their own posts. A fresh
            // group can assemble while a survivor is still crossing the map.
            foreach (uint id in wave.Actors)
                if (!wave.Removed.Contains(id) && front.Posts.TryGetValue(id, out var post))
                    front.Retreats.Add(new AtlasRetreat { Actor = id, Wave = wave, Post = post });
            front.Rally = null;
            front.Posts.Clear();
        }

        static void Regroup(AtlasDispatch d, AtlasWave recalled = null)
        {
            var c = d.Context;
            var returns = d.Memory.Front.Retreats;
            for (int i = returns.Count - 1; i >= 0; i--)
            {
                var retreat = returns[i];
                var wave = retreat.Wave;
                if (recalled != null && wave != recalled) continue;
                var unit = d.Members.Find(x => x.Id == retreat.Actor);
                if (!d.Available(unit))
                {
                    returns.RemoveAt(i);
                    continue;
                }
                var post = retreat.Post;
                // A survivor may have to stop one cell short on a crowded
                // approach. A new departure still requires an exact post.
                int2 here = c.Cell(unit.Pose.Position);
                if (math.distance(unit.Pose.Position, c.Center(post)) > 1.5f * c.Map.Value.CellSize)
                    retreat.Nearby = 0;
                else if (retreat.Nearby == 0) retreat.Nearby = c.Tick;
                if (c.Tick > wave.Ended && (math.all(here == post) ||
                    retreat.Nearby != 0 && c.Tick - retreat.Nearby >= 3 * MatchState.TickRate))
                {
                    returns.RemoveAt(i);
                    d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, AtlasTacticalReason.Released, here,
                        mine: wave.Mine, wave: wave.Number));
                    continue;
                }
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Regroup, wave.EndReason, post,
                    mine: wave.Mine, destination: c.Center(post), wave: wave.Number));
            }
        }

        internal static void Assign(AtlasDispatch d)
        {
            Observe(d);
            Regroup(d);
            if (d.OpponentEliminated && (d.HomeAtRisk || d.RecalledHome)) AtlasFrontReserve.ReturnHome(d);
            var fighters = d.Members.FindAll(unit => d.Available(unit) &&
                unit.Definition.Identity.Role != TacticalRole.ReconSensor);
            var front = d.Memory.Front;
            front.ReviewPosts(d, fighters);
            front.RecordApproach(d);
            // 仍在推进的主力先领命。没有侦察车或已有追击队时，不让旧集结点把射手调回后方。
            bool pursuitFirst = d.OpponentEliminated && front.Active == null &&
                (front.Scout == 0 || d.Memory.PursuedSite.HasValue);
            bool pursuing = pursuitFirst && AtlasFrontReserve.Pursue(d);
            AtlasTacticalObservation advancing = default;
            if (!pursuing) Deploy(d, fighters, out advancing);
            front.RecentSites.Clear();
            front.VisibleFacilities.Clear();
            foreach (var point in d.Contacts)
            {
                bool optical = (point.Mask & IntelMask.Optical) != 0;
                if (optical ? point.Health <= 0 : math.lengthsq(point.Velocity) > .0001f) continue;
                front.RecentSites.Add(d.Context.Cell(point.Position));
                if (d.Context.AlliedOperations &&
                    point.TryTarget(d.Context, out var def) && StationaryFacility(point, def))
                    front.VisibleFacilities.Add(point.Position);
            }
            // 已经出发的后援先续领原任务，避免刚进入射程就被查探队调走。
            // 新一轮接应仍在巡矿和查探选完人后，从其余待命成员中选派。
            bool continuing = d.MultipleFronts && front.Active?.Number == d.Memory.ReinforcedWave &&
                advancing.StationaryCore(d.Context);
            if (continuing) AtlasFrontReserve.Assign(d, advancing);
            if (d.OpponentEliminated && !pursuitFirst) pursuing = AtlasFrontReserve.Pursue(d);
            AtlasMineWatch.Assign(d, pursuing);
            if (d.MultipleFronts && !continuing && !pursuing) AtlasFrontReserve.Assign(d, advancing);
            ClearExits(d);
            d.Memory.Siege.RecordOrders(d, advancing);
        }

        static void Deploy(AtlasDispatch d, List<FriendlyUnit> fighters, out AtlasTacticalObservation advancing)
        {
            advancing = default;
            var c = d.Context;
            var front = d.Memory.Front;
            if (fighters.Count == 0) return;

            // 只有原前锋决定本轮是否继续推进，后来接应的成员不能单独延续任务。
            if (front.Active is { } wave)
                fighters.RemoveAll(unit => !wave.Actors.Contains(unit.Id) || wave.Removed.Contains(unit.Id));
            AtlasTacticalObservation target = default;
            var selected = new List<FriendlyUnit>();
            var alternatives = new List<AtlasTacticalObservation>();
            foreach (var contact in d.Contacts)
            {
                if (!contact.TryTarget(c, out var enemy)) continue;
                var cell = c.Cell(contact.Position);
                if (front.Active == null && d.Memory.PursuitProgress?.Paused(cell, c.Tick) == true) continue;
                var capable = new List<FriendlyUnit>();
                foreach (var unit in fighters)
                {
                    var goal = DoctrinePlanning.ReachableGoal(c, unit, cell);
                    // 火炮已在合法射程时可留在原处，不能用目标所在格与自身的零距离排除它。
                    bool canFight = LandCombatSystem.IsCandidate(unit.Definition, enemy,
                        math.distancesq(c.Center(goal), contact.Position), contact.Mask) ||
                        unit.Definition.Weapon.MinRange > 0 && contact.CanFocus(c, unit);
                    if (canFight && !d.Memory.GuardedTargets.Contains(cell)) capable.Add(unit);
                    else d.Offer(unit, AtlasTacticalTask.Advance, canFight ? AtlasTacticalReason.Covered :
                        LandCombatSystem.IsCandidate(unit.Definition, enemy, 0, contact.Mask)
                            ? AtlasTacticalReason.Unreachable : AtlasTacticalReason.Incompatible,
                        goal, contact, eligible: false);
                }
                // 本队已经目视确认核心时，单名射手也能接战；没有本席侦察员也能借队友视野靠近。
                // 这次命令不建立集结队，下一次决策仍须重新取得目视。
                if (capable.Count > 0 && (capable.Count == 1 || front.Scout == 0) &&
                    front.Active == null && d.Memory.Assault.Paused == null && !d.HomeAtRisk && !d.RecalledHome &&
                    d.Plan.Objective == AiObjectiveKind.Assault && math.all(cell == d.Plan.ObjectiveCell) &&
                    enemy.Identity.IsCommandCore)
                {
                    Advance(d, capable, contact, AtlasVanguard.NearbyMine(c, contact.Position), alternatives);
                    advancing = contact;
                    return;
                }
                if (capable.Count < 2)
                {
                    if (capable.Count > 0)
                        d.Offer(capable[0], AtlasTacticalTask.Advance, AtlasTacticalReason.InsufficientSupport,
                            DoctrinePlanning.ReachableGoal(c, capable[0], cell), contact, eligible: false);
                    continue;
                }
                // 就地作战的核心或设施失去目视后，附近其他目标不能延续本轮进攻。
                if (front.Active is { } current && (!current.Covers(cell) ||
                    current.CoreInRange && (!enemy.Identity.IsCommandCore || math.any(current.Goal != cell)) ||
                    current.LocalFacility is { } site && (math.any(contact.Position != site) ||
                        !front.VisibleFacilities.Contains(site) || !StationaryFacility(contact, enemy))))
                {
                    foreach (var unit in capable)
                        d.Offer(unit, AtlasTacticalTask.Advance, AtlasTacticalReason.OtherFront,
                            DoctrinePlanning.ReachableGoal(c, unit, cell), contact,
                            AtlasVanguard.NearbyMine(c, contact.Position), eligible: false, wave: current.Number);
                    continue;
                }
                if (selected.Count == 0 || math.all(d.Plan.ObjectiveCell == cell) &&
                    (math.any(c.Cell(target.Position) != cell) || contact.StationaryCore(c) && !target.StationaryCore(c)))
                {
                    if (selected.Count > 0) alternatives.Add(target);
                    selected = capable;
                    target = contact;
                }
                else alternatives.Add(contact);
            }

            if (target.StationaryCore(c) && (d.HomeAtRisk || d.RecalledHome))
            {
                if (front.Active != null)
                {
                    Recall(d, AtlasTacticalReason.HomeThreat);
                    Regroup(d, front.Last);
                }
                return;
            }

            var scout = d.Members.Find(x => x.Id == front.Scout);
            bool supported = scout.Id != 0;
            if (front.Active is { CoreInRange: true } && supported && selected.Count > 0)
            {
                int gunners = 0;
                foreach (var unit in selected)
                    if (CanEngageHere(c, scout, unit, target) && ++gunners >= 2) break;
                supported = gunners >= 2;
            }
            // 本席侦察车离开后，队友仍能看清出发时的核心，原主力就继续靠近。
            // 其他接战仍要求有人能就地开火，换路中的队伍不能靠这条规则重新出发。
            if (d.OpponentEliminated && front.Active != null && !supported && selected.Count >= 2 &&
                target.StationaryCore(c) && (selected.Exists(unit => target.CanFocus(c, unit)) ||
                    scout.Id == 0 && d.Memory.Assault.Paused == null &&
                    front.Active.CoreSite is { } core && math.all(core == target.Position)))
            {
                Advance(d, selected, target, AtlasVanguard.NearbyMine(c, target.Position), alternatives);
                advancing = target;
                return;
            }
            if (front.Active != null && (selected.Count == 0 || !supported))
            {
                Recall(d, selected.Count == 0 ? AtlasTacticalReason.LostContact : AtlasTacticalReason.InsufficientSupport);
                Regroup(d, front.Last);
                return;
            }
            bool confirmed = selected.Count >= 2;
            if (!confirmed) selected = fighters.FindAll(unit => AtlasSiege.LandFighter(c, unit));
            if (selected.Count < 2) return;
            if (front.Scout == 0)
            {
                // Keep the last staging posts under observation while a scout
                // checks an old sighting, without sending the group after it.
                if (d.Memory.Assault.Paused == null && front.Active == null)
                    foreach (var unit in fighters)
                        if (front.Posts.TryGetValue(unit.Id, out var slot))
                            front.Post(d, unit, d.Offer(unit, AtlasTacticalTask.Assemble,
                                AtlasTacticalReason.InsufficientSupport, slot, destination: c.Center(slot)));
                return;
            }

            var approach = c.Cell(scout.Pose.Position);
            if (front.Rally == null)
            {
                // Assemble on explored ground on the home side of the patrol. No enemy
                // identity or location is inferred from a scout's search destination.
                int2 home = c.Observation.Home;
                float2 toward = (float2)(approach - home);
                if (!confirmed && math.length(toward) < 8) return;
                float steps = math.clamp(math.length(toward) - 4, 0, 7);
                front.Rally = home + (int2)math.round(math.normalizesafe(toward) * steps);
                // 上一队没能接敌就失联时，预备队可以在仍在前出的侦察车后方集合。
                // 只沿己方实际走过的路选位置，既不追踪敌人，也不把旧位置当作进攻命令。
                if (!front.Reassembling && selected.Count > 4 &&
                    front.Last is { EndReason: AtlasTacticalReason.LostContact, Engaged: false, Lost: 0 } &&
                    front.Patrol.NextPost(c, front.Rally.Value, out var forward))
                    front.Rally = forward;
            }
            front.MoveRallyForward(c.Observation.Search);
            // 先看侦察车身边是否已有足够的射手。仅按离集结点的距离截取名单，
            // 会让已经到场的攻城部队被留在后备队里。
            HashSet<uint> ready = null;
            if (front.Active == null && target.StationaryCore(c))
            {
                ready = new HashSet<uint>();
                foreach (var unit in selected)
                    if (CanEngageHere(c, scout, unit, target)) ready.Add(unit.Id);
            }
            bool pair = ready is { Count: >= 2 };
            selected.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            (bool, bool, float, uint) Rank(FriendlyUnit unit) => (pair && !ready.Contains(unit.Id),
                !front.Posts.ContainsKey(unit.Id),
                math.distancesq(c.Center(front.Rally.Value), unit.Pose.Position), unit.Id);
            // A larger force can prepare a second line. Keep at least half of
            // a sizeable reserve available for other fronts or a fresh wave.
            int capacity = math.clamp(selected.Count / 2, 4, 12);
            if (front.Active == null && selected.Count > capacity)
                selected.RemoveRange(capacity, selected.Count - capacity);
            var mine = AtlasVanguard.NearbyMine(c, confirmed ? target.Position : scout.Pose.Position);
            if (front.Active == null)
            {
                var arrived = new List<FriendlyUnit>();
                var previous = front.Posts;
                var retained = new Dictionary<uint, int2>();
                // 还有足够成员在赶赴原定位置时，不因后车短暂停下而打乱队形。
                var displaced = new HashSet<uint>();
                foreach (var member in selected)
                {
                    if (!previous.TryGetValue(member.Id, out var held)) continue;
                    if (c.Structures.Contains(held)) displaced.Add(member.Id);
                    else if (front.Patrol?.Passage.Contains(held) != true) retained.Add(member.Id, held);
                }
                var blocked = selected.FindAll(u => retained.TryGetValue(u.Id, out var held) &&
                    math.any(c.Cell(u.Pose.Position) != held) && BlockedAtPost(c, u));
                if (retained.Count - blocked.Count < 2)
                    foreach (var member in blocked)
                    {
                        retained.Remove(member.Id);
                        displaced.Add(member.Id);
                    }
                front.Posts.Clear();
                foreach (var p in retained) front.Posts.Add(p.Key, p.Value);
                while (true)
                {
                    foreach (var unit in selected)
                    {
                        if (!front.Posts.TryGetValue(unit.Id, out var post))
                        {
                            var nearest = displaced.Contains(unit.Id) ? c.Cell(unit.Pose.Position) : front.Rally.Value;
                            if (!FindPost(c, unit, front, nearest, out post)) continue;
                            front.Posts[unit.Id] = post;
                        }
                        else if (math.all(c.Cell(unit.Pose.Position) == post)) arrived.Add(unit);
                    }
                    // A distant scout can see across a gap in explored ground.
                    // Fall back towards home until at least two posts are usable.
                    int2 back = c.Observation.Home - front.Rally.Value;
                    if (front.Posts.Count >= 2 || math.all(back == 0)) break;
                    front.Rally = front.Rally.Value + math.clamp(back, new int2(-1), new int2(1));
                    front.Posts.Clear();
                    arrived.Clear();
                }
                // 经过先前查探的驻守地点可以在转为目视后立刻出发。突现的远方接触
                // 需要再次确认，已经能直接交战则不必等下一次。匿名信号不能单独发起推进。
                bool reassembled = front.Reassembling && arrived.Count >= 2;
                if (arrived.Count >= 2) front.ResetReview();
                bool sustained = confirmed && (front.RecentSites.Exists(site =>
                    math.cmax(math.abs(site - c.Cell(target.Position))) <= 1) ||
                    arrived.Exists(unit => math.distance(unit.Pose.Position, target.Position) <=
                        unit.Definition.Weapon.Range));
                bool coreInRange = false;
                if (arrived.Count < 2 || !sustained)
                {
                    var reason = !confirmed ? AtlasTacticalReason.NoContact :
                        arrived.Count < 2 ? AtlasTacticalReason.WaitingForArrival : AtlasTacticalReason.ConfirmSight;
                    // 只让已经能从当前位置交战的成员接战。其余成员仍按原定位置集结。
                    if (pair)
                    {
                        arrived = selected.FindAll(unit => front.Posts.ContainsKey(unit.Id) && ready.Contains(unit.Id));
                        coreInRange = arrived.Count >= 2;
                    }
                    foreach (var unit in selected)
                        if (front.Posts.TryGetValue(unit.Id, out var post))
                        {
                            var assemble = d.Offer(unit, AtlasTacticalTask.Assemble, reason, post,
                                target, mine, c.Center(post));
                            if (!coreInRange || !arrived.Exists(x => x.Id == unit.Id)) front.Post(d, unit, assemble);
                        }
                    // Stage a sizeable reserve along the scout's actual trail.
                    // The pair must reach its current posts before moving them.
                    if (arrived.Count >= 2 && selected.Count > 4 && !confirmed &&
                        front.Patrol.NextPost(c, front.Rally.Value, out var next))
                    {
                        front.Rally = next;
                        front.Posts.Clear();
                    }
                    if (!coreInRange) return;
                }
                else if (pair)
                {
                    // 已在前方的射手和已经抵达集结点的同伴一起接令，后者继续接近。
                    foreach (var unit in selected)
                        if (front.Posts.ContainsKey(unit.Id) && ready.Contains(unit.Id) &&
                            !arrived.Exists(x => x.Id == unit.Id)) arrived.Add(unit);
                }
                selected = arrived;
                // 只有集结途中反复折损、在新阵地重新凑齐的这支队伍才改攻眼前设施。
                bool local = reassembled && !coreInRange &&
                    PreferLocalFacility(d, selected, alternatives, ref target);
                if (local) mine = AtlasVanguard.NearbyMine(c, target.Position);
                // 集结中心可能在两岸之间。找侧路须从确实有成员到达过的站位出发。
                var origin = front.Rally.Value;
                if (coreInRange) origin = c.Cell(selected[0].Pose.Position);
                else if (!front.Posts.ContainsValue(origin) ||
                    !selected.Exists(unit => math.all(c.Cell(unit.Pose.Position) == origin)))
                    origin = front.Posts[selected[0].Id];
                front.Active = new AtlasWave
                {
                    Number = ++front.Number, Started = c.Tick, LastProgress = c.Tick,
                    Origin = origin, Goal = c.Cell(target.Position), Mine = mine, CoreInRange = coreInRange,
                    CoreSite = target.StationaryCore(c) ? target.Position : null,
                    LocalFacility = local || c.AlliedOperations && coreInRange ? target.Position : null
                };
                foreach (var unit in selected)
                {
                    front.Active.Actors.Add(unit.Id);
                    front.Active.StartDistance.Add(unit.Id, math.distance(unit.Pose.Position, c.Center(front.Active.Goal)));
                }
                Observe(d);
            }
            Advance(d, selected, target, mine, alternatives);
            advancing = target;
        }

        static bool StationaryFacility(AtlasTacticalObservation contact, UnitDefinitionBlob enemy) =>
            (enemy.Identity.IsCommandCore || enemy.Identity.IsStructure) && math.lengthsq(contact.Velocity) < .0001f;

        static bool PreferLocalFacility(AtlasDispatch d, List<FriendlyUnit> team,
            List<AtlasTacticalObservation> alternatives, ref AtlasTacticalObservation target)
        {
            var c = d.Context;
            var visible = d.Memory.Front.VisibleFacilities;
            if (visible.Count == 0) return false;
            foreach (var member in team)
                if (math.distance(member.Pose.Position, target.Position) <= member.Definition.Weapon.Range) return false;
            for (int i = 0; i < alternatives.Count; i++)
            {
                var candidate = alternatives[i];
                if (!visible.Contains(candidate.Position) || AtlasWave.SameFront(c.Cell(candidate.Position), c.Cell(target.Position)) ||
                    !candidate.TryTarget(c, out var enemy) || !StationaryFacility(candidate, enemy)) continue;
                var pose = new UnitPose { Position = candidate.Position, Elevation = candidate.Elevation };
                if (!team.TrueForAll(unit => LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value,
                    unit.Definition, unit.Pose, enemy, pose, candidate.Mask))) continue;
                alternatives[i] = target;
                target = candidate;
                return true;
            }
            return false;
        }

        internal static bool CanEngageHere(DoctrineContext c, FriendlyUnit scout, FriendlyUnit unit,
            AtlasTacticalObservation target)
        {
            // 侦察范围须与射手的火力范围重叠，且距目标不超过该武器的一段射程。
            // 这只能说明侦察车在前线附近，核心身份仍须由本队当下目视确认。
            var sensors = scout.Definition.Combat;
            float reach = math.max(sensors.OpticalRange, sensors.RadarRange) + unit.Definition.Weapon.Range;
            return math.distancesq(scout.Pose.Position, target.Position) <= reach * reach &&
                math.distancesq(scout.Pose.Position, unit.Pose.Position) <= reach * reach &&
                target.CanFocus(c, unit);
        }

        static void Advance(AtlasDispatch d, List<FriendlyUnit> team, AtlasTacticalObservation target, int2? mine,
            List<AtlasTacticalObservation> alternatives)
        {
            var c = d.Context;
            var active = d.Memory.Front.Active;
            int wave = active?.Number ?? 0;
            var traffic = d.MultipleFronts && active != null ? (d.Memory.Traffic ??= new AtlasTraffic()) : null;
            traffic?.Observe(c, team, wave, target.Position);
            var chosen = new AtlasTacticalOption[team.Count];
            for (int i = 0; i < team.Count; i++)
            {
                var unit = team[i];
                var goal = DoctrinePlanning.ReachableGoal(c, unit, c.Cell(target.Position));
                // 正在目视的静止建筑或核心已在射程内，原地开火，避免所有战车挤进同一格。
                // 失去目视仍走整队撤回逻辑。真正开火与命中由武器系统决定。
                float2? destination = null;
                bool focus = target.CanFocus(c, unit);
                if (focus || target.TryTarget(c, out var def) &&
                    !def.Identity.IsCommandCore && StationaryFacility(target, def) &&
                    LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, unit.Definition, unit.Pose, def,
                        new UnitPose { Position = target.Position, Elevation = target.Elevation }, target.Mask))
                {
                    goal = c.Cell(unit.Pose.Position);
                    destination = unit.Pose.Position;
                }
                var reason = (active?.CoreInRange ?? focus) ? AtlasTacticalReason.CoreInRange : AtlasTacticalReason.Ready;
                if (traffic != null && traffic.Turn(c, unit, goal, destination.HasValue, out var point))
                {
                    reason = AtlasTacticalReason.DivertTraffic;
                    goal = c.Cell(point);
                    destination = point;
                }
                chosen[i] = d.Offer(unit, AtlasTacticalTask.Advance, reason, goal,
                    target, mine, destination, wave: wave, focusVisibleCore: focus);
            }
            // Recheck alternatives against the actual departing group. A unit
            // still assembling cannot provide support to a different target.
            foreach (var contact in alternatives)
            {
                if (!contact.TryTarget(c, out var enemy)) continue;
                var goals = new List<(int index, int2 goal)>();
                for (int i = 0; i < team.Count; i++)
                {
                    var goal = DoctrinePlanning.ReachableGoal(c, team[i], c.Cell(contact.Position));
                    if (LandCombatSystem.IsCandidate(team[i].Definition, enemy,
                        math.distancesq(c.Center(goal), contact.Position), contact.Mask)) goals.Add((i, goal));
                }
                bool ready = goals.Count >= 2;
                foreach (var (index, goal) in goals)
                {
                    var unit = team[index];
                    bool focus = contact.CanFocus(c, unit);
                    d.Offer(team[index], AtlasTacticalTask.Advance,
                        ready ? AtlasTacticalReason.Ready : AtlasTacticalReason.InsufficientSupport,
                        focus ? c.Cell(unit.Pose.Position) : goal, contact, AtlasVanguard.NearbyMine(c, contact.Position),
                        focus ? unit.Pose.Position : null, eligible: ready, wave: wave, focusVisibleCore: focus);
                }
            }
            for (int i = 0; i < team.Count; i++) d.Assign(team[i], chosen[i]);
        }

        // Leave the delivery area free even when the observers have not identified a target yet.
        static void ClearExits(AtlasDispatch d)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            var factories = c.Allies.FindAll(x => x.Seat == c.Seat.SeatIndex && x.Definition.Identity.IsUniversalFactory);
            // A terrain route can still start inside a ring of friendly vehicles.
            // Keep the immediate turns free when a moving member had to detour.
            var lanes = front.Patrol == null ? new HashSet<int2>() : new HashSet<int2>(front.Patrol.Passage);
            foreach (var member in d.Members)
            {
                if (d.Available(member) || !c.Movement.TryGetValue(member.Id, out var move) ||
                    !move.Detour || move.Task == AtlasTacticalTask.Hold) continue;
                int2 here = c.Cell(member.Pose.Position);
                for (int y = -2; y <= 2; y++)
                for (int x = -2; x <= 2; x++) lanes.Add(here + new int2(x, y));
            }
            AtlasMineWatch.CoverIncome(d, lanes, factories);
            bool Clear(int2 cell) => !lanes.Contains(cell) && !front.Posts.ContainsValue(cell) &&
                !c.Observation.Influence.KnownDeposits.Contains(cell) && !front.Retreats.Exists(r => math.all(r.Post == cell)) &&
                !factories.Exists(x => math.cmax(math.abs(cell - c.Cell(x.Pose.Position))) <= 3);
            var next = new Dictionary<uint, int2>();
            var reserved = new HashSet<int2>(front.Reserve.Values);
            var scout = d.Members.Find(x => x.Id == front.Scout);
            int strength = 0;
            foreach (var unit in d.Members)
                if (unit.Definition.Identity.Role != TacticalRole.ReconSensor) strength++;
            var reason = strength < 2 ? AtlasTacticalReason.WaitingForForce :
                front.Scout == 0 ? AtlasTacticalReason.InsufficientSupport :
                front.Active != null || d.Memory.GuardedTargets.Count > 0 ? AtlasTacticalReason.Covered :
                AtlasTacticalReason.NoContact;
            foreach (var unit in d.Members)
            {
                if (!d.Available(unit)) continue;
                if (front.Patrol != null && front.Patrol.ClearAhead(c, scout, unit, out var clear))
                {
                    d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, AtlasTacticalReason.ClearingPassage, clear));
                    continue;
                }
                int2 goal = c.Cell(unit.Pose.Position);
                if (factories.Count > 0 || lanes.Count > 0)
                {
                    int2 origin = goal;
                    if (front.Reserve.TryGetValue(unit.Id, out var held) && Clear(held))
                        goal = held;
                    else if (!Clear(goal))
                    {
                        float best = float.PositiveInfinity;
                        int start = lanes.Contains(origin) ? 1 : 4;
                        for (int radius = start; radius <= 10 && !math.isfinite(best); radius++)
                        for (int y = -radius; y <= radius; y++)
                        for (int x = -radius; x <= radius; x++)
                        {
                            if (math.max(math.abs(x), math.abs(y)) != radius) continue;
                            var cell = origin + new int2(x, y);
                            float distance = math.distancesq(c.Center(cell), unit.Pose.Position);
                            if (distance >= best || math.any(cell < 0) || math.any(cell >= c.Map.Value.Size) || !Clear(cell) ||
                                reserved.Contains(cell) ||
                                math.any(DoctrinePlanning.ReachableGoal(c, unit, cell) != cell) ||
                                !c.Free(unit.Definition, c.Center(cell), ignoreActor:unit.Id)) continue;
                            goal = cell;
                            best = distance;
                        }
                    }
                }
                next[unit.Id] = goal;
                reserved.Add(goal);
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, reason, goal));
            }
            front.Reserve.Clear();
            foreach (var entry in next) front.Reserve.Add(entry.Key, entry.Value);
        }

        // 连续三秒连绕行的第一步都走不出去时，换一个近处的空位，下一轮再确认实际到位。
        static bool BlockedAtPost(DoctrineContext c, FriendlyUnit unit) =>
            c.Movement.TryGetValue(unit.Id, out var move) && move.WaitingAtRally != 0 &&
            c.Tick - move.WaitingAtRally >= 3 * MatchState.TickRate;

        static bool FindPost(DoctrineContext c, FriendlyUnit unit, AtlasFront front, int2 nearest, out int2 post)
        {
            var rally = front.Rally.Value;
            post = default;
            float best = float.PositiveInfinity;
            for (int y = -3; y <= 3; y++)
            for (int x = -3; x <= 3; x++)
            {
                int2 cell = rally + new int2(x, y);
                float distance = math.distancesq((float2)cell, nearest);
                if (distance >= best || math.any(cell < 0) || math.any(cell >= c.Map.Value.Size) ||
                    !c.Observation.Influence.Explored(cell) || c.Observation.Influence.KnownDeposits.Contains(cell) ||
                    front.Posts.ContainsValue(cell) || front.Retreats.Exists(r => math.all(r.Post == cell)) ||
                    front.Patrol?.Passage.Contains(cell) == true ||
                    math.any(DoctrinePlanning.ReachableGoal(c, unit, cell) != cell) ||
                    !c.Free(unit.Definition, c.Center(cell), ignoreActor:unit.Id)) continue;
                post = cell;
                best = distance;
            }
            return math.isfinite(best);
        }
    }
}

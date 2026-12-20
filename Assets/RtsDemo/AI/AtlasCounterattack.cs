using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed class AtlasCounterattack
    {
        readonly AtlasFlankRoute[] routes = new AtlasFlankRoute[2];
        readonly (AtlasTacticalReason Reason, int2 Check)[] reported = new (AtlasTacticalReason, int2)[2];
        readonly HashSet<int2> structures = new();
        readonly int2 gate, search;
        int profile = -1;
        readonly AtlasWave failed;
        readonly HashSet<uint> turned = new(), through = new();
        AtlasFlankRoute route;
        uint observer, blockedSince, stationarySince, waitingSince;
        float2 scoutPosition;
        bool confirmed, engaged;
        int wave, scoutLosses;

        internal AtlasCounterattack(AtlasDispatch d, AtlasWave failed, int2 gate)
        {
            this.failed = failed;
            this.gate = gate;
            search = d.Context.Observation.Search;
        }

        // 只比较本席获知的建筑格，搜索终点沿用本轮最初记录。无关地点施工不应撤销现场确认。
        void RecheckPaths(DoctrineContext c, FriendlyUnit scout)
        {
            int offset = c.Profiles[scout.Definition.Identity.CatalogIndex].Offset;
            if (profile == offset && structures.SetEquals(c.Structures)) return;
            profile = offset;
            structures.Clear();
            structures.UnionWith(c.Structures);
            for (int i = 0; i < routes.Length; i++)
            {
                var old = routes[i];
                var next = new AtlasFlankRoute(c, scout, failed.Origin, gate, search, old?.Number ?? i + 1);
                if (old == null || !old.SamePath(next)) routes[i] = next;
            }
        }

        // 同一轮里被回防抽走的人不能再领撤回命令，幸存者各自返回出发站位。
        internal void Recall(AtlasDispatch d, AtlasTacticalReason reason)
        {
            var front = d.Memory.Front;
            if (wave != 0)
            {
                var retreat = new AtlasWave { Number = wave, Ended = d.Context.Tick, EndReason = reason };
                foreach (var u in d.Members)
                    if (d.Available(u) && front.Posts.TryGetValue(u.Id, out var post))
                        front.Retreats.Add(new AtlasRetreat { Wave = retreat, Actor = u.Id, Post = post });
            }
            front.Posts.Clear();
            turned.Clear();
            through.Clear();
            confirmed = engaged = false;
            wave = 0;
        }

        internal bool Assign(AtlasDispatch d, FriendlyUnit scout)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            var here = c.Cell(scout.Pose.Position);
            RecheckPaths(c, scout);
            foreach (var option in routes) option.Assess(d, scout);
            System.Array.Sort(routes, (a, b) => Rank(a).CompareTo(Rank(b)));
            (bool, int, int, int) Rank(AtlasFlankRoute r) => (!r.Open, r.Risk, r.Path.Count, r.Number);

            var best = routes[0];
            bool allied = AtlasManeuver.Allied(c);
            // 只有上一轮确实派出、还没查明路况就从本席在役名单消失的侦察车才算损失。
            // 回防、支援或仅因路线危险而待命都不能算作在路上阵亡。
            if (route == null || route.Number != best.Number || math.any(route.Check != best.Check))
                scoutLosses = 0;
            else if (allied && !confirmed && blockedSince == 0 && observer != scout.Id &&
                !d.Members.Exists(u => u.Id == observer) && ++scoutLosses >= 2)
            {
                ReportRoute(c, route, AtlasTacticalReason.InsufficientSupport);
                Recall(d, AtlasTacticalReason.InsufficientSupport);
                return false;
            }
            if (route != best || observer != scout.Id)
            {
                if (observer != scout.Id) stationarySince = 0;
                Recall(d, observer != scout.Id ? AtlasTacticalReason.InsufficientSupport :
                    route != routes[0] && route != routes[1] ? AtlasTacticalReason.RouteBlocked : AtlasTacticalReason.RouteRisk);
                route = best;
                observer = scout.Id;
            }
            var available = d.Members.FindAll(x => d.Available(x) &&
                x.Definition.Identity.Domain == CombatDomain.Land && x.Definition.Identity.Role != TacticalRole.ReconSensor &&
                (x.Definition.Weapon.TargetDomains & CombatDomainMask.Land) != 0 &&
                !front.Retreats.Exists(r => r.Actor == x.Id));
            // 守矿先选人。调走或阵亡的成员立即腾出站位，不能在原轮途中自动归队。
            foreach (uint id in new List<uint>(front.Posts.Keys))
                if (!available.Exists(u => u.Id == id)) front.Posts.Remove(id);
            var check = best.Check;
            bool near = math.distance((float2)here, check) <= 1;
            if (turned.Contains(scout.Id) && near && c.Observation.Influence.Visible(check, c.Tick))
                confirmed = true;

            // 沿用本队情报次序。侦察车先核对整队能打到的所有目标，不能看见一个就停止。
            var targets = new List<AtlasTacticalObservation>();
            if (confirmed)
                foreach (var observation in d.Contacts)
                {
                    if ((observation.Mask & IntelMask.Optical) == 0 || observation.Health <= 0 ||
                        d.Memory.GuardedTargets.Contains(c.Cell(observation.Position)) ||
                        math.distance(scout.Pose.Position, observation.Position) > scout.Definition.Combat.OpticalRange ||
                        !c.Catalog.Value.TryGetById(observation.UnitId, out var enemy)) continue;
                    int count = 0;
                    foreach (var unit in available)
                    {
                        if (wave != 0 && !front.Posts.ContainsKey(unit.Id)) continue;
                        var goal = DoctrinePlanning.ReachableGoal(c, unit, c.Cell(observation.Position));
                        if (LandCombatSystem.IsCandidate(unit.Definition, enemy,
                            math.distancesq(c.Center(goal), observation.Position), observation.Mask)) count++;
                    }
                    if (count >= 2) targets.Add(observation);
                }
            bool visible = targets.Count > 0;
            AtlasTacticalOption chosen = default;
            foreach (var option in routes)
            {
                bool ready = option == route && confirmed;
                var goal = !option.Open ? option.Check : !ready ? Leg(scout, option, here) :
                    visible ? here : option.Search;
                bool safe = option.Open && option.Risk < 2;
                var assessment = !option.Open ? AtlasTacticalReason.RouteBlocked :
                    !safe ? AtlasTacticalReason.RouteRisk : ready ? AtlasTacticalReason.RouteConfirmed :
                    AtlasTacticalReason.RouteUnconfirmed;
                ReportRoute(c, option, assessment);
                var reason = safe && c.Tick == failed.Ended ? failed.EndReason : assessment;
                float seconds = math.max(0, option.Path.Count - 1) * c.Map.Value.CellSize / scout.Definition.Combat.MoveSpeed;
                for (int i = 0; i < (ready && visible ? targets.Count : 1); i++)
                {
                    var order = d.Offer(scout, AtlasTacticalTask.ScoutRoute, reason, goal,
                        ready && visible ? targets[i] : default, failed.Mine, eligible: safe,
                        route: option.Number, wave: failed.Number, travelSeconds: seconds);
                    if (option == route && i == 0) chosen = order;
                }
            }
            if (allied && chosen.Eligible && Stalled(d, scout, available))
            {
                ReportRoute(c, route, AtlasTacticalReason.Stalled);
                Recall(d, AtlasTacticalReason.Stalled);
                return false;
            }
            if (!d.Assign(scout, chosen))
            {
                Recall(d, chosen.Reason);
                stationarySince = 0;
                // 道路可能只是暂时不安全。连续三秒都无法派出侦察车，
                // 解除这次换路任务，交还给正常侦察，不能把两条路当成已查明。
                if (blockedSince == 0) blockedSince = c.Tick;
                if (allied && c.Tick - blockedSince >= 3 * MatchState.TickRate) return false;
                d.Assign(scout, d.Offer(scout, AtlasTacticalTask.Hold, chosen.Reason, here,
                    route: chosen.Route, wave: failed.Number));
                return true;
            }

            blockedSince = 0;
            if (wave == 0) Assemble(d, available);
            if (wave == 0) return true;

            available.RemoveAll(u => !front.Posts.ContainsKey(u.Id));
            if (available.Count < 2 || !visible && (engaged || math.all(here == best.Search)))
            {
                Recall(d, available.Count < 2 ? AtlasTacticalReason.InsufficientSupport : AtlasTacticalReason.LostContact);
                return false;
            }
            engaged |= visible;
            var choices = new List<(FriendlyUnit Unit, AtlasTacticalOption Choice)>();
            foreach (var u in available)
            {
                int2 cell = c.Cell(u.Pose.Position);
                if (turned.Contains(u.Id) && math.distance((float2)cell, check) <= 2) through.Add(u.Id);
                AtlasTacticalOption choice = default;
                if (through.Contains(u.Id))
                    foreach (var target in targets)
                    {
                        var goal = DoctrinePlanning.ReachableGoal(c, u, c.Cell(target.Position));
                        c.Catalog.Value.TryGetById(target.UnitId, out var enemy);
                        bool canFight = LandCombatSystem.IsCandidate(u.Definition, enemy,
                            math.distancesq(c.Center(goal), target.Position), target.Mask);
                        var reason = canFight ? AtlasTacticalReason.RouteConfirmed :
                            LandCombatSystem.IsCandidate(u.Definition, enemy, 0, target.Mask)
                                ? AtlasTacticalReason.Unreachable : AtlasTacticalReason.Incompatible;
                        var option = d.Offer(u, AtlasTacticalTask.Flank, reason, goal, target,
                            AtlasVanguard.NearbyMine(c, c.Center(goal)), eligible: canFight, route: best.Number, wave: wave);
                        if (!choice.Eligible && option.Eligible) choice = option;
                    }
                if (!choice.Eligible)
                {
                    var goal = Leg(u, best, cell);
                    choice = d.Offer(u, AtlasTacticalTask.Flank, AtlasTacticalReason.RouteConfirmed,
                        goal, mine: AtlasVanguard.NearbyMine(c, c.Center(goal)), route: best.Number, wave: wave);
                }
                choices.Add((u, choice));
            }
            foreach (var entry in choices) d.Assign(entry.Unit, entry.Choice);
            return true;
        }

        bool Stalled(AtlasDispatch d, FriendlyUnit scout, List<FriendlyUnit> team)
        {
            var c = d.Context;
            // 只有尚未到达检查点的侦察车必须继续前进，已就位的可以停下保持目视。
            if (stationarySince == 0 || math.distance(scoutPosition, scout.Pose.Position) >= c.Map.Value.CellSize)
            {
                stationarySince = c.Tick;
                scoutPosition = scout.Pose.Position;
            }
            if (!confirmed && c.Tick - stationarySince >= 15 * MatchState.TickRate)
            {
                d.Memory.Assault.BlockedScout = (scout.Id, scoutPosition);
                return true;
            }

            // 同一次反攻中首次确认过侧路后，持续复查本席集结。侦察车改道或
            // 续发同一个集结命令，都不能说明受阻的坦克重新开始移动。
            if (wave != 0 || !confirmed && waitingSince == 0) return false;
            if (waitingSince == 0) waitingSince = c.Tick;
            int ready = 0;
            foreach (var unit in team)
            {
                if (!d.Memory.Front.Posts.TryGetValue(unit.Id, out var post)) continue;
                if (math.all(c.Cell(unit.Pose.Position) == post)) ready++;
                else if (!c.Movement.TryGetValue(unit.Id, out var move) || move.Task != AtlasTacticalTask.Assemble ||
                    math.distancesq(move.Position, unit.Pose.Position) >= .04f)
                    waitingSince = c.Tick;
            }
            return ready < 2 && c.Tick - waitingSince >= 15 * MatchState.TickRate;
        }

        void ReportRoute(DoctrineContext c, AtlasFlankRoute option, AtlasTacticalReason reason)
        {
            ref var last = ref reported[option.Number - 1];
            if (last.Reason == reason && math.all(last.Check == option.Check)) return;
            last = (reason, option.Check);
            // 路线是否可行不代表已经派兵。只在状态或检查地点改变时写一次。
            c.Commands.Emit(AiEventKind.RouteAssessment, pos: c.Center(option.Check),
                task: new AtlasTacticalOption
                {
                    Task = AtlasTacticalTask.ScoutRoute, Route = option.Number, Wave = failed.Number, Reason = reason
                });
        }

        int2 Leg(FriendlyUnit unit, AtlasFlankRoute option, int2 cell)
        {
            if (route == option && math.distance((float2)cell, option.Turn) <= 2) turned.Add(unit.Id);
            return route == option && turned.Contains(unit.Id) ? option.Check : option.Turn;
        }

        void Assemble(AtlasDispatch d, List<FriendlyUnit> team)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            var posts = front.Posts;
            int2 rally = route.Path[6];
            team.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            (bool, float, uint) Rank(FriendlyUnit u) => (!posts.ContainsKey(u.Id),
                math.distancesq(u.Pose.Position, c.Center(rally)), u.Id);
            var ready = new Dictionary<uint, int2>();
            foreach (var u in team)
            {
                if (posts.TryGetValue(u.Id, out var post))
                {
                    if (math.all(c.Cell(u.Pose.Position) == post)) ready.Add(u.Id, post);
                    continue;
                }
                if (posts.Count >= 4 || math.any(DoctrinePlanning.ReachableGoal(c, u, route.Check) != route.Check))
                    continue;

                for (int radius = 0; radius <= 4 && !posts.ContainsKey(u.Id); radius++)
                for (int y = -radius; y <= radius && !posts.ContainsKey(u.Id); y++)
                for (int x = -radius; x <= radius; x++)
                {
                    var p = rally + new int2(x, y);
                    if (math.max(math.abs(x), math.abs(y)) != radius || math.any(p < 0) ||
                        math.any(p >= c.Map.Value.Size) || posts.ContainsValue(p) ||
                        front.Retreats.Exists(r => math.all(r.Post == p)) ||
                        !c.Observation.Influence.Explored(p) || c.Observation.Influence.KnownDeposits.Contains(p) ||
                        !c.Free(u.Definition, c.Center(p), ignoreActor: u.Id) ||
                        math.any(DoctrinePlanning.ReachableGoal(c, u, p) != p)) continue;
                    posts.Add(u.Id, p);
                    break;
                }
            }
            if (confirmed && ready.Count >= 2)
            {
                waitingSince = 0;
                wave = ++front.Number;
                posts.Clear();
                foreach (var pair in ready) posts.Add(pair.Key, pair.Value);
                return;
            }
            foreach (var u in team)
                if (posts.TryGetValue(u.Id, out var post))
                    d.Assign(u, d.Offer(u, AtlasTacticalTask.Assemble,
                        confirmed ? AtlasTacticalReason.WaitingForArrival : AtlasTacticalReason.RouteUnconfirmed,
                        post, destination: c.Center(post), route: route.Number));
        }
    }
}

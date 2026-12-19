using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed class AtlasCounterattack
    {
        readonly AtlasFlankRoute[] routes;
        readonly AtlasWave failed;
        readonly HashSet<uint> turned = new(), through = new();
        AtlasFlankRoute route;
        uint observer;
        bool confirmed, engaged;
        int wave;

        internal AtlasCounterattack(AtlasDispatch d, AtlasWave failed, FriendlyUnit scout, int2 gate)
        {
            this.failed = failed;
            routes = new[]
            {
                new AtlasFlankRoute(d.Context, scout, failed.Origin, gate, 1),
                new AtlasFlankRoute(d.Context, scout, failed.Origin, gate, 2)
            };
        }

        internal bool Assign(AtlasDispatch d, FriendlyUnit scout)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            var here = c.Cell(scout.Pose.Position);
            foreach (var option in routes) option.Assess(d);
            System.Array.Sort(routes, (a, b) => Rank(a).CompareTo(Rank(b)));
            (bool, int, int, int) Rank(AtlasFlankRoute r) => (!r.Open, r.Risk, r.Path.Count, r.Number);

            var best = routes[0];
            if (route != best || observer != scout.Id)
            {
                route = best;
                observer = scout.Id;
                confirmed = false;
                turned.Clear();
                through.Clear();
                front.Posts.Clear();
            }
            var check = best.Check;
            bool near = math.distance((float2)here, check) <= 1;
            if (turned.Contains(scout.Id) && near && c.Observation.Influence.Visible(check, c.Tick))
                confirmed = true;

            AtlasTacticalObservation target = default;
            if (confirmed)
                foreach (var observation in d.Contacts)
                {
                    if ((observation.Mask & IntelMask.Optical) == 0 || observation.Health <= 0 ||
                        d.Memory.GuardedTargets.Contains(c.Cell(observation.Position)) ||
                        math.distance(scout.Pose.Position, observation.Position) > scout.Definition.Combat.OpticalRange) continue;
                    target = observation;
                    break;
                }
            bool visible = target.Mask != IntelMask.None;
            AtlasTacticalOption chosen = default;
            foreach (var option in routes)
            {
                bool ready = option == route && confirmed;
                var goal = !option.Open ? option.Check : !ready ? Leg(scout, option, here) :
                    visible ? here : option.Search;
                bool safe = option.Open && option.Risk < 2;
                var reason = !option.Open ? AtlasTacticalReason.RouteBlocked :
                    !safe ? AtlasTacticalReason.RouteRisk : ready ? AtlasTacticalReason.RouteConfirmed :
                    c.Tick == failed.Ended ? failed.EndReason : AtlasTacticalReason.RouteUnconfirmed;
                var order = d.Offer(scout, AtlasTacticalTask.ScoutRoute, reason, goal,
                    ready ? target : default, failed.Mine, eligible: safe, route: option.Number, wave: failed.Number,
                    travelSeconds: option.Path.Count * c.Map.Value.CellSize / scout.Definition.Combat.MoveSpeed);
                if (option == route) chosen = order;
            }
            if (!d.Assign(scout, chosen))
            {
                d.Assign(scout, d.Offer(scout, AtlasTacticalTask.Hold, chosen.Reason, here, wave: failed.Number));
                return true;
            }

            var available = d.Members.FindAll(x => d.Available(x) &&
                x.Definition.Identity.Domain == CombatDomain.Land && x.Definition.Identity.Role != TacticalRole.ReconSensor &&
                (x.Definition.Weapon.TargetDomains & CombatDomainMask.Land) != 0 &&
                !front.Retreats.Exists(r => r.Actor == x.Id));
            if (wave == 0) Assemble(d, available);
            if (wave == 0) return true;

            available.RemoveAll(u => !front.Posts.ContainsKey(u.Id));
            if (available.Count < 2 || !visible && (engaged || math.all(here == best.Search)))
            {
                var retreat = new AtlasWave
                {
                    Number = wave, Ended = c.Tick,
                    EndReason = available.Count < 2 ? AtlasTacticalReason.InsufficientSupport : AtlasTacticalReason.LostContact
                };
                foreach (var u in available)
                    front.Retreats.Add(new AtlasRetreat { Wave = retreat, Actor = u.Id, Post = front.Posts[u.Id] });
                front.Posts.Clear();
                return false;
            }
            engaged |= visible;
            foreach (var u in available)
            {
                int2 cell = c.Cell(u.Pose.Position);
                if (turned.Contains(u.Id) && math.distance((float2)cell, check) <= 2) through.Add(u.Id);
                bool direct = through.Contains(u.Id) && visible;
                int2 goal = direct ? DoctrinePlanning.ReachableGoal(c, u, c.Cell(target.Position)) : Leg(u, best, cell);
                d.Assign(u, d.Offer(u, AtlasTacticalTask.Flank, AtlasTacticalReason.RouteConfirmed,
                    goal, direct ? target : default, AtlasVanguard.NearbyMine(c, c.Center(goal)), route: best.Number, wave: wave));
            }
            return true;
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
                    if (math.any(p < 0) || math.any(p >= c.Map.Value.Size) || posts.ContainsValue(p) ||
                        !c.Observation.Influence.Explored(p) || c.Observation.Influence.KnownDeposits.Contains(p) ||
                        !c.Free(u.Definition, c.Center(p), ignoreActor: u.Id) ||
                        math.any(DoctrinePlanning.ReachableGoal(c, u, p) != p)) continue;
                    posts.Add(u.Id, p);
                    break;
                }
            }
            if (confirmed && ready.Count >= 2)
            {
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

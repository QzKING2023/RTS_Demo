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
        internal uint Scout;
        internal readonly Dictionary<uint, int2> Posts = new(), Reserve = new();
        internal int2? Rally;
        internal int Number;
        internal AtlasWave Active, Last;
        internal bool Returning;
        internal readonly Dictionary<uint, uint> NearPost = new();
    }

    internal sealed class AtlasWave
    {
        internal int Number;
        internal readonly List<uint> Actors = new();
        internal uint Started, Ended, LastProgress, Observed;
        internal int Lost, Withdrawn;
        internal float Progress;
        internal bool Engaged;
        internal readonly Dictionary<uint, float> StartDistance = new();
        internal readonly HashSet<uint> Removed = new();
        internal int2 Origin, Goal;
        internal int2? Mine;
        internal AtlasTacticalReason EndReason;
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
                    if ((contact.Mask & IntelMask.Optical) == 0 || contact.Health <= 0 ||
                        !c.Catalog.Value.TryGetById(contact.UnitId, out var enemy)) continue;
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
            front.Returning = true;
            front.NearPost.Clear();
        }

        static void Regroup(AtlasDispatch d, List<FriendlyUnit> fighters)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            var wave = front.Last;
            bool arrived = true;
            foreach (var unit in fighters)
            {
                if (!wave.Actors.Contains(unit.Id) || wave.Removed.Contains(unit.Id) ||
                    !front.Posts.TryGetValue(unit.Id, out var post)) continue;
                // A returning survivor may have to stop one cell short when the
                // rest of the formation occupies the approach. Release it locally
                // after three seconds in the regroup area. A new departure still
                // requires exact, distinct posts and a fresh optical observation.
                int2 here = c.Cell(unit.Pose.Position);
                if (math.distance(unit.Pose.Position, c.Center(post)) <= 1.5f * c.Map.Value.CellSize)
                    front.NearPost.TryAdd(unit.Id, c.Tick);
                else front.NearPost.Remove(unit.Id);
                if (c.Tick > wave.Ended && (math.all(here == post) ||
                    front.NearPost.TryGetValue(unit.Id, out var near) && c.Tick - near >= 3 * MatchState.TickRate))
                {
                    front.Posts.Remove(unit.Id);
                    d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, AtlasTacticalReason.Released, here,
                        mine: wave.Mine, wave: wave.Number));
                    continue;
                }
                arrived = false;
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Regroup, wave.EndReason, post,
                    mine: wave.Mine, destination: c.Center(post), wave: wave.Number));
            }
            if (!arrived) return;
            front.Returning = false;
            front.Rally = null;
            front.Posts.Clear();
        }

        internal static void Assign(AtlasDispatch d)
        {
            Observe(d);
            var fighters = d.Members.FindAll(unit => d.Available(unit) &&
                unit.Definition.Identity.Role != TacticalRole.ReconSensor);
            Deploy(d, fighters);
            ClearExits(d);
        }

        static void Deploy(AtlasDispatch d, List<FriendlyUnit> fighters)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            if (front.Returning)
            {
                Regroup(d, fighters);
                return;
            }
            if (fighters.Count == 0) return;

            AtlasTacticalObservation target = default;
            var selected = new List<FriendlyUnit>();
            foreach (var contact in d.Contacts)
            {
                if ((contact.Mask & IntelMask.Optical) == 0 || contact.Health <= 0 ||
                    !c.Catalog.Value.TryGetById(contact.UnitId, out var enemy)) continue;
                var cell = c.Cell(contact.Position);
                var capable = new List<FriendlyUnit>();
                foreach (var unit in fighters)
                {
                    var goal = DoctrinePlanning.ReachableGoal(c, unit, cell);
                    bool canFight = LandCombatSystem.IsCandidate(unit.Definition, enemy,
                        math.distancesq(c.Center(goal), contact.Position), contact.Mask);
                    if (canFight && !d.Memory.GuardedTargets.Contains(cell) &&
                        (front.Active == null || front.Active.Actors.Contains(unit.Id) &&
                            !front.Active.Removed.Contains(unit.Id))) capable.Add(unit);
                    else d.Offer(unit, AtlasTacticalTask.Advance,
                        canFight ? AtlasTacticalReason.Covered : AtlasTacticalReason.Incompatible,
                        goal, contact, eligible: false);
                }
                if (capable.Count < 2 || selected.Count > 0 && math.any(d.Plan.ObjectiveCell != cell)) continue;
                selected = capable;
                target = contact;
            }

            if (front.Active != null && (selected.Count == 0 || front.Scout == 0))
                Recall(d, selected.Count == 0 ? AtlasTacticalReason.LostContact : AtlasTacticalReason.InsufficientSupport);
            if (front.Returning)
            {
                Regroup(d, fighters);
                return;
            }
            bool confirmed = selected.Count >= 2;
            if (!confirmed)
                selected = fighters.FindAll(x => (x.Definition.Weapon.TargetDomains & CombatDomainMask.Land) != 0 &&
                    x.Definition.Identity.Domain == CombatDomain.Land);
            if (selected.Count < 2 || front.Scout == 0) return;

            var scout = d.Members.Find(x => x.Id == front.Scout);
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
            }
            // Do not extend the departure deadline each time another vehicle rolls off the line.
            selected.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            (bool, float, uint) Rank(FriendlyUnit unit) => (!front.Posts.ContainsKey(unit.Id),
                math.distancesq(c.Center(front.Rally.Value), unit.Pose.Position), unit.Id);
            if (selected.Count > 4) selected.RemoveRange(4, selected.Count - 4);
            var mine = AtlasVanguard.NearbyMine(c, confirmed ? target.Position : scout.Pose.Position);
            if (front.Active == null)
            {
                var arrived = new List<FriendlyUnit>();
                var previous = front.Posts;
                var retained = new Dictionary<uint, int2>();
                foreach (var member in selected)
                    if (previous.TryGetValue(member.Id, out var held)) retained.Add(member.Id, held);
                front.Posts.Clear();
                foreach (var p in retained) front.Posts.Add(p.Key, p.Value);
                foreach (var unit in selected)
                {
                    if (!front.Posts.TryGetValue(unit.Id, out var post))
                    {
                        if (!FindPost(c, unit, front, out post)) continue;
                        front.Posts[unit.Id] = post;
                    }
                    else if (math.all(c.Cell(unit.Pose.Position) == post)) arrived.Add(unit);
                }
                if (arrived.Count < 2 || !confirmed)
                {
                    foreach (var unit in selected)
                        if (front.Posts.TryGetValue(unit.Id, out var post))
                            d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Assemble,
                                confirmed ? AtlasTacticalReason.WaitingForArrival : AtlasTacticalReason.NoContact,
                                post, target, mine, c.Center(post)));
                    return;
                }
                selected = arrived;
                front.Active = new AtlasWave
                {
                    Number = ++front.Number, Started = c.Tick, LastProgress = c.Tick,
                    Origin = front.Rally.Value, Goal = c.Cell(target.Position), Mine = mine
                };
                foreach (var unit in selected)
                {
                    front.Active.Actors.Add(unit.Id);
                    front.Active.StartDistance.Add(unit.Id, math.distance(unit.Pose.Position, c.Center(front.Active.Goal)));
                }
                Observe(d);
            }
            foreach (var unit in selected)
            {
                if (!front.Active.Actors.Contains(unit.Id)) continue;
                var goal = DoctrinePlanning.ReachableGoal(c, unit, c.Cell(target.Position));
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Advance, AtlasTacticalReason.Ready, goal,
                    target, mine, wave: front.Active.Number));
            }
        }

        // Leave the delivery area free even when the observers have not identified a target yet.
        static void ClearExits(AtlasDispatch d)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            var factories = c.Allies.FindAll(x => x.Seat == c.Seat.SeatIndex && x.Definition.Identity.IsUniversalFactory);
            bool Clear(int2 cell) => !factories.Exists(x => math.cmax(math.abs(cell - c.Cell(x.Pose.Position))) <= 3);
            var next = new Dictionary<uint, int2>();
            int strength = 0;
            foreach (var unit in d.Members)
                if (unit.Definition.Identity.Role != TacticalRole.ReconSensor) strength++;
            var reason = strength < 2 ? AtlasTacticalReason.WaitingForForce :
                front.Scout == 0 ? AtlasTacticalReason.InsufficientSupport : AtlasTacticalReason.NoContact;
            foreach (var unit in d.Members)
            {
                if (!d.Available(unit)) continue;
                int2 goal = c.Cell(unit.Pose.Position);
                if (factories.Count > 0)
                {
                    int2 origin = goal;
                    if (front.Reserve.TryGetValue(unit.Id, out var held) && Clear(held) &&
                        !c.Observation.Influence.KnownDeposits.Contains(held) && !front.Posts.ContainsValue(held))
                        goal = held;
                    else if (!Clear(goal))
                    {
                        float best = float.PositiveInfinity;
                        for (int radius = 4; radius <= 10 && !math.isfinite(best); radius++)
                        for (int y = -radius; y <= radius; y++)
                        for (int x = -radius; x <= radius; x++)
                        {
                            if (math.max(math.abs(x), math.abs(y)) != radius) continue;
                            var cell = origin + new int2(x, y);
                            float distance = math.distancesq(c.Center(cell), unit.Pose.Position);
                            if (distance >= best || math.any(cell < 0) || math.any(cell >= c.Map.Value.Size) || !Clear(cell) ||
                                front.Posts.ContainsValue(cell) || front.Reserve.ContainsValue(cell) ||
                                next.ContainsValue(cell) || c.Observation.Influence.KnownDeposits.Contains(cell) ||
                                math.any(DoctrinePlanning.ReachableGoal(c, unit, cell) != cell) ||
                                !c.Free(unit.Definition, c.Center(cell), ignoreActor:unit.Id)) continue;
                            goal = cell;
                            best = distance;
                        }
                    }
                }
                next[unit.Id] = goal;
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, reason, goal));
            }
            front.Reserve.Clear();
            foreach (var entry in next) front.Reserve.Add(entry.Key, entry.Value);
        }

        static bool FindPost(DoctrineContext c, FriendlyUnit unit, AtlasFront front, out int2 post)
        {
            var rally = front.Rally.Value;
            post = default;
            float best = float.PositiveInfinity;
            for (int y = -3; y <= 3; y++)
            for (int x = -3; x <= 3; x++)
            {
                int2 cell = rally + new int2(x, y);
                float distance = x * x + y * y;
                if (distance >= best || math.any(cell < 0) || math.any(cell >= c.Map.Value.Size) ||
                    !c.Observation.Influence.Explored(cell) || c.Observation.Influence.KnownDeposits.Contains(cell) ||
                    front.Posts.ContainsValue(cell) || math.any(DoctrinePlanning.ReachableGoal(c, unit, cell) != cell) ||
                    !c.Free(unit.Definition, c.Center(cell), ignoreActor:unit.Id)) continue;
                post = cell;
                best = distance;
            }
            return math.isfinite(best);
        }
    }
}

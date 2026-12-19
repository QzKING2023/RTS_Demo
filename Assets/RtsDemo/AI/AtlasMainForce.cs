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
        internal readonly Dictionary<uint, int2> Posts = new();
        internal int2? Rally;
        internal int Number;
        internal AtlasWave Active, Last;
        internal bool Returning;
    }

    internal sealed class AtlasWave
    {
        internal int Number;
        internal readonly List<uint> Actors = new();
        internal uint Started, Ended;
        internal int2 Origin, Goal;
        internal int2? Mine;
        internal AtlasTacticalReason EndReason;
    }

    internal static class AtlasMainForce
    {
        internal static void Recall(AtlasDispatch d, AtlasTacticalReason reason)
        {
            var front = d.Memory.Front;
            if (front.Active is not { } wave) return;
            wave.Ended = d.Context.Tick;
            wave.EndReason = reason;
            front.Last = wave;
            front.Active = null;
            front.Returning = true;
        }

        static void Regroup(AtlasDispatch d, List<FriendlyUnit> fighters)
        {
            var c = d.Context;
            var front = d.Memory.Front;
            var wave = front.Last;
            bool arrived = true;
            foreach (var unit in fighters)
            {
                if (!wave.Actors.Contains(unit.Id) || !front.Posts.TryGetValue(unit.Id, out var post)) continue;
                if (math.any(c.Cell(unit.Pose.Position) != post)) arrived = false;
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
            var c = d.Context;
            var front = d.Memory.Front;
            var fighters = d.Members.FindAll(unit => d.Available(unit) &&
                unit.Definition.Identity.Role != TacticalRole.ReconSensor);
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
                    if (canFight && !d.Memory.GuardedTargets.Contains(cell)) capable.Add(unit);
                    else d.Offer(unit, AtlasTacticalTask.Advance,
                        canFight ? AtlasTacticalReason.Covered : AtlasTacticalReason.Incompatible,
                        goal, contact, eligible: false);
                }
                if (capable.Count < 2 || selected.Count > 0 && math.any(d.Plan.ObjectiveCell != cell)) continue;
                selected = capable;
                target = contact;
            }

            if (front.Active != null && selected.Count == 0) Recall(d, AtlasTacticalReason.LostContact);
            if (front.Returning)
            {
                Regroup(d, fighters);
                return;
            }
            if (selected.Count < 2 || front.Scout == 0)
            {
                var reason = fighters.Count < 2 ? AtlasTacticalReason.WaitingForForce :
                    front.Scout == 0 ? AtlasTacticalReason.InsufficientSupport : AtlasTacticalReason.NoContact;
                foreach (var unit in fighters)
                    d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, reason, c.Cell(unit.Pose.Position)));
                front.Active = null;
                return;
            }

            // Do not extend the departure deadline each time another vehicle rolls off the line.
            if (front.Posts.Count >= 2) selected.RemoveAll(unit => !front.Posts.ContainsKey(unit.Id));
            var mine = AtlasVanguard.NearbyMine(c, target.Position);
            if (front.Active == null)
            {
                var scout = d.Members.Find(x => x.Id == front.Scout);
                var approach = c.Cell(scout.Pose.Position);
                front.Rally ??= approach + (int2)math.round(
                    math.normalizesafe((float2)(c.Observation.Home - approach)) * 4);
                bool ready = true;
                foreach (var unit in selected)
                {
                    if (!front.Posts.TryGetValue(unit.Id, out var post))
                    {
                        ready = false;
                        if (!FindPost(c, unit, front, out post)) continue;
                        front.Posts[unit.Id] = post;
                    }
                    if (math.any(c.Cell(unit.Pose.Position) != post)) ready = false;
                }
                if (!ready)
                {
                    foreach (var unit in selected)
                        if (front.Posts.TryGetValue(unit.Id, out var post))
                            d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Assemble, AtlasTacticalReason.WaitingForArrival,
                                post, target, mine, c.Center(post)));
                    return;
                }
                front.Active = new AtlasWave
                {
                    Number = ++front.Number, Started = c.Tick,
                    Origin = front.Rally.Value, Goal = c.Cell(target.Position), Mine = mine
                };
                foreach (var unit in selected) front.Active.Actors.Add(unit.Id);
            }
            foreach (var unit in selected)
            {
                if (!front.Active.Actors.Contains(unit.Id)) continue;
                var goal = DoctrinePlanning.ReachableGoal(c, unit, c.Cell(target.Position));
                d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Advance, AtlasTacticalReason.Ready, goal,
                    target, mine, wave: front.Active.Number));
            }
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

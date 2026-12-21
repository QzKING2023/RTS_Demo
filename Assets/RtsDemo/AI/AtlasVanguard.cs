using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // When the open route to a distant destination is cut by friendly traffic,
    // the nearest reachable point can be the scout's own cell on a coastline.
    // Find the first turn of a terrain route, then ask reserves to clear that leg.
    internal sealed class AtlasPatrol
    {
        readonly AtlasRouteSearch search;
        internal readonly HashSet<int2> Passage = new();
        readonly List<int2> trail = new();
        uint observer;

        internal void Record(uint scout, int2 here)
        {
            if (observer != scout) trail.Clear();
            observer = scout;
            if (trail.Count != 0 && math.all(trail[trail.Count - 1] == here)) return;
            trail.Add(here);
            if (trail.Count > 12) trail.RemoveAt(0);
        }

        internal bool NextPost(DoctrineContext c, int2 current, out int2 next)
        {
            next = current;
            if (trail.Count < 2) return false;
            int2 home = c.Observation.Home;
            float distance = math.distance((float2)home, current);
            for (int i = trail.Count - 2; i >= 0; i--)
            {
                int2 post = trail[i];
                if (math.distance((float2)post, trail[trail.Count - 1]) < 4 ||
                    math.distance((float2)home, post) < distance + 4 ||
                    !c.Observation.Influence.Explored(post)) continue;
                next = post;
                return true;
            }
            return false;
        }
        int2 goal, turn;
        uint actor;

        internal AtlasPatrol(int count)
        {
            search = new AtlasRouteSearch(count);
        }

        // A reserve directly in front of the scout cannot reverse through it.
        // Move just one explored cell at a time while both share a narrow leg.
        internal bool ClearAhead(DoctrineContext c, FriendlyUnit scout, FriendlyUnit unit, out int2 next)
        {
            next = default;
            if (scout.Id == 0 || actor != scout.Id || Passage.Count == 0 ||
                unit.Definition.Identity.Domain != CombatDomain.Land) return false;
            var start = c.Cell(scout.Pose.Position);
            var cell = c.Cell(unit.Pose.Position);
            if (!Passage.Contains(cell) || !Passage.Contains(start) || math.all(turn == start)) return false;
            var step = (int2)math.sign((float2)(turn - start));
            float lead = math.dot(unit.Pose.Position - scout.Pose.Position, step);
            if (lead <= 0 || lead > 3 * c.Map.Value.CellSize) return false;
            int offset = c.Profiles[unit.Definition.Identity.CatalogIndex].Offset;
            var edges = c.Terrain[offset + cell.y * c.Map.Value.Size.x + cell.x];
            int forward = step.x != 0 ? (step.x > 0 ? 0 : 2) : (step.y > 0 ? 1 : 3);
            if (!edges.CanCross(forward) || edges.CanCross((forward + 1) % 4) ||
                edges.CanCross((forward + 3) % 4)) return false;
            next = cell + step;
            return Passage.Contains(next) && !c.Structures.Contains(next) && c.Observation.Influence.Explored(next);
        }

        internal int2 Search(DoctrineContext c, FriendlyUnit scout, int2 destination)
        {
            int2 start = c.Cell(scout.Pose.Position);
            if (actor == scout.Id && math.all(goal == destination) && math.any(start != turn) && Passage.Contains(start))
                return turn;
            Passage.Clear();
            if (scout.Definition.Identity.Domain != CombatDomain.Land || math.all(start == destination))
                return destination;

            int width = c.Map.Value.Size.x;
            int Index(int2 cell) => cell.y * width + cell.x;
            int2 Cell(int index) => new(index % width, index / width);
            int source = Index(start), last = Index(destination);
            int offset = c.Profiles[scout.Definition.Identity.CatalogIndex].Offset;
            var terrain = c.Terrain[offset + source];
            bool narrow = (!terrain.CanCross(0) && !terrain.CanCross(2) ||
                !terrain.CanCross(1) && !terrain.CanCross(3)) && c.Allies.Exists(x =>
                x.Id != scout.Id && x.Seat == scout.Seat && x.Definition.Identity.Domain == CombatDomain.Land &&
                math.all(c.Cell(x.Pose.Position) == start));
            if (!narrow && (!c.Movement.TryGetValue(scout.Id, out var movement) ||
                movement.Task != AtlasTacticalTask.Scout || !movement.Detour ||
                math.distancesq(movement.Position, scout.Pose.Position) >= .04f ||
                math.any(c.Manager.GetComponentData<LandOrder>(scout.Entity).GoalCell != start)))
                return destination;
            search.Begin(width, source);
            var parent = search.Parent;
            var queue = search.Queue;
            for (int head = 0; head < search.Count && parent[last] == -1; head++)
            {
                int current = queue[head];
                search.Expand(current, c.Terrain[offset + current], c.Structures, occupiedGoal: last);
            }
            if (parent[last] == -1) return destination;
            int length = 0;
            for (int cell = last; cell != source; cell = parent[cell]) queue[length++] = cell;
            actor = scout.Id;
            goal = destination;
            Passage.Add(start);
            int2 step = Cell(queue[length - 1]) - start;
            turn = start;
            for (int i = length - 1; i >= 0 && math.all(Cell(queue[i]) == turn + step); i--)
            {
                turn += step;
                Passage.Add(turn);
            }
            return turn;
        }
    }

    internal static class AtlasVanguard
    {
        // 侦察车尚未出厂或已损失时，派一名空闲成员探路。目视发现敌人后交还作战调度。
        internal static bool NeedsSubstitute(AtlasDispatch d) =>
            d.Plan.Objective == AiObjectiveKind.Scout && !d.OpponentEliminated && !d.HomeAtRisk && !d.RecalledHome &&
            d.Memory.Front.Active == null && d.Memory.Assault.Paused == null &&
            !d.Members.Exists(u => u.Definition.Identity.Role == TacticalRole.ReconSensor);

        internal static void Assign(AtlasDispatch d)
        {
            var c = d.Context;
            var scout = d.Members.Find(unit => d.Available(unit) &&
                unit.Definition.Identity.Role == TacticalRole.ReconSensor);
            if (scout.Id == 0 && !d.CheckingSite && NeedsSubstitute(d)) scout = d.Members.Find(d.Available);
            d.Memory.Front.Scout = scout.Id;
            if (scout.Id == 0)
            {
                d.Memory.Front.Patrol?.Passage.Clear();
                return;
            }
            AtlasTacticalOption choice = default;
            float sight = scout.Definition.Combat.OpticalRange;
            foreach (var target in d.Contacts)
            {
                if ((target.Mask & IntelMask.Optical) == 0 || d.Memory.GuardedTargets.Contains(c.Cell(target.Position)) ||
                    math.distance(scout.Pose.Position, target.Position) > sight) continue;
                // A local observation post outranks a new anonymous signal.
                var post = WatchPoint(c, scout, target);
                var watch = d.Offer(scout, AtlasTacticalTask.Investigate, AtlasTacticalReason.OpticalContact,
                    c.Cell(post ?? scout.Pose.Position), target, NearbyMine(c, target.Position), post);
                if (!choice.Eligible) choice = watch;
            }
            foreach (var target in d.Contacts)
            {
                if ((target.Mask & IntelMask.Optical) != 0 || d.Memory.GuardedTargets.Contains(c.Cell(target.Position)))
                    continue;
                var goal = DoctrinePlanning.ReachableGoal(c, scout, c.Cell(target.Position));
                bool reachable = math.distance(c.Center(goal), target.Position) <= sight &&
                    ((target.Mask & IntelMask.Radar) != 0 || scout.Definition.Combat.SonarRange > 0);
                var option = d.Offer(scout, AtlasTacticalTask.Investigate,
                    reachable ? AtlasTacticalReason.AnonymousSignal : AtlasTacticalReason.Unreachable,
                    goal, target, NearbyMine(c, target.Position), eligible: reachable);
                if (!choice.Eligible && option.Eligible) choice = option;
            }
            var patrol = d.Memory.Front.Patrol ??= new AtlasPatrol(c.Map.Value.Cells.Length);
            patrol.Record(scout.Id, c.Cell(scout.Pose.Position));
            if (d.OpponentEliminated)
            {
                if (!choice.Eligible && !d.HomeAtRisk && !d.RecalledHome &&
                    AtlasSurvivorSearch.Assign(d, scout, patrol)) return;
                patrol.Passage.Clear();
                d.Assign(scout, choice.Eligible ? choice : d.Offer(scout, AtlasTacticalTask.Hold,
                    AtlasTacticalReason.NoContact, c.Cell(scout.Pose.Position)));
                return;
            }
            int2 destination = c.Routes.Explore(c, scout, c.Observation.Search);
            if (choice.Eligible) patrol.Passage.Clear();
            else
            {
                var turn = patrol.Search(c, scout, destination);
                if (math.any(turn != destination))
                    choice = d.Offer(scout, AtlasTacticalTask.Scout, AtlasTacticalReason.Search, turn);
            }
            var search = d.Offer(scout, AtlasTacticalTask.Scout, AtlasTacticalReason.Search, destination);
            d.Assign(scout, choice.Eligible ? choice : search);
        }

        // Only an identified weapon justifies stepping back. A short step can
        // keep the post in sight without standing inside its firing range.
        static float2? WatchPoint(DoctrineContext c, FriendlyUnit scout, AtlasTacticalObservation target)
        {
            float sight = scout.Definition.Combat.OpticalRange;
            var away = scout.Pose.Position - target.Position;
            if (!target.TryTarget(c, out var enemy) || enemy.Weapon.Range >= sight ||
                !LandCombatSystem.IsCandidate(enemy, scout.Definition, math.lengthsq(away), IntelMask.Optical))
                return null;
            var point = target.Position + math.normalizesafe(away) * ((sight + enemy.Weapon.Range) * .5f);
            var cell = c.Cell(point);
            if (math.distance(point, scout.Pose.Position) > c.Map.Value.CellSize ||
                math.any(cell < 0) || math.any(cell >= c.Map.Value.Size) || !c.Observation.Influence.Explored(cell) ||
                !c.Free(scout.Definition, point, ignoreActor: scout.Id) ||
                math.any(DoctrinePlanning.ReachableGoal(c, scout, cell) != cell)) return null;
            return point;
        }

        internal static int2? NearbyMine(DoctrineContext c, float2 position)
        {
            int2? nearest = null;
            float limit = 5 * c.Map.Value.CellSize;
            float best = limit * limit;
            foreach (var mine in c.Observation.Influence.KnownDeposits)
            {
                float distance = math.distancesq(c.Center(mine), position);
                if (distance > best || distance == best && nearest is { } other &&
                    (mine.y, mine.x).CompareTo((other.y, other.x)) >= 0) continue;
                best = distance;
                nearest = mine;
            }
            return nearest;
        }
    }
}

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
        readonly int[] parent, queue;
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
            parent = new int[count];
            queue = new int[count];
        }

        internal int2 Search(DoctrineContext c, FriendlyUnit scout, int2 destination)
        {
            int2 start = c.Cell(scout.Pose.Position);
            if (actor == scout.Id && math.all(goal == destination) && math.any(start != turn) && Passage.Contains(start))
                return turn;
            Passage.Clear();
            if (scout.Definition.Identity.Domain != CombatDomain.Land || math.all(start == destination) ||
                !c.Movement.TryGetValue(scout.Id, out var movement) || movement.Task != AtlasTacticalTask.Scout ||
                !movement.Detour || math.distancesq(movement.Position, scout.Pose.Position) >= .04f ||
                math.any(c.Manager.GetComponentData<LandOrder>(scout.Entity).GoalCell != start))
                return destination;

            int width = c.Map.Value.Size.x;
            int Index(int2 cell) => cell.y * width + cell.x;
            int2 Cell(int index) => new(index % width, index / width);
            int source = Index(start), last = Index(destination);
            int offset = c.Profiles[scout.Definition.Identity.CatalogIndex].Offset;
            System.Array.Fill(parent, -1);
            parent[source] = source;
            queue[0] = source;
            int tail = 1;
            for (int head = 0; head < tail && parent[last] == -1; head++)
            {
                int current = queue[head];
                var edges = c.Terrain[offset + current];
                for (int direction = 0; direction < 4; direction++)
                {
                    if (!edges.CanCross(direction)) continue;
                    var next = Cell(current) + TraversalCell.Direction(direction);
                    int index = Index(next);
                    if (parent[index] != -1 || c.Structures.Contains(next) && index != last) continue;
                    parent[index] = current;
                    queue[tail++] = index;
                }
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
        internal static void Assign(AtlasDispatch d)
        {
            var c = d.Context;
            var scout = d.Members.Find(unit => d.Available(unit) &&
                unit.Definition.Identity.Role == TacticalRole.ReconSensor);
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
                var watch = d.Offer(scout, AtlasTacticalTask.Investigate, AtlasTacticalReason.OpticalContact,
                    c.Cell(scout.Pose.Position), target, NearbyMine(c, target.Position));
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
            int2 destination = c.Routes.Explore(c, scout, c.Observation.Search);
            var patrol = d.Memory.Front.Patrol ??= new AtlasPatrol(c.Map.Value.Cells.Length);
            if (d.Contacts.Count == 0) patrol.Record(scout.Id, c.Cell(scout.Pose.Position));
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

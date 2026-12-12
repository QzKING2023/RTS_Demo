using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // Designer query. Goal is a required activity cell, not the entire domain mask.
    public readonly struct MapReachability
    {
        public readonly ushort UnitId;
        public readonly float2 Start, BlockedAt;
        public readonly int2 Goal;
        public readonly PlacementBlock Reason;
        public readonly bool StartOccupied;
        public bool Reachable => Reason == PlacementBlock.None;

        MapReachability(ushort id, float2 start, int2 goal, UnitSite site, bool occupied)
        {
            UnitId = id;
            Start = start;
            Goal = goal;
            Reason = site.Reason;
            BlockedAt = site.BlockedAt;
            StartOccupied = occupied;
        }

        public string Describe(string configuration, byte seat, string origin) =>
            $"{configuration}, seat {seat}, Unit ID {UnitId}, {origin} XZ {Start} -> cell {Goal}: " +
            (Reachable ? "reachable" : $"{Reason} at XZ {BlockedAt}") +
            (StartOccupied ? ", start occupied" : "");

        public static MapReachability Check(ref MapBlueprintBlob map, in UnitDefinitionBlob def,
            float2 start, int2 goal, IEnumerable<UnitOccupancy> otherBodies = null)
        {
            float size = map.CellSize;
            float2 Center(int2 cell) => ((float2)cell + .5f) * size;
            ushort id = def.Identity.UnitId;
            int2 source = (int2)math.floor(start / size);
            var site = UnitPlacement.At(ref map, def, start);
            bool occupied = false;
            if (site.Allowed && otherBodies != null)
            {
                var body = new UnitOccupancy(def, site);
                foreach (var other in otherBodies)
                    if (body.Conflicts(other)) { occupied = true; break; }
            }
            if (!site.Allowed) return new MapReachability(id, start, goal, site, occupied);
            var target = UnitPlacement.At(ref map, def, Center(goal));
            if (!target.Allowed) return new MapReachability(id, start, goal, target, occupied);

            var pending = new Queue<int2>();
            var seen = new bool[map.Size.x * map.Size.y];
            if (!start.Equals(Center(source)))
                site = UnitPlacement.Sweep(ref map, def, start, Center(source));
            if (site.Allowed)
            {
                pending.Enqueue(source);
                seen[source.y * map.Size.x + source.x] = true;
            }
            else
            {
                var departure = TraversalCell.Departure(ref map, def, start);
                for (int d = 0; d < 4; d++)
                {
                    if (!departure.CanCross(d)) continue;
                    var next = source + TraversalCell.Direction(d);
                    seen[next.y * map.Size.x + next.x] = true;
                    pending.Enqueue(next);
                }
                if (pending.Count == 0) return new MapReachability(id, start, goal, site, occupied);
            }
            float nearest = float.PositiveInfinity;
            UnitSite barrier = default;
            while (pending.Count > 0)
            {
                int2 cell = pending.Dequeue();
                if (cell.Equals(goal)) return new MapReachability(id, start, goal, target, occupied);
                var terrain = TraversalCell.Evaluate(ref map, def, cell);
                for (int d = 0; d < 4; d++)
                {
                    int2 next = cell + TraversalCell.Direction(d);
                    if (math.any(next < 0 | next >= map.Size)) continue;
                    int index = next.y * map.Size.x + next.x;
                    if (seen[index]) continue;
                    // Air edges already account for flight clearance over a sequence of ticks.
                    var edge = def.Identity.Domain == CombatDomain.Air && terrain.CanCross(d)
                        ? default : UnitPlacement.Sweep(ref map, def, Center(cell), Center(next));
                    if (terrain.CanCross(d) && edge.Allowed)
                    {
                        seen[index] = true;
                        pending.Enqueue(next);
                        continue;
                    }
                    // On failure report a rejected edge closest to the requested activity cell.
                    float distance = math.distancesq((float2)next, goal);
                    if (distance >= nearest) continue;
                    nearest = distance;
                    if (edge.Allowed) edge.Block(PlacementBlock.Edge, (Center(cell) + Center(next)) * .5f);
                    barrier = edge;
                }
            }
            return new MapReachability(id, start, goal, barrier, occupied);
        }
    }
}

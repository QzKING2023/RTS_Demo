using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // Project each expanded rectangle onto the shared edge. Coordinates are
    // relative to the centre line, so both directions see the same openings.
    public struct BuildingClearance
    {
        readonly float2 origin, direction, lateral;
        readonly float size, radius;
        FixedList512Bytes<float2> closed;
        bool overflow;

        public BuildingClearance(int2 cell, int2 next, float cellSize, float chassisRadius)
        {
            size = cellSize;
            radius = chassisRadius + .05f;
            origin = ((float2)cell + .5f) * size;
            direction = next - cell;
            lateral = math.abs(direction.yx);
            closed = default;
            overflow = false;
        }

        public bool NeedsAlignment(float2 position)
        {
            float x = math.dot(position - origin, lateral);
            for (int i = 0; i < closed.Length; i++)
                if (x > closed[i].x && x < closed[i].y) return true;
            return false;
        }

        public void Include(BuildingFootprint box)
        {
            if (box.Side == 0) return;
            float2 delta = box.Center(size) - origin;
            float half = box.Side * size / 6f;
            float along = math.dot(delta, direction);
            float gap = math.max(0, math.max(-along, along - size) - half);
            if (gap >= radius) return;
            float extent = half + math.sqrt(radius * radius - gap * gap);
            float cross = math.dot(delta, lateral);
            if (math.abs(cross) >= size * .5f + extent) return;
            if (closed.Length == closed.Capacity) { overflow = true; return; }
            closed.Add(new float2(cross - extent, cross + extent));
        }

        public bool Opening(ref MapBlueprintBlob map, in UnitDefinitionBlob def, out float2 target)
        {
            target = origin + direction * size;
            if (overflow) return false;
            if (closed.Length == 0) return true; // TraversalCell already validated the centre sweep.
            float best = float.PositiveInfinity;
            for (int k = -1; k < closed.Length * 2; k++)
            {
                float x = k < 0 ? 0 : closed[k / 2][k & 1];
                if (math.abs(x) > size * .5f || math.abs(x) >= best) continue;
                bool open = true;
                for (int i = 0; i < closed.Length; i++)
                    if (x > closed[i].x && x < closed[i].y) { open = false; break; }
                if (!open) continue;
                float2 start = origin + lateral * x;
                float2 goal = start + direction * size;
                if (!UnitPlacement.Sweep(ref map, def, start, goal).Allowed) continue;
                target = goal;
                best = math.abs(x);
            }
            return math.isfinite(best);
        }
    }
}

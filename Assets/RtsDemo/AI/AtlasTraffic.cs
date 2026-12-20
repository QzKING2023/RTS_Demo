using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal AtlasTraffic Traffic;
    }

    // 一次只放一辆后车走旁路。车队的原任务、目视目标和撤回时机仍由主力调度决定。
    internal sealed class AtlasTraffic
    {
        readonly Dictionary<uint, (uint since, float2 position)> stopped = new();
        readonly List<int2> path = new();
        AtlasRouteSearch search;
        int wave;
        int2 target;
        float leadingDistance;
        uint actor, deadline;

        internal void Observe(DoctrineContext c, List<FriendlyUnit> team, int number, float2 sighting)
        {
            // 同一轮推进中，目视目标移到相邻格时保留后车的等待时间和绕行路线。
            var next = c.Cell(sighting);
            if (wave != number || math.cmax(math.abs(target - next)) > 1 ||
                actor != 0 && !team.Exists(u => u.Id == actor))
            {
                wave = number;
                stopped.Clear();
                Release();
            }
            target = next;
            leadingDistance = float.PositiveInfinity;
            var objective = c.Center(target);
            foreach (var unit in team)
            {
                if (unit.Definition.Identity.Domain != CombatDomain.Land ||
                    !c.Movement.TryGetValue(unit.Id, out var last) || last.Task != AtlasTacticalTask.Advance ||
                    last.Wave != wave) continue;
                float distance = math.distance(unit.Pose.Position, objective);
                if (distance + .2f < math.distance(last.Position, objective))
                    leadingDistance = math.min(leadingDistance, distance);
            }
        }

        internal bool Turn(DoctrineContext c, FriendlyUnit unit, int2 goal, bool holding, out float2 point)
        {
            point = default;
            if (unit.Definition.Identity.Domain != CombatDomain.Land || actor != 0 && actor != unit.Id) return false;
            if (holding || !c.Movement.TryGetValue(unit.Id, out var last) ||
                last.Task != AtlasTacticalTask.Advance || last.Wave != wave)
            {
                stopped.Remove(unit.Id);
                Release();
                return false;
            }
            if (actor == 0)
            {
                if (!Blocked(c, unit, last, goal, out var direction) || !Find(c, unit, direction)) return false;
                actor = unit.Id;
                stopped.Clear();
                deadline = c.Tick + 3 * MatchState.TickRate;
            }
            else if (CanFire(c, unit))
            {
                Release();
                return false;
            }
            if (Follow(c, unit, last.Detour, out point)) return true;
            Release();
            return false;
        }

        void Release()
        {
            actor = 0;
            path.Clear();
        }

        // 原有避让没走出去、前锋还在接近目标时，再看正前方是否确有友军挡路。
        bool Blocked(DoctrineContext c, FriendlyUnit unit, MoveProgress last, int2 goal, out float2 direction)
        {
            var position = unit.Pose.Position;
            float step = c.Map.Value.CellSize;
            direction = math.normalizesafe(c.Center(goal) - position);
            if (!last.Detour || math.distance(position, last.Position) > step / 8 ||
                math.all(goal == c.Cell(position)) || leadingDistance + step >= math.distance(position, c.Center(target)) ||
                !AllyAhead(c, unit, position + direction * (step * .5f)) ||
                CanFire(c, unit))
            {
                stopped.Remove(unit.Id);
                return false;
            }
            if (!stopped.TryGetValue(unit.Id, out var wait) || math.distance(position, wait.position) > step / 8)
            {
                stopped[unit.Id] = (c.Tick, position);
                return false;
            }
            if (c.Tick - wait.since < 2 * MatchState.TickRate) return false;
            stopped.Remove(unit.Id);
            return true;
        }

        static bool AllyAhead(DoctrineContext c, FriendlyUnit unit, float2 ahead)
        {
            if (!UnitPlacement.Sweep(ref c.Map.Value, unit.Definition, unit.Pose.Position, ahead).Allowed) return false;
            var body = new UnitOccupancy(unit.Definition, unit.Pose);
            foreach (var ally in c.Allies)
                if (ally.Id != unit.Id && !ally.Definition.Identity.IsStructure &&
                    body.Sweep(ref c.Map.Value, ahead, new UnitOccupancy(ally.Definition, ally.Pose), out _)) return true;
            return false;
        }

        static bool CanFire(DoctrineContext c, FriendlyUnit unit)
        {
            foreach (var enemy in c.Observation.Contacts)
                if ((enemy.Echo.Mask & IntelMask.Optical) != 0 && enemy.Health > 0 &&
                    LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, unit.Definition, unit.Pose,
                        c.Catalog.Value.GetByIndex(enemy.CatalogIndex), enemy.Occupancy.Pose, enemy.Echo.Mask))
                    return true;
            return false;
        }

        // 必须能绕到堵点前方并接回原方向。只在附近四格内找路，不把路边的空地当作通路。
        bool Find(DoctrineContext c, FriendlyUnit unit, float2 direction)
        {
            var start = c.Cell(unit.Pose.Position);
            int width = c.Map.Value.Size.x;
            int2 Cell(int i) => new(i % width, i / width);
            int source = start.y * width + start.x;
            int profile = c.Profiles[unit.Definition.Identity.CatalogIndex].Offset;
            search ??= new AtlasRouteSearch(c.Map.Value.Cells.Length);
            search.Begin(width, source);
            var from = unit.Pose.Position;
            bool Open(int2 cell) => math.cmax(math.abs(cell - start)) <= 4 && Clear(c, unit, from, cell);
            for (int head = 0; head < search.Count; head++)
            {
                int current = search.Queue[head];
                var cell = Cell(current);
                // 前面第二格仍被占用时，可以继续找更远的汇合点。横向偏离不超过半格才算回到原路线。
                float2 offset = cell - start;
                if (math.dot(offset, direction) >= 1.5f && math.abs(offset.x * direction.y - offset.y * direction.x) <= .5f)
                {
                    for (int i = current; i != source; i = search.Parent[i]) path.Add(Cell(i));
                    return true;
                }
                from = current == source ? unit.Pose.Position : c.Center(cell);
                search.Expand(current, c.Terrain[profile + current], c.Structures, allow: Open);
            }
            return false;
        }

        static bool Clear(DoctrineContext c, FriendlyUnit unit, float2 from, int2 next)
        {
            var to = c.Center(next);
            if (c.Structures.Contains(next) || !UnitPlacement.Sweep(ref c.Map.Value, unit.Definition, from, to).Allowed)
                return false;
            var body = new UnitOccupancy(unit.Definition, new UnitPose { Position = from });
            foreach (var ally in c.Allies)
                if (ally.Id != unit.Id &&
                    body.Sweep(ref c.Map.Value, to, new UnitOccupancy(ally.Definition, ally.Pose), out _)) return false;
            foreach (var contact in c.Observation.Contacts)
                if ((contact.Echo.Mask & IntelMask.Optical) != 0 &&
                    body.Sweep(ref c.Map.Value, to, contact.Occupancy, out _)) return false;
            return true;
        }

        bool Follow(DoctrineContext c, FriendlyUnit unit, bool detour, out float2 point)
        {
            point = default;
            var position = unit.Pose.Position;
            if (math.distance(position, c.Center(path[^1])) < .1f)
            {
                path.RemoveAt(path.Count - 1);
                deadline = c.Tick + 3 * MatchState.TickRate;
            }
            if (path.Count == 0 || c.Tick >= deadline) return false;
            var from = position;
            for (int i = path.Count - 1; i >= 0; i--)
            {
                if (!Clear(c, unit, from, path[i])) return false;
                from = c.Center(path[i]);
            }
            point = c.Center(path[^1]);
            // 同格斜前方的友军可能让逐格避让封掉侧面。沿已核实的空隙先在格内侧移，
            // 仍由正常移动系统逐步检查碰撞，再从新位置驶入下一格。
            if (detour && math.any(DoctrinePlanning.Waypoint(c, unit, path[^1]) != path[^1]))
            {
                point = math.lerp(position, point, .375f);
                if (math.any(c.Cell(point) != c.Cell(position))) return false;
            }
            return true;
        }
    }
}

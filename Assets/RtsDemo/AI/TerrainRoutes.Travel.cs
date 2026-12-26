using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class TerrainRoutes
    {
        int[] reachable, slots;
        long[] travelHeap;
        int lastProfile = -1, lastType, heapCount;
        float2 lastPosition;

        // CanMove 只依赖静态地形、艇型、姿态和终点。换图会重建 TerrainRoutes。
        readonly Dictionary<uint, (UnitPose pose, HashSet<(int2, float2)> goals)> blockedDive = new();

        static bool SamePose(UnitPose a, UnitPose b) => math.all(a.Position == b.Position) &&
            a.HeadingRadians == b.HeadingRadians && a.Surfaced == b.Surfaced;

        internal bool RejectedDive(FriendlyUnit actor, int2 cell, float2 point) =>
            actor.Definition.Identity.UnitId is 104 or 120 &&
            blockedDive.TryGetValue(actor.Id, out var last) && SamePose(last.pose, actor.Pose) &&
            last.goals.Contains((cell, point));

        internal bool CanSail(DoctrineContext c, FriendlyUnit actor, LandOrder order)
        {
            var point = order.HasDestination ? order.Destination : c.Center(order.GoalCell);
            if (RejectedDive(actor, order.GoalCell, point)) return false;
            if (DiveOrders.CanMove(ref map.Value, actor.Definition, actor.Pose, order, c.Profiles, c.Terrain))
                return true;
            RejectDive(actor, order.GoalCell, point);
            return false;
        }

        internal void RejectDive(FriendlyUnit actor, int2 cell, float2 point)
        {
            if (!blockedDive.TryGetValue(actor.Id, out var last) || !SamePose(last.pose, actor.Pose))
                blockedDive[actor.Id] = last = (actor.Pose, new HashSet<(int2, float2)>());
            last.goals.Add((cell, point));
        }

        readonly Dictionary<uint, (int2 target, int2 crest, int2 exit, int2? turn, int2? approach)> landings = new();

        // 逐段继承车身朝向。不能把整个直行距离摊给转弯，实际移动第一步就要转到新朝向。
        bool LandingLeg(FriendlyUnit actor, ref UnitPose pose, float2 end, out UnitSite site)
        {
            var delta = end - pose.Position;
            float heading = math.atan2(delta.x, delta.y);
            var def = actor.Definition;
            if (heading != pose.HeadingRadians)
            {
                site = DomainMovement.Sweep(ref map.Value, def, pose, pose.Position, heading);
                if (!site.Allowed) return false;
                float step = math.min(math.length(delta), def.Combat.MoveSpeed / MatchState.TickRate);
                site = DomainMovement.Sweep(ref map.Value, def, pose,
                    pose.Position + math.normalizesafe(delta) * step, heading);
                if (!site.Allowed) return false;
            }
            pose.HeadingRadians = heading;
            site = DomainMovement.Sweep(ref map.Value, def, pose, end, heading);
            if (!site.Allowed) return false;
            pose.Position = end;
            pose.Elevation = site.Center.y;
            return true;
        }

        bool TryLane(DoctrineContext c, FriendlyUnit actor, int2 target, int2 crest, int2 step,
            int clearance, int2 sea, out int2 landing)
        {
            landing = default;
            var start = c.Cell(actor.Pose.Position);
            var pose = actor.Pose;
            int2? turn = null, approach = null;
            if (start.y != crest.y)
            {
                // 先沿原车道退出，再横向对齐，避免流场将两段合成一次斜穿岸角的命令。
                var pivot = new int2(sea.x, start.y);
                if (start.x != pivot.x)
                {
                    if (!CanReach(c, actor, pivot) || !c.Free(actor.Definition, c.Center(pivot), ignoreActor: actor.Id) ||
                        !LandingLeg(actor, ref pose, c.Center(pivot), out _)) return false;
                    turn = pivot;
                }
                if (!CanReach(c, actor, sea) || !c.Free(actor.Definition, c.Center(sea), ignoreActor: actor.Id) ||
                    !LandingLeg(actor, ref pose, c.Center(sea), out _)) return false;
                approach = sea;
            }
            for (int length = clearance; length <= 2 * clearance; length++)
            {
                var exit = crest + step * length;
                if (!CanReach(c, actor, exit) || !OpenExit(c, actor, crest, exit)) continue;
                var aligned = pose;
                if (!LandingLeg(actor, ref aligned, c.Center(exit), out var site) || site.BottomY < map.Value.WaterY ||
                    !BuildingGrid.FitsColossus(ref map.Value, site)) continue;
                landing = turn ?? approach ?? exit;
                landings[actor.Id] = (target, crest, exit, turn, approach);
                return true;
            }
            return false;
        }

        bool OpenExit(DoctrineContext c, FriendlyUnit actor, int2 crest, int2 exit)
        {
            var end = c.Center(exit);
            if (!c.Free(actor.Definition, end, ignoreActor: actor.Id)) return false;
            // 矿心可以经过，但不能停车。已有矿场时还要保证从坡顶到停车点整段都能通过。
            float radius = actor.Definition.ChassisRadius;
            var from = c.Center(crest);
            foreach (var building in c.KnownBuildings)
            {
                var center = building.Box.Center(map.Value.CellSize);
                var nearest = math.clamp(center, math.min(from, end), math.max(from, end));
                if (building.Box.Intersects(nearest, radius, map.Value.CellSize)) return false;
            }
            return true;
        }

        // 沿预计耗时最短的路线回溯，只有从水侧越过坡顶的路径才需要直行出坡。
        // 先让整个底盘到达干地，再恢复原目标，避免车头刚过坡顶就横转。
        internal bool TryLanding(DoctrineContext c, FriendlyUnit actor, int2 target, out int2 landing)
        {
            landing = default;
            if (!actor.Definition.Identity.WalksOnSeabed || !map.Value.HeightField.IsCreated) return false;
            var start = c.Cell(actor.Pose.Position);
            ref var field = ref map.Value.HeightField;
            if (landings.TryGetValue(actor.Id, out var active))
            {
                // 中心过坡顶时车尾还在坡上。保留本次登陆点，直到到达、受阻或改换目标。
                if (math.all(active.target == target) &&
                    math.distancesq(actor.Pose.Position, c.Center(active.exit)) > .0001f &&
                    OpenExit(c, actor, active.crest, active.exit))
                {
                    if (active.turn is { } pivot && math.distancesq(actor.Pose.Position, c.Center(pivot)) <= .0001f)
                    {
                        active.turn = null;
                        landings[actor.Id] = active;
                    }
                    if (!active.turn.HasValue && active.approach is { } align &&
                        math.distancesq(actor.Pose.Position, c.Center(align)) <= .0001f)
                    {
                        active.approach = null;
                        landings[actor.Id] = active;
                    }
                    landing = active.turn ?? active.approach ?? active.exit;
                    return true;
                }
                landings.Remove(actor.Id);
            }
            if (!Inside(start) || !Inside(target) || math.all(start == target) ||
                (!field.TryGetLandingRamp(actor.Pose.Position, out _) &&
                 actor.Pose.BottomY(actor.Definition.Space) >= map.Value.WaterY) ||
                !field.TryHeight(c.Center(target), out float height) || height < map.Value.WaterY ||
                !Travel(c, actor, (cell, _) => math.all(cell == target), out _, null)) return false;

            int source = Index(start);
            for (int i = Index(target); i != source; i = parent[i])
            {
                var crest = Cell(parent[i]);
                if (!field.TryGetLandingRamp(c.Center(crest), out var local) || local.x != 0) continue;
                int2 step = Cell(i) - crest;
                if (step.x == 0 || field.TryGetLandingRamp(c.Center(Cell(i)), out _)) continue;
                int clearance = (int)math.ceil(2 * actor.Definition.ChassisRadius / map.Value.CellSize);
                // 目标可能比整车出坡点近，不能拿已提前收束的 Travel 距离表判断后者。
                // 原车道优先。矿心留空时继续直行一段，矿场挡路时在深水中先对准相邻车道。
                for (int shift = 0; ; shift++)
                {
                    bool onRamp = false;
                    for (int side = 1; side >= -1; side -= 2)
                    {
                        if (shift == 0 && side < 0) break;
                        var lane = crest + new int2(0, shift * side * step.x);
                        if (!field.TryGetLandingRamp(c.Center(lane), out var offset) || offset.x != 0) continue;
                        onRamp = true;
                        var sea = lane;
                        while (field.TryGetLandingRamp(c.Center(sea), out _)) sea -= step;
                        sea -= step * clearance;
                        if (TryLane(c, actor, target, lane, step, clearance, sea, out landing)) return true;
                        // 坡脚旁的海床起伏可能容得下纵向直行，却不够整车调头。再向外留两倍车宽。
                        if (start.y != lane.y && TryLane(c, actor, target, lane, step, clearance,
                            sea - step * (2 * clearance), out landing)) return true;
                    }
                    if (!onRamp) break;
                }
            }
            return false;
        }

        TraversalCell Departure(DoctrineContext c, FriendlyUnit actor, int profile, int source)
        {
            var edges = c.Terrain[profile + source];
            var id = actor.Definition.Identity;
            if (!edges.Allowed && (id.Domain is CombatDomain.Air or CombatDomain.SeaSurface or CombatDomain.Submerged ||
                id.Hover || id.IsAmphibious))
                return TraversalCell.Departure(ref map.Value, actor.Definition, actor.Pose.Position);
            return edges;
        }

        // 同一单位筛选多个目标时复用正向可达集。只缓存一份，偏心出发不能按格心复用。
        int[] DirectedRegion(DoctrineContext c, FriendlyUnit actor, int profile)
        {
            int type = actor.Definition.Identity.CatalogIndex;
            if (profile == lastProfile && type == lastType && math.all(actor.Pose.Position == lastPosition))
                return reachable;
            // 调用次数和耗时仅统计缓存未命中时的可达集计算。
            using var decision = DecisionProbe.Measure(DecisionModule.DirectedRegion);
            reachable ??= new int[queue.Length];
            Array.Clear(reachable, 0, reachable.Length);
            lastProfile = profile;
            lastType = type;
            lastPosition = actor.Pose.Position;
            int source = Index(c.Cell(lastPosition));
            var departure = Departure(c, actor, profile, source);
            if (departure.Allowed) reachable[source] = 1;
            queue[0] = source;
            int tail = 1;
            for (int head = 0; head < tail; head++)
            {
                int from = queue[head];
                var edges = from == source ? departure : c.Terrain[profile + from];
                for (int d = 0; d < 4; d++)
                {
                    if (!edges.CanCross(d)) continue;
                    int next = Index(Cell(from) + TraversalCell.Direction(d));
                    if (reachable[next] != 0 || !c.Terrain[profile + next].Allowed) continue;
                    reachable[next] = 1;
                    queue[tail++] = next;
                }
            }
            return reachable;
        }

        // 保留最近岸边的含义。按耗时从小到大访问，离目标同样近时保留先抵达的格。
        int2 Closest(DoctrineContext c, FriendlyUnit actor, int2 target, Func<int2, int2, bool> open)
        {
            var closest = c.Cell(actor.Pose.Position);
            float best = float.PositiveInfinity;
            bool Visit(int2 cell, int2 previous)
            {
                float distance = math.distancesq((float2)cell, target);
                if (distance < best) { best = distance; closest = cell; }
                return distance == 0;
            }
            Travel(c, actor, Visit, out _, null, open);
            return closest;
        }

        // 用最后两段路推算抵达射位前的转向。起点的前驱为自身，使用单位当前姿态。
        internal bool TryApproach(DoctrineContext c, FriendlyUnit actor, Func<int2, int2, int2, bool> accept,
            out int2 goal)
        {
            goal = c.Cell(actor.Pose.Position);
            bool Visit(int2 cell, int2 previous) => accept(cell, previous, Cell(parent[Index(previous)]));
            return Inside(goal) && Travel(c, actor, Visit, out goal, null);
        }

        // 与仿真的反向流场共用正向边耗时。矿点偏好以平地格数计，按同一比例换算。
        bool Travel(DoctrineContext c, FriendlyUnit actor, Func<int2, int2, bool> accept, out int2 goal,
            Func<int2, float> penalty, Func<int2, int2, bool> open = null)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.Travel);
            var stats = decision.counter;
            goal = c.Cell(actor.Pose.Position);
            int profile = c.Profiles[actor.Definition.Identity.CatalogIndex].ForPose(actor.Pose);
            int source = Index(goal);
            var departure = Departure(c, actor, profile, source);
            int scale = departure.Timed ? TraversalCell.FlatCost : 1;
            parent ??= new int[queue.Length];
            parent[source] = source;
            slots ??= new int[queue.Length];
            travelHeap ??= new long[queue.Length];
            Array.Fill(distances, -1);
            heapCount = 0;
            Relax(source, 0);
            float best = float.PositiveInfinity;
            while (heapCount > 0)
            {
                int from = Pop();
                int cost = distances[from];
                if (cost >= best) break;
                var cell = Cell(from);
                var edges = from == source ? departure : c.Terrain[profile + from];
                stats?.Candidate();
                if (!edges.Allowed) stats?.Reject(DecisionReject.Impassable);
                else if (accept(cell, Cell(parent[from])))
                {
                    float score = cost + (penalty?.Invoke(cell) ?? 0) * scale;
                    if (score < best) { best = score; goal = cell; }
                    else stats?.Reject(DecisionReject.Rank);
                    if (penalty == null) return true;
                }
                else stats?.Reject(DecisionReject.GoalFilter);
                for (int d = 0; d < 4; d++)
                {
                    if (!edges.CanCross(d)) continue;
                    // 与 Direction 的东、北、西、南顺序一致。只有动态通行判定需要邻格坐标。
                    int index = from + (d switch { 0 => 1, 1 => width, 2 => -1, _ => -width });
                    int time = cost + edges.Cost(d);
                    int previous = distances[index];
                    if (previous >= 0 && previous <= time || !c.Terrain[profile + index].Allowed ||
                        open != null && !open(cell, cell + TraversalCell.Direction(d))) continue;
                    parent[index] = from;
                    Relax(index, time);
                }
            }
            return math.isfinite(best);
        }

        // 高 32 位为有符号耗时，低 32 位为非负行优先索引。堆内比较无需再查距离表。
        void Put(int slot, long key)
        {
            slots[unchecked((int)key)] = slot;
            travelHeap[slot] = key;
        }

        void Relax(int index, int cost)
        {
            int i = distances[index] < 0 ? heapCount++ : slots[index];
            distances[index] = cost;
            long key = ((long)cost << 32) | (uint)index;
            while (i > 0)
            {
                int up = (i - 1) / 2;
                long ancestor = travelHeap[up];
                if (key >= ancestor) break;
                Put(i, ancestor);
                i = up;
            }
            Put(i, key);
        }

        int Pop()
        {
            int result = unchecked((int)travelHeap[0]);
            long last = travelHeap[--heapCount];
            int i = 0;
            while (2 * i + 1 < heapCount)
            {
                int child = 2 * i + 1;
                long first = travelHeap[child];
                if (child + 1 < heapCount && travelHeap[child + 1] < first)
                    first = travelHeap[++child];
                if (first >= last) break;
                Put(i, first);
                i = child;
            }
            Put(i, last);
            return result;
        }
    }
}

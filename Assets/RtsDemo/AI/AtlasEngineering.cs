using System.Collections.Generic;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;
using static RtsDemo.AI.DoctrinePlanning;

namespace RtsDemo.AI
{
    internal static class AtlasEngineering
    {
        static bool InRange(FriendlyUnit worker, float2 target)
        {
            float range = worker.Definition.Economy.WorkRange;
            return math.distancesq(worker.Pose.Position, target) <= range * range;
        }

        static void Stop(DoctrineContext c, FriendlyUnit worker) =>
            c.Commands.Move(worker, c.Cell(worker.Pose.Position), AiObjectiveKind.Defend, worker.Pose.Position);

        internal static bool Stance(DoctrineContext c, FriendlyUnit worker, float2 target,
            out int2 stance, float siteRadius = 0)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.Stance);
            var stats = decision.counter;
            stance = default;
            float size = c.Map.Value.CellSize;
            float range = worker.Definition.Economy.WorkRange;
            float clearance = math.max(size, siteRadius + worker.Definition.ChassisRadius);
            if (c.Map.Value.HeightField.IsCreated)
            {
                bool Available(int2 cell)
                {
                    var point = c.Center(cell);
                    float distance = math.distancesq(target, point);
                    stats?.Candidate();
                    if (!(distance <= range * range)) { stats?.Reject(DecisionReject.Range); return false; }
                    if (!(distance >= clearance * clearance)) { stats?.Reject(DecisionReject.Clearance); return false; }
                    if (!c.Free(worker.Definition, point, ignoreActor: worker.Id)) { stats?.Reject(DecisionReject.Blocked); return false; }
                    return true;
                }
                return c.Routes.TryNearest(c, worker, Available, out stance);
            }
            int radius = (int)math.ceil(range / size);
            float best = float.PositiveInfinity;
            for (int y = -radius; y <= radius; y++)
            for (int x = -radius; x <= radius; x++)
            {
                var cell = c.Cell(target) + new int2(x, y);
                var p = c.Center(cell);
                float distance = math.distancesq(target, p);
                float score = math.distancesq(worker.Pose.Position, p);
                if (distance > range * range || distance < clearance * clearance || score >= best ||
                    !c.Free(worker.Definition, p, ignoreActor: worker.Id) ||
                    math.any(ReachableGoal(c, worker, cell) != cell)) continue;
                best = score;
                stance = cell;
            }
            return best < float.PositiveInfinity;
        }

        internal static bool TryAssist(DoctrineContext c, FriendlyUnit worker, Dictionary<uint, int> pendingWalkers)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.Assist);
            var stats = decision.counter;
            var b = (AtlasFactionDoctrine.Budget)c.Budget;
            if (Active(c, worker, out _) || ContinueReclaim(c, worker, b.NeedsPower)) return true;
            var e = c.Observation.Economy;
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
            c.Orders.Refresh(orders);
            for (int priority = 0; priority < 3; priority++)
            {
                if (priority > 0 && (e.MassStalled || e.EnergyStalled)) break;
                foreach (int index in c.Orders.Active)
                {
                    var order = orders[index];
                    stats?.Candidate();
                    if (order.SeatIndex != worker.Seat) { stats?.Reject(DecisionReject.WrongSeat); continue; }
                    if (order.Status != WorkStatus.Active || order.Progress >= 1) { stats?.Reject(DecisionReject.Order); continue; }
                    bool site = order.Kind == WorkKind.Construction && order.SiteId != 0;
                    bool upgrade = order.Kind == WorkKind.FactoryUpgrade;
                    bool eligible = priority switch
                    {
                        0 => site && order.UnitId == 122,
                        1 => upgrade,
                        _ => site && b.Engineers >= 2 && order.UnitId is 160 or 161 or 166 or 167 or 170 or 171 or 108
                    };
                    if (!eligible) { stats?.Reject(DecisionReject.Priority); continue; }
                    var target = order.Position;
                    float limit = priority == 0 ? 3 : 2;
                    if (upgrade)
                    {
                        var factory = c.Allies.Find(u => u.Id == order.ProducerId);
                        if (factory.Id == 0 || !AtlasFactoryPolicy.Deployed(c, factory))
                        {
                            stats?.Reject(DecisionReject.NotDeployed);
                            continue;
                        }
                        limit = factory.Definition.Economy.BuildPower;
                        target = factory.Pose.Position;
                    }
                    // 工地按人数计，母厂按协助速度计。三阶工程兵的建造速度分别为 1、3、10。
                    pendingWalkers.TryGetValue(order.Id, out int walking);
                    float assigned = walking;
                    foreach (var ally in c.Allies)
                        if (ally.Seat == worker.Seat && !ally.IsSite && AtlasBuilding.IsEngineer(ally.Definition.Identity.UnitId) &&
                            c.Assignment(ally).OrderId == order.Id)
                            assigned += upgrade ? ally.Definition.Economy.BuildPower : 1;
                    if (assigned >= limit) { stats?.Reject(DecisionReject.Capacity); continue; }
                    if (InRange(worker, target))
                    {
                        Stop(c, worker);
                        c.Commands.Assist(worker, order);
                    }
                    else
                    {
                        if (!Stance(c, worker, target, out var stance)) { stats?.Reject(DecisionReject.Unreachable); continue; }
                        c.Commands.Move(worker, stance, AiObjectiveKind.Contest, c.Center(stance));
                        pendingWalkers[order.Id] = walking + (upgrade ? (int)worker.Definition.Economy.BuildPower : 1);
                    }
                    return true;
                }
            }
            return false;
        }

        static bool Guarded(DoctrineContext c, float2 target)
        {
            foreach (var enemy in c.Observation.Contacts)
                if ((enemy.Echo.Mask & IntelMask.Optical) != 0 &&
                    math.distancesq(enemy.Echo.Position, target) <= 100) return true;
            return false;
        }

        internal static bool ContinueReclaim(DoctrineContext c, FriendlyUnit worker, bool shortage)
        {
            uint id = c.Assignment(worker).WreckId;
            if (id == 0) return false;
            if (!shortage)
                foreach (var wreck in c.Wrecks)
                    if (wreck.id == id && InRange(worker, wreck.position) && !Guarded(c, wreck.position)) return true;
            c.Manager.SetComponentData(worker.Entity, default(WorkAssignment));
            return false;
        }

        internal static bool TryReclaim(DoctrineContext c, FriendlyUnit worker, bool nearbyOnly)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.Reclaim);
            var stats = decision.counter;
            var e = c.Observation.Economy;
            if (nearbyOnly && e.MassStorageCap > 0 && e.MassStored >= e.MassStorageCap * .95f) return false;
            float best = nearbyOnly ? 14 * 14 : 36 * 36;
            int selected = -1;
            int2 stance = default;
            for (int i = 0; i < c.Wrecks.Count; i++)
            {
                var wreck = c.Wrecks[i];
                float distance = math.distancesq(worker.Pose.Position, wreck.position);
                stats?.Candidate();
                if (distance > best) { stats?.Reject(DecisionReject.Range); continue; }
                if (Guarded(c, wreck.position)) { stats?.Reject(DecisionReject.Guarded); continue; }
                if (!InRange(worker, wreck.position))
                {
                    if (!Stance(c, worker, wreck.position, out var cell)) { stats?.Reject(DecisionReject.Unreachable); continue; }
                    stance = cell;
                }
                selected = i;
                best = distance;
            }
            if (selected < 0) return false;
            var target = c.Wrecks[selected];
            if (InRange(worker, target.position))
            {
                Stop(c, worker);
                c.Commands.Reclaim(worker, target.id, target.cell);
            }
            else c.Commands.Move(worker, stance, AiObjectiveKind.Contest, c.Center(stance));
            return true;
        }
    }
}

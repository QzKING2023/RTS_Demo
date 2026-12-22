using System.Collections.Generic;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed class AtlasGreedyMine
    {
        readonly Dictionary<int2, int2> stances = new();
        readonly Dictionary<int2, uint> retryAt = new();
        readonly List<(uint worker, int2 cell, float2 position, uint since, uint sent)> trips = new();
        uint lastDecision;

        static AtlasGreedyMine For(DoctrineContext c) => c.Observation.Influence.Mining ??= new AtlasGreedyMine();

        internal static void Defer(DoctrineContext c, int2 cell) =>
            For(c).retryAt[cell] = c.Tick + 5 * MatchState.TickRate;

        internal static void BeginDecision(DoctrineContext c)
        {
            // 已到场的工程由模拟反馈，只有仍在赶路的工程兵才检查是否连续三秒没有移动。
            var state = For(c);
            for (int i = state.trips.Count - 1; i >= 0; i--)
            {
                var trip = state.trips[i];
                var unit = c.Allies.Find(u => u.Id == trip.worker && u.Seat == c.Seat.SeatIndex);
                if (unit.Id == 0 || unit.Health <= 0)
                    Defer(c, trip.cell);
                else if (DoctrinePlanning.Active(c, unit, out var order))
                {
                    if (order.UnitId == 107 && order.Kind == WorkKind.Construction) continue;
                }
                else if (trip.sent == state.lastDecision)
                {
                    if (math.distancesq(trip.position, unit.Pose.Position) >= .04f)
                    {
                        state.trips[i] = (unit.Id, trip.cell, unit.Pose.Position, c.Tick, trip.sent);
                        continue;
                    }
                    if (c.Tick - trip.since < 3 * MatchState.TickRate) continue;
                    Defer(c, trip.cell);
                }
                state.trips.RemoveAt(i);
            }
            state.lastDecision = c.Tick;
        }

        internal static bool TryBuild(DoctrineContext c, FriendlyUnit worker)
        {
            if (!c.Catalog.Value.TryGetById(107, out var mine) ||
                !c.Budget.CanFund(worker, mine, WorkKind.Construction)) return false;
            var state = For(c);
            if (!state.Select(c, worker, mine, out var cell, out var approach))
                return DepositPlanning.Travel(c, worker, 107, default, null);

            int previous = state.trips.FindIndex(t => t.worker == worker.Id);
            uint since = c.Tick;
            if (previous >= 0)
            {
                if (math.all(state.trips[previous].cell == cell)) since = state.trips[previous].since;
                state.trips.RemoveAt(previous);
            }
            state.trips.Add((worker.Id, cell, worker.Pose.Position, since, c.Tick));
            if (approach.HasValue)
                return DepositPlanning.Travel(c, worker, 107, cell, approach);

            c.Commands.Move(worker, c.Cell(worker.Pose.Position), AiObjectiveKind.Defend, worker.Pose.Position);
            c.Commands.Work(worker, WorkKind.Construction, mine, c.Center(cell), beforeOrder: AiEventKind.BuilderArrived);
            return true;
        }

        bool Select(DoctrineContext c, FriendlyUnit worker, UnitDefinitionBlob mine, out int2 cell, out int2? approach)
        {
            cell = default;
            approach = null;
            float size = c.Map.Value.CellSize;
            float range = worker.Definition.Economy.WorkRange;
            int radius = (int)math.floor(range / size);
            stances.Clear();
            foreach (var deposit in c.Observation.Deposits)
            {
                if (retryAt.TryGetValue(deposit, out uint retry) && retry > c.Tick) continue;
                var site = c.Center(deposit);
                if (!c.Free(mine, site, ignoreActor: worker.Id) || Guarded(c, site)) continue;
                var area = BuildingGrid.At(107, site, size);
                bool CanWork(float2 position) => math.distancesq(site, position) <= range * range &&
                    !area.Intersects(position, worker.Definition.ChassisRadius, size);
                if (CanWork(worker.Pose.Position))
                {
                    cell = deposit;
                    return true;
                }
                for (int y = -radius; y <= radius; y++)
                for (int x = -radius; x <= radius; x++)
                {
                    var stance = deposit + new int2(x, y);
                    if (CanWork(c.Center(stance))) stances.TryAdd(stance, deposit);
                }
            }

            bool Available(int2 p) => stances.ContainsKey(p) && c.Free(worker.Definition, c.Center(p), ignoreActor: worker.Id);
            if (stances.Count == 0 || !c.Routes.TryNearest(c, worker, Available, out var goal)) return false;
            approach = goal;
            cell = stances[goal];
            return true;
        }

        static bool Guarded(DoctrineContext c, float2 site)
        {
            float radius = c.Map.Value.CellSize * 2;
            foreach (var contact in c.Observation.Contacts)
                if ((contact.Echo.Mask & IntelMask.Optical) != 0 && contact.Health > 0 &&
                    math.distancesq(contact.Echo.Position, site) <= radius * radius) return true;
            return false;
        }
    }
}

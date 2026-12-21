using System.Collections.Generic;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed class AtlasDispatch
    {
        internal readonly DoctrineContext Context;
        internal readonly StrategicPlan Plan;
        internal readonly AtlasTacticalMemory Memory;
        internal FriendlyUnit HomeGuard;
        internal bool GuardingProduction;
        internal bool RecalledHome, HomeAtRisk;
        internal bool MultipleFronts, OpponentEliminated, CheckingSite;
        internal int LiveAllyMask;
        internal int Defenders;
        internal readonly List<FriendlyUnit> Members = new();
        internal readonly List<AtlasTacticalObservation> Contacts = new();
        readonly HashSet<uint> available = new();
        readonly bool tracing;
        int ordinal;

        AtlasDispatch(DoctrineContext c, StrategicPlan plan)
        {
            Context = c;
            tracing = c.Manager.HasBuffer<AtlasTacticalDecision>(c.Match);
            Plan = plan;
            Memory = c.Observation.Influence.Tactics;
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.IsSite || unit.Definition.Combat.MoveSpeed <= 0 ||
                    unit.Definition.Economy.BuildPower > 0 || !SeatBudget.IsCombat(unit.Definition) ||
                    c.Manager.HasComponent<FactoryEgress>(unit.Entity)) continue;
                Members.Add(unit);
                available.Add(unit.Id);
            }
            foreach (var contact in c.Observation.Contacts)
            {
                var observed = AtlasTacticalObservation.From(c, contact);
                Contacts.Add(observed);
                if (tracing) c.Manager.GetBuffer<AtlasTacticalObservation>(c.Match).Add(observed);
            }
            if (Memory.LastSeen is { } history)
            {
                if (c.Observation.Influence.Visible(c.Cell(history.Position), c.Tick))
                    Memory.LastSeen = null;
                else if (tracing)
                    c.Manager.GetBuffer<AtlasTacticalObservation>(c.Match).Add(history);
            }
        }

        internal static void Run(DoctrineContext c, StrategicPlan plan, bool breakthroughInProgress)
        {
            var d = new AtlasDispatch(c, plan);
            AtlasDefense.Assign(d);
            // 先应对已经发生的袭击。求援、接应和巡逻共用同一名留守者，避免重复抽调。
            if (breakthroughInProgress)
            {
                d.HomeGuard = AtlasSupport.Reserve(d, localStandbyOnly: true);
                d.GuardingProduction = d.HomeGuard.Id != 0;
            }
            if (c.AlliedOperations) c.Support.Publish(d);
            else
            {
                // 没有队友求援流程时，主力、护卫和查探队仍按同一个本土威胁判断行动。
                d.HomeAtRisk = AtlasSiege.HomeThreat(c);
                if (d.GuardingProduction) AtlasSupport.KeepGuard(d);
                Complete(d);
            }
        }

        internal static void Complete(AtlasDispatch d)
        {
            var c = d.Context;
            // 本土防守和已承诺的援助先选人。留下的巨像不参加侧路集结，按自身底盘单独找路。
            List<FriendlyUnit> heavy = null;
            if (c.OwnedTypes.Contains(AtlasColossusRoute.Product))
            {
                heavy = d.Members.FindAll(u => u.Definition.Identity.UnitId == AtlasColossusRoute.Product && d.Available(u));
                foreach (var unit in heavy) d.available.Remove(unit.Id);
            }
            AtlasManeuver.Assign(d);
            AtlasVanguard.Assign(d);
            if (heavy != null)
                foreach (var unit in heavy) d.available.Add(unit.Id);
            AtlasColossusEscort.Assign(d, heavy);
            AtlasMainForce.Assign(d);
            foreach (var unit in d.Members)
                if (d.Available(unit))
                    d.Assign(unit, d.Offer(unit, AtlasTacticalTask.Hold, AtlasTacticalReason.NoContact,
                        c.Cell(unit.Pose.Position)));
        }

        internal bool Available(FriendlyUnit unit) => unit.Seat == Context.Seat.SeatIndex && available.Contains(unit.Id);

        internal AtlasTacticalOption Offer(FriendlyUnit unit, AtlasTacticalTask task, AtlasTacticalReason reason,
            int2 goal, AtlasTacticalObservation observation = default, int2? mine = null, float2? destination = null,
            bool eligible = true, int route = 0, int wave = 0, float travelSeconds = 0,
            bool focusVisibleCore = false)
        {
            var option = new AtlasTacticalOption
            {
                Seat = Context.Seat.SeatIndex, Tick = Context.Tick, Actor = unit.Id, Ordinal = ordinal++,
                Task = task, Reason = reason, Goal = goal, Observation = observation,
                HasMine = mine.HasValue, Mine = mine.GetValueOrDefault(), Eligible = eligible && Available(unit),
                HasDestination = destination.HasValue, Destination = destination.GetValueOrDefault(),
                Route = route, Wave = wave, TravelSeconds = travelSeconds, FocusVisibleCore = focusVisibleCore
            };
            if (tracing) Context.Manager.GetBuffer<AtlasTacticalOption>(Context.Match).Add(option);
            return option;
        }

        internal bool Assign(FriendlyUnit unit, AtlasTacticalOption choice, AtlasSupportEvent? acceptance = null)
        {
            var c = Context;
            if (!choice.Eligible || choice.Seat != c.Seat.SeatIndex || choice.Tick != c.Tick ||
                choice.Actor != unit.Id || unit.Seat != choice.Seat || !available.Remove(unit.Id)) return false;
            if (acceptance.HasValue) AtlasSupport.Record(c, acceptance.Value, choice.Observation);
            var objective = choice.Task switch
            {
                AtlasTacticalTask.Defend or AtlasTacticalTask.Hold or AtlasTacticalTask.Regroup or AtlasTacticalTask.Support
                    => AiObjectiveKind.Defend,
                AtlasTacticalTask.Advance or AtlasTacticalTask.Flank => AiObjectiveKind.Assault,
                AtlasTacticalTask.Assemble => AiObjectiveKind.Contest,
                _ => AiObjectiveKind.Scout
            };
            var previous = tracing ? c.Manager.GetComponentData<LandOrder>(unit.Entity) : default;
            bool written = c.Commands.MoveIfChanged(unit, choice.Goal, objective,
                choice.HasDestination ? choice.Destination : null,
                choice.Task == AtlasTacticalTask.Support ? choice.Wave : 0,
                choice.FocusVisibleCore ? choice.Observation.Position : null);
            if (tracing)
                c.Manager.GetBuffer<AtlasTacticalDecision>(c.Match).Add(new AtlasTacticalDecision
                {
                    Seat = choice.Seat, Tick = choice.Tick, Actor = unit.Id, Position = unit.Pose.Position,
                    Choice = choice, Written = written, Previous = previous,
                    Command = c.Manager.GetComponentData<LandOrder>(unit.Entity)
                });
            c.Movement.TryGetValue(unit.Id, out var progress);
            if (choice.Task == AtlasTacticalTask.Assemble && progress.Detour &&
                math.any(c.Cell(unit.Pose.Position) != choice.Goal) &&
                math.all(c.Manager.GetComponentData<LandOrder>(unit.Entity).GoalCell == c.Cell(unit.Pose.Position)))
            {
                if (progress.WaitingAtRally == 0) progress.WaitingAtRally = c.Tick;
            }
            else progress.WaitingAtRally = 0;
            int2? mine = choice.HasMine ? choice.Mine : null;
            if (progress.Task != choice.Task || progress.Reason != choice.Reason ||
                !System.Nullable.Equals(progress.Mine, mine) || progress.Route != choice.Route || progress.Wave != choice.Wave)
            {
                c.Commands.Emit(AiEventKind.TacticalAssignment, unit.Id, pos: c.Center(choice.Goal),
                    objective: objective, task: choice);
                progress.Task = choice.Task;
                progress.Reason = choice.Reason;
                progress.Mine = mine;
                progress.Route = choice.Route;
                progress.Wave = choice.Wave;
            }
            c.Movement[unit.Id] = progress;
            return true;
        }
    }
}

using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // One allocation per seat decision. The three doctrines submit their field units in SimId order.
    internal sealed class FieldDispatch
    {
        readonly uint guard;
        readonly int2 post;
        readonly Dictionary<uint, int2> defenders = new();

        internal FieldDispatch(DoctrineContext c)
        {
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) == 0 || contact.Health <= 0 || contact.Core) continue;
                var cell = c.Cell(contact.Echo.Position);
                if (!StrategicCommander.NearHome(cell, c.Observation.Home)) continue;
                // Select one compatible responder per identified incursion, nearest first.
                var target = c.Catalog.Value.GetByIndex(contact.CatalogIndex);
                float best = float.PositiveInfinity;
                uint selected = 0;
                int2 goal = default;
                foreach (var unit in c.Allies)
                {
                    if (unit.Seat != c.Seat.SeatIndex || !SeatBudget.IsCombat(unit.Definition) ||
                        defenders.ContainsKey(unit.Id)) continue;
                    float distance = math.distancesq(contact.Echo.Position, unit.Pose.Position);
                    if (distance >= best) continue;
                    var approach = DoctrinePlanning.ReachableGoal(c, unit, cell);
                    if (!LandCombatSystem.IsCandidate(unit.Definition, target,
                        math.distancesq(c.Center(approach), contact.Echo.Position), contact.Echo.Mask)) continue;
                    best = distance;
                    selected = unit.Id;
                    goal = approach;
                }
                if (selected != 0) defenders.Add(selected, goal);
            }
            if (c.Observation.CombatCount < 2) return;
            foreach (var deposit in c.Observation.Deposits)
            foreach (var unit in c.Allies)
            {
                var def = unit.Definition;
                if (unit.Seat != c.Seat.SeatIndex || !SeatBudget.IsCombat(def) || defenders.ContainsKey(unit.Id) ||
                    def.Identity.Role == TacticalRole.ReconSensor ||
                    (def.Weapon.TargetDomains & CombatDomainMask.Land) == 0 ||
                    math.any(DoctrinePlanning.ReachableGoal(c, unit, deposit) != deposit)) continue;
                // Watch the approaches without occupying the collector's construction site.
                for (int d = 0; d < 4; d++)
                {
                    var cell = deposit + TraversalCell.Direction(d);
                    if (c.Structures.Contains(cell) || c.Observation.Deposits.Contains(cell) ||
                        math.any(DoctrinePlanning.ReachableGoal(c, unit, cell) != cell)) continue;
                    guard = unit.Id;
                    post = cell;
                    return;
                }
            }
        }

        internal void Dispatch(StrategicPlan plan, DoctrineContext c, FriendlyUnit unit)
        {
            if (defenders.TryGetValue(unit.Id, out var cell))
                c.Commands.Move(unit, cell, AiObjectiveKind.Defend);
            else if (unit.Id == guard && plan.Objective == AiObjectiveKind.Scout)
                c.Commands.Move(unit, post, AiObjectiveKind.Contest);
            else c.Commands.Move(unit, DoctrinePlanning.ReachableGoal(c, unit, plan.ObjectiveCell), plan.Objective);
        }
    }
}

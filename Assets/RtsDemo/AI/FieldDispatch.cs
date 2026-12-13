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
        readonly uint scout;
        readonly int2 echo;
        readonly Dictionary<uint, int2> defenders = new();

        internal FieldDispatch(DoctrineContext c)
        {
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) == 0 || contact.Health <= 0 || contact.Core) continue;
                var cell = c.Cell(contact.Echo.Position);
                if (!StrategicCommander.NearHome(cell, c.Observation.Home)) continue;
                // Select one compatible responder per identified incursion, nearest first.
                float best = float.PositiveInfinity;
                uint selected = 0;
                int2 goal = default;
                foreach (var unit in c.Allies)
                {
                    if (unit.Seat != c.Seat.SeatIndex || !SeatBudget.IsCombat(unit.Definition) ||
                        defenders.ContainsKey(unit.Id)) continue;
                    float distance = math.distancesq(contact.Echo.Position, unit.Pose.Position);
                    if (distance >= best || !Approach(c, unit, contact, out var approach)) continue;
                    best = distance;
                    selected = unit.Id;
                    goal = approach;
                }
                if (selected != 0) defenders.Add(selected, goal);
            }
            // The echo provides a location, never a unit identity or height.
            float nearest = float.PositiveInfinity;
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) != 0) continue;
                var cell = c.Cell(contact.Echo.Position);
                float distance = math.distancesq((float2)cell, c.Observation.Home);
                if (distance >= nearest) continue;
                float range = 0;
                foreach (var unit in c.Allies)
                {
                    var def = unit.Definition;
                    if (unit.Seat != c.Seat.SeatIndex || !SeatBudget.IsCombat(def) || defenders.ContainsKey(unit.Id) ||
                        def.Combat.OpticalRange <= range ||
                        (contact.Echo.Mask & IntelMask.Sonar) != 0 && def.Combat.SonarRange <= 0 ||
                        math.any(DoctrinePlanning.ReachableGoal(c, unit, cell) != cell)) continue;
                    scout = unit.Id;
                    echo = cell;
                    nearest = distance;
                    range = def.Combat.OpticalRange;
                }
            }
            if (c.Observation.CombatCount < 2) return;
            foreach (var deposit in c.Observation.Deposits)
            foreach (var unit in c.Allies)
            {
                var def = unit.Definition;
                if (unit.Seat != c.Seat.SeatIndex || !SeatBudget.IsCombat(def) || defenders.ContainsKey(unit.Id) ||
                    unit.Id == scout || def.Identity.Role == TacticalRole.ReconSensor ||
                    (def.Weapon.TargetDomains & CombatDomainMask.Land) == 0) continue;
                // Prefer an existing legal watch over a newly revealed, slightly closer deposit.
                var previous = c.Manager.GetComponentData<LandOrder>(unit.Entity);
                bool returning = previous.HasGoal && math.csum(math.abs(previous.GoalCell - deposit)) == 1;
                if (guard != 0 && !returning || math.any(DoctrinePlanning.ReachableGoal(c, unit, deposit) != deposit)) continue;
                // Watch the approaches without occupying the collector's construction site.
                for (int d = 0; d < 4; d++)
                {
                    var cell = deposit + TraversalCell.Direction(d);
                    if (c.Structures.Contains(cell) || c.Observation.Deposits.Contains(cell) ||
                        math.any(DoctrinePlanning.ReachableGoal(c, unit, cell) != cell)) continue;
                    bool keep = returning && math.all(previous.GoalCell == cell);
                    if (keep || guard == 0)
                    {
                        guard = unit.Id;
                        post = cell;
                    }
                    if (keep) return;
                    if (!returning) break;
                }
            }
        }

        static bool Approach(DoctrineContext c, in FriendlyUnit unit, in Contact contact, out int2 approach)
        {
            var target = c.Catalog.Value.GetByIndex(contact.CatalogIndex);
            approach = DoctrinePlanning.ReachableGoal(c, unit, c.Cell(contact.Echo.Position));
            // A coastal or cliff approach may be useful even when the target cell is not traversable.
            return LandCombatSystem.IsCandidate(unit.Definition, target,
                math.distancesq(c.Center(approach), contact.Echo.Position), contact.Echo.Mask);
        }

        internal void Dispatch(StrategicPlan plan, DoctrineContext c, FriendlyUnit unit)
        {
            if (defenders.TryGetValue(unit.Id, out var cell))
            {
                c.Commands.Move(unit, cell, AiObjectiveKind.Defend);
                return;
            }
            int priority = 0;
            float best = float.PositiveInfinity;
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) == 0 || contact.Health <= 0) continue;
                if (!contact.Core && StrategicCommander.NearHome(c.Cell(contact.Echo.Position), c.Observation.Home)) continue;
                int rank = contact.Core ? 3 : contact.Structure ? 2 : 1;
                float distance = math.distancesq(contact.Echo.Position, unit.Pose.Position);
                if (rank < priority || rank == priority && distance >= best ||
                    !Approach(c, unit, contact, out var goal)) continue;
                cell = goal;
                priority = rank;
                best = distance;
            }
            if (priority != 0)
                c.Commands.Move(unit, cell, priority == 3 ? AiObjectiveKind.Assault :
                    priority == 2 ? AiObjectiveKind.Raid : AiObjectiveKind.Contest);
            else if (unit.Id == scout) c.Commands.Move(unit, echo, AiObjectiveKind.Scout);
            else if (unit.Id == guard) c.Commands.Move(unit, post, AiObjectiveKind.Contest);
            else
            {
                var search = c.Observation.Contacts.Count == 0 ? plan.ObjectiveCell : c.Observation.Search;
                c.Commands.Move(unit, c.Routes.Explore(c, unit, search), AiObjectiveKind.Scout);
            }
        }
    }
}

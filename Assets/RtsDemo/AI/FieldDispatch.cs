using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // One allocation per seat decision. Allies are in SimId order for stable ties.
    internal sealed class FieldDispatch
    {
        readonly DoctrineContext c;
        readonly (uint actor, int2 goal) guard;
        readonly (uint actor, int2 goal, float2? destination) scout;
        readonly Dictionary<uint, (int2 goal, float2? destination)> defenders = new();

        internal FieldDispatch(DoctrineContext context)
        {
            c = context;
            ReserveDefenders();
            scout = InvestigateEcho();
            guard = WatchDeposit();
        }

        bool Available(in FriendlyUnit unit) => unit.Seat == c.Seat.SeatIndex &&
            unit.Definition.Combat.MoveSpeed > 0 && SeatBudget.IsCombat(unit.Definition) && !defenders.ContainsKey(unit.Id);

        void ReserveDefenders()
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
                    if (!Available(unit)) continue;
                    float distance = math.distancesq(contact.Echo.Position, unit.Pose.Position);
                    if (distance >= best || !Approach(unit, contact, out var approach)) continue;
                    best = distance;
                    selected = unit.Id;
                    goal = approach;
                }
                if (selected != 0) defenders.Add(selected, (goal, Destination(goal, contact)));
            }
        }

        // The echo provides a location, never a unit identity or height.
        (uint, int2, float2?) InvestigateEcho()
        {
            (uint, int2, float2?) chosen = default;
            float nearest = float.PositiveInfinity;
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) != 0) continue;
                var cell = c.Cell(contact.Echo.Position);
                float distance = math.distancesq((float2)cell, c.Observation.Home);
                if (distance >= nearest) continue;
                float range = 0, travel = float.PositiveInfinity;
                foreach (var unit in c.Allies)
                {
                    var def = unit.Definition;
                    if (!Available(unit) || def.Combat.OpticalRange <= 0 || def.Combat.OpticalRange < range ||
                        (contact.Echo.Mask & IntelMask.Sonar) != 0 && def.Combat.SonarRange <= 0) continue;
                    // A radar echo can be within sight from a reachable shore. Only the
                    // simulation may resolve identity and occlusion after the scout arrives.
                    var approach = DoctrinePlanning.ReachableGoal(c, unit, cell);
                    bool fromShore = math.any(approach != cell);
                    if (fromShore && ((contact.Echo.Mask & IntelMask.Radar) == 0 ||
                        math.distance(c.Center(approach), contact.Echo.Position) > def.Combat.OpticalRange)) continue;
                    // At equal sight range prefer direct access, then the closer
                    // observation point. Keep SimId order for equivalent choices.
                    float leg = fromShore ? math.distancesq(unit.Pose.Position, c.Center(approach)) : 0;
                    if (def.Combat.OpticalRange == range && leg >= travel) continue;
                    chosen = (unit.Id, approach, fromShore ? c.Center(approach) : null);
                    nearest = distance;
                    range = def.Combat.OpticalRange;
                    travel = leg;
                }
            }
            return chosen;
        }

        bool CanReach(in FriendlyUnit unit, int2 cell) =>
            math.all(DoctrinePlanning.ReachableGoal(c, unit, cell) == cell);

        bool CanGuard(in FriendlyUnit unit) => Available(unit) && unit.Id != scout.actor &&
            unit.Definition.Identity.Role != TacticalRole.ReconSensor &&
            (unit.Definition.Weapon.TargetDomains & CombatDomainMask.Land) != 0;

        bool OpenPost(in FriendlyUnit unit, int2 cell) => !c.Structures.Contains(cell) &&
            !c.Observation.Deposits.Contains(cell) && CanReach(unit, cell);

        (uint, int2) WatchDeposit()
        {
            var deposits = c.Observation.Deposits;
            if (deposits.Count == 0 || c.Observation.CombatCount - defenders.Count < 2) return default;

            // Keep the current watch while its site is still visible, unclaimed and reachable.
            foreach (var unit in c.Allies)
            {
                if (!CanGuard(unit) || !c.Movement.TryGetValue(unit.Id, out var progress) ||
                    progress.Objective != AiObjectiveKind.Contest) continue;
                var previous = c.Manager.GetComponentData<LandOrder>(unit.Entity);
                if (!previous.HasGoal || !OpenPost(unit, previous.GoalCell)) continue;
                for (int d = 0; d < 4; d++)
                {
                    var site = previous.GoalCell + TraversalCell.Direction(d);
                    if (deposits.Contains(site) && CanReach(unit, site)) return (unit.Id, previous.GoalCell);
                }
            }

            // Watch the approaches without occupying the collector's construction site.
            foreach (var deposit in c.Observation.Deposits)
            foreach (var unit in c.Allies)
            {
                if (!CanGuard(unit) || !CanReach(unit, deposit)) continue;
                for (int d = 0; d < 4; d++)
                {
                    var cell = deposit + TraversalCell.Direction(d);
                    if (OpenPost(unit, cell)) return (unit.Id, cell);
                }
            }
            return default;
        }

        bool Approach(in FriendlyUnit unit, in Contact contact, out int2 approach)
        {
            var target = c.Catalog.Value.GetByIndex(contact.CatalogIndex);
            approach = DoctrinePlanning.ReachableGoal(c, unit, c.Cell(contact.Echo.Position));
            // A coastal or cliff approach may be useful even when the target cell is not traversable.
            return LandCombatSystem.IsCandidate(unit.Definition, target,
                math.distancesq(c.Center(approach), contact.Echo.Position), contact.Echo.Mask);
        }

        // Approach checks range from the cell center. Stopping at the near edge of
        // an adjacent cell can leave a land unit unable to engage from the shore.
        float2? Destination(int2 goal, in Contact contact) =>
            math.any(goal != c.Cell(contact.Echo.Position)) ? c.Center(goal) : null;

        internal void Dispatch(StrategicPlan plan, in FriendlyUnit unit)
        {
            if (defenders.TryGetValue(unit.Id, out var defense))
            {
                c.Commands.Move(unit, defense.goal, AiObjectiveKind.Defend, defense.destination);
                return;
            }
            int2 cell = default;
            int priority = 0;
            float best = float.PositiveInfinity;
            float2? destination = null;
            foreach (var contact in c.Observation.Contacts)
            {
                if ((contact.Echo.Mask & IntelMask.Optical) == 0 || contact.Health <= 0) continue;
                if (!contact.Core && StrategicCommander.NearHome(c.Cell(contact.Echo.Position), c.Observation.Home)) continue;
                int rank = contact.Core ? 3 : contact.Structure ? 2 : 1;
                float distance = math.distancesq(contact.Echo.Position, unit.Pose.Position);
                if (rank < priority || rank == priority && distance >= best ||
                    !Approach(unit, contact, out var goal)) continue;
                cell = goal;
                destination = Destination(cell, contact);
                priority = rank;
                best = distance;
            }
            if (priority != 0)
                c.Commands.Move(unit, cell, priority == 3 ? AiObjectiveKind.Assault :
                    priority == 2 ? AiObjectiveKind.Raid : AiObjectiveKind.Contest, destination);
            else if (unit.Id == scout.actor) c.Commands.Move(unit, scout.goal, AiObjectiveKind.Scout, scout.destination);
            else if (unit.Id == guard.actor) c.Commands.Move(unit, guard.goal, AiObjectiveKind.Contest);
            else
            {
                var search = c.Observation.Contacts.Count == 0 ? plan.ObjectiveCell : c.Observation.Search;
                c.Commands.Move(unit, c.Routes.Explore(c, unit, search), AiObjectiveKind.Scout);
            }
        }
    }
}

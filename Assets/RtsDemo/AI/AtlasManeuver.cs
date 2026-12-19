using RtsDemo.Core;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasManeuver
    {
        internal static void Assign(AtlasDispatch d)
        {
            // A lost contact is a fixed place to revisit. It cannot justify a
            // new attack order for the main force or a claim of enemy losses.
            if (d.Contacts.Count != 0 || d.Memory.LastSeen is not { } last) return;
            var c = d.Context;
            foreach (var unit in d.Members)
            {
                if (!d.Available(unit) || unit.Definition.Identity.Role != TacticalRole.ReconSensor) continue;
                var goal = DoctrinePlanning.ReachableGoal(c, unit, c.Cell(last.Position));
                bool reachable = math.distance(c.Center(goal), last.Position) <= unit.Definition.Combat.OpticalRange;
                var option = d.Offer(unit, AtlasTacticalTask.Investigate,
                    reachable ? AtlasTacticalReason.LastSeen : AtlasTacticalReason.Unreachable, goal, last,
                    eligible: reachable);
                if (d.Assign(unit, option)) return;
            }
        }
    }
}

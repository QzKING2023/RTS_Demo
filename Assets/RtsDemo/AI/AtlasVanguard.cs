using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasVanguard
    {
        internal static void Assign(AtlasDispatch d)
        {
            var c = d.Context;
            var scout = d.Members.Find(unit => d.Available(unit) &&
                unit.Definition.Identity.Role == TacticalRole.ReconSensor);
            if (scout.Id == 0) return;
            AtlasTacticalOption choice = default;
            foreach (var target in d.Contacts)
            {
                if ((target.Mask & IntelMask.Optical) != 0) continue;
                var goal = DoctrinePlanning.ReachableGoal(c, scout, c.Cell(target.Position));
                bool reachable = math.distance(c.Center(goal), target.Position) <= scout.Definition.Combat.OpticalRange &&
                    ((target.Mask & IntelMask.Radar) != 0 || scout.Definition.Combat.SonarRange > 0);
                var option = d.Offer(scout, AtlasTacticalTask.Investigate,
                    reachable ? AtlasTacticalReason.AnonymousSignal : AtlasTacticalReason.Unreachable,
                    goal, target, eligible: reachable);
                if (!choice.Eligible && option.Eligible) choice = option;
            }
            if (!choice.Eligible)
                choice = d.Offer(scout, AtlasTacticalTask.Scout, AtlasTacticalReason.Search,
                    c.Routes.Explore(c, scout, c.Observation.Search));
            d.Assign(scout, choice);
        }
    }
}

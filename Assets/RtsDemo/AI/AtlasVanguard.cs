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
            d.Memory.Front.Scout = scout.Id;
            if (scout.Id == 0) return;
            AtlasTacticalOption choice = default;
            float sight = scout.Definition.Combat.OpticalRange;
            foreach (var target in d.Contacts)
            {
                if (d.Memory.GuardedTargets.Contains(c.Cell(target.Position))) continue;
                if ((target.Mask & IntelMask.Optical) != 0)
                {
                    if (math.distance(scout.Pose.Position, target.Position) > sight) continue;
                    // Keep the observation post instead of driving into the unit just spotted.
                    var watch = d.Offer(scout, AtlasTacticalTask.Investigate, AtlasTacticalReason.OpticalContact,
                        c.Cell(scout.Pose.Position), target, NearbyMine(c, target.Position));
                    if (!choice.Eligible || choice.Reason != AtlasTacticalReason.OpticalContact) choice = watch;
                    continue;
                }
                var goal = DoctrinePlanning.ReachableGoal(c, scout, c.Cell(target.Position));
                bool reachable = math.distance(c.Center(goal), target.Position) <= sight &&
                    ((target.Mask & IntelMask.Radar) != 0 || scout.Definition.Combat.SonarRange > 0);
                var option = d.Offer(scout, AtlasTacticalTask.Investigate,
                    reachable ? AtlasTacticalReason.AnonymousSignal : AtlasTacticalReason.Unreachable,
                    goal, target, NearbyMine(c, target.Position), eligible: reachable);
                if (!choice.Eligible && option.Eligible) choice = option;
            }
            var search = d.Offer(scout, AtlasTacticalTask.Scout, AtlasTacticalReason.Search,
                c.Routes.Explore(c, scout, c.Observation.Search));
            d.Assign(scout, choice.Eligible ? choice : search);
        }

        internal static int2? NearbyMine(DoctrineContext c, float2 position)
        {
            int2? nearest = null;
            float limit = 5 * c.Map.Value.CellSize;
            float best = limit * limit;
            foreach (var mine in c.Observation.Influence.KnownDeposits)
            {
                float distance = math.distancesq(c.Center(mine), position);
                if (distance > best || distance == best && nearest is { } other &&
                    (mine.y, mine.x).CompareTo((other.y, other.x)) >= 0) continue;
                best = distance;
                nearest = mine;
            }
            return nearest;
        }
    }
}

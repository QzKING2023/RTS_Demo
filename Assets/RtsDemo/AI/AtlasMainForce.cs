using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasMainForce
    {
        internal static void Assign(AtlasDispatch d)
        {
            var c = d.Context;
            foreach (var unit in d.Members)
            {
                if (!d.Available(unit)) continue;
                AtlasTacticalOption choice = default;
                foreach (var target in d.Contacts)
                {
                    if ((target.Mask & IntelMask.Optical) == 0 || target.Health <= 0 ||
                        !c.Catalog.Value.TryGetById(target.UnitId, out var enemy)) continue;
                    var goal = DoctrinePlanning.ReachableGoal(c, unit, c.Cell(target.Position));
                    bool canFight = LandCombatSystem.IsCandidate(unit.Definition, enemy,
                        math.distancesq(c.Center(goal), target.Position), target.Mask);
                    var option = d.Offer(unit, AtlasTacticalTask.Advance,
                        canFight ? AtlasTacticalReason.OpticalContact : AtlasTacticalReason.Incompatible,
                        goal, target, eligible: canFight);
                    if (!choice.Eligible && option.Eligible) choice = option;
                }
                if (choice.Eligible) d.Assign(unit, choice);
            }
        }
    }
}

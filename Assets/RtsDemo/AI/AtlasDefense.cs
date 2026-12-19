using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasDefense
    {
        internal static void Assign(AtlasDispatch d)
        {
            var c = d.Context;
            foreach (var target in d.Contacts)
            {
                if ((target.Mask & IntelMask.Optical) == 0 || target.Health <= 0 ||
                    !StrategicCommander.NearHome(c.Cell(target.Position), c.Observation.Home) ||
                    !c.Catalog.Value.TryGetById(target.UnitId, out var enemy) || enemy.Weapon.Mode == WeaponMode.None)
                    continue;

                var candidates = d.Members.FindAll(d.Available);
                candidates.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
                (bool, float, uint) Rank(FriendlyUnit unit) =>
                    (unit.Definition.Identity.Role == TacticalRole.ReconSensor,
                     math.distancesq(unit.Pose.Position, target.Position), unit.Id);

                FriendlyUnit responder = default;
                AtlasTacticalOption choice = default;
                foreach (var unit in candidates)
                {
                    var goal = DoctrinePlanning.ReachableGoal(c, unit, c.Cell(target.Position));
                    bool canFight = LandCombatSystem.IsCandidate(unit.Definition, enemy,
                        math.distancesq(c.Center(goal), target.Position), target.Mask);
                    var option = d.Offer(unit, AtlasTacticalTask.Defend,
                        canFight ? AtlasTacticalReason.HomeThreat : AtlasTacticalReason.Incompatible, goal, target,
                        destination: math.any(goal != c.Cell(target.Position)) ? c.Center(goal) : null,
                        eligible: canFight);
                    if (choice.Eligible || !option.Eligible) continue;
                    responder = unit;
                    choice = option;
                }
                if (choice.Eligible) d.Assign(responder, choice);
            }
        }
    }
}

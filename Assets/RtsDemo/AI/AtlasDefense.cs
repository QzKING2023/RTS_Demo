using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal readonly HashSet<int2> GuardedTargets = new();
    }

    internal static class AtlasDefense
    {
        internal static void Assign(AtlasDispatch d)
        {
            var c = d.Context;
            d.Memory.GuardedTargets.Clear();
            foreach (var mine in c.Allies)
            {
                var cell = c.Cell(mine.Pose.Position);
                if (mine.Seat != c.Seat.SeatIndex || mine.Definition.Economy.ExtractionRate <= 0 ||
                    c.Observation.Economy.MassGeneration <= 0 || !c.Observation.Influence.KnownDeposits.Contains(cell))
                    continue;
                foreach (var target in d.Contacts)
                {
                    if ((target.Mask & IntelMask.Optical) == 0 || target.Health <= 0 ||
                        !c.Catalog.Value.TryGetById(target.UnitId, out var enemy) ||
                        !LandCombatSystem.IsCandidate(enemy, mine.Definition,
                            math.distancesq(target.Position, mine.Pose.Position), target.Mask)) continue;
                    d.Memory.GuardedTargets.Add(c.Cell(target.Position));
                    GuardMine(d, cell, target, enemy);
                }
            }

            foreach (var target in d.Contacts)
            {
                if ((target.Mask & IntelMask.Optical) == 0 || target.Health <= 0 ||
                    d.Memory.GuardedTargets.Contains(c.Cell(target.Position)) ||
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
                if (choice.Eligible && d.Assign(responder, choice))
                    d.Memory.GuardedTargets.Add(c.Cell(target.Position));
            }
        }

        static void GuardMine(AtlasDispatch d, int2 mine, AtlasTacticalObservation target, UnitDefinitionBlob enemy)
        {
            var candidates = d.Members.FindAll(d.Available);
            (bool, float, uint) Rank(FriendlyUnit unit) =>
                (unit.Definition.Identity.Role == TacticalRole.ReconSensor,
                    math.distancesq(unit.Pose.Position, target.Position), unit.Id);
            candidates.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            FriendlyUnit guard = default;
            AtlasTacticalOption chosen = default;
            foreach (var unit in candidates)
            {
                var distance = math.distancesq(unit.Pose.Position, target.Position);
                bool compatible = LandCombatSystem.IsCandidate(unit.Definition, enemy, 0, target.Mask);
                bool inRange = compatible && LandCombatSystem.IsCandidate(unit.Definition, enemy, distance, target.Mask);
                var reason = !compatible ? AtlasTacticalReason.Incompatible : chosen.Eligible ?
                    AtlasTacticalReason.Covered : inRange ? AtlasTacticalReason.MineThreat : AtlasTacticalReason.TooLate;
                var option = d.Offer(unit, AtlasTacticalTask.Defend, reason, d.Context.Cell(unit.Pose.Position),
                    target, mine, eligible: reason == AtlasTacticalReason.MineThreat);
                if (!option.Eligible) continue;
                guard = unit;
                chosen = option;
            }
            if (chosen.Eligible) d.Assign(guard, chosen);
        }
    }
}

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
        internal AtlasInterception Interception;
        internal readonly Dictionary<int2, (uint id, float hp, uint hurt, bool seen)> MineHealth = new();
        internal Dictionary<uint, int2> MineGuards = new(), PreviousGuards = new();
    }

    internal static class AtlasDefense
    {
        internal static void Assign(AtlasDispatch d)
        {
            var c = d.Context;
            var memory = d.Memory;
            memory.GuardedTargets.Clear();
            (memory.MineGuards, memory.PreviousGuards) = (memory.PreviousGuards, memory.MineGuards);
            memory.MineGuards.Clear();
            foreach (var mine in c.Allies)
            {
                var cell = c.Cell(mine.Pose.Position);
                if (mine.Seat != c.Seat.SeatIndex || mine.Definition.Economy.ExtractionRate <= 0 ||
                    c.Observation.Economy.MassGeneration <= 0 || !c.Observation.Influence.KnownDeposits.Contains(cell))
                    continue;
                memory.MineHealth.TryGetValue(cell, out var prior);
                uint hurt = prior.id == mine.Id ? prior.hurt : 0;
                bool seen = false;
                foreach (var target in d.Contacts)
                {
                    if ((target.Mask & IntelMask.Optical) == 0 || target.Health <= 0 ||
                        !c.Catalog.Value.TryGetById(target.UnitId, out var enemy) ||
                        !LandCombatSystem.IsCandidate(enemy, mine.Definition,
                            math.distancesq(target.Position, mine.Pose.Position), target.Mask)) continue;
                    seen = true;
                    memory.GuardedTargets.Add(c.Cell(target.Position));
                    GuardMine(d, mine, target, enemy);
                }

                // 失去目视时不把交火末尾的受损算作另一名袭击者。
                // 此后新发生的伤害只能说明本席采矿机受损，不能推断射手位置或身份。
                if (seen) hurt = 0;
                else if (prior.id == mine.Id && !prior.seen && mine.Health < prior.hp) hurt = c.Tick;
                memory.MineHealth[cell] = (mine.Id, mine.Health, hurt, seen);
                if (!seen && hurt != 0 && c.Tick - hurt < MatchState.TickRate)
                    GuardMine(d, mine, default, default);
            }

            // 记录解除防守的原因，保留本轮指挥权给侦察和主力。
            foreach (var member in d.Members)
                if (memory.PreviousGuards.TryGetValue(member.Id, out var prior) &&
                    (!memory.MineGuards.TryGetValue(member.Id, out var current) || math.any(current != prior)))
                    d.Offer(member, AtlasTacticalTask.Defend, AtlasTacticalReason.Released,
                        c.Cell(member.Pose.Position), mine: prior, eligible: false);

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

        static void GuardMine(AtlasDispatch d, FriendlyUnit mine, AtlasTacticalObservation target, UnitDefinitionBlob enemy)
        {
            var c = d.Context;
            var cell = c.Cell(mine.Pose.Position);
            var route = d.Memory.Interception ??= new AtlasInterception(c.Map.Value.Cells.Length);
            bool confirmed = (target.Mask & IntelMask.Optical) != 0;
            var destination = confirmed ? target.Position : mine.Pose.Position;
            // 射手未知时只调附近的侦察车，按五秒内能复查现场筛选。目视后按公开武器参数估算。
            float deadline = 5;
            if (confirmed)
            {
                var weapon = enemy.Weapon;
                float shots = math.ceil(mine.Health / weapon.Damage);
                deadline = (shots - 1) * weapon.ReloadTicks / MatchState.TickRate;
                if (weapon.Speed > 0) deadline += math.distance(mine.Pose.Position, target.Position) / weapon.Speed;
            }
            var candidates = new List<(FriendlyUnit unit, int2 goal, float seconds, AtlasTacticalReason reason)>();
            foreach (var unit in d.Members)
            {
                if (!d.Available(unit)) continue;
                var goal = c.Cell(unit.Pose.Position);
                float seconds = 0;
                bool compatible = confirmed ? LandCombatSystem.IsCandidate(unit.Definition, enemy, 0, target.Mask)
                    : unit.Definition.Identity.Role == TacticalRole.ReconSensor;
                float reach = confirmed ? unit.Definition.Weapon.Range : unit.Definition.Combat.OpticalRange;
                var reason = !compatible ? AtlasTacticalReason.Incompatible
                    : !route.Approach(c, unit, cell, destination, reach, out goal, out seconds)
                    ? AtlasTacticalReason.Unreachable
                    : seconds > deadline ? AtlasTacticalReason.TooLate : AtlasTacticalReason.MineThreat;
                candidates.Add((unit, goal, seconds, reason));
            }
            candidates.Sort((a, b) =>
                (a.reason != AtlasTacticalReason.MineThreat, a.seconds, a.unit.Definition.Identity.Role == TacticalRole.ReconSensor, a.unit.Id)
                .CompareTo((b.reason != AtlasTacticalReason.MineThreat, b.seconds, b.unit.Definition.Identity.Role == TacticalRole.ReconSensor, b.unit.Id)));

            FriendlyUnit guard = default;
            AtlasTacticalOption chosen = default;
            foreach (var (unit, goal, seconds, reason) in candidates)
            {
                bool covered = chosen.Eligible && reason == AtlasTacticalReason.MineThreat;
                var option = d.Offer(unit, AtlasTacticalTask.Defend, covered ? AtlasTacticalReason.Covered : reason,
                    goal, target, cell, math.any(c.Cell(unit.Pose.Position) != goal) ? c.Center(goal) : null,
                    eligible: !covered && reason == AtlasTacticalReason.MineThreat, travelSeconds: seconds);
                if (!option.Eligible) continue;
                guard = unit;
                chosen = option;
            }
            if (chosen.Eligible && d.Assign(guard, chosen)) d.Memory.MineGuards.Add(guard.Id, cell);
        }
    }
}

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
            if (c.Observation.Economy.ActiveExtractors > 0)
            {
                var mines = c.Allies.FindAll(u => u.Seat == c.Seat.SeatIndex && u.Definition.Economy.ExtractionRate > 0 &&
                    c.Observation.Influence.KnownDeposits.Contains(c.Cell(u.Pose.Position)));
                if (mines.Count > 0) ProtectMines(d, mines);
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

        static void ProtectMines(AtlasDispatch d, List<FriendlyUnit> mines)
        {
            var c = d.Context;
            var memory = d.Memory;
            var exposed = new HashSet<uint>();
            var threats = new List<(FriendlyUnit mine, UnitDefinitionBlob enemy, float deadline, int index, float2 aim)>();
            for (int i = 0; i < d.Contacts.Count; i++)
            {
                var target = d.Contacts[i];
                if ((target.Mask & IntelMask.Optical) == 0 || target.Health <= 0 ||
                    !c.Catalog.Value.TryGetById(target.UnitId, out var enemy) || enemy.Weapon.Damage <= 0) continue;

                // 一名敌人可能覆盖多处矿点，只以最早可能被摧毁的采矿机为防守目标。
                // 只用当前目视和公开武器参数，按敌军已经装填估计。
                float deadline = float.PositiveInfinity;
                float2 aim = default;
                FriendlyUnit victim = default;
                foreach (var mine in mines)
                {
                    if (!LandCombatSystem.IsCandidate(enemy, mine.Definition, 0, target.Mask) ||
                        !Threatens(mine.Pose.Position, target, enemy.Weapon.Range, out float approach)) continue;
                    var point = target.Position + target.Velocity * approach;
                    exposed.Add(mine.Id);
                    var weapon = enemy.Weapon;
                    float shots = math.ceil(mine.Health / weapon.Damage);
                    float seconds = approach + (shots - 1) * weapon.ReloadTicks / MatchState.TickRate;
                    if (weapon.Speed > 0) seconds += math.distance(mine.Pose.Position, point) / weapon.Speed;
                    if (seconds >= deadline) continue;
                    deadline = seconds;
                    victim = mine;
                    aim = point;
                }
                if (victim.Id == 0) continue;
                memory.GuardedTargets.Add(c.Cell(target.Position));
                threats.Add((victim, enemy, deadline, i, aim));
            }
            threats.Sort((a, b) => (a.deadline, a.index).CompareTo((b.deadline, b.index)));
            foreach (var (mine, enemy, deadline, index, aim) in threats)
                GuardMine(d, mine, d.Contacts[index], enemy, deadline, aim);

            foreach (var mine in mines)
            {
                var cell = c.Cell(mine.Pose.Position);
                bool seen = exposed.Contains(mine.Id);
                memory.MineHealth.TryGetValue(cell, out var prior);
                uint hurt = prior.id == mine.Id ? prior.hurt : 0;
                // 失去目视时不把交火末尾的受损算作另一名袭击者。
                // 此后新发生的伤害只能说明本席采矿机受损，不能推断射手位置或身份。
                if (seen) hurt = 0;
                else if (prior.id == mine.Id && !prior.seen && mine.Health < prior.hp) hurt = c.Tick;
                memory.MineHealth[cell] = (mine.Id, mine.Health, hurt, seen);
                if (seen) continue;
                if (hurt != 0 && c.Tick - hurt < MatchState.TickRate)
                {
                    // 射手未知时只调五秒内能回查现场的侦察车。
                    GuardMine(d, mine, default, default, 5, mine.Pose.Position);
                    continue;
                }
                foreach (var member in d.Members)
                    if (d.Available(member) && !memory.PreviousGuards.ContainsKey(member.Id))
                        d.Offer(member, AtlasTacticalTask.Defend, AtlasTacticalReason.NoThreat,
                            c.Cell(member.Pose.Position), mine: cell, eligible: false);
            }
        }

        // 在本轮目视速度不变的假设下，最多前推两秒。敌人离开视野后不再外推。
        static bool Threatens(float2 mine, AtlasTacticalObservation target, float range, out float seconds)
        {
            seconds = 0;
            float2 offset = target.Position - mine;
            float outside = math.lengthsq(offset) - range * range;
            if (outside <= 0) return true;
            float closing = -math.dot(offset, target.Velocity);
            if (closing <= 0) return false;
            float discriminant = closing * closing - math.lengthsq(target.Velocity) * outside;
            if (discriminant < 0) return false;
            seconds = outside / (closing + math.sqrt(discriminant));
            return seconds <= 2;
        }

        static void GuardMine(AtlasDispatch d, FriendlyUnit mine, AtlasTacticalObservation target,
            UnitDefinitionBlob enemy, float deadline, float2 destination)
        {
            var c = d.Context;
            var cell = c.Cell(mine.Pose.Position);
            var route = d.Memory.Interception ??= new AtlasInterception(c.Map.Value.Cells.Length);
            bool confirmed = (target.Mask & IntelMask.Optical) != 0;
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
                    : !route.Approach(c, unit, cell, destination, reach, deadline, out goal, out seconds)
                    ? AtlasTacticalReason.Unreachable
                    : seconds > deadline ? AtlasTacticalReason.TooLate : AtlasTacticalReason.MineThreat;
                candidates.Add((unit, goal, seconds, reason));
            }
            (bool, float, bool, bool, uint) Rank(FriendlyUnit unit, float seconds, AtlasTacticalReason reason)
            {
                bool retained = d.Memory.PreviousGuards.TryGetValue(unit.Id, out var previous) && math.all(previous == cell);
                return (reason != AtlasTacticalReason.MineThreat, seconds, !retained,
                    unit.Definition.Identity.Role == TacticalRole.ReconSensor, unit.Id);
            }
            candidates.Sort((a, b) => Rank(a.unit, a.seconds, a.reason).CompareTo(Rank(b.unit, b.seconds, b.reason)));

            // 先让最近的人拦截。若现场守军单独对射会先被击毁，再从能及时赶到的成员中补一名。
            // 这里只估算正面对射的轮次，实际瞄准、遮挡和命中由战斗系统判定。
            bool CanHold(FriendlyUnit unit)
            {
                var weapon = unit.Definition.Weapon;
                return !confirmed || math.ceil(target.Health / weapon.Damage) * weapon.ReloadTicks <=
                    math.ceil(unit.Health / enemy.Weapon.Damage) * enemy.Weapon.ReloadTicks;
            }
            var selected = new List<(FriendlyUnit unit, AtlasTacticalOption choice)>(2);
            bool needsHelp = false;
            foreach (var (unit, goal, seconds, reason) in candidates)
            {
                var why = reason;
                if (why == AtlasTacticalReason.MineThreat && selected.Count > 0)
                {
                    if (!needsHelp) why = AtlasTacticalReason.Covered;
                    else if (!CanHold(unit)) why = AtlasTacticalReason.InsufficientSupport;
                }
                // 赶往射程内时先绕开己方建筑和排队的单位，避免等到卡住一轮才绕行。
                var waypoint = why == AtlasTacticalReason.MineThreat && seconds > 0
                    ? DoctrinePlanning.Waypoint(c, unit, goal) : goal;
                var option = d.Offer(unit, AtlasTacticalTask.Defend, why,
                    waypoint, target, cell, math.any(c.Cell(unit.Pose.Position) != waypoint) ? c.Center(waypoint) : null,
                    eligible: why == AtlasTacticalReason.MineThreat, travelSeconds: seconds);
                if (!option.Eligible) continue;
                selected.Add((unit, option));
                needsHelp = seconds == 0 && !CanHold(unit);
            }
            foreach (var (unit, choice) in selected)
                if (d.Assign(unit, choice)) d.Memory.MineGuards.Add(unit.Id, cell);
        }
    }
}

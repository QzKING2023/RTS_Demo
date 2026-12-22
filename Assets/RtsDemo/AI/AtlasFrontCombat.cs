using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class AtlasFrontCombat
    {
        internal static void Run(DoctrineContext c)
        {
            AtlasFrontSearch.Observe(c);
            var bases = new List<int2>();
            foreach (var site in c.Allies)
            {
                var id = site.Definition.Identity;
                if (site.Seat == c.Seat.SeatIndex && !site.IsSite && (id.IsCommandCore || id.IsUniversalFactory))
                    bases.Add(c.Cell(site.Pose.Position));
            }
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.IsSite || unit.Definition.Combat.MoveSpeed <= 0 ||
                    unit.Definition.Economy.BuildPower > 0 || !SeatBudget.IsCombat(unit.Definition) ||
                    c.Manager.HasComponent<FactoryEgress>(unit.Entity)) continue;
                Advance(c, unit, bases);
            }
        }

        // 袭击者在基地四格内，且守军离基地不超过八格时才优先回防。
        static bool NearbyThreat(List<int2> bases, int2 origin, int2 target)
        {
            foreach (var home in bases)
                if (StrategicCommander.NearHome(target, home) && math.distancesq((float2)origin, home) <= 64)
                    return true;
            return false;
        }

        static void Advance(DoctrineContext c, FriendlyUnit unit, List<int2> bases)
        {
            bool Reachable(int2 cell) => c.Routes.CanReach(c, unit, cell);
            var origin = c.Cell(unit.Pose.Position);
            int best = int.MaxValue;
            float nearest = float.PositiveInfinity;
            int2 goal = default;
            float2? core = null;
            foreach (var target in c.Observation.Contacts)
            {
                bool visible = (target.Echo.Mask & IntelMask.Optical) != 0;
                if (visible && target.Health <= 0) continue;
                var cell = c.Cell(target.Echo.Position);
                int priority = !visible ? 3 : NearbyThreat(bases, origin, cell) ? 0 : target.Core ? 1 : 2;
                float distance = math.distancesq(unit.Pose.Position, target.Echo.Position);
                if (priority > best || priority == best && distance >= nearest) continue;
                if (visible && unit.Definition.Weapon.Mode != WeaponMode.None)
                {
                    if (!Approach(c, unit, target, distance, ref cell)) continue;
                }
                else if (!Reachable(cell)) continue;
                best = priority;
                nearest = distance;
                goal = cell;
                core = visible && target.Core ? target.Echo.Position : null;
            }

            // 匿名回波不能覆盖上一次目视确认的核心位置。
            if (best == 3 && AtlasFrontSearch.TryLastSeen(c, unit, Reachable, out var last))
                c.Commands.Move(unit, last, AiObjectiveKind.Scout);
            else if (best != int.MaxValue)
                c.Commands.MoveIfChanged(unit, goal, best == 0 ? AiObjectiveKind.Defend : AiObjectiveKind.Assault,
                    math.all(goal == origin) ? unit.Pose.Position : null, visibleCore: core);
            else if (AtlasFrontSearch.TryGoal(c, unit, Reachable, out goal))
                c.Commands.Move(unit, goal, AiObjectiveKind.Scout);
        }

        // 驱逐舰的舰炮和防空炮是副武器。只有目视目标才可按实际兵种筛选炮位。
        static bool Approach(DoctrineContext c, FriendlyUnit unit, Contact target, float distance, ref int2 cell)
        {
            var enemy = target.Optical.Definition(c);
            var source = unit.Definition;
            for (int mount = 1; source.Weapon.Mode != WeaponMode.None; mount++)
            {
                var weapon = source.Weapon;
                if (LandCombatSystem.IsCandidate(source, enemy, weapon.Range * weapon.Range, target.Echo.Mask))
                {
                    var observed = new UnitPose { Position = target.Echo.Position, Elevation = target.Elevation };
                    if (source.Identity.Domain != CombatDomain.Air && distance <= weapon.Range * weapon.Range &&
                        LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, source, unit.Pose, enemy, observed,
                            target.Echo.Mask))
                    {
                        cell = c.Cell(unit.Pose.Position);
                        return true;
                    }
                    if (c.Routes.CanReach(c, unit, cell)) return true;
                    // 舰炮可以打岸上目标，但舰艇必须停在海上射程内。
                    if (source.Identity.Domain != target.Domain)
                    {
                        var shore = c.Routes.Resolve(c, unit, cell);
                        if (c.Routes.CanReach(c, unit, shore) && LandCombatSystem.IsCandidate(source, enemy,
                            math.distancesq(c.Center(shore), target.Echo.Position), target.Echo.Mask))
                        {
                            cell = shore;
                            return true;
                        }
                    }
                }
                source.Weapon = c.Catalog.Value.GetAdditionalWeapon(unit.Definition, mount);
            }
            return false;
        }
    }
}

using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Map;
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
            bool tracing = c.Manager.HasBuffer<AtlasTacticalDecision>(c.Match);
            int firstOption = 0;
            if (tracing)
            {
                firstOption = c.Manager.GetBuffer<AtlasTacticalOption>(c.Match).Length;
                var observations = c.Manager.GetBuffer<AtlasTacticalObservation>(c.Match);
                foreach (var contact in c.Observation.Contacts)
                    observations.Add(AtlasTacticalObservation.From(c, contact));
            }
            var bases = new List<int2>();
            foreach (var site in c.Allies)
            {
                var id = site.Definition.Identity;
                if (site.Seat == c.Seat.SeatIndex && !site.IsSite && (id.IsCommandCore || id.IsUniversalFactory))
                    bases.Add(c.Cell(site.Pose.Position));
            }
            var reserved = AtlasElasticTeacher.CollectContainerReserved(c);
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.IsSite || unit.Definition.Combat.MoveSpeed <= 0 ||
                    unit.Definition.Economy.BuildPower > 0 || !SeatBudget.IsCombat(unit.Definition) ||
                    c.Manager.HasComponent<FactoryEgress>(unit.Entity) ||
                    reserved != null && reserved.Contains(unit.Id)) continue;
                Advance(c, unit, bases, tracing, firstOption);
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

        static bool CanEngageIndirectFromHere(DoctrineContext c, FriendlyUnit unit, Contact target, float distanceSq)
        {
            var point = target.Echo.Position;
            if ((target.Echo.Mask & IntelMask.Optical) != 0)
            {
                var enemy = target.Optical.Definition(c);
                var observed = new UnitPose { Position = point, Elevation = target.Elevation };
                return LandCombatSystem.IsCandidate(unit.Definition, enemy, distanceSq, target.Echo.Mask) &&
                    LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, unit.Definition, unit.Pose,
                        enemy, observed, target.Echo.Mask);
            }

            var weapon = unit.Definition.Weapon;
            if ((target.Echo.Mask & IntelMask.Radar) == 0 || target.Terrain < ElevationTier.Shallows ||
                distanceSq < weapon.MinRange * weapon.MinRange || distanceSq > weapon.Range * weapon.Range ||
                !MapQuery.TryGetSurfaceHeight(ref c.Map.Value, point, out float terrainY)) return false;
            var muzzle = unit.Pose.Center;
            muzzle.y = unit.Pose.BottomY(unit.Definition.Space) + weapon.MuzzleHeight;
            var impact = new float3(point.x, math.max(terrainY, c.Map.Value.WaterY), point.y);
            // 落点本身就在地表，只有提前撞地才算受阻。
            return Ballistics.Solve(impact - muzzle, weapon, out var velocity, out float time) &&
                !MapQuery.TryGetBallisticTerrainHit(ref c.Map.Value, muzzle, velocity, weapon.Gravity,
                    time - .0001f, out _);
        }

        static void Advance(DoctrineContext c, FriendlyUnit unit, List<int2> bases, bool tracing, int firstOption)
        {
            bool Reachable(int2 cell) => c.Routes.CanReach(c, unit, cell);
            var origin = c.Cell(unit.Pose.Position);
            var weapon = unit.Definition.Weapon;
            bool settleArtillery = weapon.SettleTicks > 0;
            var currentOrder = settleArtillery || tracing ? c.Manager.GetComponentData<LandOrder>(unit.Entity) : default;
            int stillTicks = settleArtillery && c.Manager.HasComponent<WeaponState>(unit.Entity)
                ? c.Manager.GetComponentData<WeaponState>(unit.Entity).StillTicks : 0;
            bool anchored = currentOrder.HasGoal && math.all(currentOrder.GoalCell == origin) &&
                currentOrder.HasDestination && math.distancesq(unit.Pose.Position, currentOrder.Destination) <= 1e-6f;
            bool holdingNow = stillTicks > 0 || anchored;
            bool bestHolds = false;
            int best = int.MaxValue;
            float nearest = float.PositiveInfinity;
            int2 goal = default;
            float2? core = null;
            var contacts = c.Observation.Contacts;
            int selected = -1;
            for (int i = 0; i < contacts.Count; i++)
            {
                var target = contacts[i];
                bool visible = (target.Echo.Mask & IntelMask.Optical) != 0;
                if (visible && target.Health <= 0) continue;
                var cell = c.Cell(target.Echo.Position);
                int priority = !visible ? 3 : NearbyThreat(bases, origin, cell) ? 0 : target.Core ? 1 : 2;
                float distance = math.distancesq(unit.Pose.Position, target.Echo.Position);
                bool engage = settleArtillery && CanEngageIndirectFromHere(c, unit, target, distance);
                bool movingTarget = engage && (!visible || !target.Structure) && math.lengthsq(target.Echo.Velocity) > .01f;
                float inner = weapon.Range * .88f;
                bool hold = engage && (holdingNow || !movingTarget || distance <= inner * inner || !Reachable(cell));
                // 能原地开火时，先保住炮位，再按回防、核心和距离排序。
                if (bestHolds && !hold) continue;
                if (hold == bestHolds && (priority > best || priority == best && distance >= nearest)) continue;
                if (hold) cell = origin;
                else if (!engage && visible && weapon.Mode != WeaponMode.None)
                {
                    if (!Approach(c, unit, target, distance, ref cell)) continue;
                }
                else if (!engage && !Reachable(cell)) continue;
                selected = i;
                bestHolds = hold;
                best = priority;
                nearest = distance;
                goal = cell;
                // 无武器侦察车可以接近目视目标，只有通过武器和作战域检查的单位才能集火。
                core = visible && target.Core && unit.Definition.Weapon.Mode != WeaponMode.None ? target.Echo.Position : null;
            }

            // 匿名回波不能覆盖上一次目视确认的核心位置。
            uint observedTick = 0;
            int2 goalHistory = default;
            bool revisit = !bestHolds && best >= 3 &&
                AtlasFrontSearch.TryLastSeen(c, unit, Reachable, out goalHistory, out observedTick);
            if (revisit) goal = goalHistory;
            else if (selected < 0 && !AtlasFrontSearch.TryGoal(c, unit, Reachable, out goal)) return;

            bool scout = revisit || selected < 0;
            var objective = scout ? AiObjectiveKind.Scout : best == 0 ? AiObjectiveKind.Defend : AiObjectiveKind.Assault;
            var stop = settleArtillery && anchored ? currentOrder.Destination : unit.Pose.Position;
            bool written = c.Commands.MoveIfChanged(unit, goal, objective,
                !scout && math.all(goal == origin) ? stop : null, visibleCore: core);
            if (!tracing) return;

            var reason = revisit ? AtlasTacticalReason.LastSeen : scout ? AtlasTacticalReason.Search :
                best == 0 ? AtlasTacticalReason.HomeThreat : best == 3 ?
                AtlasTacticalReason.AnonymousSignal : AtlasTacticalReason.OpticalContact;
            var task = scout ? AtlasTacticalTask.Scout : objective == AiObjectiveKind.Defend ?
                AtlasTacticalTask.Defend : AtlasTacticalTask.Advance;

            // 只记录实际选中的目标和寻路后生效的命令。旧址不附带敌方身份或当前状态。
            var observation = revisit ? new AtlasTacticalObservation
            {
                Seat = c.Seat.SeatIndex, Tick = c.Tick, ObservedTick = observedTick,
                Position = c.Center(goal), History = true
            } : scout ? default : AtlasTacticalObservation.From(c, contacts[selected]);
            Record(c, unit, goal, task, reason, observation, currentOrder, written, firstOption);
        }

        static void Record(DoctrineContext c, FriendlyUnit unit, int2 goal, AtlasTacticalTask task,
            AtlasTacticalReason reason, in AtlasTacticalObservation observation, in LandOrder previous, bool written, int firstOption)
        {
            var command = c.Manager.GetComponentData<LandOrder>(unit.Entity);
            var options = c.Manager.GetBuffer<AtlasTacticalOption>(c.Match);
            var choice = new AtlasTacticalOption
            {
                Seat = c.Seat.SeatIndex, Actor = unit.Id, Tick = c.Tick, Ordinal = options.Length - firstOption,
                Task = task, Reason = reason,
                Observation = observation, Goal = goal, Eligible = true, FocusVisibleCore = command.FocusVisibleCore,
                Destination = command.Destination, HasDestination = command.HasDestination
            };
            options.Add(choice);
            c.Manager.GetBuffer<AtlasTacticalDecision>(c.Match).Add(new AtlasTacticalDecision
            {
                Seat = choice.Seat, Tick = c.Tick, Actor = unit.Id, Position = unit.Pose.Position,
                Choice = choice, Previous = previous, Command = command, Written = written
            });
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

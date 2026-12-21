using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal readonly AtlasSiege Siege = new();
    }

    // 只比较同一轮攻势、同一处持续目视的核心。射手编号均属本席，
    // 开火只说明实际接战，不据此推断命中、拦截或伤害归属。
    internal sealed class AtlasSiege
    {
        const uint Silence = 2 * MatchState.TickRate;
        const uint Observation = 6 * MatchState.TickRate;
        // 本轮领到进攻命令的成员。尚在赶路的成员没有装填记录。
        readonly Dictionary<uint, uint?> formation = new();
        readonly Queue<(uint tick, float lost)> losses = new();
        int wave, volleys;
        float2 site;
        float health, frontDistance, strength;
        uint issued, sampled, firstFire, lastFire;
        internal float SupportSeconds { get; private set; }

        internal static bool LandFighter(DoctrineContext c, FriendlyUnit unit) =>
            unit.Seat == c.Seat.SeatIndex && unit.Definition.Identity.Domain == CombatDomain.Land &&
            unit.Definition.Identity.Role != TacticalRole.ReconSensor && SeatBudget.IsCombat(unit.Definition) &&
            (unit.Definition.Weapon.TargetDomains & CombatDomainMask.Land) != 0;

        // 生产先于本轮调度。两处只认上轮待命且此刻仍在本席核心附近的对地作战成员。
        internal static bool AtHomeOnStandby(DoctrineContext c, FriendlyUnit unit) =>
            LandFighter(c, unit) && c.Movement.TryGetValue(unit.Id, out var prior) &&
            prior.Task == AtlasTacticalTask.Hold &&
            math.distance(c.Center(c.Observation.Home), unit.Pose.Position) <= 6 * c.Map.Value.CellSize;

        // 与队伍求援一致，按目视敌军在五秒内能否威胁本席任一核心判断。
        internal static bool HomeThreat(DoctrineContext c)
        {
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || !unit.Definition.Identity.IsCommandCore) continue;
                foreach (var contact in c.Observation.Contacts)
                {
                    if ((contact.Echo.Mask & IntelMask.Optical) == 0 || contact.Health <= 0) continue;
                    var enemy = c.Catalog.Value.GetByIndex(contact.CatalogIndex);
                    if (enemy.Weapon.Damage > 0 && LandCombatSystem.IsCandidate(enemy, unit.Definition, 0, contact.Echo.Mask) &&
                        math.distance(contact.Echo.Position, unit.Pose.Position) <=
                            enemy.Weapon.Range + 5 * enemy.Combat.MoveSpeed) return true;
                }
            }
            return false;
        }

        // 两次决策之间哪怕只失去一刻目视，也不能用回波或新出现的核心接续旧记录。
        internal void CheckSight(List<IntelEcho> signals)
        {
            if (wave == 0) return;
            foreach (var signal in signals)
                if ((signal.Mask & IntelMask.Optical) != 0 && math.all(signal.Position == site) &&
                    math.lengthsq(signal.Velocity) <= .0001f) return;
            Clear();
        }

        internal bool TryStalledCore(DoctrineContext c, out AtlasTacticalObservation target)
        {
            if (Observe(c, out target) && volleys >= 3 && c.Tick - firstFire >= Observation) return true;
            target = default;
            return false;
        }

        internal bool Firing(DoctrineContext c) => Observe(c, out _) && lastFire != 0;

        // 过路友军和本席其他任务均不参加比较。只有真正领到集火命令的人才核对开火。
        internal void RecordOrders(AtlasDispatch d, AtlasTacticalObservation target)
        {
            var c = d.Context;
            if (d.Memory.Front.Active is not { } active || !target.StationaryCore(c))
            {
                Clear();
                return;
            }
            formation.Clear();
            strength = 0;
            float nearest = float.PositiveInfinity;
            bool aiming = false;
            foreach (var unit in d.Members)
            {
                if (!LandFighter(c, unit) ||
                    !c.Movement.TryGetValue(unit.Id, out var move) || move.Task != AtlasTacticalTask.Advance ||
                    move.Wave != active.Number || move.Reason != AtlasTacticalReason.ReinforceFront &&
                        (!active.Actors.Contains(unit.Id) || active.Removed.Contains(unit.Id))) continue;
                nearest = math.min(nearest, math.distance(unit.Pose.Position, target.Position));
                strength += unit.Health;
                var order = c.Manager.GetComponentData<LandOrder>(unit.Entity);
                uint? reload = null;
                if (order.FocusVisibleCore && math.all(order.CorePosition == target.Position))
                {
                    reload = c.Manager.GetComponentData<WeaponState>(unit.Entity).NextFireTick;
                    aiming = true;
                }
                formation.Add(unit.Id, reload);
            }
            if (!aiming)
            {
                Clear();
                return;
            }
            if (wave != active.Number || math.any(site != target.Position))
            {
                wave = active.Number;
                site = target.Position;
                health = target.Health;
                frontDistance = nearest;
                losses.Clear();
                SupportSeconds = 0;
                firstFire = lastFire = 0;
                volleys = 0;
            }
            issued = sampled = c.Tick;
        }

        // 生产先于战术调度。两处都要看最新局势，同一决策刻只结算一次开火。
        bool Observe(DoctrineContext c, out AtlasTacticalObservation target)
        {
            target = default;
            if (wave == 0) return false;
            var front = c.Observation.Influence.Tactics.Front;
            if (front.Active is not { } active || active.Number != wave || sampled != c.Tick && HomeThreat(c))
            {
                Clear();
                return false;
            }
            foreach (var contact in c.Observation.Contacts)
            {
                if (!contact.Core || math.any(contact.Echo.Position != site)) continue;
                target = AtlasTacticalObservation.From(c, contact);
                if (target.StationaryCore(c)) break;
            }
            if (!target.StationaryCore(c))
            {
                Clear();
                return false;
            }
            if (sampled == c.Tick) return true;
            sampled = c.Tick;
            var scout = c.Allies.Find(u => u.Seat == c.Seat.SeatIndex && u.Id == front.Scout);
            if (scout.Id == 0)
            {
                Clear();
                return false;
            }
            uint fired = 0;
            int remaining = 0;
            float present = 0, fighting = 0, distance = float.PositiveInfinity;
            bool canFire = false;
            foreach (var unit in c.Allies)
            {
                if (!LandFighter(c, unit) || !formation.TryGetValue(unit.Id, out var reloadAtIssue)) continue;
                present += unit.Health;
                if (active.Removed.Contains(unit.Id)) continue;
                fighting += unit.Health;
                distance = math.min(distance, math.distance(unit.Pose.Position, site));
                bool original = active.Actors.Contains(unit.Id);
                bool supported = original && active.CoreInRange;
                if (supported && !AtlasMainForce.CanEngageHere(c, scout, unit, target)) continue;
                if (original) remaining++;
                if (reloadAtIssue is not { } prior || !supported && !target.CanFocus(c, unit)) continue;
                canFire = true;
                uint next = c.Manager.GetComponentData<WeaponState>(unit.Entity).NextFireTick;
                uint reload = (uint)unit.Definition.Weapon.ReloadTicks;
                // 排除接令前已在装填的武器，也不把单纯延长冷却当成发射。
                if (next > prior && next >= reload && next - reload >= issued && next - reload < c.Tick)
                    fired = math.max(fired, next - reload);
            }
            if (remaining < 2 || !canFire)
            {
                Clear();
                return false;
            }
            if (lastFire != 0 && (fired == 0 ? c.Tick : fired) - lastFire >= Silence)
            {
                firstFire = lastFire = 0;
                volleys = 0;
            }
            if (fired != 0)
            {
                if (volleys++ == 0) firstFire = fired;
                lastFire = fired;
            }
            // 同一批人从上次领令到现在的净失血包括阵亡，不把撤回、增援当作伤亡或治疗。
            // 受阻至少持续一个观察期后才用于投资。没有近期伤损时不设到达期限。
            if (strength > present) losses.Enqueue((c.Tick, strength - present));
            while (losses.Count > 0 && c.Tick - losses.Peek().tick >= Observation) losses.Dequeue();
            float damage = 0;
            foreach (var loss in losses) damage += loss.lost;
            SupportSeconds = damage > 0 ? fighting * Observation / (MatchState.TickRate * damage) : 0;
            if (target.Health < health || distance + c.Map.Value.CellSize <= frontDistance)
            {
                // 同伴追上前锋不算突破。前沿实际向核心推进一格或核心失血才重新计时。
                frontDistance = math.min(frontDistance, distance);
                firstFire = 0;
                volleys = 0;
            }
            health = target.Health;
            return true;
        }

        void Clear()
        {
            wave = volleys = 0;
            site = default;
            health = frontDistance = strength = SupportSeconds = 0;
            issued = sampled = firstFire = lastFire = 0;
            formation.Clear();
            losses.Clear();
        }
    }
}

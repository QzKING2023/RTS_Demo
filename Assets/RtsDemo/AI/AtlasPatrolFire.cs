using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal sealed partial class AtlasTacticalMemory
    {
        internal readonly AtlasPatrolFire PatrolFire = new();
    }

    // 查探队只抓住已经出现的射击机会，不根据观战记录或旧坐标追击。
    internal sealed class AtlasPatrolFire
    {
        const int Maximum = 16;
        float2 position, blockedPosition;
        float lowestHealth;
        uint lastAssignment, progress, retry;

        internal void Assign(AtlasDispatch d, List<FriendlyUnit> reserves, int homeGuard)
        {
            var c = d.Context;
            AtlasTacticalObservation target = default;
            List<FriendlyUnit> shooters = null;
            foreach (var sight in d.Contacts)
            {
                if ((sight.Mask & IntelMask.Optical) == 0 || sight.Health <= 0 ||
                    math.lengthsq(sight.Velocity) > .0001f || d.Memory.GuardedTargets.Contains(c.Cell(sight.Position)) ||
                    c.Tick < retry && math.all(sight.Position == blockedPosition) ||
                    !c.Catalog.Value.TryGetById(sight.UnitId, out var core) || !core.Identity.IsCommandCore) continue;

                var pose = new UnitPose { Position = sight.Position, Elevation = sight.Elevation };
                var ready = reserves.FindAll(u => LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value,
                    u.Definition, u.Pose, core, pose, sight.Mask));
                if (ready.Count < 2 || shooters != null &&
                    Priority(ready.Count, sight).CompareTo(Priority(shooters.Count, target)) >= 0) continue;
                shooters = ready;
                target = sight;
            }
            if (shooters == null) return;

            // 连续六秒没有看到生命值降到更低时，交还查探任务，至少三秒后再评估这个位置。
            if (lastAssignment == 0 || c.Tick - lastAssignment > 15 || math.any(position != target.Position) ||
                target.Health < lowestHealth)
            {
                position = target.Position;
                lowestHealth = target.Health;
                progress = c.Tick;
            }
            if (c.Tick - progress >= 6 * MatchState.TickRate)
            {
                blockedPosition = position;
                retry = c.Tick + 3 * MatchState.TickRate;
                lastAssignment = 0;
                return;
            }
            lastAssignment = c.Tick;
            int limit = math.min(Maximum, reserves.Count - homeGuard);
            shooters.Sort((a, b) => Rank(a).CompareTo(Rank(b)));
            for (int i = 0; i < math.min(limit, shooters.Count); i++)
            {
                var unit = shooters[i];
                var here = unit.Pose.Position;
                var fire = d.Offer(unit, AtlasTacticalTask.Advance, AtlasTacticalReason.PatrolCore,
                    c.Cell(here), target, destination: here);
                d.Assign(unit, fire);
            }
            reserves.RemoveAll(unit => !d.Available(unit));

            (float, uint) Rank(FriendlyUnit u) => (math.distancesq(u.Pose.Position, target.Position), u.Id);
            static (int, float, float, float) Priority(int count, AtlasTacticalObservation point) =>
                (-count, point.Health, point.Position.y, point.Position.x);
        }
    }

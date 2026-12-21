using System.Collections.Generic;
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
        // 只记当前能接战的位置和正在冷却的位置，换一个目标不会重置原处的计时。
        sealed class Engagement
        {
            internal float2 Position;
            internal float LowestHealth;
            internal uint LastSeen, Progress, Retry;
        }

        readonly List<Engagement> engagements = new();

        internal void Assign(AtlasDispatch d, List<FriendlyUnit> reserves, int homeGuard)
        {
            var c = d.Context;
            engagements.RemoveAll(e => c.Tick >= e.Retry && c.Tick - e.LastSeen > 15);
            Engagement selected = null;
            AtlasTacticalObservation target = default;
            List<(FriendlyUnit Unit, AtlasTacticalOption Order)> shooters = null;
            foreach (var sight in d.Contacts)
            {
                if ((sight.Mask & IntelMask.Optical) == 0 || sight.Health <= 0 ||
                    math.lengthsq(sight.Velocity) > .0001f || d.Memory.GuardedTargets.Contains(c.Cell(sight.Position)) ||
                    d.Memory.PursuitProgress?.Paused(c.Cell(sight.Position), c.Tick) == true ||
                    !c.Catalog.Value.TryGetById(sight.UnitId, out var core) || !core.Identity.IsCommandCore) continue;

                var engagement = engagements.Find(e => math.all(e.Position == sight.Position));
                if (engagement != null && c.Tick < engagement.Retry) continue;
                var pose = new UnitPose { Position = sight.Position, Elevation = sight.Elevation };
                var ready = new List<(FriendlyUnit Unit, AtlasTacticalOption Order)>();
                foreach (var unit in reserves)
                {
                    if (!LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value,
                        unit.Definition, unit.Pose, core, pose, sight.Mask)) continue;
                    var here = unit.Pose.Position;
                    ready.Add((unit, d.Offer(unit, AtlasTacticalTask.Advance, AtlasTacticalReason.PatrolCore,
                        c.Cell(here), sight, destination: here, focusVisibleCore: true)));
                }
                if (ready.Count < 2) continue;
                if (engagement != null)
                {
                    engagement.LastSeen = c.Tick;
                    if (sight.Health < engagement.LowestHealth)
                    {
                        engagement.LowestHealth = sight.Health;
                        engagement.Progress = c.Tick;
                    }
                    // 连续六秒没看到生命值降低时解除集火，至少三秒后再评估。
                    if (c.Tick - engagement.Progress >= 6 * MatchState.TickRate)
                    {
                        engagement.Retry = c.Tick + 3 * MatchState.TickRate;
                        continue;
                    }
                }
                if (shooters != null &&
                    Priority(ready.Count, sight).CompareTo(Priority(shooters.Count, target)) >= 0) continue;
                shooters = ready;
                target = sight;
                selected = engagement;
            }
            if (shooters == null) return;
            if (selected == null) engagements.Add(new Engagement
            {
                Position = target.Position, LowestHealth = target.Health, LastSeen = c.Tick, Progress = c.Tick
            });
            int limit = math.min(Maximum, reserves.Count - homeGuard);
            shooters.Sort((a, b) => Rank(a.Unit).CompareTo(Rank(b.Unit)));
            for (int i = 0; i < math.min(limit, shooters.Count); i++)
                d.Assign(shooters[i].Unit, shooters[i].Order);
            reserves.RemoveAll(unit => !d.Available(unit));

            (float, uint) Rank(FriendlyUnit u) => (math.distancesq(u.Pose.Position, target.Position), u.Id);
            static (int, float, float, float) Priority(int count, AtlasTacticalObservation point) =>
                (-count, point.Health, point.Position.y, point.Position.x);
        }
    }
}

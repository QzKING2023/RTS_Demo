using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public static class AtlasCoordinateLaunch
    {
        // 返回值只表示命令已入队。结算时的供电、移动和武器占用由仿真裁定。
        public static bool TryRequest(DoctrineContext c, FriendlyUnit actor, float2 target)
        {
            var identity = actor.Definition.Identity;
            if (actor.Seat != c.Seat.SeatIndex || identity.Faction != Faction.Atlas ||
                actor.IsSite || actor.Health <= 0 ||
                !AtlasStrategicRules.TryGetLaunchProfile(identity.UnitId, out _, out float range,
                    out _, out _, out _, out _) ||
                !math.all(math.isfinite(target)) || math.distancesq(actor.Pose.Position, target) > range * range ||
                !MapQuery.TryGetSurfaceHeight(ref c.Map.Value, target, out _)) return false;

            if (AtlasStrategicRules.IsNuclearSubmarine(identity.UnitId))
            {
                if (!AtlasIntelBoundary.TryInspectSubmarineStrategic(c.Manager, actor.Entity, c.Seat.TeamIndex,
                        out var sub) || !sub.RefitUnlocked || sub.LoadedMissiles == 0) return false;
            }
            else if (!AtlasIntelBoundary.TryInspectMissileSilo(c.Manager, actor.Entity, c.Seat.TeamIndex,
                         out var silo) || silo.LoadedMissiles == 0 ||
                     !c.Manager.GetComponentData<AtlasBuilding>(actor.Entity).IsDeployed ||
                     c.Manager.GetComponentData<EnergyConsumer>(actor.Entity).Paused) return false;

            return c.Commands.RequestStrategic(actor, AtlasStrategicCommandKind.LaunchMissile, target);
        }
    }
}

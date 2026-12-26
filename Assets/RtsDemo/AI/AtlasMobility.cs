using System.Collections.Generic;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public sealed partial class StrategicInfluenceMap
    {
        internal readonly Dictionary<uint, (uint order, uint since)> BlockedLines = new();
    }

    internal static class AtlasMobility
    {
        static readonly int2[] Directions =
        {
            new(1, 0), new(0, 1), new(-1, 0), new(0, -1),
            new(1, 1), new(-1, 1), new(-1, -1), new(1, -1)
        };

        internal static HashSet<uint> Run(DoctrineContext c)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.Mobility);
#if UNITY_EDITOR
            using var profileScope = HeadlessDiagnostics.Measure(ManagedStage.AtlasMobility);
#endif
            var busy = new HashSet<uint>();
            var blocked = c.Observation.Influence.BlockedLines;
            var commands = c.Manager.GetBuffer<AtlasRelocationCommand>(c.Match, true);
            foreach (var command in commands)
                if (command.SeatIndex == c.Seat.SeatIndex) busy.Add(command.BuildingId);

            if (c.BaseDecision != null)
            {
                blocked.Clear();
                c.BaseDecision.Run(c, busy);
                return busy;
            }

            foreach (var line in c.Allies)
            {
                var id = line.Definition.Identity;
                if (line.Seat != c.Seat.SeatIndex || line.IsSite || busy.Contains(line.Id) ||
                    !id.IsUniversalFactory && !id.IsCommandCore) continue;
                var building = c.Manager.GetComponentData<AtlasBuilding>(line.Entity);
                if (!building.IsDeployed)
                {
                    busy.Add(line.Id);
                    blocked.Remove(line.Id);
                    if (!building.IsAirborne || building.LandingRequested && !building.LandingBlocked) continue;
                }

                // 只处理本席已付清的原单。飞行和落地结算均由模拟层负责。
                if (!DoctrinePlanning.Active(c, line, out var order) || order.Kind != WorkKind.Production ||
                    order.Status != WorkStatus.Active || order.Progress < 1 || !order.ExitBlocked)
                {
                    blocked.Remove(line.Id);
                    continue;
                }
                busy.Add(line.Id);
                if (building.IsDeployed)
                {
                    if (!blocked.TryGetValue(line.Id, out var previous) || previous.order != order.Id)
                    {
                        blocked[line.Id] = (order.Id, c.Tick);
                        continue;
                    }
                    if (c.Tick - previous.since < 6 * MatchState.TickRate) continue;
                }

                // 起飞前先找可用位置。离地后重新预检，抵达或途中遇阻再换方向。
                if (!TryLanding(c, line, building, order, out var target)) continue;
                c.Commands.Relocate(line, building.IsDeployed ? AtlasFlightAction.TakeOff : AtlasFlightAction.Land, target);
            }
            return busy;
        }

        static bool TryLanding(DoctrineContext c, FriendlyUnit line, AtlasBuilding building,
            WorkOrder order, out float2 target)
        {
            target = default;
            if (!c.Catalog.Value.TryGetById(order.UnitId, out var product)) return false;
            var ground = c.Catalog.Value.GetByIndex(line.Definition.Identity.CatalogIndex);
            var origin = c.Cell(line.Pose.Position);
            // 用整段航线的格子方向判断，抵达后仍能避开原方向，也不会因格心偏移误排除侧向航线。
            var route = c.Cell(building.Destination) - c.Cell(building.FlightOrigin);
            for (int radius = 3; radius <= 8; radius++)
            foreach (var direction in Directions)
            {
                var site = c.Center(origin + radius * direction);
                if (building.LandingBlocked && math.dot((float2)direction, (float2)route) > 0) continue;
                if (!c.Free(ground, site, order.Id, line.Id) ||
                    !AtlasFactoryPolicy.CanLaunchAt(c, ground.Identity.UnitId, site, product, line.Id)) continue;
                target = site;
                return true;
            }
            return false;
        }
    }
}

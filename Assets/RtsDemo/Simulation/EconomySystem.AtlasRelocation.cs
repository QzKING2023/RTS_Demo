using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public partial struct EconomySystem
    {
        private static int FlightDuration(in UnitIdentity id) =>
            (id.IsCommandCore ? 10 : 6) * MatchState.TickRate;

        private static float HorizontalFlightTicks(in Participant unit) =>
            math.distance(unit.Building.FlightOrigin, unit.Building.Destination) *
            MatchState.TickRate / unit.Definition.Combat.MoveSpeed;

        private static void PublishAtlasFlight(ref AtlasFrame frame, in Participant unit)
        {
            frame.Buildings[unit.Entity] = unit.Building;
            frame.Identities[unit.Entity] = unit.Definition.Identity;
            frame.Poses[unit.Entity] = unit.Pose;
        }

        private void ProcessAtlasFlights(ref AtlasFrame frame, DynamicBuffer<AtlasRelocationCommand> commands,
            ref MapBlueprintBlob map)
        {
            foreach (var command in commands)
            {
                if (!byId.TryGetValue(command.BuildingId, out int index)) continue;
                ref var unit = ref participants.ElementAt(index);
                var id = unit.Definition.Identity;
                if (!BelongsTo(unit, command.SeatIndex) || id.Faction != Faction.Atlas ||
                    !id.IsStructure || !id.IsCommandCore && !id.IsUniversalFactory ||
                    unit.Building.IsSite || !frame.Buildings.HasComponent(unit.Entity)) continue;
                int slot = FactorySeat(ref frame, command.SeatIndex);
                if (slot < 0 || frame.Seats[slot].LiveCores == 0) continue;
                if (unit.Building.IsDeployed && command.Action == AtlasFlightAction.TakeOff)
                    BeginAtlasTakeoff(ref frame, ref map, ref unit, slot);
                else if (unit.Building.IsAirborne)
                {
                    // 越界目标只按公开的地图边界截断，仍须飞到边缘才会触发通行或降落检查。
                    float2 target = math.clamp(command.Target, 0, (float2)map.Size * map.CellSize);
                    if (command.Action == AtlasFlightAction.Hold)
                        unit.Building.Destination = unit.Pose.Position;
                    else if (command.Action == AtlasFlightAction.Move && math.all(math.isfinite(command.Target)))
                        unit.Building.Destination = target;
                    else if (command.Action == AtlasFlightAction.Land && math.all(math.isfinite(command.Target)))
                        unit.Building.Destination = BuildingGrid.At(id.UnitId, target, map.CellSize)
                            .Center(map.CellSize);
                    else continue;
                    unit.Building.FlightOrigin = unit.Pose.Position;
                    unit.Building.FlightTicksRemaining = (int)math.ceil(HorizontalFlightTicks(unit));
                    unit.Building.LandingBlocked = false;
                    unit.Building.LandingRequested = command.Action == AtlasFlightAction.Land;
                }
            }
            commands.Clear();

            // 指令生效的当步即计入起飞准备。按稳定的实体编号移动，后续建筑避让先前的落位。
            for (int i = 0; i < participants.Length; i++)
            {
                ref var unit = ref participants.ElementAt(i);
                if (!unit.Alive || unit.Building.IsDeployed) continue;
                if (unit.Building.IsAirborne)
                {
                    bool advanced = MoveAtlasBuilding(ref map, ref unit);
                    if (unit.Building.LandingRequested) unit.Building.LandingBlocked = !advanced;
                    unit.LandingClaim = unit.Building.LandingRequested && math.all(unit.Pose.Position == unit.Building.Destination);
                    frame.HasArrivals |= unit.LandingClaim;
                }
                else if (--unit.Building.FlightTicksRemaining == 0)
                {
                    if (unit.Building.FlightPhase == AtlasFlightPhase.Landing) frame.HasDeployments = true;
                    else
                    {
                        unit.Building.FlightPhase = AtlasFlightPhase.Airborne;
                        AtlasBuilding.SetAirborne(ref unit.Definition);
                        unit.Pose.Elevation = FlightPlacement.LowCenterY(ref map, unit.Definition.Flight, unit.Pose.Position);
                    }
                }
                PublishAtlasFlight(ref frame, unit);
            }
        }

        private void BeginAtlasTakeoff(ref AtlasFrame frame, ref MapBlueprintBlob map, ref Participant unit, int slot)
        {
            if (frame.Factories.TryGetComponent(unit.Entity, out var factory) && factory.Retooling) return;
            bool producing = false;
            foreach (var order in frame.Orders)
            {
                if (order.SeatIndex != unit.Owner.SeatIndex || order.ProducerId != unit.Id ||
                    order.Status > WorkStatus.Paused) continue;
                if (order.IsBuildingChange && order.HasInvestment) return;
                if (order.Kind == WorkKind.Production && order.Status == WorkStatus.Active && order.Progress < 1 &&
                    (order.HasInvestment || order.Id == unit.Assignment.OrderId)) producing = true;
            }

            var air = unit.Definition;
            AtlasBuilding.SetAirborne(ref air);
            var site = UnitPlacement.At(ref map, air, unit.Pose.Position);
            if (!site.Allowed) return;
            var raised = new UnitOccupancy(air, site);
            var ground = unit.Definition;
            ground.ReservesLowAir = true;
            var column = new UnitOccupancy(ground, unit.Pose);
            foreach (var other in participants)
            {
                // 未驶出厂区的地面产品独立行动，不阻止原厂从它上方离地。
                if (!other.Alive || other.Definition.Identity.Domain != CombatDomain.Air) continue;
                var obstacle = new UnitOccupancy(other.Definition, other.Pose);
                if (column.Conflicts(obstacle, map.CellSize) || raised.Conflicts(obstacle, map.CellSize)) return;
            }

            var economy = frame.Economies[slot];
            unit.Building.FlightStalls = producing ? new bool2(economy.MassStalled, economy.EnergyStalled) : default;
            unit.Definition = ground;
            unit.Building.FlightOrigin = unit.Building.Destination = unit.Pose.Position;
            unit.Building.FlightPhase = AtlasFlightPhase.TakingOff;
            unit.Building.FlightTicksRemaining = FlightDuration(ground.Identity);
        }

        private bool MoveAtlasBuilding(ref MapBlueprintBlob map, ref Participant unit)
        {
            float2 start = unit.Pose.Position;
            int remaining = unit.Building.FlightTicksRemaining;
            if (remaining == 0) return true;
            // 从本段航线的起点计算累计位移，避免反复加小数让本可整步抵达的航程多耗一步。
            // 最后一段不足一步也占一个仿真步，遇阻悬停不扣减剩余步数。
            float ticks = HorizontalFlightTicks(unit);
            int elapsed = (int)math.ceil(ticks) - remaining + 1;
            float2 end = remaining == 1 ? unit.Building.Destination
                : math.lerp(unit.Building.FlightOrigin, unit.Building.Destination, elapsed / ticks);
            var site = UnitPlacement.Sweep(ref map, unit.Definition, start, end);
            if (!site.Allowed) return false;
            var mover = new UnitOccupancy(unit.Definition, unit.Pose);
            foreach (var other in participants)
            {
                if (!other.Alive || other.Entity == unit.Entity) continue;
                var obstacle = new UnitOccupancy(other.Definition, other.Pose);
                if (mover.Sweep(ref map, end, obstacle, out _)) return false;
            }
            unit.Pose.Position = end;
            unit.Pose.Elevation = site.Center.y;
            float2 offset = unit.Building.Destination - unit.Building.FlightOrigin;
            unit.Pose.HeadingRadians = math.atan2(offset.x, offset.y);
            unit.Building.FlightTicksRemaining--;
            unit.FlewThisStep = true;
            return true;
        }

        // 抵达前不查目的地。抵达后用原目录恢复完整的建筑尺寸，按中心格确定部署域。
        private void PrepareAtlasLandings(ref UnitCatalogBlob catalog, ref MapBlueprintBlob map)
        {
            for (int i = 0; i < participants.Length; i++)
            {
                ref var unit = ref participants.ElementAt(i);
                if (!unit.LandingClaim) continue;
                var identity = unit.Definition.Identity;
                var ground = catalog.GetByIndex(identity.CatalogIndex);
                var building = unit.Building;
                building.FlightPhase = AtlasFlightPhase.Landing;
                building.Apply(ref ground, identity);
                var area = BuildingGrid.At(identity.UnitId, unit.Pose.Position, map.CellSize);
                var site = BuildingGrid.Terrain(ref map, ground, unit.Pose.Position);
                BuildingGrid.SetDomain(ref ground, site.Space.Band);
                var column = new UnitOccupancy(ground, site);
                unit.LandingClaim = site.Allowed && BuildingGrid.FitsDeposit(ref map, identity.UnitId, area);
                requests.Add(new Request
                {
                    Landing = true, Producer = i, OrderIndex = -1, Valid = unit.LandingClaim,
                    Position = column.Pose.Position, Pose = column.Pose, Definition = ground
                });
            }

            // 不合格的建筑会留在空中，可能挡住邻近的降落通道。逐轮剔除，直到剩余申请都有净空。
            bool removed;
            do
            {
                removed = false;
                for (int i = 0; i < requests.Length; i++)
                {
                    ref var request = ref requests.ElementAt(i);
                    if (!request.Valid) continue;
                    ref var unit = ref participants.ElementAt(request.Producer);
                    var area = BuildingGrid.At(request.Definition.Identity.UnitId, request.Position, map.CellSize);
                    var column = new UnitOccupancy(request.Definition, request.Pose);
                    if (AtlasClaimClear(column, area, map.CellSize, unit.Entity)) continue;
                    unit.LandingClaim = request.Valid = false;
                    removed = true;
                }
            } while (removed);
        }

        private void ResolveAtlasLandings(ref AtlasFrame frame, int count)
        {
            for (int i = 0; i < count; i++)
            {
                ref readonly var request = ref requests.ElementAt(i);
                ref var unit = ref participants.ElementAt(request.Producer);
                unit.Building.LandingRequested = false;
                unit.Building.LandingBlocked = !request.Valid;
                if (request.Valid)
                {
                    unit.Definition = request.Definition;
                    unit.Pose = request.Pose;
                    unit.Building.FlightPhase = AtlasFlightPhase.Landing;
                    // 有水平位移的抵达步只锁定新址。已在原位悬停时，本步才可计入部署时间。
                    unit.Building.FlightTicksRemaining = FlightDuration(unit.Definition.Identity) -
                        (unit.FlewThisStep ? 0 : 1);
                }
                PublishAtlasFlight(ref frame, unit);
            }
        }

        private void CompleteAtlasDeployments(ref AtlasFrame frame, ref UnitCatalogBlob catalog,
            ref MapBlueprintBlob map)
        {
            for (int i = 0; i < participants.Length; i++)
            {
                ref var unit = ref participants.ElementAt(i);
                if (!unit.Alive || unit.Building.FlightPhase != AtlasFlightPhase.Landing ||
                    unit.Building.FlightTicksRemaining != 0) continue;
                byte seat = unit.Owner.SeatIndex;
                for (int entry = firstOrder[seat]; entry >= 0; entry = seatOrders[entry].y)
                {
                    ref var order = ref frame.Orders.ElementAt(seatOrders[entry].x);
                    if (order.ProducerId != unit.Id || order.Kind != WorkKind.Production || order.Progress >= 1)
                        continue;
                    // 只复查已开工而未付清的订单，主动暂停也不能绕开。无须再次扣款或退款。
                    if (order.HasInvestment && (!catalog.TryGetById(order.UnitId, out var product) ||
                        !AtlasFactoryExit.CanStart(ref map, unit.Definition.Identity.UnitId, unit.Pose.Position, product)))
                    {
                        order.Status = WorkStatus.Canceled;
                        continue;
                    }
                    if (order.Status == WorkStatus.Active && (order.HasInvestment || unit.Assignment.OrderId == order.Id) &&
                        math.any(unit.Building.FlightStalls))
                    {
                        ref var economy = ref frame.Economies.ElementAt(FactorySeat(ref frame, seat));
                        economy.MassStalled |= unit.Building.FlightStalls.x;
                        economy.EnergyStalled |= unit.Building.FlightStalls.y;
                    }
                }
                unit.Building.FlightStalls = default;
                unit.Building.FlightOrigin = unit.Building.Destination = default;
                unit.Building.FlightPhase = AtlasFlightPhase.Deployed;
                unit.Definition.ReservesLowAir = false;
                PublishAtlasFlight(ref frame, unit);
            }
        }
    }
}

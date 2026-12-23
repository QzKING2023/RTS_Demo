using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public partial struct EconomySystem
    {
        private bool PrepareAtlasLine(ref AtlasFrame frame, ref WorkOrder order, ref Request request,
            ref UnitCatalogBlob catalog, ref MapBlueprintBlob map)
        {
            if (!byId.TryGetValue(order.ProducerId, out int index) ||
                !BelongsTo(participants[index], order.SeatIndex) || participants[index].Building.IsSite)
            {
                order.Status = WorkStatus.Canceled;
                return false;
            }

            var producer = participants[index];
            var identity = producer.Definition.Identity;
            bool mobile = AtlasColossusFactory.IsMobileFactory(identity, producer.Building.IsSite);
            if (mobile)
            {
                if (!FactoryOrder(order, producer) || !catalog.TryGetById(order.UnitId, out request.Definition))
                {
                    order.Status = WorkStatus.Canceled;
                    return false;
                }
                if (AtlasColossusFactory.IsWading(ref map, producer.Definition, producer.Pose)) return false;
            }
            else if (!frame.Buildings.HasComponent(producer.Entity))
            {
                order.Status = WorkStatus.Canceled;
                return false;
            }
            if (!mobile && !producer.Building.IsDeployed &&
                !(producer.Building.FlightPhase == AtlasFlightPhase.Landing &&
                  producer.Building.FlightTicksRemaining == 0 && order.Kind == WorkKind.Production && order.Progress >= 1))
                return false;
            if (identity.IsUniversalFactory &&
                frame.Factories.TryGetComponent(producer.Entity, out var factory) && factory.Retooling)
                return false;
            bool ownsLine = OwnsAtlasLine(frame.Orders, order, producer);
            if ((mobile || identity.IsUniversalFactory) && ownsLine && !producer.RetoolFinished &&
                !order.HasInvestment && order.Status == WorkStatus.Active && FactoryOrder(order, producer) &&
                producer.Assignment.OrderId != order.Id)
            {
                // 先执行明确指定的任务。原任务已结束时，按工单顺序选择首个可开工计划。
                int assigned = FindOrder(frame.Orders, producer.Assignment.OrderId);
                if (assigned < 0 || frame.Orders[assigned].Status > WorkStatus.Paused ||
                    !FactoryOrder(frame.Orders[assigned], producer))
                {
                    producer.Assignment = new WorkAssignment { OrderId = order.Id };
                    participants[index] = producer;
                    frame.Assignments[producer.Entity] = producer.Assignment;
                }
            }
            bool production = order.Kind == WorkKind.Production;
            bool allowed = mobile || (production
                ? catalog.TryGetById(order.UnitId, out request.Definition) &&
                  CanProduceAtlasUnit(ref frame, producer, order, request.Definition, ref map)
                : QuoteAtlasUpgrade(ref frame, producer, order, ref request.Definition));
            if (identity.Faction != Faction.Atlas || (!mobile && !identity.IsStructure) || !allowed)
            {
                order.Status = WorkStatus.Canceled;
                return false;
            }

            // 改装最后一步只折算投入。若已足额，仍可在这一步直接交付。
            if (producer.RetoolFinished && order.Progress < 1) return false;
            if (!ownsLine) return false;
            if (!production && order.InvestedMass > 0)
            {
                // 主动暂停、缺资源或被临时改派都不能恢复升级前的经营收入。
                producer.Upgrading = true;
                producer.Building.UpgradeMass = order.InvestedMass;
                participants[index] = producer;
                frame.Buildings[producer.Entity] = producer.Building;
            }

            if (producer.Assignment.OrderId != order.Id || producer.Assignment.WreckId != 0) return false;
            if (mobile)
            {
                order.ExitBlocked = !AtlasColossusFactory.CanStart(ref map, producer.Definition, producer.Pose,
                    request.Definition);
                if (order.ExitBlocked) return false;
            }
            request.Producer = index;
            request.Target = producer.Entity;
            request.Position = producer.Pose.Position;
            request.Power = AtlasLinePower(producer, order.Id);
            return request.Power > 0 || order.Progress >= 1;
        }

        private bool OwnsAtlasLine(DynamicBuffer<WorkOrder> orders, in WorkOrder order, in Participant producer)
        {
            // 待办单的排序不改变已经付过钱的在制任务。满付等待交付时同样占线。
            for (int entry = firstOrder[order.SeatIndex]; entry >= 0; entry = seatOrders[entry].y)
            {
                var held = orders[seatOrders[entry].x];
                if (held.ProducerId != order.ProducerId || held.Status > WorkStatus.Paused ||
                    !held.IsAtlasLineWork)
                    continue;
                if (producer.Definition.Identity.UnitId == AtlasColossusFactory.UnitId && !FactoryOrder(held, producer))
                    continue;
                if (held.HasInvestment)
                    return held.Id == order.Id;
            }
            return true;
        }

        private static bool QuoteAtlasUpgrade(ref AtlasFrame frame, in Participant producer, in WorkOrder order,
            ref UnitDefinitionBlob quote)
        {
            quote = producer.Definition;
            var line = quote.Identity;
            if (line.UnitId != order.UnitId) return false;
            ref var price = ref quote.Combat;
            if (order.Kind == WorkKind.CoreSpecialization)
            {
                if (line.UnitId != 175 || !line.IsCommandCore || producer.Building.CoreForm != AtlasCoreForm.Ordinary ||
                    order.UpgradeTier != 0 && order.UpgradeTier != line.Tier) return false;
                float3 cost = AtlasBuilding.SpecializationCost(order.Specialization, line.Tier);
                price.MassCost = cost.x;
                price.EnergyCost = cost.y;
                price.BuildTime = cost.z;
                return cost.z > 0;
            }
            if (line.Tier + 1 != order.UpgradeTier) return false;
            if (line.IsUniversalFactory)
            {
                if (order.Kind != WorkKind.FactoryUpgrade ||
                    !frame.Factories.TryGetComponent(producer.Entity, out var factory) ||
                    factory.BaseTier != line.Tier) return false;
            }
            else if (order.Kind != WorkKind.BuildingUpgrade) return false;

            return AtlasBuilding.QuoteUpgrade(line.UnitId, order.UpgradeTier,
                out price.MassCost, out price.EnergyCost, out price.BuildTime, producer.Building.CoreForm);
        }

        private static bool CanProduceAtlasUnit(ref AtlasFrame frame, in Participant producer, in WorkOrder order,
            in UnitDefinitionBlob product, ref MapBlueprintBlob map)
        {
            var line = producer.Definition.Identity;
            var unit = product.Identity;
            if (unit.Faction != Faction.Atlas || unit.IsStructure || unit.IsCommandCore ||
                unit.Tier > TechTier.T3 || unit.Tier > line.Tier)
                return false;

            bool engineer = AtlasBuilding.IsEngineer(unit.UnitId);
            if (line.UnitId == 175)
            {
                if (!line.IsCommandCore || producer.Building.CoreForm != AtlasCoreForm.Ordinary || !engineer)
                    return false;
            }
            else
            {
                if (!line.IsUniversalFactory || !frame.Factories.TryGetComponent(producer.Entity, out var factory) ||
                    factory.BaseTier != line.Tier) return false;
                if (factory.ActiveModule == FactoryModuleKind.None || factory.ActiveModule > FactoryModuleKind.Naval ||
                    !engineer && !UniversalFactoryMath.ModuleMatchesDomain(factory.ActiveModule, unit.Domain)) return false;
            }

            // 待产计划轮到首次扣费才查地形。已付清的货物即使迁到异地也要保留。
            return order.HasInvestment || producer.Assignment.OrderId != order.Id ||
                AtlasFactoryExit.CanStart(ref map, line.UnitId, producer.Pose.Position, product);
        }

        private float AtlasLinePower(in Participant producer, uint orderId)
        {
            float rate = producer.Definition.Identity.UnitId == AtlasColossusFactory.UnitId
                ? AtlasColossusFactory.BaseBuildPower : producer.Definition.Economy.BuildPower;
            float assist = 0;
            for (int i = firstMember[producer.Owner.SeatIndex]; i >= 0 && assist < rate; i = nextMember[i])
            {
                var worker = participants[i];
                if (worker.Assignment.OrderId != orderId || worker.Assignment.WreckId != 0 ||
                    !AtlasBuilding.IsEngineer(worker.Definition.Identity.UnitId)) continue;
                var profile = worker.Definition.Economy;
                // 协助距离量到生产设施的中心，与单位交付位置无关。
                if (math.distancesq(worker.Pose.Position, producer.Pose.Position) <= profile.WorkRange * profile.WorkRange)
                    assist += profile.BuildPower;
            }
            return rate + math.min(rate, assist);
        }

        private void FinishAtlasLine(ref AtlasFrame frame, int slot, ref MatchState match, ref MapBlueprintBlob map,
            ref WorkOrder order, in Request request, float delta)
        {
            if (order.Kind != WorkKind.Production)
            {
                FinishAtlasUpgrade(ref frame, ref order, request);
                return;
            }

            var producer = participants[request.Producer];
            bool mobile = producer.Definition.Identity.UnitId == AtlasColossusFactory.UnitId;
            if (order.Progress < 1)
            {
                if (mobile && delta > 0 && frame.ColossusBays.TryGetComponent(producer.Entity, out var bay))
                {
                    bay.Assembling = true;
                    frame.ColossusBays[producer.Entity] = bay;
                }
                return;
            }
            if (delta > 0) order.PaidTick = frame.Tick;
            var product = request.Definition;
            using var obstacles = new NativeList<AtlasFactoryExit.Obstacle>(participants.Length, Allocator.Temp);
            int source = -1;
            for (int i = 0; i < participants.Length; i++)
            {
                ref var body = ref participants.ElementAt(i);
                if (!body.Alive) continue;
                if (i == request.Producer) source = obstacles.Length;
                obstacles.Add(new AtlasFactoryExit.Obstacle(body.Id,
                    body.Building.IsSite ? byte.MaxValue : body.Owner.SeatIndex, body.Definition, body.Pose, map.CellSize));
            }
            float2 rally = math.all(order.Position == 0) ? producer.Pose.Position : order.Position;
            UnitPose pose;
            float2 waypoint;
            bool launched = mobile
                ? AtlasColossusFactory.TryLaunch(ref map, producer.Definition, producer.Pose, producer.Id,
                    rally, product, obstacles, out pose, out waypoint)
                : AtlasFactoryExit.TryLaunch(ref map,
                    BuildingGrid.At(producer.Definition.Identity.UnitId, producer.Pose.Position, map.CellSize),
                    rally, product, obstacles, AtlasFactoryExit.Connect(obstacles, source), out pose, out waypoint);
            if (!launched)
            {
                order.ExitBlocked = true;
                return;
            }

            var owner = new UnitSeatTeam { SeatIndex = order.SeatIndex, TeamIndex = frame.Seats[slot].TeamIndex };
            if (AtlasBuilding.IsEngineer(product.Identity.UnitId))
                BuildingGrid.SetDomain(ref product, UnitPlacement.At(ref map, product, pose.Position).Space.Band);
            var spawned = SimulationUnitFactory.Create(frame.Commands, product, pose, owner, ++match.NextSimId,
                pendingSupply: true);
            order.DeliveredTick = frame.Tick;
            order.DeliveredSimId = match.NextSimId;
            frame.Commands.AddComponent(spawned, new FactoryEgress
            {
                OrderId = order.Id, ProducerId = producer.Id, Waypoint = waypoint, Rally = rally
            });
            ReserveAtlasPose(product, pose);
            if (mobile && frame.ColossusBays.HasComponent(producer.Entity))
                frame.ColossusBays[producer.Entity] = new AtlasColossusBayState
                    { BayOccupied = true, LastLaunchTick = frame.Tick };
            if (frame.DeliveryLog != Entity.Null)
                frame.Commands.AppendToBuffer(frame.DeliveryLog, new ProductionDelivery
                {
                    OrderId = order.Id, SimId = match.NextSimId, Unit = spawned, Tier = request.Definition.Identity.Tier
                });
            SeatLedger.RecordBuilt(frame.Ledger, order.SeatIndex, product.Identity);
            order.ExitBlocked = false;
            order.Status = WorkStatus.Complete;
        }

        private static void FinishAtlasUpgrade(ref AtlasFrame frame, ref WorkOrder order, in Request request)
        {
            var entity = request.Target;
            var building = frame.Buildings[entity];
            if (order.Progress < 1)
            {
                building.UpgradeMass = order.InvestedMass;
                frame.Buildings[entity] = building;
                return;
            }

            // 同一步的维修先于升级完成，按此刻的实际生命比例换算新上限。
            var upgraded = request.Definition;
            if (order.Kind == WorkKind.CoreSpecialization)
            {
                building.CoreForm = order.Specialization;
                // 完工当步只支付施工费。下一步开始按新形态结算供电，避免断电时白得一次探测。
                frame.Commands.AddComponent(entity, new EnergyConsumer { Suspended = true });
            }
            else upgraded.Identity.Tier = order.UpgradeTier;
            AtlasBuilding.ApplyTier(ref upgraded, building.CoreForm);
            float fraction = math.saturate(frame.Health[entity].Current / request.Definition.Combat.MaxHealth);
            frame.Health[entity] = new Health { Current = fraction * upgraded.Combat.MaxHealth };
            frame.Identities[entity] = upgraded.Identity;
            building.Mass += order.InvestedMass;
            building.Energy += order.InvestedEnergy;
            building.Work += (float)order.CompletedWork;
            building.UpgradeMass = 0;
            frame.Buildings[entity] = building;
            if (order.Kind == WorkKind.FactoryUpgrade)
            {
                var factory = frame.Factories[entity];
                factory.BaseTier = order.UpgradeTier;
                frame.Factories[entity] = factory;
            }
            order.Status = WorkStatus.Complete;
        }
    }
}

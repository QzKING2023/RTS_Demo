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
        private int TeamsWithSurfaceSight(ref MapBlueprintBlob map, ComponentLookup<EnergyConsumer> consumers,
            float2 position, int teams)
        {
            int visible = 0;
            for (int i = 0; i < participants.Length && visible != teams; i++)
            {
                ref readonly var observer = ref participants.ElementAt(i);
                int team = 1 << observer.Owner.TeamIndex;
                if (!observer.Alive || (teams & team) == 0 || (visible & team) != 0) continue;
                bool offline = observer.Connection.Disconnected ||
                    consumers.TryGetComponent(observer.Entity, out var consumer) && consumer.Offline;
                var sight = new IntelQuery.SurfaceSight(observer.Definition, observer.Pose.Center,
                    observer.Building.IsSite, offline);
                if (sight.Sees(ref map, position)) visible |= team;
            }
            return visible;
        }

        private void UpdateAtlasSites(ref AtlasFrame frame)
        {
            for (int i = 0; i < participants.Length; i++)
            {
                var site = participants[i];
                if (!site.Alive || !site.Building.IsSite) continue;
                int index = FindOrder(frame.Orders, site.Building.SiteOrderId);
                if (index >= 0)
                {
                    var order = frame.Orders[index];
                    if (order.Status <= WorkStatus.Paused && order.Kind == WorkKind.Construction &&
                        order.SeatIndex == site.Owner.SeatIndex && order.SiteId == site.Id)
                        continue;
                }

                // 主动取消与作战损失分开记账。占地立即释放，实体在本步末尾转为中立残骸。
                MatchResolution.Convert(ref frame.Commands, new Body
                {
                    Entity = site.Entity, Id = site.Id, Owner = site.Owner, Def = site.Definition,
                    Building = site.Building
                }, site.Definition.Identity.UnitId == 122 ? frame.Ledger : default);
                frame.Commands.RemoveComponent<AtlasBuilding>(site.Entity);
                site.Alive = false;
                participants[i] = site;
            }
        }

        private static bool TransportLeavingGround(ref AtlasFrame frame, in Participant target)
        {
            if (frame.LandOrders.TryGetComponent(target.Entity, out var move) && move.HasGoal)
            {
                float2 goal = move.HasDestination && math.all((int2)math.floor(move.Destination / frame.CellSize) == move.GoalCell)
                    ? move.Destination : ((float2)move.GoalCell + .5f) * frame.CellSize;
                if (math.distancesq(goal, target.Pose.Position) > 1e-6f) return true;
            }
            if (!frame.TransportCommands.IsCreated) return false;
            bool leaving = false;
            for (int i = 0; i < frame.TransportCommands.Length; i++)
            {
                var command = frame.TransportCommands[i];
                if (command.TransportSimId != target.Id || command.SeatIndex != target.Owner.SeatIndex) continue;
                if (command.Kind is AtlasTransportCommandKind.TakeOff or AtlasTransportCommandKind.Load or AtlasTransportCommandKind.Unload)
                    leaving = true;
                else if (command.Kind == AtlasTransportCommandKind.LandForRepair)
                    leaving = false;
            }
            return leaving;
        }

        private static bool OnSite(in Participant engineer, uint orderId, in Request request)
        {
            float range = engineer.Definition.Economy.WorkRange;
            return engineer.Alive && AtlasBuilding.IsEngineer(engineer.Definition.Identity.UnitId) &&
                engineer.Assignment.OrderId == orderId && engineer.Assignment.WreckId == 0 &&
                engineer.Entity != request.Target &&
                !(math.distancesq(engineer.Pose.Position, request.Position) > range * range);
        }

        private bool PrepareAtlasField(ref AtlasFrame frame, ref WorkOrder order, ref Request request,
            ref UnitCatalogBlob catalog, ref MapBlueprintBlob map)
        {
            order.ExitBlocked = false;
            request.FirstSite = order.Kind == WorkKind.Construction && order.SiteId == 0;
            if (order.Kind == WorkKind.Repair)
            {
                if (!byId.TryGetValue(order.TargetId, out int index) ||
                    !BelongsTo(participants[index], order.SeatIndex))
                {
                    order.Status = WorkStatus.Canceled;
                    return false;
                }
                var target = participants[index];
                var identity = target.Definition.Identity;
                // 每刻复查停稳状态、实际地形与本刻起飞指令，起飞后保留此前修复的生命值。
                bool aircraft = identity.Domain == CombatDomain.Air && !identity.IsStructure;
                if (target.Building.IsSite || identity.Faction != Faction.Atlas ||
                    aircraft && (!AtlasContainerRules.IsAirTransport(identity.UnitId) ||
                        !frame.TransportLandings.TryGetComponent(target.Entity, out var landing) ||
                        !landing.ReadyForGroundRepair ||
                        TransportLeavingGround(ref frame, target) ||
                        !MapQuery.TryGetElevationTier(ref map, (int2)math.floor(target.Pose.Position / map.CellSize), out var tier) ||
                        tier < ElevationTier.Plains))
                {
                    order.Status = WorkStatus.Canceled;
                    return false;
                }
                if (frame.Health[target.Entity].Current >= target.Definition.Combat.MaxHealth)
                {
                    order.Progress = 1;
                    order.Status = WorkStatus.Complete;
                    return false;
                }
                request.Target = target.Entity;
                request.Position = target.Pose.Position;
                request.Definition = target.Definition;
                // 升阶途中仍按已完成各阶的实际累计投入报价。工作量不打折。
                request.Definition.Combat.MassCost *= .5f;
                request.Definition.Combat.EnergyCost *= .5f;
            }
            else if (request.FirstSite)
            {
                if (order.Progress != 0 || order.CompletedWork != 0 || order.InvestedMass != 0 || order.InvestedEnergy != 0 ||
                    !catalog.TryGetById(order.UnitId, out request.Definition) ||
                    request.Definition.Identity.IsUniversalFactory && order.InitialModule is not
                        (FactoryModuleKind.Land or FactoryModuleKind.Air or FactoryModuleKind.Naval) ||
                    !AtlasBuilding.QuoteConstruction(ref request.Definition, order.UpgradeTier))
                {
                    order.Status = WorkStatus.Canceled;
                    return false;
                }
                // 巨像以成品圆形底盘原地交付，不吸附到方形建筑格。
                request.Position = request.Definition.Identity.IsStructure
                    ? BuildingGrid.At(order.UnitId, order.Position, map.CellSize).Center(map.CellSize) : order.Position;
            }
            else
            {
                if (!byId.TryGetValue(order.SiteId, out int index) ||
                    !BelongsTo(participants[index], order.SeatIndex) ||
                    participants[index].Building.SiteOrderId != order.Id)
                {
                    order.Status = WorkStatus.Canceled;
                    return false;
                }
                // 首次扣费后，工地本身锁定位置、型号、阶梯和挂件，接手者不必是当初的建造者。
                var site = participants[index];
                order.UnitId = site.Definition.Identity.UnitId;
                order.InitialModule = site.Building.InitialModule;
                var identity = site.Definition.Identity;
                request.Target = site.Entity;
                order.Position = request.Position = site.Pose.Position;
                request.Definition = catalog.GetByIndex(identity.CatalogIndex);
                if (!AtlasBuilding.QuoteConstruction(ref request.Definition, identity.Tier))
                {
                    order.Status = WorkStatus.Canceled;
                    return false;
                }
                BuildingGrid.SetDomain(ref request.Definition, site.Definition.Space.Band);
            }
            if (order.Status == WorkStatus.Paused) return false;

            bool qualified = !request.FirstSite;
            var required = request.Definition.Identity.Tier;
            if (required == TechTier.Experimental) required = TechTier.T3;
            for (int i = firstMember[order.SeatIndex]; i >= 0; i = nextMember[i])
            {
                var engineer = participants[i];
                var profile = engineer.Definition.Economy;
                if (!OnSite(engineer, order.Id, request)) continue;
                if (request.BuilderId == 0) request.BuilderId = engineer.Id;
                request.Power += profile.BuildPower;
                if (profile.BuildPower > 0 && engineer.Definition.Identity.Tier >= required)
                    qualified = true;
            }
            if (!qualified || request.Power <= 0) return false;
            if (!request.FirstSite) return true;

            // 只有已到场、能开工的工程兵才触发实际占位检查。反馈不包含障碍种类或归属。
            var area = BuildingGrid.At(order.UnitId, request.Position, map.CellSize);
            var terrain = UnitPlacement.At(ref map, request.Definition, order.Position);
            order.ExitBlocked = true;
            if (!terrain.Allowed) return false;
            bool colossus = order.UnitId == 122;
            if (colossus)
            {
                if (!BuildingGrid.FitsColossus(ref map, terrain)) return false;
                foreach (var other in participants)
                {
                    if (!other.Alive || other.Definition.Identity.Domain != CombatDomain.Air) continue;
                    var space = other.Definition.Space;
                    if (other.Pose.BottomY(space) - space.ClearanceBelow >= terrain.TopY + terrain.Space.ClearanceAbove ||
                        other.Pose.TopY(space) + space.ClearanceAbove <= terrain.BottomY - terrain.Space.ClearanceBelow) continue;
                    float radius = terrain.Radius + other.Definition.ChassisRadius;
                    if (math.distancesq(request.Position, other.Pose.Position) < radius * radius) return false;
                }
            }
            else if (!BuildingGrid.FitsDeposit(ref map, order.UnitId, area) ||
                !AtlasFactoryExit.HasSiteExit(ref map, ref catalog, order.UnitId, terrain.Center.xz)) return false;
            // 每席按订单号依次报价。同一占地只计首笔申请，部分重叠仍交给争地裁定。
            for (int i = requests.Length - 1; i >= 0; i--)
            {
                ref readonly var earlier = ref requests.ElementAt(i);
                if (earlier.OrderIndex < 0 || earlier.Landing || frame.Orders[earlier.OrderIndex].SeatIndex != order.SeatIndex) break;
                if (!earlier.FirstSite) continue;
                if (math.all(earlier.Position == request.Position) &&
                    BuildingGrid.Side(earlier.Definition.Identity.UnitId) == area.Side) return false;
            }
            BuildingGrid.SetDomain(ref request.Definition, terrain.Space.Band);
            var candidate = new UnitOccupancy(request.Definition, terrain);
            if (!AtlasClaimClear(candidate, area, map.CellSize, Entity.Null)) return false;
            request.Pose = candidate.Pose;
            order.ExitBlocked = false;
            return true;
        }

        private bool AtlasClaimClear(in UnitOccupancy candidate, BuildingFootprint area, float cellSize, Entity self)
        {
            foreach (var other in participants)
            {
                if (!other.Alive || other.Entity == self) continue;
                // 只有新工地与合格的降落申请直接争地。检查降落净空时，其他申请者仍可能悬停在原处。
                if (self == Entity.Null && other.LandingClaim &&
                    area.Overlaps(BuildingGrid.At(other.Definition.Identity.UnitId, other.Pose.Position, cellSize))) continue;
                if (candidate.Conflicts(new UnitOccupancy(other.Definition, other.Pose), cellSize)) return false;
            }
            return true;
        }

        private void FinishAtlasField(ref AtlasFrame frame, int slot, ref MatchState match, ref MapBlueprintBlob map,
            ref WorkOrder order, in Request request, float delta)
        {
            if (delta <= 0) return;
            var stats = request.Definition.Combat;
            if (order.Kind == WorkKind.Repair)
            {
                var hp = frame.Health[request.Target];
                float missing = math.saturate(1 - hp.Current / stats.MaxHealth);
                hp.Current = delta >= missing ? stats.MaxHealth : math.min(stats.MaxHealth, hp.Current + delta * stats.MaxHealth);
                frame.Health[request.Target] = hp;
                order.Progress = hp.Current / stats.MaxHealth;
                if (hp.Current >= stats.MaxHealth) order.Status = WorkStatus.Complete;
                return;
            }
            var building = new AtlasBuilding
            {
                SiteOrderId = order.Progress < 1 ? order.Id : 0,
                InitialModule = request.Definition.Identity.IsUniversalFactory ? order.InitialModule : default,
                Mass = order.InvestedMass, Energy = order.InvestedEnergy, Work = (float)order.CompletedWork
            };
            float health = building.IsSite ? stats.MaxHealth * (building.Work / stats.BuildTime) : stats.MaxHealth;
            Entity delivered = request.Target;
            if (request.FirstSite)
            {
                order.SiteId = ++match.NextSimId;
                order.Position = request.Position;
                var owner = new UnitSeatTeam { SeatIndex = order.SeatIndex, TeamIndex = frame.Seats[slot].TeamIndex };
                delivered = SimulationUnitFactory.Create(frame.Commands, request.Definition, request.Pose, owner, order.SiteId,
                    splitMass: health, site: building, pendingSupply: true);
                ReserveAtlasPose(request.Definition, request.Pose);
            }
            else
            {
                // 用累计工作量算无损时的生命，再扣掉既有伤势，避免长工期逐步相加产生偏差。
                var previous = frame.Buildings[request.Target];
                float damage = stats.MaxHealth * (previous.Work / stats.BuildTime) - frame.Health[request.Target].Current;
                frame.Health[request.Target] = new Health { Current = health - math.max(0, damage) };
                frame.Buildings[request.Target] = building;
                if (!building.IsSite)
                {
                    frame.Identities[request.Target] = request.Definition.Identity;
                    if (!request.Definition.Identity.IsStructure)
                    {
                        frame.Commands.RemoveComponent<AtlasBuilding>(request.Target);
                        // 工地不能预存行军指令。巨像从原址开始接收机动单位的调度。
                        frame.Commands.SetComponent(request.Target, new LandOrder());
                    }
                    SimulationUnitFactory.AddCapabilities(frame.Commands, request.Target, request.Definition,
                        building.InitialModule, pendingSupply: true);
                }
            }
            if (building.IsSite)
            {
                if (frame.Construction.IsCreated)
                {
                    // 首笔扣费后才有工地编号。与报价共用到场条件，协作按实际支付比例缩放。
                    float paidPower = delta * stats.BuildTime * MatchState.TickRate;
                    for (int i = firstMember[order.SeatIndex]; i >= 0; i = nextMember[i])
                    {
                        ref readonly var engineer = ref participants.ElementAt(i);
                        float power = engineer.Definition.Economy.BuildPower;
                        if (power <= 0 || !OnSite(engineer, order.Id, request)) continue;
                        frame.Construction.Add(new ConstructionOutput
                        {
                            Tick = frame.Tick, OrderId = order.Id, SiteId = order.SiteId, EngineerId = engineer.Id,
                            SeatIndex = order.SeatIndex, TeamIndex = engineer.Owner.TeamIndex,
                            Power = paidPower * (power * frame.BuildPower / request.Power)
                        });
                    }
                }
                return;
            }

            order.Status = WorkStatus.Complete;
            SeatLedger.RecordBuilt(frame.Ledger, order.SeatIndex, request.Definition.Identity);
            if (SeatLedger.IsExperimental(request.Definition.Identity))
            {
                // 工地与成品共享编号和既有战损，不进入厂区穿行阶段。
                order.DeliveredSimId = order.SiteId;
                order.PaidTick = order.DeliveredTick = frame.Tick;
                if (frame.DeliveryLog != Entity.Null)
                    frame.Commands.AppendToBuffer(frame.DeliveryLog, new ProductionDelivery
                    {
                        OrderId = order.Id, SimId = order.SiteId, Unit = delivered, Tier = request.Definition.Identity.Tier
                    });
                if (frame.Outcomes.IsCreated)
                    frame.Outcomes.Add(new DoctrineOutcome
                    {
                        Kind = DoctrineOutcomeKind.ExperimentalCompleted, Actor = request.BuilderId,
                        Seat = order.SeatIndex, Product = order.UnitId, Position = request.Position
                    });
            }
            if (request.Definition.Identity.IsCommandCore) frame.Seats.ElementAt(slot).LiveCores++;
            if (frame.Deposits.IsCreated && request.Definition.Economy.ExtractionRate > 0)
                frame.Deposits.Add(new DepositSettlement
                {
                    Cell = (int2)math.floor(request.Position / map.CellSize), SeatIndex = order.SeatIndex,
                    SimId = order.SiteId, CompletedOrderId = order.Id
                });
        }

        private struct AtlasClaim
        {
            public UnitOccupancy Body;
            public int2 Origin;
            public int RequestIndex, Group;
            public byte Seat;
            public bool Granted;
        }

        private void ResolveAtlasClaims(ref AtlasFrame frame)
        {
            int count = 0;
            foreach (var request in requests)
                if (request.ClaimsLand) count++;
            if (count < 2) return;

            using var claims = new NativeList<AtlasClaim>(count, Allocator.Temp);
            using var group = new NativeList<int>(count, Allocator.Temp);
            for (int i = 0; i < requests.Length; i++)
            {
                var request = requests[i];
                // 零支付的申请不参选，仍保留在本席的复工需求中。
                if (!request.ClaimsLand) continue;
                claims.Add(new AtlasClaim
                {
                    RequestIndex = i, Group = -1,
                    Seat = request.Landing ? participants[request.Producer].Owner.SeatIndex
                        : frame.Orders[request.OrderIndex].SeatIndex,
                    Body = new UnitOccupancy(request.Definition, request.Pose),
                    Origin = request.Definition.Identity.IsStructure
                        ? BuildingGrid.At(request.Definition.Identity.UnitId, request.Position, frame.CellSize).Min
                        : (int2)math.floor((request.Position - request.Definition.ChassisRadius) * (3f / frame.CellSize))
                });
            }

            for (int start = 0; start < claims.Length; start++)
            {
                if (claims[start].Group != -1) continue;
                // 连锁重叠的申请共用一次席位排序。互不相干的地块不影响这里的签序。
                group.Clear();
                group.Add(start);
                claims.ElementAt(start).Group = start;
                int mask = 0;
                int2 origin = claims[start].Origin;
                for (int head = 0; head < group.Length; head++)
                {
                    var current = claims[group[head]];
                    origin = math.min(origin, current.Origin);
                    mask |= 1 << current.Seat;
                    for (int i = start + 1; i < claims.Length; i++)
                    {
                        if (claims[i].Group != -1 || !current.Body.Conflicts(claims[i].Body, frame.CellSize)) continue;
                        claims.ElementAt(i).Group = start;
                        group.Add(i);
                    }
                }
                if (group.Length == 1) continue;

                var seats = new FixedList64Bytes<int>();
                for (int seat = 0; seat < firstMember.Length; seat++)
                    if ((mask & (1 << seat)) != 0) seats.Add(seat);
                uint seed = math.hash(new uint4(frame.Seed, frame.Tick, (uint)origin.x, (uint)origin.y));
                var random = new Unity.Mathematics.Random(math.max(1u, seed));
                for (int left = seats.Length; left > 0; left--)
                {
                    int draw = random.NextInt(left);
                    int seat = seats[draw];
                    seats[draw] = seats[left - 1];
                    // 同席先按实体编号处理降落，再按订单编号处理新工地。重复申请不增加席位签数。
                    for (int i = start; i < claims.Length; i++)
                    {
                        var claim = claims[i];
                        if (claim.Group != start || claim.Seat != seat) continue;
                        bool blocked = false, lostToLanding = false;
                        for (int j = 0; j < group.Length; j++)
                        {
                            var earlier = claims[group[j]];
                            if (!earlier.Granted || !claim.Body.Conflicts(earlier.Body, frame.CellSize)) continue;
                            blocked = true;
                            lostToLanding = requests[earlier.RequestIndex].Landing;
                            break;
                        }
                        if (!blocked)
                        {
                            claims.ElementAt(i).Granted = true;
                            continue;
                        }
                        ref var loser = ref requests.ElementAt(claim.RequestIndex);
                        loser.Valid = false;
                        loser.Paid = 0;
                        if (loser.Landing) continue;
                        ref var order = ref frame.Orders.ElementAt(loser.OrderIndex);
                        order.ExitBlocked = true;
                        if (lostToLanding) order.Status = WorkStatus.Canceled;
                    }
                }
            }
        }

        private struct ReclaimRequest : System.IComparable<ReclaimRequest>
        {
            public int Wreck, SightMask;
            public uint Worker;
            public byte Seat;
            public float Capacity;

            public readonly int CompareTo(ReclaimRequest other) =>
                Wreck == other.Wreck ? Worker.CompareTo(other.Worker) : Wreck.CompareTo(other.Wreck);
        }

        private void Reclaim(ComponentLookup<Wreckage> wrecks, EntityCommandBuffer commands,
            ref FixedList64Bytes<float> reclaimedBySeat, DynamicBuffer<SeatEconomy> economies, uint tick, bool trackSpike,
            ref MapBlueprintBlob map, ComponentLookup<EnergyConsumer> consumers)
        {
            NativeList<ReclaimRequest> pending = default;
            foreach (var unit in participants)
            {
                var profile = unit.Definition.Economy;
                if (!unit.Alive || unit.Assignment.OrderId != 0 || unit.Assignment.WreckId == 0 ||
                    profile.ReclaimRate <= 0 || !byId.TryGetValue(unit.Assignment.WreckId, out int index)) continue;
                bool atlas = unit.Definition.Identity.Faction == Faction.Atlas;
                if (atlas && !AtlasBuilding.IsEngineer(unit.Definition.Identity.UnitId)) continue;
                var target = participants[index];
                if (target.Alive || math.distancesq(unit.Pose.Position, target.Pose.Position) >
                    profile.WorkRange * profile.WorkRange || !wrecks.HasComponent(target.Entity)) continue;
                if (!pending.IsCreated) pending = new NativeList<ReclaimRequest>(Allocator.Temp);
                pending.Add(new ReclaimRequest
                {
                    Wreck = index, Worker = unit.Id, Seat = unit.Owner.SeatIndex, Capacity = profile.ReclaimRate * Step,
                    SightMask = atlas ? 1 << unit.Owner.TeamIndex : 0
                });
            }
            if (!pending.IsCreated) return;
            pending.AsArray().Sort();
            for (int start = 0; start < pending.Length;)
            {
                int index = pending[start].Wreck;
                int end = start;
                int teams = 0;
                while (end < pending.Length && pending[end].Wreck == index) teams |= pending[end++].SightMask;
                ref readonly var target = ref participants.ElementAt(index);
                int unseen = teams & ~TeamsWithSurfaceSight(ref map, consumers, target.Pose.Position, teams);
                double capacity = 0;
                int last = -1;
                for (int j = start; j < end; j++)
                {
                    if ((pending[j].SightMask & unseen) != 0) continue;
                    capacity += pending[j].Capacity;
                    last = j;
                }
                if (last < 0)
                {
                    start = end;
                    continue;
                }
                var wreck = wrecks[target.Entity];
                // 每具残骸只扣一次。按工程兵实际能力等比划分，末位领取浮点舍入后的余额。
                float taken = (float)math.min(capacity, math.max(0, wreck.MassValue));
                float remaining = taken;
                for (int j = start; j < end && remaining > 0; j++)
                {
                    var worker = pending[j];
                    if ((worker.SightMask & unseen) != 0) continue;
                    float share = j == last ? remaining :
                        math.min(remaining, (float)(taken * (worker.Capacity / capacity)));
                    reclaimedBySeat[worker.Seat] += share;
                    remaining -= share;
                    if (!trackSpike) continue;
                    for (int i = 0; i < economies.Length; i++)
                    {
                        ref var row = ref economies.ElementAt(i);
                        if (row.SeatIndex != worker.Seat) continue;
                        row.ReclaimSpike.Record(tick, share, target.Pose.Position);
                        break;
                    }
                }
                wreck.MassValue -= taken;
                wrecks[target.Entity] = wreck;
                if (wreck.MassValue <= 0) commands.DestroyEntity(target.Entity);
                start = end;
            }
            pending.Dispose();
        }
    }
}

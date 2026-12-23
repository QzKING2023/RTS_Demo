using RtsDemo.Core;
using Unity.Collections;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public partial struct EconomySystem
    {
        // 以受益建筑已经完成的阶梯为准，生产订单和升级目标的阶梯不参与比较。
        public static float AtlasEdgeWeight(TechTier source, TechTier recipient) =>
            ((int)recipient - (int)source) switch { <= 0 => 1f, 1 => .5f, _ => .25f };

        public static float AtlasAdjacencyMultiplier(float weightedEdges, int perimeter)
        {
            if (perimeter <= 0) return 1;
            float a = math.saturate(weightedEdges / perimeter);
            return 1 + .5f * a * a * (3 - 2 * a);
        }

        private float AtlasAdjacency(int recipient, float cellSize)
        {
            ref var target = ref participants.ElementAt(recipient);
            var id = target.Definition.Identity;
            var box = BuildingGrid.At(id.UnitId, target.Pose.Position, cellSize);
            // 最大的供给建筑是占地 3×3 的发电厂，贴边时中心距目标边界最多 1.5 格。
            int2 low = PlacementCell((float2)(box.Min - 2) * (cellSize / 3));
            int2 high = PlacementCell((float2)(box.Max + 2) * (cellSize / 3));
            float edges = 0;
            for (int y = low.y; y <= high.y; y++)
            for (int x = low.x; x <= high.x; x++)
            for (int i = placementHeads[y * placementSize.x + x]; i >= 0; i = placementNext[i])
            {
                ref var neighbor = ref participants.ElementAt(i);
                if (!neighbor.Alive || neighbor.Building.IsSite || neighbor.Owner.SeatIndex != target.Owner.SeatIndex)
                    continue;
                var other = neighbor.Definition.Identity;
                bool supplies = id.UnitId switch
                {
                    107 => other.UnitId == 172,
                    109 or 170 or 171 => other.UnitId == 173,
                    108 or 175 => other.UnitId is 109 or 170 or 171,
                    _ => false
                };
                if (!supplies) continue;
                var adjacent = BuildingGrid.At(other.UnitId, neighbor.Pose.Position, cellSize);
                edges += box.SharedEdges(adjacent) * AtlasEdgeWeight(other.Tier, id.Tier);
            }
            return AtlasAdjacencyMultiplier(edges, 4 * box.Side);
        }

        private float AtlasLineMultiplier(int producer, float cellSize) =>
            producer >= 0 && participants[producer].Definition.Identity.UnitId is 108 or 175
                ? AtlasAdjacency(producer, cellSize) : 1;

        private static void LimitAtlasStorage(ref SeatEconomy seat, float2 capacity, double2 change = default)
        {
            // 满仓时先以双精度核算实际溢出，避免大额库存让每步的小笔收入丢失精度。
            double2 balance = new double2(seat.MassStored, seat.EnergyStored) + change;
            seat.MassStorageCap = capacity.x;
            seat.EnergyStorageCap = capacity.y;
            seat.TotalMassOverflowLoss += math.max(0d, balance.x - capacity.x);
            seat.TotalEnergyOverflowLoss += math.max(0d, balance.y - capacity.y);
            seat.MassStored = (float)math.clamp(balance.x, 0d, capacity.x);
            seat.EnergyStored = (float)math.clamp(balance.y, 0d, capacity.y);
        }

        // 战斗死亡与当步竣工都已经反映在 bodies 中。即便最后一座基地阵亡，也要裁掉该席库存。
        internal static void RefreshAtlasStorage(NativeList<Body> bodies, DynamicBuffer<SeatState> seats,
            DynamicBuffer<SeatEconomy> economies)
        {
            var capacity = new FixedList128Bytes<float2>();
            for (int i = 0; i < 8; i++) capacity.Add(default);
            for (int i = 0; i < bodies.Length; i++)
            {
                ref var body = ref bodies.ElementAt(i);
                if (body.Def.Identity.Faction != Faction.Atlas) continue;
                int seat = body.Owner.SeatIndex;
                if (body.Hp <= 0 || body.Building.IsSite) continue;
                var profile = body.Def.Economy;
                capacity[seat] += new float2(profile.MassStorage, profile.EnergyStorage);
            }
            for (int i = 0; i < economies.Length; i++)
            {
                if (seats[i].Faction != Faction.Atlas) continue;
                ref var seat = ref economies.ElementAt(i);
                LimitAtlasStorage(ref seat, capacity[seat.SeatIndex]);
                if (seats[i].LiveCores > 0) continue;

                // 出局后不再参加逐步结算。立即清空当前收支，保留累计收入、损失和停摆时长。
                seat.MassGeneration = seat.EnergyGeneration = 0;
                seat.CoreMassGeneration = seat.CoreEnergyGeneration = seat.MiningRate = seat.FabricationRate = 0;
                seat.ActiveExtractors = 0;
                seat.MassDemand = seat.EnergyDemand = seat.PendingRecoveryEnergyDemand = 0;
                seat.MassSpent = seat.EnergySpent = seat.MassThrottle = seat.EnergyPoweredSeconds = 0;
                seat.MassStalled = seat.EnergyStalled = false;
            }
        }

        private struct AtlasSupply
        {
            public float2 Capacity, Core;
            public float Mining, Generation, Upkeep, Fabrication;
            public double MinedThisStep;
            public int Extractors;
            public bool Withheld;
        }

        private bool StartsAtlasUpgrade(ref AtlasFrame frame, int producer, int start, int end)
        {
            if (participants[producer].Assignment.OrderId == 0) return false;
            for (int i = start; i < end; i++)
            {
                ref var request = ref requests.ElementAt(i);
                if (request.Valid && request.Producer == producer &&
                    request.OrderIndex >= 0 && frame.Orders[request.OrderIndex].IsBuildingChange)
                    return true;
            }
            return false;
        }

        private void CreditAtlasProducer(ref AtlasFrame frame, int index, ref AtlasSupply supply, bool commit)
        {
            ref var unit = ref participants.ElementAt(index);
            var id = unit.Definition.Identity;
            var profile = unit.Definition.Economy;
            if (id.UnitId is 109 or 170 or 171)
                supply.Generation += profile.EnergyGeneration * frame.Generation * AtlasAdjacency(index, frame.CellSize);
            if (profile.EnergyUpkeep > 0 && frame.Consumers.TryGetComponent(unit.Entity, out var consumer) &&
                !consumer.Paused)
            {
                supply.Upkeep += consumer.AtlasUpkeep(unit.Definition);
                if (id.UnitId == 174) supply.Fabrication += 4;
            }
            if (id.UnitId == 175 && unit.Building.CoreForm == AtlasCoreForm.Ordinary)
            {
                supply.Core += AtlasBuilding.CoreGeneration(id.Tier);
                return;
            }
            if (id.UnitId != 107) return;
            int2 cell = (int2)math.floor(unit.Pose.Position / frame.CellSize);
            if (!depositClaims.TryGetValue(cell, out int claim) || claim != index ||
                !BuildingGrid.At(107, unit.Pose.Position, frame.CellSize).Contains(cell * 3 + 1)) return;
            float rate = unit.Definition.Economy.ExtractionRate * frame.Extraction * AtlasAdjacency(index, frame.CellSize);
            float mined = rate * Step;
            supply.Mining += rate;
            supply.MinedThisStep += mined;
            supply.Extractors++;
            if (commit && frame.Deposits.IsCreated)
                frame.Deposits.Add(new DepositSettlement
                {
                    SeatIndex = unit.Owner.SeatIndex, SimId = unit.Id, Cell = cell, Mass = mined
                });
        }

        private AtlasSupply CollectAtlasSupply(ref AtlasFrame frame, byte seat, int start, int end, bool commit)
        {
            var supply = new AtlasSupply();
            for (int i = firstMember[seat]; i >= 0; i = nextMember[i])
            {
                ref var unit = ref participants.ElementAt(i);
                if (!unit.Alive || unit.Building.IsSite) continue;
                var profile = unit.Definition.Economy;
                supply.Capacity += new float2(profile.MassStorage, profile.EnergyStorage);
                if (unit.Upgrading || !unit.Building.IsDeployed) continue;
                var id = unit.Definition.Identity;
                if (id.UnitId is 175 or 107 && StartsAtlasUpgrade(ref frame, i, start, end))
                {
                    // 先按本步能付首款估算。已开工的升阶和改造不再产生原来的收入或运行耗电。
                    supply.Withheld = true;
                    continue;
                }
                CreditAtlasProducer(ref frame, i, ref supply, commit);
            }
            return supply;
        }

        // 向量的两个分量依次为物质、能量。尾款按本步实际报价收取，复工则按完整速率判断。
        private struct AtlasDemand
        {
            public float2 Cost, Rate, SingleResource;
            public bool2 Requested, Unselected;
            public bool HasDualOrders;
        }

        private AtlasDemand GetAtlasDemand(ref AtlasFrame frame, int start, int end, float upkeep)
        {
            var demand = new AtlasDemand
            {
                Cost = new float2(0, upkeep * Step),
                SingleResource = new float2(0, upkeep * Step),
                Rate = new float2(0, upkeep)
            };
            for (int i = start; i < end; i++)
            {
                ref var request = ref requests.ElementAt(i);
                if (!request.Valid || request.Progress <= 0) continue;
                var cost = new float2(request.Mass, request.Energy);
                var price = request.Definition.Combat;
                var rate = new float2(price.MassCost, price.EnergyCost) * request.Power / price.BuildTime;
                bool2 needs = cost > 0;
                demand.Cost += cost;
                demand.Rate += math.select(float2.zero, rate, needs);
                if (math.all(needs)) demand.HasDualOrders = true;
                else demand.SingleResource += cost;
                if (request.StrategicWork && request.ResumeRequested ||
                    request.OrderIndex >= 0 && frame.Orders[request.OrderIndex].ResumeRequested)
                    demand.Requested |= needs;
                else demand.Unselected |= needs;
            }
            return demand;
        }

        // 计算从满速开工到库存耗尽的时间，以一个仿真步为单位。供给充足时不会耗尽。
        private static float AtlasRuntime(float stock, float produced, float required)
        {
            float deficit = required - produced;
            return deficit <= 0 ? float.PositiveInfinity : math.max(0, stock) / deficit;
        }

        private static float2 AtlasRunningTime(in SeatEconomy seat, in AtlasSupply supply,
            in AtlasDemand demand, float reclaimed)
        {
            float2 stock = new(seat.MassStored + reclaimed, seat.EnergyStored);
            float2 generation = supply.Core + new float2(supply.Mining + supply.Fabrication, supply.Generation);
            float2 income = generation * Step;
            bool2 manual = demand.Requested & !demand.Unselected & (stock + income >= demand.Cost);
            bool2 resume = generation >= demand.Rate;
            if (demand.HasDualOrders)
            {
                // 双资源工作只有在两项供给都可持续，或主动选择的组合付得清本步，才允许重新开工。
                resume = new bool2(math.all(resume) || math.all(manual));
            }
            else resume |= manual;
            bool2 blocked = new bool2(seat.MassStalled, seat.EnergyStalled) & !resume;

            float2 cost = demand.Cost;
            if (blocked.x) cost.y = demand.SingleResource.y;
            if (blocked.y)
            {
                cost.x = demand.SingleResource.x;
                income.x -= supply.Fabrication * Step;
            }
            float mass = blocked.x ? 0 : AtlasRuntime(stock.x, income.x, cost.x);
            float energy = blocked.y ? 0 : AtlasRuntime(stock.y, income.y, cost.y);

            // 先耗尽的一项会让所有双资源工作停下。后半步仍能支持单项工作，断电后去掉制造器收入。
            if (mass < 1 && mass < energy)
                energy = mass + AtlasRuntime(stock.y + (income.y - cost.y) * mass,
                    income.y, demand.SingleResource.y);
            else if (energy < 1 && energy < mass)
                mass = energy + AtlasRuntime(stock.x + (income.x - cost.x) * energy,
                    (supply.Core.x + supply.Mining) * Step, demand.SingleResource.x);
            return new float2(mass, energy);
        }

        private void SettleAtlas(ref AtlasFrame frame, int slot, int start, int end, float reclaimed, bool commit)
        {
            if (!commit && start == end) return;
            var seat = frame.Economies[slot];
            var supply = CollectAtlasSupply(ref frame, seat.SeatIndex, start, end, commit);
            LimitAtlasStorage(ref seat, supply.Capacity);
            var demand = GetAtlasDemand(ref frame, start, end, supply.Upkeep);
            float2 duration = AtlasRunningTime(seat, supply, demand, reclaimed);
            if (supply.Withheld && math.cmin(duration) <= 0)
            {
                // 还付不了首款时保留原有业务，包括专精核心的运行耗电。
                for (int i = start; i < end; i++)
                {
                    ref var request = ref requests.ElementAt(i);
                    if (request.Valid && request.Producer >= 0 && !participants[request.Producer].Upgrading &&
                        request.OrderIndex >= 0 &&
                        frame.Orders[request.OrderIndex].Kind is WorkKind.BuildingUpgrade or WorkKind.CoreSpecialization)
                        CreditAtlasProducer(ref frame, request.Producer, ref supply, commit);
                }
                demand = GetAtlasDemand(ref frame, start, end, supply.Upkeep);
            }
            // 缺物质导致本步完全无法施工时，只核对仍需电力的负荷。纯耗电设施可单独复电。
            if (duration.x <= 0 && demand.SingleResource.y > 0)
            {
                float generated = (supply.Core.y + supply.Generation) * Step;
                if (!seat.EnergyStalled || generated >= demand.SingleResource.y)
                    duration.y = AtlasRuntime(seat.EnergyStored, generated, demand.SingleResource.y);
            }
            float2 fraction = math.saturate(duration);
            seat.MassSpent = 0;
            seat.EnergyPoweredSeconds = fraction.y * Step;
            seat.EnergySpent = supply.Upkeep * seat.EnergyPoweredSeconds;
            for (int i = start; i < end; i++)
            {
                ref var request = ref requests.ElementAt(i);
                if (!request.Valid || request.Progress <= 0) continue;
                // 预估时无钱开工的订单保留停摆需求，但没有参与争地，不能在本步补扣开工。
                if (commit && request.FirstSite && request.Paid <= 0) continue;
                request.Paid = math.min(request.Mass > 0 ? fraction.x : 1, request.Energy > 0 ? fraction.y : 1);
                if (commit && request.Paid > 0 && request.Producer >= 0 && request.OrderIndex >= 0 &&
                    frame.Orders[request.OrderIndex].IsBuildingChange)
                    participants.ElementAt(request.Producer).Upgrading = true;
                seat.MassSpent += request.Paid * request.Mass;
                seat.EnergySpent += request.Paid * request.Energy;
            }
            if (!commit) return;

            seat.SettledMassStorageCap = supply.Capacity.x;
            seat.SettledEnergyStorageCap = supply.Capacity.y;
            seat.SettledMassSpent = seat.MassSpent;
            seat.SettledEnergySpent = seat.EnergySpent;
            seat.CoreMassGeneration = supply.Core.x;
            seat.CoreEnergyGeneration = supply.Core.y;
            seat.ActiveExtractors = supply.Extractors;
            seat.MiningRate = supply.Mining;
            seat.EnergyGeneration = supply.Core.y + supply.Generation;
            seat.MassDemand = demand.Rate.x;
            seat.MassThrottle = fraction.x;
            seat.EnergyDemand = seat.EnergySpent * MatchState.TickRate;
            seat.PendingRecoveryEnergyDemand = demand.Rate.y;
            seat.MassStalled = duration.x <= 1;
            seat.EnergyStalled = duration.y <= 1;
            if (seat.MassStalled) seat.MassStallTicks++;
            if (seat.EnergyStalled) seat.EnergyStallTicks++;
            if (seat.MassStalled || seat.EnergyStalled) seat.AnyStallTicks++;
            seat.FabricationRate = supply.Fabrication * fraction.y;
            seat.MassGeneration = supply.Core.x + supply.Mining + seat.FabricationRate;
            double generatedMass = supply.MinedThisStep + seat.CoreMassGeneration * Step + seat.FabricationRate * Step;
            double generatedEnergy = seat.EnergyGeneration * Step;
            seat.TotalMassFabricated += seat.FabricationRate * Step;
            seat.TotalCoreMass += seat.CoreMassGeneration * Step;
            seat.TotalCoreEnergy += seat.CoreEnergyGeneration * Step;
            seat.TotalMassMined += supply.MinedThisStep;
            seat.TotalMassGenerated += generatedMass;
            seat.TotalEnergyGenerated += generatedEnergy;
            seat.TotalMassReclaimed += reclaimed;
            LimitAtlasStorage(ref seat, supply.Capacity,
                new double2(generatedMass + reclaimed - seat.MassSpent, generatedEnergy - seat.EnergySpent));
            frame.Economies[slot] = seat;
        }
    }
}

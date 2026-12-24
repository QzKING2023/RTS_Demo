using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    // One seat, one decision. Only the simulation actually pays for an order.
    internal abstract partial class SeatBudget
    {
        protected readonly DoctrineContext c;
        protected readonly Dictionary<uint, WorkOrder> work = new();
        protected readonly HashSet<uint> countedOrders = new();
        readonly HashSet<uint> submitted = new();
        readonly HashSet<uint> repairs = new();
        // 其他阵营保留原有的短期预算。阿特拉斯按当前库存和已经承诺的支出安排扩建。
        const float FundingSeconds = 3;
        float2 generation;
        internal virtual float2 Generation => generation;
        internal virtual bool HasMiningIncome => Generation.x > 0;
        internal virtual bool CanBuildShield => true;
        internal float Upkeep { get; private set; }
        internal float PausedUpkeep { get; private set; }
        internal virtual float2 Available => FundingLimit - Committed;
        float2 FundingLimit => c.Observation.Economy.UsesEnergy ?
            new float2(c.Observation.Economy.MassStored, c.Observation.Economy.EnergyStored) +
            FundingSeconds * (Generation - new float2(0, Upkeep + PausedUpkeep)) : float2.zero;
        internal float2 Committed { get; private set; }
        internal float2 Paused { get; private set; }
        internal float2 Active => Committed - Paused;
        internal int Producers { get; private set; }
        internal bool Worker, IncomePending, ProducerPending, PowerPending, Shield, Generator;
        internal readonly int[] PendingRoles = new int[TacticalRoleRules.DirectCombatCount];

        protected SeatBudget(DoctrineContext context) => c = context;

        protected abstract bool Producer(UnitIdentity id);
        protected virtual TechTier Tier(FriendlyUnit actor) => actor.Definition.Identity.Tier;
        protected virtual bool Online(FriendlyUnit unit) => true;
        protected virtual bool Eligible(FriendlyUnit actor, UnitDefinitionBlob product) => true;
        protected virtual bool Replace(FriendlyUnit actor, WorkOrder prior, UnitDefinitionBlob product, ref WorkOrder quote) => false;

        protected virtual void Count(UnitDefinitionBlob def, bool pending)
        {
            var profile = def.Economy;
            var id = def.Identity;
            if (profile.ReclaimRate > 0) Worker = true;
            if (profile.ShieldHealth > 0) Shield = true;
            if (profile.EnergyGeneration > 0)
            {
                if (pending) PowerPending = true;
                else Generator = true;
            }
            if (Producer(id))
            {
                if (pending) ProducerPending = true;
                else Producers++;
            }
            if (!pending) return;
            if (profile.ExtractionRate > 0) IncomePending = true;
            if (IsCombat(def)) PendingRoles[(int)id.Role]++;
        }

        internal static bool IsCombat(UnitDefinitionBlob def) =>
            def.Identity.Role.IsDirectCombat() && !def.Identity.IsCommandCore && !def.Identity.IsStructure &&
            (def.Weapon.Mode != WeaponMode.None || def.Identity.Role == TacticalRole.ReconSensor);

        internal virtual void Prepare()
        {
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.IsSite) continue;
                if (!Online(unit)) continue;
                Count(unit.Definition, false);
                var profile = unit.Definition.Economy;
                if (profile.BuildPower > 0) builders.Add(unit);
                if (!c.AtlasOpening.IsSupported())
                    generation += new float2(Extraction(unit), profile.EnergyGeneration);
                if (profile.EnergyUpkeep > 0 && c.Manager.HasComponent<EnergyConsumer>(unit.Entity))
                {
                    if (c.Manager.GetComponentData<EnergyConsumer>(unit.Entity).Paused) PausedUpkeep += profile.EnergyUpkeep;
                    else Upkeep += profile.EnergyUpkeep;
                }
            }
            ReleaseInvalidWork();
            foreach (var unit in c.Allies)
            {
                if (unit.Seat != c.Seat.SeatIndex || unit.Definition.Economy.BuildPower <= 0 ||
                    !DoctrinePlanning.Active(c, unit, out var order) || order.SeatIndex != unit.Seat ||
                    !c.Catalog.Value.TryGetById(order.UnitId, out var product)) continue;
                work[unit.Id] = order;
                if (!countedOrders.Add(order.Id)) continue;
                if (order.Kind == WorkKind.Repair) repairs.Add(order.TargetId);
                if (order.Kind == WorkKind.Construction || order.Kind == WorkKind.Production &&
                    (!IsCombat(product) || CanDeliver(unit, order, product))) Count(product, true);
                var remaining = Remaining(order, product);
                Committed += remaining;
                if (order.Status == WorkStatus.Paused) Paused += remaining;
            }
        }

        // Account against the producer even if its assistant appeared first.
        bool CanDeliver(FriendlyUnit actor, WorkOrder order, UnitDefinitionBlob product)
        {
            if (order.ProducerId != 0 && order.ProducerId != actor.Id)
                actor = c.Allies.Find(u => u.Id == order.ProducerId && u.Seat == c.Seat.SeatIndex);
            if (actor.Id == 0 || product.Identity.Faction != c.Seat.Faction || !Eligible(actor, product)) return false;
            // 正式母厂记录的是集结点。能否离厂取决于厂区地形和本席收到的交付结果。
            if (c.AtlasOpening.IsSupported() && actor.Definition.Identity.IsUniversalFactory)
                return !order.ExitBlocked && c.Manager.GetComponentData<AtlasBuilding>(actor.Entity).IsDeployed &&
                    AtlasFactoryPolicy.CanLaunch(c, actor, product);
            if (math.distance(actor.Pose.Position, order.Position) > AtlasBuilding.DeliveryRange(actor.Definition) ||
                !UnitPlacement.At(ref c.Map.Value, product, order.Position).Allowed) return false;
            return order.Progress < 1 || !order.ExitBlocked && c.Free(product, order.Position, order.Id) ||
                DoctrinePlanning.Site(c, actor, product, out _);
        }

        bool OccupiedConstructionSite(WorkOrder order)
        {
            if (order.Kind != WorkKind.Construction || order.SiteId != 0 ||
                !c.Catalog.Value.TryGetById(order.UnitId, out var product))
                return false;
            // Extractors need the deposit itself. Elsewhere only overlapping
            // footprints of allied or optically identified buildings count.
            bool mine = product.Economy.ExtractionRate > 0;
            if (mine && c.DepositOccupied(c.Cell(order.Position))) return true;
            bool rebuild = c.AtlasOpening.IsSupported() &&
                (product.Identity.IsUniversalFactory || product.Economy.EnergyGeneration > 0);
            return (mine || rebuild) && !c.Free(product, order.Position, structuresOnly: true);
        }

        void ReleaseInvalidWork()
        {
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match);
            c.Orders.Refresh(orders);
            foreach (int index in c.Orders.Active)
            {
                var order = orders[index];
                if (order.SeatIndex != c.Seat.SeatIndex || order.Status > WorkStatus.Paused) continue;
                if (order.Kind == WorkKind.Repair)
                {
                    var target = c.Allies.Find(u => u.Seat == order.SeatIndex && u.Id == order.TargetId);
                    if (target.Id != 0 && !target.IsSite && builders.Exists(b => b.Id != target.Id &&
                        (c.Seat.Faction != Faction.Atlas || AtlasBuilding.IsEngineer(b.Definition.Identity.UnitId)) &&
                        c.Assignment(b).OrderId == order.Id &&
                        math.distance(b.Pose.Position, target.Pose.Position) <= b.Definition.Economy.WorkRange))
                        continue;
                }
                else if (c.AtlasOpening.IsSupported() && order.Kind == WorkKind.Construction &&
                    order.UnitId == 107 && order.SiteId == 0 && !order.HasInvestment && order.ExitBlocked)
                    AtlasGreedyMine.Defer(c, c.Cell(order.Position));
                else if (c.AtlasOpening.IsSupported() && c.Map.Value.HeightField.IsCreated &&
                    order.Kind == WorkKind.Construction && order.SiteId == 0 && !order.HasInvestment &&
                    order.ExitBlocked && BuildingGrid.Side(order.UnitId) > 0)
                {
                    // 只使用本席已到场的开工回执，短暂跳过原址，不推断阻挡者的身份。
                    var area = BuildingGrid.At(order.UnitId, order.Position, c.Map.Value.CellSize);
                    c.Observation.Influence.RetryBuildingAt[(order.UnitId, area.Min)] = c.Tick + 5 * MatchState.TickRate;
                }
                else if (!OccupiedConstructionSite(order)) continue;
                orders.ElementAt(index).Status = WorkStatus.Canceled;
            }
        }

        protected void ReleaseMine(WorkOrder order, UnitDefinitionBlob product)
        {
            var remaining = Remaining(order, product);
            Committed -= remaining;
            if (order.Status == WorkStatus.Paused) Paused -= remaining;
            IncomePending = false;
            foreach (var unit in c.Allies)
                if (work.TryGetValue(unit.Id, out var job))
                {
                    if (job.Id == order.Id) work.Remove(unit.Id);
                    else if (job.Kind == WorkKind.Construction &&
                        c.Catalog.Value.TryGetById(job.UnitId, out var other) && other.Economy.ExtractionRate > 0)
                        IncomePending = true;
                }
        }

        protected virtual float Extraction(FriendlyUnit unit)
        {
            float rate = unit.Definition.Economy.ExtractionRate;
            if (rate <= 0) return 0;
            var cell = c.Cell(unit.Pose.Position);
            for (int i = 0; i < c.Map.Value.MassDeposits.Length; i++)
                if (math.all(c.Map.Value.MassDeposits[i] == cell)) return rate;
            return 0;
        }

        protected float2 QuoteCosts(WorkOrder order, UnitDefinitionBlob product, out float time, out float remaining)
        {
            remaining = 1 - order.Progress;
            if (order.Kind == WorkKind.CoreSpecialization)
            {
                var line = builders.Find(b => b.Id == order.ProducerId);
                float3 cost = AtlasBuilding.SpecializationCost(order.Specialization, line.Definition.Identity.Tier);
                time = cost.z;
                return cost.xy;
            }
            if (WorkCosts.ForUpgrade(order.Kind, order.UpgradeTier, out var mass, out var energy, out time) ||
                order.Kind == WorkKind.BuildingUpgrade &&
                AtlasBuilding.QuoteUpgrade(order.UnitId, order.UpgradeTier, out mass, out energy, out time))
                return new float2(mass, energy);
            if (order.Kind == WorkKind.Construction && product.Identity.Faction == Faction.Atlas)
                AtlasBuilding.QuoteConstruction(ref product, order.UpgradeTier);
            float factor = 1;
            if (order.Kind == WorkKind.Repair)
            {
                var target = c.Allies.Find(u => u.Seat == c.Seat.SeatIndex && u.Id == order.TargetId);
                if (target.Id != 0) product = target.Definition;
                remaining = target.Id == 0 ? 0 : math.saturate(1 - target.Health / product.Combat.MaxHealth);
                if (c.Seat.Faction == Faction.Atlas) factor = .5f;
            }
            time = product.Combat.BuildTime;
            return new float2(product.Combat.MassCost, product.Combat.EnergyCost) * factor;
        }

        protected float2 Remaining(WorkOrder order, UnitDefinitionBlob product) =>
            QuoteCosts(order, product, out _, out float remaining) * remaining;

        internal readonly struct WorkQuote
        {
            internal readonly WorkOrder Order;
            internal readonly UnitDefinitionBlob Product;
            internal readonly bool Available;

            internal WorkQuote(WorkOrder order, UnitDefinitionBlob product, bool available)
            {
                Order = order;
                Product = product;
                Available = available;
            }
        }

        internal WorkQuote Quote(FriendlyUnit actor, UnitDefinitionBlob product, WorkKind kind = WorkKind.Production,
            uint target = 0, WorkStatus status = WorkStatus.Active, TechTier upgrade = 0,
            AtlasCoreForm specialization = AtlasCoreForm.Ordinary)
        {
            var order = new WorkOrder { Kind = kind, UnitId = product.Identity.UnitId, ProducerId = actor.Id,
                Position = actor.Pose.Position, TargetId = target, UpgradeTier = upgrade, Status = status,
                Specialization = specialization };
            bool available = !work.TryGetValue(actor.Id, out var prior) || Replace(actor, prior, product, ref order);
            return new WorkQuote(order, product, available);
        }

        internal bool CanFund(FriendlyUnit actor, UnitDefinitionBlob product, WorkKind kind = WorkKind.Production) =>
            CanFund(Quote(actor, product, kind));

        protected bool CanSubmit(in WorkQuote quote) =>
            quote.Available && !submitted.Contains(quote.Order.ProducerId) &&
            (quote.Order.Kind != WorkKind.Repair || !repairs.Contains(quote.Order.TargetId));

        internal virtual bool CanFund(in WorkQuote quote)
        {
            var order = quote.Order;
            if (!CanSubmit(quote)) return false;
            return Covers(Required(quote)) || CanRestoreIncome(order.Kind, quote.Product);
        }

        protected float2 Required(in WorkQuote quote)
        {
            var order = quote.Order;
            float2 required = Committed + Remaining(order, quote.Product);
            if (work.TryGetValue(order.ProducerId, out var prior) &&
                c.Catalog.Value.TryGetById(prior.UnitId, out var previous)) required -= Remaining(prior, previous);
            return required;
        }

        // The independently accumulated stock and progress can differ by a few
        // millionths. Stay within settlement's 1e-6 completion threshold.
        internal bool Covers(float2 required) => math.all(required <= FundingLimit + .00003f);

        internal void Reserve(in WorkQuote quote)
        {
            var order = quote.Order;
            var product = quote.Product;
            if (!c.AtlasOpening.IsSupported() && CanRestoreIncome(order.Kind, product)) ChangeWork(true);
            if (work.TryGetValue(order.ProducerId, out var prior) && c.Catalog.Value.TryGetById(prior.UnitId, out var previous))
            {
                var released = Remaining(prior, previous);
                Committed -= released;
                if (prior.Status == WorkStatus.Paused) Paused -= released;
                if (prior.Kind == WorkKind.Production && IsCombat(previous) &&
                    (prior.Id == 0 || CanDeliver(c.Allies.Find(u => u.Id == order.ProducerId), prior, previous)))
                    PendingRoles[(int)previous.Identity.Role]--;
            }
            if (order.Kind == WorkKind.Repair) repairs.Add(order.TargetId);
            work[order.ProducerId] = order;
            if (order.Kind == WorkKind.Production || order.Kind == WorkKind.Construction) Count(product, true);
            var remaining = Remaining(order, product);
            Committed += remaining;
            if (order.Status == WorkStatus.Paused) Paused += remaining;
            submitted.Add(order.ProducerId);
        }
    }
}

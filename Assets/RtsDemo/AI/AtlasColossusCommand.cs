using System.Collections.Generic;
using System.Linq;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public readonly struct AtlasColossusView
    {
        public readonly uint Tick;
        public readonly AtlasSquad Unit;
        public readonly WorkOrder? Production;
        public readonly IReadOnlyList<ushort> Products;
        public readonly float2 Available;

        internal AtlasColossusView(uint tick, AtlasSquad unit, WorkOrder? production,
            IReadOnlyList<ushort> products, float2 available)
        {
            Tick = tick;
            Unit = unit;
            Production = production;
            Products = products;
            Available = available;
        }
    }

    public interface IAtlasColossusPolicy
    {
        IReadOnlyList<AtlasColossusOrder> Headquarters(AtlasColossusView view);
    }

    // 省略某项能力就沿用现令。每条请求只指向一项能力。
    public readonly struct AtlasColossusOrder
    {
        public readonly uint Tick;
        public readonly (byte Seat, uint Leader, ulong Version) Unit;
        public readonly AtlasCommandLevel Source;
        public readonly int2? Goal;
        public readonly ushort Product;

        public AtlasColossusOrder(AtlasColossusView view, int2 goal,
            AtlasCommandLevel source = AtlasCommandLevel.Headquarters)
        {
            Tick = view.Tick;
            Unit = view.Unit.Key;
            Source = source;
            Goal = goal;
            Product = 0;
        }

        public AtlasColossusOrder(AtlasColossusView view, ushort product,
            AtlasCommandLevel source = AtlasCommandLevel.Headquarters)
        {
            Tick = view.Tick;
            Unit = view.Unit.Key;
            Source = source;
            Goal = null;
            Product = product;
        }
    }

    public sealed class AtlasColossusCommandFrame
    {
        public readonly uint Tick;
        public readonly string Selector;
        public readonly AtlasCommandResult? Rejection;
        public readonly IReadOnlyList<(AtlasColossusOrder Request, AtlasCommandResult Result,
            LandOrder March, uint OrderId, float2 Reserved, uint Member, LandOrder Before)> Receipts;
        public readonly IReadOnlyList<WorkOrder> Settled;

        internal AtlasColossusCommandFrame(uint tick, string selector,
            List<(AtlasColossusOrder, AtlasCommandResult, LandOrder, uint, float2, uint, LandOrder)> receipts,
            List<WorkOrder> settled, AtlasCommandResult? rejection = null)
        {
            Tick = tick;
            Selector = selector;
            Receipts = receipts.AsReadOnly();
            Settled = settled.AsReadOnly();
            Rejection = rejection;
        }
    }

    internal sealed class AtlasColossusBinding
    {
        internal IAtlasColossusPolicy Policy;
        internal AtlasColossusCommand Command = new();
        internal AtlasColossusCommandFrame Frame;
        AtlasSquadSnapshot snapshot;

        internal void Reset()
        {
            Command = new AtlasColossusCommand();
            snapshot = null;
            Frame = null;
        }

        internal void Run(DoctrineContext context)
        {
            if (snapshot?.Tick == context.Tick) return;
            snapshot = AtlasSquadBuilder.Build(new AtlasSquadInput(context, 12, 60), snapshot);
            Frame = Command.Decide(context, snapshot, Policy);
        }
    }

    // 每局每席一个实例，在普通母厂排产前调用。总指挥直接接收独立单位，不转交战区。
    public sealed class AtlasColossusCommand
    {
        AtlasSquadSnapshot previous;
        readonly HashSet<uint> pending = new();

        internal static Dictionary<uint, FriendlyUnit> Units(DoctrineContext context)
        {
            var units = new Dictionary<uint, FriendlyUnit>();
            foreach (var actor in context.Allies)
                if (actor.Seat == context.Seat.SeatIndex && actor.Health > 0 &&
                    AtlasColossusFactory.IsMobileFactory(actor.Definition.Identity, actor.IsSite))
                    units.Add(actor.Id, actor);
            return units;
        }

        public AtlasColossusCommandFrame Decide(DoctrineContext context, AtlasSquadSnapshot squads,
            IAtlasColossusPolicy policy)
        {
            var receipts = new List<(AtlasColossusOrder, AtlasCommandResult, LandOrder, uint, float2, uint, LandOrder)>();
            var settled = new List<WorkOrder>();
            uint tick = context.Tick;
            if (context.Colossus != null && context.Colossus.Command != this)
                return new AtlasColossusCommandFrame(tick, null, receipts, settled, AtlasCommandResult.SkippedLevel);
            if (squads.Seat != context.Seat.SeatIndex || squads.Tick != tick ||
                previous != null && (previous.Seat != squads.Seat || previous.Tick >= tick ||
                    squads.Revision != previous.Revision + 1))
                return new AtlasColossusCommandFrame(tick, null, receipts, settled,
                    previous?.Tick == tick ? AtlasCommandResult.Duplicate : AtlasCommandResult.Stale);
            previous = squads;
            var commands = new DoctrineCommands(context, this);

            var units = Units(context);

            var active = new Dictionary<uint, WorkOrder>();
            var live = new HashSet<uint>();
            foreach (var job in context.Manager.GetBuffer<WorkOrder>(context.Match, true))
            {
                if (job.SeatIndex != squads.Seat) continue;
                if (job.Status > WorkStatus.Paused)
                {
                    if (pending.Remove(job.Id)) settled.Add(job);
                    continue;
                }
                live.Add(job.Id);
                if (job.Kind != WorkKind.Production || !units.TryGetValue(job.ProducerId, out var producer)) continue;
                if (!active.TryGetValue(producer.Id, out var prior) ||
                    !prior.HasInvestment && (job.HasInvestment || context.Assignment(producer).OrderId == job.Id))
                    active[producer.Id] = job;
                if (!context.Large && context.Colossus == null) context.Budget.IncludeColossusOrder(producer, job);
            }

            var queued = new HashSet<uint>();
            foreach (var command in context.Manager.GetBuffer<FactoryRetoolCommand>(context.Match, true))
                if (units.ContainsKey(command.FactorySimId)) queued.Add(command.FactorySimId);

            foreach (var squad in squads.Independent)
            {
                if (!units.TryGetValue(squad.Key.Leader, out var actor)) continue;
                bool busy = active.TryGetValue(actor.Id, out var job);
                // 巨像没有工程算力，常规工程指派索引会略过它。只把仍有效的其他任务算作占用。
                var assignment = context.Assignment(actor);
                bool occupied = assignment.WreckId != 0 ||
                    live.Contains(assignment.OrderId) && assignment.OrderId != job.Id;
                var products = new List<ushort>();
                if (!occupied && !busy && !queued.Contains(actor.Id) && !context.Large)
                {
                    ref var catalog = ref context.Catalog.Value;
                    for (int i = 0; i < catalog.Count; i++)
                    {
                        var product = catalog.GetByIndex(i);
                        if (AtlasColossusFactory.CanStart(ref context.Map.Value, actor.Definition, actor.Pose, product))
                            products.Add(product.Identity.UnitId);
                    }
                }

                var view = new AtlasColossusView(tick, squad, busy ? job : null, products.AsReadOnly(),
                    context.Large ? default : context.Budget.Available);
                uint productionId = job.Id;
                bool marched = false, produced = false;
                foreach (var request in policy.Headquarters(view))
                {
                    var before = context.Large ? default : context.Budget.Committed;
                    var march = context.Manager.GetComponentData<LandOrder>(actor.Entity);
                    AtlasCommandResult result;
                    if (request.Source != AtlasCommandLevel.Headquarters)
                        result = AtlasCommandResult.SkippedLevel;
                    else if (request.Tick != tick || request.Unit != squad.Key)
                        result = AtlasCommandResult.Stale;
                    else if (request.Goal.HasValue ? marched : produced)
                        result = AtlasCommandResult.Duplicate;
                    else if (request.Goal.HasValue)
                    {
                        marched = true;
                        result = occupied ? AtlasCommandResult.Unavailable :
                            Move(context, commands, actor, squad, request.Goal.Value);
                    }
                    else
                    {
                        produced = true;
                        result = Produce(context, commands, actor, view, request.Product);
                        if (result == AtlasCommandResult.Changed) productionId = context.Assignment(actor).OrderId;
                    }
                    receipts.Add((request, result, context.Manager.GetComponentData<LandOrder>(actor.Entity),
                        productionId, context.Large ? default : context.Budget.Committed - before, actor.Id, march));
                }
            }
            return new AtlasColossusCommandFrame(tick, policy.GetType().FullName, receipts, settled);
        }

        static AtlasCommandResult Move(DoctrineContext c, DoctrineCommands commands, FriendlyUnit actor,
            AtlasSquad squad, int2 goal)
        {
            if (!c.Manager.GetComponentData<LandOrder>(actor.Entity).Equals(squad.Order))
                return AtlasCommandResult.Stale;
            if (math.any(goal < 0) || math.any(goal >= c.Map.Value.Size) ||
                !c.Routes.SquadTravel(c, actor, goal, float.PositiveInfinity, out _))
                return AtlasCommandResult.InvalidTarget;
            if (!commands.MoveIfChanged(actor, goal, AiObjectiveKind.Contest, null))
                return AtlasCommandResult.Unchanged;
            if (squad.Order.AttackGround)
            {
                var march = c.Manager.GetComponentData<LandOrder>(actor.Entity);
                march.AttackGround = true;
                march.GroundPosition = squad.Order.GroundPosition;
                c.Manager.SetComponentData(actor.Entity, march);
            }
            return AtlasCommandResult.Changed;
        }

        AtlasCommandResult Produce(DoctrineContext c, DoctrineCommands commands, FriendlyUnit actor,
            AtlasColossusView view, ushort id)
        {
            if (!AtlasColossusFactory.CanProduce(id)) return AtlasCommandResult.InvalidTarget;
            if (!view.Products.Contains(id)) return AtlasCommandResult.Unavailable;
            c.Catalog.Value.TryGetById(id, out var product);
            var cost = new float2(product.Combat.MassCost, product.Combat.EnergyCost);
            float progress = AtlasColossusFactory.BaseBuildPower / product.Combat.BuildTime / MatchState.TickRate;
            if (math.any(cost * math.min(1f, progress) > c.Budget.Available + .00003f))
                return AtlasCommandResult.ExecutionRejected;

            uint previousOrder = c.Assignment(actor).OrderId;
            commands.Work(actor, WorkKind.Production, product,
                AtlasColossusFactory.BayExit(actor.Pose, product.ChassisRadius));
            uint order = c.Assignment(actor).OrderId;
            if (order == 0 || order == previousOrder) return AtlasCommandResult.ExecutionRejected;
            pending.Add(order);
            return AtlasCommandResult.Changed;
        }
    }

    internal abstract partial class SeatBudget
    {
        // 巨像没有工程算力，常规预算只在协助者指派到此单时才会计入它。
        internal void IncludeColossusOrder(FriendlyUnit actor, WorkOrder job)
        {
            if ((!work.TryGetValue(actor.Id, out var prior) || !prior.HasInvestment) &&
                (job.HasInvestment || c.Assignment(actor).OrderId == job.Id))
                work[actor.Id] = job;
            if (!countedOrders.Add(job.Id)) return;
            c.Catalog.Value.TryGetById(job.UnitId, out var product);
            if (CanDeliver(actor, job, product)) Count(product, true);
            var remaining = Remaining(job, product);
            Committed += remaining;
            if (job.Status == WorkStatus.Paused) Paused += remaining;
        }

        // 车内转产在下一次结算时直接替换原单。Reserve 会先释放原单尚未支付的部分。
        internal void ReserveColossusSwitch(FriendlyUnit actor, FactoryRetoolCommand command)
        {
            if (command.NewOrderId == 0 || command.UpgradeBaseTier != 0 ||
                command.TargetModule is not (FactoryModuleKind.None or FactoryModuleKind.Land) ||
                !math.all(math.isfinite(command.ExitPosition)) ||
                !c.Catalog.Value.TryGetById(command.TargetUnitId, out var target) ||
                !AtlasColossusFactory.CanStart(ref c.Map.Value, actor.Definition, actor.Pose, target)) return;
            work.TryGetValue(actor.Id, out var prior);
            if (prior.Progress >= 1) return;
            var next = Quote(actor, target).Order;
            next.Id = command.NewOrderId;
            next.Status = prior.Status;
            next.Progress = UniversalFactoryMath.QuoteRetool(prior, target, c.Observation.Economy.UsesEnergy).Progress;
            var quote = new WorkQuote(next, target, true);
            if (CanSubmit(quote) && countedOrders.Add(next.Id)) Reserve(quote);
        }
    }
}

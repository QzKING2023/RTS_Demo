using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public static class AtlasRotation
    {
        // 每行从左到右生产，重复项代表配比。换挂件或升阶后从新行首项开始。
        static readonly ushort[][] LandT1 =
        {
            new ushort[] { 111, 113, 111, 124, 111, 123 },
            new ushort[] { 111, 123, 111, 113, 123, 124 },
            new ushort[] { 111, 111, 113, 111, 123, 124 },
            new ushort[] { 113, 111, 124, 111, 123, 111 }
        };

        static readonly ushort[][] LandT2 =
        {
            new ushort[] { 102, 115, 102, 116 },
            new ushort[] { 102, 102, 115, 116, 115 }
        };

        static readonly ushort[][] LandT3 =
        {
            new ushort[] { 118, 125, 118, 127, 118, 126 },
            new ushort[] { 118, 126, 118, 125, 126, 127 }
        };

        static readonly ushort[][] Air =
        {
            new ushort[] { 128, 105, 128, 130 },
            new ushort[] { 131, 132, 131, 135 },
            new ushort[] { 137, 138, 137, 140 }
        };

        static readonly ushort[][] Naval =
        {
            new ushort[] { 114 },
            new ushort[] { 117, 104, 117 },
            new ushort[] { 142, 120, 142, 119, 142, 144 }
        };

        internal static bool TryIdleLine(DoctrineContext c, FriendlyUnit factory, bool needEngineer,
            AtlasProductionBinding binding, out UniversalFactoryState line, out ushort[] cycle)
        {
            line = default;
            cycle = null;
            if (!AtlasFactoryPolicy.Deployed(c, factory)) return false;
            if (!needEngineer && c.Observation.Influence.PendingFactoryUpgrade == factory.Id)
            {
                binding?.Record(c.Tick, AtlasProductionStatus.UpgradePending);
                return false;
            }
            line = c.Factory(factory);
            var commands = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match);
            foreach (var pending in commands)
                if (pending.FactorySimId == factory.Id)
                {
                    binding?.Record(c.Tick, pending.UpgradeBaseTier != 0 ? AtlasProductionStatus.UpgradePending
                        : AtlasProductionStatus.CommandPending);
                    return false;
                }
            if (line.Retooling)
            {
                binding?.Record(c.Tick, AtlasProductionStatus.Retooling);
                return false;
            }
            if (line.BaseTier < TechTier.T1 || line.BaseTier > TechTier.T3) return false;
            int tier = (int)line.BaseTier - 1;
            cycle = line.ActiveModule switch
            {
                FactoryModuleKind.Land => line.BaseTier switch
                {
                    TechTier.T1 => LandT1[c.AtlasProfile.LandT1Pattern],
                    TechTier.T2 => LandT2[c.AtlasProfile.LandT2Pattern],
                    _ => LandT3[c.AtlasProfile.LandT3Pattern]
                },
                FactoryModuleKind.Air => Air[tier],
                FactoryModuleKind.Naval => Naval[tier],
                _ => null
            };
            if (cycle == null) return false;
            // 暂时解除指派的订单仍占用产线，尤其是已付清但尚未出厂的成品。
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
            c.Orders.Refresh(orders);
            foreach (int index in c.Orders.Active)
            {
                var order = orders[index];
                if (order.SeatIndex != factory.Seat || order.ProducerId != factory.Id ||
                    !order.IsAtlasLineWork || order.Status > WorkStatus.Paused) continue;
                Observe(c, factory, line, cycle, order, default);
                binding?.Record(c.Tick, AtlasProductionStatus.Occupied);
                return false;
            }
            if (line.ActiveOrderId != 0 || DoctrinePlanning.Active(c, factory, out _))
            {
                binding?.Record(c.Tick, AtlasProductionStatus.Occupied);
                return false;
            }
            return true;
        }

        public static bool TryProduce(DoctrineContext c, FriendlyUnit factory, bool needEngineer, ushort forcedEngineerId = 0)
        {
            using var decision = DecisionProbe.Measure(DecisionModule.RotationProduct);
            var stats = decision.counter;
            needEngineer |= forcedEngineerId != 0;
            var binding = !needEngineer && c.Production?.FactoryId == factory.Id ? c.Production : null;
            if (!TryIdleLine(c, factory, needEngineer, c.ProductionDue ? binding : null, out var line, out var cycle))
                return false;
            if (binding != null && factory.Definition.Identity.UnitId == 108 &&
                factory.Definition.Identity.Tier == TechTier.T1 && line.BaseTier == TechTier.T1 &&
                line.ActiveModule == FactoryModuleKind.Land)
                return c.ProductionDue && ChooseProduction(c, factory, line, binding);
            if (c.EconomyDecision != null) return false;

            if (!needEngineer && AtlasTechnology.ShouldThrottleProduction(c))
            {
                if (c.Observation.Economy.MassStored < 80) return false;
                var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
                foreach (int index in c.Orders.Active)
                {
                    var job = orders[index];
                    if (job.SeatIndex == factory.Seat && job.Kind == WorkKind.Production &&
                        job.Status == WorkStatus.Active && job.ProducerId != factory.Id &&
                        c.Allies.Exists(u => u.Id == job.ProducerId && AtlasFactoryPolicy.Deployed(c, u))) return false;
                }
                foreach (var pending in c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true))
                    if (pending.TargetUnitId != 0 &&
                        c.Allies.Exists(u => u.Id == pending.FactorySimId && AtlasFactoryPolicy.Deployed(c, u))) return false;
            }

            var positions = c.Observation.Influence.FactoryRotation;
            positions.TryGetValue(factory.Id, out var cursor);
            int start = cursor.cycle == cycle ? cursor.next : 0;
            for (int offset = 0; offset < cycle.Length; offset++)
            {
                int index = (start + offset) % cycle.Length;
                ushort id = forcedEngineerId != 0 ? forcedEngineerId : !needEngineer ? cycle[index] :
                    (ushort)(line.BaseTier == TechTier.T3 ? 169 : line.BaseTier == TechTier.T2 ? 168 : 106);
                stats?.Candidate();
                bool found = c.Catalog.Value.TryGetById(id, out var product);
                if (!found || !AtlasFactoryPolicy.CanLaunch(c, factory, product))
                {
                    stats?.Reject(found ? DecisionReject.CannotLaunch : DecisionReject.MissingProduct);
                    if (needEngineer) return false;
                    continue;
                }
                if (!DoctrinePlanning.Site(c, factory, product, out var rally)) rally = factory.Pose.Position;
                c.Commands.Retool(factory, product, rally);
                Observe(c, factory, line, cycle, default, product);
                if (!needEngineer)
                {
                    int next = (index + 1) % cycle.Length;
                    positions[factory.Id] = (cycle, next);
                }
                return true;
            }
            return false;
        }

        internal static List<ushort> Products(DoctrineContext c, FriendlyUnit factory,
            UniversalFactoryState line, bool includeEngineers)
        {
            var ids = new List<ushort>();
            ref var catalog = ref c.Catalog.Value;
            for (int i = 0; i < catalog.Count; i++)
            {
                var product = catalog.GetByIndex(i);
                var id = product.Identity;
                if (id.Faction == Faction.Atlas && id.Tier == line.BaseTier &&
                    (AtlasBuilding.IsEngineer(id.UnitId) ? includeEngineers : SeatBudget.IsCombat(product) &&
                        UniversalFactoryMath.ModuleMatchesDomain(line.ActiveModule, id.Domain)) &&
                    AtlasFactoryPolicy.CanLaunch(c, factory, product) && !ids.Contains(id.UnitId))
                    ids.Add(id.UnitId);
            }
            ids.Sort();
            return ids;
        }

        static bool ChooseProduction(DoctrineContext c, FriendlyUnit factory, UniversalFactoryState line,
            AtlasProductionBinding binding)
        {
            var ids = Products(c, factory, line, false);
            if (ids.Count == 0)
            {
                binding.Record(c.Tick, AtlasProductionStatus.NoCandidates);
                return false;
            }
            var candidates = ids.ToArray();
            var view = new AtlasProductionView(c.Observation.Economy, line, candidates);
            var before = c.Budget.Committed;
            ushort selected = binding.Policy.Choose(in view);
            uint orderId = 0;
            var status = selected == 0 ? AtlasProductionStatus.Waiting :
                !ids.Contains(selected) ? AtlasProductionStatus.Rejected :
                TryIssueSelected(c, factory, selected, out orderId) ? AtlasProductionStatus.Submitted :
                AtlasProductionStatus.SubmissionFailed;
            binding.Record(c.Tick, status, view.Candidates, selected, orderId, c.Budget.Committed - before);
            if (status != AtlasProductionStatus.Submitted) return false;
            c.Catalog.Value.TryGetById(selected, out var productChosen);
            Observe(c, factory, line, candidates, default, productChosen);
            return true;
        }

        internal static bool TryIssueSelected(DoctrineContext c, FriendlyUnit factory, ushort productId, out uint orderId)
        {
            orderId = 0;
            if (!c.Catalog.Value.TryGetById(productId, out var product)) return false;
            return TryIssueSelected(c, factory, product, out orderId);
        }

        internal static bool TryIssueSelected(DoctrineContext c, FriendlyUnit factory, UnitDefinitionBlob product,
            out uint orderId, SeatBudget.WorkQuote? replacement = null)
        {
            orderId = 0;
            if (!DoctrinePlanning.Site(c, factory, product, out var rally)) rally = factory.Pose.Position;
            int start = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true).Length;
            c.Commands.Retool(factory, product, rally, 0, false, replacement);
            var commands = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match, true);
            if (commands.Length != start + 1) return false;
            var added = commands[start];
            if (added.FactorySimId != factory.Id || added.TargetUnitId != product.Identity.UnitId) return false;
            orderId = added.NewOrderId;
            return true;
        }

        internal static void Observe(DoctrineContext c, FriendlyUnit factory, UniversalFactoryState line,
            ushort[] cycle, WorkOrder current, UnitDefinitionBlob product)
        {
            if (!c.Manager.HasBuffer<AtlasFactoryDecision>(c.Match)) return;
            var options = c.Manager.GetBuffer<AtlasFactoryOption>(c.Match);
            var commands = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match);
            bool busy = current.Id != 0;
            var choice = busy ? new AtlasFactoryOption { Action = AtlasFactoryAction.Keep, Product = current.UnitId,
                Module = line.ActiveModule, Position = current.Position } : Option(product);
            if (!busy) choice.Position = commands[commands.Length - 1].ExitPosition;
            int start = options.Length;
            options.Add(choice);
            for (int i = 0; i < cycle.Length; i++)
            {
                ushort id = cycle[i];
                if (id == choice.Product || System.Array.IndexOf(cycle, id) != i ||
                    !c.Catalog.Value.TryGetById(id, out var other) || !AtlasFactoryPolicy.CanLaunch(c, factory, other))
                    continue;
                var alternative = Option(other);
                alternative.Ordinal = options.Length - start;
                alternative.Preference = AtlasFactoryPreference.Deferred;
                options.Add(alternative);
            }
            c.Manager.GetBuffer<AtlasFactoryDecision>(c.Match).Add(new AtlasFactoryDecision
            {
                Factory = factory.Id, Seat = factory.Seat, Tick = c.Tick, Module = line.ActiveModule,
                Tier = line.BaseTier, Choice = choice, Start = start, CandidateCount = options.Length - start,
                CurrentOrder = current.Id, Task = busy ? AtlasFactoryTask.Occupied : AtlasFactoryTask.Policy,
                CommandIndex = busy ? -1 : commands.Length - 1, Command = busy ? default : commands[commands.Length - 1]
            });

            AtlasFactoryOption Option(UnitDefinitionBlob unit) => new()
            {
                Action = AtlasFactoryAction.Produce, Product = unit.Identity.UnitId, Tier = unit.Identity.Tier,
                Module = line.ActiveModule, Work = unit.Combat.BuildTime,
                Cost = new float2(unit.Combat.MassCost, unit.Combat.EnergyCost)
            };
        }
    }
}

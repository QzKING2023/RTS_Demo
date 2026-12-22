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

        public static bool TryProduce(DoctrineContext c, FriendlyUnit factory, bool needEngineer, ushort forcedEngineerId = 0)
        {
            if (!AtlasFactoryPolicy.Deployed(c, factory)) return false;
            needEngineer |= forcedEngineerId != 0;
            if (!needEngineer && c.Observation.Influence.PendingFactoryUpgrade == factory.Id) return false;
            var line = c.Factory(factory);
            var commands = c.Manager.GetBuffer<FactoryRetoolCommand>(c.Match);
            foreach (var pending in commands)
                if (pending.FactorySimId == factory.Id) return false;
            if (line.Retooling || line.BaseTier < TechTier.T1 || line.BaseTier > TechTier.T3) return false;
            int tier = (int)line.BaseTier - 1;
            var cycle = line.ActiveModule switch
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
            var positions = c.Observation.Influence.FactoryRotation;
            positions.TryGetValue(factory.Id, out var cursor);
            // 暂时解除指派的订单仍占用产线，尤其是已付清但尚未出厂的成品。
            var orders = c.Manager.GetBuffer<WorkOrder>(c.Match, true);
            c.Orders.Refresh(orders);
            foreach (int index in c.Orders.Active)
            {
                var order = orders[index];
                if (order.SeatIndex != factory.Seat || order.ProducerId != factory.Id ||
                    !order.IsAtlasLineWork || order.Status > WorkStatus.Paused) continue;
                Observe(c, factory, line, cycle, order, default);
                return false;
            }
            if (line.ActiveOrderId != 0 || DoctrinePlanning.Active(c, factory, out _)) return false;

            if (!needEngineer && AtlasTechnology.ShouldThrottleProduction(c))
            {
                if (c.Observation.Economy.MassStored < 80) return false;
                foreach (int index in c.Orders.Active)
                {
                    var job = orders[index];
                    if (job.SeatIndex == factory.Seat && job.Kind == WorkKind.Production &&
                        job.Status == WorkStatus.Active && job.ProducerId != factory.Id &&
                        c.Allies.Exists(u => u.Id == job.ProducerId && AtlasFactoryPolicy.Deployed(c, u))) return false;
                }
                foreach (var pending in commands)
                    if (pending.TargetUnitId != 0 &&
                        c.Allies.Exists(u => u.Id == pending.FactorySimId && AtlasFactoryPolicy.Deployed(c, u))) return false;
            }

            int start = cursor.cycle == cycle ? cursor.next : 0;
            for (int offset = 0; offset < cycle.Length; offset++)
            {
                int index = (start + offset) % cycle.Length;
                ushort id = forcedEngineerId != 0 ? forcedEngineerId : !needEngineer ? cycle[index] :
                    (ushort)(line.BaseTier == TechTier.T3 ? 169 : line.BaseTier == TechTier.T2 ? 168 : 106);
                if (!c.Catalog.Value.TryGetById(id, out var product) || !AtlasFactoryPolicy.CanLaunch(c, factory, product))
                {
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

        // 仅在观战诊断开启时列出同挂件备选。忙时仅展示后续轮转兵种，始终保留原单。
        static void Observe(DoctrineContext c, FriendlyUnit factory, UniversalFactoryState line,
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

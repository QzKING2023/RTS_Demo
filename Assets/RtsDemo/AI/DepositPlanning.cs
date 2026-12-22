using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    internal static class DepositPlanning
    {
        // A builder needs a route to a working position, not to the extractor's footprint.
        internal static bool Select(DoctrineContext c, FriendlyUnit builder, ushort extractor, bool mobile,
            out int2 deposit, out int2? approach, System.Func<DoctrineContext, float2, bool> anchored = null)
        {
            deposit = default;
            approach = null;
            if (c.Budget.IncomePending || !c.Catalog.Value.TryGetById(extractor, out var product)) return false;
            // 阿特拉斯先找可施工位置，再判断库存能否支撑开矿。
            if (!c.AtlasOpening.IsSupported() && !c.Budget.CanFund(builder, product, WorkKind.Construction)) return false;
            foreach (var cell in c.Observation.Deposits)
            {
                var site = c.Center(cell);
                if (anchored != null && !anchored(c, site) || !c.Free(product, site, ignoreActor:builder.Id)) continue;
                if (CanWork(c, builder, product, site, builder.Pose.Position))
                {
                    deposit = cell;
                    return true;
                }
                if (!mobile || builder.Definition.Combat.MoveSpeed <= 0) continue;
                int radius = (int)math.floor(builder.Definition.Economy.WorkRange / c.Map.Value.CellSize);
                float best = float.PositiveInfinity;
                for (int y = -radius; y <= radius; y++)
                for (int x = -radius; x <= radius; x++)
                {
                    var stance = cell + new int2(x,y);
                    var position = c.Center(stance);
                    float distance = math.distancesq(position, builder.Pose.Position);
                    if (distance >= best || !CanWork(c, builder, product, site, position) ||
                        !c.Free(builder.Definition, position, ignoreActor:builder.Id) ||
                        math.any(DoctrinePlanning.ReachableGoal(c, builder, stance) != stance)) continue;
                    approach = stance;
                    best = distance;
                }
                if (!approach.HasValue) continue;
                deposit = cell;
                return true;
            }
            return false;
        }

        internal static bool Travel(DoctrineContext c, FriendlyUnit builder, ushort extractor, int2 cell, int2? stance)
        {
            c.Movement.TryGetValue(builder.Id, out var progress);
            if (!stance.HasValue)
            {
                if (progress.ToDeposit)
                {
                    progress.ToDeposit = false;
                    c.Movement[builder.Id] = progress;
                    c.Commands.Move(builder, c.Cell(builder.Pose.Position), AiObjectiveKind.Defend);
                }
                return false;
            }
            // Hold the cost and site for this decision only. Revalidate before paying or travelling again.
            if (!c.Catalog.Value.TryGetById(extractor, out var product)) return false;
            c.Budget.Reserve(c.Budget.Quote(builder, product, WorkKind.Construction));
            c.ReserveSite(product, c.Center(cell));
            progress.ToDeposit = true;
            c.Movement[builder.Id] = progress;
            c.Commands.Move(builder, stance.Value, AiObjectiveKind.Contest, c.Center(stance.Value));
            return true;
        }

        internal static bool CanWork(DoctrineContext c, FriendlyUnit builder, UnitDefinitionBlob product, float2 site, float2 position)
        {
            float range = builder.Definition.Economy.WorkRange;
            float distance = math.distancesq(site, position);
            if (distance > range * range) return false;
            if (c.AtlasOpening.IsSupported())
            {
                float size = c.Map.Value.CellSize;
                return !BuildingGrid.At(product.Identity.UnitId, site, size).Intersects(position,
                    builder.Definition.ChassisRadius, size);
            }
            float separation = builder.Definition.ChassisRadius + product.ChassisRadius;
            return distance >= separation * separation;
        }
    }
}

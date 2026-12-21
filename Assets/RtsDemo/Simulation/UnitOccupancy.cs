using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    // An already placed body. Supports committed poses as well as proposed exits.
    public readonly struct UnitOccupancy
    {
        public readonly UnitPose Pose;
        public readonly float Radius;
        public readonly CombatDomain Domain;
        public readonly bool ReservesLowAir;
        readonly bool walksOnSeabed;
        readonly int buildingSide;
        readonly UnitSpace space;
        readonly FlightProfile flight;

        public UnitOccupancy(in UnitDefinitionBlob def, in UnitSite site)
            : this(def, new UnitPose { Position = site.Center.xz, Elevation = site.Center.y }) { }

        public UnitOccupancy(in UnitDefinitionBlob def, UnitPose pose)
        {
            Pose = pose;
            Radius = def.ChassisRadius;
            Domain = def.Identity.Domain;
            walksOnSeabed = def.Identity.WalksOnSeabed;
            ReservesLowAir = def.ReservesLowAir;
            buildingSide = def.Identity.Faction == Faction.Atlas && def.Identity.IsStructure && Domain != CombatDomain.Air
                ? BuildingGrid.Side(def.Identity.UnitId) : 0;
            space = def.Space;
            flight = def.Flight;
        }

        // Different bands reserve the space outside both bodies. Contact at the
        // exact boundary is legal. Band order stays fixed even on high terrain.
        public bool VerticallySeparated(in UnitOccupancy other)
        {
            if (CheckVerticalOverlap(other)) return AboveLimit <= other.BelowLimit || other.AboveLimit <= BelowLimit;
            if (Domain is not (CombatDomain.Air or CombatDomain.Submerged) ||
                space.Band == other.space.Band) return false;
            bool lower = space.Band is HeightBand.LowAir or HeightBand.Deep;
            return lower ? AboveLimit <= other.BelowLimit : other.AboveLimit <= BelowLimit;
        }

        // 海床机甲即使进入深水仍算浅潜。交会时比较真实高度，不能按探测所属层放行或阻挡。
        bool CheckVerticalOverlap(in UnitOccupancy other) =>
            walksOnSeabed || other.walksOnSeabed ||
            Domain != other.Domain && (Domain is CombatDomain.Air or CombatDomain.Submerged ||
                other.Domain is CombatDomain.Air or CombatDomain.Submerged);

        // 巨像工地和成品都按圆形底盘判定。无论谁移动，都要比较两端的实际高度和净空。
        float ElevationAt(ref MapBlueprintBlob map, float2 position)
        {
            if (math.all(position == Pose.Position)) return Pose.Elevation;
            if (Domain == CombatDomain.Air)
                return space.Band == HeightBand.LowAir
                    ? FlightPlacement.LowCenterY(ref map, flight, position) : Pose.Elevation;
            if (Domain == CombatDomain.SeaSurface || Domain == CombatDomain.Submerged && !walksOnSeabed ||
                !MapQuery.TryGetSurfaceHeight(ref map, position, out float terrain))
                return Pose.Elevation;
            return terrain + space.HalfHeight;
        }

        float AboveLimit => Pose.TopY(space) + space.ClearanceAbove;
        float BelowLimit => Pose.BottomY(space) - space.ClearanceBelow;

        // Swept disks touch at entry. A tangent on its own leaves space to pass.
        public bool Sweep(ref MapBlueprintBlob map, float2 destination, in UnitOccupancy other, out float2 blockedAt) =>
            Sweep(ref map, destination, other, other.Pose.Position, out blockedAt);

        internal bool Sweep(ref MapBlueprintBlob map, float2 destination, in UnitOccupancy other,
            float2 otherStart, out float2 blockedAt)
        {
            blockedAt = default;
            bool crossDomain = CheckVerticalOverlap(other);
            if (!DomainMovement.SharesMovementPlane(Domain, other.Domain) && !crossDomain) return false;
            if (crossDomain && !(other.ReservesLowAir && space.Band == HeightBand.LowAir))
            {
                float rise = ElevationAt(ref map, destination) - Pose.Elevation;
                float otherRise = other.ElevationAt(ref map, otherStart) - other.Pose.Elevation;
                if (other.AboveLimit + math.max(0, otherRise) <= BelowLimit + math.min(0, rise) ||
                    other.BelowLimit + math.min(0, otherRise) >= AboveLimit + math.max(0, rise)) return false;
            }
            if (other.buildingSide > 0)
            {
                float half = other.buildingSide * map.CellSize / 6f;
                float2 low = other.Pose.Position - half, high = other.Pose.Position + half;
                float2 normal = Pose.Position - math.clamp(Pose.Position, low, high);
                if (math.lengthsq(normal) <= Radius * Radius &&
                    math.dot(normal, destination - Pose.Position) >= 0) return false;
                float contact = new FootprintSweep(Pose.Position, destination, Radius).Entry(low, high);
                if (contact >= 1) return false;
                blockedAt = math.lerp(Pose.Position, destination, contact);
                return true;
            }
            float2 delta = (destination - Pose.Position) - (other.Pose.Position - otherStart);
            float2 offset = otherStart - Pose.Position;
            float lengthSq = math.lengthsq(delta), radius = Radius + other.Radius;
            float enter = 0, exit = 1;
            if (lengthSq > 0)
            {
                float t = math.dot(offset, delta) / lengthSq;
                float gap = radius * radius - math.lengthsq(offset - t * delta);
                if (gap <= 0) return false;
                float span = math.sqrt(gap / lengthSq);
                enter = math.max(0, t - span);
                exit = math.min(1, t + span);
                if (enter >= exit) return false;
                // Existing same-plane overlaps may separate.
                if (t <= 0 && (crossDomain ? !VerticallySeparated(other) :
                    space.Band == other.space.Band || Domain != CombatDomain.Air)) return false;
            }
            else if (math.lengthsq(offset) >= radius * radius) return false;

            if (Domain == CombatDomain.Air && other.Domain == CombatDomain.Air && space.Band != other.space.Band)
            {
                bool selfLow = space.Band == HeightBand.LowAir;
                var low = selfLow ? this : other;
                var high = selfLow ? other : this;
                float ceiling = high.BelowLimit - low.space.ClearanceAbove - low.space.HalfHeight - low.flight.LowOffset;
                enter = FlightPlacement.FirstAbove(ref map, selfLow ? Pose.Position : otherStart,
                    selfLow ? destination : other.Pose.Position,
                    low.flight.MaxSlope, ceiling, enter, exit);
                if (!math.isfinite(enter)) return false;
            }
            else if (!crossDomain && VerticallySeparated(other)) return false;
            blockedAt = math.lerp(Pose.Position, destination, enter);
            return true;
        }

        public bool Conflicts(in UnitOccupancy other, float cellSize = 4f)
        {
            if (buildingSide > 0 || other.buildingSide > 0)
            {
                var building = buildingSide > 0 ? this : other;
                var body = buildingSide > 0 ? other : this;
                float2 distance = math.abs(building.Pose.Position - body.Pose.Position);
                if (body.buildingSide > 0)
                    return math.all(distance < (building.buildingSide + body.buildingSide) * cellSize / 6f - .0001f);
                if (!(building.ReservesLowAir && body.space.Band == HeightBand.LowAir) &&
                    !DomainMovement.SharesMovementPlane(building.Domain, body.Domain) &&
                    (building.AboveLimit <= body.BelowLimit || body.AboveLimit <= building.BelowLimit)) return false;
                float2 gap = math.max(0f, distance - building.buildingSide * cellSize / 6f);
                return math.lengthsq(gap) < body.Radius * body.Radius;
            }
            float radius = Radius + other.Radius;
            return (DomainMovement.SharesMovementPlane(Domain, other.Domain) || CheckVerticalOverlap(other)) &&
                math.distancesq(Pose.Position, other.Pose.Position) < radius * radius && !VerticallySeparated(other);
        }
    }
}

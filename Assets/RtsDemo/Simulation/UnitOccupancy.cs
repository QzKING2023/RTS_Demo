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
        readonly UnitSpace space;
        readonly FlightProfile flight;

        public UnitOccupancy(in UnitDefinitionBlob def, in UnitSite site)
            : this(def, new UnitPose { Position = site.Center.xz, Elevation = site.Center.y }) { }

        public UnitOccupancy(in UnitDefinitionBlob def, UnitPose pose)
        {
            Pose = pose;
            Radius = def.ChassisRadius;
            Domain = def.Identity.Domain;
            space = def.Space;
            flight = def.Flight;
        }

        // Different bands reserve the space outside both bodies. Contact at the
        // exact boundary is legal. Band order stays fixed even on high terrain.
        public bool VerticallySeparated(in UnitOccupancy other)
        {
            if (Domain is not (CombatDomain.Air or CombatDomain.Submerged) ||
                space.Band == other.space.Band) return false;
            bool lower = space.Band is HeightBand.LowAir or HeightBand.Deep;
            return lower ? AboveLimit <= other.BelowLimit : other.AboveLimit <= BelowLimit;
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
            if (!DomainMovement.SharesMovementPlane(Domain, other.Domain)) return false;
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
                if (t <= 0 && (space.Band == other.space.Band || Domain != CombatDomain.Air)) return false;
            }
            else if (math.lengthsq(offset) >= radius * radius) return false;

            if (Domain == CombatDomain.Air && space.Band != other.space.Band)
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
            else if (VerticallySeparated(other)) return false;
            blockedAt = math.lerp(Pose.Position, destination, enter);
            return true;
        }

        public bool Conflicts(in UnitOccupancy other)
        {
            float radius = Radius + other.Radius;
            return DomainMovement.SharesMovementPlane(Domain, other.Domain) &&
                math.distancesq(Pose.Position, other.Pose.Position) < radius * radius && !VerticallySeparated(other);
        }
    }
}

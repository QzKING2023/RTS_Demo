using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum AtlasTacticalTask : byte
    {
        None, Defend, Scout, Investigate, Assemble, Hold, Advance, Regroup, ScoutRoute, Flank, Patrol, Support
    }

    public enum AtlasTacticalReason : byte
    {
        None, HomeThreat, MineThreat, Search, OpticalContact, AnonymousSignal, LastSeen, NoContact,
        WaitingForForce, WaitingForArrival, Ready, LostContact, InsufficientSupport, Repelled, Stalled,
        RouteUnconfirmed, RouteBlocked, RouteRisk, RouteConfirmed, Unreachable, Incompatible, TooLate,
        Covered, NoThreat, Released, ClearingPassage, WatchMine, OtherFront, ConfirmSight, CoreInRange,
        Intercepted, ResponderEliminated, RequesterEliminated, Expired, SiteLost, FactoryThreat, HomeGuard,
        MatchFinished, DivertTraffic, ReinforceFront, SearchSurvivors, PatrolCore,
        ColossusAdvance, EscortColossus, AwaitEscort, PursueStronghold
    }

    // Signals and historical observations deliberately carry no entity key.
    [InternalBufferCapacity(0)]
    public struct AtlasTacticalObservation : IBufferElementData
    {
        public byte Seat;
        public uint Tick, ObservedTick;
        public IntelMask Mask;
        public float2 Position, Velocity;
        public bool History;
        public ushort UnitId;
        public float Health, Elevation;
        internal OpticalUnit Optical;

        internal static AtlasTacticalObservation From(DoctrineContext c, Contact contact)
        {
            var observed = new AtlasTacticalObservation
            {
                Seat = c.Seat.SeatIndex, Tick = c.Tick, ObservedTick = c.Tick - 1,
                Mask = contact.Echo.Mask, Position = contact.Echo.Position, Velocity = contact.Echo.Velocity
            };
            if ((observed.Mask & IntelMask.Optical) != 0)
            {
                observed.Optical = contact.Optical;
                observed.UnitId = contact.Optical.Identity.UnitId;
                observed.Health = contact.Health;
                observed.Elevation = contact.Elevation;
            }
            return observed;
        }

        internal readonly bool StationaryCore(DoctrineContext c) => TryCore(c, out _);

        internal readonly bool TryTarget(DoctrineContext c, out UnitDefinitionBlob target)
        {
            target = default;
            if (History || ObservedTick != c.Tick - 1 || (Mask & IntelMask.Optical) == 0 ||
                Health <= 0 || Optical.Identity.UnitId == 0) return false;
            target = Optical.Definition(c);
            return true;
        }

        internal readonly bool TryStronghold(DoctrineContext c, out UnitDefinitionBlob site)
        {
            site = default;
            return Seat == c.Seat.SeatIndex && math.lengthsq(Velocity) <= .0001f &&
                TryTarget(c, out site) &&
                (site.Identity.IsCommandCore || site.Identity.IsUniversalFactory);
        }

        readonly bool TryCore(DoctrineContext c, out UnitDefinitionBlob core) =>
            TryStronghold(c, out core) && core.Identity.IsCommandCore;

        internal readonly bool CanFocus(DoctrineContext c, FriendlyUnit unit) =>
            TryCore(c, out var core) &&
            LandCombatSystem.CanAimAtVisibleTarget(ref c.Map.Value, unit.Definition, unit.Pose, core,
                new UnitPose { Position = Position, Elevation = Elevation }, Mask);
    }

    [InternalBufferCapacity(0)]
    public struct AtlasTacticalOption : IBufferElementData
    {
        public byte Seat;
        public uint Tick, Actor;
        public AtlasTacticalTask Task;
        public AtlasTacticalReason Reason;
        public int Ordinal, Route, Wave;
        public AtlasTacticalObservation Observation;
        public int2 Goal, Mine;
        public bool Eligible, HasMine, HasDestination, FocusVisibleCore;
        public float2 Destination;
        public float TravelSeconds;
    }

    [InternalBufferCapacity(0)]
    public struct AtlasTacticalDecision : IBufferElementData
    {
        public byte Seat;
        public uint Tick, Actor;
        public float2 Position;
        public AtlasTacticalOption Choice;
        public LandOrder Previous, Command;
        public bool Written;
        public readonly AtlasTacticalTask Task => Choice.Task;
        public readonly AtlasTacticalReason Reason => Choice.Reason;
        public readonly int2 Goal => Choice.Goal;
    }

    public static class AtlasTacticalTrace
    {
        public static void Attach(EntityManager manager, Entity match)
        {
            if (manager.HasBuffer<AtlasTacticalDecision>(match)) return;
            manager.AddBuffer<AtlasTacticalObservation>(match);
            manager.AddBuffer<AtlasTacticalOption>(match);
            manager.AddBuffer<AtlasTacticalDecision>(match);
            manager.AddBuffer<AtlasSupportEvent>(match);
        }

        internal static void Clear(EntityManager manager, Entity match)
        {
            if (!manager.HasBuffer<AtlasTacticalDecision>(match)) return;
            manager.GetBuffer<AtlasTacticalObservation>(match).Clear();
            manager.GetBuffer<AtlasTacticalOption>(match).Clear();
            manager.GetBuffer<AtlasTacticalDecision>(match).Clear();
            manager.GetBuffer<AtlasSupportEvent>(match).Clear();
        }
    }
}

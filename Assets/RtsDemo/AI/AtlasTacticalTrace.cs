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
        MatchFinished, DivertTraffic, ReinforceFront, SearchSurvivors, PatrolCore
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
        public bool Eligible, HasMine, HasDestination;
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

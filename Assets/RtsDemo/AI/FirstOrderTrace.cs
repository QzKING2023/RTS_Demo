using System;
using System.Collections.Generic;
using System.Linq;
using RtsDemo.Core;
using RtsDemo.Simulation;
using RtsDemo.Units;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum FirstOrderPolicy : byte { C0, Produce111, UpgradeT2, None, EqualAuthority }
    public enum FirstOrderChoice : byte { None, Produce111, UpgradeT2, Other }
    public enum FirstOrderStatus : byte { NoCommand, Submitted, Accepted, Rejected, MissingReceipt }
    public enum FirstOrderNoCommand : byte { None, C0DidNotIssue, CandidateUnavailable }
    public enum FirstOrderExclusion : byte
    {
        None, Tier, NoModule, OtherModule, Busy, Queued, Recovery, Terrain, MissingProduct, TemporarilyBlocked
    }

    [Flags]
    public enum FirstOrderRecoveryReason : byte
    {
        None = 0, PowerDeficit = 1, GeneratorWithPausedConsumer = 2, RebuildingIncome = 4
    }

    [Serializable]
    public struct FirstOrderRecovery
    {
        public FirstOrderRecoveryReason Reasons;
        public bool HadIncome, IncomePending, EnergyStalled, WaitingForPower;
        public float2 Generation;
        public float EnergyStored, ActiveDemand, RecoveryDemand;
    }

    [Serializable]
    public struct FirstOrderRecoveryChange
    {
        public uint Tick;
        public byte Seat;
        public int CommandCountBefore;
        public FirstOrderRecoveryReason Previous;
        public FirstOrderRecovery Current;
    }

    [Serializable]
    public struct FirstOrderCandidate
    {
        public FirstOrderChoice Choice;
        public float2 Cost, Position;
        public bool Funded;
        public FirstOrderExclusion Exclusion;
    }

    [Serializable]
    public struct FirstOrderContact
    {
        public IntelMask Mask;
        public float2 Position, Velocity;
        // The remaining fields are unknown for an anonymous C0 signal, including its domain.
        public bool Identified;
        public bool Combat, Structure, Core, Shield;
        public TacticalRole Role;
        public CombatDomain Domain;
        public TechTier Tier;
        public float Health;
    }

    // The only data supplied to a first-order policy. No seed, entity handles,
    // simulation IDs, command history from other teams or settlement data.
    [Serializable]
    public sealed class FirstOrderInput
    {
        public float2 Stock, Generation, Committed, Paused, Available;
        public FirstOrderRecovery Recovery;
        public float Upkeep, PausedUpkeep;
        public int2 Home;
        public List<float2> CorePositions = new();
        public float CellSize;
        public TechTier Tier;
        public FactoryModuleKind Module;
        public float2 Position;
        public float Health;
        public int Factories;
        public int[] Fielded, Pending, Missing, RoleWeights;
        public FirstOrderContact[] Contacts;
        public List<FirstOrderCandidate> Candidates = new(2);
        public List<FirstOrderCandidate> Excluded = new(2);
    }

    [Serializable]
    public struct FirstOrderLine
    {
        public uint FactoryOrderId, AssignmentId, OccupyingOrderId, QueuedOrderId;
        public bool CompletedAssignment, Queued, ExitBlocked;
        public WorkKind Kind;
        public WorkStatus Status;
        public float Progress;
        public readonly bool Occupied => OccupyingOrderId != 0 || Queued;
        public readonly bool AwaitingDelivery => OccupyingOrderId != 0 && Kind == WorkKind.Production && Progress >= 1;
    }

    [Serializable]
    public sealed class FirstOrderDecision
    {
        public uint Tick, FactoryId;
        public byte Seat;
        public FirstOrderInput Input;
        public FirstOrderLine Line;
        public FirstOrderPolicy Intended, Actual;
        public FirstOrderChoice Choice, EqualAuthorityChoice;
        public int CommandCountBefore;
        public int CommandIndex = -1;
        public int FactoryCommandIndex = -1;
        public FactoryRetoolCommand Command;
        public FirstOrderStatus Status;
        public FirstOrderNoCommand NoCommandReason;
        public FactoryRetoolRejection Rejection;
        public WorkOrder Order;
    }

    // The event carries ordering, actor, product, goal, site and action. Keep the
    // exact instruction arguments the spectator-friendly event leaves out too.
    [Serializable]
    public struct FirstOrderCommand
    {
        public AiDoctrineEvent Event;
        public bool HasDestination;
        public float2 Destination;
        public uint TargetId;
        public WorkStatus Status;
    }

    [Serializable]
    public sealed class FirstOrderTrace
    {
        public int Version = 1;
        public string Rules = "C0-93ffd10";
        public string Opening;
        public uint Seed;
        public FirstOrderPolicy Branch;
        public uint TargetTick, TargetFactoryId;
        public byte TargetSeat;
        public int TargetIndex = -1;
        public List<FirstOrderDecision> Decisions = new();
        public List<FirstOrderCommand> Commands = new();
        public List<FirstOrderRecoveryChange> RecoveryChanges = new();

        public FirstOrderRecoveryChange[] PriorRecovery(int commandCount) =>
            RecoveryChanges.Where(change => change.Tick < TargetTick ||
                change.Tick == TargetTick && change.CommandCountBefore <= commandCount).ToArray();
    }
}

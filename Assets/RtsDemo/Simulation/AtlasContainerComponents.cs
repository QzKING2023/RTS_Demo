using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public enum EmbarkHostKind : byte { None, AirTransport, AircraftCarrier }

    public struct EmbarkedState : IComponentData
    {
        public Entity HostEntity;
        public uint HostSimId;
        public EmbarkHostKind HostKind;
        public byte SlotWeight;
        public uint EmbarkTick;
        public int Sequence;
    }

    [InternalBufferCapacity(0)]
    public struct EmbarkedPassenger : IBufferElementData, IComparable<EmbarkedPassenger>
    {
        public Entity PassengerEntity;
        public uint PassengerSimId;
        public byte SlotWeight;
        public int Sequence;

        public readonly int CompareTo(EmbarkedPassenger other) => Sequence != other.Sequence
            ? Sequence.CompareTo(other.Sequence) : PassengerSimId.CompareTo(other.PassengerSimId);
    }

    public enum AtlasHandoverKind : byte { Embark, Disembark, CarrierLaunch }

    [InternalBufferCapacity(0)]
    public struct AtlasHandoverCommand : IBufferElementData, IComparable<AtlasHandoverCommand>
    {
        public AtlasHandoverKind Kind;
        public uint HostSimId, PassengerSimId;
        public UnitPose TargetPose;
        public int Sequence;

        public readonly int CompareTo(AtlasHandoverCommand other)
        {
            if (Kind != other.Kind) return ((byte)Kind).CompareTo((byte)other.Kind);
            if (HostSimId != other.HostSimId) return HostSimId.CompareTo(other.HostSimId);
            if (PassengerSimId != other.PassengerSimId) return PassengerSimId.CompareTo(other.PassengerSimId);
            return Sequence.CompareTo(other.Sequence);
        }
    }

    public struct AtlasTransportLandingState : IComponentData
    {
        public bool LandedOnDryLand, Stopped;
        public readonly bool ReadyForGroundRepair => LandedOnDryLand && Stopped;
    }

    // 运输机（129 / 133 / 139）对外可见的舱门、吊具与落地机械状态；严禁包含乘员数、舱单、预约或待卸队列。
    public struct AtlasTransportBayState : IComponentData
    {
        public bool DoorsOpen;
        public bool Transferring;
        public uint LastTransferTick;
        public float LandingProgress;
    }

    public enum AtlasTransportCommandKind : byte { None, Load, Unload, LandForRepair, TakeOff, Cancel }

    [InternalBufferCapacity(0)]
    public struct AtlasTransportCommand : IBufferElementData, IComparable<AtlasTransportCommand>
    {
        public byte SeatIndex;
        public uint TransportSimId;
        public AtlasTransportCommandKind Kind;
        public float2 TargetPosition;
        public uint PassengerSimId;
        public bool AllowRelocate;
        public bool Append;
        public int Sequence;

        public readonly int CompareTo(AtlasTransportCommand other)
        {
            if (TransportSimId != other.TransportSimId) return TransportSimId.CompareTo(other.TransportSimId);
            if (Sequence != other.Sequence) return Sequence.CompareTo(other.Sequence);
            if (Kind != other.Kind) return ((byte)Kind).CompareTo((byte)other.Kind);
            return PassengerSimId.CompareTo(other.PassengerSimId);
        }
    }

    public enum AtlasTransportMode : byte { Idle, Load, Unload, LandForRepair, TakeOff }

    public enum AtlasTransportPhase : byte { None, Approaching, Prep, Batch, Descending, Grounded, Ascending }

    public struct AtlasTransportState : IComponentData
    {
        public AtlasTransportMode Mode;
        public AtlasTransportPhase Phase;
        public float2 TargetPosition;
        public float2 RelocateOrigin;
        public int PhaseTicksRemaining;
        public int BlockedUnloadTicks;
        public int RelocateAttempts;
        public bool AllowRelocate;
        public bool LandingBlocked;
        public bool UnloadSubsetOnly;
        public uint LastBlockedTick;
        public int NextSequence;
    }

    [InternalBufferCapacity(0)]
    public struct AtlasTransportTaskEntry : IBufferElementData
    {
        public uint PassengerSimId;
        public byte SlotWeight;
        public bool InActiveBatch;
        public int Sequence;
    }

    public enum AtlasCarrierCommandKind : byte { None, RequestDock, ForceLaunch, CancelDock }

    [InternalBufferCapacity(0)]
    public struct AtlasCarrierCommand : IBufferElementData, IComparable<AtlasCarrierCommand>
    {
        public byte SeatIndex;
        public uint CarrierSimId;
        public uint AircraftSimId;
        public AtlasCarrierCommandKind Kind;
        public int Sequence;

        public readonly int CompareTo(AtlasCarrierCommand other)
        {
            if (CarrierSimId != other.CarrierSimId) return CarrierSimId.CompareTo(other.CarrierSimId);
            if (Sequence != other.Sequence) return Sequence.CompareTo(other.Sequence);
            if (Kind != other.Kind) return ((byte)Kind).CompareTo((byte)other.Kind);
            return AircraftSimId.CompareTo(other.AircraftSimId);
        }
    }

    public enum AtlasCarrierPhase : byte { Idle, Landing, Launching }

    public struct AtlasCarrierState : IComponentData
    {
        public AtlasCarrierPhase Phase;
        public uint ActiveAircraftSimId;
        public byte ReservedWeight;
        public int PhaseTicksRemaining;
        public float LockedHeading;
        public bool LaunchBlocked;
        public int NextSequence;
    }

    [InternalBufferCapacity(0)]
    public struct AtlasCarrierQueueEntry : IBufferElementData, IComparable<AtlasCarrierQueueEntry>
    {
        public uint AircraftSimId;
        public byte SlotWeight;
        public int Sequence;

        public readonly int CompareTo(AtlasCarrierQueueEntry other) => Sequence != other.Sequence
            ? Sequence.CompareTo(other.Sequence) : AircraftSimId.CompareTo(other.AircraftSimId);
    }

    [InternalBufferCapacity(0)]
    public struct AtlasCarrierLaunchEntry : IBufferElementData, IComparable<AtlasCarrierLaunchEntry>
    {
        public uint AircraftSimId;
        public bool ForceRequested;
        public int Sequence;

        public readonly int CompareTo(AtlasCarrierLaunchEntry other) => Sequence != other.Sequence
            ? Sequence.CompareTo(other.Sequence) : AircraftSimId.CompareTo(other.AircraftSimId);
    }

    public enum AtlasCarrierDeckActivity : byte { None, Landing, Launching }

    // 航空母舰（143 / 144）对外可见的甲板与维修臂机械状态；严禁包含舱单、在修架数、机型编号或排队队列。
    public struct AtlasCarrierDeckState : IComponentData
    {
        public bool Repairing;
        public AtlasCarrierDeckActivity Activity;
        public float RunwayProgress;
        public uint LastHandoverTick;
    }

    [InternalBufferCapacity(0)]
    public struct AtlasCollateralLoss : IBufferElementData
    {
        public uint PassengerSimId, HostSimId, Tick;
        public byte PassengerSeat, KillerSeat;
        public ushort UnitId;
        public float MassCost;
        public bool ClearedByElimination;
    }

    public struct AtlasMissileSiloState : IComponentData
    {
        public byte LoadedMissiles;
        public bool ProducingMissile;
        public float ProductionProgress;
        public bool HasPendingTarget;
        public float2 PendingTarget;
        public double CompletedSeconds;
        public float InvestedMass, InvestedEnergy;
        public bool Paused;
        public bool ResumeRequested;
    }

    public struct AtlasSubmarineStrategicState : IComponentData
    {
        public bool RefitUnlocked, Refitting;
        public float RefitProgress;
        public byte LoadedMissiles;
        public bool ProducingMissile;
        public float ProductionProgress;
        public double RefitCompletedSeconds, CompletedSeconds;
        public float RefitInvestedMass, RefitInvestedEnergy;
        public float InvestedMass, InvestedEnergy;
        public bool RefitPaused, ProductionPaused;
        public bool ResumeRequested;
        public bool HasPendingTarget;
        public float2 PendingTarget;
        public uint LastStrategicLaunchTick;
    }

    // 巨像（122）对外可见的尾舱与装配机械运动状态；严禁包含订单号、型号、进度或队列信息。
    public struct AtlasColossusBayState : IComponentData
    {
        public bool Assembling;
        public bool BayOccupied;
        public uint LastLaunchTick;
    }

    public static class AtlasContainerRules
    {
        public static bool IsAirTransport(ushort unitId) => unitId is 129 or 133 or 139;
        public static bool IsAircraftCarrier(ushort unitId) => unitId is 143 or 144;
        public static EmbarkHostKind HostKindOf(in UnitIdentity identity) =>
            identity.Faction != Faction.Atlas || identity.IsStructure ? EmbarkHostKind.None :
            IsAirTransport(identity.UnitId) ? EmbarkHostKind.AirTransport :
            IsAircraftCarrier(identity.UnitId) ? EmbarkHostKind.AircraftCarrier : EmbarkHostKind.None;

        public const int TransportPrepTicks = 15;
        public const int TransportBatchTicks = 15;
        public const int TransportBlockedRelocateTicks = 30;
        public const int TransportLandingTicks = 15;
        public const int CarrierLandingTicks = 60;
        public const int CarrierLaunchTicks = 60;
        public const float CarrierMaxTurnAbortRadians = 0.35f;

        public static int CapacityOf(ushort unitId) => unitId switch
        {
            129 => 4, 133 => 12, 139 => 32, 143 => 8, 144 => 24, _ => 0
        };

        public static float CarrierRepairPowerOf(ushort unitId) => unitId switch
        {
            143 => 3f, 144 => 10f, _ => 0f
        };

        public static float CarrierApproachRadiusOf(ushort unitId) => unitId switch
        {
            143 => 7f, 144 => 8f, _ => 0f
        };

        public static int BatchLimitOf(ushort unitId) => unitId switch
        {
            129 => 1, 133 => 2, 139 => 4, _ => 0
        };

        public static float HandoverRadiusOf(ushort unitId) => unitId switch
        {
            129 => 3f, 133 => 4f, 139 => 5f, _ => 0f
        };

        public static byte SlotWeightOf(TechTier tier) => tier switch
        {
            TechTier.T1 => 1, TechTier.T2 => 2, TechTier.T3 => 4, _ => 0
        };

        public static bool CanEmbarkTransport(in UnitIdentity host, byte hostSeat, in UnitIdentity passenger,
            byte passengerSeat, bool passengerAlive, bool passengerIsSite, bool passengerHasEgress, bool passengerEmbarked) =>
            HostKindOf(host) == EmbarkHostKind.AirTransport && hostSeat == passengerSeat &&
            passengerAlive && !passengerIsSite && !passengerHasEgress && !passengerEmbarked &&
            passenger.Faction == Faction.Atlas && !passenger.IsStructure && passenger.UnitId != 122 &&
            (AtlasBuilding.IsEngineer(passenger.UnitId) ||
             passenger.Domain == CombatDomain.Land && SlotWeightOf(passenger.Tier) > 0);

        public static bool CanDockCarrier(in UnitIdentity host, byte hostSeat, in UnitIdentity aircraft,
            byte aircraftSeat, bool aircraftAlive, bool aircraftIsSite, bool aircraftHasEgress, bool aircraftEmbarked,
            bool requireDamaged, float currentHp, float maxHp) =>
            HostKindOf(host) == EmbarkHostKind.AircraftCarrier && hostSeat == aircraftSeat &&
            aircraftAlive && !aircraftIsSite && !aircraftHasEgress && !aircraftEmbarked &&
            aircraft.Faction == Faction.Atlas && !aircraft.IsStructure && aircraft.Domain == CombatDomain.Air &&
            !IsAirTransport(aircraft.UnitId) && SlotWeightOf(aircraft.Tier) > 0 && (!requireDamaged || currentHp < maxHp);

        public static int UsedCapacity(DynamicBuffer<EmbarkedPassenger> passengers)
        {
            int used = 0;
            foreach (var passenger in passengers) used += passenger.SlotWeight;
            return used;
        }

        public static bool HasRoom(ushort unitId, DynamicBuffer<EmbarkedPassenger> passengers, byte weight) =>
            weight > 0 && UsedCapacity(passengers) + weight <= CapacityOf(unitId);
    }

    public static class AtlasIntelBoundary
    {
        static bool CanInspect(EntityManager manager, Entity unit, byte team) =>
            manager.HasComponent<UnitSeatTeam>(unit) && manager.GetComponentData<UnitSeatTeam>(unit).TeamIndex == team &&
            manager.HasComponent<Health>(unit) && manager.GetComponentData<Health>(unit).Current > 0;

        public static bool TryInspectColossusLine(EntityManager manager, Entity match, Entity colossus,
            byte observerTeam, out WorkOrder activeOrder)
        {
            activeOrder = default;
            if (!CanInspect(manager, colossus, observerTeam) || !manager.HasComponent<AtlasColossusBayState>(colossus) ||
                !manager.HasComponent<UnitIdentity>(colossus) || !manager.HasComponent<WorkAssignment>(colossus) ||
                !manager.HasComponent<SimId>(colossus) || !manager.HasBuffer<WorkOrder>(match)) return false;
            bool site = manager.HasComponent<AtlasBuilding>(colossus) &&
                manager.GetComponentData<AtlasBuilding>(colossus).IsSite;
            if (!AtlasColossusFactory.IsMobileFactory(manager.GetComponentData<UnitIdentity>(colossus), site))
                return false;
            uint id = manager.GetComponentData<SimId>(colossus).Value;
            uint assigned = manager.GetComponentData<WorkAssignment>(colossus).OrderId;
            byte seat = manager.GetComponentData<UnitSeatTeam>(colossus).SeatIndex;
            foreach (var order in manager.GetBuffer<WorkOrder>(match, true))
            {
                if (order.ProducerId != id || order.SeatIndex != seat || order.Kind != WorkKind.Production ||
                    order.Status > WorkStatus.Paused || !AtlasColossusFactory.CanProduce(order.UnitId)) continue;
                if (order.HasInvestment || order.Id == assigned) activeOrder = order;
                if (order.HasInvestment) break;
            }
            return activeOrder.Id != 0;
        }

        public static bool TryInspectContainer(EntityManager manager, Entity host, byte observerTeam,
            out int capacity, out int occupied, List<uint> passengerSimIds = null)
        {
            capacity = occupied = 0;
            passengerSimIds?.Clear();
            if (!CanInspect(manager, host, observerTeam) || !manager.HasBuffer<EmbarkedPassenger>(host)) return false;
            var passengers = manager.GetBuffer<EmbarkedPassenger>(host, true);
            capacity = AtlasContainerRules.CapacityOf(manager.GetComponentData<UnitIdentity>(host).UnitId);
            occupied = AtlasContainerRules.UsedCapacity(passengers);
            foreach (var passenger in passengers) passengerSimIds?.Add(passenger.PassengerSimId);
            return true;
        }

        public static bool TryInspectTransportState(EntityManager manager, Entity transport, byte observerTeam,
            out AtlasTransportState state, List<uint> queuedPassengerSimIds = null)
        {
            state = default;
            queuedPassengerSimIds?.Clear();
            if (!CanInspect(manager, transport, observerTeam) || !manager.HasComponent<AtlasTransportState>(transport))
                return false;
            state = manager.GetComponentData<AtlasTransportState>(transport);
            if (queuedPassengerSimIds != null && manager.HasBuffer<AtlasTransportTaskEntry>(transport))
                foreach (var entry in manager.GetBuffer<AtlasTransportTaskEntry>(transport, true))
                    queuedPassengerSimIds.Add(entry.PassengerSimId);
            return true;
        }

        public static bool TryInspectCarrierState(EntityManager manager, Entity carrier, byte observerTeam,
            out AtlasCarrierState state, List<uint> queuedAircraftSimIds = null, List<uint> launchAircraftSimIds = null)
        {
            state = default;
            queuedAircraftSimIds?.Clear();
            launchAircraftSimIds?.Clear();
            if (!CanInspect(manager, carrier, observerTeam) || !manager.HasComponent<AtlasCarrierState>(carrier))
                return false;
            state = manager.GetComponentData<AtlasCarrierState>(carrier);
            if (queuedAircraftSimIds != null && manager.HasBuffer<AtlasCarrierQueueEntry>(carrier))
                foreach (var entry in manager.GetBuffer<AtlasCarrierQueueEntry>(carrier, true))
                    queuedAircraftSimIds.Add(entry.AircraftSimId);
            if (launchAircraftSimIds != null && manager.HasBuffer<AtlasCarrierLaunchEntry>(carrier))
                foreach (var entry in manager.GetBuffer<AtlasCarrierLaunchEntry>(carrier, true))
                    launchAircraftSimIds.Add(entry.AircraftSimId);
            return true;
        }

        public static bool TryInspectMissileSilo(EntityManager manager, Entity silo, byte observerTeam,
            out AtlasMissileSiloState state)
        {
            state = default;
            if (!CanInspect(manager, silo, observerTeam) || !manager.HasComponent<AtlasMissileSiloState>(silo)) return false;
            state = manager.GetComponentData<AtlasMissileSiloState>(silo);
            return true;
        }

        public static bool TryInspectSubmarineStrategic(EntityManager manager, Entity sub, byte observerTeam,
            out AtlasSubmarineStrategicState state)
        {
            state = default;
            if (!CanInspect(manager, sub, observerTeam) || !manager.HasComponent<AtlasSubmarineStrategicState>(sub)) return false;
            state = manager.GetComponentData<AtlasSubmarineStrategicState>(sub);
            return true;
        }

        public static bool TryInspectMissileDefense(EntityManager manager, Entity defense, byte observerTeam,
            out AtlasMissileDefenseState state)
        {
            state = default;
            if (!CanInspect(manager, defense, observerTeam) || !manager.HasComponent<AtlasMissileDefenseState>(defense))
                return false;
            state = manager.GetComponentData<AtlasMissileDefenseState>(defense);
            return true;
        }
    }
}

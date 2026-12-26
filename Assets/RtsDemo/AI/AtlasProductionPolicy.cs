using System;
using System.Collections.Generic;
using RtsDemo.Core;
using RtsDemo.Simulation;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public interface IAtlasProductionPolicy
    {
        ushort Choose(in AtlasProductionView view);
    }

    public readonly struct AtlasProductionView
    {
        public readonly float MassGeneration, EnergyGeneration, MassSpent, EnergySpent, MassStored, EnergyStored;
        public readonly TechTier Tier;
        public readonly FactoryModuleKind Module;
        public readonly IReadOnlyList<ushort> Candidates;

        // 轮转入口把同一个只读列表传给结果，随列表保留决策前的观察。
        internal sealed class Options : System.Collections.ObjectModel.ReadOnlyCollection<ushort>
        {
            internal readonly AtlasProductionView Input;

            internal Options(SeatEconomy economy, UniversalFactoryState line, ushort[] ids) : base(ids)
                => Input = new AtlasProductionView(economy, line, this);
        }

        internal AtlasProductionView(SeatEconomy economy, UniversalFactoryState line, ushort[] candidates)
            => this = new Options(economy, line, candidates).Input;

        private AtlasProductionView(SeatEconomy economy, UniversalFactoryState line, Options candidates)
        {
            MassGeneration = economy.MassGeneration;
            EnergyGeneration = economy.EnergyGeneration;
            MassSpent = economy.MassSpent;
            EnergySpent = economy.EnergySpent;
            MassStored = economy.MassStored;
            EnergyStored = economy.EnergyStored;
            Tier = line.BaseTier;
            Module = line.ActiveModule;
            Candidates = candidates;
        }
    }

    public enum AtlasProductionStatus
    {
        SeatUnavailable, NotDue, OutsideScope, PowerShortage, EngineerShortage, UpstreamBusy,
        UpgradePending, CommandPending, Retooling, Occupied,
        NoCandidates, Waiting, Rejected, SubmissionFailed, Submitted,
        Kept, ContinueRotation
    }

    // 只记录本次决策。经济系统是否受理仍以 FactoryRetoolReceipt 为准。
    public readonly struct AtlasProductionResult
    {
        public readonly byte Seat;
        public readonly uint FactoryId, Tick, OrderId;
        public readonly string Source;
        public readonly AtlasProductionStatus Status;
        public AtlasProductionView? Input => (Candidates as AtlasProductionView.Options)?.Input;
        public readonly IReadOnlyList<ushort> Candidates;
        public readonly ushort Selected;
        public readonly float2 Reserved;
        public bool HadOpportunity => Status is AtlasProductionStatus.NoCandidates or AtlasProductionStatus.Waiting
            or AtlasProductionStatus.Rejected or AtlasProductionStatus.SubmissionFailed or AtlasProductionStatus.Submitted;

        internal AtlasProductionResult(AtlasProductionBinding binding, uint tick, AtlasProductionStatus status,
            IReadOnlyList<ushort> candidates, ushort selected, uint orderId, float2 reserved)
            : this(binding.Seat, binding.FactoryId, binding.Policy.GetType().FullName, tick, status,
                candidates, selected, orderId, reserved) { }

        internal AtlasProductionResult(byte seat, uint factoryId, string source, uint tick,
            AtlasProductionStatus status, IReadOnlyList<ushort> candidates, ushort selected, uint orderId, float2 reserved)
        {
            Seat = seat;
            FactoryId = factoryId;
            Source = source;
            Tick = tick;
            Status = status;
            Candidates = candidates ?? Array.Empty<ushort>();
            Selected = selected;
            OrderId = orderId;
            Reserved = reserved;
        }
    }

    internal sealed class AtlasProductionBinding
    {
        internal readonly byte Seat;
        internal readonly uint FactoryId;
        internal readonly IAtlasProductionPolicy Policy;
        internal AtlasProductionResult? Result { get; private set; }

        internal AtlasProductionBinding(byte seat, uint factoryId, IAtlasProductionPolicy policy)
        {
            Seat = seat;
            FactoryId = factoryId;
            Policy = policy;
        }

        internal void Record(uint tick, AtlasProductionStatus status, IReadOnlyList<ushort> candidates = null,
            ushort selected = 0, uint orderId = 0, float2 reserved = default) =>
            Result = new AtlasProductionResult(this, tick, status, candidates, selected, orderId, reserved);
    }
}

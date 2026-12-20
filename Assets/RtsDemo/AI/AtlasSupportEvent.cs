using RtsDemo.Core;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.AI
{
    public enum AtlasSupportKind : byte { Core, Factory, Mine, Takeover }
    public enum AtlasSupportPhase : byte
    {
        Requested, Accepted, Declined, Departed, OnSite, Arrived, Withdrawn, Released, Closed
    }

    // 只供复盘。按队伍和请求号查找，成员的候选和实际命令由席位、时刻和选项序号定位。
    [InternalBufferCapacity(0)]
    public struct AtlasSupportEvent : IBufferElementData
    {
        public byte Team, Requester, Seat, PreviousOwner;
        public int RequestId, ParentId, Needed, Available, Retained, Ordinal;
        public uint Tick, OpenedTick, ObservedTick, ExpiresTick, EstimatedTick, Actor, PositionTick;
        public AtlasSupportKind Kind;
        public AtlasSupportPhase Phase;
        public AtlasTacticalReason Reason;
        public TacticalRole Role;
        public float2 Site, Origin, Position;
        public int2 Goal;
        public float TravelSeconds;
    }
}

using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Entities;
using Unity.Mathematics;

namespace RtsDemo.Simulation
{
    public struct LatticeConnection : IComponentData
    {
        public uint SubnetId, RootId, ParentId;
        public int Hops;
        public readonly bool Disconnected => Hops < 0;
    }

    public struct WarGateState : IComponentData { public TechTier Tier; public uint ActiveOrderId; }
    public struct DeploySubCoreCommand : IBufferElementData { public byte SeatIndex; public uint PodId; }
    public enum DoctrineOutcomeKind : byte { Deployment, Split, Degeneration, Disconnection, ReclaimSpike, ExperimentalCompleted }
    public struct DoctrineOutcome : IBufferElementData
    {
        public DoctrineOutcomeKind Kind;
        public uint Actor;
        public byte Seat;
        public ushort Product;
        public float2 Position;
    }
    public struct LatticeLink : IBufferElementData { public uint FromId, ToId; public int Hops; }
    public struct LaserLance : IBufferElementData
    {
        public uint ShotId, Tick, SourceId, HitId;
        public byte SeatIndex;
        public float3 Start, End;
    }

    public static class LatticeNetwork
    {
        public const float LinkRange = 12;
        public static float Efficiency(int hops) =>
            hops < 0 ? 0 : 1f / (1 + .25f * math.max(0, hops - 1));

        public static float GatePower(float shared, int jobs, float assistance, int hops) =>
            (shared / jobs + assistance) * Efficiency(hops);

        public static bool Backbone(LatticeNodeKind kind) =>
            kind == LatticeNodeKind.Prime || kind == LatticeNodeKind.SubCore || kind == LatticeNodeKind.Relay;

        public static bool CanLink(ref MapBlueprintBlob map, float2 a, float2 b)
        {
            if (math.distancesq(a,b) > LinkRange * LinkRange ||
                !MapQuery.TryGetSurfaceHeight(ref map,a,out float ay) ||
                !MapQuery.TryGetSurfaceHeight(ref map,b,out float by)) return false;
            float3 start = new(a.x,math.max(ay,map.WaterY)+1,a.y);
            float3 end = new(b.x,math.max(by,map.WaterY)+1,b.y);
            return !MapQuery.IsBallisticPathBlocked(ref map,start,end-start,0,1);
        }
    }
}

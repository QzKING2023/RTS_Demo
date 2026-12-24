using Unity.Mathematics;

namespace RtsDemo.Units
{
    // 底盘坐标以履带底面为原点。炮座绕 Y 轴旋转，炮管绕俯仰轴抬升。
    public readonly struct UnitMountProfile
    {
        public readonly float3 Ring, TrunnionOffset, MuzzleOffset;
        public readonly float MinPitchDegrees, MaxPitchDegrees;

        public UnitMountProfile(float3 ring, float3 trunnionOffset, float3 muzzleOffset, float minPitch, float maxPitch)
        {
            Ring = ring;
            TrunnionOffset = trunnionOffset;
            MuzzleOffset = muzzleOffset;
            MinPitchDegrees = minPitch;
            MaxPitchDegrees = maxPitch;
        }

        public float RestHeight => Ring.y + TrunnionOffset.y + MuzzleOffset.y;

        public bool ClearsWater(float bottomY, float waterY, float localYaw, float pitch) =>
            bottomY + LocalMuzzle(localYaw, pitch).y > waterY;

        public float3 LocalMuzzle(float localYaw, float pitch)
        {
            float elevation = math.clamp(pitch, math.radians(MinPitchDegrees), math.radians(MaxPitchDegrees));
            float3 barrel = math.rotate(quaternion.RotateX(-elevation), MuzzleOffset);
            return Ring + math.rotate(quaternion.RotateY(localYaw), TrunnionOffset + barrel);
        }
    }
}

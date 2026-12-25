using RtsDemo.Core;
using RtsDemo.Map;
using RtsDemo.Units;
using Unity.Mathematics;
using Unity.Transforms;
using UnityEngine;

namespace RtsDemo.Presentation
{
    public static class CanalWaves
    {
        // xy 为每米相位，z 为每秒相位，w 为振幅（米）。水面和船身共用两列斜交行波。
        private static readonly float4 Swell = new(.31f, .18f, 1.85f, .16f);
        private static readonly float4 Chop = new(-.24f, .55f, 2.42f, .065f);

        internal static void Configure(Material water, bool enabled)
        {
            water.SetVector("_SwellWave", enabled ? Swell : float4.zero);
            water.SetVector("_ChopWave", enabled ? Chop : float4.zero);
        }

        internal static float Exposure(float depth) => math.smoothstep(0, 14, depth);

        // 供实战与受控预览共用。输入世界坐标 XZ、船首朝向、对局秒数和静水深度。
        // 只消费连续目视期间已发布的运动和后坐，返回船体局部水线位移（米）和纵摇、横摇（度）。
        public static (float3 Offset, float Pitch, float Roll) Sample(ushort id, float2 position,
            quaternion heading, float seconds, float depth, in UnitMotion motion)
        {
            float response = id switch
            {
                114 => 1f, 117 => .82f, 142 => .68f, 143 => .55f, 119 or 144 => .42f,
                _ => 0
            };
            if (response == 0 || depth <= 0) return default;

            float2 phase = new(math.dot(Swell.xy, position) - Swell.z * seconds,
                math.dot(Chop.xy, position) - Chop.z * seconds);
            math.sincos(phase, out float2 sine, out float2 cosine);
            float2 amplitudes = new float2(Swell.w, Chop.w) * Exposure(depth) * response;
            float heave = math.dot(sine, amplitudes);
            float2 slope = Swell.xy * (cosine.x * amplitudes.x) + Chop.xy * (cosine.y * amplitudes.y);
            float3 local = math.rotate(math.inverse(heading), new float3(slope.x, 0, slope.y));

            // 驱逐舰的舰炮在第二通道，第一通道发射鱼雷。航母防空炮不产生主炮级冲击。
            var gun = motion.Mount(id == 119 ? 0 : 1);
            float kick = id is 143 or 144 ? 0 : gun.Fire * gun.Fire;
            math.sincos(math.radians(gun.AimDegrees), out float side, out float forward);
            float pitch = -math.degrees(local.z) - response * (1.5f * motion.Speed + 3 * motion.Acceleration);
            float roll = math.degrees(local.x) + response * 6 * math.clamp(4 * motion.Turn, -1, 1);
            float impulse = kick * (id == 119 ? .14f : .09f);
            return (new float3(-side * impulse, heave, -forward * impulse),
                pitch - 3 * forward * kick, roll + 3 * side * kick);
        }

        internal static void Apply(ref LocalTransform frame, in UnitIdentity identity, float datum,
            ref MapBlueprintBlob map, float seconds, in UnitMotion motion)
        {
            if (identity.Domain != CombatDomain.SeaSurface || identity.IsStructure || identity.WalksOnSeabed ||
                !map.HeightField.TryHeight(frame.Position.xz, out float bed)) return;

            var wave = Sample(identity.UnitId, frame.Position.xz, frame.Rotation, seconds, map.WaterY - bed, motion);
            // 绕已对齐的局部水线转动，避免模型原点高低影响后坐和升沉。
            var pivot = math.up() * (datum * frame.Scale);
            frame.Position += math.rotate(frame.Rotation, pivot + wave.Offset);
            frame.Rotation = math.mul(frame.Rotation, quaternion.EulerXYZ(math.radians(wave.Pitch), 0, math.radians(wave.Roll)));
            frame.Position -= math.rotate(frame.Rotation, pivot);
        }
    }
}

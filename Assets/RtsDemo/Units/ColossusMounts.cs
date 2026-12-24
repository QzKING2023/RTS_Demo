// 由 scripts/bake_colossus_mounts.py 离线生成。预制体 SHA-256 3e8343f9add167413f7d7009ad5d49c3ddad16e21ab4ccdfadbb26d3e30d77ae
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public static class ColossusMounts
    {
        public const float BodyHeight = 5.72f;
        public const int Count = 6;
        public static float3 Observation => new float3(0f, 5.72f, -0.066f);
        public static float3 HullTarget => new float3(0f, 3.2f, 0f);

        // 前左、前右、后左、后右、左防空、右防空，与武器目录顺序一致。
        public static UnitMountProfile Get(int index) => index switch
        {
            0 => new(new float3(3.02f, 2.9f, 4.2f), new float3(0f, 0.88f, 0.29f), new float3(0f, 0f, 2.306f), -3, 17),
            1 => new(new float3(-3.02f, 2.9f, 4.2f), new float3(0f, 0.88f, 0.29f), new float3(0f, 0f, 2.306f), -3, 17),
            2 => new(new float3(3.02f, 2.9f, -4.2f), new float3(0f, 0.88f, 0.29f), new float3(0f, 0f, 2.306f), -3, 17),
            3 => new(new float3(-3.02f, 2.9f, -4.2f), new float3(0f, 0.88f, 0.29f), new float3(0f, 0f, 2.306f), -3, 17),
            4 => new(new float3(3.35f, 2.907f, 0f), new float3(0f, 0.256221f, 0f), new float3(0f, 0f, 1.33638f), 0, 65),
            5 => new(new float3(-3.35f, 2.907f, 0f), new float3(0f, 0.256221f, 0f), new float3(0f, 0f, 1.33638f), 0, 65),
            _ => default
        };
    }
}

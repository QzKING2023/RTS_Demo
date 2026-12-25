// 由 scripts/bake_air_geometry.py 生成。预制体与 FBX 的合并 SHA-256 8924af40f0f845e34f34390a7e9ace8a73a936c4a4acb733c94b50abcd15c5f9
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public static partial class UnitGeometryCatalog
    {
        // 净空沿用 Space，低空跟随坡度沿用 Flight。飞机不使用地面悬挂和舰艇沉没演出。
        static UnitGeometry Air(ushort id) => id switch
        {
            105 => new(0.55f, 0.55f, default, 0.3f, new float3(0.3f, 0.6f, 0.156494f), 1, DestructionKind.Brief),
            121 => new(0.9f, 0.9f, default, 0.3483f, new float3(0.45f, 0.855f, 0.3339f), 0, DestructionKind.Brief),
            128 => new(0.75f, 0.75f, default, 0.4f, new float3(0.4f, 0.8f, 0.202375f), 1, DestructionKind.Brief),
            129 => new(0.9f, 0.9f, default, 0.55f, new float3(0.55f, 1.0387f, 0.0874f), 0, DestructionKind.Brief),
            130 => new(0.45f, 0.45f, default, 0.19915f, new float3(0.25f, 0.37195f, 0.17665f), 0, DestructionKind.Brief),
            131 => new(0.75f, 0.75f, default, 0.4f, new float3(0.4f, 0.8f, 0.20431f), 1, DestructionKind.Brief),
            132 => new(1f, 1f, default, 0.5f, new float3(0.5f, 1f, 0.164f), 1, DestructionKind.Brief),
            133 => new(1.25f, 1.25f, default, 0.7f, new float3(0.7f, 1.4f, 0.0575f), 1, DestructionKind.Brief),
            134 => new(0.7f, 0.7f, default, 0.2709f, new float3(0.35f, 0.7f, 0.2492f), 0, DestructionKind.Brief),
            135 => new(0.95f, 0.95f, default, 0.55f, new float3(0.55f, 1.1f, 0.08355f), 1, DestructionKind.Brief),
            136 => new(0.95f, 0.95f, default, 0.45f, new float3(0.45f, 0.879854f, 0.1973f), 1, DestructionKind.Brief),
            137 => new(0.95f, 0.95f, default, 0.5f, new float3(0.5f, 1f, 0.252126f), 1, DestructionKind.Brief),
            138 => new(1.35f, 1.35f, default, 0.65f, new float3(0.65f, 1.0361f, 0.0938f), 1, DestructionKind.Brief),
            139 => new(1.65f, 1.65f, default, 0.9f, new float3(0.9f, 1.8f, 0.0519f), 1, DestructionKind.Brief),
            140 => new(1.2f, 1.2f, default, 0.7f, new float3(0.7f, 1.384f, 0.1108f), 1, DestructionKind.Brief),
            141 => new(1.2f, 1.2f, default, 0.55f, new float3(0.55f, 1.0648f, 0.1018f), 1, DestructionKind.Brief),
            _ => default
        };

        // 同一武器槽可有多个实际出口，射速与伤害仍由原武器决定。
        public static int AirOutletCount(ushort id) => id switch
        {
            105 => 1,
            128 => 1,
            131 => 1,
            132 => 2,
            133 => 2,
            135 => 1,
            136 => 1,
            137 => 2,
            138 => 1,
            139 => 2,
            140 => 2,
            141 => 1,
            _ => 0
        };

        public static UnitMountProfile AirOutlet(ushort id, int outlet) => (id, outlet) switch
        {
            (105, 0) => new(new float3(0f, 0.24115f, 0.7381f), default, default, 0, 0),
            (128, 0) => new(new float3(0f, 0.144262f, 0.033f), default, default, 0, 0),
            (131, 0) => new(new float3(0f, 0.3295f, 1.1715f), default, default, 0, 0),
            (132, 0) => new(new float3(0.961f, 0.119344f, -0.05f), default, default, 0, 0),
            (132, 1) => new(new float3(-0.961f, 0.119344f, -0.05f), default, default, 0, 0),
            (133, 0) => new(new float3(1.12625f, 0.52f, -0.12375f), new float3(0f, 0f, 0f), new float3(0f, 0f, 0.50875f), -90, 90),
            (133, 1) => new(new float3(-1.12625f, 0.52f, -0.12375f), new float3(0f, 0f, 0f), new float3(0f, 0f, 0.50875f), -90, 90),
            (135, 0) => new(new float3(0f, 0.27165f, 0.7543f), new float3(0f, -0.02945f, 0f), new float3(0f, 0f, 0.6669f), -90, 90),
            (136, 0) => new(new float3(0f, 0.2125f, 0.06935f), default, default, 0, 0),
            (137, 0) => new(new float3(0.22515f, 0.4715f, 1.74515f), default, default, 0, 0),
            (137, 1) => new(new float3(-0.22515f, 0.4715f, 1.74515f), default, default, 0, 0),
            (138, 0) => new(new float3(0f, 0.2828f, -0.0486f), default, default, 0, 0),
            (139, 0) => new(new float3(1.5807f, 0.6624f, 0.66165f), new float3(0f, 0f, 0f), new float3(0f, 0f, 0.825f), -90, 90),
            (139, 1) => new(new float3(-1.5807f, 0.6624f, 0.66165f), new float3(0f, 0f, 0f), new float3(0f, 0f, 0.825f), -90, 90),
            (140, 0) => new(new float3(0f, 0.3484f, 0.9528f), new float3(0f, -0.0372f, 0f), new float3(0.0972f, 0f, 0.9048f), -90, 90),
            (140, 1) => new(new float3(0f, 0.3484f, 0.9528f), new float3(0f, -0.0372f, 0f), new float3(-0.0972f, 0f, 0.9048f), -90, 90),
            (141, 0) => new(new float3(0f, 0.3004f, 0.0876f), default, default, 0, 0),
            _ => default
        };
    }
}

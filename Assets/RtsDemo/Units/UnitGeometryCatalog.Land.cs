// 由 scripts/bake_land_geometry.py 生成。预制体与 FBX 的合并 SHA-256 fd7da702e35d24f90f694a76986bee23e4be8e48dad73806a9132d6923796cd2
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public static partial class UnitGeometryCatalog
    {
        static UnitGeometry Land(ushort id) => id switch
        {
            102 => new(0.85f, 1f, LandSupport.Tracked(0.2057f, 0.136f), 0.85935f, new float3(0.428825f, 0.85935f, 0.2057f), 1, DestructionKind.Brief),
            106 => new(0.6171f, 0.6171f, LandSupport.Floating, 0.8706f, new float3(0.51795f, 0.8706f, 0.1653f), 0, DestructionKind.Brief),
            111 => new(0.678f, 0.678f, LandSupport.Tracked(0.168f, 0.096f), 0.552f, new float3(0.3531f, 0.552f, 0.168f), 1, DestructionKind.Brief),
            113 => new(0.4072f, 0.4072f, LandSupport.Tracked(0.1152f, 0.064f), 0.588f, new float3(0.3152f, 0.5152f, 0.1152f), 0, DestructionKind.Brief),
            115 => new(0.9f, 1.2f, LandSupport.Tracked(0.2178f, 0.144f), 1.0332f, new float3(0.45405f, 1.0332f, 0.2178f), 1, DestructionKind.Brief),
            116 => new(0.75f, 0.855f, LandSupport.Tracked(0.1815f, 0.12f), 0.8625f, new float3(0.378375f, 0.8625f, 0.1815f), 1, DestructionKind.Brief),
            118 => new(1.45f, 1.45f, LandSupport.Walker, 3.6f, new float3(2.0329f, 3.6f, 1.739275f), 1, DestructionKind.Brief),
            122 => UnitGeometry.Colossus,
            123 => new(0.662675f, 0.662675f, LandSupport.Tracked(0.152425f, 0.104f), 0.75075f, new float3(0.332963f, 0.75075f, 0.152425f), 1, DestructionKind.Brief),
            124 => new(0.56595f, 0.56595f, LandSupport.Tracked(0.1639f, 0.088f), 0.66495f, new float3(0.309925f, 0.66495f, 0.1639f), 1, DestructionKind.Brief),
            125 => new(1.1799f, 1.25f, LandSupport.Tracked(0.2783f, 0.184f), 1.1362f, new float3(0.5796f, 1.1362f, 0.2783f), 1, DestructionKind.Brief),
            126 => new(1.25f, 1.75f, LandSupport.Tracked(0.3025f, 0.2f), 1.4925f, new float3(0.644688f, 1.4925f, 0.3025f), 1, DestructionKind.Brief),
            127 => new(1f, 1.15f, LandSupport.Tracked(0.242f, 0.16f), 1.192f, new float3(0.5045f, 1.192f, 0.242f), 1, DestructionKind.Brief),
            168 => new(0.78702f, 0.90792f, LandSupport.Floating, 1.2f, new float3(0.66942f, 1.2f, 0.13884f), 0, DestructionKind.Brief),
            169 => new(0.98496f, 1.16256f, LandSupport.Floating, 1.2f, new float3(0.71616f, 1.2f, 0.23232f), 0, DestructionKind.Brief),
            _ => default
        };

        static UnitMountProfile LandMount(ushort id, bool missile) => id switch
        {
            102 => new(new float3(0f, 0.66215f, -0.07565f), new float3(0f, 0.1972f, 0.35615f), new float3(0f, 0f, 1.479f), -35.523337f, 90f),
            111 => new(new float3(0f, 0.552f, -0.096f), new float3(0f, 0f, 0f), new float3(0f, 0.117f, 1.2018f), -32.763788f, 84.439551f),
            115 => new(new float3(0f, 0.7029f, -0.3366f), new float3(0f, 0.3303f, 0f), new float3(0f, 0.406336f, 2.30445f), -36.202079f, 80.000005f),
            116 => new(new float3(0f, 0.58575f, -0.10725f), new float3(0f, 0.27675f, -0.03825f), new float3(0f, 0.501754f, 1.076014f), -71.591182f, 64.999987f),
            118 => new(new float3(0f, 2.0329f, -0.05945f), new float3(1.4529f, 0.43935f, 0.0116f), new float3(0f, 0f, 3.3843f), -46.928794f, 90f),
            123 => new(new float3(0f, 0.4862f, -0.14625f), new float3(0f, 0.26455f, 0f), new float3(0f, 0.790183f, 1.048608f), -71.874593f, 53.000002f),
            124 => new(new float3(0f, 0.4763f, -0.0803f), new float3(0f, 0.18865f, 0f), new float3(0f, 0.38446f, 0.905731f), -65.516035f, 67.000002f),
            125 => new(new float3(0f, 0.89585f, -0.10235f), new float3(0f, 0.24035f, 0.45885f), new float3(0f, 0f, 2.0907f), -32.919101f, 90f),
            126 => new(new float3(0f, 0.97625f, -0.51125f), new float3(0f, 0.51625f, 0f), new float3(0f, 0.56336f, 3.556913f), -33.484027f, 80.999994f),
            127 when missile => new(new float3(0f, 0.781f, -0.143f), new float3(0f, 0.411f, -0.016f), new float3(0f, 0.102708f, 0.483205f), -101.999955f, 78.000045f),
            127 => new(new float3(0f, 0.781f, -0.143f), new float3(0f, 0.411f, -0.016f), new float3(0f, 0.428447f, 1.244303f), -83.92787f, 71.000009f),
            _ => default
        };
    }
}

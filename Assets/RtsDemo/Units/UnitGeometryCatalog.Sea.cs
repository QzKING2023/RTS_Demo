// 由 scripts/bake_sea_geometry.py 生成。预制体与 FBX 的合并 SHA-256 74cc2bc53163e31eed01e0f86882ca07e401d53ec043b2783fea8b0f5ef59bd9
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public static partial class UnitGeometryCatalog
    {
        public static float3 NuclearHatch => new float3(-0.081f, 0.667f, -0.817f);

        public static float Draft(ushort id) => id switch
        {
            114 => 0.4f,
            117 => 0.6f,
            119 => 1.1f,
            142 => 0.8f,
            143 => 0.7f,
            144 => 1f,
            _ => 0
        };

        static UnitGeometry Sea(ushort id) => id switch
        {
            104 => new(0.3f, 1.8f, default, 0.467f, new float3(0.25f, 0.467f, 0.125f), 1, DestructionKind.Brief),
            114 => new(0.45f, 1.75f, default, 1.002f, new float3(0.826f, 1.002f, 0.326f), 3, DestructionKind.Brief),
            117 => new(0.7f, 2.45f, default, 1.32f, new float3(1.095f, 1.32f, 0.495f), 3, DestructionKind.Brief),
            119 => new(1.3f, 4.75f, default, 2.423f, new float3(1.7565f, 2.423f, 0.9065f), 2, DestructionKind.Staged),
            120 => new(0.45f, 3.5f, default, 0.762f, new float3(0.4f, 0.762f, 0.2f), 1, DestructionKind.Brief),
            142 => new(0.9f, 3.2f, default, 1.757f, new float3(1.3605f, 1.757f, 0.6605f), 4, DestructionKind.Staged),
            143 => new(2.2f, 4.1f, default, 1.602f, new float3(1.210265f, 1.602f, 0.5605f), 1, DestructionKind.Staged),
            144 => new(2.6f, 5.15f, default, 2.0335f, new float3(1.575162f, 2.0335f, 0.8255f), 2, DestructionKind.Staged),
            _ => default
        };

        public static int SeaMountCount(ushort id, int index) => (id, index) switch
        {
            (104, 0) => 1,
            (114, 0) => 2,
            (114, 1) => 1,
            (114, 2) => 1,
            (117, 0) => 2,
            (117, 1) => 1,
            (117, 2) => 1,
            (119, 0) => 3,
            (119, 1) => 2,
            (120, 0) => 1,
            (142, 0) => 2,
            (142, 1) => 2,
            (142, 2) => 2,
            (142, 3) => 2,
            (143, 0) => 1,
            (144, 0) => 2,
            (144, 1) => 2,
            _ => 0
        };

        public static UnitMountProfile SeaMount(ushort id, int index, int variant) => (id, index, variant) switch
        {
            (104, 0, 0) => new(new float3(0f, 0.197f, 1.689634f), default, default, 0, 0),
            (114, 0, 0) => new(new float3(-0.446f, 0.374f, -1.074f), default, default, 0, 0),
            (114, 0, 1) => new(new float3(0.446f, 0.374f, -1.074f), default, default, 0, 0),
            (114, 1, 0) => new(new float3(0f, 0.7157f, 0.94f), new float3(0f, 0.055728f, 0.057596f), new float3(0f, 0f, 0.424864f), -90, 90),
            (114, 2, 0) => new(new float3(0f, 0.73616f, -1.217f), new float3(0f, 0.064728f, 0.015036f), new float3(0f, 0f, 0.22912f), -90, 90),
            (117, 0, 0) => new(new float3(-0.652f, 0.574f, -1.471f), default, default, 0, 0),
            (117, 0, 1) => new(new float3(0.652f, 0.574f, -1.471f), default, default, 0, 0),
            (117, 1, 0) => new(new float3(0f, 0.975119f, 1.397f), new float3(0f, 0.06109f, 0.120912f), new float3(0f, 0f, 0.618886f), -90, 90),
            (117, 2, 0) => new(new float3(0f, 1.103634f, -1.774f), new float3(0f, 0.069527f, 0.030735f), new float3(0f, 0f, 0.280228f), -90, 90),
            (119, 0, 0) => new(new float3(0f, 1.618575f, 3.098f), new float3(0f, 0.119925f, 0.234975f), new float3(0f, 0f, 1.1193f), -90, 90),
            (119, 0, 1) => new(new float3(0f, 1.938575f, 1.804f), new float3(0f, 0.119925f, 0.234975f), new float3(0f, 0f, 1.1193f), -90, 90),
            (119, 0, 2) => new(new float3(0f, 1.624104f, -2.892f), new float3(0f, 0.126936f, 0.248712f), new float3(0f, 0f, 1.184736f), -90, 90),
            (119, 1, 0) => new(new float3(-0.733f, 1.801194f, -0.741f), new float3(0f, 0.071022f, 0.027132f), new float3(0f, 0f, 0.24738f), -90, 90),
            (119, 1, 1) => new(new float3(0.733f, 1.801194f, -0.741f), new float3(0f, 0.071022f, 0.027132f), new float3(0f, 0f, 0.24738f), -90, 90),
            (120, 0, 0) => new(new float3(0f, 0.326f, 3.341159f), default, default, 0, 0),
            (142, 0, 0) => new(new float3(-0.832f, 0.774f, -1.302f), default, default, 0, 0),
            (142, 0, 1) => new(new float3(0.832f, 0.774f, -1.302f), default, default, 0, 0),
            (142, 1, 0) => new(new float3(0f, 1.239174f, 2.046f), new float3(0f, 0.060042f, 0.134762f), new float3(0f, 0f, 0.705305f), -90, 90),
            (142, 1, 1) => new(new float3(0f, 1.404986f, 1.178f), new float3(0f, 0.06273f, 0.125656f), new float3(0f, 0f, 0.650925f), -90, 90),
            (142, 2, 0) => new(new float3(-0.409f, 1.262989f, -0.602f), new float3(0f, 0.064797f, 0.024478f), new float3(0f, 0f, 0.223181f), -90, 90),
            (142, 2, 1) => new(new float3(0.409f, 1.262989f, -0.602f), new float3(0f, 0.064797f, 0.024478f), new float3(0f, 0f, 0.223181f), -90, 90),
            (142, 3, 0) => new(new float3(-0.2025f, 1.349f, -2.086f), default, default, 0, 0),
            (142, 3, 1) => new(new float3(0.2025f, 1.349f, -2.086f), default, default, 0, 0),
            (143, 0, 0) => new(new float3(-1.842f, 1.087461f, 2.576664f), new float3(0f, 0.052243f, 0.019958f), new float3(0f, 0f, 0.18197f), -90, 90),
            (144, 0, 0) => new(new float3(-2.284f, 1.473259f, 3.235208f), new float3(0f, 0.058117f, 0.022202f), new float3(0f, 0f, 0.20243f), -90, 90),
            (144, 0, 1) => new(new float3(-2.288f, 1.514306f, -4.407f), new float3(0f, 0.062478f, 0.023868f), new float3(0f, 0f, 0.21762f), -90, 90),
            (144, 1, 0) => new(new float3(1.487f, 1.689f, -3.874f), default, default, 0, 0),
            (144, 1, 1) => new(new float3(1.151f, 1.689f, -3.874f), default, default, 0, 0),
            _ => default
        };
    }
}

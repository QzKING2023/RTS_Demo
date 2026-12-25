// 由 scripts/bake_building_geometry.py 生成。预制体、FBX 与改装库 SHA-256 6a2ebc9c38ed6cfbe2b8d63f711011a7d017776c9bf9c619da13b3e391448a3f
using Unity.Mathematics;

namespace RtsDemo.Units
{
    public static partial class UnitGeometryCatalog
    {
        public static int BuildingSide(ushort id) => id switch
        {
            107 or 109 or 148 or 154 or 157 or 172 or 173 => 1,
            145 or 146 or 149 or 150 or 151 or 152 or 155 or 156 or 158 or 159 or 164 or 166 or 170 or 174 => 2,
            108 or 147 or 153 or 160 or 162 or 165 or 167 or 171 => 3,
            161 or 163 or 175 => 5,
            _ => 0
        };

        static UnitGeometry Building(ushort id, int tier, bool water, float radius) => id switch
        {
            107 => Structure(radius, 0.115425f, 0.64416f, 1.2f, water ? radius * FloatOffset : 0, 0),
            109 => Structure(radius, 0.135f, 1.248667f, 1.2f, water ? radius * FloatOffset : 0, 0),
            108 => Structure(radius, 0.238667f, 2.408667f, 4f, water ? radius * FloatOffset : 0, 0),
            145 => Structure(radius, 0.338667f, 1.521333f, 2.6f, water ? radius * FloatOffset : 0, 1),
            146 => Structure(radius, 0.338667f, 1.70784f, 2.6f, water ? radius * FloatOffset : 0, 1),
            147 => Structure(radius, 0.508f, 2.886f, 4f, water ? radius * FloatOffset : 0, 1),
            148 => Structure(radius, 0.159731f, 1.078347f, 1.2f, water ? radius * FloatOffset : 0, 1),
            149 => Structure(radius, 0.319463f, 2.038027f, 2.6f, water ? radius * FloatOffset : 0, 1),
            150 => Structure(radius, 0.319463f, 2.208693f, 2.6f, water ? radius * FloatOffset : 0, 1),
            151 => Structure(radius, 0.268f, 1.591757f, 2.6f, water ? -0.24f : 0, 1),
            152 => Structure(radius, 0.268f, 1.456448f, 2.6f, water ? -0.24f : 0, 1),
            153 => Structure(radius, 0.402f, 2.155684f, 4f, water ? -0.36f : 0, 1),
            154 => Structure(radius, 0.167333f, 0.666667f, 1.2f, water ? radius * FloatOffset : 0, 0),
            155 => Structure(radius, 0.334667f, 1.182667f, 2.6f, water ? radius * FloatOffset : 0, 0),
            156 => Structure(radius, 0.334667f, 1.472f, 2.6f, water ? radius * FloatOffset : 0, 0),
            157 => Structure(radius, 0.051333f, 0.465333f, 1.2f, water ? -0.12f : 0, 0),
            158 => Structure(radius, 0.102667f, 1.108f, 2.6f, water ? -0.24f : 0, 0),
            159 => Structure(radius, 0.102667f, 1.324f, 2.6f, water ? -0.24f : 0, 0),
            160 => Structure(radius, 0.464f, 2.442f, 4f, water ? radius * FloatOffset : 0, 1),
            161 => Structure(radius, 0.773333f, 5.036667f, 6.6f, water ? radius * FloatOffset : 0, 1),
            162 => Structure(radius, 0.484f, 1.43f, 4f, water ? radius * FloatOffset : 0, 0),
            163 => Structure(radius, 0.806667f, 2.903333f, 6.6f, water ? radius * FloatOffset : 0, 0),
            164 => Structure(radius, 0.314667f, 1.958667f, 2.6f, water ? radius * FloatOffset : 0, 0),
            165 => Structure(radius, 0.472f, 3.29f, 4f, water ? radius * FloatOffset : 0, 0),
            166 => Structure(radius, 0.342667f, 2.68796f, 2.6f, water ? radius * FloatOffset : 0, 0),
            167 => Structure(radius, 0.514f, 4.537365f, 4f, water ? radius * FloatOffset : 0, 0),
            170 => Structure(radius, 0.430703f, 2.149333f, 2.6f, water ? radius * FloatOffset : 0, 0),
            171 => Structure(radius, 0.606418f, 2.830667f, 4f, water ? radius * FloatOffset : 0, 0),
            172 when tier == 3 => Structure(radius, 0.195f, 0.908333f, 1.2f, water ? radius * FloatOffset : 0, 0),
            172 when tier == 2 => Structure(radius, 0.195f, 0.758333f, 1.2f, water ? radius * FloatOffset : 0, 0),
            172 => Structure(radius, 0.195f, 0.608333f, 1.2f, water ? radius * FloatOffset : 0, 0),
            173 when tier == 3 => Structure(radius, 0.204667f, 1.004667f, 1.2f, water ? radius * FloatOffset : 0, 0),
            173 when tier == 2 => Structure(radius, 0.204667f, 0.866f, 1.2f, water ? radius * FloatOffset : 0, 0),
            173 => Structure(radius, 0.204667f, 0.727333f, 1.2f, water ? radius * FloatOffset : 0, 0),
            174 => Structure(radius, 0.438667f, 1.956f, 2.6f, water ? radius * FloatOffset : 0, 0),
            175 => Structure(radius, 0.075f, 3.551333f, 6.6f, water ? radius * FloatOffset : 0, 0),
            _ => default
        };

        static UnitMountProfile BuildingMount(ushort id) => id switch
        {
            145 => new(new float3(0f, 0.761333f, 0f), new float3(0f, 0.378667f, 0.194667f), new float3(0f, 0f, 1.114667f), -90f, 90f),
            146 => new(new float3(0f, 0.885333f, 0f), new float3(0f, 0.378667f, 0.176f), new float3(0f, 0f, 1.114667f), -90f, 90f),
            147 => new(new float3(0f, 1.408f, 0f), new float3(0f, 0.568f, 0.264f), new float3(0f, 0f, 1.672f), -90f, 90f),
            148 => new(new float3(0f, 0.578667f, 0f), new float3(0f, 0.34f, 0f), new float3(0f, 0.489555f, 0.425563f), -139.000003f, 40.999997f),
            149 => new(new float3(0f, 1.038667f, 0f), new float3(0f, 0.68f, 0f), new float3(0f, 0.862023f, 0.803849f), -136.999993f, 43.000007f),
            150 => new(new float3(0f, 1.209333f, 0f), new float3(0f, 0.68f, 0f), new float3(0f, 0.941234f, 0.63487f), -146.000015f, 33.999985f),
            151 => new(new float3(0f, 0.634667f, 0f), new float3(0f, 0f, 0f), new float3(0f, 0.533333f, 1.036f), 0, 0),
            152 => new(new float3(0f, 0.681333f, 0f), new float3(0f, 0f, 0f), new float3(0f, 0.441333f, 1.026667f), 0, 0),
            153 => new(new float3(0f, 1.084f, 0f), new float3(0f, 0f, 0f), new float3(0f, 0.616f, 1.458667f), 0, 0),
            160 => new(new float3(0f, 1.17f, 0f), new float3(0f, 0.902f, -0.204f), new float3(0f, 1.534284f, 1.894682f), -129.000014f, 50.999986f),
            161 => new(new float3(0f, 2.033333f, 0f), new float3(0f, 1.65f, -0.486667f), new float3(0f, 3.32335f, 3.209323f), -135.999986f, 44.000014f),
            _ => default
        };

        static UnitMountProfile FortressMount(int index) => index switch
        {
            0 => new(new float3(0f, 3.752667f, 0.02f), default, new float3(0f, 0.355333f, 1.471333f), 0, 0),
            1 => new(new float3(0f, 3.840427f, 0.513152f), default, default, 0, 0),
            _ => default
        };

        // 发射井与反导设施独立于常规炮位。拦截仍按防区进入时刻结算。
        public static float3 StrategicPort(ushort id) => id switch
        {
            162 => new float3(0f, 1.414f, 0f),
            163 => new float3(0f, 2.733333f, 0f),
            164 => new float3(0f, 1.732f, 0f),
            165 => new float3(0f, 3.18f, 0f),
            _ => default
        };
    }
}

#ifndef RTS_UNIT_MATERIAL
#define RTS_UNIT_MATERIAL
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
CBUFFER_START(UnityPerMaterial)
    float4 _SeatColor, _VisualParams, _RtsTankState;
    float4 _PassageMin, _PassageMax;
    float4 _RtsConstruction;
    float4 _CoastSun, _Edge, _Ink, _Wreck, _CoastHaze;
    float4 _Damage;
    float4 _RtsArmyFlags;
    float _RtsLampBoost;
    float _RtsTankSilhouette;
    float _RtsFactory, _RtsFactorySilhouette;
    float4 _RtsCutterState;
    float _RtsCutterSilhouette;
    float _RtsColossusSilhouette;
    float4 _RtsColossusState;
CBUFFER_END
#include "../Coast.hlsl"

#ifdef UNITY_DOTS_INSTANCING_ENABLED
    UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
        UNITY_DOTS_INSTANCED_PROP(float4, _SeatColor)
        UNITY_DOTS_INSTANCED_PROP(float4, _VisualParams)
        UNITY_DOTS_INSTANCED_PROP(float4, _RtsTankState)
        UNITY_DOTS_INSTANCED_PROP(float4, _RtsArmyFlags)
        UNITY_DOTS_INSTANCED_PROP(float4, _RtsCutterState)
    UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
    #define RTS_SEAT UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SeatColor).rgb
    #define RTS_VISUAL UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _VisualParams)
    #define RTS_STATE UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _RtsTankState)
    #define RTS_DAMAGE float2(RTS_STATE.x, 0)
    #define RTS_LAMP RTS_STATE.y
    #define RTS_ARMY UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _RtsArmyFlags)
    #define RTS_CUTTER UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _RtsCutterState)
    #define RTS_FLASH RTS_STATE.w
#else
    #define RTS_SEAT _SeatColor.rgb
    #define RTS_VISUAL _VisualParams
    #define RTS_DAMAGE _Damage.xy
    #define RTS_LAMP _RtsLampBoost
    #define RTS_ARMY _RtsArmyFlags
    #define RTS_CUTTER _RtsCutterState
    #define RTS_FLASH _Damage.w
#endif

#define RTS_TANK RTS_ARMY.x

// 三个通道都用未经描边偏移或阴影偏移的世界坐标。扫描面以上只保留全息网格。
// z 为 2 时整座工地都是固定网格，既无随进度移动的边缘，也无出力闪动。
void ClipConstruction(float3 world)
{
    if (_RtsConstruction.z == 0) return;
    float height = (world.y - _RtsConstruction.x) * _RtsConstruction.y;
    if (_RtsConstruction.z > 1 || height > .016)
    {
        float2 cell = frac(float2(world.y * 12, (world.x + world.z) * 6) * _RtsConstruction.y);
        clip(.19 - min(cell.x, cell.y));
    }
}

struct PartVertex
{
    float3 position : POSITION;
    float3 normal : NORMAL;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
#endif

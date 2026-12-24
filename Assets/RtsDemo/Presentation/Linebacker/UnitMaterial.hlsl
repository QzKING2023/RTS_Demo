#ifndef RTS_UNIT_MATERIAL
#define RTS_UNIT_MATERIAL
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
CBUFFER_START(UnityPerMaterial)
    float4 _SeatColor, _VisualParams, _RtsTankState;
    float4 _PassageMin, _PassageMax;
    float4 _CoastSun, _Edge, _Ink, _Wreck, _CoastHaze;
    float4 _Damage;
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
    UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
    #define RTS_SEAT UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SeatColor).rgb
    #define RTS_VISUAL UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _VisualParams)
    #define RTS_STATE UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _RtsTankState)
    #define RTS_DAMAGE float2(RTS_STATE.x, 0)
    #define RTS_LAMP RTS_STATE.y
    // 目前只有 T1 轻型坦克的中景部件提供这组实例数据。
    #define RTS_TANK 1
    #define RTS_FLASH RTS_STATE.w
#else
    #define RTS_SEAT _SeatColor.rgb
    #define RTS_VISUAL _VisualParams
    #define RTS_DAMAGE _Damage.xy
    #define RTS_LAMP _RtsLampBoost
    #define RTS_TANK _Damage.z
    #define RTS_FLASH _Damage.w
#endif

struct PartVertex
{
    float3 position : POSITION;
    float3 normal : NORMAL;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
#endif

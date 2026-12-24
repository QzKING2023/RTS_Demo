#ifndef RTS_SPECTATOR_SHADOWS
#define RTS_SPECTATOR_SHADOWS
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
TEXTURE2D(_RtsBlockingHeight);
SAMPLER(sampler_RtsBlockingHeight);
float4 _RtsShadowScale;

half SpectatorSunlight(float3 world, bool water, out half terrain)
{
    terrain = 1;
    if (_RtsShadowScale.z < .5) return 1;
    float2 uv = world.xz * _RtsShadowScale.xy;
    float height = SAMPLE_TEXTURE2D_LOD(_RtsBlockingHeight, sampler_RtsBlockingHeight, uv, 0).r;
    terrain = 1 - .68 * smoothstep(.06, .28, height - world.y);
    half dynamicLight = 1;
    if (_MAIN_LIGHT_SHADOWS || _MAIN_LIGHT_SHADOWS_CASCADE || _MAIN_LIGHT_SHADOWS_SCREEN)
    {
        float4 coord = TransformWorldToShadowCoord(world, water);
        dynamicLight = lerp(SampleMainLightRealtimeShadow(coord, water), 1, GetMainLightShadowFade(world));
    }
    return min(terrain, dynamicLight);
}

half SpectatorSunlight(float3 world, bool water)
{
    half terrain;
    return SpectatorSunlight(world, water, terrain);
}
#endif

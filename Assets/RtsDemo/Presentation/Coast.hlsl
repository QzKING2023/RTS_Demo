#ifndef RTS_COAST_INCLUDED
#define RTS_COAST_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

// Same coordinates across adjacent tiles and both banks of a ramp.
float Grain(float2 cell)
{
    float3 p = frac(cell.xyx * float3(.1031, .1030, .0973));
    p += dot(p, p.yzx + 33.33);
    return frac((p.x + p.y) * p.z);
}

float Noise(float2 p)
{
    float2 cell = floor(p), t = frac(p);
    t = t * t * (3 - 2 * t);
    return lerp(lerp(Grain(cell), Grain(cell + float2(1,0)), t.x),
                lerp(Grain(cell + float2(0,1)), Grain(cell + 1), t.x), t.y);
}

#ifndef RTS_UNIT_MATERIAL
float3 _CoastHaze;
#endif
float _CoastSeconds;
float4 _RtsDaylight;

half3 DaylightTint(half3 color)
{
    return color * lerp(half3(1, 1, 1), _RtsDaylight.rgb, _RtsDaylight.a);
}

half3 Atmosphere(half3 color, float3 p)
{
    float fog = smoothstep(12, 120, distance(_WorldSpaceCameraPos, p));
    return DaylightTint(lerp(color, _CoastHaze.rgb, fog * .64 * (1 - UNITY_MATRIX_P._m33)));
}
#endif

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
float4 _RtsSkyLight;  // xyz 指向日月，w 为远雾上限，零沿用旧地图表现。
float4 _RtsSkySource; // rgb 为调色板光色，w 为成云阈值。

half3 DaylightTint(half3 color)
{
    return color * lerp(half3(1, 1, 1), _RtsDaylight.rgb, _RtsDaylight.a);
}

half3 DirectionalHaze(half3 haze, float3 ray)
{
    float facing = saturate(dot(ray, _RtsSkyLight.xyz));
    return lerp(haze, _RtsSkySource.rgb, .45 * facing * facing);
}

half3 Atmosphere(half3 color, float3 p)
{
    float3 ray = p - _WorldSpaceCameraPos;
    float range = length(ray);
    float fog = smoothstep(12, 120, range);
    float perspective = 1 - saturate(UNITY_MATRIX_P._m33);
    if (_RtsSkyLight.w <= 0)
        return DaylightTint(lerp(color, _CoastHaze.rgb, fog * .64 * perspective));

    // 镜头拉远时距离也在增大，提前淡出，避免整片战场蒙雾。
    half3 haze = DirectionalHaze(_CoastHaze.rgb, ray / max(range, .001));
    return DaylightTint(lerp(color, haze, fog * _RtsSkyLight.w * perspective * perspective));
}
#endif

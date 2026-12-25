Shader "RtsDemo/CanalWater"
{
    Properties
    {
        _Extinction ("Extinction per metre", Range(0, .2)) = .075
        _MaxOpacity ("Maximum opacity", Range(0, 1)) = .84
        [HideInInspector] _SwellWave ("Swell", Vector) = (0,0,0,0)
        [HideInInspector] _ChopWave ("Chop", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-11" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZTest LEqual
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "../Coast.hlsl"
            #include "../SpectatorShadows.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Lagoon, _OpenWater;
                float4 _SwellWave, _ChopWave;
                float _Extinction, _MaxOpacity;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 world : TEXCOORD0;
                float depth : TEXCOORD1;
                float2 slope : TEXCOORD2;
            };

            Varyings Vert(float3 positionOS : POSITION, float2 bed : TEXCOORD0)
            {
                Varyings o;
                o.world = TransformObjectToWorld(positionOS);
                float2 phase = float2(dot(_SwellWave.xy, o.world.xz), dot(_ChopWave.xy, o.world.xz))
                    - float2(_SwellWave.z, _ChopWave.z) * _CoastSeconds;
                float2 amplitude = float2(_SwellWave.w, _ChopWave.w) * bed.y;
                float rise = dot(amplitude, sin(phase));
                float2 derivative = amplitude * cos(phase);
                o.slope = derivative.x * _SwellWave.xy + derivative.y * _ChopWave.xy;
                o.world.y += rise;
                o.positionCS = TransformWorldToHClip(o.world);
                o.depth = bed.x + rise;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                clip(i.depth);
                // 与自由相机的混合投影共用虚拟视点，正交极限取平行视线。水面两侧连续。
                float3 eye = (_WorldSpaceCameraPos - i.world) * (-UNITY_MATRIX_P._m32)
                    + UNITY_MATRIX_V[2].xyz * UNITY_MATRIX_P._m33;
                float3 normal = normalize(float3(-i.slope.x, 1, -i.slope.y));
                float3 view = SafeNormalize(eye);
                float cosine = abs(dot(view, normal));
                float path = i.depth * rsqrt(.0625 + .9375 * view.y * view.y);
                float loss = 1 - exp(-_Extinction * path);
                float grazing = pow(saturate(1 - cosine), 4);
                float opacity = _MaxOpacity * lerp(loss, 1, .32 * grazing * smoothstep(0, .6, i.depth));

                float2 p = i.world.xz;
                p.y += .26 * p.x;
                float swell = Noise(.22 * p + .04 * _CoastSeconds);
                float ripple = Noise(p * float2(1.6, 13) + float2(.38, .65) * _CoastSeconds);
                float glint = smoothstep(.79, .96, ripple) * smoothstep(.42, .77, swell);
                half3 sea = lerp(_Lagoon.rgb, _OpenWater.rgb, loss);
                sea = sea * (.68 + .43 * swell + .18 * ripple) + .23 * glint;
                sea *= 1 + dot(i.slope, float2(1.1, 1.45));
                sea *= lerp(.38, 1, SpectatorSunlight(i.world, true));
                return half4(Atmosphere(sea, i.world), opacity);
            }
            ENDHLSL
        }
    }
}

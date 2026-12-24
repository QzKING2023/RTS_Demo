Shader "RtsDemo/BattlefieldUnlitOverlay"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-10" "RenderType" = "Transparent" }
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
            #include "Coast.hlsl"
            #include "SpectatorShadows.hlsl"

            float _HideMarkers;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 style : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 wave : TEXCOORD0;
                float3 world : TEXCOORD1;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.color.a *= 1 - _HideMarkers * input.style.y;
                output.world = TransformObjectToWorld(input.positionOS.xyz);
                output.wave = float3(input.positionOS.xz, input.style.x);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (input.wave.z < .5) return half4(Atmosphere(input.color.rgb, input.world), input.color.a);
                float2 p = input.wave.xy;
                p.y += .26 * p.x;
                float wind = _CoastSeconds;
                float swell = Noise(.22 * p + .04 * wind);
                float ripple = Noise(p * float2(1.6, 13) + float2(.38, .65) * wind);
                float glint = smoothstep(.79, .96, ripple) * smoothstep(.42, .77, swell);
                half3 sea = input.color.rgb * (.68 + .43 * swell + .18 * ripple) + .23 * glint;
                sea *= lerp(.38, 1, SpectatorSunlight(input.world, true));
                return half4(Atmosphere(sea, input.world), input.color.a);
            }
            ENDHLSL
        }
    }
}

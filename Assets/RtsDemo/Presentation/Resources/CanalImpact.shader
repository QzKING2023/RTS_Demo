Shader "RtsDemo/CanalImpact"
{
    Properties { _Ripple ("Shield ripple", Float) = 0 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+10" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float _Ripple;
            CBUFFER_END
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };
            Varyings Vert(float3 positionOS : POSITION, float2 uv : TEXCOORD0, half4 color : COLOR)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.uv = uv * 2 - 1;
                o.color = color;
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float r = length(i.uv);
                float soft = 1 - smoothstep(.34, 1, r);
                float rim = 1 - smoothstep(.035, .14, abs(r - .84));
                float echo = 1 - smoothstep(.02, .1, abs(r - .57));
                return half4(i.color.rgb, i.color.a * lerp(soft, rim + .44 * echo, _Ripple));
            }
            ENDHLSL
        }
    }
}

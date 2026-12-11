Shader "RtsDemo/UnitDotsUnlit"
{
    Properties
    {
        _SeatColor ("Seat Color", Vector) = (1, 1, 1, 1)
        _VisualParams ("Visual Parameters", Vector) = (1, 0, 0, 0)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            ZTest LEqual
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ DOTS_INSTANCING_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SeatColor;
                float4 _VisualParams;
            CBUFFER_END

            #ifdef UNITY_DOTS_INSTANCING_ENABLED
                UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
                    UNITY_DOTS_INSTANCED_PROP(float4, _SeatColor)
                    UNITY_DOTS_INSTANCED_PROP(float4, _VisualParams)
                UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)
            #endif

            struct Attributes
            {
                float3 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS);
                #ifdef UNITY_DOTS_INSTANCING_ENABLED
                    float4 seat = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SeatColor);
                    float4 visual = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _VisualParams);
                #else
                    float4 seat = _SeatColor;
                    float4 visual = _VisualParams;
                #endif
                half3 active = lerp(input.color.rgb, seat.rgb, input.uv.x);
                output.color = half4(lerp(active,seat.rgb,visual.y),input.color.a * visual.x);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                if (input.color.a <= 0.001)
                    discard;
                return input.color;
            }
            ENDHLSL
        }
    }
}

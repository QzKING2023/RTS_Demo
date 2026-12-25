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
                nointerpolation float side : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings Vert(Attributes input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Varyings output;
                output.side = input.uv.y;
                #ifdef UNITY_DOTS_INSTANCING_ENABLED
                    float4 seat = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _SeatColor);
                    float4 visual = UNITY_ACCESS_DOTS_INSTANCED_PROP_WITH_DEFAULT(float4, _VisualParams);
                #else
                    float4 seat = _SeatColor;
                    float4 visual = _VisualParams;
                #endif
                // 仅坦克临界图标传入负值。主体最低点为 -.68，-.75 以下的阶位条保持水平。
                float3 position = input.positionOS;
                if (visual.y < 0 && position.y > -.75)
                {
                    float2 rowY = visual.zw;
                    position.xy = float2(dot(position.xy, float2(-visual.y, visual.z)), dot(position.xy, rowY));
                    // 只用外沿到阶位条之间的余量下移整个主体，所有顶点共用相同偏移。
                    float extent = max(dot(abs(rowY), float2(.8, .48)), dot(abs(rowY), float2(.6, .68)));
                    position.y -= clamp(.679 - extent, 0, .13);
                }
                output.positionCS = TransformObjectToHClip(position);
                half3 active = lerp(input.color.rgb, seat.rgb, input.uv.x);
                output.color = half4(lerp(active,seat.rgb,saturate(visual.y)),input.color.a * visual.x);
                // 通用艇体自带深色边线。只提亮边线，保留模型淡出，负 y 的图标另用 zw。
                if (visual.y >= 0 && visual.w > .5)
                {
                    half ink = 1 - smoothstep(.08, .16, max(input.color.r, max(input.color.g, input.color.b)));
                    output.color.rgb = lerp(output.color.rgb, seat.rgb, .55 * ink);
                    output.color.a *= 1 + .35 * ink * (1 - visual.x);
                }
                return output;
            }

            half4 Frag(Varyings input, FRONT_FACE_TYPE front : FRONT_FACE_SEMANTIC) : SV_Target
            {
                // Closed hull faces use UV.y = -1. With depth writes off the far walls
                // would otherwise show through the near ones. Flat layers stay two-sided.
                if (input.color.a <= 0.001 || (input.side == -1 && !IS_FRONT_VFACE(front, true, false)))
                    discard;
                return input.color;
            }
            ENDHLSL
        }
    }
}

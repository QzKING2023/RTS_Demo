Shader "RtsDemo/CanalProduction"
{
    Properties
    {
        _Tint ("Line color", Color) = (1,1,1,1)
        _Scan ("Progress, bottom, inverse height, ring", Vector) = (0,0,1,0)
        _ScanAxis ("Line up", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent+10" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float4 _Tint;
                float4 _Scan;
                float4 _ScanAxis;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 samplePoint : TEXCOORD0;
            };
            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(positionOS);
                o.positionCS = TransformWorldToHClip(world);
                o.samplePoint = float3(positionOS.xz, (dot(world, _ScanAxis.xyz) - _Scan.y) * _Scan.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.samplePoint.xy;
                if (_Scan.w > .5)
                {
                    float d = abs(length(p) - .92);
                    float edge = max(.005, fwidth(d));
                    float coverage = 1 - smoothstep(.04 - edge, .04 + edge, d);
                    float angle = frac(atan2(p.x, p.y) / TWO_PI + 1);
                    float filled = step(angle, _Scan.x);
                    return half4(lerp(_Tint.rgb, 1, .32 * filled), coverage * lerp(.26, .98, filled));
                }
                float h = saturate(i.samplePoint.z);
                float band = 1 - smoothstep(.012, .045, abs(h - _Scan.x));
                float stripes = .5 + .5 * cos(h * 18 * TWO_PI);
                float solid = step(h, _Scan.x);
                return half4(lerp(_Tint.rgb, 1, .22 + .55 * band + .12 * stripes),
                    saturate(.12 + .34 * solid + .17 * stripes + .55 * band));
            }
            ENDHLSL
        }
    }
}

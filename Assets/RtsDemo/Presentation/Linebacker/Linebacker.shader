Shader "RtsDemo/Linebacker"
{
    Properties
    {
        _Occlusion ("Contact occlusion", 2D) = "white" {}
        _Paints ("Palette", 2D) = "white" {}
        _SeatColor ("Seat", Vector) = (1, 1, 1, 1)
        _VisualParams ("Visibility", Vector) = (1, 0, 0, 0)
        _CoastSun ("Sun", Vector) = (1, 1, 1, 1)
        _CoastHaze ("Haze", Vector) = (1, 1, 1, 1)
        _Ink ("Outline", Vector) = (0, 0, 0, 1)
        _Wreck ("Wreckage", Vector) = (1, 1, 1, 1)
        _Edge ("Exposed edge", Vector) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "../Coast.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            TEXTURE2D(_Occlusion);
            SAMPLER(sampler_Occlusion);
            TEXTURE2D(_Paints);
            SAMPLER(sampler_Paints);
            float3 _CoastSun, _SeatColor, _Edge, _Ink, _Wreck;
            float4 _VisualParams, _PassageMin, _PassageMax;
            float2 _Damage;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 finish : TEXCOORD1;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 local : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float4 uv : TEXCOORD3;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world = TransformObjectToWorld(v.position);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.local = v.position;
                o.uv = float4(v.uv, v.finish);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (_VisualParams.x < 1) clip(_VisualParams.x - Grain(i.position.xy));
                // 只对有实际离厂通行的建筑生效，保留通道外的墙板和装配台。
                if (_PassageMin.w > 0)
                {
                    float3 outside = max(_PassageMin.xyz - i.world, i.world - _PassageMax.xyz);
                    clip(max(outside.x, max(outside.y, outside.z)));
                }

                half index = floor(i.uv.z * 16);
                half seat = index == 7 || index == 10;
                half lamp = index >= 9 && index <= 11;
                half metal = index == 4 || index >= 12;
                half nearPart = saturate(i.uv.w);
                half edge = saturate(i.uv.w - 1);
                half3 paint = SAMPLE_TEXTURE2D(_Paints, sampler_Paints, float2(i.uv.z, .5)).rgb;
                paint = lerp(paint, SRGBToLinear(_SeatColor), seat);
                half ao = SAMPLE_TEXTURE2D(_Occlusion, sampler_Occlusion, i.uv.xy).r;
                ao = lerp(1, .31 + .69 * ao, nearPart);
                half3 n = normalize(i.normal);
                half3 sun = normalize(float3(-60, 73, 32));
                half3 eye = GetWorldSpaceNormalizeViewDir(i.world);
                half3 key = .48 + .17 * n.y + .69 * _CoastSun * saturate(dot(n, sun));
                half glint = pow(saturate(dot(n, normalize(sun + eye))), lerp(23, 55, metal));
                half rim = pow(1 - saturate(dot(eye, n)), 4);

                // Object space keeps flecks still when a plate moves.
                float2 p = i.local.xz + i.local.y * float2(.7, -.4);
                half detail = saturate(1 - length(fwidth(p)) * 43);
                half wear = smoothstep(.69, .87, Noise(p * 54));
                paint = lerp(paint, _Edge, edge * (.045 + .22 * wear * detail));
                half3 color = paint * key + _CoastSun * glint * (.035 + edge * .11 + metal * .14);
                color += _Edge * rim * (.036 + metal * .09);
                color = lerp(color, paint * (.78 + .36 * key), seat);
                color *= ao;
                color = lerp(color, paint * 1.4 + .1 * _Edge, lamp);
                color = lerp(color, _Ink, (1 - nearPart) * rim * .86);
                color = lerp(color, _Wreck * key * ao, _Damage.y);
                color += _CoastSun * (.35 * _Damage.x + .45 * saturate(1 - abs(_Damage.y * 6 - 1)));
                color *= 1 - .9 * _Damage.y;
                return half4(Atmosphere(color, i.world), 1);
            }
            ENDHLSL
        }
    }
}

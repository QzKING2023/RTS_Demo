Shader "RtsDemo/Linebacker"
{
    Properties
    {
        _Markings ("Stencil masks", 2D) = "black" {}
        _SeatColor ("Seat", Vector) = (1, 1, 1, 1)
        _VisualParams ("Visibility", Vector) = (1, 0, 0, 0)
        _CoastSun ("Sun", Vector) = (1, 1, 1, 1)
        _CoastHaze ("Haze", Vector) = (1, 1, 1, 1)
        _Edge ("Bare metal", Vector) = (1, 1, 1, 1)
        _Amber ("Service paint", Vector) = (1, 1, 1, 1)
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

            TEXTURE2D(_Markings);
            SAMPLER(sampler_Markings);
            float3 _CoastSun, _SeatColor, _Edge, _Amber;
            float4 _VisualParams;
            float2 _Damage;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                half3 color : COLOR;
                float3 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                float3 paint : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float3 uv : TEXCOORD3;
                half3 color : COLOR;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.world = TransformObjectToWorld(v.position);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.paint = v.position;
                o.uv = v.uv;
                o.color = SRGBToLinear(v.color);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (_VisualParams.x < 1) clip(_VisualParams.x - Grain(i.position.xy));

                // The mask contains coverage, independent of the match palette.
                half4 mask = SAMPLE_TEXTURE2D(_Markings, sampler_Markings, i.uv.xy);
                half3 paint = i.color * (1 - .95 * mask.g);
                paint = lerp(paint, _Edge, mask.b);
                paint = lerp(paint, _Amber, mask.a);
                half3 n = normalize(i.normal);
                half3 sun = normalize(float3(-60, 73, 32));
                half3 eye = GetWorldSpaceNormalizeViewDir(i.world);
                half3 key = .47 + .13 * n.y + .58 * _CoastSun * saturate(dot(n, sun));
                half glint = pow(saturate(dot(n, normalize(sun + eye))), 20);
                half edge = i.uv.z;

                // Small flecks expose metal on the bevels only. Anchor them in the part's own space.
                float2 p = i.paint.xz + i.paint.y * float2(.7, -.4);
                half wear = smoothstep(.69, .87, Noise(p * 54));
                half detail = saturate(1 - length(fwidth(p)) * 45);
                paint = lerp(paint, _Edge, edge * (.055 + .22 * wear * detail));
                half3 color = paint * key + _CoastSun * glint * (.025 + edge * .1);
                color = lerp(color, SRGBToLinear(_SeatColor) * (.73 + .36 * key), mask.r);
                color += _CoastSun * (.35 * _Damage.x + .45 * saturate(1 - abs(_Damage.y * 6 - 1)));
                color *= 1 - .9 * _Damage.y;
                return half4(Atmosphere(color, i.world), 1);
            }
            ENDHLSL
        }
    }
}

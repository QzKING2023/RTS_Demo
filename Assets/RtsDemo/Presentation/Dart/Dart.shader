Shader "RtsDemo/Dart"
{
    Properties
    {
        _SeatColor ("Seat", Vector) = (1,1,1,1)
        _VisualParams ("Visual parameters", Vector) = (1,0,0,0)
        _Pulse ("Time, fire, hit, death", Vector) = (0,0,0,0)
        _Pearl ("Highlights", Color) = (1,1,1,1)
        _Ink ("Ink", Color) = (0,0,0,1)
        _Sun ("Daylight", Color) = (1,1,1,1)
        _Glass ("Lens", Float) = 0
        _Write ("Write depth", Float) = 1
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Cull Back
            ZWrite [_Write]
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SeatColor, _VisualParams, _Pulse;
                float4 _Ink, _Pearl, _Sun;
                float _Glass, _Write;
            CBUFFER_END

            struct Vertex
            {
                float3 p : POSITION;
                float3 n : NORMAL;
                float3 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 style : TEXCOORD1;
            };

            struct Interpolators
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                float3 cut : TEXCOORD2;
                float3 face : TEXCOORD3;
                half3 tint : COLOR;
            };

            float3 PaletteRGB(float3 rgb)
            {
                #if defined(UNITY_COLORSPACE_GAMMA)
                    return rgb;
                #else
                    return SRGBToLinear(rgb);
                #endif
            }

            Interpolators Vert(Vertex v)
            {
                Interpolators o;
                o.positionWS = TransformObjectToWorld(v.p);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.n);
                o.face = float3(v.uv, v.style.x);
                o.cut = v.p;
                o.tint = PaletteRGB(v.color);
                return o;
            }

            // The clear lens samples an analytic inner light along its refracted
            // ray. This needs no scene capture or access to hidden geometry.
            float4 Eclipse(float3 n, float3 view, float3 seat)
            {
                float facing = saturate(dot(n,view));
                float edge = pow(1 - facing, 3);
                float3 local = TransformWorldToViewDir(n);
                float focus = _Pulse.y;
                if (_Glass > .5)
                {
                    float3 ray = TransformWorldToViewDir(refract(-view, n, .72));
                    float3 inner = local + .43 * ray;
                    float band = 1 - smoothstep(.007, .033, abs(length(inner.xy) - .76));
                    float shine = pow(saturate(dot(ray, normalize(float3(.22, -.16, -.96)))), 220);
                    return float4(seat + _Pearl.rgb * (band + shine),
                        saturate(.026 + .92 * edge + .65 * band + .29 * shine + .08 * focus));
                }
                float twinkle = .8 + .14 * sin(4.5 * _Pulse.x) + focus;
                float star = abs(local.x * local.y) + .026 * length(local.xy);
                float rays = 1 - smoothstep(.001, .014 * twinkle, star);
                float rim = 1 - smoothstep(.12, .29, facing);
                float light = 1 - smoothstep(.12, .79, length(local.xy));
                float3 color = _Ink.rgb + seat * (1.4 * edge + light * (.084 + .78 * focus));
                return float4(color + _Pearl.rgb * (rim + rays * twinkle), 1);
            }

            float Band(float x, float center, float width)
            {
                float aa = max(.001, fwidth(x) * .6);
                return 1 - smoothstep(width - aa, width + aa, abs(x - center));
            }

            float3 Facet(Interpolators i, float3 n, float3 view, float3 seat)
            {
                // Match the coastal key. The narrow reflection moves with the camera.
                float sun = saturate(dot(n, normalize(float3(-60,73,32))));
                float3 color = i.tint * (.5 + .13 * n.y + .62 * _Sun.rgb * sun);
                float3 refl = reflect(-view, n);
                float glint = dot(refl, float3(-.29, .78, .31)) - .21;
                float sheen = exp2(-54 * glint * glint) + .32 * pow(1 - saturate(dot(n, view)), 3);
                color += (.14 * _Pearl.rgb + .035 * seat) * sheen;

                float t = i.face.y;
                float u = i.face.x / max(.0001, 1 - t);
                float detail = 1 - smoothstep(.03, .18, fwidth(u));
                float3 cell = float3(i.cut.x + .48 * i.cut.z, i.cut.y - .37 * i.cut.z, 0) * 8;
                cell.z = cell.x - cell.y;
                float3 gridDistance = abs(frac(cell + .5) - .5) / max(.001, fwidth(cell));
                float grid = 1 - smoothstep(.04, .7, min(gridDistance.x, min(gridDistance.y, gridDistance.z)));
                float wave = pow(.5 + .5 * cos(5 * i.cut.z - 2.7 * _Pulse.x), 14);
                color *= 1 - detail * grid * .16;
                color += detail * wave * seat * (.024 + .072 * grid);

                // Face coordinates run from crest to side (u) and waist to tip (t).
                // Lighted cuts stay crisp on both mirrored wings as their widths change.
                float style = i.face.z;
                if (style > .5)
                {
                    float dark = step(1.5, style);
                    float width = lerp(.093, .255, dark);
                    float center = lerp(.744, .423, dark);
                    float cut = Band(t, .46, .42);
                    float trim = Band(u, center, width + .052) * cut;
                    float track = Band(u, center, width) * Band(t, .444, .377);
                    float sparks = Band(u, center - width * .65, width * .14) * Band(t, .32, .24);
                    float marks = Band(t, .12, .009) + Band(t, .18, .009) + Band(t, .24, .009);
                    color = lerp(color, _Ink.rgb, saturate(trim + detail * marks * Band(u, .22, .18)));
                    color = lerp(color, _Pearl.rgb * .8, dark * Band(u, .854, .07) * cut);
                    color = lerp(color, seat * (.79 + .24 * wave + .7 * _Pulse.y), track);
                    color += _Pearl.rgb * (detail * sparks * .6 + track * .11 * _Pulse.y);
                }

                float3 bary = float3(i.face.xy, 1 - i.face.x - i.face.y);
                float3 pixels = bary / max(.0001, fwidth(bary));
                float edge = 1 - smoothstep(.15, 1.05, min(pixels.x, min(pixels.y, pixels.z)));
                return lerp(color, _Ink.rgb, edge * .84);
            }

            half4 Frag(Interpolators i) : SV_Target
            {
                float3 n = normalize(i.normalWS);
                float3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                float3 seat = PaletteRGB(_SeatColor.rgb);
                float4 color;
                if (i.face.z > 4.5)
                    color = Eclipse(n, view, seat);
                else if (i.face.z > 2.5)
                    color = float4(i.face.z > 3.5 ? _Pearl.rgb : seat, 1);
                else
                    color = float4(Facet(i, n, view, seat), 1);
                color.rgb += .115 * _Pulse.z * _Pulse.z * (_Pearl.rgb + .35 * seat);
                color.rgb = lerp(color.rgb, _Ink.rgb, _Pulse.w);
                color.a *= _VisualParams.x * (1 - _Pulse.w);
                clip(color.a - .001);
                return color;
            }
            ENDHLSL
        }
    }
}

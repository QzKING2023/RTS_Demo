Shader "RtsDemo/Amalgam Membrane"
{
    Properties
    {
        _Ink ("Ink", Color) = (0, 0, 0, 1)
        _Graphite ("Graphite", Color) = (0, 0, 0, 1)
        _Silver ("Silver", Color) = (1, 1, 1, 1)
        _Sun ("Sun", Color) = (1, 1, 1, 1)
        _Nucleus ("Nucleus", Color) = (1, 1, 1, 1)
        _SeatColor ("Seat", Vector) = (1, 1, 1, 1)
        _VisualParams ("Visibility", Vector) = (1, 0, 0, 0)
        [HideInInspector] _Flow ("Motion", Vector) = (0, 0, 0, .28)
        [HideInInspector] _Impact ("Impact", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Surface ("Slope and aim", Vector) = (0, 0, 0, 1)
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Ink, _Graphite, _Silver, _Sun, _Nucleus, _SeatColor, _VisualParams;
                float4 _Flow, _Impact, _Surface;
            CBUFFER_END

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 tissue : TEXCOORD2;
            };

            float Band(float value, float width)
            {
                float u = value / width;
                return exp(-u * u);
            }

            float3 Deform(float3 p)
            {
                float t = _Flow.x, speed = _Flow.y, turn = _Flow.z;
                float fire = _Impact.x, hit = _Impact.y, death = _Impact.z;
                float2 aim = _Surface.zw;
                float h = p.y + 1;
                float skirt = 1 - smoothstep(.22, .85, h);
                float lead = smoothstep(-.15, 1.25, p.z);
                float side = sin(3.1 * t + p.x * 2.2 + p.z * 1.6);
                // Pressure travels from the leading edge to the crown and finally the tail.
                float wave = sin(t * 8.5 + p.z * 1.75 - h * .63 - 1.24);
                float force = _Flow.w * speed;
                p.z += force * (.85 * wave + lead * skirt * .54) + .048 * side * skirt;
                p.x *= 1 + skirt * (force * (.45 + .55 * wave) + .08 * side);
                p.x += turn * (.32 * skirt * lead - .18 * h - .13) + .054 * side * h;
                h *= 1 - .095 * wave * speed + .078 * sin(t * 3.6 + p.z * 3 + p.x * 4.1);

                // The bud lifts only on a committed shot. Draw the mantle back under the
                // released spore, leaving its subsequent path entirely to the live projectile.
                float bud = Band(h - 1.21, .38) * Band(length(p.xz - aim * .65), .56);
                float release = smoothstep(.72, 1, fire);
                p.xz += aim * (bud * .27 * release - fire * (1 - release) * .32 * h);
                h += bud * .22 * release;
                h *= (1 - .22 * hit) * (1 - .97 * death);
                p.xz *= 1 + .12 * hit + death * (.42 - .55 * death);
                p.y = h - 1 + dot(p.xz, _Surface.xy);
                return p;
            }

            Varyings Vert(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings output;
                float3 p = Deform(positionOS);
                // A local tangent frame tracks the travelling wave and slope shear.
                float3 axis = abs(normalOS.y) < .95 ? float3(0,1,0) : float3(1,0,0);
                float3 u = .01 * normalize(cross(normalOS, axis));
                float3 v = cross(normalOS, u);
                float3 n = cross(Deform(positionOS + u) - p, Deform(positionOS + v) - p);
                output.normalWS = TransformObjectToWorldNormal(normalize(n));
                output.positionWS = TransformObjectToWorld(p);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.tissue = positionOS + float3(0, 1, 0);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.tissue;
                float t = _Flow.x;
                float3 seat = SRGBToLinear(_SeatColor.rgb);
                float3 sun = normalize(float3(-60,73,32));
                float3 v = GetWorldSpaceNormalizeViewDir(input.positionWS);
                float3 n = normalize(input.normalWS);

                // Two sheared layers of pigment travel through the skin. Broaden very
                // fine currents as the camera pulls back to keep the seat colour legible.
                float s = 1.1 * p.z + .9 * p.x + 1.05 * p.y;
                float flow = sin(4.3 * p.x + 1.18 * sin(2 * s - t) + .73 * t)
                           + .57 * cos(4.3 * s - 2.2 * t) + .32 * sin(8.2 * p.y + 2 * p.x - t);
                float vein = 1.35 * flow + p.y * 4.2 + p.z + .62 * sin(4 * s - 1.5 * t);
                float veinDistance = abs(sin(vein));
                float coarse = smoothstep(.012, .058, length(fwidth(p)));
                float pocket = smoothstep(.18, .93, .55 * sin(vein * .74) + .43 * flow + .24);
                float current = Band(veinDistance, .102 + .11 * coarse) * (.18 + .73 * pocket)
                              + .17 * Band(veinDistance, .3) + .34 * Band(.29 * vein + p.y - 1.22, .08);
                n = normalize(n + .028 * float3(flow, sin(vein), .47 * sin(8 * vein + t)));

                // Graphite and a broad reflected silver sky, rolled toward the coast sun.
                float3 r = reflect(-v, n);
                float facing = saturate(dot(n, v));
                float fresnel = pow(1 - facing, 3);
                float sky = smoothstep(.02, .87, r.y);
                float wrap = smoothstep(-.42, .89, dot(n, sun));
                float ridge = smoothstep(.24, .61, n.y + .085 * flow);
                float shell = smoothstep(.43, .94, .64 * ridge + .31 * wrap - .30 * pocket + .09 * sin(.8 * vein));
                float3 color = lerp(_Graphite.rgb, _Silver.rgb * .72, shell) * (.38 + .54 * wrap);
                color += _Silver.rgb * (.11 * sky + .16 * Band(r.y - .23, .16) * (.64 + .36 * r.x)
                    + .17 * Band(r.y - .78, .086) * (.6 + .4 * r.z) + .32 * fresnel);
                float key = saturate(dot(r, sun));
                color += _Sun.rgb * (.23 * pow(key, 34) + .44 * pow(key, 144));

                float pulse = .5 + .5 * sin(15.08 * t);
                float heat = length((p - float3(.03, 1.44, .59)) * float3(1, .85, 1.07)) + .042 * flow;
                color += seat * (.67 * current + .26 * fresnel + .68 * Band(p.y - .12, .068)
                    + .73 * Band(heat, .41 + .03 * pulse) + coarse * (.11 * ridge + .28 * pocket));
                color += _Nucleus.rgb * (.76 + .36 * _Impact.x) * Band(heat, .23 + .021 * pulse);
                color *= .42 + .58 * smoothstep(-.06, .31, p.y);
                color = lerp(color, _Nucleus.rgb, _Impact.y * (.29 + .34 * Band(p.y - 1.26 * _Impact.y, .13)));
                color = lerp(color, _Ink.rgb, _Impact.z * .96);
                color = lerp(_Ink.rgb, color, smoothstep(0, .14 + .21 * coarse, facing));
                return half4(color, _VisualParams.x);
            }
            ENDHLSL
        }
    }
}

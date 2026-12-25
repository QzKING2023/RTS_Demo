Shader "RtsDemo/BattlefieldUnlitOpaque"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" "RenderType" = "Opaque" }
        Pass
        {
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Coast.hlsl"
            #include "SpectatorShadows.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _CoastField;
            float3 _CoastSun;
            float3 _CoastChannel;
            float _WaterY;
            float _ContinuousGround;
            half3 _Grass, _Sand, _Stone;

            struct Attributes
            {
                float3 positionOS : POSITION;
                float3 normal : NORMAL;
                half4 color : COLOR;
                float2 style : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 style : TEXCOORD1;
                half4 tint : COLOR;
                half3 normalOrLight : TEXCOORD2;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionWS = TransformObjectToWorld(input.positionOS);
                output.positionCS = TransformWorldToHClip(output.positionWS);
                output.style = input.style;
                output.tint = input.color;
                float3 n = TransformObjectToWorldNormal(input.normal);
                float sun = saturate(dot(n, normalize(float3(-60,73,32))));
                output.normalOrLight = _ContinuousGround > .5 ? n :
                    .57 + .09 * n.y + .54 * _CoastSun * sun + .13 * n.x - .08 * n.z;
                return output;
            }

            half RockGrain(float2 uv)
            {
                float grain = Noise(uv * float2(.84, 1.3));
                float vein = frac(.87 * uv.y + .24 * grain);
                return .82 + .24 * grain + .14 * smoothstep(.78, .91, vein) + .08 * Noise(uv * 5);
            }

            half3 Ground(float3 p, half3 n, half4 weights, float broad)
            {
                half3 grass = lerp(_Grass, _CoastField, smoothstep(.29, .76, broad));
                half3 sand = _Sand * (.86 + .28 * Noise(.7 * p.xz));
                half3 bed = _CoastChannel * (.78 + .44 * broad);
                half3 rock = _Stone;
                if (weights.b > 0)
                {
                    float3 axis = n * n;
                    axis *= axis;
                    axis /= axis.x + axis.y + axis.z;
                    rock *= dot(axis, float3(RockGrain(p.zy), RockGrain(p.xz), RockGrain(p.xy)));
                }
                half3 albedo = grass * weights.r + sand * weights.g + rock * weights.b + bed * weights.a;
                return albedo * (.91 + .18 * Noise(2.6 * p.xz) * (1 - weights.b) + .09 * weights.b);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float3 p = input.positionWS;
                float broad = Noise(.105 * p.xz);
                float cloud = smoothstep(.35, .74, Noise(.05 * p.xz + float2(_CoastSeconds * .009, .6)));
                half3 color = input.tint.rgb;
                half sunlight = SpectatorSunlight(p, false);
                if (_ContinuousGround > .5)
                {
                    half3 n = normalize(input.normalOrLight);
                    Light main = GetMainLight();
                    half3 direct = main.color * main.distanceAttenuation * saturate(dot(n, main.direction));
                    color = Ground(p, n, input.tint, broad);
                    color *= .42 + .12 * saturate(n.y) + .58 * direct * sunlight;
                }
                else
                {
                    if (input.style.x > .5)
                    {
                        // Broken granite bands follow the cliff height and continue around corners.
                        float2 wall = float2(p.x + p.z, p.y);
                        float variation = Noise(wall * float2(.84, 1.3));
                        float bed = frac(.87 * p.y + .24 * variation);
                        color *= .84 + .24 * variation + .15 * step(.81, bed) + .08 * Noise(wall * 6.5);
                    }
                    else if (input.style.y > 0)
                    {
                        float blades = Noise(.5 * p.xz + 2.4 * broad);
                        float field = smoothstep(.29, .75, broad + .23 * (blades - .5));
                        color = lerp(color, _CoastField, field * input.style.y);
                        float chips = Grain(floor(p.xz * 2.7));
                        color *= .84 + .24 * blades + .12 * Noise(p.xz * 4) + .14 * step(.967, chips);
                    }
                    color *= input.normalOrLight * lerp(.28, 1, sunlight);
                }
                color *= 1 - .16 * cloud;
                color = Atmosphere(color, p);
                float immersion = smoothstep(-.25, .25, _WaterY - _WorldSpaceCameraPos.y);
                if (immersion > 0)
                {
                    // World-space variation puts the floor in perspective, while
                    // scattering softens the opposite bank at grazing angles.
                    float bed = smoothstep(0, 1, _WaterY - p.y);
                    float sediment = Noise(1.8 * p.xz + 3 * broad);
                    color *= 1 + bed * immersion * (.36 * broad + .3 * sediment - .52);
                    float mist = smoothstep(2, 42, distance(_WorldSpaceCameraPos, p));
                    color = lerp(color, _CoastChannel, .86 * immersion * mist);
                }
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}

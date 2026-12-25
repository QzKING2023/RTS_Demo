Shader "RtsDemo/Linebacker"
{
    Properties
    {
        _Occlusion ("Contact occlusion", 2D) = "white" {}
        _Paints ("Palette", 2D) = "white" {}
        _SeatColor ("Seat", Vector) = (1, 1, 1, 1)
        _VisualParams ("Visibility", Vector) = (1, 0, 0, 0)
        [HideInInspector] _RtsArmyFlags ("Light tank, army lighting", Vector) = (0, 0, 0, 0)
        _RtsTankState ("Instance lighting", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RtsConstruction ("Scan height, inverse height and mode", Vector) = (0, 0, 0, 0)
        [HideInInspector] _PassageMin ("Passage minimum and enable flag", Vector) = (0, 0, 0, 0)
        [HideInInspector] _PassageMax ("Passage maximum", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Damage ("Damage, wreckage, tank and muzzle flash", Vector) = (0, 0, 0, 0)
        _RtsLampBoost ("Night emission", Float) = 0
        [HideInInspector] _RtsTankSilhouette ("Tank silhouette", Float) = 0
        [HideInInspector] _RtsFactory ("Factory finish", Float) = 0
        [HideInInspector] _RtsFactorySilhouette ("Factory silhouette", Float) = 0
        [HideInInspector] _RtsCutterState ("Destroyer finish, hit, gun and signed launch", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RtsCutterSilhouette ("Destroyer silhouette", Float) = 0
        [HideInInspector] _RtsColossusState ("Colossus finish, lamps, gun and hit", Vector) = (0, 0, 0, 0)
        [HideInInspector] _RtsColossusSilhouette ("Colossus silhouette", Float) = 0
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
            Name "SpectatorBody"
            ZWrite On
            Tags { "LightMode" = "UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "UnitMaterial.hlsl"
            #include "../SpectatorShadows.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Occlusion);
            SAMPLER(sampler_Occlusion);
            TEXTURE2D(_Paints);
            SAMPLER(sampler_Paints);
            float _RtsLegacyUnitLight;

            struct Attributes
            {
                float3 position : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 finish : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 position : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float3 world : TEXCOORD0;
                float3 local : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float4 uv : TEXCOORD3;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.world = TransformObjectToWorld(v.position);
                o.position = TransformWorldToHClip(o.world);
                o.normal = TransformObjectToWorldNormal(v.normal);
                o.local = v.position;
                o.uv = float4(v.uv, v.finish);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                if (RTS_VISUAL.x < 1) clip(RTS_VISUAL.x - Grain(i.position.xy));
                ClipConstruction(i.world);
                // 只对有实际离厂通行的建筑生效，保留通道外的墙板和装配台。
                if (_PassageMin.w > 0)
                {
                    float3 outside = max(_PassageMin.xyz - i.world, i.world - _PassageMax.xyz);
                    clip(max(outside.x, max(outside.y, outside.z)));
                }

                if (RTS_TANK > .5 && _RtsTankSilhouette > .5) return half4(_Ink.rgb, 1);
                #ifndef UNITY_DOTS_INSTANCING_ENABLED
                if (_RtsFactory > .5 && _RtsFactorySilhouette > .5) return half4(_Ink.rgb, 1);
                if (_RtsCutterState.x > .5 && _RtsCutterSilhouette > .5) return half4(_Ink.rgb, 1);
                if (_RtsColossusState.x > .5 && _RtsColossusSilhouette > .5) return half4(_Ink.rgb, 1);
                #endif
                half index = floor(i.uv.z * 16);
                half seat = index == 7 || index == 10;
                half lamp = index >= 9 && index <= 11;
                half metal = index == 4 || index >= 12;
                half nearPart = saturate(i.uv.w);
                half edge = saturate(i.uv.w - 1);
                half3 paint = SAMPLE_TEXTURE2D(_Paints, sampler_Paints, float2(i.uv.z, .5)).rgb;
                half3 seatPaint = SRGBToLinear(RTS_SEAT);
                paint = lerp(paint, seatPaint, seat);
                half ao = SAMPLE_TEXTURE2D(_Occlusion, sampler_Occlusion, i.uv.xy).r;
                ao = lerp(1, .31 + .69 * ao, nearPart);
                half3 n = normalize(i.normal);
                half3 eye = GetWorldSpaceNormalizeViewDir(i.world);
                bool lit = _RtsDaylight.a > .5 && _RtsLegacyUnitLight < .5;
                half3 sun = normalize(float3(-60, 73, 32));
                half3 radiance = _CoastSun.rgb;
                half3 key;
                if (lit)
                {
                    Light main = GetMainLight();
                    sun = main.direction;
                    half terrain;
                    half sunlight = SpectatorSunlight(i.world, false, terrain);
                    radiance = main.color * main.distanceAttenuation * sunlight;
                    half facing = dot(n, sun);
                    half wrap = smoothstep(-.18, .56, facing);
                    half diffuse = .35 * wrap + .65 * saturate(facing);
                    // 崖壁也遮挡朝上的补光。保留环境光，单位自身的动态投影只影响直射光。
                    half3 fill = clamp(SampleSH(n), .12, .56) + terrain * (.08 + .09 * saturate(n.y));
                    key = fill + .78 * radiance * diffuse;
                }
                else
                {
                    key = .48 + .17 * n.y + .69 * _CoastSun.rgb * saturate(dot(n, sun));
                }
                half glint = pow(saturate(dot(n, SafeNormalize(sun + eye))), lerp(23, 55, metal));
                if (lit) glint *= smoothstep(0, .35, dot(n, sun));
                half rim = pow(1 - saturate(dot(eye, n)), 4);

                // Object space keeps flecks still when a plate moves.
                float2 p = i.local.xz + i.local.y * float2(.7, -.4);
                half detail = saturate(1 - length(fwidth(p)) * 43);
                half wear = smoothstep(.69, .87, Noise(p * 54));
                paint = lerp(paint, _Edge.rgb, edge * (.045 + .22 * wear * detail));
                half3 color = paint * key + radiance * glint * (.035 + edge * .11 + metal * .14);
                color += _Edge.rgb * rim * (.036 + metal * .09);
                color = lerp(color, paint * (.78 + .36 * key), seat);
                color *= ao;
                color = lerp(color, paint * 1.4 + .1 * _Edge.rgb, lamp);
                color = lerp(color, _Ink.rgb, (1 - nearPart) * rim * .86);
                // Keep lamps distinct. Gradually simplify armour into seat colour before icon takeover.
                half distanceInk = saturate(RTS_VISUAL.w);
                half graphic = smoothstep(.55, 1, distanceInk);
                color = lerp(color, seatPaint * (1.12 + .15 * saturate(n.y)),
                    (1 - lamp) * lerp((RTS_TANK > .5 ? .52 : .36) * graphic, distanceInk, seat));
                color = lerp(color, _Wreck.rgb * key * ao, RTS_DAMAGE.y);
                bool sampleUnit = RTS_ARMY.y > .5;
                #ifndef UNITY_DOTS_INSTANCING_ENABLED
                sampleUnit = sampleUnit || _RtsFactory > .5 || _RtsCutterState.x > .5 || _RtsColossusState.x > .5;
                #endif
                bool night = lit && sampleUnit && RTS_LAMP > 0;
                // 月夜的受击反光在下方按表面计算，避免整块墙板和席位漆一同泛白。
                half bodyHit = night ? 0 : RTS_DAMAGE.x;
                color += _CoastSun.rgb * (.35 * bodyHit + .45 * saturate(1 - abs(RTS_DAMAGE.y * 6 - 1)));
                color *= 1 - .9 * RTS_DAMAGE.y;
                half3 shaded = Atmosphere(color, i.world);
                shaded = lerp(shaded, color, seat * .7);
                // Preserve faction paint in shadow without reviving a wreck or a cropped fragment.
                if (lit && seat > .5)
                    shaded = max(shaded, seatPaint * (.46 + .32 * distanceInk) * saturate(1 - RTS_DAMAGE.y));
                half intact = saturate(1 - RTS_DAMAGE.y);
                half surface = intact * ao * (1 - lamp) * (1 - seat) * (1 - distanceInk);
                half impact = RTS_DAMAGE.x;
                half muzzle = 0;
                half launch = 0;
                half pulse = RTS_ARMY.y * impact;
                #ifndef UNITY_DOTS_INSTANCING_ENABLED
                if (lit && _RtsColossusState.x > .5)
                {
                    half side = 1 - abs(n.y);
                    shaded += surface * _Edge.rgb * (.032 * edge + .018 * side + metal * (.018 + .10 * rim));
                    impact = _RtsColossusState.w;
                    muzzle = _RtsColossusState.z;
                    pulse = _RtsColossusState.y;
                }
                #endif
                if (lit && RTS_CUTTER.x > .5)
                {
                    half side = 1 - abs(n.y);
                    shaded += surface * _Edge.rgb * (.025 * edge + side * (.016 + .08 * rim)
                        + metal * (.03 + .13 * glint));
                    impact = RTS_CUTTER.y;
                    muzzle = RTS_CUTTER.z;
                    // 反潜发射管位于舰尾两舷。用舰身局部坐标约束甲板反光，不随镜头移动。
                    half tube = RTS_CUTTER.w;
                    half stern = 1 - smoothstep(.12, .61, abs(i.local.z + 1.12));
                    launch = abs(tube) * stern * smoothstep(-.16, .22, i.local.x * sign(tube));
                    pulse = max(abs(tube), max(impact, muzzle));
                }
                #ifndef UNITY_DOTS_INSTANCING_ENABLED
                if (lit && _RtsFactory > .5)
                {
                    shaded += surface * _Edge.rgb * (.035 * edge + metal * (.025 + .12 * rim));
                    pulse = impact;
                }
                #endif
                if (lit && RTS_TANK > .5)
                {
                    shaded += surface * _Edge.rgb * (.012 + .024 * edge);
                    muzzle = RTS_FLASH * (.38 + .62 * smoothstep(-.25, 1.8, i.local.z));
                    pulse = max(impact, RTS_FLASH);
                }
                if (night)
                {
                    // 深色席位漆在阴面补光，仍保留法线明暗和遮蔽。灯芯单独限幅。
                    half lift = 1 - saturate(Luminance(seatPaint) * 1.65);
                    shaded += seat * (1 - lamp) * intact * seatPaint * (.22 + .65 * lift) * (.55 + .45 * ao);
                    half gain = index == 11 ? .95 : (index == 10 ? .32 : .52);
                    shaded += intact * lamp * paint * (gain + .85 * saturate(pulse));

                    // 色板第 11 号琥珀灯照亮受击的接缝和金属包边，炮口用暖阳色，反潜用冷色。
                    half3 bounce = _CoastSun.rgb * (.53 * saturate(muzzle)) + _CoastHaze.rgb * (.62 * launch);
                    if (impact > 0)
                    {
                        half3 amber = SAMPLE_TEXTURE2D_LOD(_Paints, sampler_Paints, float2(11.5 / 16, .5), 0).rgb;
                        half trim = saturate(edge + .66 * metal + .48 * rim + .25 * (1 - abs(n.y)));
                        // 舰体和巨像已按分件限制受击范围，俯视时让平坦的顶甲也接到少量反光。
                        bool localized = RTS_CUTTER.x > .5;
                        #ifndef UNITY_DOTS_INSTANCING_ENABLED
                        localized = localized || _RtsColossusState.x > .5;
                        #endif
                        if (localized) trim = .17 + .83 * trim;
                        bounce += amber * (.68 * trim * saturate(impact));
                    }
                    // 明面少加光，保留主光方向、原漆和烘焙细节。
                    shaded += surface * bounce * (.54 + .46 * saturate(n.y)) * (1 - .72 * saturate(shaded));
                }
                else
                    shaded += lamp * paint * RTS_LAMP * intact;
                // 图标直接使用席位向量。远景逐渐靠近相同的输出，保留甲板明暗、灯光和受击反馈。
                half flatPaint = graphic * intact * (1 - lamp) * (1 - saturate(impact));
                if (RTS_TANK > .5)
                    shaded = lerp(shaded, RTS_SEAT * (.78 + .22 * saturate(n.y)), flatPaint * .82);
                if (_RtsConstruction.z > 0)
                {
                    float height = (i.world.y - _RtsConstruction.x) * _RtsConstruction.y;
                    half3 grid = lerp(seatPaint, 1.0.xxx, .38) * (.64 + .36 * rim);
                    if (_RtsConstruction.z > 1) shaded = grid;
                    else
                    {
                        if (height > 0) shaded = grid;
                        shaded += (1 - smoothstep(.004, .018, abs(height))) * (grid + .55);
                    }
                }
                return half4(shaded, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "SpectatorOutline"
            Tags { "LightMode" = "SpectatorOutline" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            HLSLPROGRAM
            #pragma vertex OutlineVertex
            #pragma fragment OutlineFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "UnitMaterial.hlsl"

            struct Stroke
            {
                float4 position : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float3 world : TEXCOORD0;
            };

            Stroke OutlineVertex(PartVertex v)
            {
                Stroke o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.world = TransformObjectToWorld(v.position);
                o.position = TransformWorldToHClip(o.world);
                float2 axis = TransformWorldToViewDir(TransformObjectToWorldNormal(v.normal)).xy;
                axis.y *= _ProjectionParams.x;
                axis *= rsqrt(max(dot(axis, axis), .0001));
                o.position.xy += axis * (2 * RTS_VISUAL.z / _ScaledScreenParams.xy) * o.position.w;
                return o;
            }

            half4 OutlineFragment(Stroke i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                if (RTS_VISUAL.x <= .001 || RTS_VISUAL.z <= 0) discard;
                if (RTS_VISUAL.x < 1 && RTS_VISUAL.z != 2.5) clip(RTS_VISUAL.x - Grain(i.position.xy));
                ClipConstruction(i.world);
                if (_PassageMin.w > 0)
                {
                    float3 outside = max(_PassageMin.xyz - i.world, i.world - _PassageMax.xyz);
                    clip(max(outside.x, max(outside.y, outside.z)));
                }
                // 与普通墨线共用深度和水体遮挡，不改变艇身着色。
                if (RTS_VISUAL.z == 2.5)
                    return half4(lerp(RTS_SEAT, 1.0.xxx, .65), .94 * saturate(1 - RTS_DAMAGE.y));
                return half4(_Ink.rgb, (.28 + .65 * RTS_VISUAL.w) * saturate(1 - RTS_DAMAGE.y));
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ColorMask 0
            HLSLPROGRAM
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"
            #include "UnitMaterial.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;

            struct ShadowVaryings
            {
                float4 position : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                float3 world : TEXCOORD0;
            };

            ShadowVaryings ShadowVertex(PartVertex v)
            {
                ShadowVaryings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                o.world = TransformObjectToWorld(v.position);
                float3 biased = ApplyShadowBias(o.world, TransformObjectToWorldNormal(v.normal), _LightDirection);
                o.position = ApplyShadowClamping(TransformWorldToHClip(biased));
                return o;
            }

            half4 ShadowFragment(ShadowVaryings i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                #ifdef UNITY_DOTS_INSTANCING_ENABLED
                    if (RTS_STATE.z < .5) discard;
                #endif
                if (RTS_VISUAL.x <= .001) discard;
                if (RTS_VISUAL.x < 1) clip(RTS_VISUAL.x - Grain(i.position.xy));
                ClipConstruction(i.world);
                if (_PassageMin.w > 0)
                {
                    float3 outside = max(_PassageMin.xyz - i.world, i.world - _PassageMax.xyz);
                    clip(max(outside.x, max(outside.y, outside.z)));
                }
                return 0;
            }
            ENDHLSL
        }
    }
}

Shader "RtsDemo/CoastSky"
{
    Properties
    {
        _Sky ("Zenith", Color) = (0,0,0,1)
        _Haze ("Horizon", Color) = (0,0,0,1)
        _Peak ("Distant ridges", Color) = (0,0,0,1)
        _Frame ("Map frame", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Background" "RenderType" = "Background" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Coast.hlsl"

            half3 _Sky, _Haze, _Peak, _Frame;
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 ray : TEXCOORD0;
            };

            Varyings Vert(float3 positionOS : POSITION)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(positionOS);
                output.ray = positionOS;
                return output;
            }

            float Ridge(float x, float segments)
            {
                x *= segments;
                float a = Grain(float2(fmod(floor(x), segments), 0));
                float b = Grain(float2(fmod(floor(x) + 1, segments), 0));
                return lerp(a, b, frac(x));
            }

            half3 CloudSky(half3 sky, float3 ray)
            {
                float3 lightDir = _RtsSkyLight.xyz;
                float alignment = saturate(dot(ray, lightDir));
                float halo = pow(alignment, 18);
                float disc = smoothstep(.99955, .9998, alignment);
                half3 source = _RtsSkySource.rgb;
                sky = lerp(sky, source, .46 * halo);
                sky = lerp(sky, source * 1.65, disc);

                // 用世界方向投到云平面，跨天空盒接缝保持连续。
                float2 uv = ray.xz / max(.09, ray.y + .08) * float2(1.8, 2.7);
                float body = Noise(uv);
                float density = .70 * body + .30 * Noise(uv * 3.1);
                float clouds = smoothstep(_RtsSkySource.w, _RtsSkySource.w + .24, density);
                float rim = saturate((body - Noise(uv + .14 * lightDir.xz)) * 4);
                half3 cloud = lerp(_Haze, source, saturate(.18 + .55 * halo + .55 * rim));
                return lerp(sky, cloud, .82 * clouds * smoothstep(.08, .23, ray.y));
            }

            half4 Frag(Varyings input) : SV_Target
            {
                // The skybox cube is centered at the transform, not the virtual eye.
                // From tactical pitch upward the whole frame looks below the horizon.
                if (UNITY_MATRIX_P._m33 > 0)
                    return half4(DaylightTint(lerp(_Peak, _Frame, UNITY_MATRIX_P._m33)), 1);
                float3 ray = normalize(input.ray);
                float h = ray.y;
                half3 color = lerp(_Haze, _Sky, smoothstep(.01, .24, h));
                if (_RtsSkyLight.w > 0 && h > 0)
                    color = CloudSky(color, ray);
                // Close the panorama with an integral number of angular segments.
                float u = atan2(ray.x, ray.z) / TWO_PI + .5;
                float farRidge = .065 + .115 * Ridge(u, 30) + .032 * Ridge(u, 68);
                float nearRidge = .012 + .095 * Ridge(u, 37) + .029 * Ridge(u, 87);
                half3 haze = DirectionalHaze(_Haze, ray);
                if (h < farRidge) color = lerp(_Peak, haze, .42);
                if (h < nearRidge) color = lerp(_Peak, haze, .10 + .13 * step(0, ddx(nearRidge)));
                return half4(DaylightTint(lerp(color, _Peak, saturate(-h * 6))), 1);
            }
            ENDHLSL
        }
    }
}

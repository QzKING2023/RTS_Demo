Shader "RtsDemo/CanalWreck"
{
    Properties
    {
        _Reflectance ("Matte grey", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                float _Reflectance;
            CBUFFER_END
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half3 normal : TEXCOORD0;
            };
            Varyings Vert(float3 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS);
                o.normal = TransformObjectToWorldNormal(normalOS);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                half3 n = normalize(i.normal);
                Light sun = GetMainLight();
                half3 fill = max(SampleSH(n), 0);
                half3 direct = sun.color * sun.distanceAttenuation * saturate(dot(n, sun.direction));
                return half4(_Reflectance * (fill + direct), 1);
            }
            ENDHLSL
        }
    }
}

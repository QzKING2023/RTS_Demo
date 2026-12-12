Shader "Hidden/RtsDemo/Monochrome"
{
    Properties { _MainTex ("Preview", 2D) = "white" {} }
    SubShader
    {
        Pass
        {
            Cull Off ZWrite Off ZTest Always
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment Frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            half4 Frag(v2f_img input) : SV_Target
            {
                half luminance = Luminance(tex2D(_MainTex, input.uv).rgb);
                return half4(luminance.xxx, 1);
            }
            ENDCG
        }
    }
}

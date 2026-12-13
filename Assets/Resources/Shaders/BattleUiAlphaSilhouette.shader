Shader "PinballRoguelite/UI/AlphaSilhouette"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
        _SourceUvRect ("Source UV Rect", Vector) = (0,0,1,1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _SourceUvRect;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 sourceUv = _SourceUvRect.xy + input.uv * _SourceUvRect.zw;
                fixed alpha = tex2D(_MainTex, sourceUv).a;
                return fixed4(1.0, 1.0, 1.0, alpha);
            }
            ENDCG
        }
    }
}

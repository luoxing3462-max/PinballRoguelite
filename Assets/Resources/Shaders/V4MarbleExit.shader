Shader "PinballRoguelite/V4MarbleExit"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _RendererColor ("Renderer Color", Color) = (1,1,1,1)
        [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
        [PerRendererData] _AlphaTex ("External Alpha", 2D) = "white" {}
        [PerRendererData] _EnableExternalAlpha ("Enable External Alpha", Float) = 0
        [PerRendererData] _OpeningEllipse ("Opening Center and Radii", Vector) = (0,0,1,1)
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True" "DisableBatching"="True" }
        Cull Off
        Lighting Off
        ZWrite Off
        Blend One OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma vertex ExitVertex
            #pragma fragment ExitFragment
            #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
            #include "UnitySprites.cginc"

            float4 _OpeningEllipse;

            struct ExitVaryings
            {
                float4 vertex : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 worldPosition : TEXCOORD1;
            };

            ExitVaryings ExitVertex(appdata_t input)
            {
                v2f sprite = SpriteVert(input);
                ExitVaryings output;
                output.vertex = sprite.vertex;
                output.color = sprite.color;
                output.uv = sprite.texcoord;
                output.worldPosition = mul(unity_ObjectToWorld, UnityFlipSprite(input.vertex, _Flip)).xy;
                return output;
            }

            fixed4 ExitFragment(ExitVaryings input) : SV_Target
            {
                float x = (input.worldPosition.x - _OpeningEllipse.x) / _OpeningEllipse.z;
                float lipY = _OpeningEllipse.y - _OpeningEllipse.w * sqrt(saturate(1.0 - x * x));
                float edge = input.worldPosition.y - lipY;
                float softness = max(fwidth(edge), .0001);
                fixed4 color = SampleSpriteTexture(input.uv) * input.color;
                color.a *= saturate(edge / softness);
                color.rgb *= color.a;
                return color;
            }
            ENDCG
        }
    }
}

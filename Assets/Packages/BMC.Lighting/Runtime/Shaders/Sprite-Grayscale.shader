// 灰階 Sprite。_GrayscaleAmount＝0 時跟一般 Sprite 一樣，＝1 時全灰。
Shader "Sprites-GrayScale"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        [MaterialToggle] PixelSnap ("Pixel snap", Float) = 0
        _GrayscaleAmount ("Grayscale Amount", Range (0, 1)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "Queue"="Transparent"
            "IgnoreProjector"="True"
            "RenderType"="Transparent"
            "RenderPipeline"="UniversalPipeline"
            "PreviewType"="Plane"
            "CanUseSpriteAtlas"="True"
        }

        Cull Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ PIXELSNAP_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            // SpriteRenderer 的左右翻轉與顏色（unity_SpriteProps／unity_SpriteColor），照 URP Sprite-Unlit-Default
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _GrayscaleAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                // 不是 SpriteRenderer 畫的（例如 UI Image）可能沒有這組資料，全 0 時當成不翻轉、不染色
                bool isSprite = any(unity_SpriteProps.xy != 0);
                float2 flip = isSprite ? unity_SpriteProps.xy : float2(1, 1);
                float4 tint = isSprite ? unity_SpriteColor : float4(1, 1, 1, 1);
                float3 positionOS = UnityFlipSprite(IN.positionOS.xyz, flip);
                OUT.positionCS = TransformObjectToHClip(positionOS);
                OUT.uv = IN.uv;
                OUT.color = IN.color * _Color * tint;
                #ifdef PIXELSNAP_ON
                float2 halfScreen = _ScreenParams.xy * 0.5;
                OUT.positionCS.xy = round(OUT.positionCS.xy / OUT.positionCS.w * halfScreen) / halfScreen * OUT.positionCS.w;
                #endif
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                c.rgb = lerp(c.rgb, dot(c.rgb, half3(0.3, 0.59, 0.11)).xxx, _GrayscaleAmount);
                return c * IN.color;
            }
            ENDHLSL
        }
    }
    Fallback "Sprites/Default"
}

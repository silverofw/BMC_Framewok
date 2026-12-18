// tile 與建築等單張 SpriteRenderer 的逐像素夜光（wx-t675 圓形光，wx-t679 換色打光；wiki design/daynight〈燈火〉、plan_lighting C）。
//
// 【沒開夜色時跟 Sprites/Default 一樣】_NightOn＝0（白天、Gate、還沒掛 SceneLight）時輸出＝貼圖 × 頂點色，
// tilemap 的 SetColor（Gate 的 GateScenery.Relight 逐格乘色）照常有效。
// 夜裡的算式在 NightLight.hlsl（換裝角色的 Sprite Skin Shader Graph 也用同一份）。
Shader "BMC/Sprite Night Lit"
{
    Properties
    {
        [PerRendererData] _MainTex ("Sprite Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
    }

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    // SpriteRenderer 的左右翻轉與顏色（unity_SpriteProps／unity_SpriteColor），照 URP Sprite-Unlit-Default；tilemap 也安全
    #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

    #include "Packages/com.bmc.lighting/Runtime/Shaders/NightLight.hlsl"

    TEXTURE2D(_MainTex);
    SAMPLER(sampler_MainTex);

    CBUFFER_START(UnityPerMaterial)
        float4 _MainTex_ST;
        float4 _Color;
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
        float4 color : COLOR;
        float2 uv : TEXCOORD0;
        float3 positionWS : TEXCOORD1;
    };

    Varyings vert(Attributes IN)
    {
        Varyings OUT;
        UNITY_SETUP_INSTANCE_ID(IN);
        IN.positionOS.xyz = UnityFlipSprite(IN.positionOS.xyz, unity_SpriteProps.xy);
        OUT.positionWS = TransformObjectToWorld(IN.positionOS.xyz);
        OUT.positionCS = TransformWorldToHClip(OUT.positionWS);
        OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
        OUT.color = IN.color * _Color * unity_SpriteColor;
        return OUT;
    }

    half4 frag(Varyings IN) : SV_Target
    {
        half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv) * IN.color;
        if (_NightOn > 0.5)
            c.rgb = NightShade(c.rgb, IN.positionWS.xy);
        return c;
    }
    ENDHLSL

    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" "PreviewType" = "Plane" "CanUseSpriteAtlas" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off

        Pass
        {
            Tags { "LightMode" = "Universal2D" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDHLSL
        }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDHLSL
        }
    }
}

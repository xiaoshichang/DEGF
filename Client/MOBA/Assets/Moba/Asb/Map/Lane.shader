Shader "Moba/Lane Ground"
{
    Properties
    {
        [MainTexture] _BaseMap ("Ground", 2D) = "white" {}
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
            CBUFFER_END

            struct Varyings
            {
                float4 clip : SV_POSITION;
                float2 uv : TEXCOORD0;
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                float3 world : TEXCOORD1;
                #endif
            };

            Varyings Vert(float3 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                float3 world = TransformObjectToWorld(position);
                o.clip = TransformWorldToHClip(world);
                o.uv = TRANSFORM_TEX(uv, _BaseMap);
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                o.world = world;
                #endif
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half3 color = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb;
                #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                half shadow = MainLightRealtimeShadow(TransformWorldToShadowCoord(i.world));
                color *= lerp(half3(.45h, .56h, .69h), 1.0h, shadow);
                #endif
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}

Shader "Moba/HeroShadow"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Transparent" "Queue"="Transparent-10" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Varyings
            {
                float4 clip : SV_POSITION;
                half2 offset : TEXCOORD0;
            };

            Varyings Vert(float3 position : POSITION, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.clip = TransformObjectToHClip(position);
                o.offset = uv * 2 - 1;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half radiusSq = dot(i.offset, i.offset);
                half fade = 1.0h - smoothstep(0.0h, 1.0h, radiusSq);
                return half4(0, 0, 0, .72h * fade);
            }
            ENDHLSL
        }
    }
}
